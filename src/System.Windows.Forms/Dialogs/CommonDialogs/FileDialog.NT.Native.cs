// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The system document pickers of mobile platforms (IPlatformDevice.FilePicker): Android Storage Access Framework.
public abstract partial class FileDialog
{
    private FileResult[]? _ntNativeResults;

    /// <summary>The native picker for this dialog, or <see langword="null"/> (desktop, or <see cref="CommonDialog.UseNativeDialog"/> off).</summary>
    private IPlatformFilePicker? NTNativePicker
        => NTSystemPicker;

    /// <summary>
    ///  WinForms-NT: the URIs of the documents chosen with the native picker of a mobile platform (Android
    ///  <c>content://</c> URIs), parallel to <see cref="FileNames"/>; empty after the managed dialog.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] ContentUris => _ntNativeResults is { } results ? [.. results.Select(r => r.ContentUri ?? string.Empty)] : [];

    /// <summary>The native result for <see cref="FileName"/>, if it comes from the native picker.</summary>
    internal FileResult? NTNativeResult
        => _ntNativeResults is [FileResult first, ..] && first.FullPath == FileName ? first : null;

    /// <summary>
    ///  Shows the native picker: Open (with the MIME types of the selected filter, multiple selection) or Save (the
    ///  file name proposed from <see cref="FileName"/> and <see cref="DefaultExt"/>). The documents are local files
    ///  (copies, or a file written back to the chosen document); <see cref="FileOk"/> is raised as with the managed dialog.
    /// </summary>
    private bool NTRunNativeDialog(IPlatformFilePicker picker)
        => NTCompleteNativeDialog(NTDeviceTasks.Wait(NTStartNativeDialog(picker)));

    /// <summary>The native picker without blocking (<see cref="CommonDialog.ShowDialogAsync()"/>).</summary>
    private async Task<bool> NTRunNativeDialogAsync(IPlatformFilePicker picker)
        => NTCompleteNativeDialog(await NTStartNativeDialog(picker).ConfigureAwait(true));

    private Task<FileResult[]?> NTStartNativeDialog(IPlatformFilePicker picker)
    {
        IReadOnlyList<string> types = NTMimeTypes.FromFilter(_filter, FilterIndex);
        if (NTIsSaveDialog)
        {
            string name = Path.GetFileName(FileName);
            if (string.IsNullOrEmpty(name))
            {
                name = SR.NTFileDialog_Untitled;
            }

            string? extension = !string.IsNullOrEmpty(DefaultExt) ? DefaultExt.TrimStart('.') : FilterExtensions.FirstOrDefault(e => !e.Contains('*'));
            if (AddExtension && !Path.HasExtension(name) && !string.IsNullOrEmpty(extension))
            {
                name += "." + extension;
            }

            string type = Path.HasExtension(name) ? NTMimeTypes.FromFileName(name) : types[0];
            if (type == NTMimeTypes.Any)
            {
                type = NTMimeTypes.Binary;
            }

            return Save(NTDeviceTasks.OnUIThread(
                picker.SaveAsync(new PlatformFileSaveRequest { Title = _title, SuggestedName = name, ContentType = type }), null));
        }

        return Open(NTDeviceTasks.OnUIThread(
            picker.OpenAsync(new PlatformFileOpenRequest { Title = _title, ContentTypes = types, Multiple = GetOption(OFN_ALLOWMULTISELECT) }), null));

        static async Task<FileResult[]?> Save(Task<FileResult?> task)
            => await task.ConfigureAwait(true) is { } saved ? [saved] : null;

        static async Task<FileResult[]?> Open(Task<IReadOnlyList<FileResult>?> task)
            => await task.ConfigureAwait(true) is { Count: > 0 } opened ? [.. opened] : null;
    }

    private bool NTCompleteNativeDialog(FileResult[]? results)
    {
        if (results is null)
        {
            return false;
        }

        string[]? saveFileNames = _fileNames;
        FileResult[]? saveResults = _ntNativeResults;
        _fileNames = [.. results.Select(r => r.FullPath)];
        _ntNativeResults = results;
        CancelEventArgs e = new();
        try
        {
            OnFileOk(e);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }

        if (e.Cancel)
        {
            _fileNames = saveFileNames;
            _ntNativeResults = saveResults;
            return false;
        }

        return true;
    }
}

