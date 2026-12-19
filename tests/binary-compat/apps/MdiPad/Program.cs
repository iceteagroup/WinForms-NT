using System.Drawing.Printing;

namespace MdiPad;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var main = new MainForm();
        foreach (string file in args.Where(File.Exists))
        {
            main.Open(file);
        }

        if (main.MdiChildren.Length == 0)
        {
            main.NewDocument();
        }

        Application.Run(main);
        return main.DocumentsOpened;
    }
}

/// <summary>The MDI parent: its menu merges with the active child's, the Window menu lists the children.</summary>
public sealed class MainForm : Form
{
    private readonly MenuStrip _menu = new() { Name = "mainMenu" };
    private readonly ToolStrip _tools = new() { Name = "toolStrip" };
    private readonly StatusStrip _status = new() { Name = "statusStrip" };
    private readonly ToolStripStatusLabel _statusText = new("Ready") { Name = "statusText", Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _position = new("Ln 1, Col 1") { Name = "positionLabel" };
    private readonly ToolStripMenuItem _windowMenu = new("&Window") { Name = "windowMenu" };
    private readonly ToolStripMenuItem _wordWrap = new("&Word wrap") { Name = "wordWrapItem", CheckOnClick = true, Checked = true };
    private FindForm? _find;
    private int _untitled;

    public int DocumentsOpened { get; private set; }

    public MainForm()
    {
        Name = "MainForm";
        Text = "MdiPad";
        IsMdiContainer = true;
        ClientSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        var file = new ToolStripMenuItem("&File") { Name = "fileMenu" };
        file.DropDownItems.Add(Item("&New", Keys.Control | Keys.N, (_, _) => NewDocument(), "newItem"));
        file.DropDownItems.Add(Item("&Open...", Keys.Control | Keys.O, (_, _) => OpenWithDialog(), "openItem"));
        file.DropDownItems.Add(Item("&Save", Keys.Control | Keys.S, (_, _) => ActiveDocument?.Save(), "saveItem"));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item("Print pre&view...", Keys.None, (_, _) => PrintPreview(), "previewItem"));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(Item("E&xit", Keys.None, (_, _) => Close(), "exitItem"));

        var edit = new ToolStripMenuItem("&Edit") { Name = "editMenu" };
        edit.DropDownItems.Add(Item("&Undo", Keys.Control | Keys.Z, (_, _) => ActiveDocument?.Editor.Undo(), "undoItem"));
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(Item("Cu&t", Keys.Control | Keys.X, (_, _) => ActiveDocument?.Editor.Cut(), "cutItem"));
        edit.DropDownItems.Add(Item("&Copy", Keys.Control | Keys.C, (_, _) => ActiveDocument?.Editor.Copy(), "copyItem"));
        edit.DropDownItems.Add(Item("&Paste", Keys.Control | Keys.V, (_, _) => ActiveDocument?.Editor.Paste(), "pasteItem"));
        edit.DropDownItems.Add(Item("Select &all", Keys.Control | Keys.A, (_, _) => ActiveDocument?.Editor.SelectAll(), "selectAllItem"));
        edit.DropDownItems.Add(new ToolStripSeparator());
        edit.DropDownItems.Add(Item("&Find...", Keys.Control | Keys.F, (_, _) => ShowFind(), "findItem"));

        var format = new ToolStripMenuItem("F&ormat") { Name = "formatMenu" };
        _wordWrap.CheckedChanged += (_, _) =>
        {
            foreach (DocumentForm document in MdiChildren.OfType<DocumentForm>())
            {
                document.Editor.WordWrap = _wordWrap.Checked;
            }
        };
        format.DropDownItems.Add(_wordWrap);
        format.DropDownItems.Add(Item("&Font...", Keys.None, (_, _) => ChooseFont(), "fontItem"));

        _windowMenu.DropDownItems.Add(Item("&Cascade", Keys.None, (_, _) => LayoutMdi(MdiLayout.Cascade), "cascadeItem"));
        _windowMenu.DropDownItems.Add(Item("Tile &horizontally", Keys.None, (_, _) => LayoutMdi(MdiLayout.TileHorizontal), "tileHorizontalItem"));
        _windowMenu.DropDownItems.Add(Item("Tile &vertically", Keys.None, (_, _) => LayoutMdi(MdiLayout.TileVertical), "tileVerticalItem"));
        _windowMenu.DropDownItems.Add(Item("C&lose all", Keys.None, (_, _) => CloseAll(), "closeAllItem"));

        _menu.Items.AddRange([file, edit, format, _windowMenu]);
        _menu.MdiWindowListItem = _windowMenu;

        _tools.Items.Add(new ToolStripButton("New", null, (_, _) => NewDocument()) { Name = "newButton", DisplayStyle = ToolStripItemDisplayStyle.Text });
        _tools.Items.Add(new ToolStripButton("Open", null, (_, _) => OpenWithDialog()) { Name = "openButton", DisplayStyle = ToolStripItemDisplayStyle.Text });
        _tools.Items.Add(new ToolStripSeparator());
        _tools.Items.Add(new ToolStripButton("Cascade", null, (_, _) => LayoutMdi(MdiLayout.Cascade)) { Name = "cascadeButton", DisplayStyle = ToolStripItemDisplayStyle.Text });
        _tools.Items.Add(new ToolStripButton("Tile", null, (_, _) => LayoutMdi(MdiLayout.TileVertical)) { Name = "tileButton", DisplayStyle = ToolStripItemDisplayStyle.Text });

        _status.Items.AddRange([_statusText, _position]);
        Controls.Add(_tools);
        Controls.Add(_menu);
        Controls.Add(_status);
        MainMenuStrip = _menu;

        MdiChildActivate += (_, _) => UpdateStatus();
        DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (string dropped in files)
                {
                    Open(dropped);
                }
            }
        };
    }

    private static ToolStripMenuItem Item(string text, Keys shortcut, EventHandler click, string name)
    {
        var item = new ToolStripMenuItem(text, null, click) { Name = name };
        if (shortcut != Keys.None)
        {
            item.ShortcutKeys = shortcut;
        }

        return item;
    }

    internal DocumentForm? ActiveDocument => ActiveMdiChild as DocumentForm;

    public DocumentForm NewDocument()
    {
        var document = new DocumentForm($"Untitled {++_untitled}", null) { MdiParent = this };
        Attach(document);
        return document;
    }

    public void Open(string path)
    {
        var document = new DocumentForm(Path.GetFileName(path), path) { MdiParent = this };
        document.Editor.Text = File.ReadAllText(path);
        document.Editor.Select(0, 0);
        document.MarkSaved();
        Attach(document);
        DocumentsOpened++;
    }

    private void Attach(DocumentForm document)
    {
        document.Editor.WordWrap = _wordWrap.Checked;
        document.CaretMoved += (_, _) => UpdateStatus();
        document.Show();
    }

    private void OpenWithDialog()
    {
        using var dialog = new OpenFileDialog { Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*", Multiselect = true, Title = "Open documents" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            foreach (string path in dialog.FileNames)
            {
                Open(path);
            }
        }
    }

    private void CloseAll()
    {
        foreach (Form child in MdiChildren)
        {
            child.Close();
        }
    }

    private void ChooseFont()
    {
        if (ActiveDocument is not { } document)
        {
            return;
        }

        using var dialog = new FontDialog { Font = document.Editor.Font };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            document.Editor.Font = dialog.Font;
        }
    }

    private void ShowFind()
    {
        if (_find is null || _find.IsDisposed)
        {
            _find = new FindForm(this);
        }

        _find.Show(this);
        _find.Activate();
    }

    internal bool FindNext(string text, bool matchCase)
    {
        if (ActiveDocument is not { } document || text.Length == 0)
        {
            return false;
        }

        TextBox editor = document.Editor;
        int start = editor.SelectionStart + editor.SelectionLength;
        StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int index = editor.Text.IndexOf(text, start, comparison);
        if (index < 0)
        {
            index = editor.Text.IndexOf(text, 0, comparison);
        }

        if (index < 0)
        {
            _statusText.Text = $"\"{text}\" was not found";
            return false;
        }

        editor.Select(index, text.Length);
        editor.ScrollToCaret();
        _statusText.Text = $"Found \"{text}\" at {index}";
        UpdateStatus();
        return true;
    }

    private void PrintPreview()
    {
        if (ActiveDocument is not { } document)
        {
            return;
        }

        string[] lines = document.Editor.Lines;
        int line = 0;
        using var print = new PrintDocument { DocumentName = document.Text };
        print.BeginPrint += (_, _) => line = 0;
        print.PrintPage += (_, e) =>
        {
            using var font = new Font("Consolas", 10f);
            float y = e.MarginBounds.Top;
            float height = font.GetHeight(e.Graphics!);
            e.Graphics!.DrawString(document.Text, new Font(font, FontStyle.Bold), Brushes.Black, e.MarginBounds.Left, y - 2 * height);
            while (line < lines.Length && y + height <= e.MarginBounds.Bottom)
            {
                e.Graphics.DrawString(lines[line++], font, Brushes.Black, e.MarginBounds.Left, y);
                y += height;
            }

            e.HasMorePages = line < lines.Length;
        };
        using var preview = new PrintPreviewDialog { Document = print, Name = "PrintPreviewDialog", Text = "Print preview - " + document.Text, ClientSize = new Size(640, 520) };
        preview.ShowDialog(this);
    }

    private void UpdateStatus()
    {
        if (ActiveDocument is { } document)
        {
            TextBox editor = document.Editor;
            int line = editor.GetLineFromCharIndex(editor.SelectionStart);
            int column = editor.SelectionStart - editor.GetFirstCharIndexFromLine(line);
            _position.Text = $"Ln {line + 1}, Col {column + 1}";
            Text = $"MdiPad - [{document.Text}]";
        }
        else
        {
            _position.Text = "";
            Text = "MdiPad";
        }
    }
}

