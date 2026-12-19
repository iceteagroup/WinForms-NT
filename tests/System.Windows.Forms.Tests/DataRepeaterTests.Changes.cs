// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Data;

namespace System.Windows.Forms.Tests;

// The DataRepeater while its list changes and while the user edits: an item keeps its record, what was typed goes to
// that record, the focus stays on the current item, and the events are raised once.
public partial class DataRepeaterTests
{
    private static DataTable PeopleTable(params string[] names)
    {
        DataTable table = new("People");
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Age", typeof(int));
        for (int i = 0; i < names.Length; i++)
        {
            table.Rows.Add(names[i], 20 + i);
        }

        return table;
    }

    /// <summary>A repeater on a table (or a view of it), with text boxes for the name and the age.</summary>
    private static DataRepeater CreateTableRepeater(object dataSource)
    {
        DataRepeater repeater = new() { ItemSize = new Size(200, 40) };
        TextBox name = new() { Name = "name", Location = new Point(8, 8), Width = 150 };
        TextBox age = new() { Name = "age", Location = new Point(170, 8), Width = 60 };
        name.DataBindings.Add("Text", dataSource, "Name");
        age.DataBindings.Add("Text", dataSource, "Age", true);
        repeater.ItemTemplate.Controls.AddRange([name, age]);
        repeater.DataSource = dataSource;
        return repeater;
    }

