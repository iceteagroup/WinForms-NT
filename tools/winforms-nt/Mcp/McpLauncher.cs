using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace WinFormsNT.Run;

/// <summary>
///  Starts applications as their own processes: WinForms-NT applications directly (with their own WinForms-NT), and
///  compiled Windows builds through winforms-nt run (docs/MCP.md, "Two kinds of application").
/// </summary>
internal static class McpLauncher
{
    /// <summary>
    ///  Whether an application is built on WinForms-NT: its folder carries WinForms-NT's System.Windows.Forms. Since
    ///  1.0.0-preview.8 it has the name and key of Microsoft's (b77a5c561934e089), and since it carries upstream's
    ///  assembly version also its version: it is told by its platform interface, System.Windows.Forms.Platform.IPlatform,
    ///  which Microsoft's has none of (a self-contained Windows build carries Microsoft's). Older, unsigned builds have it
    ///  too.
    /// </summary>
    public static bool IsWinFormsNTApplication(string applicationPath)
    {
        string forms = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(applicationPath))!, "System.Windows.Forms.dll");
        if (!File.Exists(forms))
        {
            return false;
        }

        try
        {
            using FileStream stream = File.OpenRead(forms);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
            {
                return false;
            }

            MetadataReader reader = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                if (reader.StringComparer.Equals(type.Name, "IPlatform") && reader.StringComparer.Equals(type.Namespace, "System.Windows.Forms.Platform"))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///  How to start an application: a WinForms-NT application with its apphost or dotnet, a Windows build with
    ///  winforms-nt run. <paramref name="given"/> is what was named (App.exe, App.dll, a folder), <paramref name="assembly"/>
    ///  the application's assembly.
    /// </summary>
    public static ProcessStartInfo StartInfo(string given, string assembly, IEnumerable<string> arguments, bool redirect)
    {
        var start = new ProcessStartInfo { UseShellExecute = false };
        if (IsWinFormsNTApplication(assembly))
        {
            string full = Path.GetFullPath(given);
            bool apphost = File.Exists(full) && !full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            if (!apphost && !full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                // A folder: the apphost next to the assembly, when there is one. A .dll that was named runs with dotnet,
                // the host running winforms-nt (an apphost needs a .NET in a known place or DOTNET_ROOT).
                string candidate = Path.ChangeExtension(assembly, OperatingSystem.IsWindows() ? ".exe" : null).TrimEnd('.');
                if (File.Exists(candidate) && candidate != assembly)
                {
                    full = candidate;
                    apphost = true;
                }
            }

            if (apphost)
            {
                start.FileName = full;

                // An apphost finds .NET in the default location or through DOTNET_ROOT: where winforms-nt itself runs on
                // a .NET elsewhere (~/.dotnet), the application gets that one.
                string host = DotnetHost();
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")) && Path.IsPathRooted(host))
                {
                    start.Environment["DOTNET_ROOT"] = Path.GetDirectoryName(host);
                }
            }
            else
            {
                start.FileName = DotnetHost();
                start.ArgumentList.Add(assembly);
            }
        }
        else
        {
            string[] launcher = Program.Launcher();
            start.FileName = launcher[0];
            foreach (string part in launcher.Skip(1))
            {
                start.ArgumentList.Add(part);
            }

            start.ArgumentList.Add("run");
            start.ArgumentList.Add("--");
            start.ArgumentList.Add(assembly);
        }

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.WorkingDirectory = Path.GetDirectoryName(assembly)!;
        if (redirect)
        {
            // An application started by the MCP server must not write into its protocol stream or read from it.
            start.RedirectStandardInput = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
        }

        return start;
    }

    /// <summary>The dotnet host: the one running winforms-nt, else DOTNET_ROOT's, else the one on the PATH.</summary>
    public static string DotnetHost()
    {
        string? process = Environment.ProcessPath;
        if (process is not null && Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return process;
        }

        string name = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        string? root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, name)))
        {
            return Path.Combine(root, name);
        }

        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string? candidate = Path.GetFullPath(Path.Combine(runtime, "..", "..", "..", name));
        return File.Exists(candidate) ? candidate : name;
    }

    /// <summary>Keeps the last lines a process wrote (when its output is redirected), for when it ends early.</summary>
    public sealed class OutputTail
    {
        private readonly Queue<string> _lines = new();

        public void Attach(Process process)
        {
            process.OutputDataReceived += (_, e) => Add(e.Data);
            process.ErrorDataReceived += (_, e) => Add(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                process.StandardInput.Close();
            }
            catch (IOException)
            {
            }
        }

        private void Add(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (_lines)
            {
                _lines.Enqueue(line);
                while (_lines.Count > 40)
                {
                    _lines.Dequeue();
                }
            }
        }

        public JsonArray Lines()
        {
            lock (_lines)
            {
                return new JsonArray(_lines.Select(l => (JsonNode)l).ToArray());
            }
        }
    }

    /// <summary>Waits for the registry entry of a process started with WINFORMS_NT_MCP_LAUNCH=<paramref name="launch"/>.</summary>
    public static async Task<JsonObject?> WaitForEntryAsync(string launch, Process? process, TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            JsonObject? entry = McpRegistry.ReadAll().FirstOrDefault(e => e["launch"]?.GetValue<string>() == launch);
            if (entry is not null)
            {
                return entry;
            }

            if (process is { HasExited: true })
            {
                return null;
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        return null;
    }
}
