// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ListBoxTests : HeadlessTest
{
    private static (Form Form, T List) Create<T>(Action<T>? configure = null, int itemCount = 20, Size? clientSize = null)
        where T : ListBox, new()
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(50, 50),
            ClientSize = clientSize ?? new Size(260, 200),
        };

        T list = new() { Location = new Point(10, 10), Size = new Size(150, 120) };
        for (int i = 0; i < itemCount; i++)
        {
            list.Items.Add($"Item {i}");
        }

        configure?.Invoke(list);
        form.Controls.Add(list);
        form.Show();
        list.Focus();
        DoEvents();
        return (form, list);
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    /// <summary>The center of an item, in form client coordinates.</summary>
    private static Point ItemPoint(ListBox list, int index)
    {
        Rectangle r = list.GetItemRectangle(index);
        return new Point(list.Left + list.ClientRectangle.Left + 2 + r.X + r.Width / 2, list.Top + 2 + r.Y + r.Height / 2);
    }

    private static void ClickItem(Form form, ListBox list, int index, Keys modifiers = Keys.None)
    {
        Point p = ItemPoint(list, index);
        Platform.ModifierKeys = modifiers;
        try
        {
            W(form).Click(p.X, p.Y);
        }
        finally
        {
            Platform.ModifierKeys = Keys.None;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void DefaultMetrics_MatchWindows()
    {
        (Form form, ListBox list) = Create<ListBox>(itemCount: 3);
        using (form)
        {
            Assert.Equal(15, list.ItemHeight);

            // IntegralHeight: the client height is a multiple of the item height (120 - 4 = 116 -> 105).
            Assert.Equal(109, list.Height);
            Assert.Equal(105, list.ClientSize.Height);

            // No scroll bar for 3 items.
            Assert.Equal(146, list.ClientSize.Width);
            Assert.Equal(new Rectangle(0, 15, 146, 15), list.GetItemRectangle(1));
        }
    }

    [Fact]
    public void ManyItems_ShowTheVerticalScrollBar_AndScroll()
    {
        (Form form, ListBox list) = Create<ListBox>();
        using (form)
        {
            Assert.Equal(146 - SystemInformation.VerticalScrollBarWidth, list.ClientSize.Width);
            Assert.Equal(0, list.TopIndex);

            list.TopIndex = 5;
            Assert.Equal(5, list.TopIndex);
            Assert.Equal(new Rectangle(0, 0, list.ClientSize.Width, 15), list.GetItemRectangle(5));

            // The last page.
            list.TopIndex = 100;
            Assert.Equal(20 - 7, list.TopIndex);

            // Mouse wheel: 3 lines per notch.
            Point p = ItemPoint(list, 15);
            W(form).Wheel(p.X, p.Y, 120);
            Assert.Equal(10, list.TopIndex);
        }
    }

    [Fact]
    public void Snapshot_Light_And_Dark()
    {
        (Form form, ListBox list) = Create<ListBox>(l => l.SelectedIndex = 2);
        using (form)
        {
            Snapshot(form, "ListBox_Light");
        }

        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            (form, list) = Create<ListBox>(l => l.SelectedIndex = 2);
            using (form)
            {
                Snapshot(form, "ListBox_Dark");
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Selection
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Click_SelectsItem_AndRaisesSelectedIndexChanged()
    {
        (Form form, ListBox list) = Create<ListBox>();
        using (form)
        {
            List<string> events = [];
            list.SelectedIndexChanged += (s, e) => events.Add($"sel {list.SelectedIndex}");
            list.Click += (s, e) => events.Add("click");
            list.MouseUp += (s, e) => events.Add("up");

            ClickItem(form, list, 3);
            Assert.Equal(3, list.SelectedIndex);
            Assert.Equal("Item 3", list.SelectedItem);
            Assert.Equal("Item 3", list.Text);
            Assert.Equal(["click", "sel 3", "up"], events);

            // Clicking the selected item again notifies again (LBN_SELCHANGE on every click).
            events.Clear();
            ClickItem(form, list, 3);
            Assert.Equal(["click", "sel 3", "up"], events);
        }
    }

    [Fact]
    public void Keyboard_MovesTheSelection()
    {
        (Form form, ListBox list) = Create<ListBox>();
        using (form)
        {
            int changes = 0;
            list.SelectedIndexChanged += (s, e) => changes++;

            W(form).KeyPress(Keys.Down);
            Assert.Equal(1, list.SelectedIndex);
            W(form).KeyPress(Keys.Down);
            Assert.Equal(2, list.SelectedIndex);
            W(form).KeyPress(Keys.Up);
            Assert.Equal(1, list.SelectedIndex);
            Assert.Equal(3, changes);

            W(form).KeyPress(Keys.End);
            Assert.Equal(19, list.SelectedIndex);
            Assert.Equal(13, list.TopIndex);
            W(form).KeyPress(Keys.Home);
            Assert.Equal(0, list.SelectedIndex);
            Assert.Equal(0, list.TopIndex);

            // Page down: the last fully visible item, then one page further.
            W(form).KeyPress(Keys.PageDown);
            Assert.Equal(6, list.SelectedIndex);
            W(form).KeyPress(Keys.PageDown);
            Assert.Equal(12, list.SelectedIndex);
        }
    }

    [Fact]
    public void TypeAhead_FindsItemsByPrefix()
    {
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.Items.Clear();
            l.Items.AddRange(["Apple", "Banana", "Blueberry", "Cherry", "Blackberry"]);
        });
        using (form)
        {
            W(form).Type("b");
            Assert.Equal(1, list.SelectedIndex);
            W(form).Type("b");
            Assert.Equal(2, list.SelectedIndex);
            W(form).Type("b");
            Assert.Equal(4, list.SelectedIndex);
        }

        (form, list) = Create<ListBox>(l =>
        {
            l.Items.Clear();
            l.Items.AddRange(["Apple", "Banana", "Blueberry", "Cherry", "Blackberry"]);
        });
        using (form)
        {
            W(form).Type("bla");
            Assert.Equal(4, list.SelectedIndex);
        }
    }

    [Fact]
    public void MultiExtended_ShiftAndControl()
    {
        (Form form, ListBox list) = Create<ListBox>(l => l.SelectionMode = SelectionMode.MultiExtended);
        using (form)
        {
            ClickItem(form, list, 1);
            Assert.Equal([1], list.SelectedIndices.Cast<int>());

            ClickItem(form, list, 4, Keys.Shift);
            Assert.Equal([1, 2, 3, 4], list.SelectedIndices.Cast<int>());

            ClickItem(form, list, 6, Keys.Control);
            Assert.Equal([1, 2, 3, 4, 6], list.SelectedIndices.Cast<int>());

            ClickItem(form, list, 2, Keys.Control);
            Assert.Equal([1, 3, 4, 6], list.SelectedIndices.Cast<int>());

            // Keyboard: Shift+Down extends from the anchor (2).
            W(form).KeyPress(Keys.Down | Keys.Shift);
            Assert.Equal([2, 3], list.SelectedIndices.Cast<int>());

            // A plain click resets the selection.
            ClickItem(form, list, 0);
            Assert.Equal([0], list.SelectedIndices.Cast<int>());
            Assert.Equal(["Item 0"], list.SelectedItems.Cast<string>());
        }
    }

    [Fact]
    public void MultiSimple_ClickAndSpaceToggle()
    {
        (Form form, ListBox list) = Create<ListBox>(l => l.SelectionMode = SelectionMode.MultiSimple);
        using (form)
        {
            ClickItem(form, list, 1);
            ClickItem(form, list, 3);
            Assert.Equal([1, 3], list.SelectedIndices.Cast<int>());
            ClickItem(form, list, 1);
            Assert.Equal([3], list.SelectedIndices.Cast<int>());

            W(form).KeyPress(Keys.Down);
            W(form).KeyPress(Keys.Space, " ");
            Assert.Equal([2, 3], list.SelectedIndices.Cast<int>());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Owner draw
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void OwnerDrawVariable_MeasuresAndDrawsItems()
    {
        List<int> drawn = [];
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.DrawMode = DrawMode.OwnerDrawVariable;
            l.MeasureItem += (s, e) => e.ItemHeight = 10 + e.Index * 2;
            l.DrawItem += (s, e) =>
            {
                drawn.Add(e.Index);
                e.DrawBackground();
                using SolidBrush brush = new(e.ForeColor);
                e.Graphics.DrawString(l.Items[e.Index].ToString(), e.Font!, brush, e.Bounds.Location);
                e.DrawFocusRectangle();
            };
        }, itemCount: 8);
        using (form)
        {
            Assert.Equal(10, list.GetItemHeight(0));
            Assert.Equal(14, list.GetItemHeight(2));
            Assert.Equal(new Rectangle(0, 10 + 12, list.ClientSize.Width, 14), list.GetItemRectangle(2));
            drawn.Clear();
            list.Invalidate();
            Snapshot(form, "ListBox_OwnerDrawVariable");
            Assert.Contains(0, drawn);
            Assert.Contains(5, drawn);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Data binding
    // ---------------------------------------------------------------------------------------------------------

    private sealed record Person(string Name, int Id);

    [Fact]
    public void DataSource_DisplayAndValueMembers()
    {
        List<Person> people = [new("Ada", 1), new("Grace", 2), new("Linus", 3)];
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.Items.Clear();
            l.DisplayMember = nameof(Person.Name);
            l.ValueMember = nameof(Person.Id);
            l.DataSource = people;
        });
        using (form)
        {
            Assert.Equal(3, list.Items.Count);
            Assert.Equal("Ada", list.GetItemText(list.Items[0]));
            Assert.Equal(0, list.SelectedIndex);

            list.SelectedValue = 3;
            Assert.Equal(2, list.SelectedIndex);
            Assert.Equal("Linus", list.Text);

            ClickItem(form, list, 1);
            Assert.Equal(2, list.SelectedValue);
            Assert.Equal(1, form.BindingContext![people].Position);
        }
    }

    [Fact]
    public void Format_ChangesTheDisplayedText()
    {
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.FormattingEnabled = true;
            l.Format += (s, e) => e.Value = $"<{e.ListItem}>";
        }, itemCount: 2);
        using (form)
        {
            Assert.Equal("<Item 1>", list.GetItemText(list.Items[1]));
            Assert.Equal("<Item 1>", list.NTList.GetText(1));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Multi-column and horizontal scrolling
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MultiColumn_LaysOutColumns_AndScrollsHorizontally()
    {
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.MultiColumn = true;
            l.ColumnWidth = 60;
            l.Height = 100;
        }, itemCount: 30);
        using (form)
        {
            Assert.True(list.NTList.HScrollShown);
            Assert.False(list.NTList.VScrollShown);
            int perColumn = list.ClientSize.Height / 15;
            Assert.Equal(new Rectangle(60, 15, 60, 15), list.GetItemRectangle(perColumn + 1));

            // Right moves one column.
            list.SelectedIndex = 0;
            W(form).KeyPress(Keys.Right);
            Assert.Equal(perColumn, list.SelectedIndex);
            W(form).KeyPress(Keys.End);
            Assert.Equal(29, list.SelectedIndex);
            Assert.True(list.TopIndex > 0);
            Assert.Equal(0, list.TopIndex % perColumn);
            Snapshot(form, "ListBox_MultiColumn");
        }
    }

    [Fact]
    public void HorizontalScrollbar_UsesTheLongestItem()
    {
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.HorizontalScrollbar = true;
            l.Items.Add("A much longer item that does not fit in the list box");
        }, itemCount: 3);
        using (form)
        {
            Assert.True(list.NTList.HScrollShown);
            Assert.True(list.NTList.HorizontalExtent > list.ClientSize.Width);
            W(form).KeyPress(Keys.Right);
            Assert.True(list.NTList.HorizontalOffset > 0);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // CheckedListBox
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CheckedListBox_CheckOnClick_RaisesItemCheck()
    {
        (Form form, CheckedListBox list) = Create<CheckedListBox>(l => l.CheckOnClick = true, itemCount: 6);
        using (form)
        {
            List<string> events = [];
            list.ItemCheck += (s, e) => events.Add($"{e.Index}:{e.CurrentValue}->{e.NewValue}");

            ClickItem(form, list, 2);
            Assert.True(list.GetItemChecked(2));
            Assert.Equal(["2:Unchecked->Checked"], events);
            ClickItem(form, list, 2);
            Assert.False(list.GetItemChecked(2));

            // Arrows only move; Space toggles.
            W(form).KeyPress(Keys.Down);
            Assert.Equal(3, list.SelectedIndex);
            Assert.False(list.GetItemChecked(3));
            W(form).KeyPress(Keys.Space, " ");
            Assert.True(list.GetItemChecked(3));
            Assert.Equal([3], list.CheckedIndices.Cast<int>());

            list.SetItemCheckState(4, CheckState.Indeterminate);
            list.SetItemChecked(0, true);
            Snapshot(form, "CheckedListBox_Light");
        }
    }

    [Fact]
    public void CheckedListBox_WithoutCheckOnClick_SecondClickToggles()
    {
        (Form form, CheckedListBox list) = Create<CheckedListBox>(itemCount: 4);
        using (form)
        {
            ClickItem(form, list, 1);
            Assert.Equal(1, list.SelectedIndex);
            Assert.False(list.GetItemChecked(1));
            ClickItem(form, list, 1);
            Assert.True(list.GetItemChecked(1));
        }
    }

    [Fact]
    public void CheckedListBox_Dark()
    {
        Application.SetColorMode(SystemColorMode.Dark);
        try
        {
            (Form form, CheckedListBox list) = Create<CheckedListBox>(l =>
            {
                l.SetItemChecked(1, true);
                l.SetItemCheckState(2, CheckState.Indeterminate);
                l.SelectedIndex = 1;
            }, itemCount: 5);
            using (form)
            {
                Snapshot(form, "CheckedListBox_Dark");
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void CustomTabOffsets_AreDialogUnits_TextStartsAtTheStops()
    {
        (Form form, ListBox list) = Create<ListBox>(l =>
        {
            l.Items.Clear();
            l.Items.Add("A\tB\tC");
            l.Width = 240;
            l.UseCustomTabOffsets = true;
            l.CustomTabOffsets.Add(60);
            l.CustomTabOffsets.Add(140);
        });
        using (form)
        {
            float average = NTTextEditor.FontMetrics.Get(list.Font).AverageCharWidth;
            (int[] stops, int interval) = list.NTGetTabStops();
            Assert.Equal([(int)Math.Round(60 * average / 4), (int)Math.Round(140 * average / 4)], stops);
            Assert.Equal((int)Math.Round(average * 8), interval);
            Assert.Equal(stops[0], ListBox.NTNextTabStop(5, stops, interval));
            Assert.Equal(stops[1], ListBox.NTNextTabStop(stops[0], stops, interval));
            Assert.Equal(((stops[1] / interval) + 1) * interval, ListBox.NTNextTabStop(stops[1] + 1, stops, interval));

            // One value: the distance between the stops.
            list.CustomTabOffsets.RemoveAt(1);
            Assert.Equal(([], (int)Math.Round(60 * average / 4)), list.NTGetTabStops());

            // The "B" of the item starts at the first stop.
            list.CustomTabOffsets.Clear();
            list.CustomTabOffsets.Add(100);
            list.CustomTabOffsets.Add(160);
            list.Invalidate();
            Bitmap surface = Snapshot(form, "ListBox_CustomTabOffsets");
            int stop = (int)Math.Round(100 * average / 4);
            Point origin = list.NTClientOriginOnSurface;
            int textLeft = origin.X + 2;
            int y0 = origin.Y + 1;
            int y1 = origin.Y + list.ItemHeight - 1;
            int firstInk(int from, int to)
            {
                for (int x = from; x < to; x++)
                {
                    for (int y = y0; y < y1; y++)
                    {
                        Color c = surface.GetPixel(x, y);
                        if (c.R + c.G + c.B < 600)
                        {
                            return x;
                        }
                    }
                }

                return -1;
            }

            int a = firstInk(textLeft, textLeft + stop);
            Assert.True(a >= 0 && a < textLeft + 12, $"A at {a}");
            int b = firstInk(textLeft + 12, origin.X + list.ClientSize.Width);
            Assert.InRange(b, textLeft + stop - 1, textLeft + stop + 3);

            // Without UseTabStops tabs are not expanded (LB_SETTABSTOPS needs LBS_USETABSTOPS).
            list.UseTabStops = false;
            DoEvents();
            surface = Snapshot(form, "ListBox_NoTabStops");
            b = firstInk(textLeft + 12, origin.X + list.ClientSize.Width);
            Assert.True(b < textLeft + stop - 4, $"B at {b}");
        }
    }

    /// <summary>
    ///  An item drawn by the application with a brush of <see cref="DrawItemEventArgs.ForeColor"/> has the text color of
    ///  the items the control draws, also when it is selected in dark mode (dotnet/winforms#13901).
    /// </summary>
    [Theory]
    [InlineData(SystemColorMode.Classic)]
    [InlineData(SystemColorMode.Dark)]
    public void OwnerDraw_SelectedItem_HasTheTextColorOfTheOthers(SystemColorMode mode)
    {
        Application.SetColorMode(mode);
        try
        {
            using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(200, 100) };
            ListBox listBox = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed };
            listBox.Items.AddRange(["Selected", "Other"]);
            Dictionary<int, (Color Fore, Color Back)> colors = [];
            listBox.DrawItem += (_, e) => colors[e.Index] = (e.ForeColor, e.BackColor);
            form.Controls.Add(listBox);
            listBox.SelectedIndex = 0;
            form.Show();
            DoEvents();

            Assert.Equal(Color.White.ToArgb(), colors[0].Fore.ToArgb());
            Assert.Equal(SystemColors.Highlight, colors[0].Back);
            Assert.Equal(SystemColors.WindowText, colors[1].Fore);
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }
}
