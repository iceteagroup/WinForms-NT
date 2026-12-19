using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace WinFormsNT.Run;

/// <summary>
///  The context a compiled application runs in. Assemblies are found by simple name; versions and public key tokens
///  of the references are not compared (a reference to System.Windows.Forms, Version=8.0.0.0,
///  PublicKeyToken=b77a5c561934e089 binds to WinForms-NT's System.Windows.Forms whatever its version):
///  1. the compat directory: WinForms-NT, SDM, the facades, the packages of the Windows Desktop framework;
///  2. the launcher's runtime (Microsoft.NETCore.App), also when a self-contained application carries its own copy;
///  3. the application: its deps.json (AssemblyDependencyResolver), then its folder.
/// </summary>
internal sealed class CompatLoadContext : AssemblyLoadContext
{
    private readonly string _applicationDirectory;
    private readonly string _compat;
    private readonly bool _verbose;
    private readonly AssemblyDependencyResolver? _resolver;
    private readonly Dictionary<string, string> _compatAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _runtimeAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private readonly string[] _runtimeIdentifiers;

    public CompatLoadContext(string applicationPath, string compat, bool verbose)
        : base("WinForms-NT application")
    {
        _applicationDirectory = Path.GetDirectoryName(applicationPath)!;
        _compat = compat;
        _verbose = verbose;
        try
        {
            _resolver = new AssemblyDependencyResolver(applicationPath);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // No usable deps.json (or a framework the host cannot resolve): the application folder is probed.
            Log($"no dependency resolver for the application ({ex.Message.Split('\n')[0]}); probing its folder");
        }

        string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsLinux() ? "linux" : "unix";
        string architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        _runtimeIdentifiers = OperatingSystem.IsWindows()
            ? [RuntimeInformation.RuntimeIdentifier, $"win-{architecture}", "win"]
            : [RuntimeInformation.RuntimeIdentifier, $"{os}-{architecture}", os, "unix"];

        // The platform's build of a package (runtimes/<rid>/lib/<tfm>) wins over the neutral one.
        foreach (string file in Directory.GetFiles(compat, "*.dll"))
        {
            _compatAssemblies[Path.GetFileNameWithoutExtension(file)] = file;
        }

        foreach (string rid in _runtimeIdentifiers.Reverse())
        {
            string lib = Path.Combine(compat, "runtimes", rid, "lib");
            if (!Directory.Exists(lib))
            {
                continue;
            }

            foreach (string tfm in Directory.GetDirectories(lib).OrderBy(TfmOrder))
            {
                foreach (string file in Directory.GetFiles(tfm, "*.dll"))
                {
                    _compatAssemblies[Path.GetFileNameWithoutExtension(file)] = file;
                }
            }
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trusted)
        {
            foreach (string path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                _runtimeAssemblies.Add(Path.GetFileNameWithoutExtension(path));
            }
        }

        // The launcher is not something an application may bind to.
        _runtimeAssemblies.Remove(typeof(Program).Assembly.GetName().Name!);
    }

    private static int TfmOrder(string directory)
    {
        string name = Path.GetFileName(directory);
        return name.StartsWith("net", StringComparison.Ordinal) && float.TryParse(name[3..], System.Globalization.CultureInfo.InvariantCulture, out float version)
            ? (int)(version * 10)
            : 0;
    }

    private void Log(string message)
    {
        if (_verbose)
        {
            Console.Error.WriteLine("winforms-nt: " + message);
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        string? path = Find(assemblyName, out string source);
        if (path is null)
        {
            Log($"{assemblyName} -> {source}");
            return null;
        }

        Log($"{assemblyName} -> {source}: {path}");
        return LoadFromAssemblyPath(path);
    }

    private string? Find(AssemblyName assemblyName, out string source)
    {
        string name = assemblyName.Name!;
        if (!string.IsNullOrEmpty(assemblyName.CultureName))
        {
            // A satellite assembly: <culture>/<name>.dll of the compat directory or of the application.
            foreach (string directory in new[] { _compat, _applicationDirectory })
            {
                string satellite = Path.Combine(directory, assemblyName.CultureName, name + ".dll");
                if (File.Exists(satellite))
                {
                    source = directory == _compat ? "compat" : "application";
                    return satellite;
                }
            }

            source = "no satellite assembly";
            return _resolver?.ResolveAssemblyToPath(assemblyName);
        }

        if (_compatAssemblies.TryGetValue(name, out string? path))
        {
            source = "compat";
            return path;
        }

        if (_runtimeAssemblies.Contains(name))
        {
            source = "runtime";
            return null;
        }

        path = _resolver?.ResolveAssemblyToPath(assemblyName);
        if (path is not null)
        {
            source = "application (deps.json)";
            return path;
        }

        foreach (string extension in new[] { ".dll", ".exe" })
        {
            path = Path.Combine(_applicationDirectory, name + extension);
            if (File.Exists(path))
            {
                source = "application";
                return path;
            }
        }

        source = "not found (default context)";
        return null;
    }

    /// <summary>The default context asks for an assembly it does not have: the application's context may.</summary>
    public Assembly? LoadForDefault(AssemblyName assemblyName)
    {
        if (Find(assemblyName, out _) is null)
        {
            return null;
        }

        try
        {
            return LoadFromAssemblyName(assemblyName);
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        string? path = _resolver?.ResolveUnmanagedDllToPath(unmanagedDllName);
        if (path is null)
        {
            // The native libraries of the compat directory's packages (SDL3): runtimes/<rid>/native.
            string[] names = OperatingSystem.IsWindows()
                ? [unmanagedDllName, unmanagedDllName + ".dll"]
                : OperatingSystem.IsMacOS()
                    ? [unmanagedDllName, unmanagedDllName + ".dylib", "lib" + unmanagedDllName + ".dylib"]
                    : [unmanagedDllName, unmanagedDllName + ".so", "lib" + unmanagedDllName + ".so"];
            foreach (string directory in _runtimeIdentifiers.Select(rid => Path.Combine(_compat, "runtimes", rid, "native")).Append(_applicationDirectory))
            {
                foreach (string name in names)
                {
                    string candidate = Path.Combine(directory, name);
                    if (File.Exists(candidate))
                    {
                        path = candidate;
                        break;
                    }
                }

                if (path is not null)
                {
                    break;
                }
            }
        }

        if (path is null)
        {
            return IntPtr.Zero;
        }

        Log($"native {unmanagedDllName} -> {path}");
        return LoadUnmanagedDllFromPath(path);
    }
}
