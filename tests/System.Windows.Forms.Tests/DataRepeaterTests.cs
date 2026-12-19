// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The DataRepeater (the Wisej.NET control rebuilt for WinForms-NT): items cloned from the template and bound to
///  their records, the virtual list (items reused while scrolling), the current item, the keyboard, adding and
///  deleting, the virtual mode, and the template while designing. Snapshots: artifacts/screenshots/datarepeater-*.png.
/// </summary>
public partial class DataRepeaterTests : HeadlessTest
{
    private sealed class Person : INotifyPropertyChanged
    {
        private string _name = "";
        private int _age;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public int Age
        {
            get => _age;
            set
            {
                _age = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Age)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private static BindingList<Person> People(int count)
    {
        BindingList<Person> people = [];
        for (int i = 0; i < count; i++)
        {
            people.Add(new Person { Name = "Person " + i, Age = 20 + i % 50 });
        }

        return people;
    }

    /// <summary>A repeater with a text box (Name) and a label (Age) in its template, 40 pixels per item.</summary>
    private static DataRepeater CreateRepeater(object? dataSource, Action<DataRepeater>? configure = null)
    {
        DataRepeater repeater = new() { ItemSize = new Size(200, 40) };
        TextBox name = new() { Name = "name", Location = new Point(8, 8), Width = 150 };
        Label age = new() { Name = "age", Location = new Point(170, 11), AutoSize = true };
        if (dataSource is not null)
        {
            name.DataBindings.Add("Text", dataSource, "Name");
            age.DataBindings.Add("Text", dataSource, "Age");
        }

        repeater.ItemTemplate.Controls.Add(name);
        repeater.ItemTemplate.Controls.Add(age);
        configure?.Invoke(repeater);
        repeater.DataSource = dataSource;
        return repeater;
    }

    private static Form Host(Control control, Size clientSize, int padding = 10)
    {
        Form form = new()
        {
            ClientSize = clientSize,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
        };

        control.Bounds = new Rectangle(padding, padding, clientSize.Width - padding * 2, clientSize.Height - padding * 2);
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    private static Point InWindow(Control control, Point client)
    {
        Point screen = control.PointToScreen(client);
        Point origin = control.FindForm()!.PointToScreen(Point.Empty);
        return new Point(screen.X - origin.X, screen.Y - origin.Y);
    }

    private static void ClickAt(Control control, Point client)
    {
        Point p = InWindow(control, client);
        HeadlessWindow window = WindowOf(control.FindForm()!);
        window.MouseMove(p.X, p.Y);
        window.Click(p.X, p.Y);
        DoEvents();
    }

    private static void Press(Control control, Keys key)
    {
        WindowOf(control.FindForm()!).KeyPress(key);
        DoEvents();
    }

    private static string NameOf(DataRepeaterItem item) => item.Controls["name"]!.Text;

    // ---------------------------------------------------------------------------------------------------------
    // Items and binding
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Items_AreClonedFromTheTemplate_AndShowTheirRecords()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        Assert.Equal(100, repeater.ItemCount);
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.Equal(0, repeater.FirstDisplayedItemIndex);

        // 200 pixels of client height at 40 pixels per item: 5 items, not 100.
        DataRepeaterItem[] items = repeater.DisplayedItems;
        Assert.Equal(5, items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            Assert.Equal(i, items[i].ItemIndex);
            Assert.Equal("Person " + i, NameOf(items[i]));
            Assert.Equal((20 + i).ToString(), items[i].Controls["age"]!.Text);
            Assert.Equal(new Rectangle(0, i * 40, repeater.ClientSize.Width, 40), items[i].Bounds);
            Assert.NotSame(repeater.ItemTemplate, items[i]);
            Assert.IsType<TextBox>(items[i].Controls["name"]);
        }

        // The template is not displayed while the application runs.
        Assert.Null(repeater.ItemTemplate.Parent);
        Assert.Same(items[0], repeater.CurrentItem);
        Assert.True(items[0].IsCurrent);
        Assert.False(items[1].IsCurrent);
    }

    [Fact]
    public void Scrolling_ReusesTheItems_ForTheRecordsInView()
    {
        BindingList<Person> people = People(1000);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));
        int cloned = 0;
        List<int> updated = [];
        repeater.ItemCloned += (_, _) => cloned++;
        repeater.ItemUpdate += (_, e) => updated.Add(e.DataRepeaterItem.ItemIndex);

