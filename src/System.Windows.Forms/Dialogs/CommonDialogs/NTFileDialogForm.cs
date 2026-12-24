// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.IO.Enumeration;

namespace System.Windows.Forms;

/// <summary>
///  The managed file dialog (Open, Save As) and folder picker: back/up/new folder buttons and the path box on top,
///  the places (TreeView) on the left, the folder contents (a ListView: Details by default, Large icons, List or Tiles
///  with the view button, as in Explorer) on the right, the file name and type boxes and the buttons at the bottom.
/// </summary>
internal sealed class NTFileDialogForm : Form
{
    private readonly FileDialog? _fileDialog;
    private readonly FolderBrowserDialog? _folderDialog;
    private readonly bool _multiselect;
    private readonly bool _showHidden;

    private readonly Panel _top = new() { Dock = DockStyle.Top };
    private readonly Panel _bottom = new() { Dock = DockStyle.Bottom };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
    private readonly Label? _description;
    private readonly Button _back = new();
    private readonly Button _up = new();
    private readonly Button? _newFolder;
    private readonly Button _viewButton = new();
    private readonly ContextMenuStrip _viewMenu = new();
    private readonly ComboBox _path = new() { DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TreeView _places = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, HideSelection = false, ShowLines = false, ShowRootLines = true };
    private readonly NTFileList _list = new() { Dock = DockStyle.Fill };
    private readonly Label _nameLabel = new() { AutoSize = true };
    private readonly TextBox _name = new();
    private readonly ComboBox? _type;
    private readonly CheckBox? _readOnly;
    private readonly Button _ok = new();
    private readonly Button _cancel = new();
    private readonly Button? _help;
    private readonly ImageList _icons = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
    private readonly ImageList _largeIcons = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(48, 48) };
    private readonly List<int> _columnKinds = [];

    private readonly Stack<string> _history = new();
    private readonly List<(string Description, string[] Patterns)> _filters = [];
    private string[]? _wildcardFilter;
    private string _directory = string.Empty;
    private int _sortColumn;
    private bool _sortDescending;
    private bool _syncing;
    private bool _compact;

    private const int ColumnName = 0;
    private const int ColumnDate = 1;
    private const int ColumnType = 2;
    private const int ColumnSize = 3;

    internal NTFileDialogForm(FileDialog dialog)
        : this(dialog, null)
    {
    }

    internal NTFileDialogForm(FolderBrowserDialog dialog)
        : this(null, dialog)
    {
    }

    private NTFileDialogForm(FileDialog? fileDialog, FolderBrowserDialog? folderDialog)
    {
        _fileDialog = fileDialog;
        _folderDialog = folderDialog;
        _multiselect = fileDialog is OpenFileDialog { Multiselect: true } || folderDialog is { Multiselect: true };
        _showHidden = fileDialog?.ShowHiddenFiles ?? folderDialog!.ShowHiddenFiles;

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.Sizable;
        SizeGripStyle = NTDialogs.SizeGrip;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        MinimumSize = new Size(L(420), L(320));
        Size = new Size(L(880), L(560));

        Text = fileDialog is not null
            ? (string.IsNullOrEmpty(fileDialog.Title) ? (fileDialog.NTIsSaveDialog ? SR.NTFileDialog_SaveAsTitle : SR.NTFileDialog_OpenTitle) : fileDialog.Title)
            : folderDialog!.UseDescriptionForTitle && folderDialog.Description.Length > 0 ? folderDialog.Description : SR.NTFileDialog_SelectFolderTitle;

        CreateIcons();

        // Top bar: back, up, path box, new folder.
        _top.Height = L(40);
        _top.BackColor = SystemColors.Window;
        _back.Text = "←";
        _up.Text = "↑";
        foreach (Button b in new[] { _back, _up })
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Size = new Size(L(32), L(28));
            b.TabStop = false;
            b.Font = new Font(Font.FontFamily, 11f);
        }

        _back.Click += (s, e) => GoBack();
        _up.Click += (s, e) => GoUp();
        _path.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        _path.AutoCompleteSource = AutoCompleteSource.FileSystemDirectories;
        _path.KeyDown += OnPathKeyDown;
        _path.SelectionChangeCommitted += (s, e) =>
        {
            if (_path.SelectedItem is NTPlace place)
            {
                BeginInvoke(() => Navigate(place.Path));
            }
        };
        _top.Controls.Add(_back);
        _top.Controls.Add(_up);
        _top.Controls.Add(_path);
        _viewButton.Text = "☰";
        _viewButton.FlatStyle = FlatStyle.Flat;
        _viewButton.FlatAppearance.BorderSize = 0;
        _viewButton.TabStop = false;
        _viewButton.AccessibleName = SR.NTFileDialog_View;
        _viewButton.Font = new Font(Font.FontFamily, 11f);
        foreach ((string text, View view) in new[] { (SR.NTFileDialog_ViewDetails, View.Details), (SR.NTFileDialog_ViewLargeIcons, View.LargeIcon), (SR.NTFileDialog_ViewList, View.List), (SR.NTFileDialog_ViewTiles, View.Tile) })
        {
            ToolStripMenuItem item = new(text) { Tag = view };
            item.Click += (s, e) => NTSetView(view);
            _viewMenu.Items.Add(item);
        }

        _viewMenu.Opening += (s, e) =>
        {
            foreach (ToolStripMenuItem item in _viewMenu.Items.OfType<ToolStripMenuItem>())
            {
                item.Checked = (View)item.Tag! == _list.View;
            }
        };
        _viewButton.Click += (s, e) => _viewMenu.Show(_viewButton, new Point(0, _viewButton.Height));
        _top.Controls.Add(_viewButton);
        if (fileDialog?.NTIsSaveDialog == true || folderDialog?.ShowNewFolderButton == true)
        {
            _newFolder = new Button { Text = SR.NTFileDialog_NewFolderButton, AutoSize = false, TabStop = false };
            _newFolder.Click += (s, e) => CreateNewFolder();
            _top.Controls.Add(_newFolder);
        }

        _top.Layout += (s, e) => LayoutTop();

        // Description of the folder picker.
        if (folderDialog is { UseDescriptionForTitle: false, Description.Length: > 0 })
        {
            _description = new Label
            {
                Text = folderDialog.Description,
                Dock = DockStyle.Top,
                Padding = new Padding(L(12), L(8), L(12), L(4)),
                AutoSize = false,
                BackColor = SystemColors.Window,
            };
            _description.Height = TextRenderer.MeasureText(folderDialog.Description, Font, new Size(L(800), 0), TextFormatFlags.WordBreak).Height + L(12);
        }

        // Places and the folder contents.
        _places.ImageList = _icons;
        _places.BackColor = SystemColors.Window;
        _places.BeforeExpand += (s, e) => FillChildren(e.Node!);
        _places.AfterSelect += (s, e) =>
        {
            if (!_syncing && e.Action != TreeViewAction.Unknown && e.Node?.Tag is string path)
            {
                Navigate(path);
            }
        };
        _split.Panel1.Controls.Add(_places);
        _split.Panel2.Controls.Add(_list);
        _split.Panel1.BackColor = SystemColors.Window;
        _split.SplitterWidth = L(4);

        SetupList();

        // Bottom: file name, file type, read-only, buttons.
        _bottom.Height = L(84);
        _nameLabel.Text = folderDialog is not null ? SR.NTFileDialog_FolderLabel : SR.NTFileDialog_FileNameLabel;
        _name.AutoCompleteMode = AutoCompleteMode.Append;
        _name.AutoCompleteSource = folderDialog is not null ? AutoCompleteSource.FileSystemDirectories : AutoCompleteSource.FileSystem;
        _bottom.Controls.Add(_nameLabel);
        _bottom.Controls.Add(_name);
        if (fileDialog is not null)
        {
            _filters.AddRange(fileDialog.NTFilters);
            if (_filters.Count > 0)
            {
                _type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
                foreach ((string description, _) in _filters)
                {
                    _type.Items.Add(description);
                }

                _type.SelectedIndex = Math.Clamp(fileDialog.FilterIndex - 1, 0, _filters.Count - 1);
                _type.SelectedIndexChanged += (s, e) => OnTypeChanged();
                _bottom.Controls.Add(_type);
            }

            if (fileDialog is OpenFileDialog { ShowReadOnly: true } open)
            {
                _readOnly = new CheckBox { Text = SR.NTFileDialog_OpenReadOnly, Checked = open.ReadOnlyChecked, AutoSize = true };
                _bottom.Controls.Add(_readOnly);
            }
        }

        _ok.Text = fileDialog is null ? SR.NTFileDialog_SelectFolderButton : fileDialog.NTIsSaveDialog ? SR.NTFileDialog_SaveButton : SR.NTFileDialog_OpenButton;
        _cancel.Text = SR.NTDialog_Cancel;
        _ok.Click += (s, e) => Accept();
        _cancel.DialogResult = DialogResult.Cancel;
        _bottom.Controls.Add(_ok);
        _bottom.Controls.Add(_cancel);
        if (fileDialog?.ShowHelp == true)
        {
            _help = new Button { Text = SR.NTDialog_Help };
            _help.Click += (s, e) => fileDialog.NTRaiseHelpRequest();
            _bottom.Controls.Add(_help);
        }

        _bottom.Layout += (s, e) => LayoutBottom();
        CancelButton = _cancel;

        Controls.Add(_split);
        if (_description is not null)
        {
            Controls.Add(_description);
        }

        Controls.Add(_top);
        Controls.Add(_bottom);

        // Tab order: path, places, list, name, type, buttons.
        int tab = 0;
        _path.TabIndex = tab++;
        _split.TabIndex = tab++;
        _places.TabIndex = 0;
        _list.TabIndex = 0;
        _bottom.TabIndex = tab++;
        _name.TabIndex = 0;
        if (_type is not null)
        {
            _type.TabIndex = 1;
        }

        if (_readOnly is not null)
        {
            _readOnly.TabIndex = 2;
        }

        _ok.TabIndex = 3;
        _cancel.TabIndex = 4;
        if (_help is not null)
        {
            _help.TabIndex = 5;
        }

        ResumeLayout(false);

        FillPlaces();
        string initialName = fileDialog is not null && fileDialog.FileName.Length > 0 ? Path.GetFileName(fileDialog.FileName) : string.Empty;
        _name.Text = initialName;
        Navigate(GetInitialDirectory(), addToHistory: false);
        if (folderDialog is not null && folderDialog.SelectedPath.Length > 0 && Directory.Exists(folderDialog.SelectedPath))
        {
            SelectEntry(Path.GetFileName(Path.TrimEndingDirectorySeparator(folderDialog.SelectedPath)));
        }

        ActiveControl = _name;
        ApplyScreen(NTDialogs.GetWorkingArea(null));
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    // ---------------------------------------------------------------------------------------------------------------
    // Test accessors
    // ---------------------------------------------------------------------------------------------------------------

    internal string NTCurrentDirectory => _directory;

    internal ListView NTList => _list;

    internal Button NTViewButton => _viewButton;

    internal ContextMenuStrip NTViewMenu => _viewMenu;

    /// <summary>Switches the view of the folder contents (the view button's menu).</summary>
    internal void NTSetView(View view)
    {
        _list.View = view;
        LayoutColumns();
    }

    /// <summary>Selects the entry with the given name.</summary>
    internal void NTSelect(string name, bool extend = false) => SelectEntry(name, extend);

    internal TextBox NTNameBox => _name;

    internal ComboBox NTPathBox => _path;

    internal ComboBox? NTTypeBox => _type;

    internal TreeView NTPlaces => _places;

    internal Button NTOkButton => _ok;

    internal Button NTCancelButton => _cancel;

    internal Button NTBackButton => _back;

    internal Button NTUpButton => _up;

    internal Button? NTNewFolderButton => _newFolder;

    internal bool NTCompact => _compact;

    /// <summary>The names listed, in display order.</summary>
    internal string[] NTListedNames => [.. _list.Items.Cast<ListViewItem>().Select(i => ((FileSystemInfo)i.Tag!).Name)];

    /// <summary>The folders chosen in folder mode.</summary>
    internal string[] NTSelectedFolders { get; private set; } = [];

    internal void NTNavigate(string path) => Navigate(path);

    // ---------------------------------------------------------------------------------------------------------------
    // Setup
    // ---------------------------------------------------------------------------------------------------------------

    private void CreateIcons()
    {
        _icons.Images.Add("folder", StockIcon(StockIconId.Folder));
        _icons.Images.Add("file", StockIcon(StockIconId.DocumentNoAssociation));
        _icons.Images.Add("drive", StockIcon(StockIconId.DriveFixed));
        _icons.Images.Add("computer", StockIcon(StockIconId.DesktopPC));
        _icons.Images.Add("home", StockIcon(StockIconId.Users));
        _icons.Images.Add("removable", StockIcon(StockIconId.DriveRemovable));
        _icons.Images.Add("network", StockIcon(StockIconId.DriveNet));
        _icons.Images.Add("disc", StockIcon(StockIconId.DriveCD));

        _largeIcons.Images.Add("folder", StockIcon(StockIconId.Folder, 48));
        _largeIcons.Images.Add("file", StockIcon(StockIconId.DocumentNoAssociation, 48));

        static Bitmap StockIcon(StockIconId id, int size = 16)
        {
            using Icon icon = SystemIcons.GetStockIcon(id, size);
            return icon.ToBitmap();
        }
    }

    private void SetupList()
    {
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.MultiSelect = _multiselect;
        _list.BorderStyle = BorderStyle.None;
        _list.HeaderStyle = ColumnHeaderStyle.Clickable;
        _list.SmallImageList = _icons;
        _list.LargeImageList = _largeIcons;
        _list.TileSize = new Size(L(260), L(56));
        _list.LabelWrap = true;
        CreateColumns(compact: false);

        _list.ColumnClick += (s, e) => Sort(_columnKinds[e.Column]);
        _list.ItemActivate += (s, e) =>
        {
            if (_list.FocusedItem is { } item)
            {
                Activate(item);
            }
        };
        _list.SelectedIndexChanged += (s, e) => OnSelectionChanged();
        _list.AfterLabelEdit += OnRenameEnded;
        _list.Resize += (s, e) => LayoutColumns();
    }

    /// <summary>
    ///  The columns of the Details view: name, date, type and size (name and date for the folder picker; name and
    ///  size on a phone).
    /// </summary>
    private void CreateColumns(bool compact)
    {
        _columnKinds.Clear();
        _columnKinds.Add(ColumnName);
        if (!compact)
        {
            _columnKinds.Add(ColumnDate);
        }

        if (_folderDialog is null)
        {
            if (!compact)
            {
                _columnKinds.Add(ColumnType);
            }

            _columnKinds.Add(ColumnSize);
        }

        _list.Columns.Clear();
        foreach (int kind in _columnKinds)
        {
            ColumnHeader column = kind switch
            {
                ColumnDate => new ColumnHeader { Text = SR.NTFileDialog_ColumnDateModified, Width = L(140) },
                ColumnType => new ColumnHeader { Text = SR.NTFileDialog_ColumnType, Width = L(130) },
                ColumnSize => new ColumnHeader { Text = SR.NTFileDialog_ColumnSize, Width = L(90), TextAlign = HorizontalAlignment.Right },
                _ => new ColumnHeader { Text = SR.NTFileDialog_ColumnName, Width = L(240) },
            };
            _list.Columns.Add(column);
        }

        LayoutColumns();
    }

    /// <summary>The name column fills the width left by the other columns (DataGridView fill mode of Explorer).</summary>
    private void LayoutColumns()
    {
        if (_list.Columns.Count == 0 || _list.View != View.Details)
        {
            return;
        }

        int others = 0;
        for (int i = 1; i < _list.Columns.Count; i++)
        {
            others += _list.Columns[i].Width;
        }

        int width = _list.ClientSize.Width - others - SystemInformation.VerticalScrollBarWidth - L(2);
        _list.Columns[0].Width = Math.Max(L(120), width);
    }

    /// <summary>The places of the navigation pane (and the path box's list).</summary>
    private void FillPlaces()
    {
        _places.BeginUpdate();
        _places.Nodes.Clear();
        _path.Items.Clear();
        bool showPlaces = _fileDialog?.ShowPinnedPlaces ?? _folderDialog!.ShowPinnedPlaces;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        List<NTPlace> places = [];
        if (showPlaces)
        {
            AddPlace(places, SR.NTFileDialog_PlaceHome, home, "home");
            AddPlace(places, SR.NTFileDialog_PlaceDesktop, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "folder");
            AddPlace(places, SR.NTFileDialog_PlaceDocuments, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "folder");
            AddPlace(places, SR.NTFileDialog_PlaceDownloads, home.Length > 0 ? Path.Combine(home, "Downloads") : string.Empty, "folder");
            AddPlace(places, SR.NTFileDialog_PlacePictures, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "folder");
            AddPlace(places, SR.NTFileDialog_PlaceMusic, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "folder");
            AddPlace(places, SR.NTFileDialog_PlaceVideos, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "folder");
        }

        if (_fileDialog is not null)
        {
            foreach (FileDialogCustomPlace custom in _fileDialog.CustomPlaces)
            {
                if (custom.NTGetPath() is { } path)
                {
                    AddPlace(places, Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } n ? n : path, path, "folder");
                }
            }
        }

        foreach (NTPlace place in places)
        {
            TreeNode node = CreateFolderNode(place.Name, place.Path, place.Icon);
            _places.Nodes.Add(node);
            _path.Items.Add(place);
        }

        // This PC: the drives (on Unix: the root and the mounted media).
        TreeNode computer = new(OperatingSystem.IsWindows() ? SR.NTFileDialog_ThisPC : SR.NTFileDialog_Computer) { ImageKey = "computer", SelectedImageKey = "computer" };
        foreach ((string name, string path, string icon) in GetDrives())
        {
            computer.Nodes.Add(CreateFolderNode(name, path, icon));
            _path.Items.Add(new NTPlace(name, path, icon));
        }

        _places.Nodes.Add(computer);
        computer.Expand();
        _places.EndUpdate();
    }

    private static void AddPlace(List<NTPlace> places, string name, string path, string icon)
    {
        if (!string.IsNullOrEmpty(path) && Directory.Exists(path) && !places.Any(p => string.Equals(p.Path, path, StringComparison.Ordinal)))
        {
            places.Add(new NTPlace(name, path, icon));
        }
    }

    private static IEnumerable<(string Name, string Path, string Icon)> GetDrives()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            drives = [];
        }

        if (!OperatingSystem.IsWindows())
        {
            yield return ("/", "/", "drive");
        }

        foreach (DriveInfo drive in drives)
        {
            string root = drive.RootDirectory.FullName;
            if (!OperatingSystem.IsWindows())
            {
                // Only the user's media (the virtual and system file systems are hidden).
                if (!(root.StartsWith("/media/", StringComparison.Ordinal) || root.StartsWith("/mnt/", StringComparison.Ordinal)
                    || root.StartsWith("/run/media/", StringComparison.Ordinal) || root.StartsWith("/Volumes/", StringComparison.Ordinal)))
                {
                    continue;
                }
            }

            string icon = drive.DriveType switch
            {
                DriveType.Removable => "removable",
                DriveType.Network => "network",
                DriveType.CDRom => "disc",
                _ => "drive",
            };

            string label = root;
            try
            {
                if (drive.IsReady && drive.VolumeLabel.Length > 0 && OperatingSystem.IsWindows())
                {
                    label = $"{drive.VolumeLabel} ({root.TrimEnd('\\')})";
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            yield return (OperatingSystem.IsWindows() ? label : Path.GetFileName(Path.TrimEndingDirectorySeparator(root)), root, icon);
        }
    }

    private static TreeNode CreateFolderNode(string text, string path, string icon)
    {
        TreeNode node = new(text) { Tag = path, ImageKey = icon, SelectedImageKey = icon };
        node.Nodes.Add(new TreeNode(string.Empty));
        return node;
    }

    /// <summary>BeforeExpand: the subfolders of a folder node, read when it is expanded.</summary>
    private void FillChildren(TreeNode node)
    {
        if (node.Tag is not string path || node.Nodes.Count != 1 || node.Nodes[0].Tag is not null || node.Nodes[0].Text.Length > 0)
        {
            return;
        }

        node.Nodes.Clear();
        foreach (DirectoryInfo directory in EnumerateDirectories(path))
        {
            node.Nodes.Add(CreateFolderNode(directory.Name, directory.FullName, "folder"));
        }
    }

    private IEnumerable<DirectoryInfo> EnumerateDirectories(string path)
    {
        List<DirectoryInfo> result = [];
        try
        {
            foreach (DirectoryInfo directory in new DirectoryInfo(path).EnumerateDirectories())
            {
                if (IsVisible(directory))
                {
                    result.Add(directory);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Security.SecurityException)
        {
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    private bool IsVisible(FileSystemInfo info)
    {
        if (_showHidden)
        {
            return true;
        }

        try
        {
            return !info.Name.StartsWith('.') && (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private string GetInitialDirectory()
    {
        string? candidate = null;
        if (_fileDialog is not null)
        {
            candidate = _fileDialog.InitialDirectory;
            if (string.IsNullOrEmpty(candidate) && Path.IsPathRooted(_fileDialog.FileName))
            {
                candidate = Path.GetDirectoryName(_fileDialog.FileName);
            }
        }
        else if (_folderDialog is not null)
        {
            candidate = _folderDialog.InitialDirectory;
            if (string.IsNullOrEmpty(candidate) && _folderDialog.SelectedPath.Length > 0)
            {
                candidate = Directory.Exists(_folderDialog.SelectedPath) ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_folderDialog.SelectedPath)) : null;
            }

            if (string.IsNullOrEmpty(candidate))
            {
                candidate = Environment.GetFolderPath(_folderDialog.RootFolder);
            }
        }

        if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate))
        {
            return Path.GetFullPath(candidate);
        }

        return Environment.CurrentDirectory;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Sizes and places the dialog for the screen: centered, or full screen on a phone.</summary>
    private void ApplyScreen(Rectangle workingArea)
    {
        Control? owner = _fileDialog?.NTOwnerControl ?? _folderDialog?.NTOwnerControl;
        if (owner is not null)
        {
            workingArea = NTDialogs.GetWorkingArea(owner);
        }

        _compact = NTDialogs.IsCompact(workingArea);
        if (_compact)
        {
            // Phone: full screen, no navigation pane (the places are in the path box), name and date only.
            MinimumSize = Size.Empty;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = workingArea;
            _split.Panel1Collapsed = true;
            CreateColumns(compact: true);
            Populate();
            return;
        }

        Size size = Size;
        size.Width = Math.Min(size.Width, workingArea.Width - L(40));
        size.Height = Math.Min(size.Height, workingArea.Height - L(40));
        Size = size;
        _split.SplitterDistance = L(190);
        Rectangle area = owner is { Visible: true } ? owner.Bounds : workingArea;
        int x = area.X + (area.Width - size.Width) / 2;
        int y = area.Y + (area.Height - size.Height) / 2;
        Location = new Point(
            Math.Max(workingArea.X, Math.Min(x, workingArea.Right - size.Width)),
            Math.Max(workingArea.Y, Math.Min(y, workingArea.Bottom - size.Height)));
    }

    private void LayoutTop()
    {
        int h = L(28);
        int y = (_top.Height - h) / 2;
        _back.SetBounds(L(6), y, L(32), h);
        _up.SetBounds(_back.Right + L(2), y, L(32), h);
        int right = _top.ClientSize.Width - L(8);
        if (_newFolder is not null)
        {
            int w = TextRenderer.MeasureText(_newFolder.Text, _newFolder.Font).Width + L(20);
            _newFolder.SetBounds(right - w, y, w, h);
            right = _newFolder.Left - L(8);
        }

        _viewButton.SetBounds(right - L(32), y, L(32), h);
        right = _viewButton.Left - L(4);

        _path.SetBounds(_up.Right + L(8), y + (h - _path.Height) / 2, Math.Max(L(40), right - _up.Right - L(8)), _path.Height);
    }

    private void LayoutBottom()
    {
        int margin = L(12);
        int width = _bottom.ClientSize.Width;
        int rowHeight = Math.Max(_name.Height, L(23));
        int y1 = L(10);
        int labelWidth = TextRenderer.MeasureText(NTDialogs.StripMnemonic(_nameLabel.Text), _nameLabel.Font).Width + L(8);
        int typeWidth = _type is null ? 0 : Math.Min(L(240), width / 3);
        int nameLeft = margin + labelWidth;
        int nameRight = _type is null ? width - margin : width - margin - typeWidth - L(8);
        _nameLabel.Location = new Point(margin, y1 + (rowHeight - _nameLabel.Height) / 2);
        _name.SetBounds(nameLeft, y1, Math.Max(L(40), nameRight - nameLeft), _name.Height);
        _type?.SetBounds(width - margin - typeWidth, y1, typeWidth, _type.Height);

        int y2 = y1 + rowHeight + L(10);
        int buttonWidth = L(88);
        int buttonHeight = L(26);
        int x = width - margin;
        foreach (Button button in new[] { _help, _cancel, _ok })
        {
            if (button is null)
            {
                continue;
            }

            int w = Math.Max(buttonWidth, TextRenderer.MeasureText(NTDialogs.StripMnemonic(button.Text), button.Font).Width + L(24));
            x -= w;
            button.SetBounds(x, y2, w, buttonHeight);
            x -= L(8);
        }

        if (_readOnly is not null)
        {
            _readOnly.Location = new Point(nameLeft, y2 + (buttonHeight - _readOnly.Height) / 2);
        }

        int needed = y2 + buttonHeight + L(12);
        if (_bottom.Height != needed)
        {
            _bottom.Height = needed;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------------------------------------------------

    private void Navigate(string path, bool addToHistory = true)
    {
        string full;
        try
        {
            full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            ShowPathNotFound(path);
            return;
        }

        if (!Directory.Exists(full))
        {
            ShowPathNotFound(path);
            return;
        }

        if (addToHistory && _directory.Length > 0 && !string.Equals(_directory, full, StringComparison.Ordinal))
        {
            _history.Push(_directory);
        }

        _directory = full;
        _wildcardFilter = null;
        _path.Text = full;
        _back.Enabled = _history.Count > 0;
        _up.Enabled = Directory.GetParent(Path.TrimEndingDirectorySeparator(full)) is not null;
        Populate();
        SyncPlaces();
    }

    private void ShowPathNotFound(string path)
    {
        if (IsHandleCreated)
        {
            MessageBox.NTShowOrBegin(this, string.Format(CultureInfo.CurrentCulture, SR.NTFileDialog_CannotFind, path), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void GoBack()
    {
        while (_history.Count > 0)
        {
            string previous = _history.Pop();
            if (Directory.Exists(previous))
            {
                Navigate(previous, addToHistory: false);
                return;
            }
        }

        _back.Enabled = false;
    }

    private void GoUp()
    {
        DirectoryInfo? parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(_directory));
        if (parent is not null)
        {
            string child = Path.GetFileName(Path.TrimEndingDirectorySeparator(_directory));
            Navigate(parent.FullName);
            SelectEntry(child);
        }
    }

    /// <summary>Selects the place (or the drive) that contains the current folder.</summary>
    private void SyncPlaces()
    {
        _syncing = true;
        try
        {
            TreeNode? best = null;
            int bestLength = -1;
            foreach (TreeNode node in AllPlaceNodes(_places.Nodes))
            {
                if (node.Tag is string path && IsSameOrParent(path, _directory) && path.Length > bestLength)
                {
                    best = node;
                    bestLength = path.Length;
                }
            }

            _places.SelectedNode = best;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static IEnumerable<TreeNode> AllPlaceNodes(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            yield return node;
            if (node.IsExpanded)
            {
                foreach (TreeNode child in AllPlaceNodes(node.Nodes))
                {
                    yield return child;
                }
            }
            else if (node.Tag is null)
            {
                // "Computer": its drives.
                foreach (TreeNode child in node.Nodes)
                {
                    yield return child;
                }
            }
        }
    }

    private static bool IsSameOrParent(string parent, string path)
    {
        string p = Path.TrimEndingDirectorySeparator(parent);
        string c = Path.TrimEndingDirectorySeparator(path);
        StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(p, c, comparison))
        {
            return true;
        }

        if (p.Length == 0)
        {
            return c.StartsWith(Path.DirectorySeparatorChar);
        }

        return c.StartsWith(p + Path.DirectorySeparatorChar, comparison) || (p.EndsWith(Path.DirectorySeparatorChar) && c.StartsWith(p, comparison));
    }

    private void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            string text = _path.Text.Trim();
            if (text.Length > 0)
            {
                Navigate(text);
                _list.Focus();
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The folder contents
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The patterns of the selected file type (or the wildcards typed in the name box).</summary>
    private string[] CurrentPatterns
    {
        get
        {
            if (_wildcardFilter is not null)
            {
                return _wildcardFilter;
            }

            if (_type is not null && _type.SelectedIndex >= 0 && _type.SelectedIndex < _filters.Count)
            {
                return _filters[_type.SelectedIndex].Patterns;
            }

            return ["*"];
        }
    }

    private void Populate()
    {
        List<FileSystemInfo> entries = [];
        try
        {
            DirectoryInfo directory = new(_directory);
            foreach (FileSystemInfo info in directory.EnumerateFileSystemInfos())
            {
                if (!IsVisible(info))
                {
                    continue;
                }

                if (info is FileInfo file)
                {
                    if (_folderDialog is not null || !MatchesFilter(file.Name))
                    {
                        continue;
                    }
                }

                entries.Add(info);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Security.SecurityException)
        {
        }

        entries.Sort(Compare);
        _syncing = true;
        try
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            List<ListViewItem> items = new(entries.Count);
            foreach (FileSystemInfo info in entries)
            {
                ListViewItem item = new(info.Name, info is DirectoryInfo ? "folder" : "file") { Tag = info };
                for (int c = 1; c < _columnKinds.Count; c++)
                {
                    item.SubItems.Add(_columnKinds[c] switch
                    {
                        ColumnDate => FormatDate(info),
                        ColumnType => FormatType(info),
                        ColumnSize => info is FileInfo f ? FormatSize(SafeLength(f)) : string.Empty,
                        _ => string.Empty,
                    });
                }

                items.Add(item);
            }

            _list.Items.AddRange([.. items]);
            _list.EndUpdate();
            _list.SelectedIndices.Clear();
            _list.FocusedItem = null;
        }
        finally
        {
            _syncing = false;
        }

        for (int i = 0; i < _list.Columns.Count; i++)
        {
            _list.Columns[i].SortGlyphDirection = _columnKinds[i] == _sortColumn
                ? (_sortDescending ? SortOrder.Descending : SortOrder.Ascending)
                : SortOrder.None;
        }
    }

    private bool MatchesFilter(string name)
    {
        foreach (string pattern in CurrentPatterns)
        {
            if (pattern is "*" or "*.*" || FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Folders first, then by the sort column.</summary>
    private int Compare(FileSystemInfo a, FileSystemInfo b)
    {
        bool aFolder = a is DirectoryInfo;
        bool bFolder = b is DirectoryInfo;
        if (aFolder != bFolder)
        {
            return aFolder ? -1 : 1;
        }

        int result = _sortColumn switch
        {
            ColumnDate => SafeTime(a).CompareTo(SafeTime(b)),
            ColumnType => string.Compare(FormatType(a), FormatType(b), StringComparison.CurrentCultureIgnoreCase),
            ColumnSize => (a is FileInfo fa ? SafeLength(fa) : 0).CompareTo(b is FileInfo fb ? SafeLength(fb) : 0),
            _ => 0,
        };

        if (result == 0)
        {
            result = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        return _sortDescending ? -result : result;
    }

    private static DateTime SafeTime(FileSystemInfo info)
    {
        try
        {
            return info.LastWriteTime;
        }
        catch (IOException)
        {
            return DateTime.MinValue;
        }
    }

    private static long SafeLength(FileInfo info)
    {
        try
        {
            return info.Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private void Sort(int column)
    {
        if (column == _sortColumn)
        {
            _sortDescending = !_sortDescending;
        }
        else
        {
            _sortColumn = column;
            _sortDescending = false;
        }

        string[] selected = [.. SelectedEntries().Select(i => i.Name)];
        Populate();
        foreach (string name in selected)
        {
            SelectEntry(name, extend: true);
        }
    }

    private static string FormatDate(FileSystemInfo info)
    {
        DateTime time = SafeTime(info);
        return time == DateTime.MinValue ? string.Empty : time.ToString("g", CultureInfo.CurrentCulture);
    }

    internal static string FormatType(FileSystemInfo info)
    {
        if (info is DirectoryInfo)
        {
            return SR.NTFileDialog_FileFolder;
        }

        string extension = info.Extension.TrimStart('.');
        return extension.Length == 0 ? SR.NTFileDialog_File : string.Format(CultureInfo.CurrentCulture, SR.NTFileDialog_ExtensionFile, extension.ToUpperInvariant());
    }

    /// <summary>The size column of Explorer: kilobytes rounded up.</summary>
    internal static string FormatSize(long bytes)
    {
        long kb = (bytes + 1023) / 1024;
        return string.Format(CultureInfo.CurrentCulture, SR.NTFileDialog_SizeKB, kb);
    }

    private IEnumerable<FileSystemInfo> SelectedEntries()
        => _list.SelectedItems.Cast<ListViewItem>().OrderBy(i => i.Index).Select(i => (FileSystemInfo)i.Tag!);

    private void SelectEntry(string name, bool extend = false)
    {
        foreach (ListViewItem item in _list.Items)
        {
            if (item.Tag is FileSystemInfo info && string.Equals(info.Name, name, StringComparison.Ordinal))
            {
                if (!extend)
                {
                    _list.SelectedIndices.Clear();
                }

                _list.FocusedItem = item;
                item.Selected = true;
                item.EnsureVisible();
                return;
            }
        }
    }

    private void OnSelectionChanged()
    {
        if (_syncing || _renaming)
        {
            return;
        }

        List<FileSystemInfo> selected = [.. SelectedEntries()];
        List<string> names = _folderDialog is not null
            ? [.. selected.OfType<DirectoryInfo>().Select(d => d.Name)]
            : [.. selected.OfType<FileInfo>().Select(f => f.Name)];
        if (names.Count == 0)
        {
            return;
        }

        _name.Text = names.Count == 1 ? names[0] : string.Join(" ", names.Select(n => $"\"{n}\""));
    }

    private void OnTypeChanged()
    {
        _wildcardFilter = null;
        Populate();

        // Save As: the extension of the typed name follows the chosen type.
        if (_fileDialog is { NTIsSaveDialog: true, AddExtension: true } && _type is not null)
        {
            string[] patterns = CurrentPatterns;
            string name = _name.Text;
            if (name.Length > 0 && patterns.Length > 0 && patterns[0].StartsWith("*.", StringComparison.Ordinal)
                && patterns[0].IndexOfAny(['*', '?'], 2) < 0 && Path.HasExtension(name))
            {
                _name.Text = Path.ChangeExtension(name, patterns[0][2..]);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // New folder (Save As and the folder picker)
    // ---------------------------------------------------------------------------------------------------------------

    private void CreateNewFolder()
    {
        string name = SR.NTFileDialog_NewFolderName;
        int i = 2;
        while (Directory.Exists(Path.Combine(_directory, name)) || File.Exists(Path.Combine(_directory, name)))
        {
            name = string.Format(CultureInfo.CurrentCulture, SR.NTFileDialog_NewFolderNameNumbered, SR.NTFileDialog_NewFolderName, i++);
        }

        try
        {
            Directory.CreateDirectory(Path.Combine(_directory, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.NTShowOrBegin(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Populate();
        SelectEntry(name);

        // Rename in place.
        if (_list.FocusedItem is { } item)
        {
            _list.LabelEdit = true;
            _renaming = true;
            _list.Focus();
            item.BeginEdit();
        }
    }

    private bool _renaming;

    private void OnRenameEnded(object? sender, LabelEditEventArgs e)
    {
        _renaming = false;
        _list.LabelEdit = false;
        e.CancelEdit = true; // The list is refreshed from the disk.
        if (e.Item < 0 || e.Item >= _list.Items.Count || _list.Items[e.Item].Tag is not DirectoryInfo directory)
        {
            return;
        }

        string newName = (e.Label ?? directory.Name).Trim();
        if (newName.Length > 0 && newName != directory.Name && newName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
        {
            try
            {
                directory.MoveTo(Path.Combine(_directory, newName));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BeginInvoke(() => MessageBox.NTShowOrBegin(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error));
                newName = directory.Name;
            }
        }
        else
        {
            newName = directory.Name;
        }

        BeginInvoke(() =>
        {
            Populate();
            SelectEntry(newName);
        });
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Accepting
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Enter or a double click in the list: open a folder, or choose a file.</summary>
    private void Activate(ListViewItem item)
    {
        if (item.Tag is DirectoryInfo directory)
        {
            Navigate(directory.FullName);
            if (_folderDialog is not null)
            {
                _name.Text = string.Empty;
            }

            return;
        }

        if (item.Tag is FileInfo)
        {
            OnSelectionChanged();
            Accept();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Alt | Keys.Left:
                GoBack();
                return true;
            case Keys.Alt | Keys.Up:
                GoUp();
                return true;
            case Keys.Back when _list.Focused || _places.Focused:
                GoUp();
                return true;
            case Keys.F5:
                Populate();
                return true;
            case Keys.Alt | Keys.D:
            case Keys.Control | Keys.L:
                _path.Focus();
                _path.SelectAll();
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Enter in the name box is the OK button (AcceptButton is not used: Enter in the list opens folders).
        if (keyData == Keys.Enter && (_name.Focused || _ok.Focused || (_type?.Focused ?? false) || (_readOnly?.Focused ?? false)))
        {
            Accept();
            return true;
        }

        return base.ProcessDialogKey(keyData);
    }

    private void Accept()
    {
        if (_folderDialog is not null)
        {
            AcceptFolders();
            return;
        }

        string text = _name.Text.Trim();
        if (text.Length == 0)
        {
            // Nothing typed: open the selected folder.
            if (SelectedEntries().FirstOrDefault() is DirectoryInfo selectedFolder)
            {
                Navigate(selectedFolder.FullName);
            }

            return;
        }

        List<string> names = ParseNames(text);
        if (names.Count == 1)
        {
            string single = names[0];

            // Wildcards: a temporary filter (comdlg32).
            if (single.IndexOfAny(['*', '?']) >= 0)
            {
                _wildcardFilter = [.. single.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                Populate();
                return;
            }

            string candidate = Combine(single);
            if (Directory.Exists(candidate))
            {
                Navigate(candidate);
                _name.Text = string.Empty;
                return;
            }
        }
        else if (!_multiselect)
        {
            names = [text];
        }

        string[] files = [.. names.Select(Combine)];
        int filterIndex = _type is null ? _fileDialog!.FilterIndex : _type.SelectedIndex + 1;
        if (_readOnly is not null && _fileDialog is OpenFileDialog open)
        {
            open.NTSetReadOnlyChecked(_readOnly.Checked);
        }

        // Where the platform cannot block, the prompts (overwrite, file not found) are answered later: the dialog
        // closes then.
        Task<bool> fileOk = _fileDialog!.NTDoFileOkCore(files, filterIndex, !Application.CanBlock);
        if (!fileOk.IsCompleted)
        {
            Design.NTEditorAsync.Forget(Finish());
        }
        else if (fileOk.GetAwaiter().GetResult())
        {
            DialogResult = DialogResult.OK;
        }

        async Task Finish()
        {
            if (await fileOk.ConfigureAwait(true) && !IsDisposed && Visible)
            {
                DialogResult = DialogResult.OK;
            }
        }
    }

    private void AcceptFolders()
    {
        string text = _name.Text.Trim();
        List<string> folders = [];
        if (text.Length == 0)
        {
            // Nothing typed: the current folder.
            folders.Add(_directory);
        }
        else
        {
            foreach (string name in _multiselect ? ParseNames(text) : [text])
            {
                string path = Combine(name);
                if (!Directory.Exists(path))
                {
                    MessageBox.NTShowOrBegin(this, string.Format(CultureInfo.CurrentCulture, SR.NTFileDialog_PathNotFound, path), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                folders.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) is { Length: > 0 } p ? p : path);
            }
        }

        NTSelectedFolders = [.. folders];
        DialogResult = DialogResult.OK;
    }

    private string Combine(string name)
    {
        string expanded = name.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + name[1..] : name;
        try
        {
            return Path.GetFullPath(Path.IsPathRooted(expanded) ? expanded : Path.Combine(_directory, expanded));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return Path.Combine(_directory, expanded);
        }
    }

    /// <summary>The names typed in the name box: one name, or several in quotes ("a.txt" "b.txt").</summary>
    internal static List<string> ParseNames(string text)
    {
        List<string> names = [];
        if (!text.Contains('"'))
        {
            names.Add(text);
            return names;
        }

        int i = 0;
        while (i < text.Length)
        {
            int start = text.IndexOf('"', i);
            if (start < 0)
            {
                string rest = text[i..].Trim();
                if (rest.Length > 0)
                {
                    names.Add(rest);
                }

                break;
            }

            string before = text[i..start].Trim();
            if (before.Length > 0)
            {
                names.Add(before);
            }

            int end = text.IndexOf('"', start + 1);
            if (end < 0)
            {
                names.Add(text[(start + 1)..]);
                break;
            }

            if (end > start + 1)
            {
                names.Add(text[(start + 1)..end]);
            }

            i = end + 1;
        }

        return names;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _icons.Dispose();
            _largeIcons.Dispose();
            _viewMenu.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>A place of the path box's list.</summary>
    private sealed record NTPlace(string Name, string Path, string Icon)
    {
        public override string ToString() => Name;
    }

    /// <summary>The folder contents: Enter activates the focused item (opens a folder or chooses a file).</summary>
    private sealed class NTFileList : ListView
    {
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Enter && FocusedItem is not null)
            {
                // ListView raises ItemActivate for Enter.
                OnItemActivate(EventArgs.Empty);
                return true;
            }

            return base.ProcessDialogKey(keyData);
        }

        protected override bool IsInputKey(Keys keyData) => keyData == Keys.Enter || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Enter && FocusedItem is not null)
            {
                OnItemActivate(EventArgs.Empty);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            // Type-ahead: the next entry that starts with the typed character.
            if (!char.IsControl(e.KeyChar) && Items.Count > 0)
            {
                int start = FocusedItem is null ? 0 : FocusedItem.Index + 1;
                for (int i = 0; i < Items.Count; i++)
                {
                    ListViewItem item = Items[(start + i) % Items.Count];
                    if (item.Tag is FileSystemInfo info && info.Name.StartsWith(e.KeyChar.ToString(), StringComparison.CurrentCultureIgnoreCase))
                    {
                        SelectedIndices.Clear();
                        FocusedItem = item;
                        item.Selected = true;
                        item.EnsureVisible();
                        e.Handled = true;
                        return;
                    }
                }
            }

            base.OnKeyPress(e);
        }
    }
}
