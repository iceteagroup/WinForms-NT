// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;

namespace WinFormsNT.Run.Serve;

/// <summary>
///  Where an application started with the remote backend (WINFORMS_NT_PLATFORM=remote: winforms-nt run --platform
///  remote, winforms-nt serve; docs/REMOTE.md) finds it:
///  <list type="bullet">
///   <item>A compiled Windows build (winforms-nt run with the compat directory): System.Windows.Forms.Remote.dll of the
///   compat directory, loaded by name with the rest of WinForms-NT.</item>
///   <item>An application built on WinForms-NT: its own copy (the WinForms-NT package ships it; a reference, or the DLL
///   next to it). Else the compat directory's copy, as a startup hook (DOTNET_STARTUP_HOOKS): the runtime loads it before
///   the application's Main and it answers WinForms-NT's request for System.Windows.Forms.Remote by name. That copy is
///   built against the runner's WinForms-NT and uses its internals, so it serves applications built on the same
///   WinForms-NT.</item>
///  </list>
/// </summary>
internal static class RemoteBackend
{
    /// <summary>The short name of the backend (WINFORMS_NT_PLATFORM).</summary>
    internal const string Platform = "remote";

    /// <summary>The assembly of the backend.</summary>
    internal const string AssemblyName = "System.Windows.Forms.Remote";

    internal const string FileName = AssemblyName + ".dll";

    /// <summary>The runner's copy of the backend, in its compat directory, or null.</summary>
    internal static string? RunnerCopy(string compat)
    {
        string path = Path.Combine(compat, FileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    ///  Whether a WinForms-NT application has the backend itself: its deps.json lists it (the runtime finds it by name)
    ///  or the DLL is next to it (WinForms-NT loads System.Windows.Forms.&lt;Name&gt; from the application's folder).
    /// </summary>
    internal static bool ShippedWith(string assembly)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(assembly))!;
        if (File.Exists(Path.Combine(folder, FileName)))
        {
            return true;
        }

        string deps = Path.ChangeExtension(assembly, ".deps.json");
        try
        {
            if (!File.Exists(deps))
            {
                return false;
            }

            // A project reference ("System.Windows.Forms.Remote/1.0.0") or a package's runtime file (".../System.Windows.Forms.Remote.dll").
            string text = File.ReadAllText(deps);
            return text.Contains($"\"{AssemblyName}/", StringComparison.Ordinal) || text.Contains($"/{FileName}\"", StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    ///  Checks that an application can get the backend, before it is started: null when it can, else why not.
    /// </summary>
    internal static string? Missing(string assembly, bool winFormsNT, string compat)
    {
        if (RunnerCopy(compat) is not null || (winFormsNT && ShippedWith(assembly)))
        {
            return null;
        }

        return winFormsNT
            ? $"'{Path.GetFileName(assembly)}' has no {FileName} (reference the backend, or ship it next to the application), and the compat directory '{compat}' has none either."
            : $"the compat directory '{compat}' has no {FileName}: build tools/winforms-nt again, or pass --compat <dir> (or set WINFORMS_NT_COMPAT).";
    }

    /// <summary>
    ///  The start of a WinForms-NT application with the remote backend: WINFORMS_NT_PLATFORM=remote, and the runner's
    ///  copy as a startup hook when the application does not have its own. A Windows build needs neither: winforms-nt
    ///  run loads the backend from the compat directory (only the variable is set, by the caller).
    /// </summary>
    internal static void Prepare(ProcessStartInfo start, string assembly, string compat)
    {
        start.Environment["WINFORMS_NT_PLATFORM"] = Platform;
        if (ShippedWith(assembly) || RunnerCopy(compat) is not { } hook)
        {
            return;
        }

        string? hooks = start.Environment.TryGetValue("DOTNET_STARTUP_HOOKS", out string? existing) ? existing : null;
        start.Environment["DOTNET_STARTUP_HOOKS"] = string.IsNullOrEmpty(hooks) ? hook : hooks + Path.PathSeparator + hook;
    }
}
