// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing.Design;
using System.Windows.Forms.Design;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The editors WinForms-NT writes in place of System.Design's: the anchor and dock drop-downs, the string collection
///  editor (string arrays, list box and combo box items) and the collection editor; each found through the property's
///  type, as a property grid or a designer looks it up.
/// </summary>
public class DesignEditorTests : HeadlessTest
{
    private static UITypeEditor? EditorOf(object component, string property)
        => TypeDescriptor.GetProperties(component)[property]!.GetEditor(typeof(UITypeEditor)) as UITypeEditor;

    [Fact]
    public void TheEditors_AreFoundThroughThePropertyTypes()
    {
        using Button button = new();
        using ListBox list = new();
        using ComboBox combo = new();
        using ListView view = new();
        Assert.IsType<AnchorEditor>(EditorOf(button, nameof(Control.Anchor)));
        Assert.IsType<DockEditor>(EditorOf(button, nameof(Control.Dock)));
        Assert.IsAssignableFrom<StringCollectionEditor>(EditorOf(list, nameof(ListBox.Items)));
        Assert.IsAssignableFrom<StringCollectionEditor>(EditorOf(combo, nameof(ComboBox.Items)));
        Assert.IsAssignableFrom<CollectionEditor>(EditorOf(view, nameof(ListView.Columns)));
        using DataGridView grid = new();
        Assert.IsType<DataGridViewColumnCollectionEditor>(EditorOf(grid, nameof(DataGridView.Columns)));
        using MenuStrip menu = new();
        Assert.IsAssignableFrom<ToolStripItemCollectionEditor>(EditorOf(menu, nameof(ToolStrip.Items)));
        Assert.Equal(UITypeEditorEditStyle.DropDown, EditorOf(button, nameof(Control.Anchor))!.GetEditStyle());
        Assert.Equal(UITypeEditorEditStyle.Modal, EditorOf(list, nameof(ListBox.Items))!.GetEditStyle());
    }

    [Fact]
    public void TheAnchorEditor_TogglesTheSideClicked()
    {
        FakeService service = new(control =>
        {
            AnchorEditor.AnchorUI ui = Assert.IsType<AnchorEditor.AnchorUI>(control);
            Rectangle left = ui.Bar(AnchorStyles.Left);
            ui.PressAt(new Point(left.X + left.Width / 2, left.Y + left.Height / 2));
        });
        object? value = new AnchorEditor().EditValue(null, service, AnchorStyles.Top | AnchorStyles.Left);
        Assert.Equal(AnchorStyles.Top, value);

        // The drop-down stays open after a click, as Classic's: Enter or a click outside takes the anchors.
        Assert.False(service.Closed);

        value = new AnchorEditor().EditValue(null, service, AnchorStyles.Top);
        Assert.Equal(AnchorStyles.Top | AnchorStyles.Left, value);
    }