// The system's own Open and Save dialogs of the desktop platforms (NativeUI.Dialogs): the dialogs of Windows, macOS's
// NSOpenPanel and NSSavePanel, the desktop's file chooser on Linux (XDG desktop portal).
public abstract partial class FileDialog
{
    /// <summary>The request for the system dialog: the properties of this dialog.</summary>
    private PlatformSystemFileRequest NTSystemRequest()
        => new(NTIsSaveDialog ? PlatformSystemDialogKind.Save : PlatformSystemDialogKind.Open, _title, _filter, FilterIndex, _initialDirectory, FileName, _defaultExtension, _fileNameFlags);

    /// <summary>
    ///  Shows the system's Open or Save dialog when the platform has one: whether files were chosen (and
    ///  <see cref="FileOk"/> not cancelled); null when it was not shown (the managed dialog is shown instead).
    /// </summary>
    private bool? NTRunSystemDialog()
    {
        if (NTSystemDialogs is not { } dialogs)
        {
            return null;
        }

        PlatformSystemFileResult? result = NTShowSystemDialog(dialogs, NTSystemRequest(), out bool ended);
        return ended ? false : NTCompleteSystemDialog(result);
    }

    /// <summary>The system dialog without blocking (<see cref="CommonDialog.ShowDialogAsync()"/>); null when the platform has none.</summary>
    private Task<bool>? NTRunSystemDialogAsync()
    {
        if (NTSystemDialogs is not { } dialogs)
        {
            return null;
        }

        return Run(this, dialogs);

        static async Task<bool> Run(FileDialog dialog, IPlatformSystemFileDialogs dialogs)
        {
            PlatformSystemFileResult? result = await dialog.NTShowSystemDialogAsync(dialogs, dialog.NTSystemRequest()).ConfigureAwait(true);
            return dialog.NTCompleteSystemDialog(result) ?? await dialog.NTRunSessionAsync()!.ConfigureAwait(true);
        }
    }

    /// <summary>
    ///  Takes the names chosen in the system dialog and raises <see cref="FileOk"/>: whether files were chosen; null
    ///  when the dialog could not be shown.
    /// </summary>
    private bool? NTCompleteSystemDialog(PlatformSystemFileResult? result)
    {
        if (result is null)
        {
            return null;
        }

        if (result.FileNames.Length == 0)
        {
            return false;
        }

        string[] names = result.FileNames;
        if (NTIsSaveDialog && AddExtension && names.Length == 1 && !Path.HasExtension(names[0]))
        {
            // The file choosers of macOS and Linux do not add the extension of the filter.
            string? extension = !string.IsNullOrEmpty(DefaultExt) ? DefaultExt.TrimStart('.')
                : NTFilterExtension(result.FilterIndex);
            if (!string.IsNullOrEmpty(extension))
            {
                names = [names[0] + "." + extension];
            }
        }

        string[]? saveFileNames = _fileNames;
        int saveFilterIndex = FilterIndex;
        _fileNames = names;
        _ntNativeResults = null;
        if (result.FilterIndex > 0)
        {
            FilterIndex = result.FilterIndex;
        }

        CancelEventArgs e = new();
        try
        {
            OnFileOk(e);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }

        if (e.Cancel)
        {
            _fileNames = saveFileNames;
            FilterIndex = saveFilterIndex;
            return false;
        }

        return true;
    }

    /// <summary>The first extension of the filter at <paramref name="filterIndex"/> (one-based) without wildcards, or null.</summary>
    private string? NTFilterExtension(int filterIndex)
    {
        IReadOnlyList<(string Description, string[] Patterns)> filters = NTFilters;
        int index = (filterIndex > 0 ? filterIndex : FilterIndex) - 1;
        if (index < 0 || index >= filters.Count)
        {
            return null;
        }

        foreach (string pattern in filters[index].Patterns)
        {
            string extension = Path.GetExtension(pattern).TrimStart('.');
            if (extension.Length > 0 && !extension.Contains('*') && !extension.Contains('?'))
            {
                return extension;
            }
        }

        return null;
    }
}
