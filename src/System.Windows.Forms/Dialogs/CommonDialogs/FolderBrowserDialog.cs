// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing.Design;

namespace System.Windows.Forms;

/// <summary>
///  Represents a common dialog box that allows the user to choose a folder.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the system's folder picker where the platform has one (Windows, macOS, Linux with the XDG desktop
///   portal, Android, iOS) while <see cref="NativeUI.Dialogs"/> is <see cref="NativeUIMode.Native"/>
///   (the default); otherwise the Vista-style folder picker, as a managed form (the file dialog form in folder mode).
///   <see cref="RootFolder"/> is the starting folder when neither <see cref="InitialDirectory"/> nor
///   <see cref="SelectedPath"/> is set; <see cref="ClientGuid"/>, <see cref="AddToRecent"/> and
///   <see cref="AutoUpgradeEnabled"/> have no effect.
///  </para>
/// </remarks>
[DefaultEvent(nameof(HelpRequest))]
[DefaultProperty(nameof(SelectedPath))]
[Designer($"System.Windows.Forms.Design.FolderBrowserDialogDesigner, {Assemblies.SystemDesign}"),]
[SRDescription(nameof(SR.DescriptionFolderBrowserDialog))]
public sealed class FolderBrowserDialog : CommonDialog
{
    private Environment.SpecialFolder _rootFolder;
    private string _descriptionText;
    private string[] _selectedPaths;
    private string _initialDirectory;

