// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Suite;

namespace System.Windows.Forms.Tests.Suite;

/// <summary>The lookup field: its list, the search, one and several items, values without items, mouse, keys, screen readers, automation.</summary>
public class LookupBoxTests : HeadlessTest
{
    internal sealed class Person(int id, string name, string city, params Person[] team) : INotifyPropertyChanged
    {
        private string _name = name;

        public int Id { get; } = id;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public string City { get; } = city;

        public Person[] Team { get; } = team;

        public event PropertyChangedEventHandler? PropertyChanged;

        internal int Listeners => PropertyChanged?.GetInvocationList().Length ?? 0;

        public override string ToString() => Name;
    }

    private static ObservableCollection<Person> People() =>
    [
        new(1, "Anna Smith", "Berlin"),
        new(2, "Ben Jones", "Paris"),
        new(3, "Chloé Martin", "Lyon"),
        new(4, "Dan Smith", "Paris"),
        new(5, "Eve Brown", "Oslo"),
        new(6, "Joanna Gray", "Rome"),
    ];

    private sealed class Host : Form
    {
        internal readonly LookupBox Box = new() { Name = "person", Bounds = new Rectangle(20, 20, 260, 23), DisplayMemberPath = "Name", ValueMemberPath = "Id" };
        internal readonly TextBox Next = new() { Name = "next", Bounds = new Rectangle(20, 200, 100, 23) };
        internal readonly ObservableCollection<Person> Items = People();
        internal int Changes;
        internal int Commits;

        internal Host(bool multiple = false, bool columns = false)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(100, 60);
            ClientSize = new Size(420, 300);
            Box.SelectionMode = multiple ? LookupSelectionMode.Multiple : LookupSelectionMode.Single;
            if (columns)
            {
                Box.Columns.AddText("Name", "Name", 140);
                Box.Columns.AddText("City", "City", 90);
            }

            Box.ItemsSource = Items;
            Box.SelectionChanged += (_, _) => Changes++;
            Box.SelectionChangeCommitted += (_, _) => Commits++;
            Controls.AddRange(Box, Next);
        }

        internal Host Open()
        {
            Show();
            Box.Focus();
            DoEvents();
            return this;
        }

        internal string Rows => string.Join(' ', Box.List.Rows.Select(r => ((Person)r.Item).Id));

        internal string Values => string.Join(' ', Box.SelectedValues);

        internal string? Current => Box.List.CurrentItem?.Item.ToString();

