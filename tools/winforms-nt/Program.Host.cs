using System.Reflection;
using System.Text.Json;

namespace WinFormsNT.Run;

internal static partial class Program
{
    /// <summary>
    ///  App.runtimeconfig.json: the configProperties become AppContext switches and data (the System.Windows.Forms.*
    ///  switches, BinaryFormatter and clipboard switches...). The frameworks are not loaded: Microsoft.WindowsDesktop.App
    ///  is what the compat directory replaces, and Microsoft.NETCore.App is the launcher's runtime.
    /// </summary>
    private static void ApplyRuntimeConfig(string applicationPath, bool verbose)
    {
        string path = Path.ChangeExtension(applicationPath, ".runtimeconfig.json");
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!document.RootElement.TryGetProperty("runtimeOptions", out JsonElement runtimeOptions))
            {
                return;
            }

            var frameworks = new List<string>();
            foreach (string property in new[] { "framework", "frameworks", "includedFrameworks" })
            {
                if (!runtimeOptions.TryGetProperty(property, out JsonElement element))
                {
                    continue;
                }

                foreach (JsonElement framework in element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().ToArray() : [element])
                {
                    if (framework.TryGetProperty("name", out JsonElement name))
                    {
                        frameworks.Add(name.GetString() + " " + (framework.TryGetProperty("version", out JsonElement version) ? version.GetString() : ""));
                    }
                }
            }

            if (verbose)
            {
                Console.Error.WriteLine(Prefix + "frameworks of the application: " + string.Join(", ", frameworks) + " (running on .NET " + Environment.Version + ")");
            }

            foreach (string framework in frameworks)
            {
                if (framework.StartsWith("Microsoft.AspNetCore.App", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine(Prefix + "the application also needs Microsoft.AspNetCore.App, which the launcher does not load.");
                }
            }

            if (runtimeOptions.TryGetProperty("configProperties", out JsonElement properties))
            {
                foreach (JsonProperty property in properties.EnumerateObject())
                {
                    switch (property.Value.ValueKind)
                    {
                        case JsonValueKind.True:
                        case JsonValueKind.False:
                            AppContext.SetSwitch(property.Name, property.Value.GetBoolean());
                            break;
                        case JsonValueKind.String:
                            string text = property.Value.GetString()!;
                            AppContext.SetData(property.Name, text);
                            if (bool.TryParse(text, out bool flag))
                            {
                                AppContext.SetSwitch(property.Name, flag);
                            }

                            break;
                        case JsonValueKind.Number:
                            AppContext.SetData(property.Name, property.Value.GetRawText());
                            break;
                    }

                    if (verbose)
                    {
                        Console.Error.WriteLine(Prefix + $"runtimeconfig: {property.Name} = {property.Value.GetRawText()}");
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine(Prefix + $"{path}: {ex.Message}");
        }
    }

    /// <summary>
    ///  Environment.GetCommandLineArgs() (My.Application.CommandLineArgs, Environment.CommandLine) of the application:
    ///  itself and its own arguments, not the launcher's. The runtime keeps them in a private field that its hosts
    ///  set; without it the application sees the launcher's command line.
    /// </summary>
    private static void SetCommandLine(string[] commandLine)
    {
        try
        {
            MethodInfo? method = typeof(Environment).GetMethod("SetCommandLineArgs", BindingFlags.NonPublic | BindingFlags.Static, [typeof(string[])]);
            if (method is not null)
            {
                method.Invoke(null, [commandLine]);
                return;
            }

            // The field GetCommandLineArgs returns a copy of, when the runtime has no setter.
            typeof(Environment).GetField("s_commandLineArgs", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, commandLine);
        }
        catch (Exception ex) when (ex is TargetInvocationException or AmbiguousMatchException or FieldAccessException or ArgumentException)
        {
        }
    }
}