    [Fact]
    public void TheDockEditor_PicksTheButtonClicked()
    {
        FakeService service = new(control => Click(control, DockStyle.Fill));
        Assert.Equal(DockStyle.Fill, new DockEditor().EditValue(null, service, DockStyle.None));
        Assert.True(service.Closed);

        service = new(control => Click(control, DockStyle.None));
        Assert.Equal(DockStyle.None, new DockEditor().EditValue(null, service, DockStyle.Bottom));

        // Closed without a pick: the value stays.
        Assert.Equal(DockStyle.Left, new DockEditor().EditValue(null, new FakeService(_ => { }), DockStyle.Left));

        static void Click(Control control, DockStyle dock)
        {
            DockEditor.DockUI ui = Assert.IsType<DockEditor.DockUI>(control);
            Rectangle cell = ui.Cell(dock);
            ui.ClickAt(new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
        }
    }

    [Fact]
    public void TheStringCollectionEditor_ReplacesTheItems_AndCancelKeepsThem()
    {
        using ListBox list = new();
        list.Items.AddRange(["one", "two"]);
        FakeService service = new(dialog: form =>
        {
            ((TextBox)form.Controls.Find("strings", searchAllChildren: false)[0]).Lines = ["alpha", "beta", "gamma", ""];
            return DialogResult.OK;
        }, shot: "editor-string-collection");
        object? value = EditorOf(list, nameof(ListBox.Items))!.EditValue(null, service, list.Items);
        Assert.Same(list.Items, value);
        Assert.Equal(["alpha", "beta", "gamma"], list.Items.Cast<string>());

        service = new(dialog: _ => DialogResult.Cancel);
        EditorOf(list, nameof(ListBox.Items))!.EditValue(null, service, list.Items);
        Assert.Equal(["alpha", "beta", "gamma"], list.Items.Cast<string>());

        // A string array gets a new array.
        string[] result = Assert.IsType<string[]>(new StringCollectionEditor().EditValue(null, new FakeService(dialog: form =>
        {
            ((TextBox)form.Controls.Find("strings", searchAllChildren: false)[0]).Lines = ["x"];
            return DialogResult.OK;
        }), new[] { "a", "b" }));
        Assert.Equal(["x"], result);
    }

    [Fact]
    public void TheCollectionEditor_AddsRemovesAndReordersItems()
    {
        Items items = [new Item { Name = "first" }, new Item { Name = "second" }];
        FakeService service = new(dialog: form =>
        {
            Button Find(string name) => (Button)form.Controls.Find(name, searchAllChildren: false)[0];
            ListBox list = (ListBox)form.Controls.Find("items", searchAllChildren: false)[0];
            Assert.Equal(["first", "second"], list.Items.Cast<string>());

            // Add (a new Item, selected), then move it up above "second", then remove "first".
            Find("add").PerformClick();
            Assert.Equal(2, list.SelectedIndex);
            Find("up").PerformClick();
            list.SelectedIndex = 0;
            Find("remove").PerformClick();
            return DialogResult.OK;
        }, shot: "editor-collection");

        object? value = new CollectionEditor(typeof(Items)).EditValue(null, service, items);
        Assert.Same(items, value);
        Assert.Equal(2, items.Count);
        Assert.Null(items[0].Name);
        Assert.Equal("second", items[1].Name);
    }

    /// <summary>
    ///  The groups of a list can be chosen for its items in the dialog, also for an item that is not in the list yet, and
    ///  the items keep them.
    /// </summary>
    [Theory]
    [InlineData(DialogResult.OK)]
    [InlineData(DialogResult.Cancel)]
    public void TheListViewItemEditor_SetsTheGroupOfItems(DialogResult result)
    {
        using ListView listView = new();
        ListViewGroup one = new("One");
        ListViewGroup two = new("Two");
        listView.Groups.AddRange([one, two]);
        ListViewItem existing = listView.Items.Add(new ListViewItem("existing", one));
        FakeService service = new(dialog: form =>
        {
            PropertyGrid grid = (PropertyGrid)form.Controls.Find("properties", searchAllChildren: false)[0];
            Button add = (Button)form.Controls.Find("add", searchAllChildren: false)[0];
            add.PerformClick();
            ListViewItem added = (ListViewItem)grid.SelectedObject!;
            PropertyDescriptor property = TypeDescriptor.GetProperties(added)["Group"]!;
            TypeDescriptorContext context = new(added);
            Assert.Equal([one, two, null], property.Converter.GetStandardValues(context)!.Cast<ListViewGroup?>());
            property.SetValue(added, property.Converter.ConvertFrom(context, null, "Two"));

            // A second one that is removed again must not stay in the group.
            add.PerformClick();
            ((ListViewItem)grid.SelectedObject!).Group = two;
            ((Button)form.Controls.Find("remove", searchAllChildren: false)[0]).PerformClick();
            return result;
        });

        PropertyDescriptor items = TypeDescriptor.GetProperties(listView)["Items"]!;
        new ListViewItemCollectionEditor(typeof(ListView.ListViewItemCollection)).EditValue(new TypeDescriptorContext(listView, items), service, listView.Items);
        Assert.Same(one, existing.Group);
        Assert.Equal([existing], one.Items.Cast<ListViewItem>());
        if (result == DialogResult.OK)
        {
            Assert.Equal(2, listView.Items.Count);
            Assert.Same(two, listView.Items[1].Group);
            Assert.Equal([listView.Items[1]], two.Items.Cast<ListViewItem>());
        }
        else
        {
            Assert.Equal([existing], listView.Items.Cast<ListViewItem>());
            Assert.Empty(two.Items.Cast<ListViewItem>());
        }
    }

    /// <summary>Several items of one list selected in a property grid can be put into a group together.</summary>
    [Fact]
    public void TheListViewGroupConverter_ListsTheGroupsOfSeveralItems()
    {
        using ListView listView = new();
        using ListView other = new();
        ListViewGroup group = new("One");
        listView.Groups.Add(group);
        ListViewItem[] items = [listView.Items.Add("a"), listView.Items.Add("b")];
        TypeConverter converter = TypeDescriptor.GetConverter(typeof(ListViewGroup));
        TypeDescriptorContext context = new(items);
        Assert.Equal([group, null], converter.GetStandardValues(context)!.Cast<ListViewGroup?>());
        Assert.True(converter.CanConvertFrom(context, typeof(string)));
        Assert.Same(group, converter.ConvertFrom(context, null, "One"));

        // Items of different lists have no group in common.
        Assert.Null(converter.GetStandardValues(new TypeDescriptorContext(new[] { items[0], other.Items.Add("c") })));
    }

    private sealed class TypeDescriptorContext(object instance, PropertyDescriptor? property = null) : ITypeDescriptorContext
    {
        public IContainer? Container => null;

        public object Instance => instance;

        public PropertyDescriptor? PropertyDescriptor => property;

        public object? GetService(Type serviceType) => null;

        public void OnComponentChanged()
        {
        }

        public bool OnComponentChanging() => true;
    }

    /// <summary>A long item name widens the dialog so "properties" stays readable; the list of members does not grow.</summary>
    [Fact]
    public void TheCollectionEditor_WidensForALongItemName()
    {
        string name = new('N', 60);
        Items items = [new Item { Name = name }];
        FakeService service = new(dialog: form =>
        {
            Label heading = (Label)form.Controls.Find("propertiesLabel", searchAllChildren: false)[0];
            ListBox list = (ListBox)form.Controls.Find("items", searchAllChildren: false)[0];
            PropertyGrid grid = (PropertyGrid)form.Controls.Find("properties", searchAllChildren: false)[0];
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.HidePrefix;
            int needed = TextRenderer.MeasureText(heading.Text, heading.Font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            Assert.Contains(name, heading.Text);
            Assert.True(heading.Width >= needed + 16, $"heading is {heading.Width}, the text needs {needed}");
            Assert.InRange(Math.Abs(heading.Right - grid.Right), 0, 2);
            Assert.True(list.Width < heading.Width);
            return DialogResult.Cancel;
        }, shot: "editor-collection-long-name");
        new CollectionEditor(typeof(Items)).EditValue(null, service, items);
        Assert.Equal(name, items[0].Name);
    }

    /// <summary>An item of <see cref="Items"/>, the collection's indexer type.</summary>
    public sealed class Item
    {
        public string? Name { get; set; }
    }

    public sealed class Items : Collection<Item>
    {
    }

    /// <summary>An editor service that runs a step instead of showing the drop-down or the dialog.</summary>
    /// <summary>The column editor adds a column of the type chosen next to Add, with a header text.</summary>
    [Fact]
    public void TheColumnEditor_AddsAColumnOfTheChosenType()
    {
        using DataGridView grid = new();
        FakeService service = new(dialog: form =>
        {
            ComboBox types = (ComboBox)form.Controls.Find("types", searchAllChildren: false)[0];
            Assert.True(types.Visible);
            types.SelectedIndex = types.Items.IndexOf(nameof(DataGridViewCheckBoxColumn));
            ((Button)form.Controls.Find("add", searchAllChildren: false)[0]).PerformClick();
            return DialogResult.OK;
        }, shot: "editor-columns");
        UITypeEditor editor = EditorOf(grid, nameof(DataGridView.Columns))!;
        editor.EditValue(null, service, grid.Columns);
        DataGridViewColumn column = Assert.Single(grid.Columns.Cast<DataGridViewColumn>());
        Assert.IsType<DataGridViewCheckBoxColumn>(column);
        Assert.Equal("Column", column.HeaderText);
    }

    /// <summary>The strip item editor adds an item of the type chosen (a separator here) to the strip.</summary>
    [Fact]
    public void TheStripItemEditor_AddsAnItemOfTheChosenType()
    {
        using ToolStrip strip = new();
        FakeService service = new(dialog: form =>
        {
            ComboBox types = (ComboBox)form.Controls.Find("types", searchAllChildren: false)[0];
            types.SelectedIndex = types.Items.IndexOf(nameof(ToolStripSeparator));
            ((Button)form.Controls.Find("add", searchAllChildren: false)[0]).PerformClick();
            return DialogResult.OK;
        }, shot: "editor-strip-items");
        EditorOf(strip, nameof(ToolStrip.Items))!.EditValue(null, service, strip.Items);
        Assert.IsType<ToolStripSeparator>(Assert.Single(strip.Items.Cast<ToolStripItem>()));
    }

    /// <summary>The format string editor: found for a cell style's Format and a list control's FormatString; Currency with 3 decimals is "C3".</summary>
    [Fact]
    public void TheFormatStringEditor_WritesTheFormatOfTheTypeChosen()
    {
        DataGridViewCellStyle style = new() { Format = "N2" };
        using ComboBox combo = new();
        Assert.IsType<FormatStringEditor>(EditorOf(style, nameof(DataGridViewCellStyle.Format)));
        UITypeEditor editor = Assert.IsType<FormatStringEditor>(EditorOf(combo, nameof(ListControl.FormatString)));
        Assert.Equal(UITypeEditorEditStyle.Modal, editor.GetEditStyle());

        FakeService service = new(dialog: form =>
        {
            ListBox types = (ListBox)form.Controls.Find("formatType", searchAllChildren: false)[0];
            Assert.Equal("Numeric", types.SelectedItem);
            types.SelectedItem = "Currency";
            ((NumericUpDown)form.Controls.Find("decimals", searchAllChildren: false)[0]).Value = 3;
            return DialogResult.OK;
        }, shot: "editor-format-string");
        Assert.Equal("C3", editor.EditValue(null, service, style.Format));

        // A date and time format; Cancel keeps the value.
        service = new(dialog: form =>
        {
            ((ListBox)form.Controls.Find("formatType", searchAllChildren: false)[0]).SelectedItem = "Date Time";
            ((ListBox)form.Controls.Find("dateFormats", searchAllChildren: false)[0]).SelectedItem = "D";
            return DialogResult.OK;
        });
        Assert.Equal("D", editor.EditValue(null, service, ""));
        Assert.Equal("N2", editor.EditValue(null, new FakeService(dialog: _ => DialogResult.Cancel), "N2"));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("N0", 1)]
    [InlineData("C2", 2)]
    [InlineData("g", 3)]
    [InlineData("E5", 4)]
    [InlineData("0.00%", 5)]
    public void TheFormatStringDialog_KnowsTheFormatType(string format, int type) => Assert.Equal(type, FormatStringDialog.FormatTypeOf(format));

    private sealed class FakeService(Action<Control>? dropDown = null, Func<Form, DialogResult>? dialog = null, string? shot = null) : IWindowsFormsEditorService, IServiceProvider
    {
        public bool Closed { get; private set; }

        public void CloseDropDown() => Closed = true;

        public void DropDownControl(Control? control) => dropDown?.Invoke(control!);

        /// <summary>The dialog is shown (not modally), the step runs, and the dialog closes with the step's result.</summary>
        public DialogResult ShowDialog(Form dialogForm)
        {
            dialogForm.Show();
            DoEvents();
            DialogResult result = dialog?.Invoke(dialogForm) ?? DialogResult.Cancel;
            if (shot is not null)
            {
                // A picture of the dialog for a look (screenshots/editor-*.png).
                Snapshot(dialogForm, shot);
            }

            dialogForm.Close();
            return result;
        }

        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
    }
}