        repeater.ScrollItemIntoView(500, alignWithTop: true);
        DoEvents();

        Assert.Equal(500, repeater.FirstDisplayedItemIndex);
        DataRepeaterItem[] items = repeater.DisplayedItems;

        // The current record (0) keeps its item; the others display the records in view.
        Assert.Equal([0, 500, 501, 502, 503, 504], items.Select(i => i.ItemIndex));
        Assert.Equal("Person 502", NameOf(items[3]));
        Assert.Equal(0, items[1].Top);
        Assert.Contains(502, updated);
        Assert.True(cloned <= 2, $"{cloned} items were cloned to scroll: the items in view are reused.");
        Assert.True(repeater.Controls.Count <= 8, $"{repeater.Controls.Count} controls for 1000 records.");

        // The wheel scrolls the list.
        Point p = InWindow(repeater, new Point(100, 100));
        WindowOf(form).Wheel(p.X, p.Y, -120);
        DoEvents();
        Assert.True(repeater.FirstDisplayedItemIndex > 500);
    }

    [Fact]
    public void Edits_GoToTheRecord_AndRecordChangesToTheItem()
    {
        BindingList<Person> people = People(10);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        // The record changes: its item follows.
        int updates = 0;
        repeater.ItemUpdate += (_, _) => updates++;
        people[2].Name = "Changed";
        Assert.Equal("Changed", NameOf(repeater.DisplayedItems[2]));
        Assert.Equal(1, updates);

        // The user types in the text box of the second item: it becomes the current item, and the record gets the
        // value when the item is left.
        DataRepeaterItem second = repeater.DisplayedItems[1];
        TextBox name = (TextBox)second.Controls["name"]!;
        ClickAt(name, new Point(5, 5));
        Assert.Equal(1, repeater.CurrentItemIndex);
        Assert.True(name.Focused);

        name.Text = "Edited";
        Assert.True(second.Modified);
        Assert.True(repeater.IsCurrentItemModified);
        Assert.Equal("Person 1", people[1].Name);

        repeater.CurrentItemIndex = 3;
        Assert.Equal("Edited", people[1].Name);
        Assert.False(second.Modified);
    }

    [Fact]
    public void CancelEdit_RestoresTheValuesOfTheRecord()
    {
        BindingList<Person> people = People(5);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        TextBox name = (TextBox)repeater.CurrentItem!.Controls["name"]!;
        name.Text = "Typo";
        Assert.True(repeater.IsCurrentItemModified);

        repeater.CancelEdit();
        Assert.Equal("Person 0", name.Text);
        Assert.False(repeater.IsCurrentItemModified);
        Assert.Equal("Person 0", people[0].Name);
    }

