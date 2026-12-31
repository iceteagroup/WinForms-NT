// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Suite;

namespace System.Windows.Forms.Tests.Suite;

/// <summary>The tree data grid: rows, columns, mouse, keys, editing, dragging, templates, screen readers, automation.</summary>
public class TreeDataGridTests : HeadlessTest
{
    internal sealed class Node(string name, int size = 0, params Node[] children) : INotifyPropertyChanged
    {
        private string _name = name;
        private int _size = size;
        private bool? _done = false;
        private bool _open;

        public string Name { get => _name; set => Set(ref _name, value); }

        public int Size { get => _size; set => Set(ref _size, value); }

        public bool? Done { get => _done; set => Set(ref _done, value); }

        public bool IsOpen { get => _open; set => Set(ref _open, value); }

        public ObservableCollection<Node> Children { get; } = [.. children];

        public event PropertyChangedEventHandler? PropertyChanged;

        internal int Listeners => PropertyChanged?.GetInvocationList().Length ?? 0;

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public override string ToString() => Name;
    }

    private static ObservableCollection<Node> Tree() =>
    [
        new("Berries", 30, new Node("Raspberry", 3), new Node("Blueberry", 1, new Node("Wild", 7), new Node("Garden", 5)), new Node("Currant", 2)),
        new("Apples", 10, new Node("Cox", 4), new Node("Gala", 9)),
        new("Citrus", 20),
    ];

    private sealed class Host : Form
    {
        internal readonly TreeDataGrid Grid = new() { Name = "grid", Dock = DockStyle.Fill, CanUserReorderRows = true };
        internal readonly ObservableCollection<Node> Items;

        internal Host(ObservableCollection<Node>? items = null, int width = 500, int height = 300)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(100, 60);
            ClientSize = new Size(width, height);
            Items = items ?? Tree();
            Grid.ChildrenMemberPath = "Children";
            Grid.Columns.AddText("Name", "Name", 200);
            Grid.Columns.AddText("Size", "Size", 80).TextAlignment = TreeDataGridTextAlignment.End;
            Grid.Columns.AddCheckBox("Done", "Done", 60);
            Grid.ItemsSource = Items;
            Controls.Add(Grid);
        }

        internal Host Open()
        {
            Show();
            Grid.Focus();
            DoEvents();
            return this;
        }

        internal string Names => string.Join(' ', Grid.Rows.Select(r => r.Item));

        internal string Selected => string.Join(' ', Grid.SelectedItems);

        internal TreeDataGridRow Row(string name) => Grid.Rows.Single(r => ((Node)r.Item).Name == name);

        internal Point At(string name, int column = 0)
        {
            Rectangle cell = Grid.GetCellBounds(Row(name), Grid.Columns[column]);
            return new Point(Grid.RightToLeft == RightToLeft.Yes ? cell.X + 12 : cell.Right - 12, cell.Y + cell.Height / 2);
        }

        internal Point Expander(string name)
        {
            TreeDataGridRow row = Row(name);
            Rectangle cell = Grid.GetCellBounds(row, Grid.Columns[0]);
            int x = row.Level * Grid.Indent + 10;
            return new Point(Grid.RightToLeft == RightToLeft.Yes ? cell.Right - x : cell.X + x, cell.Y + cell.Height / 2);
        }

