using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace System.Windows.Forms.Tests;

/// <summary>Bound list controls update only the items that change, with the result of filling the list again.</summary>
public class BoundListTests : HeadlessTest
{
    private sealed class Item(string name)
    {
        public string Name { get; set; } = name;
        public override string ToString() => Name;
    }

    private sealed class CountingListBox : ListBox
    {
        public int Fills { get; private set; }
        protected override void SetItemsCore(IList value)
        {
            Fills++;
            base.SetItemsCore(value);
        }
    }

    private static ListControl Create(string kind) => kind switch
    {
        "ListBox" => new ListBox(),
        "MultiListBox" => new ListBox { SelectionMode = SelectionMode.MultiExtended, HorizontalScrollbar = true },
        "CheckedListBox" => new CheckedListBox(),
        "ComboBox" => new ComboBox(),
        "DropDownList" => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList },
        _ => throw new ArgumentException(kind),
    };

    private static IList Items(ListControl control) => control is ComboBox combo ? combo.Items : ((ListBox)control).Items;

    private static string NativeText(ListControl control, int index)
        => control is ComboBox combo ? combo.NTList.GetText(index) : ((ListBox)control).NTList.GetText(index);

    [Theory]
    [InlineData("ListBox", true)]
    [InlineData("ListBox", false)]
    [InlineData("MultiListBox", true)]
    [InlineData("CheckedListBox", true)]
    [InlineData("CheckedListBox", false)]
    [InlineData("ComboBox", true)]
    [InlineData("ComboBox", false)]
    [InlineData("DropDownList", true)]
    public void RandomChanges_AreShown(string kind, bool withHandle)
    {
        foreach (bool observable in new[] { true, false })
        {
            Random random = new(5);
            Collection<Item> source = observable ? new ObservableCollection<Item>() : new BindingList<Item>();
            using Form form = new();
            ListControl control = Create(kind);
            control.DisplayMember = "Name";
            control.DataSource = source;
            form.Controls.Add(control);
            if (withHandle)
            {
                form.Show();
            }
            else
            {
                _ = control.BindingContext;
            }

            for (int i = 0; i < 300; i++)
            {
                switch (random.Next(8))
                {
                    case 0 or 1 or 2:
                        source.Insert(random.Next(source.Count + 1), new Item("new " + i));
                        break;
                    case 3 when source.Count > 0:
                        source.RemoveAt(random.Next(source.Count));
                        break;
                    case 4 when source.Count > 0:
                        source[random.Next(source.Count)] = new Item("set " + i);
                        break;
                    case 5 when source.Count > 0:
                        (source as ObservableCollection<Item>)?.Move(random.Next(source.Count), random.Next(source.Count));
                        break;
                    case 6 when source.Count > 0 && kind != "MultiListBox":
                        control.SelectedIndex = random.Next(source.Count);
                        break;
                    case 7 when random.Next(10) == 0:
                        source.Clear();
                        break;
                }

                Assert.Equal(source, Items(control).Cast<Item>());
                if (withHandle || control is ListBox)
                {
                    Assert.Equal(((CurrencyManager)form.BindingContext![source]).Position, control.SelectedIndex);
                }

                if (withHandle)
                {
                    for (int j = 0; j < source.Count; j++)
                    {
                        Assert.Equal(source[j].Name, NativeText(control, j));
                    }

                    if (control is ComboBox combo && combo.SelectedIndex >= 0)
                    {
                        Assert.Equal(source[combo.SelectedIndex].Name, combo.Text);
                    }
                }

                if (control is ListBox { SelectionMode: SelectionMode.One } list && list.SelectedIndex >= 0)
                {
                    Assert.Equal(source[list.SelectedIndex], Assert.Single(list.SelectedItems.Cast<Item>()));
                }
            }
        }
    }

    [Fact]
    public void ManyItems_AreAddedFast()
    {
        foreach (string kind in new[] { "ListBox", "CheckedListBox", "ComboBox" })
        {
            BindingList<Item> source = [];
            using Form form = new();
            ListControl control = Create(kind);
            control.DisplayMember = "Name";
            control.DataSource = source;
            form.Controls.Add(control);
            form.Show();
            int formatted = 0;
            control.FormattingEnabled = true;
            control.Format += (sender, e) => formatted++;
            for (int i = 0; i < 500; i++)
            {
                source.Add(new Item("item " + i));
            }

            // Filling the list each time would be 125,000.
            Assert.InRange(formatted, 500, 5000);
        }
    }

    [Fact]
    public void TextsThatChangedWithoutAnEvent_AreReadAgain()
    {
        BindingList<Item> source = [new("a"), new("b")];
        using Form form = new();
        ListBox list = new() { DisplayMember = "Name", DataSource = source };
        ComboBox combo = new() { DisplayMember = "Name", DataSource = source };
        form.Controls.Add(list);
        form.Controls.Add(combo);
        form.Show();
        source[1].Name = "changed";
        source.Add(new("c"));
        Application.DoEvents();
        Assert.Equal("changed", NativeText(list, 1));
        Assert.Equal("changed", NativeText(combo, 1));

        // An explicit reset does it at once.
        source[0].Name = "reset";
        source.ResetBindings();
        Assert.Equal("reset", NativeText(list, 0));
    }

    [Fact]
    public void DerivedControl_StillGetsTheWholeList()
    {
        BindingList<Item> source = [new("a")];
        using Form form = new();
        CountingListBox list = new() { DataSource = source };
        form.Controls.Add(list);
        form.Show();
        int fills = list.Fills;
        source.Add(new("b"));
        Assert.Equal(fills + 1, list.Fills);
        Assert.Equal(2, list.Items.Count);
    }

    [Fact]
    public void SelectedValueChanged_IsRaisedAsBefore()
    {
        BindingList<Item> source = [new("a"), new("b")];
        using Form form = new();
        ListBox list = new() { DataSource = source };
        form.Controls.Add(list);
        form.Show();
        int raised = 0;
        list.SelectedValueChanged += (sender, e) => raised++;
        source.Add(new("c"));
        Assert.True(raised > 0);
        Assert.Equal(0, list.SelectedIndex);
        source.Insert(0, new("d"));
        Assert.Equal(1, list.SelectedIndex);
    }
}