    [Fact]
    public void Events_OfTheTemplatesControls_AreCloned()
    {
        BindingList<Person> people = People(5);
        List<string> clicked = [];
        DataRepeater repeater = CreateRepeater(people, r =>
        {
            Button open = new() { Name = "open", Text = "Open", Location = new Point(220, 6), Size = new Size(60, 26) };
            open.Click += (sender, _) => clicked.Add(((DataRepeaterItem)((Control)sender!).Parent!).ItemIndex.ToString());
            r.ItemTemplate.Controls.Add(open);
        });
        using Form form = Host(repeater, new Size(340, 220));

        Button third = (Button)repeater.DisplayedItems[2].Controls["open"]!;
        ClickAt(third, new Point(10, 10));

        Assert.Equal(["2"], clicked);
        Assert.Equal(2, repeater.CurrentItemIndex);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The current item
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CurrentItem_FollowsTheHeaderClick_AndTheDataSource()
    {
        BindingList<Person> people = People(50);
        BindingSource source = new() { DataSource = people };
        DataRepeater repeater = CreateRepeater(source);
        using Form form = Host(repeater, new Size(320, 220));
        List<int> selected = [];
        int indexChanged = 0;
        repeater.ItemSelected += (_, e) => selected.Add(e.DataRepeaterItem.ItemIndex);
        repeater.CurrentItemIndexChanged += (_, _) => indexChanged++;

        // A click on the header of the third item (the header is beside the client area of the item).
        DataRepeaterItem third = repeater.DisplayedItems[2];
        Assert.Equal(new Rectangle(0, 0, 20, 39), third.HeaderRectangle);
        ClickAt(repeater, new Point(10, third.Top + 20));
        Assert.Equal(2, repeater.CurrentItemIndex);
        Assert.Equal(2, source.Position);
        Assert.True(third.Focused);
        Assert.Equal([2], selected);
        Assert.Equal(1, indexChanged);

        // The data source moves: the repeater follows, and scrolls the item into view.
        source.Position = 30;
        DoEvents();
        Assert.Equal(30, repeater.CurrentItemIndex);
        Assert.Equal(30, repeater.CurrentItem!.ItemIndex);
        Assert.InRange(repeater.CurrentItem.Top, 0, repeater.ClientSize.Height - 40);
        Assert.Equal([2, 30], selected);

        Assert.Throws<ArgumentOutOfRangeException>(() => repeater.CurrentItemIndex = 50);
        Assert.Throws<ArgumentOutOfRangeException>(() => repeater.CurrentItemIndex = -1);
    }

    [Fact]
    public void Keyboard_MovesBetweenTheItems_AndTabBetweenTheRecords()
    {
        BindingList<Person> people = People(50);
        DataRepeater repeater = CreateRepeater(people);
        Button after = new() { Text = "After", Bounds = new Rectangle(10, 230, 80, 26) };
        using Form form = Host(repeater, new Size(320, 220));
        form.ClientSize = new Size(320, 270);
        form.Controls.Add(after);
        repeater.Bounds = new Rectangle(10, 10, 300, 202);
        DoEvents();

        // The header gives the focus to the item itself: the arrows move between the items.
        ClickAt(repeater, new Point(10, 20));
        Assert.True(repeater.CurrentItem!.Focused);

        Press(repeater, Keys.Down);
        Assert.Equal(1, repeater.CurrentItemIndex);
        Assert.True(repeater.CurrentItem!.Focused);

        Press(repeater, Keys.PageDown);
        Assert.Equal(6, repeater.CurrentItemIndex);
        Assert.True(repeater.CurrentItem!.Focused);
        Assert.InRange(repeater.CurrentItem.Top, 0, repeater.ClientSize.Height - 40);

        Press(repeater, Keys.End);
        Assert.Equal(49, repeater.CurrentItemIndex);
        Press(repeater, Keys.Home);
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.Equal(0, repeater.FirstDisplayedItemIndex);
        Press(repeater, Keys.Up);
        Assert.Equal(0, repeater.CurrentItemIndex);

        // Tab: the text box of the item, then the text box of the next record.
        Press(repeater, Keys.Tab);
        Assert.True(repeater.CurrentItem!.Controls["name"]!.Focused);
        Press(repeater, Keys.Tab);
        Assert.Equal(1, repeater.CurrentItemIndex);
        Assert.True(repeater.CurrentItem!.Controls["name"]!.Focused);

        // The arrows belong to the text box now.
        Press(repeater, Keys.Down);
        Assert.Equal(1, repeater.CurrentItemIndex);

        Press(repeater, Keys.Tab | Keys.Shift);
        Assert.Equal(0, repeater.CurrentItemIndex);

        // After the last record the focus leaves the repeater.
        repeater.CurrentItemIndex = 49;
        DoEvents();
        Assert.True(repeater.CurrentItem!.Controls["name"]!.Focused);
        Press(repeater, Keys.Tab);
        Assert.True(after.Focused);

        // And comes back to the current item, wherever it is.
        repeater.CurrentItemIndex = 20;
        DoEvents();
        Assert.True(after.Focused);
        Press(repeater, Keys.Tab | Keys.Shift);
        Assert.Equal(20, repeater.CurrentItemIndex);
        Assert.True(repeater.CurrentItem!.ContainsFocus);
        Assert.InRange(repeater.CurrentItem.Top, 0, repeater.ClientSize.Height - 40);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Adding and deleting
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void InsertAndDelete_AddAndRemoveRecords()
    {
        BindingList<Person> people = People(3);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));
        List<string> events = [];
        repeater.ItemsAdded += (_, e) => events.Add("added " + e.ItemIndex);
        repeater.ItemsRemoved += (_, e) => events.Add("removed " + e.ItemIndex);
        repeater.UserAddedItems += (_, e) => events.Add("user added " + e.ItemIndex);
        repeater.UserDeletedItems += (_, e) => events.Add("user deleted " + e.ItemIndex);
        bool cancel = true;
        repeater.UserDeletingItems += (_, e) =>
        {
            events.Add("deleting " + e.ItemIndex);
            e.Cancel = cancel;
        };

        ClickAt(repeater, new Point(10, 20));
        Press(repeater, Keys.Insert);
        Assert.Equal(4, people.Count);
        Assert.Equal(4, repeater.ItemCount);
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.Equal(4, repeater.DisplayedItems.Length);
        Assert.Equal(["added 3", "user added 3"], events);

        // Canceled, then not.
        events.Clear();
        Press(repeater, Keys.Delete);
        Assert.Equal(4, people.Count);
        Assert.Equal(["deleting 3"], events);

        cancel = false;
        events.Clear();
        Press(repeater, Keys.Delete);
        Assert.Equal(3, people.Count);
        Assert.Equal(["deleting 3", "removed 3", "user deleted 3"], events);
        Assert.Equal(3, repeater.DisplayedItems.Length);

        // Not allowed.
        repeater.AllowUserToAddItems = false;
        repeater.AllowUserToDeleteItems = false;
        Press(repeater, Keys.Insert);
        Press(repeater, Keys.Delete);
        Assert.Equal(3, people.Count);

        // From code.
        events.Clear();
        repeater.RemoveAt(0);
        Assert.Equal(2, people.Count);
        Assert.Equal("Person 1", NameOf(repeater.DisplayedItems[0]));
        repeater.AddNew();
        Assert.Equal(3, people.Count);
        Assert.Equal(2, repeater.CurrentItemIndex);
    }