    [Fact]
    public void AnEdit_StaysWithItsRecord_WhenRowsAreInsertedAndRemoved()
    {
        BindingList<Person> people = People(20);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 320));
        int indexChanged = 0;
        List<int> selected = [];
        repeater.CurrentItemIndexChanged += (_, _) => indexChanged++;
        repeater.ItemSelected += (_, e) => selected.Add(e.DataRepeaterItem.ItemIndex);

        // The user types in the sixth record (not written yet: the binding writes on validation).
        DataRepeaterItem item = repeater.DisplayedItems[5];
        TextBox name = (TextBox)item.Controls["name"]!;
        ClickAt(name, new Point(5, 5));
        name.Text = "Typing";
        Assert.Equal(5, repeater.CurrentItemIndex);
        indexChanged = 0;
        selected.Clear();

        // A row is inserted before it: the item follows its record, with the focus and the text.
        people.Insert(0, new Person { Name = "First" });
        DoEvents();
        Assert.Equal(6, repeater.CurrentItemIndex);
        Assert.Same(item, repeater.CurrentItem);
        Assert.Equal(6, item.ItemIndex);
        Assert.True(name.Focused);
        Assert.Equal("Typing", name.Text);
        Assert.Equal(1, indexChanged);
        Assert.Equal([6], selected);
        Assert.Equal(["First", "Person 0", "Person 1"], repeater.DisplayedItems.Take(3).Select(NameOf));

        // And removed again.
        people.RemoveAt(0);
        DoEvents();
        Assert.Equal(5, repeater.CurrentItemIndex);
        Assert.Same(item, repeater.CurrentItem);
        Assert.Equal("Typing", name.Text);
        Assert.True(name.Focused);
        Assert.Equal(2, indexChanged);

        // What was typed goes to the record it was typed for, and to no other.
        repeater.CurrentItemIndex = 7;
        Assert.Equal("Typing", people[5].Name);
        Assert.Equal("Person 4", people[4].Name);
        Assert.Equal("Person 6", people[6].Name);
    }

    [Fact]
    public void ASortedView_KeepsItsItemsInOrder_WhenAnEditMovesARow()
    {
        DataTable table = PeopleTable("Al", "Bob", "Cy", "Dan", "Eve");
        DataView view = new(table) { Sort = "Name" };
        DataRepeater repeater = CreateTableRepeater(view);
        using Form form = Host(repeater, new Size(320, 320));

        void InOrder(params string[] names)
        {
            Assert.Equal(names, view.Cast<DataRowView>().Select(r => (string)r["Name"]));
            Assert.Equal(names, repeater.DisplayedItems.Select(NameOf));
        }

        InOrder("Al", "Bob", "Cy", "Dan", "Eve");

        // Bob becomes Zed: committed when the user goes to another item, the row moves to the end.
        TextBox bob = (TextBox)repeater.DisplayedItems[1].Controls["name"]!;
        ClickAt(bob, new Point(5, 5));
        bob.Text = "Zed";
        ClickAt(repeater.DisplayedItems[0].Controls["name"]!, new Point(5, 5));
        InOrder("Al", "Cy", "Dan", "Eve", "Zed");
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.Equal("Al", NameOf(repeater.CurrentItem!));

        // The item that shows Cy edits Cy.
        TextBox cy = (TextBox)repeater.DisplayedItems[1].Controls["name"]!;
        ClickAt(cy, new Point(5, 5));
        cy.Text = "Cyd";
        ClickAt(repeater.DisplayedItems[0].Controls["name"]!, new Point(5, 5));
        InOrder("Al", "Cyd", "Dan", "Eve", "Zed");
        Assert.Equal(["Al", "Zed", "Cyd", "Dan", "Eve"], table.Rows.Cast<DataRow>().Select(r => (string)r["Name"]));

        // A row changed from elsewhere moves across the record the user is working on: that record stays the current
        // one, and the moved item shows its new name.
        ClickAt(repeater.DisplayedItems[2].Controls["age"]!, new Point(5, 5));
        Assert.Equal("Dan", NameOf(repeater.CurrentItem!));
        table.Rows[4]["Name"] = "Aaa";
        DoEvents();
        InOrder("Aaa", "Al", "Cyd", "Dan", "Zed");
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.Equal("Dan", NameOf(repeater.CurrentItem!));
        Assert.True(repeater.CurrentItem!.Controls["age"]!.Focused);
        table.Rows[4]["Name"] = "Eve";
        DoEvents();
        InOrder("Al", "Cyd", "Dan", "Eve", "Zed");
        Assert.Equal("Dan", NameOf(repeater.CurrentItem!));

        // A filter that a committed row leaves.
        view.RowFilter = "Name <> 'Gone'";
        TextBox dan = (TextBox)repeater.DisplayedItems[2].Controls["name"]!;
        ClickAt(dan, new Point(5, 5));
        dan.Text = "Gone";
        ClickAt(repeater.DisplayedItems[0].Controls["name"]!, new Point(5, 5));
        InOrder("Al", "Cyd", "Eve", "Zed");
    }

    [Fact]
    public void AValueTheDataRefuses_StaysInTheItem_UntilItIsCorrectedOrCanceled()
    {
        DataTable table = PeopleTable("Al", "Bob", "Cy", "Dan", "Eve");
        DataRepeater repeater = CreateTableRepeater(table);
        List<DataRepeaterDataErrorEventArgs> errors = [];
        repeater.DataError += (_, e) => errors.Add(e);
        using Form form = Host(repeater, new Size(320, 320));

        DataRepeaterItem item = repeater.DisplayedItems[3];
        TextBox age = (TextBox)item.Controls["age"]!;
        ClickAt(age, new Point(5, 5));
        age.Text = "abc";

        // A click on the header of another item: refused once, nothing is lost.
        ClickAt(repeater, new Point(10, repeater.DisplayedItems[1].Top + 20));
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.Single(errors);
        Assert.Same(age, errors[0].Control);
        Assert.Equal("abc", age.Text);
        Assert.True(age.Focused);

        // Tab from the last control of the item: the focus stays in the item.
        Press(repeater, Keys.Tab);
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.True(item.ContainsFocus);
        Assert.Equal("abc", age.Text);

        // Escape cancels what was typed.
        Press(repeater, Keys.Escape);
        Assert.Equal("23", age.Text);
        Assert.False(repeater.IsCurrentItemModified);
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal(23, table.Rows[3]["Age"]);

        // A good value is written when the item is left.
        age.Text = "41";
        ClickAt(repeater, new Point(10, repeater.DisplayedItems[1].Top + 20));
        Assert.Equal(1, repeater.CurrentItemIndex);
        Assert.Equal(41, table.Rows[3]["Age"]);
    }

    [Fact]
    public void TheFocus_StaysOnTheCurrentItem_WhenItsRecordIsDeleted()
    {
        BindingList<Person> people = People(50);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        // The current item is scrolled out of view, then deleted: the item of the record that takes its place has
        // the focus.
        ClickAt(repeater, new Point(10, repeater.DisplayedItems[3].Top + 20));
        Assert.Equal(3, repeater.CurrentItemIndex);
        Point p = InWindow(repeater, new Point(100, 100));
        WindowOf(form).Wheel(p.X, p.Y, -600);
        DoEvents();
        Assert.True(repeater.FirstDisplayedItemIndex > 5);

        Press(repeater, Keys.Delete);
        Assert.Equal(49, people.Count);
        Assert.Equal(3, repeater.CurrentItemIndex);
        Assert.Equal("Person 4", NameOf(repeater.CurrentItem!));
        Assert.True(repeater.CurrentItem!.ContainsFocus);
        Assert.All(repeater.DisplayedItems, i => Assert.Equal(people[i.ItemIndex].Name, NameOf(i)));

        // The only row is deleted: the repeater keeps the focus, and Insert adds a row.
        BindingList<Person> one = People(1);
        repeater.DataSource = one;
        DoEvents();
        ClickAt(repeater, new Point(10, 20));
        Assert.True(repeater.CurrentItem!.Focused);
        Press(repeater, Keys.Delete);
        Assert.Empty(one);
        Assert.Empty(repeater.DisplayedItems);
        Assert.True(repeater.Focused);

        Press(repeater, Keys.Insert);
        Assert.Single(one);
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.True(repeater.CurrentItem!.ContainsFocus);
        Press(repeater, Keys.Insert);
        Assert.Equal(2, one.Count);
        Assert.Equal(1, repeater.CurrentItemIndex);
    }

    [Fact]
    public void AListThatDoesNotReportItsChanges_KeepsAValidCurrentItem()
    {
        List<Person> people = [.. People(4)];
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        // The last row is deleted with the Delete key.
        ClickAt(repeater, new Point(10, repeater.DisplayedItems[3].Top + 20));
        Press(repeater, Keys.Delete);
        Assert.Equal(3, people.Count);
        Assert.Equal(3, repeater.ItemCount);
        Assert.Equal(2, repeater.CurrentItemIndex);
        Assert.Equal("Person 2", NameOf(repeater.CurrentItem!));
        Press(repeater, Keys.Up);
        Assert.Equal(1, repeater.CurrentItemIndex);

        // A row before the current one is removed: the same record stays current.
        repeater.CurrentItemIndex = 2;
        repeater.RemoveAt(0);
        Assert.Equal(1, repeater.CurrentItemIndex);
        Assert.Equal("Person 2", NameOf(repeater.CurrentItem!));
        Assert.Equal(["Person 1", "Person 2"], repeater.DisplayedItems.Select(NameOf));
    }

    [Fact]
    public void VirtualMode_KeepsTheCurrentItem_AndRaisesItsEventsOnce()
    {
        DataRepeater repeater = CreateRepeater(null);
        repeater.VirtualMode = true;
        repeater.ItemValueNeeded += (_, e) => e.Value = e.Control.Name + e.ItemIndex;
        using Form form = Host(repeater, new Size(320, 220));
        int indexChanged = 0;
        List<int> selected = [];
        repeater.CurrentItemIndexChanged += (_, _) => indexChanged++;
        repeater.ItemSelected += (_, e) => selected.Add(e.DataRepeaterItem.ItemIndex);

        repeater.ItemCount = 100;
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.Equal([0], selected);

        // More rows are loaded: the current row stays.
        repeater.CurrentItemIndex = 50;
        repeater.ItemCount = 200;
        Assert.Equal(50, repeater.CurrentItemIndex);
        Assert.Equal("name50", NameOf(repeater.CurrentItem!));
        repeater.ItemCount = 10;
        Assert.Equal(9, repeater.CurrentItemIndex);
        repeater.ItemCount = 100;
        Assert.Equal(9, repeater.CurrentItemIndex);

        // Once per change of the current item.
        indexChanged = 0;
        selected.Clear();
        repeater.AddNew();
        Assert.Equal(100, repeater.CurrentItemIndex);
        Assert.Equal(1, indexChanged);
        Assert.Equal([100], selected);

        repeater.RemoveAt(100);
        Assert.Equal(99, repeater.CurrentItemIndex);
        Assert.Equal(2, indexChanged);

        repeater.RemoveAt(0);
        Assert.Equal(98, repeater.CurrentItemIndex);
        Assert.Equal(3, indexChanged);

        // Another row at the same index.
        repeater.CurrentItemIndex = 0;
        indexChanged = 0;
        repeater.RemoveAt(0);
        Assert.Equal(0, repeater.CurrentItemIndex);
        Assert.Equal(1, indexChanged);

        repeater.ItemCount = 0;
        Assert.Equal(-1, repeater.CurrentItemIndex);
        Assert.Null(repeater.CurrentItem);
    }

    [Fact]
    public void AVeryLongList_ReachesItsLastRecord()
    {
        DataRepeater repeater = CreateRepeater(null, r => r.ItemSize = new Size(200, 200));
        repeater.VirtualMode = true;
        repeater.ItemValueNeeded += (_, e) => e.Value = "#" + e.ItemIndex;
        using Form form = Host(repeater, new Size(320, 420));
        const int Count = 50_000_000;
        repeater.ItemCount = Count;
        int height = repeater.ClientSize.Height;

        repeater.ScrollItemIntoView(Count - 1);
        DataRepeaterItem last = repeater.DisplayedItems[^1];
        Assert.Equal(Count - 1, last.ItemIndex);
        Assert.Equal(height, last.Bottom);
        Assert.Equal("#" + (Count - 1), NameOf(last));

        repeater.ScrollItemIntoView(25_000_000, alignWithTop: true);
        Assert.Equal(25_000_000, repeater.FirstDisplayedItemIndex);
        Assert.Equal(0, repeater.DisplayedItems.First(i => i.ItemIndex == 25_000_000).Top);

        repeater.CurrentItemIndex = 40_000_000;
        Assert.InRange(repeater.CurrentItem!.Top, 0, height - 200);

        // The wheel and the keys still move through the list.
        Point p = InWindow(repeater, new Point(100, 100));
        WindowOf(form).Wheel(p.X, p.Y, -120);
        DoEvents();
        Assert.True(repeater.FirstDisplayedItemIndex > 40_000_000 - 3);
        ClickAt(repeater, new Point(10, repeater.DisplayedItems[1].Top + 20));
        int current = repeater.CurrentItemIndex;
        Press(repeater, Keys.Down);
        Assert.Equal(current + 1, repeater.CurrentItemIndex);
        Assert.InRange(repeater.CurrentItem!.Top, 0, height - 200);
        Press(repeater, Keys.End);
        Assert.Equal(Count - 1, repeater.CurrentItemIndex);
        Assert.Equal(height, repeater.CurrentItem!.Bottom);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The template and its clones
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheItems_AreClonedWhenTheRepeaterIsCreated_FromTheTemplateAsItIsThen()
    {
        BindingList<Person> people = People(20);
        DataRepeater repeater = new() { ItemSize = new Size(200, 40) };

        // The data source first, then the template and the handlers, as code may do it.
        repeater.DataSource = people;
        TextBox name = new() { Name = "name", Location = new Point(8, 8), Width = 150 };
        name.DataBindings.Add("Text", people, "Name");
        CheckBox check = new() { Name = "check", Location = new Point(170, 8), AutoSize = true, Checked = true };
        List<Control?> parents = [];
        check.CheckedChanged += (sender, _) => parents.Add(((Control)sender!).Parent);
        repeater.ItemTemplate.Controls.AddRange([name, check]);
        int cloned = 0, updated = 0, selected = 0;
        repeater.ItemCloned += (_, _) => cloned++;
        repeater.ItemUpdate += (_, _) => updated++;
        repeater.ItemSelected += (_, _) => selected++;
        Assert.Empty(repeater.DisplayedItems);

        using Form form = Host(repeater, new Size(320, 220));
        DataRepeaterItem[] items = repeater.DisplayedItems;
        Assert.Equal(5, items.Length);
        Assert.Equal(5, cloned);
        Assert.Equal(5, updated);
        Assert.Equal(1, selected);
        Assert.Equal("Person 2", NameOf(items[2]));
        Assert.True(((CheckBox)items[2].Controls["check"]!).Checked);

        // The handlers of the application are not called for an item that is being put together.
        Assert.DoesNotContain(null, parents);

        // The template changes: the items are cloned again.
        repeater.ItemTemplate.Controls.Add(new Label { Name = "extra", Text = "More", Location = new Point(230, 10), AutoSize = true });
        Assert.All(repeater.DisplayedItems, i => Assert.Equal("More", i.Controls["extra"]!.Text));
        Assert.Equal("Person 2", NameOf(repeater.DisplayedItems[2]));
    }

    [Fact]
    public void AnchoredControls_KeepTheirPlaceInTheItems()
    {
        BindingList<Person> people = People(10);
        DataRepeater repeater = new() { Size = new Size(300, 200), ItemSize = new Size(200, 60) };
        Size template = repeater.ItemTemplate.ClientSize;
        Button right = new() { Name = "right", Size = new Size(70, 24), Location = new Point(template.Width - 78, 6), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        Label bottom = new() { Name = "bottom", Size = new Size(100, 16), Location = new Point(8, template.Height - 20), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        repeater.ItemTemplate.Controls.AddRange([right, bottom]);
        repeater.DataSource = people;

        using Form form = new() { ClientSize = new Size(340, 240), FormBorderStyle = FormBorderStyle.None };
        repeater.Location = new Point(10, 10);
        form.Controls.Add(repeater);
        form.Show();
        DoEvents();

        // The items are narrower than the template by the scroll bar: the anchored controls keep their distance to
        // the edges they are anchored to.
        DataRepeaterItem item = repeater.DisplayedItems[1];
        Assert.Equal(template.Height, item.ClientSize.Height);
        Assert.True(item.ClientSize.Width < template.Width);
        Assert.Equal(8, item.ClientSize.Width - item.Controls["right"]!.Right);
        Assert.Equal(6, item.Controls["right"]!.Top);
        Assert.Equal(right.Size, item.Controls["right"]!.Size);
        Assert.Equal(bottom.Bounds, item.Controls["bottom"]!.Bounds);

        // The repeater grows: the items with it, and the anchored controls keep their distance to the edge.
        repeater.Width += 100;
        repeater.ItemSize = new Size(200, 80);
        item = repeater.DisplayedItems[1];
        Assert.Equal(8, item.ClientSize.Width - item.Controls["right"]!.Right);
        Assert.Equal(4, item.ClientSize.Height - item.Controls["bottom"]!.Bottom);
    }

    private sealed class Department(string name)
    {
        public string Name { get; } = name;

        public override string ToString() => Name;
    }

    private sealed class ClickRepeater : DataRepeater
    {
        public ClickRepeater()
        {
            ItemSize = new Size(200, 40);
            Button button = new() { Name = "button", Text = "Go", Location = new Point(8, 6), Size = new Size(60, 26) };
            button.Click += Button_Click;
            ItemTemplate.Controls.Add(button);
        }

        public List<int> Clicked { get; } = [];

        private void Button_Click(object? sender, EventArgs e) => Clicked.Add(((DataRepeaterItem)((Control)sender!).Parent!).ItemIndex);
    }

    [Fact]
    public void TheClones_ShareTheDataOfTheTemplate_AndTheHandlersOfADerivedRepeater()
    {
        // The handlers of a class derived from DataRepeater are the handlers of its items.
        ClickRepeater clicks = new() { DataSource = People(5) };
        using (Form first = Host(clicks, new Size(320, 220)))
        {
            ClickAt(clicks.DisplayedItems[2].Controls["button"]!, new Point(10, 10));
            Assert.Equal([2], clicks.Clicked);
        }

        // The objects of a list (the items of a combo box) are the same in every item.
        BindingList<Person> people = People(5);
        Department[] departments = [new("Sales"), new("Support"), new("Design")];
        DataRepeater repeater = CreateRepeater(people, r =>
        {
            ComboBox combo = new() { Name = "combo", Location = new Point(200, 6), Width = 80, DropDownStyle = ComboBoxStyle.DropDownList };
            combo.Items.AddRange(departments);
            r.ItemTemplate.Controls.Add(combo);
        });
        using Form form = Host(repeater, new Size(340, 220));
        ComboBox clone = (ComboBox)repeater.DisplayedItems[1].Controls["combo"]!;
        Assert.Equal(departments, clone.Items.Cast<object>());
        clone.SelectedItem = departments[2];
        Assert.Equal(2, clone.SelectedIndex);
    }

    private sealed class TipForm : Form
    {
        private readonly IContainer components = new Container();

        public TipForm()
        {
            Tip = new ToolTip(components);
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(320, 220);
        }

        public ToolTip Tip { get; }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Fact]
    public void TheToolTips_OfTheTemplate_AreThoseOfTheItems_WhileTheyExist()
    {
        BindingList<Person> people = People(5);
        DataRepeater repeater = CreateRepeater(people);
        using TipForm form = new();
        form.Tip.SetToolTip(repeater.ItemTemplate.Controls["name"]!, "The name");
        repeater.Bounds = new Rectangle(10, 10, 300, 200);
        form.Controls.Add(repeater);
        form.Show();
        DoEvents();

        Control clone = repeater.DisplayedItems[2].Controls["name"]!;
        Assert.Equal("The name", form.Tip.GetToolTip(clone));

        // The items go away: the tool tip lets go of their controls.
        repeater.DataSource = null;
        Assert.True(clone.IsDisposed);
        Assert.Equal(string.Empty, form.Tip.GetToolTip(clone));
        Assert.Equal("The name", form.Tip.GetToolTip(repeater.ItemTemplate.Controls["name"]!));
    }

    [Fact]
    public void AClickOnALabel_MakesItsItemCurrent()
    {
        BindingList<Person> people = People(20);
        DataRepeater repeater = CreateRepeater(people);
        using Form form = Host(repeater, new Size(320, 220));

        DataRepeaterItem third = repeater.DisplayedItems[2];
        ClickAt(third.Controls["age"]!, new Point(3, 3));
        Assert.Equal(2, repeater.CurrentItemIndex);
        Assert.True(third.Focused);
    }

    [Fact]
    public void AHandlerThatScrolls_WhileTheItemsAreLaidOut_IsFollowed()
    {
        BindingList<Person> people = People(100);
        DataRepeater repeater = CreateRepeater(people);
        bool armed = false;
        repeater.ItemUpdate += (_, e) =>
        {
            if (armed && e.DataRepeaterItem.ItemIndex == 3)
            {
                armed = false;
                repeater.ScrollItemIntoView(60, alignWithTop: true);
            }
        };
        using Form form = Host(repeater, new Size(320, 220));
        Assert.Equal(0, repeater.FirstDisplayedItemIndex);

        // Every item reads its record again; the handler of the fourth one scrolls the list.
        armed = true;
        repeater.Refresh();
        DoEvents();

        Assert.False(armed);
        Assert.Equal(60, repeater.FirstDisplayedItemIndex);
        Assert.Equal([0, 60, 61, 62, 63, 64], repeater.DisplayedItems.Select(i => i.ItemIndex));
        Assert.Equal(0, repeater.DisplayedItems[1].Top);
        Assert.All(repeater.DisplayedItems, i => Assert.Equal(people[i.ItemIndex].Name, NameOf(i)));
    }
}
