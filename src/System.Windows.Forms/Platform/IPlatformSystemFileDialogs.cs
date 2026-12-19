// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>The kind of system dialog: Open, Save, or a folder picker.</summary>
internal enum PlatformSystemDialogKind
{
    Open,
    Save,
    Folder,
}

/// <summary>
///  What a file or folder dialog asks the system's own dialog: the properties of <see cref="FileDialog"/> or
///  <see cref="FolderBrowserDialog"/> as the system dialog takes them. <paramref name="Filter"/> is a WinForms filter
///  (<c>Images|*.png;*.jpg|All Files|*.*</c>), <paramref name="FilterIndex"/> is one-based, <paramref name="Flags"/>
///  are the OFN_ flags of the dialog (a folder picker sets <c>OFN_ALLOWMULTISELECT</c> and <c>OFN_FORCESHOWHIDDEN</c>
///  from its properties).
/// </summary>
internal sealed record PlatformSystemFileRequest(
    PlatformSystemDialogKind Kind,
    string? Title,
    string? Filter,
    int FilterIndex,
    string? InitialDirectory,
    string? FileName,
    string? DefaultExtension,
    int Flags)
{
    internal const int OFN_ALLOWMULTISELECT = 0x00000200;
    internal const int OFN_FORCESHOWHIDDEN = 0x10000000;

    /// <summary>Whether several files or folders can be chosen (never in a Save dialog).</summary>
    public bool Multiselect => Kind != PlatformSystemDialogKind.Save && (Flags & OFN_ALLOWMULTISELECT) != 0;

    /// <summary>Whether hidden files and folders are shown.</summary>
    public bool ShowHidden => (Flags & OFN_FORCESHOWHIDDEN) != 0;

    /// <summary>The pairs of the filter: a description and its patterns (<c>*.png</c>, <c>*.*</c>).</summary>
    public IReadOnlyList<(string Name, string[] Patterns)> Filters
    {
        get
        {
            List<(string, string[])> filters = [];
            if (Kind == PlatformSystemDialogKind.Folder || string.IsNullOrEmpty(Filter))
            {
                return filters;
            }

            string[] parts = Filter.Split('|');
            for (int i = 0; i + 1 < parts.Length; i += 2)
            {
                filters.Add((parts[i], parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
            }

            return filters;
        }
    }

    /// <summary>The file name proposed by a Save dialog (without its folder).</summary>
    public string ProposedName => Kind == PlatformSystemDialogKind.Save && !string.IsNullOrEmpty(FileName) ? Path.GetFileName(FileName) : string.Empty;

    /// <summary>The folder the dialog starts in: <see cref="InitialDirectory"/>, else the folder of <see cref="FileName"/>.</summary>
    public string StartDirectory
        => !string.IsNullOrEmpty(InitialDirectory) ? InitialDirectory
            : !string.IsNullOrEmpty(FileName) && Path.IsPathFullyQualified(FileName) ? Path.GetDirectoryName(FileName) ?? string.Empty
            : string.Empty;
}

/// <summary>The files or folders chosen in the system dialog (none: cancelled) and the filter that was selected.</summary>
internal sealed record PlatformSystemFileResult(string[] FileNames, int FilterIndex);

/// <summary>
///  A desktop platform that shows the system's own Open, Save and folder dialogs (Win32: the dialogs of Windows; macOS:
///  <c>NSOpenPanel</c> and <c>NSSavePanel</c>; Linux: the desktop's file chooser through the XDG desktop portal), used
///  when <see cref="NativeUI.Dialogs"/> is <see cref="NativeUIMode.Native"/>.
/// </summary>
internal interface IPlatformSystemFileDialogs
{
    /// <summary>
    ///  Shows the dialog, owned by <paramref name="owner"/> when there is one. Completes with the chosen names (none:
    ///  cancelled), or with null when the system dialog could not be shown (WinForms-NT's dialog is shown instead). The
    ///  task completes on the UI thread.
    /// </summary>
    Task<PlatformSystemFileResult?> ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request);
}