        internal string Tokens => string.Join('|', Box.ShownTokens.Select(t => t.Text));
    }

    private static void Mouse(Control control, Point p, bool? down = null)
    {
        HeadlessWindow window = WindowOf(control.TopLevelControl!);
        Point s = control.NTClientOriginOnSurface + (Size)p;
        window.MouseMove(s.X, s.Y);
        if (down == true)
        {
            window.MouseDown(s.X, s.Y, MouseButtons.Left);
        }
        else if (down == false)
        {
            window.MouseUp(s.X, s.Y, MouseButtons.Left);
        }

        DoEvents();
    }

    private static void Click(Control control, Point p)
    {
        Mouse(control, p, true);
        Mouse(control, p, false);
    }

    private static Point Middle(Rectangle r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static void ClickRow(Host host, int id)
    {
        TreeDataGrid list = host.Box.List;
        Rectangle row = list.GetRowBounds(list.Rows.Single(r => ((Person)r.Item).Id == id));
        Assert.False(row.IsEmpty);
        Click(list, Middle(row));
    }

    private static void ClickPart(Host host, LookupDropDown.Part part)
    {
        Rectangle bounds = host.Box.Popup!.BoundsOf(part);
        Assert.False(bounds.IsEmpty);
        Click(host.Box.Popup, Middle(bounds));
    }

    private static Point ButtonOf(LookupBox box) => new(box.RightToLeft == RightToLeft.Yes ? 8 : box.Width - 8, 11);

    private static void Key(Form form, params Keys[] keys)
    {
        foreach (Keys key in keys)
        {
            Platform.ModifierKeys = key & Keys.Modifiers;
            WindowOf(form).Sink.OnKeyDown(key, repeat: false);
            WindowOf(form).Sink.OnKeyUp(key);
            Platform.ModifierKeys = Keys.None;
            DoEvents();
        }
    }

    private static void Type(Form form, string text)
    {
        foreach (char c in text)
        {
            WindowOf(form).Sink.OnKeyDown((Keys)char.ToUpperInvariant(c), repeat: false);
            WindowOf(form).Sink.OnTextInput(c.ToString());
            DoEvents();
        }
    }

    // ---- One item ----

    [Fact]
    public void TheUserTakesAnItemWithTheMouse()
    {
        using Host host = new Host().Open();
        Click(host.Box, ButtonOf(host.Box));
        Assert.True(host.Box.DroppedDown);
        Assert.Equal("1 2 3 4 5 6", host.Rows);
        ClickRow(host, 2);
        Assert.False(host.Box.DroppedDown);
        Assert.Equal((2, "Ben Jones", "Ben Jones"), (host.Box.SelectedValue, host.Box.Text, host.Box.Editor.Text));
        Assert.Same(host.Items[1], host.Box.SelectedItem);
        Assert.Equal((1, 1), (host.Changes, host.Commits));

        // It opens where it was, the button closes it, and the focus never left.
        Click(host.Box, ButtonOf(host.Box));
        Assert.Equal("Ben Jones", host.Current);
        Click(host.Box, ButtonOf(host.Box));
        Assert.False(host.Box.DroppedDown);
        Assert.True(host.Box.Focused);

        // The same one again is no change.
        Click(host.Box, ButtonOf(host.Box));
        ClickRow(host, 2);
        Assert.Equal((1, 1), (host.Changes, host.Commits));
    }

    [Fact]
    public void TheUserTakesAnItemWithTheKeyboard()
    {
        using Host host = new Host().Open();
        Key(host, Keys.Down);
        Assert.True(host.Box.DroppedDown);
        Key(host, Keys.Down, Keys.Down, Keys.Down, Keys.Up, Keys.Enter);
        Assert.False(host.Box.DroppedDown);
        Assert.Equal(2, host.Box.SelectedValue);
        Key(host, Keys.F4, Keys.Control | Keys.End, Keys.Escape);
        Assert.False(host.Box.DroppedDown);
        Assert.Equal(2, host.Box.SelectedValue);
        Key(host, Keys.Alt | Keys.Down);
        Assert.True(host.Box.DroppedDown);
        Key(host, Keys.Alt | Keys.Up);
        Assert.False(host.Box.DroppedDown);
        Assert.Equal(1, host.Changes);
    }

    [Theory]
    [InlineData(LookupSearchMode.Words, "smi par", "4")]
    [InlineData(LookupSearchMode.Words, "PARIS", "2 4")]
    [InlineData(LookupSearchMode.Words, "chloe", "3")]
    [InlineData(LookupSearchMode.Words, "anna", "1 6")]
    [InlineData(LookupSearchMode.Words, "zz", "")]
    [InlineData(LookupSearchMode.Contains, "a s", "1")]
    [InlineData(LookupSearchMode.Contains, "smith par", "")]
    [InlineData(LookupSearchMode.StartsWith, "anna", "1")]
    [InlineData(LookupSearchMode.StartsWith, "par", "2 4")]
    [InlineData(LookupSearchMode.StartsWith, "smith", "")]
    public void WhatTheUserWritesIsFound(LookupSearchMode mode, string text, string found)
    {
        using Host host = new Host(columns: true).Open();
        host.Box.SearchMode = mode;
        Type(host, text);
        Assert.True(host.Box.DroppedDown);
        Assert.Equal(found, host.Rows);
        Assert.Equal(text, host.Box.Editor.Text);
        Assert.Null(host.Box.SelectedItem);
    }

    [Fact]
    public void TheBestFitIsTakenWithEnterOrTab()
    {
        using Host host = new Host().Open();
        Type(host, "jo");
        // Ben Jones has it too, Joanna begins with it.
        Assert.Equal("2 6", host.Rows);
        Assert.Equal("Joanna Gray", host.Current);
        Key(host, Keys.Enter);
        Assert.Equal((6, "Joanna Gray"), (host.Box.SelectedValue, host.Box.Editor.Text));

        // The text is selected: the next letters begin again, and Tab goes on to the next field.
        Type(host, "ev");
        Key(host, Keys.Tab);
        Assert.Equal((5, "Eve Brown"), (host.Box.SelectedValue, host.Box.Editor.Text));
        Assert.True(host.Next.Focused);
        Assert.False(host.Box.DroppedDown);
    }

    [Fact]
    public void ATextThatIsNoItemGoes()
    {
        using Host host = new Host();
        host.Box.SelectedValue = 1;
        host.Open();
        host.Changes = 0;
        Type(host, "xyz");
        Assert.Equal("", host.Rows);
        Key(host, Keys.Enter);
        Key(host, Keys.Tab);
        Assert.Equal((1, "Anna Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));

        // Escape too, and leaving with the mouse takes nothing that was only half written.
        host.Box.Focus();
        host.Box.Editor.SelectAll();
        Type(host, "ben");
        Key(host, Keys.Escape);
        Assert.Equal("Anna Smith", host.Box.Editor.Text);
        host.Box.Editor.SelectAll();
        Type(host, "ben");
        host.Next.Focus();
        DoEvents();
        Assert.Equal((1, "Anna Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));
        Assert.Equal(0, host.Changes);

        // The whole text is the item.
        host.Box.Focus();
        host.Box.Editor.SelectAll();
        Type(host, "ben jones");
        host.Next.Focus();
        DoEvents();
        Assert.Equal((2, "Ben Jones"), (host.Box.SelectedValue, host.Box.Editor.Text));
    }

    [Fact]
    public void AnEmptyTextSelectsNothing()
    {
        using Host host = new Host();
        host.Box.SelectedValue = 1;
        host.Open();
        host.Box.Editor.SelectAll();
        Key(host, Keys.Delete);
        Assert.Equal("1 2 3 4 5 6", host.Rows);
        Assert.Equal(1, host.Box.SelectedValue);
        Key(host, Keys.Enter);
        Assert.Null(host.Box.SelectedValue);
        Assert.False(host.Box.DroppedDown);

        host.Box.SelectedValue = 1;
        host.Box.AllowClear = false;
        host.Box.Editor.SelectAll();
        Key(host, Keys.Delete, Keys.Tab);
        Assert.Equal((1, "Anna Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));

        host.Box.AllowClear = true;
        host.Box.ShowClearButton = true;
        DoEvents();
        Click(host.Box, new Point(host.Box.Width - 28, 11));
        Assert.Null(host.Box.SelectedItem);
        Assert.Equal("", host.Box.Editor.Text);
    }

    [Fact]
    public void AValueWaitsForItsItem()
    {
        using Host host = new();
        host.Box.ItemsSource = null;
        host.Box.ValueMemberPath = "";
        host.Box.SelectedValue = 4L;
        host.Box.ValueMemberPath = "Id";
        host.Open();
        Assert.Equal((4L, null, ""), (host.Box.SelectedValue, host.Box.SelectedItem, host.Box.Editor.Text));
        host.Changes = 0;
        host.Box.ItemsSource = host.Items;
        DoEvents();
        Assert.Same(host.Items[3], host.Box.SelectedItem);
        Assert.Equal("Dan Smith", host.Box.Editor.Text);

        // One that the list doesn't have stays as it is, and shows.
        host.Box.SelectedValue = 77;
        Assert.Equal((77, null, "77"), (host.Box.SelectedValue, host.Box.SelectedItem, host.Box.Editor.Text));
        host.Items.Add(new Person(77, "Zoe", "Bonn"));
        DoEvents();
        Assert.Equal("Zoe", host.Box.Editor.Text);

        // And one whose item goes, for a list with others.
        host.Items.RemoveAt(6);
        DoEvents();
        Assert.Equal((77, "Zoe"), (host.Box.SelectedValue, host.Box.Text));
        ObservableCollection<Person> others = [new(77, "Zoe Miller", "Bonn")];
        host.Box.ItemsSource = others;
        DoEvents();
        Assert.Equal("Zoe Miller", host.Box.Editor.Text);
        Assert.Same(others[0], host.Box.SelectedItem);
        Assert.Equal(1, host.Changes);
    }

    [Fact]
    public void ChangesOfTheItemShow()
    {
        Person anna;
        using (Host host = new Host().Open())
        {
            anna = host.Items[0];
            host.Box.SelectedItem = anna;
            anna.Name = "Anna Jones";
            Assert.Equal("Anna Jones", host.Box.Editor.Text);
            Task.Run(() => anna.Name = "Anna Lee").Wait();
            DoEvents();
            Assert.Equal("Anna Lee", host.Box.Editor.Text);
            host.Box.SelectedItem = host.Items[1];
            Assert.Equal(0, anna.Listeners);
            host.Box.SelectedItem = anna;
        }

        Assert.Equal(0, anna.Listeners);
    }

    [Fact]
    public void ATableAndABindingWork()
    {
        using DataTable cities = new();
        cities.Columns.Add("Code", typeof(int));
        cities.Columns.Add("City");
        cities.Rows.Add(10, "Rome");
        cities.Rows.Add(20, "Oslo");
        using DataTable orders = new();
        orders.Columns.Add("CityCode", typeof(long));
        orders.Rows.Add(20L);
        orders.Rows.Add(DBNull.Value);
        using BindingSource source = new() { DataSource = orders };
        using Form form = new();
        LookupBox box = new() { Width = 200, DisplayMemberPath = "City", ValueMemberPath = "Code" };
        box.DataBindings.Add("SelectedValue", source, "CityCode", true, DataSourceUpdateMode.OnPropertyChanged);
        form.Controls.Add(box);
        form.Show();
        box.ItemsSource = cities;
        DoEvents();
        Assert.Equal("Oslo", box.Editor.Text);
        source.MoveNext();
        Assert.Equal("", box.Editor.Text);
        box.Focus();
        Type(form, "ro");
        Key(form, Keys.Enter);
        Assert.Equal(10L, orders.Rows[1]["CityCode"]);
        source.MovePrevious();
        Assert.Equal("Oslo", box.Editor.Text);
        Assert.Equal(20L, orders.Rows[0]["CityCode"]);
    }

    [Fact]
    public void ItemsNeedNoProperties()
    {
        using Form form = new();
        LookupBox box = new() { ItemsSource = new[] { "red", "green", "blue" } };
        form.Controls.Add(box);
        form.Show();
        box.SelectedItem = "green";
        Assert.Equal(("green", "green"), (box.Text, box.SelectedValue));
        box.Text = "BLUE";
        Assert.Equal("blue", box.SelectedItem);
        box.Text = "pink";
        Assert.Equal("blue", box.SelectedItem);
        box.Text = "";
        Assert.Null(box.SelectedItem);
    }

    [Fact]
    public void ATreeIsSearchedAndOpened()
    {
        using Host host = new();
        host.Box.ItemsSource = new[] { new Person(1, "Sales", "", new Person(2, "Ann", ""), new Person(3, "Bob", "")), new Person(4, "Support", "", new Person(5, "Cid", "", new Person(6, "Bobby", ""))) };
        host.Box.ChildrenMemberPath = "Team";
        host.Box.SelectedValue = 6;
        host.Open();
        Assert.Equal("Bobby", host.Box.Editor.Text);
        Key(host, Keys.F4);
        Assert.Equal("Bobby", host.Current);
        Assert.Equal("1 4 5 6", host.Rows);
        Key(host, Keys.Home | Keys.Control, Keys.Right, Keys.Right);
        Assert.Equal("Ann", host.Current);
        Key(host, Keys.Left, Keys.Left);
        Assert.Equal("1 4 5 6", host.Rows);
        Type(host, "bob");
        Assert.Equal("1 3 4 5 6", host.Rows);
        Assert.Equal("Bob", host.Current);
        Key(host, Keys.Enter);
        Assert.Equal(3, host.Box.SelectedValue);
    }

    [Fact]
    public void TheFilterAndUnusableItemsHold()
    {
        using Host host = new Host().Open();
        host.Box.Filter = i => ((Person)i).City == "Paris";
        host.Box.IsEnabledSelector = i => ((Person)i).Id != 4;
        Key(host, Keys.F4);
        Assert.Equal("2 4", host.Rows);
        ClickRow(host, 4);
        Assert.True(host.Box.DroppedDown);
        Assert.Null(host.Box.SelectedItem);
        host.Box.Filter = i => ((Person)i).City != "Paris";
        Assert.Equal("1 3 5 6", host.Rows);
        Type(host, "smith");
        Assert.Equal("1", host.Rows);
        Key(host, Keys.Escape, Keys.F4);
        Assert.Equal("1 3 5 6", host.Rows);
    }

    [Fact]
    public void LettersSearchWhereNobodyWrites()
    {
        using Host host = new Host();
        host.Box.SearchMode = LookupSearchMode.None;
        host.Open();
        Type(host, "d");
        Assert.True(host.Box.DroppedDown);
        Assert.Equal("Dan Smith", host.Current);
        Assert.Equal("1 2 3 4 5 6", host.Rows);
        Key(host, Keys.Space);
        Assert.Equal((4, "Dan Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));
        Click(host.Box.Editor, new Point(40, 5));
        Assert.True(host.Box.DroppedDown);
        Click(host.Box.Editor, new Point(40, 5));
        Assert.False(host.Box.DroppedDown);
        Key(host, Keys.Delete);
        Assert.Null(host.Box.SelectedValue);
    }

    [Fact]
    public void AFieldThatCantBeChangedStays()
    {
        using Host host = new Host(multiple: true);
        host.Box.SelectedValues = [1, 2];
        host.Box.ReadOnly = true;
        host.Open();
        host.Changes = 0;
        Key(host, Keys.F4, Keys.Back, Keys.Down);
        Click(host.Box, ButtonOf(host.Box));
        Type(host, "x");
        foreach (LookupBox.Token token in host.Box.ShownTokens)
        {
            Click(host.Box, new Point(token.Bounds.Right - 6, token.Bounds.Y + 6));
        }

        Assert.False(host.Box.DroppedDown);
        host.Box.ReadOnly = false;
        host.Box.Enabled = false;
        host.Box.DroppedDown = true;
        Assert.False(host.Box.DroppedDown);
        Assert.Equal(("1 2", 0), (host.Values, host.Changes));
    }

    // ---- Several items ----

    [Fact]
    public void SeveralAreCheckedAndTheListStaysOpen()
    {
        using Host host = new Host(multiple: true).Open();
        Key(host, Keys.F4);
        ClickRow(host, 2);
        ClickRow(host, 5);
        ClickRow(host, 1);
        ClickRow(host, 5);
        Assert.True(host.Box.DroppedDown);
        Assert.Equal("2 1", host.Values);
        Assert.Equal("Ben Jones|Anna Smith", host.Tokens);
        Assert.Equal("Ben Jones, Anna Smith", host.Box.Text);
        Assert.Equal((4, 4), (host.Changes, host.Commits));
        Type(host, "smith");
        Assert.Equal("1 4", host.Rows);
        Key(host, Keys.Down, Keys.Enter);
        Assert.Equal("2 1 4", host.Values);

        // The next letter begins a new search.
        Type(host, "e");
        Assert.Equal("e", host.Box.Editor.Text);
        Key(host, Keys.Escape);
        Assert.Equal(("", false), (host.Box.Editor.Text, host.Box.DroppedDown));
        Assert.Equal("2 1 4", host.Values);
    }

    [Fact]
    public void AllOfWhatWasFoundAreTaken()
    {
        using Host host = new Host(multiple: true).Open();
        host.Box.SelectedValues = [5];
        Type(host, "smith");
        Assert.Equal(CheckState.Unchecked, host.Box.AllState);
        ClickPart(host, LookupDropDown.Part.All);
        Assert.Equal("5 1 4", host.Values);
        Assert.Equal(CheckState.Checked, host.Box.AllState);
        ClickRow(host, 1);
        Assert.Equal(CheckState.Indeterminate, host.Box.AllState);
        ClickPart(host, LookupDropDown.Part.All);
        ClickPart(host, LookupDropDown.Part.All);
        Assert.Equal("5", host.Values);
        Key(host, Keys.Escape, Keys.F4, Keys.Control | Keys.A);
        Assert.Equal("5 1 2 3 4 6", host.Values);

        // Only the selected ones, and all again.
        Key(host, Keys.Control | Keys.A);
        Assert.Equal("", host.Values);
        ClickRow(host, 3);
        ClickRow(host, 6);
        ClickPart(host, LookupDropDown.Part.Selected);
        Assert.Equal("3 6", host.Rows);
        Key(host, Keys.F6);
        Assert.Equal("1 2 3 4 5 6", host.Rows);
    }

    [Fact]
    public void TokensAreRemovedWithTheMouseAndTheKeyboard()
    {
        using Host host = new Host(multiple: true);
        host.Box.Width = 380;
        host.Box.SelectedValues = [1, 2, 3];
        host.Open();
        host.Changes = 0;
        Assert.Equal("Anna Smith|Ben Jones|Chloé Martin", host.Tokens);
        Rectangle token = host.Box.ShownTokens[1].Bounds;
        Click(host.Box, new Point(token.Right - 7, token.Y + 8));
        Assert.Equal("1 3", host.Values);
        Key(host, Keys.Left, Keys.Left, Keys.Delete);
        Assert.Equal("3", host.Values);
        Key(host, Keys.Right, Keys.Back);
        Assert.Equal("", host.Values);
        Key(host, Keys.Back, Keys.Left);
        Assert.Equal(3, host.Changes);
        Assert.False(host.Box.DroppedDown);
    }

    [Fact]
    public void TheFieldGrowsAndCountsTheRest()
    {
        using Host host = new Host(multiple: true).Open();
        int height = host.Box.Height;
        Assert.Equal(new ComboBox().Height, height);
        host.Box.SelectedItems = [.. host.Items];
        Assert.Equal(height, host.Box.Height);
        int shown = host.Box.ShownTokens.Count;
        Assert.InRange(shown, 1, 2);
        host.Box.MaxTokenLines = 2;
        Assert.InRange(host.Box.Height, height + 15, height + 25);
        Assert.True(host.Box.ShownTokens.Count > shown);
        host.Box.MaxTokenLines = 9;
        Assert.Equal(6, host.Box.ShownTokens.Count);
        Assert.All(host.Box.ShownTokens, t => Assert.True(host.Box.ClientRectangle.Contains(t.Bounds)));
        Assert.True(host.Box.ClientRectangle.Contains(host.Box.Editor.Bounds));
        host.Box.SelectedItems = [];
        Assert.Equal(height, host.Box.Height);

        // The number opens the list with the selected ones.
        host.Box.MaxTokenLines = 1;
        host.Box.SelectedItems = [.. host.Items.Take(5)];
        LookupBox.Token last = host.Box.ShownTokens[^1];
        Click(host.Box, new Point(last.Bounds.Right + 10, 11));
        Assert.Equal("1 2 3 4 5", host.Rows);

        host.Box.SelectionDisplay = LookupSelectionDisplay.Count;
        Assert.Empty(host.Box.ShownTokens);
    }

    [Fact]
    public void AListIsPasted()
    {
        using Host host = new Host(multiple: true).Open();
        host.Box.Editor.Text = "anna smith; 5;nobody;CHLOE MARTIN";
        Assert.Equal("1 5 3", host.Values);
        Assert.Equal("nobody", host.Box.Editor.Text);
        Assert.Equal(1, host.Changes);
        Key(host, Keys.Tab);
        Assert.Equal("", host.Box.Editor.Text);
        Assert.Equal("1 5 3", host.Values);
    }

    [Fact]
    public void NewItemsAreMade()
    {
        using Host host = new Host(multiple: true).Open();
        host.Box.AllowNewItems = true;
        host.Box.NewItemRequested += (_, e) =>
        {
            if (e.Text != "bad")
            {
                Person made = new(100 + host.Items.Count, e.Text, "");
                host.Items.Add(made);
                e.Item = made;
            }
        };
        Type(host, "Anna");
        // It isn't one of the two with this name in theirs.
        Assert.Null(host.Current);
        ClickPart(host, LookupDropDown.Part.New);
        Assert.Equal("106", host.Values);
        Type(host, "Max;");
        Assert.Equal("106 107", host.Values);
        Type(host, "bad");
        Key(host, Keys.Tab);
        Assert.Equal("106 107", host.Values);
        Assert.Equal("Anna|Max", host.Tokens);

        host.Box.SelectionMode = LookupSelectionMode.Single;
        host.Box.Focus();
        host.Box.Editor.SelectAll();
        Type(host, "Kim");
        Key(host, Keys.Enter);
        Assert.Equal((108, "Kim", false), (host.Box.SelectedValue, host.Box.Editor.Text, host.Box.DroppedDown));
    }

    [Fact]
    public void ThereCanBeAMost()
    {
        using Host host = new Host(multiple: true).Open();
        host.Box.MaxSelectionCount = 2;
        Key(host, Keys.F4);
        ClickRow(host, 1);
        ClickRow(host, 2);
        ClickRow(host, 3);
        Assert.Equal("1 2", host.Values);
        ClickPart(host, LookupDropDown.Part.All);
        Assert.Equal("1 2", host.Values);
        ClickRow(host, 1);
        ClickRow(host, 3);
        Assert.Equal("2 3", host.Values);
    }

    // ---- Items from a server ----

    [Fact]
    public void AProviderFindsTheItems()
    {
        using Host host = new();
        List<(string Text, TaskCompletionSource<IEnumerable> Answer, CancellationToken Token)> asked = [];
        host.Box.SearchDelay = 0;
        host.Box.SearchProvider = (text, token) =>
        {
            asked.Add((text, new TaskCompletionSource<IEnumerable>(), token));
            return asked[^1].Answer.Task;
        };
        host.Box.SelectedItem = new Person(50, "From before", "");
        host.Open();
        host.Box.Editor.SelectAll();
        Type(host, "sm");
        Assert.Equal(["s", "sm"], asked.Select(a => a.Text));
        Assert.True(asked[0].Token.IsCancellationRequested);
        Assert.Contains("...", host.Box.List.EmptyText);

        // The first answer comes last and is of no interest.
        asked[1].Answer.SetResult(new[] { new Person(60, "Smart", ""), new Person(61, "Smith", "") });
        DoEvents();
        asked[0].Answer.SetResult(new[] { new Person(62, "Sam", "") });
        DoEvents();
        Assert.Equal("60 61", host.Rows);
        Key(host, Keys.Down, Keys.Enter);
        Assert.Equal((61, "Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));

        // The list goes, the value stays; a failure is told.
        Key(host, Keys.F4);
        asked[^1].Answer.SetException(new InvalidOperationException("no server"));
        DoEvents();
        Assert.Equal("", host.Rows);
        Assert.Contains("no server", host.Box.List.EmptyText);
        Key(host, Keys.Escape);
        Assert.Equal((61, "Smith"), (host.Box.SelectedValue, host.Box.Editor.Text));
    }

    // ---- The rest ----

    [Fact]
    public void AClickElsewhereClosesTheList()
    {
        using Host host = new Host().Open();
        Type(host, "ben");
        Click(host, new Point(400, 280));
        Assert.False(host.Box.DroppedDown);
        Assert.Equal("", host.Box.Editor.Text);
        Key(host, Keys.F4);
        host.Box.Visible = false;
        DoEvents();
        Assert.False(host.Box.DroppedDown);
    }

    [Fact]
    public void EnterAndEscapeAreForTheFormWhenTheListIsClosed()
    {
        using Host host = new();
        int accepted = 0, cancelled = 0;
        Button ok = new() { Top = 100 }, cancel = new() { Top = 130 };
        ok.Click += (_, _) => accepted++;
        cancel.Click += (_, _) => cancelled++;
        host.Controls.AddRange(ok, cancel);
        (host.AcceptButton, host.CancelButton) = (ok, cancel);
        host.Open();
        Key(host, Keys.F4, Keys.Down, Keys.Enter, Keys.F4, Keys.Escape);
        Assert.Equal((0, 0), (accepted, cancelled));
        Key(host, Keys.Enter, Keys.Escape);
        Assert.Equal((1, 1), (accepted, cancelled));
    }

    [Fact]
    public void ItIsMirrored()
    {
        using Host host = new Host(multiple: true);
        host.RightToLeft = RightToLeft.Yes;
        host.Box.SelectedValues = [1, 2];
        host.Box.Width = 380;
        host.Open();
        Assert.True(host.Box.ShownTokens[0].Bounds.X > host.Box.ShownTokens[1].Bounds.X);
        Key(host, Keys.Right, Keys.Right, Keys.Delete);
        Assert.Equal("2", host.Values);
        Rectangle token = host.Box.ShownTokens[0].Bounds;
        Click(host.Box, new Point(token.X + 7, token.Y + 8));
        Assert.Equal("", host.Values);
        Click(host.Box, ButtonOf(host.Box));
        Assert.True(host.Box.DroppedDown);
        Assert.Equal(host.Box.PointToScreen(new Point(host.Box.Width, 0)).X, host.Box.Popup!.Right);
    }

    [Fact]
    public void TheListGetsAnotherSize()
    {
        using Host host = new();
        host.Box.DropDownResizable = true;
        host.Open();
        Key(host, Keys.F4);
        LookupDropDown list = host.Box.Popup!;
        Size size = list.Size;
        Point grip = Middle(list.BoundsOf(LookupDropDown.Part.Grip));
        Platform.MouseButtons = MouseButtons.Left;
        Mouse(list, grip, true);
        Mouse(list, grip + new Size(60, 40));
        Mouse(list, grip + new Size(60, 40), false);
        Platform.MouseButtons = MouseButtons.None;
        Assert.Equal(size + new Size(60, 40), list.Size);
        Key(host, Keys.Escape, Keys.F4);
        Assert.Equal(size + new Size(60, 40), list.Size);
    }

    [Fact]
    public void ScreenReadersGetNamesRolesAndValues()
    {
        using Host host = new Host(multiple: true);
        host.Box.AccessibleName = "Team";
        host.Box.Width = 380;
        host.Box.SelectedValues = [1, 2];
        host.Open();
        AccessibleObject box = host.Box.AccessibilityObject;
        Assert.Equal((AccessibleRole.ComboBox, "Team", "Anna Smith, Ben Jones"), (box.Role, box.Name, box.Value));
        Assert.True(box.State.HasFlag(AccessibleStates.Collapsed));
        AccessibleObject[] parts = [.. Enumerable.Range(0, box.GetChildCount()).Select(i => box.GetChild(i)!)];
        Assert.Equal(["Team", "Anna Smith", "Ben Jones", "Open"], parts.Select(p => p.Name));
        Assert.Equal([AccessibleRole.Text, AccessibleRole.ListItem, AccessibleRole.ListItem, AccessibleRole.PushButton], parts.Select(p => p.Role));
        Assert.All(parts, p => Assert.False(p.Bounds.IsEmpty));
        parts[1].DoDefaultAction();
        Assert.Equal("2", host.Values);
        box.DoDefaultAction();
        Assert.True(box.State.HasFlag(AccessibleStates.Expanded));
        AccessibleObject list = host.Box.Popup!.AccessibilityObject;
        Assert.Equal(["Select all", "Selected: 1"], Enumerable.Range(1, list.GetChildCount() - 1).Select(i => list.GetChild(i)!.Name));
        Assert.Equal(AccessibleStates.Mixed, list.GetChild(1)!.State);
        list.GetChild(1)!.DoDefaultAction();
        Assert.Equal(6, host.Box.SelectedValues.Count);
    }

    [Fact]
    public void AnAgentUsesIt()
    {
        using Host host = new Host(multiple: true, columns: true).Open();
        IAutomationActions actions = host.Box;
        object? Run(string name, string? argument = null, string parameter = "item")
            => actions.Invoke(name, argument is null ? new Dictionary<string, object?>() : new Dictionary<string, object?> { [parameter] = argument });
        Run("select", "Ben Jones");
        Run("select", "5");
        Assert.Equal("2 5", host.Values);
        Run("unselect", "ben jones");
        Assert.Equal("5", host.Values);
        Assert.ThrowsAny<Exception>(() => Run("select", "nobody"));
        Run("search", "smith", "text");
        AutomationDataPage page = ((IAutomationData)host.Box).GetData(1, 5);
        Assert.Equal(2, page.Count);
        Assert.Equal("Dan Smith", page.Rows.Single()[0]);
        Assert.Equal(["Text", "Value", "Selected", "Name", "City"], page.Columns);
        Run("collapse");
        Run("clear");
        Assert.Equal("", host.Values);
        host.Box.ReadOnly = true;
        Assert.ThrowsAny<Exception>(() => Run("select", "Ben Jones"));
    }

    [Fact]
    public void AnotherThreadChangesTheList()
    {
        using Host host = new Host().Open();
        host.Box.SelectedValue = 9;
        Task.Run(() => host.Items.Add(new Person(9, "Late", ""))).Wait();
        DoEvents();
        Assert.Equal("Late", host.Box.Editor.Text);
        Key(host, Keys.F4);
        Task.Run(() => host.Items.RemoveAt(0)).Wait();
        DoEvents();
        Assert.Equal("2 3 4 5 6 9", host.Rows);
    }

    [Fact]
    public void AClosedFormIsForgotten()
    {
        ObservableCollection<Person> items = People();
        WeakReference form = Use(items);
        for (int i = 0; i < 10 && form.IsAlive; i++)
        {
            DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(form.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Use(ObservableCollection<Person> items)
        {
            Host host = new(multiple: true);
            host.Box.ItemsSource = items;
            host.Open();
            Type(host, "smith");
            Key(host, Keys.Control | Keys.A, Keys.Enter, Keys.Escape);
            host.Close();
            host.Dispose();
            return new WeakReference(host);
        }
    }

    [Fact]
    public void ManyItemsAreFast()
    {
        using Host host = new Host(multiple: true, columns: true).Open();
        List<Person> many = [.. Enumerable.Range(0, 100_000).Select(i => new Person(i, $"Person {i % 977} {i}", $"City {i % 313}"))];
        host.Box.ItemsSource = many;
        long Time(Action action)
        {
            long from = Stopwatch.GetTimestamp();
            action();
            DoEvents();
            return (long)Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        }

        long[] times =
        [
            Time(() => Key(host, Keys.F4)), Time(() => Type(host, "9")), Time(() => Type(host, "9")), Time(() => Type(host, " city 12")),
            Time(() => host.Box.Editor.Text = ""), Time(() => Key(host, Keys.Control | Keys.A)), Time(() => ClickRow(host, 1)), Time(() => host.Box.SelectedValue = 99_999),
        ];
        Assert.Equal(1, host.Box.SelectedCount);
        Assert.True(times.Max() < 4000, "ms: " + string.Join(", ", times));
        Console.WriteLine("LookupBox, 100,000 items, ms (open, first letter, second, 8 letters, no search, all, one of them, value): " + string.Join(", ", times));
    }

    /// <summary>An item that comes while the list is open isn't offered as a new one.</summary>
    [Fact]
    public void ItemsThatComeWhileOpenAreFound()
    {
        using Host host = new Host(multiple: true);
        host.Box.AllowNewItems = true;
        int asked = 0;
        host.Box.NewItemRequested += (_, _) => asked++;
        host.Open();
        Type(host, "Zoe");
        Assert.Equal("Zoe", host.Box.NewText);
        host.Items.Add(new Person(77, "Zoe", "Oslo"));
        DoEvents();
        Assert.Null(host.Box.NewText);
        Key(host, Keys.Control | Keys.Enter);
        Assert.Equal((0, "77"), (asked, host.Values));

        // So is one that has this name now.
        Type(host, "Zo");
        Assert.Equal("Zo", host.Box.NewText);
        host.Items[^1].Name = "Zo";
        DoEvents();
        Assert.Null(host.Box.NewText);
    }

    /// <summary>Random moves of a user, compared after each with what the field must be.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void RandomMoves(int seed)
    {
        Random random = new(seed);
        bool multiple = seed % 2 == 0;
        using Host host = new(multiple, columns: seed % 3 == 0);
        host.RightToLeft = seed % 4 == 0 ? RightToLeft.Yes : RightToLeft.No;
        host.Box.MaxTokenLines = 1 + (seed % 3);
        host.Box.AllowNewItems = seed % 5 == 0;
        host.Box.DropDownResizable = seed % 3 == 1;
        host.Box.ShowClearButton = seed % 2 == 1;
        host.Box.NewItemRequested += (_, e) =>
        {
            Person made = new(1000 + host.Items.Count + random.Next(100000), e.Text, "");
            host.Items.Add(made);
            e.Item = made;
        };
        int commits = 0;
        host.Box.SelectionChangeCommitted += (_, _) => commits++;
        host.Open();
        Keys[] keys = [Keys.Down, Keys.Up, Keys.Enter, Keys.Escape, Keys.F4, Keys.Back, Keys.Delete, Keys.Left, Keys.Right, Keys.Home, Keys.End, Keys.PageDown, Keys.Tab, Keys.F6, Keys.Control | Keys.A, Keys.Control | Keys.Enter, Keys.Shift | Keys.Left];
        string[] texts = ["a", "s", "smith", "jo", " ", "é", ";", "xx", "1", "Eve Brown"];
        for (int step = 0; step < 300; step++)
        {
            string before = host.Values;
            int changes = host.Changes;
            switch (random.Next(12))
            {
                case < 5:
                    Key(host, keys[random.Next(keys.Length)]);
                    break;
                case < 8:
                    Type(host, texts[random.Next(texts.Length)]);
                    break;
                case 8:
                    Click(host.Box, new Point(random.Next(host.Box.Width), random.Next(host.Box.Height)));
                    break;
                case 9 when host.Box.DroppedDown:
                    Click(host.Box.Popup!, new Point(random.Next(host.Box.Popup!.Width), random.Next(host.Box.Popup.Height)));
                    break;
                case 10 when random.Next(4) == 0:
                    if (host.Items.Count > 3 && random.Next(2) == 0)
                    {
                        host.Items.RemoveAt(random.Next(host.Items.Count));
                    }
                    else
                    {
                        host.Items.Insert(0, new Person(200 + step, "New " + step, "Paris"));
                    }

                    break;
                case 11 when random.Next(4) == 0:
                    host.Box.SelectedValue = random.Next(8);
                    break;
                default:
                    host.Box.Focus();
                    break;
            }

            DoEvents();
            string where = $"seed {seed}, step {step}";
            LookupBox box = host.Box;
            Assert.True(multiple || box.SelectedValues.Count <= 1, where);
            Assert.True(box.SelectedValues.Distinct().Count() == box.SelectedValues.Count, where);
            Assert.True((before != host.Values) == (changes != host.Changes), $"{where}: {before} to {host.Values}, {host.Changes - changes} events");
            Assert.True(box.DroppedDown == (box.Popup?.Visible == true), where);
            Assert.True(!box.DroppedDown || box.ContainsFocus, where);
            Assert.True(box.ClientRectangle.Contains(box.Editor.Bounds), where);
            Assert.All(box.ShownTokens, t => Assert.True(box.ClientRectangle.Contains(t.Bounds) && !t.Bounds.IntersectsWith(box.Editor.Bounds), where));
            Assert.True(host.Items.All(i => box.IsSelected(i) == box.SelectedValues.Contains(i.Id)), where);
            if (!box.Focused)
            {
                Assert.True(box.Editor.Text == (multiple ? "" : box.Text), $"{where}: '{box.Editor.Text}', '{box.Text}'");
            }
        }
    }
}
