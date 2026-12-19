// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using ThemeGallery;

namespace ThemeBuilder;

/// <summary>
///  The theme builder: the editors on the left (quick settings, palette, metrics, fonts, animations, parts, the theme
///  file), the preview on the right. The theme is applied to the preview only
///  (<see cref="Application.SetTheme(Control, Stream)"/>): the preview, its menus and tooltips and the windows and
///  dialogs it opens show the theme, the builder keeps the application's theme. With "Live preview" every change is
///  applied at once; without it F5 applies the changes.
/// </summary>
internal sealed class MainForm : Form
{
    private const int MaxUndo = 200;
    private const string FileFilter = "Theme files (*.json)|*.json|All files (*.*)|*.*";

    private readonly ThemeDocument _document = new();
    private readonly QuickEditor _quick;
    private readonly Dictionary<ThemeSection, EntryGrid> _grids = [];
    private readonly PartsEditor _parts;
    private readonly ImagesEditor _images;
    private readonly TextBox _json;
    private readonly Label _jsonStatus;
    private readonly TabControl _editorTabs;
    private readonly TabPage _colorsPage;
    private readonly PreviewPanel _preview;
    private readonly ToolStripStatusLabel _status;
    private readonly ToolStripStatusLabel _counts;
    private readonly ToolStripMenuItem _liveMenu;
    private readonly ToolStripButton _liveButton;
    private readonly ToolStripMenuItem _undoMenu;
    private readonly ToolStripMenuItem _redoMenu;
    private readonly ToolStripButton _undoButton;
    private readonly ToolStripButton _redoButton;
    private readonly System.Windows.Forms.Timer _applyTimer = new() { Interval = 250 };
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private string _snapshot;
    private string _savedJson;
    private string? _filePath;
    private bool _restoring;
    private bool _refreshPending;
    private ThemeSection? _pendingSection;
    private bool _pendingAll;
    private bool _live = true;
    private bool _comparing;
    private readonly ToolStripMenuItem _compareMenu;
    private readonly ToolStripButton _compareButton;
    private readonly ToolStripMenuItem _recentMenu;
    private readonly Settings _settings = Settings.Load();