    [Fact]
    public void TheList_FollowsTheChangesOfTheDataSource()
    {
        BindingList<Person> people = People(3);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        people.Insert(0, new Person { Name = "First" });
        Assert.Equal(["First", "Person 0", "Person 1", "Person 2"], repeater.DisplayedItems.Select(NameOf));

        people.RemoveAt(1);
        Assert.Equal(["First", "Person 1", "Person 2"], repeater.DisplayedItems.Select(NameOf));

        people.Clear();
        Assert.Empty(repeater.DisplayedItems);
        Assert.Equal(-1, repeater.CurrentItemIndex);
        Assert.Null(repeater.CurrentItem);

        // Another data source.
        repeater.DataSource = People(2);
        Assert.Equal(2, repeater.DisplayedItems.Length);
        repeater.DataSource = null;
        Assert.Empty(repeater.DisplayedItems);
        Assert.Equal(0, repeater.ItemCount);
        Assert.Throws<InvalidOperationException>(() => repeater.ItemCount = 5);
    }

    [Fact]
    public void ADataTable_IsDisplayedThroughItsDataMember_AndBadValuesAreDataErrors()
    {
        System.Data.DataSet set = new();
        System.Data.DataTable table = set.Tables.Add("People");
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Age", typeof(int));
        for (int i = 0; i < 20; i++)
        {
            table.Rows.Add("Person " + i, 20 + i);
        }

        DataRepeater repeater = new() { ItemSize = new Size(200, 40), DataMember = "People" };
        TextBox name = new() { Name = "name", Location = new Point(8, 8), Width = 150 };
        TextBox age = new() { Name = "age", Location = new Point(170, 8), Width = 60 };
        name.DataBindings.Add("Text", set, "People.Name");
        age.DataBindings.Add("Text", set, "People.Age", true);
        repeater.ItemTemplate.Controls.AddRange([name, age]);
        repeater.DataSource = set;
        List<DataRepeaterDataErrorEventArgs> errors = [];
        repeater.DataError += (_, e) => errors.Add(e);
        using Form form = Host(repeater, new Size(320, 220));

        Assert.Equal(20, repeater.ItemCount);
        Assert.Equal("Person 3", NameOf(repeater.DisplayedItems[3]));
        Assert.Equal("23", repeater.DisplayedItems[3].Controls["age"]!.Text);

        // A value the column refuses: the item stays the current one with what was typed, and DataError says where.
        repeater.CurrentItemIndex = 3;
        DataRepeaterItem item = repeater.CurrentItem!;
        item.Controls["age"]!.Text = "old";
        repeater.CurrentItemIndex = 4;
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.Single(errors);
        Assert.Same(item, errors[0].DataRepeaterItem);
        Assert.Same(item.Controls["age"], errors[0].Control);
        Assert.Equal("Text", errors[0].PropertyName);
        Assert.Equal(23, table.Rows[3]["Age"]);
        Assert.Equal("old", item.Controls["age"]!.Text);
        Assert.True(repeater.IsCurrentItemModified);

        // CancelEdit shows the record again.
        repeater.CancelEdit();
        Assert.Equal("23", item.Controls["age"]!.Text);
        Assert.False(repeater.IsCurrentItemModified);

        // A good one is written when the item is left.
        item.Controls["age"]!.Text = "41";
        repeater.CurrentItemIndex = 4;
        Assert.Equal(4, repeater.CurrentItemIndex);
        Assert.Equal(41, table.Rows[3]["Age"]);
        Assert.Single(errors);
    }

