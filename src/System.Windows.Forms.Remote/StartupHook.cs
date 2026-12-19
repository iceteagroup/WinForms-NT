// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.Loader;

/// <summary>
///  Loads the remote backend into a WinForms-NT application that neither references it nor has it next to it
///  (docs/REMOTE.md, "Applications without the backend"): <c>winforms-nt run --platform remote</c> and
///  <c>winforms-nt serve</c> start the application with <c>DOTNET_STARTUP_HOOKS</c> naming this assembly (the runner's
///  copy, in its compat directory) and <c>WINFORMS_NT_PLATFORM=remote</c>. The
///  runtime runs <see cref="Initialize"/> before the application's Main; it only makes this assembly the answer when
///  WinForms-NT asks for <c>System.Windows.Forms.Remote</c> by name, which the application's own files would not have.
///  Nothing of WinForms-NT is touched here: the application has not started yet.
/// </summary>
internal static class StartupHook
{
    /// <summary>Called by the runtime before Main.</summary>
    public static void Initialize()
    {
        Assembly self = typeof(StartupHook).Assembly;
        string? name = self.GetName().Name;
        AssemblyLoadContext.Default.Resolving += (context, requested) =>
            string.Equals(requested.Name, name, StringComparison.OrdinalIgnoreCase) ? self : null;
    }
}