/// <summary>An MDI child: a multiline TextBox, a menu merged into the parent's, a prompt when closed with changes.</summary>
public sealed class DocumentForm : Form
{
    private readonly string _title;
    private string? _path;
    private bool _modified;

    public TextBox Editor { get; } = new()
    {
        Name = "editor",
        Multiline = true,
        Dock = DockStyle.Fill,
        ScrollBars = ScrollBars.Both,
        AcceptsTab = true,
        Font = new Font("Consolas", 10f),
        HideSelection = false,
    };

    public event EventHandler? CaretMoved;

    public DocumentForm(string title, string? path)
    {
        _title = title;
        _path = path;
        Name = "DocumentForm";
        Text = title;
        ClientSize = new Size(480, 300);
        Controls.Add(Editor);

        // A menu of the child, merged into the parent's menu bar while the child is active.
        var menu = new MenuStrip { Visible = false, Name = "documentMenu" };
        var document = new ToolStripMenuItem("&Document") { Name = "documentMenuItem", MergeAction = MergeAction.Insert, MergeIndex = 3 };
        document.DropDownItems.Add(new ToolStripMenuItem("&Upper case", null, (_, _) => Editor.Text = Editor.Text.ToUpperInvariant()) { Name = "upperItem" });
        document.DropDownItems.Add(new ToolStripMenuItem("&Insert date", null, (_, _) => Editor.SelectedText = DateTime.Today.ToString("yyyy-MM-dd")) { Name = "insertDateItem" });
        menu.Items.Add(document);
        Controls.Add(menu);
        MainMenuStrip = menu;

        Editor.TextChanged += (_, _) =>
        {
            _modified = true;
            Text = _title + "*";
            CaretMoved?.Invoke(this, EventArgs.Empty);
        };
        Editor.KeyUp += (_, _) => CaretMoved?.Invoke(this, EventArgs.Empty);
        Editor.MouseUp += (_, _) => CaretMoved?.Invoke(this, EventArgs.Empty);
    }