    [Fact]
    public void ItemCloning_LetsTheApplicationBuildTheItems()
    {
        BindingList<Person> people = People(5);
        DataRepeater repeater = CreateRepeater(people);
        int built = 0;

        // The items are created with the data source: the handler is there before it.
        repeater.DataSource = null;
        repeater.ItemCloning += (_, e) =>
        {
            DataRepeaterItem item = new() { BackColor = Color.Beige };
            item.Controls.Add(new TextBox { Name = "name", Location = new Point(40, 8), Width = 100 });
            e.Target = item;
            e.Handled = true;
            built++;
        };
        repeater.DataSource = people;
        using Form form = Host(repeater, new Size(320, 220));

        Assert.Equal(5, built);
        DataRepeaterItem second = repeater.DisplayedItems[1];
        Assert.Equal(Color.Beige, second.BackColor);
        Assert.Equal(new Point(40, 8), second.Controls["name"]!.Location);

        // The bindings of the template apply to the controls of the same name.
        Assert.Equal("Person 1", NameOf(second));
        Assert.Null(second.Controls["age"]);
    }

    [Fact]
    public void PrefetchItems_AndAHiddenScrollBar()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));
        int withBar = repeater.ClientSize.Width;
        Assert.Equal(5, repeater.DisplayedItems.Length);

        repeater.PrefetchItems = 3;
        Assert.Equal(8, repeater.DisplayedItems.Length);
        repeater.ScrollItemIntoView(50, alignWithTop: true);
        Assert.Equal([0, .. Enumerable.Range(47, 11)], repeater.DisplayedItems.Select(i => i.ItemIndex));
        Assert.Equal(50, repeater.FirstDisplayedItemIndex);
        repeater.PrefetchItems = 0;

        // Without its scroll bar the list is as wide as the control, and still scrolls.
        // A layout does not bring the list back to the current item (the active control of the repeater).
        Assert.Equal(50, repeater.FirstDisplayedItemIndex);
        repeater.PerformLayout();
        Assert.Equal(50, repeater.FirstDisplayedItemIndex);

        repeater.ScrollBarVisible = false;
        DoEvents();
        Assert.Equal(50, repeater.FirstDisplayedItemIndex);
        Assert.Equal(repeater.Width - 2, repeater.ClientSize.Width);
        Assert.True(repeater.ClientSize.Width >= withBar);
        Assert.Equal(repeater.ClientSize.Width, repeater.DisplayedItems[^1].Width);
        Point p = InWindow(repeater, new Point(100, 100));
        WindowOf(form).Wheel(p.X, p.Y, -120);
        DoEvents();
        Assert.True(repeater.FirstDisplayedItemIndex > 50);
        repeater.ScrollItemIntoView(99);
        Assert.Equal(99, repeater.DisplayedItems[^1].ItemIndex);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Virtual mode
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void VirtualMode_AsksForTheValues_AndPushesTheEdits()
    {
        string[] names = [.. Enumerable.Range(0, 10000).Select(i => "Row " + i)];
        DataRepeater repeater = CreateRepeater(null);
        repeater.VirtualMode = true;
        repeater.ItemValueNeeded += (_, e) =>
        {
            if (e.Control.Name == "name")
            {
                e.Value = names[e.ItemIndex];
            }
            else
            {
                e.Value = "#" + e.ItemIndex;
            }
        };
        List<string> pushed = [];
        repeater.ItemValuePushed += (_, e) =>
        {
            pushed.Add($"{e.ItemIndex}.{e.Control.Name}.{e.PropertyName}={e.Value}");
            names[e.ItemIndex] = (string)e.Value!;
        };
        using Form form = Host(repeater, new Size(320, 220));

        repeater.ItemCount = 10000;
        Assert.Equal(10000, repeater.ItemCount);
        Assert.Equal(5, repeater.DisplayedItems.Length);
        Assert.Equal("Row 3", NameOf(repeater.DisplayedItems[3]));
        Assert.Equal("#3", repeater.DisplayedItems[3].Controls["age"]!.Text);

        repeater.ScrollItemIntoView(9999);
        Assert.Equal("Row 9999", NameOf(repeater.DisplayedItems[^1]));

        // The default binding property of the text box (Text) is pushed as it changes.
        repeater.CurrentItemIndex = 9999;
        repeater.CurrentItem!.Controls["name"]!.Text = "Last";
        Assert.Equal(["9999.name.Text=Last"], pushed);
        Assert.Equal("Last", names[9999]);

        // New items are the application's.
        int needed = 0;
        repeater.NewItemNeeded += (_, _) =>
        {
            needed++;
            names = [.. names, "New"];
        };
        repeater.AddNew();
        Assert.Equal(1, needed);
        Assert.Equal(10001, repeater.ItemCount);
        Assert.Equal(10000, repeater.CurrentItemIndex);
        Assert.Equal("New", NameOf(repeater.CurrentItem!));

        repeater.RemoveAt(10000);
        Assert.Equal(10000, repeater.ItemCount);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Layout and appearance
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void HorizontalLayout_PlacesTheItemsSideBySide()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = CreateRepeater(people, r =>
        {
            r.LayoutStyle = DataRepeaterLayoutStyles.Horizontal;
            r.ItemSize = new Size(120, 40);
        });
        using Form form = Host(repeater, new Size(420, 160));

        DataRepeaterItem[] items = repeater.DisplayedItems;
        Assert.Equal(4, items.Length);
        Assert.Equal(new Rectangle(120, 0, 120, repeater.ClientSize.Height), items[1].Bounds);

        // The header is above the item, and the separator on its right.
        Assert.Equal(new Rectangle(0, 0, 119, 20), items[1].HeaderRectangle);
        Assert.Equal(new Size(119, repeater.ClientSize.Height - 20), items[1].ClientSize);

        ClickAt(repeater, new Point(130, 10));
        Assert.Equal(1, repeater.CurrentItemIndex);
        Press(repeater, Keys.Right);
        Assert.Equal(2, repeater.CurrentItemIndex);
        Press(repeater, Keys.End);
        Assert.Equal(99, repeater.CurrentItemIndex);
        Assert.Equal(99, repeater.DisplayedItems[^1].ItemIndex);
    }

    [Fact]
    public void HeaderAndBorder_AreAroundTheClientAreaOfTheItems()
    {
        BindingList<Person> people = People(10);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));
        DataRepeaterItem item = repeater.DisplayedItems[0];
        int width = repeater.ClientSize.Width;

        Assert.Equal(new Size(width - 20, 39), item.ClientSize);

        repeater.ItemHeaderSize = 30;
        Assert.Equal(new Size(width - 30, 39), item.ClientSize);
        Assert.Equal(new Size(width - 30, 39), repeater.ItemTemplate.ClientSize);

        repeater.ItemHeaderVisible = false;
        Assert.Equal(new Size(width, 39), item.ClientSize);
        Assert.True(item.HeaderRectangle.IsEmpty);

        repeater.ItemBorderStyle = BorderStyle.None;
        Assert.Equal(new Size(width, 40), item.ClientSize);

        repeater.ResetItemHeaderVisible();
        repeater.ResetItemHeaderSize();
        repeater.ResetItemBorderStyle();
        Assert.Equal(new Size(width - 20, 39), item.ClientSize);

        // The size of the items.
        repeater.ItemSize = new Size(200, 60);
        Assert.Equal(60, repeater.DisplayedItems[1].Top);
        Assert.Equal(60, repeater.DisplayedItems[1].Height);

        // The selection colors apply to the current item only.
        repeater.ItemSelectedBackColor = Color.Navy;
        repeater.ItemSelectedForeColor = Color.White;
        Assert.Equal(Color.Navy, repeater.CurrentItem!.BackColor);
        Assert.Equal(Color.White, repeater.CurrentItem.Controls["age"]!.ForeColor);
        Assert.NotEqual(Color.Navy, repeater.DisplayedItems[1].BackColor);
        repeater.CurrentItemIndex = 1;
        Assert.Equal(Color.Navy, repeater.DisplayedItems[1].BackColor);
        Assert.NotEqual(Color.Navy, repeater.DisplayedItems[0].BackColor);
    }

    [Fact]
    public void ItemUpdate_AdaptsAnItemToItsRecord()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = CreateRepeater(people);
        repeater.DataSource = null;
        repeater.ItemUpdate += (_, e) => e.DataRepeaterItem.BackColor = e.DataRepeaterItem.ItemIndex % 2 == 0 ? Color.White : Color.AliceBlue;
        repeater.DataSource = people;
        using Form form = Host(repeater, new Size(320, 220));

        static void Check(DataRepeater repeater)
            => Assert.All(repeater.DisplayedItems, i => Assert.Equal(i.ItemIndex % 2 == 0 ? Color.White : Color.AliceBlue, i.BackColor));

        Check(repeater);

        // The colors of the items stay theirs when the current item changes, and follow the records while scrolling.
        repeater.CurrentItemIndex = 3;
        Check(repeater);
        repeater.ScrollItemIntoView(51, alignWithTop: true);
        Check(repeater);

        // Until the template changes its own.
        repeater.ItemTemplate.BackColor = Color.Linen;
        Assert.All(repeater.DisplayedItems, i => Assert.Equal(Color.Linen, i.BackColor));
    }

    [Fact]
    public void TheItems_ScaleWithTheForm()
    {
        BindingList<Person> people = People(20);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));
        Rectangle name = repeater.DisplayedItems[1].Controls["name"]!.Bounds;
        Assert.Equal(new Rectangle(8, 8, 150, name.Height), name);

        // The form is scaled (another font or DPI than the one it was designed with).
        form.Scale(new SizeF(2F, 2F));
        DoEvents();

        Assert.Equal(new Size(400, 80), repeater.ItemSize);
        Assert.Equal(80, repeater.DisplayedItems[1].Top);
        Assert.Equal(80, repeater.DisplayedItems[1].Height);
        Rectangle scaled = repeater.DisplayedItems[1].Controls["name"]!.Bounds;
        Assert.Equal(new Point(16, 16), scaled.Location);
        Assert.InRange(scaled.Width, 290, 300);

        // The template too: the items cloned from now on are like the others.
        Assert.Equal(scaled, repeater.ItemTemplate.Controls["name"]!.Bounds);
        people.Add(new Person { Name = "New" });
        repeater.ScrollItemIntoView(20);
        DataRepeaterItem last = repeater.DisplayedItems[^1];
        Assert.Equal(20, last.ItemIndex);
        Assert.Equal(scaled, last.Controls["name"]!.Bounds);
    }

    [Fact]
    public void OnlyItems_CanBeAddedToTheRepeater()
    {
        using DataRepeater repeater = new();
        Assert.Throws<ArgumentException>(() => repeater.Controls.Add(new Button()));
        Assert.Throws<ArgumentOutOfRangeException>(() => repeater.PrefetchItems = 101);
        Assert.Throws<ArgumentOutOfRangeException>(() => repeater.ItemHeaderSize = -1);
        Assert.Throws<InvalidOperationException>(() => repeater.ItemCount = 1);
        Assert.Throws<InvalidOperationException>(repeater.AddNew);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Designing
    // ---------------------------------------------------------------------------------------------------------

    private sealed class DesignSite(IComponent component, string name) : ISite
    {
        public IComponent Component => component;

        public IContainer? Container => null;

        public bool DesignMode => true;

        public string? Name { get; set; } = name;

        public object? GetService(Type serviceType) => null;
    }

    [Fact]
    public void WhileDesigning_TheTemplateIsTheOnlyItem_AndItsSizeIsTheItemSize()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = new();
        repeater.Site = new DesignSite(repeater, "dataRepeater1");

        // As InitializeComponent does it: the template first, then the properties of the repeater.
        repeater.BeginInit();
        TextBox name = new() { Name = "name", Location = new Point(8, 8) };
        name.DataBindings.Add("Text", people, "Name");
        repeater.ItemTemplate.Controls.Add(name);
        repeater.ItemTemplate.Size = new Size(278, 70);
        repeater.DataSource = people;
        repeater.EndInit();
        using Form form = Host(repeater, new Size(320, 220));

        // The template is a child of the repeater (the designer finds it through the ItemTemplate property).
        Assert.Same(repeater, repeater.ItemTemplate.Parent);
        Assert.Equal([repeater.ItemTemplate], repeater.Controls.Cast<Control>());
        Assert.Null(repeater.CurrentItem);
        Assert.Empty(repeater.DisplayedItems);
        Assert.Equal(new Size(200, 70), repeater.ItemSize);
        Assert.Equal(new Rectangle(0, 0, repeater.ClientSize.Width, 70), repeater.ItemTemplate.Bounds);

        // The designer resizes the template from its bottom edge: the items get that height.
        repeater.ItemTemplate.Size = new Size(repeater.ItemTemplate.Width, 90);
        Assert.Equal(new Size(200, 90), repeater.ItemSize);
        Assert.Equal(90, repeater.ItemTemplate.Height);

        // The width of the template is the one of the repeater, whatever is asked.
        repeater.ItemTemplate.Size = new Size(50, 90);
        Assert.Equal(repeater.ClientSize.Width, repeater.ItemTemplate.Width);

        repeater.ItemSize = new Size(200, 50);
        Assert.Equal(50, repeater.ItemTemplate.Height);

        repeater.LayoutStyle = DataRepeaterLayoutStyles.Horizontal;
        Assert.Equal(new Size(200, repeater.ClientSize.Height), repeater.ItemTemplate.Size);
        repeater.ItemTemplate.Size = new Size(150, 10);
        Assert.Equal(new Size(150, 50), repeater.ItemSize);

        using Bitmap _ = (Bitmap)Snapshot(form, "datarepeater-design").Clone();
    }

    [Fact]
    public void TheTemplateSize_WrittenBeforeTheLayoutStyle_IsAppliedInEndInit()
    {
        DataRepeater repeater = new();
        repeater.BeginInit();
        repeater.ItemSize = new Size(100, 100);
        repeater.ItemTemplate.Size = new Size(120, 300);
        repeater.LayoutStyle = DataRepeaterLayoutStyles.Horizontal;
        repeater.Size = new Size(400, 300);
        repeater.EndInit();

        Assert.Equal(new Size(120, 100), repeater.ItemSize);
        Assert.Equal(120, repeater.ItemTemplate.Width);
        repeater.Dispose();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Snapshots
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Snapshots()
    {
        try
        {
            foreach (string theme in new[] { "windows11-light", "windows11-dark" })
            {
                Application.SetTheme(theme);
                BindingList<Person> people = People(40);
                DataRepeater repeater = CreateRepeater(people, r =>
                {
                    CheckBox check = new() { Name = "check", Text = "Active", Location = new Point(210, 9), AutoSize = true };
                    r.ItemTemplate.Controls.Add(check);
                });
                using Form form = Host(repeater, new Size(360, 240));
                repeater.CurrentItemIndex = 2;
                DoEvents();
                using Bitmap vertical = (Bitmap)Snapshot(form, $"datarepeater-vertical-{theme}").Clone();

                // The header of the current item has the highlight color, the others the header color.
                DataRepeaterItem current = repeater.CurrentItem!;
                Point header = InWindow(repeater, new Point(3, current.Top + 3));
                Point other = InWindow(repeater, new Point(3, repeater.DisplayedItems[0].Top + 3));
                Assert.NotEqual(vertical.GetPixel(header.X, header.Y).ToArgb(), vertical.GetPixel(other.X, other.Y).ToArgb());

                repeater.LayoutStyle = DataRepeaterLayoutStyles.Horizontal;
                repeater.ItemSize = new Size(110, 40);
                DoEvents();
                using Bitmap horizontal = (Bitmap)Snapshot(form, $"datarepeater-horizontal-{theme}").Clone();
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }
}
