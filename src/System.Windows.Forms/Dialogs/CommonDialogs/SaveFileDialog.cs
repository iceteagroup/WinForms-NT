// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Represents a common dialog box that allows the user to specify options for saving a file.
/// </summary>
[Designer($"System.Windows.Forms.Design.SaveFileDialogDesigner, {Assemblies.SystemDesign}")]
[SRDescription(nameof(SR.DescriptionSaveFileDialog))]
public sealed class SaveFileDialog : FileDialog
{
    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box verifies if the creation of the specified file will
    ///  be successful. WinForms-NT: the folder must be writable.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool CheckWriteAccess
    {
        get => !GetOption(OFN_NOTESTFILECREATE);
        set => SetOption(OFN_NOTESTFILECREATE, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box prompts the user for permission to create a file if
    ///  the user specifies a file that does not exist.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.SaveFileDialogCreatePrompt))]
    public bool CreatePrompt
    {
        get => GetOption(OFN_CREATEPROMPT);
        set => SetOption(OFN_CREATEPROMPT, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box is shown in expanded mode. WinForms-NT: always.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool ExpandedMode
    {
        get => (_dialogOptions & FOS_DEFAULTNOMINIMODE) != 0;
        set => _dialogOptions = value ? _dialogOptions | FOS_DEFAULTNOMINIMODE : _dialogOptions & ~FOS_DEFAULTNOMINIMODE;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the Save As dialog box displays a warning if the user specifies a
    ///  file name that already exists.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.SaveFileDialogOverWritePrompt))]
    public bool OverwritePrompt
    {
        get => GetOption(OFN_OVERWRITEPROMPT);
        set => SetOption(OFN_OVERWRITEPROMPT, value);
    }

    /// <summary>
    ///  Opens the file with read/write permission selected by the user.
    /// </summary>
    public Stream OpenFile()
    {
        string filename = FileNames[0];
        filename.ThrowIfNullOrEmpty();

        // WinForms-NT: a document chosen with the native picker of a mobile platform is written directly.
        if (NTNativeResult is { } native)
        {
            return native.OpenWrite();
        }

        return new FileStream(filename, FileMode.Create, FileAccess.ReadWrite);
    }

    private Task<bool> PromptFileCreate(string fileName, bool nonBlocking)
        => MessageBoxWithFocusRestoreCore(
            string.Format(SR.FileDialogCreatePrompt, fileName),
            DialogCaption,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            nonBlocking);

    private Task<bool> PromptFileOverwrite(string fileName, bool nonBlocking)
        => MessageBoxWithFocusRestoreCore(
            string.Format(SR.FileDialogOverwritePrompt, fileName),
            DialogCaption,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            nonBlocking);

    private protected override async Task<bool> PromptUserIfAppropriate(string fileName, bool nonBlocking)
    {
        if (!await base.PromptUserIfAppropriate(fileName, nonBlocking).ConfigureAwait(true))
        {
            return false;
        }

        if (GetOption(OFN_OVERWRITEPROMPT) && FileExists(fileName) && !await PromptFileOverwrite(fileName, nonBlocking).ConfigureAwait(true))
        {
            return false;
        }

        if (GetOption(OFN_CREATEPROMPT) && !FileExists(fileName) && !await PromptFileCreate(fileName, nonBlocking).ConfigureAwait(true))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///  Resets all dialog box options to their default values.
    /// </summary>
    public override void Reset()
    {
        base.Reset();
        _dialogOptions |= FOS_DEFAULTNOMINIMODE;
        SetOption(OFN_OVERWRITEPROMPT, true);
    }

    private protected override string NTDefaultTitle => SR.NTFileDialog_SaveAsTitle;

    internal override bool NTIsSaveDialog => true;
}