    public bool Modified => _modified;

    public void MarkSaved()
    {
        _modified = false;
        Text = _title;
    }

    public bool Save()
    {
        if (_path is null)
        {
            using var dialog = new SaveFileDialog { Filter = "Text files (*.txt)|*.txt", FileName = _title + ".txt" };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return false;
            }

            _path = dialog.FileName;
        }

        File.WriteAllText(_path, Editor.Text);
        MarkSaved();
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_modified && e.CloseReason is CloseReason.UserClosing or CloseReason.MdiFormClosing)
        {
            switch (MessageBox.Show(this, $"Save the changes to {_title}?", "MdiPad", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning))
            {
                case DialogResult.Yes:
                    e.Cancel = !Save();
                    break;
                case DialogResult.Cancel:
                    e.Cancel = true;
                    break;
            }
        }

        base.OnFormClosing(e);
    }
}

/// <summary>A modeless tool window owned by the main form.</summary>
public sealed class FindForm : Form
{
    public FindForm(MainForm owner)
    {
        Name = "FindForm";
        Text = "Find";
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(owner.Left + 300, owner.Top + 120);
        ClientSize = new Size(330, 76);

        var label = new Label { Text = "Fi&nd what:", AutoSize = true, Location = new Point(10, 14) };
        var box = new TextBox { Name = "findBox", Bounds = new Rectangle(80, 10, 150, 23) };
        var matchCase = new CheckBox { Name = "matchCaseBox", Text = "Match &case", AutoSize = true, Location = new Point(80, 44) };
        var next = new Button { Name = "findNextButton", Text = "&Find next", Bounds = new Rectangle(240, 9, 80, 25) };
        var close = new Button { Name = "closeButton", Text = "Close", Bounds = new Rectangle(240, 40, 80, 25), DialogResult = DialogResult.Cancel };
        next.Click += (_, _) => owner.FindNext(box.Text, matchCase.Checked);
        close.Click += (_, _) => Hide();
        Controls.AddRange([label, box, matchCase, next, close]);
        AcceptButton = next;
        CancelButton = close;
    }
}