    /// <summary>
    ///  Initializes a new instance of the <see cref="FolderBrowserDialog"/> class.
    /// </summary>
    public FolderBrowserDialog()
    {
        Reset();
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box adds the folder being selected to the recent
    ///  documents list. WinForms-NT: no effect.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FolderBrowserDialogAddToRecent))]
    public bool AddToRecent { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog will be automatically upgraded. WinForms-NT: no effect.
    /// </summary>
    [DefaultValue(true)]
    public bool AutoUpgradeEnabled { get; set; } = true;

    /// <summary>
    ///  Overrides the <see cref="CommonDialog.HelpRequest"/> property.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? HelpRequest
    {
        add => base.HelpRequest += value;
        remove => base.HelpRequest -= value;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the user can select multiple folders.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FolderBrowserDialogMultiSelectDescr))]
    public bool Multiselect { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the OK button requires an interaction.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FolderBrowserDialogOkRequiresInteraction))]
    public bool OkRequiresInteraction { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether hidden folders are shown.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FolderBrowserDialogShowHiddenFiles))]
    public bool ShowHiddenFiles { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the places of the navigation pane are shown.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FolderBrowserDialogShowPinnedPlaces))]
    public bool ShowPinnedPlaces { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the New Folder button appears in the folder browser dialog box.
    /// </summary>
    [Browsable(true)]
    [DefaultValue(true)]
    [Localizable(false)]
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [SRDescription(nameof(SR.FolderBrowserDialogShowNewFolderButton))]
    public bool ShowNewFolderButton { get; set; }

    /// <summary>
    ///  Gets or sets the GUID to associate with this dialog state. WinForms-NT: no effect.
    /// </summary>
    [Localizable(false)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Guid? ClientGuid { get; set; }

    /// <summary>
    ///  Gets the directory path of the folder the user picked.
    /// </summary>
    [Browsable(true)]
    [DefaultValue("")]
    [Editor($"System.Windows.Forms.Design.SelectedPathEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
    [Localizable(true)]
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [SRDescription(nameof(SR.FolderBrowserDialogSelectedPath))]
    [AllowNull]
    [Design.DesignerActionList]
    public string SelectedPath
    {
        get => _selectedPaths.Length > 0 ? _selectedPaths[0] : string.Empty;
        set => _selectedPaths = value is not null ? [value] : [];
    }

    /// <summary>
    ///  WinForms-NT: the URI of the folder chosen with the native picker of a mobile platform (an Android
    ///  <c>content://</c> tree URI, with a persisted read/write grant), or <see langword="null"/>. <see cref="SelectedPath"/>
    ///  is the file system path of that folder when it has one the app can read (primary storage), else the URI.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? SelectedUri { get; private set; }

    /// <summary>
    ///  Gets the directory paths of the folders the user picked.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.FolderBrowserDialogSelectedPathsDescr))]
    public string[] SelectedPaths => _selectedPaths.Length > 0 ? (string[])_selectedPaths.Clone() : [];

    /// <summary>
    ///  Gets or sets the initial directory displayed by the folder browser dialog.
    /// </summary>
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [DefaultValue("")]
    [Editor("System.Windows.Forms.Design.InitialDirectoryEditor, System.Windows.Forms.Design, Version=6.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", typeof(UITypeEditor))]
    [SRDescription(nameof(SR.FDinitialDirDescr))]
    [AllowNull]
    public string InitialDirectory
    {
        get => _initialDirectory;
        set => _initialDirectory = value ?? string.Empty;
    }

    /// <summary>
    ///  Gets or sets the root folder where the browsing starts from.
    /// </summary>
    [Browsable(true)]
    [DefaultValue(Environment.SpecialFolder.Desktop)]
    [Localizable(false)]
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [SRDescription(nameof(SR.FolderBrowserDialogRootFolder))]
    [TypeConverter(typeof(SpecialFolderEnumConverter))]
    public Environment.SpecialFolder RootFolder
    {
        get => _rootFolder;
        set => _rootFolder = value;
    }

    /// <summary>
    ///  Gets or sets a description to show above the folders. Also used as the title of the dialog when
    ///  <see cref="UseDescriptionForTitle"/> is set.
    /// </summary>
    [Browsable(true)]
    [DefaultValue("")]
    [Localizable(true)]
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [SRDescription(nameof(SR.FolderBrowserDialogDescription))]
    [AllowNull]
    public string Description
    {
        get => _descriptionText;
        set => _descriptionText = value ?? string.Empty;
    }

    /// <summary>
    ///  Gets or sets a value that indicates whether to use the value of the <see cref="Description"/> property as
    ///  the dialog title.
    /// </summary>
    [Browsable(true)]
    [DefaultValue(false)]
    [Localizable(true)]
    [SRCategory(nameof(SR.CatFolderBrowsing))]
    [SRDescription(nameof(SR.FolderBrowserDialogUseDescriptionForTitle))]
    public bool UseDescriptionForTitle { get; set; }

    /// <summary>
    ///  Resets all properties to their default values.
    /// </summary>
    [MemberNotNull(nameof(_descriptionText))]
    [MemberNotNull(nameof(_selectedPaths))]
    [MemberNotNull(nameof(_initialDirectory))]
    public override void Reset()
    {
        _rootFolder = Environment.SpecialFolder.Desktop;
        _descriptionText = string.Empty;
        _selectedPaths = [];
        _initialDirectory = string.Empty;
        ShowNewFolderButton = true;
        ShowPinnedPlaces = true;
        AddToRecent = true;
        Multiselect = false;
        OkRequiresInteraction = false;
        ShowHiddenFiles = false;
        ClientGuid = null;
    }

    /// <summary>
    ///  Displays the folder picker.
    /// </summary>
    protected override bool RunDialog(IntPtr hwndOwner)
    {
        // Mobile platforms: the system folder picker (Android ACTION_OPEN_DOCUMENT_TREE).
        if (NTSystemPicker is { } picker)
        {
            Devices.FileResult? folder = Devices.NTDeviceTasks.Wait(Devices.NTDeviceTasks.OnUIThread(picker.PickFolderAsync(Description), null));
            if (folder is null)
            {
                return false;
            }

            _selectedPaths = [folder.FullPath];
            SelectedUri = folder.ContentUri;
            return true;
        }

        // Desktop platforms: the system's folder picker.
        if (NTSystemDialogs is { } dialogs)
        {
            Platform.PlatformSystemFileResult? result = NTShowSystemDialog(dialogs, NTSystemRequest(), out bool ended);
            if (ended)
            {
                return false;
            }

            if (NTCompleteSystemDialog(result) is bool chosen)
            {
                return chosen;
            }
        }

        return NTRunSession(hwndOwner);
    }

    /// <summary>The request for the system's folder picker: the properties of this dialog.</summary>
    private Platform.PlatformSystemFileRequest NTSystemRequest()
    {
        int flags = (Multiselect ? Platform.PlatformSystemFileRequest.OFN_ALLOWMULTISELECT : 0)
            | (ShowHiddenFiles ? Platform.PlatformSystemFileRequest.OFN_FORCESHOWHIDDEN : 0);
        // As in Windows Forms: the description is the title only with UseDescriptionForTitle (the system pickers have no description line).
        string? title = UseDescriptionForTitle && !string.IsNullOrEmpty(Description) ? Description : null;
        string start = !string.IsNullOrEmpty(InitialDirectory) ? InitialDirectory
            : !string.IsNullOrEmpty(SelectedPath) ? SelectedPath
            : Environment.GetFolderPath(RootFolder);
        return new(Platform.PlatformSystemDialogKind.Folder, title, null, 0, start, null, null, flags);
    }

    /// <summary>Takes the folders chosen in the system's picker: whether any was chosen; null when it could not be shown.</summary>
    private bool? NTCompleteSystemDialog(Platform.PlatformSystemFileResult? result)
    {
        if (result is null)
        {
            return null;
        }

        if (result.FileNames.Length == 0)
        {
            return false;
        }

        _selectedPaths = result.FileNames;
        SelectedUri = null;
        return true;
    }

    private protected override Task<bool>? NTRunDialogAsync()
    {
        if (NTSystemPicker is null && NTSystemDialogs is { } dialogs)
        {
            return Show();

            async Task<bool> Show()
            {
                Platform.PlatformSystemFileResult? result = await NTShowSystemDialogAsync(dialogs, NTSystemRequest()).ConfigureAwait(true);
                return NTCompleteSystemDialog(result) ?? await NTRunSessionAsync()!.ConfigureAwait(true);
            }
        }

        if (NTSystemPicker is { } picker)
        {
            return Pick();

            async Task<bool> Pick()
            {
                Devices.FileResult? folder = await Devices.NTDeviceTasks.OnUIThread(picker.PickFolderAsync(Description), null).ConfigureAwait(true);
                if (folder is null)
                {
                    return false;
                }

                _selectedPaths = [folder.FullPath];
                SelectedUri = folder.ContentUri;
                return true;
            }
        }

        return base.NTRunDialogAsync();
    }

    private protected override NTDialogSession? NTCreateSession()
    {
        SelectedUri = null;
        NTFileDialogForm form = new(this);
        return new NTDialogSession(form, ok =>
        {
            if (!ok)
            {
                return false;
            }

            _selectedPaths = form.NTSelectedFolders;
            return true;
        });
    }
}