        internal Point Header(int column)
        {
            Rectangle header = Grid.GetHeaderBounds(Grid.Columns[column]);
            return new Point(header.X + header.Width / 2, header.Y + header.Height / 2);
        }
    }

    private static void Mouse(Control control, Point p, bool? down = null, MouseButtons button = MouseButtons.Left)
    {
        HeadlessWindow window = WindowOf(control.TopLevelControl!);
        Point s = control.NTClientOriginOnSurface + (Size)p;
        window.MouseMove(s.X, s.Y);
        if (down == true)
        {
            window.MouseDown(s.X, s.Y, button);
        }
        else if (down == false)
        {
            window.MouseUp(s.X, s.Y, button);
        }

        DoEvents();
    }

    private static void Click(Control control, Point p, Keys keys = Keys.None, MouseButtons button = MouseButtons.Left)
    {
        Platform.ModifierKeys = keys;
        Mouse(control, p, true, button);
        Mouse(control, p, false, button);
        Platform.ModifierKeys = Keys.None;
    }

    private static void DoubleClick(Control control, Point p)
    {
        Click(control, p);
        HeadlessWindow window = WindowOf(control.TopLevelControl!);
        Point s = control.NTClientOriginOnSurface + (Size)p;
        window.MouseDown(s.X, s.Y, MouseButtons.Left, 2);
        DoEvents();
        Mouse(control, p, false);
    }

    private static void Key(Control control, params Keys[] keys)
    {
        foreach (Keys key in keys)
        {
            Platform.ModifierKeys = key & Keys.Modifiers;
            WindowOf(control.TopLevelControl!).Sink.OnKeyDown(key, repeat: false);
            WindowOf(control.TopLevelControl!).Sink.OnKeyUp(key);
            Platform.ModifierKeys = Keys.None;
            DoEvents();
        }
    }

    private static void Type(Control control, string text)
    {
        foreach (char c in text)
        {
            WindowOf(control.TopLevelControl!).Sink.OnKeyDown((Keys)char.ToUpperInvariant(c), repeat: false);
            WindowOf(control.TopLevelControl!).Sink.OnTextInput(c.ToString());
        }

        DoEvents();
    }

    private static TextBox Editor(TreeDataGrid grid) => grid.Controls.OfType<TextBox>().Single();

    // ---- Rows ----

    [Fact]
    public void RowsOpenWithTheArrowAndTheKeyboard()
    {
        using Host host = new Host().Open();
        Assert.Equal("Berries Apples Citrus", host.Names);
        Click(host.Grid, host.Expander("Berries"));
        Assert.Equal("Berries Raspberry Blueberry Currant Apples Citrus", host.Names);
        Click(host.Grid, host.At("Blueberry"));
        Key(host.Grid, Keys.Right);
        Assert.Equal("Berries Raspberry Blueberry Wild Garden Currant Apples Citrus", host.Names);
        Key(host.Grid, Keys.Right);
        Assert.Equal("Wild", host.Selected);
        Key(host.Grid, Keys.Left);
        Assert.Equal("Blueberry", host.Selected);
        Key(host.Grid, Keys.Left);
        Assert.Equal("Berries Raspberry Blueberry Currant Apples Citrus", host.Names);
        Key(host.Grid, Keys.Left, Keys.Left);
        Assert.Equal("Berries Apples Citrus", host.Names);

        // A leaf has no arrow: the click selects it.
        Click(host.Grid, host.Expander("Citrus"));
        Assert.Equal("Citrus", host.Selected);
    }

    [Fact]
    public void ChangesOfTheListsShow()
    {
        using Host host = new Host().Open();
        host.Items[2].Children.Add(new Node("Lemon"));
        DoEvents();
        Click(host.Grid, host.Expander("Citrus"));
        Assert.Equal("Berries Apples Citrus Lemon", host.Names);
        host.Items[2].Children.Clear();
        host.Items.Insert(0, new Node("Nuts"));
        host.Items.RemoveAt(1);
        Assert.Equal("Nuts Apples Citrus", host.Names);
        Assert.False(host.Row("Citrus").HasChildren);
        host.Items.Clear();
        DoEvents();
        Assert.Empty(host.Grid.Rows);
        Key(host.Grid, Keys.Down, Keys.Enter, Keys.F2, Keys.Space, Keys.End);
        Click(host.Grid, new Point(50, 60));
        host.Items.Add(new Node("Again"));
        Key(host.Grid, Keys.Down);
        Assert.Equal("Again", host.Selected);
    }

    [Fact]
    public void ExpansionIsBoundToTheItems()
    {
        using Host host = new();
        host.Items[1].IsOpen = true;
        host.Grid.IsExpandedMemberPath = "IsOpen";
        host.Open();
        Assert.Equal("Berries Apples Cox Gala Citrus", host.Names);
        Click(host.Grid, host.Expander("Apples"));
        Assert.False(host.Items[1].IsOpen);
        host.Items[0].IsOpen = true;
        Assert.Equal("Berries Raspberry Blueberry Currant Apples Citrus", host.Names);
    }

    [Fact]
    public void ExpandingCanBeCancelled()
    {
        using Host host = new Host().Open();
        host.Grid.RowExpanding += (_, e) => e.Cancel = ((Node)e.Item).Name == "Berries";
        Click(host.Grid, host.Expander("Berries"));
        Click(host.Grid, host.Expander("Apples"));
        Assert.Equal("Berries Apples Cox Gala Citrus", host.Names);
    }

    [Fact]
    public void ATableIsShownAndSorted()
    {
        using DataTable table = new();
        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("Text");
        table.Rows.Add(2, "b");
        table.Rows.Add(1, "a");
        using Form form = new() { ClientSize = new Size(300, 200) };
        TreeDataGrid grid = new() { Dock = DockStyle.Fill };
        grid.Columns.AddText("Id", "Id");
        grid.Columns.AddText("Text", "Text");
        form.Controls.Add(grid);
        grid.ItemsSource = table;
        form.Show();
        grid.Source.SortBy(new TreeDataGridSortDescription("Id"));
        Assert.Equal(["a", "b"], grid.Rows.Select(r => grid.Columns[1].Definition.GetText(r)));
        table.Rows.Add(0, "c");
        Assert.True(grid.BeginEdit(grid.Rows[0], grid.Columns[1]));
        Editor(grid).Text = "z";
        Assert.True(grid.CommitEdit());
        Assert.Equal("z", table.Rows[2]["Text"]);
    }

    // ---- Order and filter ----

    [Fact]
    public void HeadersOrderTheRows()
    {
        using Host host = new Host().Open();
        List<string> events = [];
        host.Grid.ColumnSorting += (_, e) => events.Add(e.Column?.Header + " " + e.SortDescriptions.Count);
        Click(host.Grid, host.Header(1));
        Assert.Equal("Apples Citrus Berries", host.Names);
        Click(host.Grid, host.Header(1));
        Assert.Equal("Berries Citrus Apples", host.Names);
        Click(host.Grid, host.Header(1));
        Assert.Equal("Apples Citrus Berries", host.Names);
        host.Grid.AllowTriStateSorting = true;
        Click(host.Grid, host.Header(1));
        Click(host.Grid, host.Header(1));
        Assert.Equal("Berries Apples Citrus", host.Names);

        Click(host.Grid, host.Header(2));
        Click(host.Grid, host.Header(0), Keys.Shift);
        Assert.Equal("Apples Berries Citrus", host.Names);
        Assert.Equal(["Done", "Name"], host.Grid.Source.SortDescriptions.Select(d => d.SortMemberPath));
        Click(host.Grid, host.Header(0), Keys.Control);
        Assert.False(host.Grid.Source.IsSorted);
        Assert.Equal(["Size 1", "Size 1", "Size 1", "Size 1", "Size 0", "Done 1", "Name 2", " 0"], events);

        host.Grid.ColumnSorting += (_, e) => e.Cancel = true;
        Click(host.Grid, host.Header(0));
        Assert.False(host.Grid.Source.IsSorted);
    }

    [Fact]
    public void TheKeyboardOrdersAndResizesColumns()
    {
        using Host host = new Host().Open();
        Click(host.Grid, host.At("Berries"));
        Key(host.Grid, Keys.Control | Keys.Right, Keys.F3);
        Assert.Equal("Apples Citrus Berries", host.Names);
        int width = host.Grid.Columns[1].ActualWidth;
        Key(host.Grid, Keys.Control | Keys.Oemplus, Keys.Control | Keys.Add, Keys.Control | Keys.OemMinus);
        Assert.Equal(width + 10, host.Grid.Columns[1].ActualWidth);
    }

    [Fact]
    public void AFilterKeepsWhatIsAbove()
    {
        using Host host = new Host().Open();
        host.Grid.Filter = item => ((Node)item).Name.Contains('W');
        Assert.Equal("Berries Blueberry Wild", host.Names);
        DoEvents();
        Click(host.Grid, host.Expander("Blueberry"));
        Assert.Equal("Berries Blueberry", host.Names);
        host.Grid.Filter = null;
        Assert.Equal("Berries Apples Citrus", host.Names);
    }

    // ---- Selection ----

    [Fact]
    public void RowsAreSelectedWithMouseAndKeys()
    {
        using Host host = new();
        host.Grid.SelectionMode = TreeDataGridSelectionMode.Multiple;
        host.Open();
        host.Grid.Source.ExpandAll();
        DoEvents();
        Click(host.Grid, host.At("Raspberry"));
        Click(host.Grid, host.At("Garden"), Keys.Shift);
        Assert.Equal("Raspberry Blueberry Wild Garden", host.Selected);
        Click(host.Grid, host.At("Wild"), Keys.Control);
        Click(host.Grid, host.At("Citrus"), Keys.Control);
        Assert.Equal("Raspberry Blueberry Garden Citrus", host.Selected);
        Click(host.Grid, host.At("Garden"));
        Assert.Equal("Garden", host.Selected);
        Key(host.Grid, Keys.Down | Keys.Shift, Keys.Down | Keys.Shift);
        Assert.Equal("Garden Currant Apples", host.Selected);
        Key(host.Grid, Keys.Control | Keys.A);
        Assert.Equal(host.Grid.Rows.Count, host.Grid.SelectedRows.Count);
        Click(host.Grid, host.At("Cox"), button: MouseButtons.Right);
        Assert.Equal(host.Grid.Rows.Count, host.Grid.SelectedRows.Count);
        Key(host.Grid, Keys.Home);
        Assert.Equal("Berries", host.Selected);
        Click(host.Grid, host.At("Cox"), button: MouseButtons.Right);
        Assert.Equal("Cox", host.Selected);
    }

    [Fact]
    public void CellsAreSelectedAndCopied()
    {
        using Host host = new();
        host.Grid.SelectionMode = TreeDataGridSelectionMode.Multiple;
        host.Grid.SelectionUnit = TreeDataGridSelectionUnit.Cell;
        host.Grid.CanUserReorderRows = false;
        host.Open();
        Mouse(host.Grid, host.At("Berries"), true);
        Mouse(host.Grid, host.At("Apples", 1));
        Mouse(host.Grid, host.At("Apples", 1), false);
        Assert.Equal(4, host.Grid.SelectedCells.Count);
        Key(host.Grid, Keys.Control | Keys.C);
        Assert.Equal($"Berries\t30{Environment.NewLine}Apples\t10{Environment.NewLine}", Clipboard.GetText());
        Key(host.Grid, Keys.Right);
        Assert.Equal("Done", host.Grid.SelectedCells.Single().Column.Header);
        Key(host.Grid, Keys.Home, Keys.Shift | Keys.End);
        Assert.Equal(3, host.Grid.SelectedCells.Count);
    }

    [Fact]
    public void TypedLettersSearch()
    {
        using Host host = new Host().Open();
        host.Grid.Source.ExpandAll();
        DoEvents();
        Type(host.Grid, "cu");
        Assert.Equal("Currant", host.Selected);
        host.Grid.IsTextSearchEnabled = false;
        Type(host.Grid, "g");
        Assert.Equal("Currant", host.Selected);
    }

    [Fact]
    public void TheSelectionIsBoundBothWays()
    {
        using Host host = new Host().Open();
        int changes = 0;
        host.Grid.SelectionChanged += (_, _) => changes++;
        Node wild = host.Items[0].Children[1].Children[0];
        host.Grid.SelectedItem = wild;
        Assert.Equal("Berries Apples Citrus", host.Names);
        Assert.True(host.Grid.ScrollIntoView(wild));
        Assert.Equal("Berries Raspberry Blueberry Wild Garden Currant Apples Citrus", host.Names);
        Assert.Equal(new TreeDataGridPath(0, 1, 0), host.Grid.SelectedRows[0].Path);
        host.Items[0].Children.RemoveAt(1);
        Assert.Null(host.Grid.SelectedItem);
        Assert.Equal(2, changes);
    }

    // ---- Editing ----

    [Fact]
    public void ACellIsEdited()
    {
        using Host host = new Host().Open();
        Click(host.Grid, host.At("Apples", 1));
        Key(host.Grid, Keys.F2);
        TextBox box = Editor(host.Grid);
        Assert.True(box.Focused);
        Assert.Equal("10", box.Text);
        box.Text = "ten";
        Key(host.Grid, Keys.Enter);
        Assert.True(host.Grid.IsEditing);
        Assert.Contains("ten", box.AccessibleDescription);
        box.Text = "11";
        Key(host.Grid, Keys.Tab);
        Assert.Equal(11, host.Items[1].Size);

        // Tab goes on in the next cell that can be edited: not the check box.
        Assert.Equal("Citrus", Editor(host.Grid).Text);
        Editor(host.Grid).Text = "x";
        Key(host.Grid, Keys.Escape);
        Assert.False(host.Grid.IsEditing);
        Assert.Equal("Citrus", host.Items[2].Name);
        Assert.True(host.Grid.Focused);

        DoubleClick(host.Grid, host.At("Apples"));
        Editor(host.Grid).Text = "Pears";
        Click(host.Grid, host.At("Berries"));
        Assert.Equal("Pears", host.Items[1].Name);
        host.Grid.IsReadOnly = true;
        Key(host.Grid, Keys.F2);
        Assert.False(host.Grid.IsEditing);
    }

    [Fact]
    public void GesturesStartTheEditing()
    {
        using Host host = new Host().Open();
        TreeDataGridTextColumn name = (TreeDataGridTextColumn)host.Grid.Columns[0];
        name.BeginEditGestures = TreeDataGridEditGestures.Tap | TreeDataGridEditGestures.WhenSelected | TreeDataGridEditGestures.Typing;
        Click(host.Grid, host.At("Apples"));
        Assert.False(host.Grid.IsEditing);
        Click(host.Grid, new Point(host.At("Apples").X - 30, host.At("Apples").Y));
        Assert.True(host.Grid.IsEditing);
        Key(host.Grid, Keys.Escape);
        Assert.Equal((true, "Name", "Apples"), (host.Grid.Focused, host.Grid.Source.CurrentColumn?.Header, host.Selected));
        Type(host.Grid, "q");
        Assert.Equal("q", Editor(host.Grid).Text);
        Key(host.Grid, Keys.Enter);
        Assert.Equal("q", host.Items[1].Name);
    }

    [Fact]
    public void ACellThatCanNoLongerBeUsedEndsItsEditing()
    {
        using Host host = new();
        host.Grid.Columns[0].IsEnabledSelector = item => ((Node)item).Done != true;
        host.Open();
        host.Grid.BeginEdit(host.Row("Apples"), host.Grid.Columns[0]);
        Assert.True(host.Grid.IsEditing);
        host.Items[1].Done = true;
        Assert.False(host.Grid.IsEditing);
        Assert.False(host.Grid.BeginEdit(host.Row("Apples"), host.Grid.Columns[0]));
    }

    [Fact]
    public void CheckBoxesAreClicked()
    {
        using Host host = new Host().Open();
        Rectangle cell = host.Grid.GetCellBounds(host.Row("Apples"), host.Grid.Columns[2]);
        Point box = new(cell.X + cell.Width / 2, cell.Y + cell.Height / 2);
        Click(host.Grid, box);
        Assert.True(host.Items[1].Done);
        Key(host.Grid, Keys.Space);
        Assert.False(host.Items[1].Done);
        ((TreeDataGridCheckBoxColumn)host.Grid.Columns[2]).IsThreeState = true;
        Click(host.Grid, box);
        Click(host.Grid, box);
        Assert.Null(host.Items[1].Done);
    }

    [Fact]
    public void RowsAreActivated()
    {
        using Host host = new Host().Open();
        List<string> activated = [];
        host.Grid.RowActivated += (_, e) => activated.Add(e.Item.ToString()!);
        ((TreeDataGridTextColumn)host.Grid.Columns[0]).BeginEditGestures = TreeDataGridEditGestures.F2;
        DoubleClick(host.Grid, host.At("Apples"));
        Key(host.Grid, Keys.Down, Keys.Enter);
        host.Grid.RowActivationGestures = TreeDataGridActivationGestures.Tap;
        Click(host.Grid, host.At("Berries"));
        Key(host.Grid, Keys.Enter);
        Assert.Equal(["Apples", "Citrus", "Berries"], activated);
    }

    // ---- Dragging ----

    [Fact]
    public void RowsAreDragged()
    {
        using Host host = new Host().Open();
        host.Grid.Source.ExpandAll();
        DoEvents();
        Rectangle blueberry = host.Grid.GetRowBounds(host.Row("Blueberry"));
        Mouse(host.Grid, host.At("Cox"), true);
        Mouse(host.Grid, new Point(60, blueberry.Y + 2));
        Assert.Same(Cursors.Hand, host.Grid.Cursor);
        Assert.Equal("Berries Raspberry Blueberry Wild Garden Currant Apples Cox Gala Citrus", host.Names);
        Mouse(host.Grid, new Point(60, blueberry.Y + 2), false);
        Assert.Equal("Berries Raspberry Cox Blueberry Wild Garden Currant Apples Gala Citrus", host.Names);
        Assert.Equal("Cox", host.Selected);

        // Into a row, with everything below it.
        Mouse(host.Grid, host.At("Blueberry"), true);
        Rectangle citrus = host.Grid.GetRowBounds(host.Row("Citrus"));
        Mouse(host.Grid, new Point(60, citrus.Y + citrus.Height / 2));
        Mouse(host.Grid, new Point(60, citrus.Y + citrus.Height / 2), false);
        Assert.Equal("Berries Raspberry Cox Currant Apples Gala Citrus Blueberry Wild Garden", host.Names);

        // Not into itself, and Escape leaves everything.
        Mouse(host.Grid, host.At("Citrus"), true);
        Rectangle wild = host.Grid.GetRowBounds(host.Row("Wild"));
        Mouse(host.Grid, new Point(60, wild.Y + 9));
        Mouse(host.Grid, new Point(60, wild.Y + 9), false);
        Mouse(host.Grid, host.At("Gala"), true);
        Mouse(host.Grid, new Point(60, citrus.Y + 9));
        Key(host.Grid, Keys.Escape);
        Mouse(host.Grid, new Point(60, citrus.Y + 9), false);
        Assert.Equal("Berries Raspberry Cox Currant Apples Gala Citrus Blueberry Wild Garden", host.Names);
    }

    [Fact]
    public void ARowOpensWhileOneRestsOnItAndTheGridScrolls()
    {
        using Host host = new Host(height: 120).Open();
        Mouse(host.Grid, host.At("Citrus"), true);
        Rectangle berries = host.Grid.GetRowBounds(host.Row("Berries"));
        Point middle = new(60, berries.Y + berries.Height / 2);
        Mouse(host.Grid, middle);
        Assert.Equal(3, host.Grid.Rows.Count);
        Thread.Sleep(720);
        host.Grid.DragTick(middle);
        Assert.Equal(6, host.Grid.Rows.Count);
        for (int i = 0; i < 10; i++)
        {
            host.Grid.DragTick(new Point(60, host.Grid.Height - 4));
        }

        Assert.False(host.Grid.GetRowBounds(host.Row("Citrus")).IsEmpty);
        Mouse(host.Grid, middle, false);
    }

    [Fact]
    public void AnotherThreadChangesTheLists()
    {
        using Host host = new Host().Open();
        Thread thread = new(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                host.Items.Insert(0, new Node("t" + i));
            }

            host.Items[^1].Name = "Lemons";
        });
        thread.Start();
        thread.Join();
        DoEvents();
        Assert.Equal(103, host.Grid.Rows.Count);
        Assert.Equal("t99", host.Grid.Rows[0].Item.ToString());
    }

    [Fact]
    public void AltAndArrowsMoveRows()
    {
        using Host host = new Host().Open();
        Click(host.Grid, host.At("Citrus"));
        Key(host.Grid, Keys.Alt | Keys.Up, Keys.Alt | Keys.Right);
        Assert.Equal("Berries Raspberry Blueberry Currant Citrus Apples", host.Names);
        Key(host.Grid, Keys.Alt | Keys.Left);
        Assert.Equal("Berries Raspberry Blueberry Currant Citrus Apples", host.Names);
        Assert.Equal(["Berries", "Citrus", "Apples"], host.Items.Select(i => i.Name));
        Assert.Equal("Citrus", host.Selected);
    }

    [Fact]
    public void TheApplicationDecidesWhereRowsGo()
    {
        using Host host = new Host().Open();
        host.Grid.RowDragOver += (_, e) =>
        {
            if (e.Position == TreeDataGridDropPosition.Inside)
            {
                e.Position = TreeDataGridDropPosition.None;
            }
        };
        Mouse(host.Grid, host.At("Citrus"), true);
        Rectangle apples = host.Grid.GetRowBounds(host.Row("Apples"));
        Mouse(host.Grid, new Point(60, apples.Y + apples.Height / 2));
        Mouse(host.Grid, new Point(60, apples.Y + apples.Height / 2), false);
        Assert.Equal(["Berries", "Apples", "Citrus"], host.Items.Select(i => i.Name));

        host.Grid.Source.SortBy(new TreeDataGridSortDescription("Name"));
        Assert.False(host.Grid.Source.CanMoveRows([host.Row("Citrus")], host.Row("Apples"), TreeDataGridDropPosition.Before));
    }

    // ---- Columns ----

    [Fact]
    public void ColumnsShareTheWidth()
    {
        using Host host = new();
        host.Grid.Columns[0].Width = TreeDataGridLength.Star(2);
        host.Grid.Columns[1].Width = TreeDataGridLength.Parse("*");
        host.Open();
        Assert.Equal((292, 146, 60), (host.Grid.Columns[0].ActualWidth, host.Grid.Columns[1].ActualWidth, host.Grid.Columns[2].ActualWidth));
        host.Grid.Columns[1].Visible = false;
        Assert.Equal(438, host.Grid.Columns[0].ActualWidth);

        // Dragging the edge gives it a width of its own.
        Rectangle header = host.Grid.GetHeaderBounds(host.Grid.Columns[0]);
        Mouse(host.Grid, new Point(header.Right - 1, 10), true);
        Mouse(host.Grid, new Point(header.Right - 101, 10));
        Mouse(host.Grid, new Point(header.Right - 101, 10), false);
        Assert.Equal(338, host.Grid.Columns[0].ActualWidth);
        Assert.False(host.Grid.Source.IsSorted);

        host.Grid.ColumnFitting = TreeDataGridColumnFitting.FitToViewport;
        Assert.Equal(498, host.Grid.Columns[0].ActualWidth + host.Grid.Columns[2].ActualWidth);
    }

    [Fact]
    public void AutoColumnsGrowWithTheirCells()
    {
        using Host host = new();
        host.Grid.Columns[0].Width = TreeDataGridLength.Auto;
        host.Open();
        int width = host.Grid.Columns[0].ActualWidth;
        host.Items[0].Name = new string('m', 40);
        Assert.True(host.Grid.Columns[0].ActualWidth > width + 100);
        host.Items[0].Name = "b";
        Rectangle header = host.Grid.GetHeaderBounds(host.Grid.Columns[0]);
        DoubleClick(host.Grid, new Point(header.Right - 1, 10));
        Assert.True(host.Grid.Columns[0].ActualWidth < width + 10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrozenColumnsStay(bool rtl)
    {
        using Host host = new(width: 260);
        host.Grid.FrozenColumnCount = 1;
        host.Grid.Columns[0].Width = 100;
        host.Grid.Columns[1].Width = 200;
        host.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
        host.Open();
        Rectangle frozen = host.Grid.GetCellBounds(host.Row("Apples"), host.Grid.Columns[0]);
        Click(host.Grid, host.At("Apples"));
        Assert.Equal(rtl, frozen.X > 100);
        Assert.True(host.Grid.GetCellBounds(host.Row("Apples"), host.Grid.Columns[2]).IsEmpty);
        Key(host.Grid, rtl ? Keys.Control | Keys.Left : Keys.Control | Keys.Right, rtl ? Keys.Control | Keys.Left : Keys.Control | Keys.Right);
        Assert.Equal(60, host.Grid.GetCellBounds(host.Row("Apples"), host.Grid.Columns[2]).Width);
        Assert.Equal(frozen, host.Grid.GetCellBounds(host.Row("Apples"), host.Grid.Columns[0]));
        Click(host.Grid, host.Expander("Berries"));
        Assert.Equal(6, host.Grid.Rows.Count);
    }

    [Fact]
    public void WrappedTextsGiveRowsTheirHeight()
    {
        using Host host = new(new(Enumerable.Range(0, 200).Select(i => new Node(string.Join(' ', Enumerable.Repeat("word", i % 7 == 0 ? 40 : 1)) + i))));
        ((TreeDataGridTextColumn)host.Grid.Columns[0]).WrapsText = true;
        host.Open();
        Assert.True(host.Grid.GetRowBounds(host.Grid.Rows[0]).Height > 60);
        Assert.InRange(host.Grid.GetRowBounds(host.Grid.Rows[1]).Height, 20, 30);
        foreach (int index in (int[])[150, 199, 100, 0, 77])
        {
            host.Grid.ScrollIntoView(host.Items[index]);
            Rectangle row = host.Grid.GetRowBounds(host.Grid.Rows[index]);
            Assert.True(row.Height == (index % 7 == 0 ? host.Grid.GetRowBounds(host.Grid.Rows[index]).Height : row.Height) && row.Height > (index % 7 == 0 ? 60 : 19), $"{index}: {row}");
        }

        // Going up by wheel moves what is in view by the wheel, also when rows above turn out to be higher.
        host.Grid.ScrollIntoView(host.Items[199]);
        host.Grid.ScrollIntoView(host.Items[120]);
        TreeDataGridRow seen = host.Grid.HitTest(new Point(50, 60)).Row!;
        int y = host.Grid.GetRowBounds(seen).Bottom;
        Point p = host.Grid.NTClientOriginOnSurface + new Size(50, 150);
        WindowOf(host).Sink.OnMouseWheel(p, 0, 120);
        DoEvents();
        int moved = host.Grid.GetRowBounds(seen).Bottom - y;
        Assert.InRange(moved, 1, 100);
    }

    [Fact]
    public void ControlsOfTemplatesAreUsedAgain()
    {
        using Host host = new(new(Enumerable.Range(0, 1000).Select(i => new Node("n" + i, i % 100))));
        int made = 0, prepared = 0, cleared = 0;
        host.Grid.Columns.AddTemplate("Bar", new TreeDataGridCellTemplate(() => { made++; return new Button(); }, (c, row) => c.Text = ((Node)row.Item).Size.ToString()));
        host.Grid.CellPrepared += (_, _) => prepared++;
        host.Grid.CellClearing += (_, _) => cleared++;
        host.Open();
        for (int i = 0; i < 1000; i += 50)
        {
            host.Grid.ScrollIntoView(host.Items[i]);
            DoEvents();
        }

        Assert.InRange(made, 5, 30);
        Assert.True(prepared > 100);
        Assert.Equal(prepared - cleared, host.Grid.Controls.OfType<Button>().Count(b => b.Visible));
        host.Items[950].Size = 77;
        DoEvents();
        Assert.Contains(host.Grid.Controls.OfType<Button>(), b => b.Visible && b.Text == "77");

        // The focus in a control selects its row.
        host.Grid.Controls.OfType<Button>().First(b => b.Visible && b.Text == "77").Focus();
        Assert.Equal("n950", host.Selected);
    }

    [Fact]
    public void ATemplateEditsItsCell()
    {
        using Host host = new();
        TreeDataGridTemplateColumn column = host.Grid.Columns.AddTemplate("Level", TreeDataGridCellTemplate.For<Label, Node>((l, n) => l.Text = n.Size.ToString()), 80);
        column.CellEditingTemplate = new(() => new NumericUpDown(), (c, row) =>
        {
            NumericUpDown box = (NumericUpDown)c;
            box.Value = ((Node)row.Item).Size;
            box.ValueChanged += (_, _) => ((Node)row.Item).Size = (int)box.Value;
        });
        host.Open();

        // A double click on the label is one on the cell.
        Label label = host.Grid.Controls.OfType<Label>().First(l => l.Text == "10");
        DoubleClick(label, new Point(5, 5));
        Assert.Equal("Apples", host.Selected);
        NumericUpDown editor = host.Grid.Controls.OfType<NumericUpDown>().Single();
        editor.Value = 12;
        Assert.True(host.Grid.CommitEdit());
        DoEvents();
        Assert.Contains(host.Grid.Controls.OfType<Label>(), l => l.Visible && l.Text == "12");
    }

    [Fact]
    public void ASourceBringsColumnsAndIsShared()
    {
        TreeDataGridSource<Node> source = new TreeDataGridSource<Node>(Tree(), n => n.Children)
            .WithRowNumberColumn()
            .WithTextColumn("Name", n => n.Name, (n, v) => n.Name = v, c => c.Width = TreeDataGridLength.Star())
            .WithCheckBoxColumn("Done", n => n.Done, (n, v) => n.Done = v)
            .WithTemplateColumn("Size", "size");
        using Form form = new() { ClientSize = new Size(600, 300) };
        TreeDataGrid a = new() { Dock = DockStyle.Left, Width = 300, Source = source }, b = new() { Dock = DockStyle.Fill, Source = source };
        a.CellTemplates["size"] = b.CellTemplates["size"] = TreeDataGridCellTemplate.For<Label, Node>((l, n) => l.Text = n.Size.ToString());
        form.Controls.Add(b);
        form.Controls.Add(a);
        form.Show();
        DoEvents();
        source.Expand(source.Rows[1]);
        source.SelectedItem = source.Items!.Cast<Node>().First();
        source.SortCommand.Execute("Name");
        DoEvents();
        Assert.Equal(["Apples", "Cox", "Gala", "Berries", "Citrus"], b.Rows.Select(r => r.Item.ToString()));
        Assert.Equal("Berries", a.SelectedItem!.ToString());
        Assert.Equal(5, a.Controls.OfType<Label>().Count(l => l.Visible));
        source.Columns.RemoveAt(3);
        DoEvents();
        Assert.Empty(a.Controls.OfType<Label>());
        source.ResetSortCommand.Execute(null);
        Assert.Equal("Berries", b.Rows[0].Item.ToString());
    }

    // ---- Around it ----

    [Fact]
    public void OnlyItemsInViewAreFollowed()
    {
        ObservableCollection<Node> items = new(Enumerable.Range(0, 5000).Select(i => new Node("n" + i)));
        using (Host host = new Host(items).Open())
        {
            Assert.Equal(1, items[0].Listeners);
            Assert.InRange(items.Sum(i => i.Listeners), 5, 30);
            host.Grid.ScrollIntoView(items[4000]);
            DoEvents();
            Assert.Equal(0, items[0].Listeners);
        }

        Assert.Equal(0, items.Sum(i => i.Listeners));
    }

    [Fact]
    public void ScreenReadersSeeATableThatOpens()
    {
        using Host host = new Host().Open();
        AccessibleObject table = host.Grid.AccessibilityObject;
        Assert.Equal((AccessibleRole.Table, 4), (table.Role, table.GetChildCount()));
        AccessibleObject row = table.GetChild(1)!;
        Assert.Equal(("Berries", "Level 1", "Expand"), (row.Name, row.Value, row.DefaultAction));
        Assert.True(row.State.HasFlag(AccessibleStates.Collapsed));
        row.DoDefaultAction();
        Assert.True(row.State.HasFlag(AccessibleStates.Expanded));
        Assert.Equal("Level 2", table.GetChild(2)!.Value);
        Assert.Equal((AccessibleRole.Cell, "Size", "30"), (row.GetChild(1)!.Role, row.GetChild(1)!.Name, row.GetChild(1)!.Value));
        AccessibleObject check = row.GetChild(2)!;
        check.DoDefaultAction();
        Assert.True(check.State.HasFlag(AccessibleStates.Checked));
        AccessibleObject header = table.GetChild(0)!.GetChild(1)!;
        header.DoDefaultAction();
        Assert.Equal("Sorted ascending", header.Value);
        Click(host.Grid, host.At("Apples"));
        Assert.Equal("Apples", table.GetFocused()!.Name);
        Assert.Equal(row.GetChild(0), table.HitTest(row.GetChild(0)!.Bounds.X + 50, row.Bounds.Y + 5));
    }

    [Fact]
    public void AnAgentReadsAndChangesIt()
    {
        using Host host = new Host().Open();
        IAutomationActions grid = host.Grid;
        grid.Invoke("expand", new Dictionary<string, object?> { ["row"] = "Berries" });
        AutomationDataPage page = ((IAutomationData)host.Grid).GetData(0, 3);
        Assert.Equal(["Path", "Level", "Expanded", "Selected", "Name", "Size", "Done"], page.Columns);
        Assert.Equal((6, "0.0"), (page.Count, page.Rows[1][0]));
        grid.Invoke("set_value", new Dictionary<string, object?> { ["row"] = "0.1", ["column"] = "Size", ["value"] = "42" });
        Assert.Equal(42, host.Items[0].Children[1].Size);
        grid.Invoke("move", new Dictionary<string, object?> { ["row"] = "Citrus", ["target"] = "0", ["position"] = "before" });
        Assert.Equal("Citrus", host.Items[0].Name);
        grid.Invoke("sort", new Dictionary<string, object?> { ["column"] = "Size", ["descending"] = true });
        Assert.Equal("Berries", host.Grid.Rows[0].Item.ToString());
        Assert.ThrowsAny<InvalidOperationException>(() => grid.Invoke("expand", new Dictionary<string, object?> { ["row"] = "Citrus" }));
        Assert.Contains(grid.GetActions(), a => a.Name == "select");
    }

    [Theory]
    [InlineData("windows11-light", 1f, false)]
    [InlineData("windows11-dark", 1.5f, true)]
    public void ItIsDrawn(string theme, float scale, bool rtl)
    {
        Platform.WindowScale = scale;
        Application.SetTheme(theme);
        try
        {
            using Host host = new();
            host.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
            host.Grid.AlternatingRows = true;
            host.Grid.GridLines = TreeDataGridLines.All;
            host.Grid.SelectionMode = TreeDataGridSelectionMode.Multiple;
            host.Open();
            host.Grid.Source.ExpandAll();
            host.Grid.Source.SortBy(new("Size"), new("Name", ListSortDirection.Descending));
            host.Items[0].Done = null;
            host.Items[1].Done = true;
            DoEvents();
            Click(host.Grid, host.At("Apples"));
            Click(host.Grid, host.At("Wild"), Keys.Control);
            host.Grid.BeginEdit(host.Row("Citrus"), host.Grid.Columns[1]);
            Editor(host.Grid).Text = "ten";
            Assert.False(host.Grid.CommitEdit());
            Bitmap picture = Snapshot(host, "tree-data-grid-" + theme);
            Assert.True(picture.Width >= 500 * scale);
        }
        finally
        {
            Application.SetTheme("windows11-light");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomInputKeepsItWhole(int seed)
    {
        Random random = new(seed);
        using Host host = new(width: 380, height: 220);
        TreeDataGrid grid = host.Grid;
        grid.SelectionMode = TreeDataGridSelectionMode.Multiple;
        grid.Columns.AddTemplate("Bar", TreeDataGridCellTemplate.For<ProgressBar, Node>((bar, node) => bar.Value = Math.Clamp(node.Size, 0, 100)), 90);
        ((TreeDataGridTextColumn)grid.Columns[0]).WrapsText = seed % 2 == 0;
        host.RightToLeft = seed == 3 ? RightToLeft.Yes : RightToLeft.No;
        host.Open();
        Keys[] keys = [Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.F2, Keys.F3, Keys.Enter, Keys.Escape, Keys.Tab, Keys.Space, Keys.A, Keys.Add, Keys.Subtract, Keys.Multiply];
        Keys[] held = [Keys.None, Keys.None, Keys.Shift, Keys.Control, Keys.Alt];
        for (int i = 0; i < 400; i++)
        {
            Point p = new(random.Next(grid.Width), random.Next(grid.Height));
            switch (random.Next(14))
            {
                case 0 or 1 or 2:
                    Click(grid, p, held[random.Next(held.Length)]);
                    break;
                case 3:
                    DoubleClick(grid, p);
                    break;
                case 4 or 5 or 6:
                    Key(grid, keys[random.Next(keys.Length)] | held[random.Next(held.Length)]);
                    break;
                case 7:
                    Mouse(grid, p, true);
                    Mouse(grid, new Point(random.Next(grid.Width), random.Next(grid.Height)));
                    grid.DragTick(p);
                    if (random.Next(4) == 0)
                    {
                        Key(grid, Keys.Escape);
                    }

                    Mouse(grid, new Point(random.Next(grid.Width), random.Next(grid.Height)), false);
                    break;
                case 8:
                    Type(grid, "b5");
                    break;
                case 9:
                    TreeDataGridColumn column = grid.Columns[random.Next(grid.Columns.Count)];
                    column.Visible = !column.Visible;
                    grid.Columns[random.Next(grid.Columns.Count)].Width = random.Next(3) switch { 0 => TreeDataGridLength.Auto, 1 => TreeDataGridLength.Star(), _ => random.Next(150) };
                    break;
                case 10:
                    grid.Filter = random.Next(2) == 0 ? null : n => ((Node)n).Size % 2 == 0;
                    grid.SelectionUnit = (TreeDataGridSelectionUnit)random.Next(2);
                    grid.FrozenColumnCount = random.Next(3);
                    break;
                case 11:
                    grid.Columns.Move(random.Next(grid.Columns.Count), random.Next(grid.Columns.Count));
                    break;
                case 12:
                    host.Items.Insert(random.Next(host.Items.Count + 1), new Node("b" + i, i, new Node("child " + i, i)));
                    break;
                case 13 when host.Items.Count > 0:
                    host.Items.RemoveAt(random.Next(host.Items.Count));
                    break;
            }

            DoEvents();
            Assert.Equal(grid.IsEditing, grid.Controls.OfType<TextBox>().Any());
            Assert.All(grid.SelectedRows, r => Assert.NotNull(grid.Source.FindRow(r.Item)));
            Assert.InRange(grid.Controls.OfType<ProgressBar>().Count(b => b.Visible), 0, 20);
        }
    }

    [Fact]
    public void AHundredThousandRowsStayFast()
    {
        ObservableCollection<Node> items = new(Enumerable.Range(0, 1000).Select(i => new Node("Group " + i, i, [.. Enumerable.Range(0, 99).Select(k => new Node($"Item {i}.{k}", (i * 7919 + k * 104729) % 100000))])));
        using Host host = new Host(items, 800, 600).Open();
        Report("expand all", () => host.Grid.Source.ExpandAll(), 1500);
        Assert.Equal(100000, host.Grid.Rows.Count);
        Report("sort", () => host.Grid.Source.SortBy(new TreeDataGridSortDescription("Size")), 3000);
        Report("filter", () => host.Grid.Filter = i => ((Node)i).Size % 10 == 3, 1500);
        host.Grid.Filter = null;
        int row = 0;
        Report("scroll, a page each of 50 times", () =>
        {
            for (int i = 0; i < 50; i++)
            {
                host.Grid.ScrollIntoView(host.Grid.Rows[row = (row + 1997) % 100000]);
                DoEvents();
            }
        }, 5000);

        void Report(string what, Action action, int limit)
        {
            Stopwatch watch = Stopwatch.StartNew();
            action();
            DoEvents();
            Console.WriteLine($"TreeDataGrid 100,000 rows, {what}: {watch.Elapsed.TotalMilliseconds:F0} ms");
            Assert.True(watch.ElapsedMilliseconds < limit, $"{what}: {watch.ElapsedMilliseconds} ms");
        }
    }
}
