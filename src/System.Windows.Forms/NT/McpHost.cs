// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms;

/// <summary>
///  Where System.Windows.Forms meets its MCP agent (docs/MCP.md), which lives in the assembly System.Windows.Forms.Mcp.
///  The agent registers itself here when its assembly is used (<c>Application.EnableMcp</c>). An application that does
///  not call it is still driven when it is asked to from outside: <c>WINFORMS_NT_MCP</c>, or an option of the runner on
///  the command line (<c>--script</c>, <c>--do</c>, <c>--shot</c>...; docs/RUNNER.md). Then the assembly is loaded by
///  name, when the application has it (the WinForms-NT package ships it). Nothing of the agent is loaded otherwise.
/// </summary>
internal static class McpHost
{
    private const string FeatureSwitch = "System.Windows.Forms.Mcp.IsSupported";

    private const string ScriptsSwitch = "System.Windows.Forms.Scripts.IsSupported";

    private const string AgentType = "System.Windows.Forms.Mcp.McpAgent";

    private const string AgentAssembly = "System.Windows.Forms.Mcp";

    /// <summary>Whether the agent can be part of the application (MSBuild property WinFormsNtMcp=false: trimmed away).</summary>
    [FeatureSwitchDefinition(FeatureSwitch)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(FeatureSwitch, out bool supported) || supported;

    /// <summary>The agent's: the platform was created (set by the agent when its assembly is used).</summary>
    internal static Action? PlatformReady { get; set; }

    /// <summary>The agent's: whether the file dialogs show the managed dialog, which an agent can work.</summary>
    internal static Func<bool>? ManagedDialogs { get; set; }

    /// <summary>Whether the file dialogs show the managed dialog instead of the system picker: an agent drives them.</summary>
    internal static bool UsesManagedDialogs => ManagedDialogs?.Invoke() == true;

    /// <summary>The platform was created: the agent starts when it is enabled or asked for (loaded first when needed).</summary>
    internal static void OnPlatformReady()
    {
        if (!IsSupported)
        {
            return;
        }

        if (PlatformReady is null && IsRequested())
        {
            Load();
        }

        PlatformReady?.Invoke();
    }

    /// <summary>WINFORMS_NT_MCP is set, or the command line has an option of the runner.</summary>
    private static bool IsRequested()
    {
        string? variable = Environment.GetEnvironmentVariable("WINFORMS_NT_MCP")?.Trim();
        if (!string.IsNullOrEmpty(variable) && variable is not ("0" or "false" or "off"))
        {
            return true;
        }

        if (AppContext.TryGetSwitch(ScriptsSwitch, out bool scripts) && !scripts)
        {
            return false;
        }

        string[] arguments = Environment.GetCommandLineArgs();
        for (int i = 1; i < arguments.Length; i++)
        {
            string argument = arguments[i];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            int equals = argument.IndexOf('=');
            if (argument[2..(equals < 0 ? argument.Length : equals)] is "script" or "do" or "shot" or "out" or "timeout" or "stay")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Loads the agent's assembly by name and runs its type initializer, which registers it here.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "The agent is kept by the dependency below when the application ships it.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicMethods | DynamicallyAccessedMemberTypes.NonPublicConstructors, AgentType, AgentAssembly)]
    private static void Load()
    {
        try
        {
            if (Type.GetType(AgentType + ", " + AgentAssembly, throwOnError: false) is { } agent)
            {
                RuntimeHelpers.RunClassConstructor(agent.TypeHandle);
                return;
            }

            // asked for from outside and not there: say so, rather than an application that ignores what it was asked
            Console.Error.WriteLine("winforms-nt: the MCP agent (System.Windows.Forms.Mcp) is not part of this application: " +
                "WINFORMS_NT_MCP and the options --script, --do and --shot need it (the WinForms-NT package has it; a project " +
                "that references System.Windows.Forms directly references System.Windows.Forms.Mcp too).");
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or TypeInitializationException)
        {
            Console.Error.WriteLine("winforms-nt: the MCP agent (System.Windows.Forms.Mcp) could not be loaded: " + ex.Message);
        }
    }
}
