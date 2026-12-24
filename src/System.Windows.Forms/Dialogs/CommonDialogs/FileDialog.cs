// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing.Design;

namespace System.Windows.Forms;

/// <summary>
///  Displays a dialog window from which the user can select a file.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the system's own dialog where the platform has one (the dialogs of Windows, macOS's panels, the
///   desktop's file chooser on Linux through the XDG desktop portal, the document picker of Android and iOS, the
///   browser's file chooser) while <see cref="NativeUI.Dialogs"/> is <see cref="NativeUIMode.Native"/> (the default).
///   Otherwise the dialog is a managed form (<see cref="NTFileDialogForm"/>): places, a folder list, a path box
///   with completion, back/up buttons and the file type box. The validation that comdlg32 did (file and path
///   existence, extensions, overwrite and create prompts) runs in <see cref="NTValidateFileNames"/>, before
///   <see cref="FileOk"/>. <see cref="ClientGuid"/>, <see cref="AutoUpgradeEnabled"/>, <see cref="AddToRecent"/> and
///   <see cref="DereferenceLinks"/> are kept but have no effect.
///  </para>
/// </remarks>
[DefaultEvent(nameof(FileOk))]
[DefaultProperty(nameof(FileName))]
public abstract partial class FileDialog : CommonDialog
{
    private static readonly char[] s_wildcards = ['*', '?'];

    /// <summary>
    ///  Event for the <see cref="FileOk"/> notification.
    /// </summary>
    protected static readonly object EventFileOk = new();

    // OPENFILENAME flags (OFN_*), kept for Options.
    private protected const int OFN_READONLY = 0x00000001;
    private protected const int OFN_OVERWRITEPROMPT = 0x00000002;
    private protected const int OFN_HIDEREADONLY = 0x00000004;
    private protected const int OFN_NOCHANGEDIR = 0x00000008;
    private protected const int OFN_SHOWHELP = 0x00000010;
    private protected const int OFN_NOVALIDATE = 0x00000100;
    private protected const int OFN_ALLOWMULTISELECT = 0x00000200;
    private protected const int OFN_PATHMUSTEXIST = 0x00000800;
    private protected const int OFN_FILEMUSTEXIST = 0x00001000;
    private protected const int OFN_CREATEPROMPT = 0x00002000;
    private protected const int OFN_NOREADONLYRETURN = 0x00008000;
    private protected const int OFN_NOTESTFILECREATE = 0x00010000;
    private protected const int OFN_NODEREFERENCELINKS = 0x00100000;
    private protected const int OFN_DONTADDTORECENT = 0x02000000;
    private protected const int OFN_FORCESHOWHIDDEN = 0x10000000;

    // FILEOPENDIALOGOPTIONS (FOS_*) kept for Options.
    private protected const int FOS_OKBUTTONNEEDSINTERACTION = 0x00200000;
    private protected const int FOS_HIDEPINNEDPLACES = 0x00040000;
    private protected const int FOS_DEFAULTNOMINIMODE = 0x20000000;
    private protected const int FOS_FORCEPREVIEWPANEON = 0x40000000;

    private protected int _fileNameFlags;
    private protected int _dialogOptions;

    private string? _title;
    private string? _initialDirectory;
    private string? _defaultExtension;
    private string[]? _fileNames;
    private string? _filter;
    private readonly FileDialogCustomPlacesCollection _customPlaces = [];

