// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Represents a common dialog box that displays the control that allows the user to open a file.
/// </summary>
[SRDescription(nameof(SR.DescriptionOpenFileDialog))]
public sealed class OpenFileDialog : FileDialog
{
    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays a warning if the user specifies a file name
    ///  that does not exist.
    /// </summary>
    [DefaultValue(true)]
    [SRDescription(nameof(SR.OFDcheckFileExistsDescr))]
    public override bool CheckFileExists
    {
        get => base.CheckFileExists;
        set => base.CheckFileExists = value;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box allows multiple files to be selected.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.OFDmultiSelectDescr))]
    public bool Multiselect
    {
        get => GetOption(OFN_ALLOWMULTISELECT);
        set => SetOption(OFN_ALLOWMULTISELECT, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the read-only check box is selected.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.OFDreadOnlyCheckedDescr))]
    public bool ReadOnlyChecked
    {
        get => GetOption(OFN_READONLY);
        set => SetOption(OFN_READONLY, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog allows read-only files to be selected.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool SelectReadOnly
    {
        get => !GetOption(OFN_NOREADONLYRETURN);
        set => SetOption(OFN_NOREADONLYRETURN, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog shows a preview pane. WinForms-NT: no preview pane.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    public bool ShowPreview
    {
        get => (_dialogOptions & FOS_FORCEPREVIEWPANEON) != 0;
        set => _dialogOptions = value ? _dialogOptions | FOS_FORCEPREVIEWPANEON : _dialogOptions & ~FOS_FORCEPREVIEWPANEON;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog contains a read-only check box.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.OFDshowReadOnlyDescr))]
    public bool ShowReadOnly
    {
        get => !GetOption(OFN_HIDEREADONLY);
        set => SetOption(OFN_HIDEREADONLY, !value);
    }

    /// <summary>
    ///  Opens the file selected by the user with read-only permission. The file name is specified by the
    ///  <see cref="FileDialog.FileName"/> property.
    /// </summary>
    public Stream OpenFile()
    {
        string filename = FileNames[0];
        ArgumentNullException.ThrowIfNull(filename);

        return new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <summary>
    ///  Resets all properties to their default values.
    /// </summary>
    public override void Reset()
    {
        base.Reset();
        SetOption(OFN_FILEMUSTEXIST, true);
    }

    private protected override string NTDefaultTitle => SR.NTFileDialog_OpenTitle;

    internal override bool NTIsSaveDialog => false;

    /// <summary>The read-only check box of the dialog was changed (OFN_READONLY on return).</summary>
    internal void NTSetReadOnlyChecked(bool value) => ReadOnlyChecked = value;

    private protected override async Task<bool> PromptUserIfAppropriate(string fileName, bool nonBlocking)
    {
        if (!await base.PromptUserIfAppropriate(fileName, nonBlocking).ConfigureAwait(true))
        {
            return false;
        }

        // OFN_NOREADONLYRETURN: read-only files cannot be chosen.
        if (!SelectReadOnly && FileExists(fileName) && (File.GetAttributes(fileName) & FileAttributes.ReadOnly) != 0)
        {
            await MessageBoxWithFocusRestoreCore(
                string.Format(SR.NTFileDialog_ReadOnlyFile, Path.GetFileName(fileName)),
                DialogCaption,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning,
                nonBlocking).ConfigureAwait(true);
            return false;
        }

        return true;
    }

    /// <summary>
    ///  Gets the file name and extension for the file selected in the dialog box. The file name does not include
    ///  the path.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SafeFileName => Path.GetFileName(FileName) ?? string.Empty;

    /// <summary>
    ///  Gets an array of file names and extensions for all the selected files in the dialog box. The file names do
    ///  not include the path.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] SafeFileNames
    {
        get
        {
            string[] fullPaths = FileNames;
            if (fullPaths is null || fullPaths.Length == 0)
            {
                return [];
            }

            string[] safePaths = new string[fullPaths.Length];
            for (int i = 0; i < safePaths.Length; ++i)
            {
                safePaths[i] = Path.GetFileName(fullPaths[i]);
            }

            return safePaths;
        }
    }
}