    internal MainForm(string? path = null)
    {
        Text = "WinForms-NT Theme Builder";
        Size = new Size(1440, 920);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;

        // Editors
        _quick = new QuickEditor(_document) { Dock = DockStyle.Fill };
        _quick.ShowAllColors += (_, _) => _editorTabs!.SelectedTab = _colorsPage;
        _editorTabs = new TabControl { Dock = DockStyle.Fill };
        _editorTabs.TabPages.Add(EditorPage("Quick", _quick));
        _colorsPage = EditorPage("Colors", Grid(ThemeSection.Palette));
        _editorTabs.TabPages.Add(_colorsPage);
        _editorTabs.TabPages.Add(EditorPage("Metrics", Grid(ThemeSection.Metrics)));
        _editorTabs.TabPages.Add(EditorPage("Fonts", Grid(ThemeSection.Fonts)));
        _editorTabs.TabPages.Add(EditorPage("Animations", Grid(ThemeSection.Animations)));
        _parts = new PartsEditor(_document) { Dock = DockStyle.Fill };
        _editorTabs.TabPages.Add(EditorPage("Parts", _parts));
        _images = new ImagesEditor(_document) { Dock = DockStyle.Fill };
        _editorTabs.TabPages.Add(EditorPage("Images", _images));
        _editorTabs.TabPages.Add(EditorPage("Info", Grid(ThemeSection.Info)));

        _json = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Dock = DockStyle.Fill,
            Font = new Font(FontFamily.GenericMonospace, 9f),
            AcceptsTab = true,
        };
        _jsonStatus = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(8, 8, 0, 0), Text = "Edit the file and apply it, or use the other pages." };
        Button applyJson = new() { Text = "Apply JSON", AutoSize = true };
        applyJson.Click += (_, _) => ApplyJsonText();
        Button revertJson = new() { Text = "Revert", AutoSize = true };
        revertJson.Click += (_, _) => _json.Text = _document.ToJson().ReplaceLineEndings();
        FlowLayoutPanel jsonButtons = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4) };
        jsonButtons.Controls.AddRange([applyJson, revertJson, _jsonStatus]);
        Panel jsonPanel = new() { Dock = DockStyle.Fill };
        jsonPanel.Controls.AddRange([_json, jsonButtons]);
        _editorTabs.TabPages.Add(EditorPage("JSON", jsonPanel));

        // Preview
        _preview = new PreviewPanel { Dock = DockStyle.Fill };
        Label previewTitle = new()
        {
            Text = "Preview",
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 30,
            Padding = new Padding(8, 6, 0, 0),
            Font = new Font(Font.FontFamily, Font.Size + 2f),
        };
        Panel previewPanel = new() { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 6, 6) };
        previewPanel.Controls.AddRange([_preview, previewTitle]);

        SplitContainer split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Padding = new Padding(6, 6, 0, 6);
        split.Panel1.Controls.Add(_editorTabs);
        split.Panel2.Controls.Add(previewPanel);
        split.Panel2.Padding = new Padding(0, 0, 0, 0);
        HandleCreated += (_, _) => split.SplitterDistance = 470;

        // Menu, tool bar and status bar
        MenuStrip menu = new();
        ToolStripMenuItem newMenu = new("&New");
        foreach (string theme in Application.BuiltInThemes)
        {
            string name = theme;
            newMenu.DropDownItems.Add(new ToolStripMenuItem($"Based on {BaseTheme.Get(name).DisplayName} ({name})", null, (_, _) => NewTheme(name)));
        }

        _recentMenu = new ToolStripMenuItem("Open &recent");
        _recentMenu.DropDownOpening += (_, _) => FillRecent();
        _recentMenu.DropDownItems.Add(new ToolStripMenuItem("(none)") { Enabled = false });
        ToolStripMenuItem file = new("&File");
        file.DropDownItems.AddRange(
        [
            newMenu,
            new ToolStripMenuItem("&Open...", Icons.Folder(), (_, _) => OpenTheme(), Keys.Control | Keys.O),
            _recentMenu,
            new ToolStripSeparator(),
            new ToolStripMenuItem("&Save", Icons.Save(), (_, _) => SaveTheme(false), Keys.Control | Keys.S),
            new ToolStripMenuItem("Save &as...", null, (_, _) => SaveTheme(true), Keys.Control | Keys.Shift | Keys.S),
            new ToolStripMenuItem("&Export standalone theme...", null, (_, _) => ExportStandalone()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("E&xit", null, (_, _) => Close()),
        ]);

        _undoMenu = new ToolStripMenuItem("&Undo", null, (_, _) => Undo(), Keys.Control | Keys.Z);
        _redoMenu = new ToolStripMenuItem("&Redo", null, (_, _) => Redo(), Keys.Control | Keys.Y);
        ToolStripMenuItem edit = new("&Edit");
        edit.DropDownItems.AddRange(
        [
            _undoMenu,
            _redoMenu,
            new ToolStripSeparator(),
            new ToolStripMenuItem("Reset &colors", null, (_, _) => _document.Reset(ThemeSection.Palette)),
            new ToolStripMenuItem("Reset &metrics", null, (_, _) => _document.Reset(ThemeSection.Metrics)),
            new ToolStripMenuItem("Reset &parts", null, (_, _) => _document.Reset(ThemeSection.Parts)),
            new ToolStripMenuItem("Reset &everything", null, (_, _) => ResetAll()),
        ]);

        _compareMenu = new ToolStripMenuItem("&Compare with the base theme", null, (_, _) => SetCompare(!_comparing), Keys.F7);
        _liveMenu = new ToolStripMenuItem("&Live preview", null, (_, _) => SetLive(!_live)) { Checked = true, ShortcutKeys = Keys.F6 };
        ToolStripMenuItem view = new("&View");
        view.DropDownItems.AddRange(
        [
            _liveMenu,
            new ToolStripMenuItem("&Apply now", null, (_, _) => ApplyTheme(), Keys.F5),
            _compareMenu,
        ]);

        ToolStripMenuItem help = new("&Help");
        help.DropDownItems.Add(new ToolStripMenuItem("&About...", null, (_, _) => MessageBox.Show(this,
            "WinForms-NT Theme Builder\n\nA theme is a built-in base theme and the values that replace it: palette colors, metrics, fonts, "
            + "animations and visual style parts. Save it as a .json file and load it with Application.SetTheme(path).\n\nSee docs/THEMES.md.",
            "About", MessageBoxButtons.OK, MessageBoxIcon.Information)));
        menu.Items.AddRange([file, edit, view, help]);

        ToolStrip tools = new() { GripStyle = ToolStripGripStyle.Hidden };
        _undoButton = new ToolStripButton("Undo", null, (_, _) => Undo()) { ToolTipText = "Undo (Ctrl+Z)" };
        _redoButton = new ToolStripButton("Redo", null, (_, _) => Redo()) { ToolTipText = "Redo (Ctrl+Y)" };
        _liveButton = new ToolStripButton("Live preview", null, (_, _) => SetLive(!_live)) { Checked = true, CheckOnClick = false, ToolTipText = "Apply every change to the application (F6)" };
        _compareButton = new ToolStripButton("Compare", null, (_, _) => SetCompare(!_comparing)) { ToolTipText = "Show the base theme instead of this one (F7)" };
        ToolStripDropDownButton newButton = new("New", Icons.Document());
        foreach (string theme in Application.BuiltInThemes)
        {
            string name = theme;
            newButton.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => NewTheme(name)));
        }

        tools.Items.AddRange(
        [
            newButton,
            new ToolStripButton("Open", Icons.Folder(), (_, _) => OpenTheme()) { ToolTipText = "Open a theme file (Ctrl+O)" },
            new ToolStripButton("Save", Icons.Save(), (_, _) => SaveTheme(false)) { ToolTipText = "Save (Ctrl+S)" },
            new ToolStripSeparator(),
            _undoButton,
            _redoButton,
            new ToolStripSeparator(),
            _liveButton,
            new ToolStripButton("Apply", null, (_, _) => ApplyTheme()) { ToolTipText = "Apply the theme now (F5)" },
            _compareButton,
        ]);

        StatusStrip statusStrip = new();
        _status = new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _counts = new ToolStripStatusLabel();
        statusStrip.Items.AddRange([_status, _counts]);

        Controls.Add(split);
        Controls.Add(tools);
        Controls.Add(menu);
        Controls.Add(statusStrip);
        MainMenuStrip = menu;

        _document.Changed += OnDocumentChanged;
        _applyTimer.Tick += (_, _) =>
        {
            _applyTimer.Stop();
            if (_live && !_comparing)
            {
                ApplyTheme();
            }
        };

        _snapshot = _savedJson = _document.ToJson();
        if (path is not null)
        {
            LoadFile(path);
        }

        RefreshAll();
        UpdateTitle();
        UpdateUndo();
    }

    /// <summary>The preview, for the screenshots.</summary>
    internal PreviewPanel Preview => _preview;

    internal TabControl EditorTabs => _editorTabs;

    internal ThemeDocument Document => _document;

    internal QuickEditor Quick => _quick;

    internal EntryGrid GridFor(ThemeSection section) => _grids[section];

    internal ImagesEditor Images => _images;

    internal string StatusText => _status.Text ?? string.Empty;

    internal bool Dirty => IsDirty;

    private EntryGrid Grid(ThemeSection section)
    {
        EntryGrid grid = new(_document, section) { Dock = DockStyle.Fill };
        _grids[section] = grid;
        return grid;
    }

    private static TabPage EditorPage(string text, Control content)
    {
        TabPage page = new(text) { UseVisualStyleBackColor = true };
        page.Controls.Add(content);
        return page;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Changes
    // -------------------------------------------------------------------------------------------------------------

    private void OnDocumentChanged(object? sender, ThemeChangedEventArgs e)
    {
        string json = _document.ToJson();
        if (!_restoring && json != _snapshot)
        {
            _undo.Push(_snapshot);
            if (_undo.Count > MaxUndo)
            {
                string[] kept = _undo.Take(MaxUndo).ToArray();
                _undo.Clear();
                foreach (string item in kept.Reverse())
                {
                    _undo.Push(item);
                }
            }

            _redo.Clear();
        }

        _snapshot = json;

        // The editors are refreshed after the event that changed the document (a grid in the middle of an edit).
        if (e.Section is null || (_pendingSection is not null && _pendingSection != e.Section))
        {
            _pendingAll = true;
        }

        _pendingSection = e.Section;
        if (!_refreshPending)
        {
            _refreshPending = true;
            BeginInvoke(() =>
            {
                _refreshPending = false;
                RefreshAll(_pendingAll ? null : _pendingSection);
                _pendingAll = false;
                _pendingSection = null;
            });
        }

        UpdateTitle();
        UpdateUndo();
        _applyTimer.Stop();
        _applyTimer.Start();
    }

    private void RefreshAll(ThemeSection? section = null)
    {
        _quick.OnDocumentChanged(section);
        foreach ((ThemeSection s, EntryGrid grid) in _grids)
        {
            // Colors reference each other: the swatches of the whole palette follow any palette change.
            if (section is null || section == s || (s == ThemeSection.Palette && section == ThemeSection.Palette))
            {
                grid.OnDocumentChanged(section);
            }
        }

        _parts.OnDocumentChanged(section);
        _images.OnDocumentChanged(section);
        if (!_json.Focused)
        {
            _json.Text = _document.ToJson().ReplaceLineEndings();
        }

        _counts.Text = $"Base: {_document.Base.Name}   Overrides: {_document.OverrideCount}";
    }

    private void ApplyTheme()
    {
        _applyTimer.Stop();
        try
        {
            using MemoryStream stream = new(Encoding.UTF8.GetBytes(_document.ToJson()));
            Application.SetTheme(_preview, stream);
            SetStatus($"Applied {_document.Name} ({_document.OverrideCount} overrides on {_document.Base.Name}).", error: false);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            SetStatus($"The theme could not be applied: {ex.Message}", error: true);
        }
    }

    /// <summary>Shows the base theme while on, to compare; off goes back to this theme.</summary>
    private void SetCompare(bool compare)
    {
        _comparing = compare;
        _compareMenu.Checked = _compareButton.Checked = compare;
        if (compare)
        {
            _applyTimer.Stop();
            Application.SetTheme(_preview, _document.Base.Name);
            SetStatus($"The preview shows the base theme {_document.Base.Name}. F7 goes back to {_document.Name}.", error: false);
        }
        else
        {
            ApplyTheme();
        }
    }

    private void SetLive(bool live)
    {
        if (_comparing)
        {
            _comparing = false;
            _compareMenu.Checked = _compareButton.Checked = false;
        }

        _live = live;
        _liveMenu.Checked = _liveButton.Checked = live;
        if (live)
        {
            ApplyTheme();
        }
        else
        {
            SetStatus("Live preview is off: the preview keeps the theme last applied. F5 applies the changes.", error: false);
        }
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ForeColor = error ? Color.Firebrick : SystemColors.ControlText;
    }

    private void ApplyJsonText()
    {
        try
        {
            _document.Load(_json.Text);
            _jsonStatus.Text = "Applied.";
            _jsonStatus.ForeColor = SystemColors.GrayText;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or FormatException)
        {
            _jsonStatus.Text = ex.Message.Split(Environment.NewLine)[0];
            _jsonStatus.ForeColor = Color.Firebrick;
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Undo
    // -------------------------------------------------------------------------------------------------------------

    private void Undo() => Restore(_undo, _redo);

    private void Redo() => Restore(_redo, _undo);

    private void Restore(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        to.Push(_snapshot);
        string json = from.Pop();
        _restoring = true;
        try
        {
            _document.Load(json);
        }
        finally
        {
            _restoring = false;
        }

        UpdateUndo();
    }

    private void UpdateUndo()
    {
        _undoMenu.Enabled = _undoButton.Enabled = _undo.Count > 0;
        _redoMenu.Enabled = _redoButton.Enabled = _redo.Count > 0;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Files
    // -------------------------------------------------------------------------------------------------------------

    private bool IsDirty => _document.ToJson() != _savedJson;

    private void UpdateTitle()
    {
        string file = _filePath is null ? _document.Name + ".json" : Path.GetFileName(_filePath);
        Text = $"{file}{(IsDirty ? " *" : string.Empty)} - WinForms-NT Theme Builder";
    }

    private bool ConfirmDiscard()
    {
        if (!IsDirty)
        {
            return true;
        }

        DialogResult answer = MessageBox.Show(this, $"Save the changes to {_document.Name}?", "Theme builder", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return answer switch
        {
            DialogResult.Yes => SaveTheme(false),
            DialogResult.No => true,
            _ => false,
        };
    }

    private void NewTheme(string baseName)
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        _document.Load($$"""{ "name": "my-theme", "base": "{{baseName}}" }""");
        _filePath = null;
        _savedJson = _document.ToJson();
        _undo.Clear();
        _redo.Clear();
        UpdateTitle();
        UpdateUndo();
        SetStatus($"New theme based on {baseName}.", error: false);
    }

    private void OpenTheme()
    {
        if (!ConfirmDiscard())
        {
            return;
        }

        using OpenFileDialog dialog = new() { Filter = FileFilter, Title = "Open a theme" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            LoadFile(dialog.FileName);
        }
    }

    internal void LoadFile(string path)
    {
        try
        {
            _document.Load(File.ReadAllText(path));
            _filePath = path;
            _savedJson = _document.ToJson();
            _settings.AddRecent(path);
            _undo.Clear();
            _redo.Clear();
            UpdateTitle();
            UpdateUndo();
            SetStatus($"Opened {path}.", error: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, $"{path} could not be opened:\n\n{ex.Message}", "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void FillRecent()
    {
        _recentMenu.DropDownItems.Clear();
        foreach (string path in _settings.Recent)
        {
            string file = path;
            _recentMenu.DropDownItems.Add(new ToolStripMenuItem(file, null, (_, _) =>
            {
                if (!File.Exists(file))
                {
                    _settings.RemoveRecent(file);
                    MessageBox.Show(this, $"{file} no longer exists.", "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else if (ConfirmDiscard())
                {
                    LoadFile(file);
                }
            }));
        }

        if (_recentMenu.DropDownItems.Count == 0)
        {
            _recentMenu.DropDownItems.Add(new ToolStripMenuItem("(none)") { Enabled = false });
        }
    }

    private bool SaveTheme(bool saveAs)
    {
        string? path = _filePath;
        if (saveAs || path is null)
        {
            using SaveFileDialog dialog = new() { Filter = FileFilter, FileName = _document.Name + ".json", Title = "Save the theme" };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }

            path = dialog.FileName;
        }

        return SaveTo(path);
    }

    /// <summary>Writes the theme file <paramref name="path"/>; it becomes the document's file.</summary>
    internal bool SaveTo(string path)
    {
        try
        {
            string json = _document.ToJson();
            File.WriteAllText(path, json + Environment.NewLine);
            _filePath = path;
            _savedJson = json;
            _settings.AddRecent(path);
            UpdateTitle();
            SetStatus($"Saved {path}.", error: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"{path} could not be saved:\n\n{ex.Message}", "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void ExportStandalone()
    {
        using SaveFileDialog dialog = new() { Filter = FileFilter, FileName = _document.Name + ".standalone.json", Title = "Export a theme without a base" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, _document.ToJson(standalone: true) + Environment.NewLine);
            SetStatus($"Exported {dialog.FileName} (every value, no base theme).", error: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "Theme builder", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ResetAll()
    {
        if (MessageBox.Show(this, "Remove every override of this theme?", "Theme builder", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK)
        {
            _document.Reset();
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Form
    // -------------------------------------------------------------------------------------------------------------

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // Live preview shows the theme from the start, not after the first change.
        if (_live)
        {
            ApplyTheme();
        }
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        if (drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            drgevent.Effect = DragDropEffects.Copy;
        }
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        if (drgevent.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files && ConfirmDiscard())
        {
            LoadFile(files[0]);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard())
        {
            e.Cancel = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _applyTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}