    /// <summary>
    ///  In an inherited class, initializes a new instance of the <see cref="FileDialog"/> class.
    /// </summary>
    internal FileDialog()
    {
        Reset();
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box automatically adds an extension to a file name if the
    ///  user omits the extension.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FDaddExtensionDescr))]
    public bool AddExtension { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box adds the item being opened or saved to the recent
    ///  documents list. WinForms-NT: no effect.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool AddToRecent
    {
        get => !GetOption(OFN_DONTADDTORECENT);
        set => SetOption(OFN_DONTADDTORECENT, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays a warning if the user specifies a file name
    ///  that does not exist.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FDcheckFileExistsDescr))]
    public virtual bool CheckFileExists
    {
        get => GetOption(OFN_FILEMUSTEXIST);
        set => SetOption(OFN_FILEMUSTEXIST, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays a warning if the user specifies a path that
    ///  does not exist.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FDcheckPathExistsDescr))]
    public bool CheckPathExists
    {
        get => GetOption(OFN_PATHMUSTEXIST);
        set => SetOption(OFN_PATHMUSTEXIST, value);
    }

    /// <summary>
    ///  Gets or sets the GUID to associate with this dialog state. WinForms-NT: no effect.
    /// </summary>
    [Localizable(false)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Guid? ClientGuid { get; set; }

    /// <summary>
    ///  Gets or sets the default file extension.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue("")]
    [SRDescription(nameof(SR.FDdefaultExtDescr))]
    [AllowNull]
    public string DefaultExt
    {
        get => _defaultExtension ?? string.Empty;
        set
        {
            string? defaultExt = value;
            if (defaultExt is not null)
            {
                if (defaultExt.StartsWith('.'))
                {
                    defaultExt = defaultExt[1..];
                }
                else if (defaultExt.Length == 0)
                {
                    defaultExt = null;
                }
            }

            _defaultExtension = defaultExt;
        }
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box returns the location of the file referenced by the
    ///  shortcut. WinForms-NT: no effect.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FDdereferenceLinksDescr))]
    public bool DereferenceLinks
    {
        get => !GetOption(OFN_NODEREFERENCELINKS);
        set => SetOption(OFN_NODEREFERENCELINKS, !value);
    }

    /// <summary>The caption of the dialog (the title, or the default Open/Save As title).</summary>
    private protected string DialogCaption => string.IsNullOrEmpty(_title) ? NTDefaultTitle : _title;

    /// <summary>The default caption of the dialog ("Open", "Save As").</summary>
    private protected abstract string NTDefaultTitle { get; }

    /// <summary>Whether the dialog saves a file (Save As) rather than opens one.</summary>
    internal abstract bool NTIsSaveDialog { get; }

    /// <summary>
    ///  Gets or sets a string containing the file name selected in the file dialog box.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue("")]
    [SRDescription(nameof(SR.FDfileNameDescr))]
    [AllowNull]
    [Design.DesignerActionList]
    public string FileName
    {
        get => _fileNames is { } names && names.Length > 0 ? names[0] : string.Empty;
        set => _fileNames = value is not null ? [value] : null;
    }

    /// <summary>
    ///  Gets the file names of all selected files in the dialog box.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.FDFileNamesDescr))]
    [AllowNull]
    public string[] FileNames
    {
        get => _fileNames is not null ? (string[])_fileNames.Clone() : [];
    }

    /// <summary>
    ///  Gets or sets the current file name filter string, which determines the choices that appear in the "Save as
    ///  file type" or "Files of type" box in the dialog box.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue("")]
    [Localizable(true)]
    [SRDescription(nameof(SR.FDfilterDescr))]
    [AllowNull]
    [Design.DesignerActionList]
    public string Filter
    {
        get => _filter ?? string.Empty;
        set
        {
            if (value == _filter)
            {
                return;
            }

            if (!string.IsNullOrEmpty(value))
            {
                int pipeCount = value.AsSpan().Count('|');
                if (pipeCount % 2 == 0)
                {
                    throw new ArgumentException(SR.FileDialogInvalidFilter, nameof(value));
                }
            }
            else
            {
                value = null!;
            }

            _filter = value;
        }
    }

    /// <summary>
    ///  Extracts the file extensions specified by the current file filter into an array of strings. None of the
    ///  extensions contain .'s, and the default extension is first.
    /// </summary>
    private string[] FilterExtensions
    {
        get
        {
            string? filter = _filter;
            List<string> extensions = [];

            if (_defaultExtension is not null)
            {
                extensions.Add(_defaultExtension);
            }

            if (filter is not null)
            {
                string[] tokens = filter.Split('|');

                if ((FilterIndex * 2) - 1 >= tokens.Length)
                {
                    throw new InvalidOperationException(SR.FileDialogInvalidFilterIndex);
                }

                if (FilterIndex > 0)
                {
                    string[] exts = tokens[(FilterIndex * 2) - 1].Split(';');
                    foreach (string ext in exts)
                    {
                        int i = SupportMultiDottedExtensions ? ext.IndexOf('.') : ext.LastIndexOf('.');
                        if (i >= 0)
                        {
                            extensions.Add(ext[(i + 1)..]);
                        }
                    }
                }
            }

            return [.. extensions];
        }
    }

    /// <summary>The filter as (description, patterns) pairs.</summary>
    internal IReadOnlyList<(string Description, string[] Patterns)> NTFilters
    {
        get
        {
            List<(string, string[])> result = [];
            if (string.IsNullOrEmpty(_filter))
            {
                return result;
            }

            string[] tokens = _filter.Split('|');
            for (int i = 0; i + 1 < tokens.Length; i += 2)
            {
                string[] patterns = [.. tokens[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                result.Add((tokens[i], patterns));
            }

            return result;
        }
    }

    /// <summary>
    ///  Gets or sets the index of the filter currently selected in the file dialog box.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(1)]
    [SRDescription(nameof(SR.FDfilterIndexDescr))]
    public int FilterIndex { get; set; }

    /// <summary>
    ///  Gets or sets the initial directory displayed by the file dialog box.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue("")]
    [SRDescription(nameof(SR.FDinitialDirDescr))]
    [Editor("System.Windows.Forms.Design.InitialDirectoryEditor, System.Windows.Forms.Design, Version=6.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", typeof(UITypeEditor))]
    [AllowNull]
    public string InitialDirectory
    {
        get => _initialDirectory ?? string.Empty;
        set => _initialDirectory = value;
    }

    /// <summary>
    ///  Gets the Win32 instance handle for the application. WinForms-NT: zero.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected virtual IntPtr Instance => IntPtr.Zero;

    /// <summary>
    ///  Gets the Win32 common Open File Dialog OFN_* and FOS_* option flags.
    /// </summary>
    protected int Options =>
        (_fileNameFlags & (OFN_READONLY | OFN_HIDEREADONLY | OFN_NOCHANGEDIR | OFN_SHOWHELP | OFN_NOVALIDATE
          | OFN_ALLOWMULTISELECT | OFN_PATHMUSTEXIST | OFN_NODEREFERENCELINKS | OFN_DONTADDTORECENT
          | OFN_NOREADONLYRETURN | OFN_NOTESTFILECREATE | OFN_FORCESHOWHIDDEN))
        | (_dialogOptions & (FOS_OKBUTTONNEEDSINTERACTION | FOS_HIDEPINNEDPLACES | FOS_DEFAULTNOMINIMODE | FOS_FORCEPREVIEWPANEON));

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box restores the current directory before closing.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FDrestoreDirectoryDescr))]
    public bool RestoreDirectory
    {
        get => GetOption(OFN_NOCHANGEDIR);
        set => SetOption(OFN_NOCHANGEDIR, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether whether the Help button is displayed in the file dialog.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FDshowHelpDescr))]
    public bool ShowHelp
    {
        get => GetOption(OFN_SHOWHELP);
        set => SetOption(OFN_SHOWHELP, value);
    }

    /// <summary>
    ///  Gets or sets whether hidden files are shown in the dialog (WinForms-NT: files and folders whose name starts
    ///  with a dot or that have the Hidden attribute).
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FileDialogShowHiddenFilesDescr))]
    public bool ShowHiddenFiles
    {
        get => GetOption(OFN_FORCESHOWHIDDEN);
        set => SetOption(OFN_FORCESHOWHIDDEN, value);
    }

    /// <summary>
    ///  Gets or sets whether def file names with multiple dots are supported for extensions.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FDsupportMultiDottedExtensionsDescr))]
    public bool SupportMultiDottedExtensions { get; set; }

    /// <summary>
    ///  Gets or sets the file dialog box title.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue("")]
    [Localizable(true)]
    [SRDescription(nameof(SR.FDtitleDescr))]
    [AllowNull]
    public string Title
    {
        get => _title ?? string.Empty;
        set => _title = value;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box accepts only valid Win32 file names.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FDvalidateNamesDescr))]
    public bool ValidateNames
    {
        get => !GetOption(OFN_NOVALIDATE);
        set => SetOption(OFN_NOVALIDATE, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog has the newer look. WinForms-NT: always the managed dialog.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    public bool AutoUpgradeEnabled { get; set; } = true;

    /// <summary>
    ///  Gets the custom places of the navigation pane (paths, or the known folder GUIDs WinForms-NT can map).
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public FileDialogCustomPlacesCollection CustomPlaces => _customPlaces;

    /// <summary>
    ///  Gets or sets a value indicating whether the OK button requires an interaction (a selection or typed name).
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FileDialogOkRequiresInteractionDescr))]
    public bool OkRequiresInteraction
    {
        get => (_dialogOptions & FOS_OKBUTTONNEEDSINTERACTION) != 0;
        set => _dialogOptions = value ? _dialogOptions | FOS_OKBUTTONNEEDSINTERACTION : _dialogOptions & ~FOS_OKBUTTONNEEDSINTERACTION;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the places (navigation pane) are shown.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FileDialogShowPinnedPlacesDescr))]
    public bool ShowPinnedPlaces
    {
        get => (_dialogOptions & FOS_HIDEPINNEDPLACES) == 0;
        set => _dialogOptions = !value ? _dialogOptions | FOS_HIDEPINNEDPLACES : _dialogOptions & ~FOS_HIDEPINNEDPLACES;
    }

    /// <summary>
    ///  Occurs when the user clicks on the Open or Save button on a file dialog box.
    /// </summary>
    [SRDescription(nameof(SR.FDfileOkDescr))]
    public event CancelEventHandler FileOk
    {
        add => Events.AddHandler(EventFileOk, value);
        remove => Events.RemoveHandler(EventFileOk, value);
    }

    private protected static bool FileExists(string? fileName)
    {
        try
        {
            return File.Exists(fileName);
        }
        catch (PathTooLongException)
        {
            return false;
        }
    }

    private protected bool GetOption(int option) => (_fileNameFlags & option) != 0;

    private protected void SetOption(int option, bool value)
    {
        if (value)
        {
            _fileNameFlags |= option;
        }
        else
        {
            _fileNameFlags &= ~option;
        }
    }

    /// <summary>
    ///  Defines the common dialog box hook procedure. WinForms-NT: never called.
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) => IntPtr.Zero;

    /// <summary>
    ///  Handles the <see cref="FileOk"/> event.
    /// </summary>
    protected void OnFileOk(CancelEventArgs e)
    {
        CancelEventHandler? handler = (CancelEventHandler?)Events[EventFileOk];
        handler?.Invoke(this, e);
    }

    /// <summary>
    ///  The files chosen in the dialog (full paths) and the filter index: CDN_FILEOK. Adds extensions, validates and
    ///  prompts, raises <see cref="FileOk"/>; returns whether the dialog may close.
    /// </summary>
    internal bool NTDoFileOk(string[] fileNames, int filterIndex)
        => NTDoFileOkCore(fileNames, filterIndex, nonBlocking: false).GetAwaiter().GetResult();

    /// <summary>
    ///  <see cref="NTDoFileOk"/>; with <paramref name="nonBlocking"/> its prompts are shown without a nested loop and
    ///  the task completes when the user has answered them.
    /// </summary>
    internal async Task<bool> NTDoFileOkCore(string[] fileNames, int filterIndex, bool nonBlocking)
    {
        int saveFilterIndex = FilterIndex;
        string[]? saveFileNames = _fileNames;
        bool ok = false;
        try
        {
            FilterIndex = filterIndex;
            _fileNames = fileNames;
            if (!await ProcessFileNames(_fileNames, nonBlocking).ConfigureAwait(true))
            {
                return false;
            }

            CancelEventArgs ceevent = new();
            try
            {
                OnFileOk(ceevent);
                ok = !ceevent.Cancel;
            }
            catch (Exception e) when (!e.IsCriticalException())
            {
                Application.OnThreadException(e);
            }

            return ok;
        }
        finally
        {
            if (!ok)
            {
                _fileNames = saveFileNames;
                FilterIndex = saveFilterIndex;
            }
        }
    }

    /// <summary>
    ///  Processes the file names: adds the default/filter extension when there is none, then validates them.
    /// </summary>
    private async Task<bool> ProcessFileNames(string[] fileNames, bool nonBlocking)
    {
        string[] extensions = FilterExtensions;
        for (int i = 0; i < fileNames.Length; i++)
        {
            string fileName = fileNames[i];
            if (AddExtension && !Path.HasExtension(fileName))
            {
                bool fileMustExist = CheckFileExists;

                for (int j = 0; j < extensions.Length; j++)
                {
                    ReadOnlySpan<char> currentExtension = Path.GetExtension(fileName.AsSpan());

                    // We don't want to append the extension if it contains wild cards
                    string s = extensions[j].IndexOfAny(s_wildcards) == -1
                        ? $"{fileName[..^currentExtension.Length]}.{extensions[j]}"
                        : fileName[..^currentExtension.Length];

                    if (!fileMustExist || FileExists(s))
                    {
                        fileName = s;
                        break;
                    }
                }

                fileNames[i] = fileName;
            }

            if (ValidateNames && !await NTValidateFileName(fileName, nonBlocking).ConfigureAwait(true))
            {
                return false;
            }

            if (!await PromptUserIfAppropriate(fileName, nonBlocking).ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The checks of comdlg32 for a typed name: valid characters and an existing folder.</summary>
    private async Task<bool> NTValidateFileName(string fileName, bool nonBlocking)
    {
        string name = Path.GetFileName(fileName);
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(s_wildcards) >= 0)
        {
            await MessageBoxWithFocusRestoreCore(
                string.Format(SR.FileDialogInvalidFileName, name),
                DialogCaption,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning,
                nonBlocking).ConfigureAwait(true);
            return false;
        }

        if (CheckPathExists && Path.GetDirectoryName(fileName) is { Length: > 0 } directory && !Directory.Exists(directory))
        {
            await MessageBoxWithFocusRestoreCore(
                string.Format(SR.NTFileDialog_PathNotFound, directory),
                DialogCaption,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning,
                nonBlocking).ConfigureAwait(true);
            return false;
        }

        return true;
    }

    /// <summary>The file dialog's form, the owner of its prompts.</summary>
    private protected Form? NTForm { get; private set; }

    // The prompts of the dialog (file not found, overwrite...) have one implementation: with nonBlocking (the
    // platform cannot block, Application.CanBlock) the message box is awaited; without it the methods run
    // synchronously to their end and return completed tasks.
    private protected async Task<bool> MessageBoxWithFocusRestoreCore(
        string message,
        string caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        bool nonBlocking)
    {
        Form? form = NTForm;
        Control? focus = form?.ActiveControl;
        try
        {
            DialogResult result = nonBlocking
                ? await MessageBox.ShowAsync(form, message, caption, buttons, icon, MessageBoxDefaultButton.Button1, 0).ConfigureAwait(true)
                : MessageBox.Show(form, message, caption, buttons, icon, MessageBoxDefaultButton.Button1, 0);
            return result == DialogResult.Yes;
        }
        finally
        {
            focus?.Focus();
        }
    }

    /// <summary>
    ///  Prompts the user with a <see cref="MessageBox"/> when a file does not exist and <see cref="CheckFileExists"/>
    ///  is set (OpenFileDialog), or before overwriting/creating a file (SaveFileDialog).
    /// </summary>
    private protected virtual async Task<bool> PromptUserIfAppropriate(string fileName, bool nonBlocking)
    {
        if (GetOption(OFN_FILEMUSTEXIST) && !FileExists(fileName))
        {
            await MessageBoxWithFocusRestoreCore(
                string.Format(SR.FileDialogFileNotFound, fileName),
                DialogCaption,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning,
                nonBlocking).ConfigureAwait(true);
            return false;
        }

        return true;
    }

    /// <summary>
    ///  Resets all properties to their default values.
    /// </summary>
    public override void Reset()
    {
        _fileNameFlags = OFN_HIDEREADONLY | OFN_PATHMUSTEXIST;
        _dialogOptions = 0;
        AddExtension = true;
        _title = null;
        _initialDirectory = null;
        _defaultExtension = null;
        _fileNames = null;
        _filter = null;
        FilterIndex = 1;
        SupportMultiDottedExtensions = false;
        _customPlaces.Clear();
        ClientGuid = null;
    }

    /// <summary>
    ///  Shows the managed file dialog.
    /// </summary>
#pragma warning disable CA1725 // Parameter names should match base declaration - shipped and documented with this casing
    protected override bool RunDialog(IntPtr hWndOwner)
#pragma warning restore CA1725
    {
        // Mobile platforms: the system document picker (see FileDialog.NT.Native.cs).
        if (NTNativePicker is { } picker)
        {
            return NTRunNativeDialog(picker);
        }

        // Desktop platforms: the system's Open or Save dialog (see FileDialog.NT.Native.cs).
        if (NTRunSystemDialog() is bool chosen)
        {
            return chosen;
        }

        return NTRunSession(hWndOwner);
    }

    private protected override Task<bool>? NTRunDialogAsync()
        => NTNativePicker is { } picker ? NTRunNativeDialogAsync(picker)
            : NTRunSystemDialogAsync() ?? base.NTRunDialogAsync();

    private protected override NTDialogSession? NTCreateSession()
    {
        _ntNativeResults = null;

        // Like the Vista dialog, the current directory is never changed (RestoreDirectory has nothing to restore).
        NTFileDialogForm form = new(this);
        NTForm = form;
        return new NTDialogSession(
            form,
            ok =>
            {
                if (ok)
                {
                    // The shell adds the chosen files to its recent documents: WinForms-NT to its recently used list.
                    AutoCompleteHistory.NTAddRecentFiles(_fileNames);
                }

                return ok;
            },
            () => NTForm = null);
    }

    /// <summary>
    ///  Provides a string version of this object.
    /// </summary>
    public override string ToString() => $"{base.ToString()}: Title: {Title}, FileName: {FileName}";
}
