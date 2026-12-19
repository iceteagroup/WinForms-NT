// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Diagnostics;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

public class ListViewTests : HeadlessTest
{
    private readonly ITestOutputHelper _output;

    public ListViewTests(ITestOutputHelper output) => _output = output;

    private static (Form Form, ListView List) Create(Action<ListView>? configure = null, Size? size = null, Size? formSize = null)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = formSize ?? new Size(460, 340),
        };

        ListView list = new() { Location = new Point(10, 10), Size = size ?? new Size(440, 320) };
        configure?.Invoke(list);
        form.Controls.Add(list);
        form.Show();
        list.Focus();
        DoEvents();
        return (form, list);
    }

    private static HeadlessWindow W(Form form) => WindowOf(form);

    /// <summary>A client point of the list view in the coordinates of the form surface.</summary>
    private static Point S(ListView list, Point client)
    {
        Point origin = list.NTClientOriginOnSurface;
        return new Point(origin.X + client.X, origin.Y + client.Y);
    }

    /// <summary>Whether an item rectangle is vertically inside the item area.</summary>
    private static bool InView(ListView list, Rectangle r) => r.Top >= list.NTHeaderHeightForTest && r.Bottom <= list.ClientSize.Height;

    private static Point Center(Rectangle r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static void Click(Form form, ListView list, Point client, MouseButtons button = MouseButtons.Left, Keys modifiers = Keys.None)
    {
        Point p = S(list, client);
        Platform.ModifierKeys = modifiers;
        W(form).Click(p.X, p.Y, button);
        Platform.ModifierKeys = Keys.None;
        DoEvents();
    }

    private static void Press(Form form, Keys keys)
    {
        W(form).KeyPress(keys);
        DoEvents();
    }

    private static void Drag(Form form, ListView list, Point from, Point to, int steps = 4)
    {
        HeadlessWindow window = W(form);
        Point a = S(list, from);
        Point b = S(list, to);
        window.MouseDown(a.X, a.Y);
        DoEvents();
        for (int i = 1; i <= steps; i++)
        {
            window.MouseMove(a.X + ((b.X - a.X) * i / steps), a.Y + ((b.Y - a.Y) * i / steps));
            DoEvents();
        }

        window.MouseUp(b.X, b.Y);
        DoEvents();
    }

    internal static ImageList CreateSmallImages() => TreeViewTests.CreateImages();

    internal static ImageList CreateLargeImages()
    {
        ImageList list = new() { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit };
        Color[] colors = [Color.FromArgb(0xE8, 0xB4, 0x3C), Color.FromArgb(0x4A, 0x86, 0xC8), Color.FromArgb(0x5C, 0xA8, 0x5C), Color.FromArgb(0xC8, 0x5C, 0x5C)];
        for (int i = 0; i < colors.Length; i++)
        {
            Bitmap bitmap = new(32, 32);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                using SolidBrush brush = new(colors[i]);
                using Pen pen = new(ControlPaint.Dark(colors[i]));
                if (i == 0)
                {
                    g.FillRectangle(brush, 2, 6, 12, 5);
                    g.FillRectangle(brush, 2, 9, 28, 19);
                    g.DrawRectangle(pen, 2, 9, 27, 18);
                }
                else
                {
                    g.FillRectangle(Brushes.White, 6, 2, 20, 28);
                    g.DrawRectangle(pen, 6, 2, 19, 27);
                    g.FillRectangle(brush, 9, 8, 14, 3);
                    g.FillRectangle(brush, 9, 14, 14, 3);
                    g.FillRectangle(brush, 9, 20, 9, 3);
                }
            }

            list.Images.Add(bitmap);
        }

        return list;
    }

    private static readonly string[] s_names = ["Documents", "Pictures", "Music", "Videos", "Downloads", "Desktop", "Projects", "Archive", "Notes.txt", "Budget.xlsx", "Report.docx", "Photo.jpg"];

    private static ListViewItem[] SampleItems(int count, int columns = 4)
    {
        ListViewItem[] items = new ListViewItem[count];
        for (int i = 0; i < count; i++)
        {
            string name = i < s_names.Length ? s_names[i] : $"Item {i:D4}";
            string[] texts = new string[columns];
            texts[0] = name;
            for (int c = 1; c < columns; c++)
            {
                texts[c] = c switch
                {
                    1 => $"{(i * 37 % 900) + 12} KB",
                    2 => i % 3 == 0 ? "File folder" : "Document",
                    3 => $"2026-{(i % 12) + 1:D2}-{(i % 27) + 1:D2}",
                    _ => $"Value {c}.{i}",
                };
            }

            items[i] = new ListViewItem(texts, i % 4);
        }

        return items;
    }

    private static void AddColumns(ListView list, int count = 4)
    {
        string[] names = ["Name", "Size", "Type", "Date modified", "Owner", "Tags"];
        int[] widths = [140, 80, 100, 110, 90, 90];
        for (int i = 0; i < count; i++)
        {
            list.Columns.Add(names[i], widths[i], i == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
        }
    }

    private static void Details(ListView list, int items = 12)
    {
        list.View = View.Details;
        list.FullRowSelect = true;
        list.SmallImageList = CreateSmallImages();
        list.LargeImageList = CreateLargeImages();
        AddColumns(list);
        list.Items.AddRange(SampleItems(items));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Defaults, items, selection state
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Defaults()
    {
        using ListView list = new();
        Assert.Equal(View.LargeIcon, list.View);
        Assert.Equal(BorderStyle.Fixed3D, list.BorderStyle);
        Assert.Equal(ColumnHeaderStyle.Clickable, list.HeaderStyle);
        Assert.True(list.MultiSelect);
        Assert.True(list.Scrollable);
        Assert.True(list.LabelWrap);
        Assert.True(list.ShowGroups);
        Assert.False(list.HideSelection);
        Assert.Equal(ItemActivation.Standard, list.Activation);
        Assert.Equal(new Size(121, 97), list.Size);
        Assert.Equal(SystemColors.Window, list.BackColor);
        Assert.Equal(SystemColors.WindowText, list.ForeColor);
        Assert.Equal(Size.Empty, list.TileSize);
        Assert.Null(list.FocusedItem);
        Assert.Empty(list.Items);
        Assert.Empty(list.SelectedIndices);
    }

    [Fact]
    public void Items_AddInsertRemove_KeepIndices()
    {
        (Form form, ListView list) = Create(l => Details(l, 5));
        using (form)
        {
            Assert.Equal(5, list.Items.Count);
            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(i, list.Items[i].Index);
                Assert.Same(list, list.Items[i].ListView);
            }

            ListViewItem inserted = list.Items.Insert(1, "Inserted");
            Assert.Equal(1, inserted.Index);
            Assert.Equal(2, list.Items[2].Index);
            Assert.Equal("Pictures", list.Items[2].Text);

            list.Items.RemoveAt(0);
            Assert.Equal(0, inserted.Index);
            Assert.Equal(-1, list.Items.IndexOf(new ListViewItem("x")));
            Assert.True(list.Items.Contains(inserted));

            ListViewItem removed = list.Items[1];
            removed.Remove();
            Assert.Null(removed.ListView);
            Assert.Equal(-1, removed.Index);
            Assert.Equal(4, list.Items.Count);
            Assert.Throws<ArgumentException>(() => list.Items.Add(list.Items[0]));

            list.Items.Clear();
            Assert.Empty(list.Items);
            Assert.Null(list.FocusedItem);
        }
    }

    [Fact]
    public void Selection_BeforeAndAfterHandle_AndEvents()
    {
        ListView list = new() { View = View.Details };
        list.Columns.Add("Name", 100);
        list.Items.AddRange(SampleItems(6));
        list.Items[2].Selected = true;
        Assert.True(list.Items[2].Selected);
        Assert.Equal([2], list.SelectedIndices.Cast<int>());

        Form form = new() { ClientSize = new Size(300, 200) };
        form.Controls.Add(list);
        form.Show();
        DoEvents();
        using (form)
        {
            Assert.Equal([2], list.SelectedIndices.Cast<int>());
            List<string> log = [];
            list.ItemSelectionChanged += (s, e) => log.Add($"{e.ItemIndex}:{e.IsSelected}");
            list.SelectedIndexChanged += (s, e) => log.Add("changed");
            list.Items[4].Selected = true;
            Assert.Equal(["4:True", "changed"], log);
            Assert.Equal([2, 4], list.SelectedIndices.Cast<int>());
            Assert.Equal(new[] { list.Items[2], list.Items[4] }, list.SelectedItems.Cast<ListViewItem>());
            Assert.Equal(4, list.SelectedIndices[1]);
            Assert.True(list.SelectedIndices.Contains(4));
            log.Clear();
            list.SelectedIndices.Clear();
            Assert.Equal(["2:False", "changed", "4:False", "changed"], log);
            Assert.Empty(list.SelectedItems);

            list.SelectedIndices.Add(1);
            Assert.True(list.Items[1].Selected);
            list.SelectedIndices.Remove(1);
            Assert.False(list.Items[1].Selected);

            list.Items[3].Focused = true;
            Assert.Same(list.Items[3], list.FocusedItem);
            Assert.True(list.Items[3].Focused);
            list.FocusedItem = list.Items[0];
            Assert.False(list.Items[3].Focused);
        }
    }

    [Fact]
    public void CheckBoxes_ClickSpace_ItemCheckCanRefuse()
    {
        (Form form, ListView list) = Create(l =>
        {
            Details(l, 6);
            l.CheckBoxes = true;
        });

        using (form)
        {
            List<string> log = [];
            list.ItemCheck += (s, e) =>
            {
                log.Add($"check {e.Index} {e.CurrentValue}->{e.NewValue}");
                if (e.Index == 5)
                {
                    e.NewValue = e.CurrentValue;
                }
            };

            list.ItemChecked += (s, e) => log.Add($"checked {e.Item.Index} {e.Item.Checked}");

            // A click on the check box.
            Rectangle row = list.Items[1].Bounds;
            Click(form, list, new Point(row.X + 10, row.Y + (row.Height / 2)));
            Assert.True(list.Items[1].Checked);
            Assert.Equal(["check 1 Unchecked->Checked", "checked 1 True"], log);
            Assert.Equal([1], list.CheckedIndices.Cast<int>());
            Assert.Same(list.Items[1], list.CheckedItems[0]);

            // Space toggles the focused item.
            log.Clear();
            Click(form, list, Center(list.Items[2].GetBounds(ItemBoundsPortion.Label)));
            Press(form, Keys.Space);
            Assert.True(list.Items[2].Checked);

            // Programmatic changes raise the events too and can be refused.
            log.Clear();
            list.Items[5].Checked = true;
            Assert.False(list.Items[5].Checked);
            Assert.Equal(["check 5 Unchecked->Checked"], log);

            // Double click on an item toggles its check box (WinForms behavior).
            log.Clear();
            Point label = S(list, Center(list.Items[3].GetBounds(ItemBoundsPortion.Label)));
            W(form).DoubleClick(label.X, label.Y);
            DoEvents();
            Assert.True(list.Items[3].Checked);
            Snapshot(form, "listview-checkboxes");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mouse selection
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Mouse_ClickCtrlShift_And_EmptyArea()
    {
        (Form form, ListView list) = Create(l => Details(l, 12));
        using (form)
        {
            Point P(int i) => Center(list.Items[i].GetBounds(ItemBoundsPortion.Label));
            Click(form, list, P(1));
            Assert.Equal([1], list.SelectedIndices.Cast<int>());
            Assert.Same(list.Items[1], list.FocusedItem);

            Click(form, list, P(4), modifiers: Keys.Shift);
            Assert.Equal([1, 2, 3, 4], list.SelectedIndices.Cast<int>());

            Click(form, list, P(2), modifiers: Keys.Control);
            Assert.Equal([1, 3, 4], list.SelectedIndices.Cast<int>());

            Click(form, list, P(7), modifiers: Keys.Control);
            Assert.Equal([1, 3, 4, 7], list.SelectedIndices.Cast<int>());

            // Shift extends from the anchor (the last Ctrl+clicked item), replacing the selection.
            Click(form, list, P(9), modifiers: Keys.Shift);
            Assert.Equal([7, 8, 9], list.SelectedIndices.Cast<int>());

            // A click on a selected item of a multiple selection keeps it until the button goes up.
            Point p = S(list, P(8));
            W(form).MouseDown(p.X, p.Y);
            DoEvents();
            Assert.Equal(3, list.SelectedIndices.Count);
            W(form).MouseUp(p.X, p.Y);
            DoEvents();
            Assert.Equal([8], list.SelectedIndices.Cast<int>());

            // A click on the empty area deselects.
            Rectangle last = list.Items[11].Bounds;
            Click(form, list, new Point(20, list.ClientSize.Height - 5));
            Assert.True(last.Bottom < list.ClientSize.Height - 5 || list.Items.Count > 11);
            Assert.Empty(list.SelectedIndices);

            // MultiSelect = false.
            list.MultiSelect = false;
            Click(form, list, P(2));
            Click(form, list, P(5), modifiers: Keys.Shift);
            Assert.Equal([5], list.SelectedIndices.Cast<int>());
        }
    }

    [Fact]
    public void Mouse_ClickEvents_And_Activation()
    {
        (Form form, ListView list) = Create(l => Details(l, 6));
        using (form)
        {
            List<string> log = [];
            list.MouseDown += (s, e) => log.Add($"down {e.Clicks}");
            list.MouseUp += (s, e) => log.Add("up");
            list.Click += (s, e) => log.Add("click");
            list.MouseClick += (s, e) => log.Add("mouseclick");
            list.DoubleClick += (s, e) => log.Add("double");
            list.MouseDoubleClick += (s, e) => log.Add("mousedouble");
            list.ItemActivate += (s, e) => log.Add($"activate {list.FocusedItem!.Text}");

            Point p = Center(list.Items[1].GetBounds(ItemBoundsPortion.Label));
            Click(form, list, p);
            Assert.Equal(["down 1", "click", "mouseclick", "up"], log);

            log.Clear();
            Point sp = S(list, p);
            W(form).DoubleClick(sp.X, sp.Y);
            DoEvents();
            Assert.Equal(["down 1", "click", "mouseclick", "up", "down 2", "activate Pictures", "double", "mousedouble", "up"], log);

            // Click on the empty area: no Click (NM_CLICK has no item).
            log.Clear();
            Click(form, list, new Point(30, list.ClientSize.Height - 4));
            Assert.Equal(["down 1", "up"], log);

            // Enter activates.
            log.Clear();
            Click(form, list, p);
            log.Clear();
            Press(form, Keys.Enter);
            Assert.Equal(["activate Pictures"], log);

            // OneClick: a single click activates; the hot item has the hand cursor.
            list.Activation = ItemActivation.OneClick;
            log.Clear();
            Click(form, list, Center(list.Items[2].GetBounds(ItemBoundsPortion.Label)));
            Assert.Contains("activate Music", log);
            Point hot = S(list, Center(list.Items[3].GetBounds(ItemBoundsPortion.Label)));
            W(form).MouseMove(hot.X, hot.Y);
            DoEvents();
            Assert.Equal(PlatformCursorShape.Hand, W(form).Cursor);

            // TwoClick: a click on a selected item activates.
            list.Activation = ItemActivation.TwoClick;
            log.Clear();
            Click(form, list, Center(list.Items[4].GetBounds(ItemBoundsPortion.Label)));
            Assert.DoesNotContain(log, l => l.StartsWith("activate"));
            Thread.Sleep(SystemInformation.DoubleClickTime + 20);
            Click(form, list, Center(list.Items[4].GetBounds(ItemBoundsPortion.Label)));
            Assert.Contains("activate Downloads", log);
        }
    }

    [Fact]
    public void Mouse_RubberBandSelection()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.LargeIcon;
            l.LargeImageList = CreateLargeImages();
            l.Items.AddRange(SampleItems(12));
        });

        using (form)
        {
            // From the empty area below the items across the first two rows.
            Rectangle a = list.Items[0].Bounds;
            Rectangle b = list.Items[6].Bounds;
            Point start = new(a.Left - 2 > 0 ? a.Left - 2 : 1, list.ClientSize.Height - 3);
            HeadlessWindow window = W(form);
            Point s = S(list, new Point(list.ClientSize.Width - 3, list.ClientSize.Height - 3));
            Point e = S(list, new Point(b.Left + 5, b.Top + 5));
            window.MouseDown(s.X, s.Y);
            DoEvents();
            window.MouseMove(s.X - 20, s.Y - 20);
            DoEvents();
            window.MouseMove(e.X, e.Y);
            DoEvents();
            Snapshot(form, "listview-marquee");
            window.MouseUp(e.X, e.Y);
            DoEvents();
            _ = start;
            int[] selected = [.. list.SelectedIndices.Cast<int>()];
            Assert.Contains(6, selected);
            Assert.Contains(list.Items.Count - 1, selected);
            Assert.DoesNotContain(0, selected);
            Assert.True(selected.Length >= 4, string.Join(",", selected));

            // Ctrl + marquee toggles relative to the current selection.
            Platform.ModifierKeys = Keys.Control;
            Point s2 = S(list, new Point(list.ClientSize.Width - 3, 3));
            Point e2 = S(list, Center(list.Items[0].Bounds));
            window.MouseDown(s2.X, s2.Y);
            window.MouseMove(s2.X - 20, s2.Y + 20);
            window.MouseMove(e2.X, e2.Y);
            window.MouseUp(e2.X, e2.Y);
            Platform.ModifierKeys = Keys.None;
            DoEvents();
            Assert.Contains(0, list.SelectedIndices.Cast<int>());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Keyboard_Details_ArrowsHomeEndPageShiftCtrl()
    {
        (Form form, ListView list) = Create(l => Details(l, 60));
        using (form)
        {
            // The first item has the focus (WM_SETFOCUS), Down moves to the second one.
            Assert.Same(list.Items[0], list.FocusedItem);
            Press(form, Keys.Down);
            Assert.Equal([1], list.SelectedIndices.Cast<int>());
            Press(form, Keys.Down | Keys.Shift);
            Press(form, Keys.Down | Keys.Shift);
            Assert.Equal([1, 2, 3], list.SelectedIndices.Cast<int>());
            Press(form, Keys.Down | Keys.Control);
            Assert.Same(list.Items[4], list.FocusedItem);
            Assert.Equal([1, 2, 3], list.SelectedIndices.Cast<int>());
            Press(form, Keys.Space | Keys.Control);
            Assert.Equal([1, 2, 3, 4], list.SelectedIndices.Cast<int>());
            Press(form, Keys.End);
            Assert.Equal([59], list.SelectedIndices.Cast<int>());
            Assert.True(InView(list, list.Items[59].Bounds));
            Press(form, Keys.Home);
            Assert.Equal([0], list.SelectedIndices.Cast<int>());
            Assert.Same(list.Items[0], list.TopItem);

            // PageDown: the last fully visible item, then a page further.
            Press(form, Keys.PageDown);
            int pageEnd = list.SelectedIndices[0];
            Assert.True(pageEnd > 5);
            Assert.True(InView(list, list.Items[pageEnd].Bounds));
            Press(form, Keys.PageDown);
            Assert.True(list.SelectedIndices[0] > pageEnd);
            Press(form, Keys.PageUp);
            Press(form, Keys.PageUp);
            Assert.Equal(0, list.TopItem!.Index);

            // Type-ahead.
            Press(form, Keys.Home);
            W(form).Type("Item 004");
            DoEvents();
            Assert.Equal("Item 0040", list.SelectedItems[0].Text);
            Thread.Sleep(ListView.NTSearchTimeout + 50);
            W(form).Type("d");
            DoEvents();
            Assert.Equal("Documents", list.SelectedItems[0].Text);
            W(form).Type("d");
            DoEvents();
            Assert.Equal("Downloads", list.SelectedItems[0].Text);

            // F2 edits.
            list.LabelEdit = true;
            Press(form, Keys.F2);
            Assert.NotNull(list.NTEditBox);
            Press(form, Keys.Escape);
            Assert.Null(list.NTEditBox);
        }
    }

    [Fact]
    public void Keyboard_List_And_LargeIcon_Navigation()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.List;
            l.SmallImageList = CreateSmallImages();
            l.LargeImageList = CreateLargeImages();
            l.Items.AddRange(SampleItems(40));
        });

        using (form)
        {
            int rows = list.Items[1].Bounds.Top - list.Items[0].Bounds.Top == 0 ? 1 : 0;
            Assert.Equal(0, rows);
            int perColumn = 0;
            while (perColumn < list.Items.Count && list.Items[perColumn].Bounds.Left == list.Items[0].Bounds.Left)
            {
                perColumn++;
            }

            Press(form, Keys.Down);
            Assert.Equal(1, list.SelectedIndices[0]);
            Press(form, Keys.Right);
            Assert.Equal(perColumn + 1, list.SelectedIndices[0]);
            Press(form, Keys.Down);
            Assert.Equal(perColumn + 2, list.SelectedIndices[0]);
            Press(form, Keys.Left);
            Assert.Equal(2, list.SelectedIndices[0]);
            Press(form, Keys.End);
            Assert.Equal(39, list.SelectedIndices[0]);
            Assert.True(list.ClientRectangle.Contains(list.Items[39].Bounds));
            Assert.Equal(list.Items[39].Bounds.Left / list.Items[0].Bounds.Width, list.Items[39].Bounds.Left / list.Items[0].Bounds.Width);

            // Large icons: row-major.
            list.View = View.LargeIcon;
            DoEvents();
            int perRow = 0;
            while (perRow < list.Items.Count && list.Items[perRow].Bounds.Top == list.Items[0].Bounds.Top)
            {
                perRow++;
            }

            Assert.True(perRow > 1);
            Press(form, Keys.Home);
            Press(form, Keys.Right);
            Assert.Equal(1, list.SelectedIndices[0]);
            Press(form, Keys.Down);
            Assert.Equal(1 + perRow, list.SelectedIndices[0]);
            Press(form, Keys.Up);
            Press(form, Keys.Left);
            Press(form, Keys.Left);
            Assert.Equal(0, list.SelectedIndices[0]);
            Assert.Same(list.Items[perRow], list.FindNearestItem(SearchDirectionHint.Down, Center(list.Items[0].Bounds)));
            Assert.Same(list.Items[1], list.Items[0].FindNearestItem(SearchDirectionHint.Right));
            Assert.Null(list.Items[0].FindNearestItem(SearchDirectionHint.Up));
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Sorting
    // ---------------------------------------------------------------------------------------------------------

    private sealed class ColumnComparer(int column, bool descending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            ListViewItem.ListViewSubItemCollection xs = ((ListViewItem)x!).SubItems;
            ListViewItem.ListViewSubItemCollection ys = ((ListViewItem)y!).SubItems;
            string a = column < xs.Count ? xs[column].Text : "0";
            string b = column < ys.Count ? ys[column].Text : "0";
            int result = column == 1
                ? int.Parse(a.Split(' ')[0]).CompareTo(int.Parse(b.Split(' ')[0]))
                : string.Compare(a, b, StringComparison.CurrentCulture);
            return descending ? -result : result;
        }
    }

    [Fact]
    public void Sorting_And_ItemSorter()
    {
        (Form form, ListView list) = Create(l => Details(l, 8));
        using (form)
        {
            ListViewItem focused = list.Items[3];
            focused.Focused = true;
            list.Sorting = SortOrder.Ascending;
            string[] texts = [.. list.Items.Cast<ListViewItem>().Select(i => i.Text)];
            Assert.Equal(texts.OrderBy(t => t, StringComparer.CurrentCulture), texts);
            Assert.Same(focused, list.FocusedItem);
            for (int i = 0; i < list.Items.Count; i++)
            {
                Assert.Equal(i, list.Items[i].Index);
            }

            // Items added to a sorted list view are sorted.
            list.Items.Add("Aardvark");
            Assert.Equal("Aardvark", list.Items[0].Text);

            list.Sorting = SortOrder.Descending;
            Assert.Equal("Aardvark", list.Items[^1].Text);

            // A comparer (column sort by header click).
            list.Sorting = SortOrder.None;
            list.ColumnClick += (s, e) =>
            {
                bool descending = list.Columns[e.Column].SortGlyphDirection == SortOrder.Ascending;
                foreach (ColumnHeader c in list.Columns)
                {
                    c.SortGlyphDirection = SortOrder.None;
                }

                list.Columns[e.Column].SortGlyphDirection = descending ? SortOrder.Descending : SortOrder.Ascending;
                list.ListViewItemSorter = new ColumnComparer(e.Column, descending);
            };

            Rectangle sizeHeader = HeaderRect(list, 1);
            Click(form, list, Center(sizeHeader));
            int[] sizes = [.. list.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1).Select(i => int.Parse(i.SubItems[1].Text.Split(' ')[0]))];
            Assert.Equal(sizes.Order(), sizes);
            Click(form, list, Center(sizeHeader));
            sizes = [.. list.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1).Select(i => int.Parse(i.SubItems[1].Text.Split(' ')[0]))];
            Assert.Equal(sizes.OrderDescending(), sizes);
            Snapshot(form, "listview-sorted-by-size");
        }
    }

    /// <summary>The header item of a column in client coordinates.</summary>
    private static Rectangle HeaderRect(ListView list, int column)
    {
        ColumnHeader header = list.Columns[column];
        int left = 0;
        foreach (ColumnHeader c in list.Columns.Cast<ColumnHeader>().OrderBy(c => c.DisplayIndex))
        {
            if (c == header)
            {
                break;
            }

            left += c.Width;
        }

        int height = list.NTHeaderHeightForTest;
        return new Rectangle(left - list.NTScrollXForTest, 0, header.Width, height);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Columns: click, resize, reorder, auto size
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Columns_ResizeByMouse_WithEvents_AndCancel()
    {
        (Form form, ListView list) = Create(l => Details(l, 6));
        using (form)
        {
            List<string> log = [];
            list.ColumnWidthChanging += (s, e) => log.Add($"changing {e.ColumnIndex} {e.NewWidth}");
            list.ColumnWidthChanged += (s, e) => log.Add($"changed {e.ColumnIndex} {list.Columns[e.ColumnIndex].Width}");
            Rectangle name = HeaderRect(list, 0);
            HeadlessWindow window = W(form);

            // The cursor over a divider.
            Point divider = S(list, new Point(name.Right - 1, name.Height / 2));
            window.MouseMove(divider.X, divider.Y);
            DoEvents();
            Assert.Same(Cursors.VSplit, list.NTCurrentCursor);

            Drag(form, list, new Point(name.Right - 1, name.Height / 2), new Point(name.Right + 39, name.Height / 2), steps: 2);
            Assert.Equal(180, list.Columns[0].Width);
            Assert.Equal("changed 0 180", log[^1]);
            Assert.Contains("changing 0 180", log);
            Assert.Equal(180, list.Items[0].SubItems[1].Bounds.Left);

            // Cancel: the width stays (at NewWidth).
            log.Clear();
            list.ColumnWidthChanging += (s, e) =>
            {
                if (e.ColumnIndex == 1)
                {
                    e.Cancel = true;
                    e.NewWidth = 70;
                }
            };

            Rectangle size = HeaderRect(list, 1);
            Drag(form, list, new Point(size.Right - 1, 5), new Point(size.Right + 30, 5), steps: 2);
            Assert.Equal(70, list.Columns[1].Width);

            // Double click on the divider fits the content.
            Rectangle type = HeaderRect(list, 2);
            Point d = S(list, new Point(type.Right, 5));
            window.DoubleClick(d.X, d.Y);
            DoEvents();
            int fitted = list.Columns[2].Width;
            Assert.InRange(fitted, 60, 99);

            // Programmatic auto size.
            list.Columns[3].Width = -2;
            Assert.True(list.Columns[3].Width >= list.ClientSize.Width - (180 + 70 + fitted) - 1);
            list.AutoResizeColumn(0, ColumnHeaderAutoResizeStyle.ColumnContent);
            Assert.InRange(list.Columns[0].Width, 80, 150);
            list.AutoResizeColumns(ColumnHeaderAutoResizeStyle.HeaderSize);
            Snapshot(form, "listview-columns-autosize");
        }
    }

    [Fact]
    public void Columns_ReorderByMouse_AndColumnClick()
    {
        (Form form, ListView list) = Create(l =>
        {
            Details(l, 6);
            l.AllowColumnReorder = true;
        });

        using (form)
        {
            List<string> log = [];
            list.ColumnReordered += (s, e) => log.Add($"reordered {e.Header!.Text} {e.OldDisplayIndex}->{e.NewDisplayIndex}");
            list.ColumnClick += (s, e) => log.Add($"click {e.Column}");

            // Drag "Type" before "Name".
            Rectangle type = HeaderRect(list, 2);
            Drag(form, list, Center(type), new Point(10, type.Height / 2), steps: 6);
            Assert.Equal(["reordered Type 2->0"], log);
            Assert.Equal(0, list.Columns[2].DisplayIndex);
            Assert.Equal(1, list.Columns[0].DisplayIndex);
            Assert.Equal(2, list.Columns[1].DisplayIndex);

            // The sub items follow their column.
            Rectangle typeCell = list.Items[0].SubItems[2].Bounds;
            Assert.Equal(0, typeCell.Left);

            // A click (no drag) raises ColumnClick.
            log.Clear();
            Click(form, list, Center(HeaderRect(list, 1)));
            Assert.Equal(["click 1"], log);

            // ColumnReordered can be canceled.
            list.ColumnReordered += (s, e) => e.Cancel = true;
            Rectangle size = HeaderRect(list, 1);
            Drag(form, list, Center(size), new Point(5, size.Height / 2), steps: 6);
            Assert.Equal(2, list.Columns[1].DisplayIndex);

            // Nonclickable headers raise no click; no header at all with None.
            log.Clear();
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            Click(form, list, Center(HeaderRect(list, 0)));
            Assert.Empty(log);
            int top = list.Items[0].Bounds.Top;
            list.HeaderStyle = ColumnHeaderStyle.None;
            DoEvents();
            Assert.Equal(0, list.Items[0].Bounds.Top);
            Assert.True(top > 20);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Geometry
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void HitTest_GetItemRect_Portions()
    {
        (Form form, ListView list) = Create(l => { Details(l, 6); l.CheckBoxes = true; l.FullRowSelect = false; });
        using (form)
        {
            ListViewItem item = list.Items[2];
            Rectangle bounds = item.Bounds;
            Rectangle icon = item.GetBounds(ItemBoundsPortion.Icon);
            Rectangle label = item.GetBounds(ItemBoundsPortion.Label);
            Rectangle itemOnly = item.GetBounds(ItemBoundsPortion.ItemOnly);
            Assert.Equal(list.Columns.Cast<ColumnHeader>().Sum(c => c.Width), bounds.Width);
            Assert.True(icon.Right <= label.Left);
            Assert.Equal(list.Columns[0].Width, label.Right);
            Assert.Equal(Rectangle.Union(icon, label).Left, itemOnly.Left);
            Assert.Equal(16, icon.Width);

            ListViewHitTestInfo info = list.HitTest(Center(label));
            Assert.Same(item, info.Item);
            Assert.Equal(ListViewHitTestLocations.Label, info.Location);
            Assert.Same(item.SubItems[0], info.SubItem);
            info = list.HitTest(Center(icon));
            Assert.Equal(ListViewHitTestLocations.Image, info.Location);
            info = list.HitTest(new Point(bounds.X + 10, Center(bounds).Y));
            Assert.Equal(ListViewHitTestLocations.StateImage, info.Location);
            Rectangle sizeCell = item.SubItems[1].Bounds;
            info = list.HitTest(Center(sizeCell));
            Assert.Same(item, info.Item);
            Assert.Same(item.SubItems[1], info.SubItem);
            Assert.Same(item.SubItems[1], item.GetSubItemAt(Center(sizeCell).X, Center(sizeCell).Y));

            // GetItemAt: on the item only (sub items count with FullRowSelect).
            Assert.Same(item, list.GetItemAt(label.X + 3, label.Y + 3));
            Assert.Null(list.GetItemAt(sizeCell.X + 3, sizeCell.Y + 3));
            list.FullRowSelect = true;
            Assert.Same(item, list.GetItemAt(sizeCell.X + 3, sizeCell.Y + 3));
            Assert.Null(list.GetItemAt(5, list.ClientSize.Height - 2));
            Assert.Equal(ListViewHitTestLocations.None, list.HitTest(-5, 5).Location);

            // Other views.
            list.CheckBoxes = false;
            list.View = View.LargeIcon;
            DoEvents();
            icon = list.Items[0].GetBounds(ItemBoundsPortion.Icon);
            label = list.Items[0].GetBounds(ItemBoundsPortion.Label);
            Assert.Equal(new Size(32, 32), icon.Size);
            Assert.True(label.Top >= icon.Bottom);
            Assert.Equal(ListViewHitTestLocations.Image, list.HitTest(Center(icon)).Location);
            Assert.Equal(ListViewHitTestLocations.Label, list.HitTest(Center(label)).Location);
            Assert.Equal(list.Items[0].Position, list.Items[0].Bounds.Location);

            list.View = View.Tile;
            list.TileSize = new Size(200, 48);
            DoEvents();
            Assert.Equal(new Size(200, 48), list.Items[0].Bounds.Size);
            Rectangle line1 = list.Items[0].SubItems[1].Bounds;
            Assert.True(line1.Top > list.Items[0].GetBounds(ItemBoundsPortion.Label).Top);
        }
    }

    [Fact]
    public void EnsureVisible_TopItem_Wheel_ScrollBars()
    {
        (Form form, ListView list) = Create(l => Details(l, 200));
        using (form)
        {
            Assert.Same(list.Items[0], list.TopItem);
            list.EnsureVisible(150);
            DoEvents();
            Rectangle r150 = list.Items[150].Bounds;
            Assert.True(r150.Top >= list.NTHeaderHeightForTest && r150.Bottom <= list.ClientSize.Height, r150.ToString());
            list.TopItem = list.Items[40];
            DoEvents();
            Assert.Same(list.Items[40], list.TopItem);
            int top = list.Items[40].Bounds.Top;
            Point p = S(list, new Point(50, 100));
            W(form).Wheel(p.X, p.Y, -120);
            DoEvents();
            Assert.Equal(43, list.TopItem!.Index);
            Assert.True(list.NTVScrollBarShownForTest);
            Assert.True(top > 0);
            Assert.Throws<InvalidOperationException>(() =>
            {
                list.View = View.LargeIcon;
                _ = list.TopItem;
            });
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Label editing
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void LabelEdit_BeginEdit_CommitCancel_AndClickToEdit()
    {
        (Form form, ListView list) = Create(l => { Details(l, 6); l.LabelEdit = true; });
        using (form)
        {
            List<string> log = [];
            list.BeforeLabelEdit += (s, e) => log.Add($"before {e.Item}");
            list.AfterLabelEdit += (s, e) => log.Add($"after {e.Item} {e.Label ?? "(null)"}");
            list.Items[1].BeginEdit();
            TextBox box = list.NTEditBox!;
            Assert.NotNull(box);
            Assert.Equal("Pictures", box.Text);
            Assert.Equal(list.Items[1].GetBounds(ItemBoundsPortion.Label).Left, box.Left);
            W(form).Type("Holidays");
            Snapshot(form, "listview-labeledit");
            Press(form, Keys.Enter);
            Assert.Null(list.NTEditBox);
            Assert.Equal("Holidays", list.Items[1].Text);
            Assert.True(list.Focused);
            Assert.Equal(["before 1", "after 1 Holidays"], log);

            log.Clear();
            list.Items[2].BeginEdit();
            W(form).Type("Nope");
            Press(form, Keys.Escape);
            Assert.Equal("Music", list.Items[2].Text);
            Assert.Equal(["before 2", "after 2 (null)"], log);

            // AfterLabelEdit can refuse the text, BeforeLabelEdit can refuse editing.
            list.AfterLabelEdit += (s, e) => e.CancelEdit = e.Label == "Bad";
            list.Items[3].BeginEdit();
            W(form).Type("Bad");
            Press(form, Keys.Enter);
            Assert.Equal("Videos", list.Items[3].Text);

            // A click on the label of the selected item starts editing after the double click time.
            Click(form, list, Center(list.Items[4].GetBounds(ItemBoundsPortion.Label)));
            Thread.Sleep(SystemInformation.DoubleClickTime / 4);
            Click(form, list, Center(list.Items[4].GetBounds(ItemBoundsPortion.Label)));
            Thread.Sleep(SystemInformation.DoubleClickTime + 50);
            DoEvents();
            Assert.NotNull(list.NTEditBox);
            Click(form, list, Center(list.Items[0].GetBounds(ItemBoundsPortion.Label)));
            Assert.Null(list.NTEditBox);

            list.BeforeLabelEdit += (s, e) => e.CancelEdit = true;
            list.Items[3].BeginEdit();
            Assert.Null(list.NTEditBox);
            list.LabelEdit = false;
            Assert.Throws<InvalidOperationException>(() => list.Items[3].BeginEdit());
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Groups
    // ---------------------------------------------------------------------------------------------------------

    private static void AddGroups(ListView list, bool collapsible = true)
    {
        ListViewGroup folders = new("folders", "Folders") { CollapsedState = collapsible ? ListViewGroupCollapsedState.Expanded : ListViewGroupCollapsedState.Default };
        ListViewGroup documents = new("documents", "Documents") { Subtitle = "Recently changed", Footer = "End of documents", CollapsedState = collapsible ? ListViewGroupCollapsedState.Expanded : ListViewGroupCollapsedState.Default, TaskLink = "Show all" };
        list.Groups.Add(folders);
        list.Groups.Add(documents);
        foreach (ListViewItem item in list.Items)
        {
            if (item.Index % 5 == 4)
            {
                continue; // in the default group
            }

            item.Group = item.SubItems.Count > 2 && item.SubItems[2].Text == "File folder" ? folders : documents;
        }
    }

    [Fact]
    public void Groups_Layout_Collapse_TaskLink_Keyboard()
    {
        (Form form, ListView list) = Create(l => { Details(l, 14); AddGroups(l); }, formSize: new Size(460, 480), size: new Size(440, 460));
        using (form)
        {
            ListViewGroup folders = list.Groups[0];
            ListViewGroup documents = list.Groups[1];
            Snapshot(form, "listview-groups-details");

            // Visual order: the default group first, then the groups.
            int[] defaultItems = [.. list.Items.Cast<ListViewItem>().Where(i => i.Group is null).Select(i => i.Index)];
            int[] folderItems = [.. folders.Items.Cast<ListViewItem>().Select(i => i.Index).Order()];
            int[] documentItems = [.. documents.Items.Cast<ListViewItem>().Select(i => i.Index).Order()];
            Assert.True(list.Items[defaultItems[^1]].Bounds.Bottom <= list.Items[folderItems[0]].Bounds.Top);
            Assert.True(list.Items[folderItems[^1]].Bounds.Bottom <= list.Items[documentItems[0]].Bounds.Top - 20);

            // Keyboard crosses the groups in visual order.
            list.Items[defaultItems[^1]].Selected = true;
            list.Items[defaultItems[^1]].Focused = true;
            Press(form, Keys.Down);
            Assert.Equal(folderItems[0], list.SelectedIndices[0]);
            Press(form, Keys.Up);
            Assert.Equal(defaultItems[^1], list.SelectedIndices[0]);
            Press(form, Keys.End);
            Assert.Equal(documentItems[^1], list.SelectedIndices[0]);
            Press(form, Keys.Home);
            Assert.Equal(defaultItems[0], list.SelectedIndices[0]);

            // Shift+Down from the default group selects across the group header.
            list.SelectedIndices.Clear();
            list.Items[defaultItems[^1]].Selected = true;
            list.Items[defaultItems[^1]].Focused = true;
            Press(form, Keys.Down | Keys.Shift);
            Press(form, Keys.Down | Keys.Shift);
            Assert.Equal(3, list.SelectedIndices.Count);

            // Collapse with the header button.
            List<string> log = [];
            list.GroupCollapsedStateChanged += (s, e) => log.Add($"collapsed {e.GroupIndex} {list.Groups[e.GroupIndex].CollapsedState}");
            list.GroupTaskLinkClick += (s, e) => log.Add($"task {e.GroupIndex}");
            Rectangle folderTop = list.Items[folderItems[0]].Bounds;
            Point button = new(list.ClientSize.Width - 16, folderTop.Top - 14);
            Click(form, list, button);
            Assert.Equal(["collapsed 0 Collapsed"], log);
            Assert.Equal(ListViewGroupCollapsedState.Collapsed, folders.CollapsedState);
            Assert.True(list.Items[folderItems[0]].Bounds.IsEmpty);
            Snapshot(form, "listview-groups-collapsed");

            // Keyboard skips the collapsed group.
            list.Items[defaultItems[^1]].Focused = true;
            Press(form, Keys.Down);
            Assert.Equal(documentItems[0], list.SelectedIndices[0]);

            // EnsureVisible on an item of a collapsed group expands it.
            list.EnsureVisible(folderItems[1]);
            Assert.Equal(ListViewGroupCollapsedState.Expanded, folders.CollapsedState);

            // The task link.
            log.Clear();
            Rectangle documentTop = list.Items[documentItems[0]].Bounds;
            int headerY = documentTop.Top - list.Font.Height - 18;
            for (int x = list.ClientSize.Width - 40; x > list.ClientSize.Width - 120 && log.Count == 0; x -= 6)
            {
                Click(form, list, new Point(x, headerY + 8));
            }

            Assert.Equal(["task 1"], log);

            // Groups in the icon views.
            list.View = View.LargeIcon;
            DoEvents();
            Snapshot(form, "listview-groups-largeicon");
            Assert.True(list.Items[folderItems[0]].Bounds.Top > list.Items[defaultItems[0]].Bounds.Bottom);

            // List view shows no groups; ShowGroups = false too.
            list.View = View.List;
            DoEvents();
            Assert.Equal(list.Items[0].Bounds.Bottom, list.Items[1].Bounds.Top);
            list.View = View.Details;
            list.ShowGroups = false;
            DoEvents();
            Assert.Equal(list.Items[0].Bounds.Bottom, list.Items[1].Bounds.Top);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Owner draw, insertion mark, drag, tooltips, hover
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void OwnerDraw_RaisesItemSubItemAndHeaderEvents()
    {
        (Form form, ListView list) = Create(l => { Details(l, 5); l.OwnerDraw = true; });
        using (form)
        {
            List<string> log = [];
            list.DrawColumnHeader += (s, e) =>
            {
                log.Add($"header {e.ColumnIndex}");
                e.DrawBackground();
                e.DrawText();
            };

            list.DrawItem += (s, e) =>
            {
                log.Add($"item {e.ItemIndex}");
                if ((e.State & ListViewItemStates.Selected) != 0)
                {
                    using SolidBrush brush = new(Color.FromArgb(255, 230, 180));
                    e.Graphics.FillRectangle(brush, e.Bounds);
                }
            };

            list.DrawSubItem += (s, e) =>
            {
                log.Add($"sub {e.ItemIndex}.{e.ColumnIndex}");
                if (e.ColumnIndex == 1)
                {
                    TextRenderer.DrawText(e.Graphics, e.SubItem!.Text, list.Font, e.Bounds, Color.DarkGreen, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
                else
                {
                    e.DrawDefault = true;
                }
            };

            list.Items[1].Selected = true;
            list.Invalidate();
            DoEvents();
            Assert.Contains("header 0", log);
            Assert.Contains("header 3", log);
            Assert.Contains("item 4", log);
            Assert.Contains("sub 4.3", log);
            Assert.Equal(5 * 4, log.Count(l => l.StartsWith("sub ")));
            Snapshot(form, "listview-ownerdraw");
        }
    }

    [Fact]
    public void InsertionMark_Bounds_NearestIndex()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.LargeIcon;
            l.LargeImageList = CreateLargeImages();
            l.Items.AddRange(SampleItems(8));
        });

        using (form)
        {
            Assert.Equal(Rectangle.Empty, list.InsertionMark.Bounds);
            list.InsertionMark.Index = 2;
            Rectangle before = list.InsertionMark.Bounds;
            Assert.Equal(list.Items[2].Bounds.Top - 2, before.Top);
            list.InsertionMark.AppearsAfterItem = true;
            Assert.True(list.InsertionMark.Bounds.Left > before.Left);
            list.InsertionMark.Color = Color.Red;
            Assert.Equal(Color.Red, list.InsertionMark.Color);
            Assert.Equal(5, list.InsertionMark.NearestIndex(Center(list.Items[5].Bounds)));
            Snapshot(form, "listview-insertionmark");
            list.InsertionMark.Index = -1;
            Assert.Equal(Rectangle.Empty, list.InsertionMark.Bounds);
        }
    }

    [Fact]
    public void ItemDrag_AndDropReordersItems()
    {
        (Form form, ListView list) = Create(l =>
        {
            Details(l, 6);
            l.AllowDrop = true;
        });

        using (form)
        {
            ItemDragEventArgs? drag = null;
            DragDropEffects result = DragDropEffects.None;
            HeadlessWindow window = W(form);
            Point target = S(list, Center(list.Items[4].GetBounds(ItemBoundsPortion.Label)));
            list.ItemDrag += (s, e) =>
            {
                drag = e;
                list.BeginInvoke(() =>
                {
                    window.MouseMove(target.X, target.Y);
                    window.MouseMove(target.X + 1, target.Y);
                    window.MouseUp(target.X + 1, target.Y);
                });

                result = list.DoDragDrop(list.SelectedItems.Cast<ListViewItem>().ToArray(), DragDropEffects.Move);
            };

            list.DragEnter += (s, e) => e.Effect = DragDropEffects.Move;
            list.DragOver += (s, e) =>
            {
                e.Effect = DragDropEffects.Move;
                Point client = list.PointToClient(new Point(e.X, e.Y));
                list.InsertionMark.Index = list.InsertionMark.NearestIndex(client);
            };

            list.DragDrop += (s, e) =>
            {
                Point client = list.PointToClient(new Point(e.X, e.Y));
                ListViewItem dropTarget = list.GetItemAt(client.X, client.Y)!;
                ListViewItem[] moved = (ListViewItem[])e.Data!.GetData(typeof(ListViewItem[]))!;
                foreach (ListViewItem item in moved)
                {
                    item.Remove();
                }

                int index = dropTarget.Index + 1;
                foreach (ListViewItem item in moved)
                {
                    list.Items.Insert(index++, item);
                }
            };

            list.Items[0].Selected = true;
            Point start = S(list, Center(list.Items[0].GetBounds(ItemBoundsPortion.Label)));
            window.MouseDown(start.X, start.Y);
            window.MouseMove(start.X + 10, start.Y + 10);
            DoEvents();

            Assert.NotNull(drag);
            Assert.Equal("Documents", ((ListViewItem)drag!.Item!).Text);
            Assert.Equal(DragDropEffects.Move, result);
            Assert.Equal("Downloads", list.Items[3].Text);
            Assert.Equal("Documents", list.Items[4].Text);
        }
    }

    [Fact]
    public void ItemMouseHover_ToolTips_HoverSelection_HotTracking()
    {
        (Form form, ListView list) = Create(l =>
        {
            Details(l, 6);
            l.ShowItemToolTips = true;
            l.Items[1].ToolTipText = "The pictures folder";
        });

        using (form)
        {
            List<string> hovered = [];
            list.ItemMouseHover += (s, e) => hovered.Add(e.Item.Text);
            Point p = S(list, Center(list.Items[1].GetBounds(ItemBoundsPortion.Label)));
            W(form).MouseMove(p.X, p.Y);
            Thread.Sleep(SystemInformation.MouseHoverTime + 50);
            DoEvents();
            Assert.Equal(["Pictures"], hovered);
            Assert.Equal(1, list.NTToolTipIndex);
            Assert.True(list.NTItemToolTip!.NTTipWindow!.Visible);
            Snapshot(list.NTItemToolTip.NTTipWindow, "listview-tooltip");
            Point q = S(list, Center(list.Items[3].GetBounds(ItemBoundsPortion.Label)));
            W(form).MouseMove(q.X, q.Y);
            DoEvents();
            Assert.Equal(-1, list.NTToolTipIndex);

            // HoverSelection selects the hovered item; HotTracking implies it with OneClick activation.
            list.HotTracking = true;
            Assert.True(list.HoverSelection);
            Assert.Equal(ItemActivation.OneClick, list.Activation);
            Thread.Sleep(SystemInformation.MouseHoverTime + 50);
            DoEvents();
            Assert.Equal([3], list.SelectedIndices.Cast<int>());
            Snapshot(form, "listview-hottracking");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Virtual mode
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void VirtualMode_Basics()
    {
        Dictionary<int, ListViewItem> store = [];
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.Details;
            l.Columns.Add("Name", 150);
            l.Columns.Add("Value", 80);
            l.VirtualMode = true;
            l.RetrieveVirtualItem += (s, e) =>
            {
                if (!store.TryGetValue(e.ItemIndex, out ListViewItem? item))
                {
                    store[e.ItemIndex] = item = new ListViewItem([$"Row {e.ItemIndex}", $"{e.ItemIndex * 2}"]);
                }

                e.Item = item;
            };

            l.VirtualListSize = 100;
        });

        using (form)
        {
            Assert.Throws<InvalidOperationException>(() => list.Items.Add("x"));
            Assert.Throws<InvalidOperationException>(() => list.SelectedItems.Count);
            Assert.Equal(100, list.Items.Count);
            Assert.Equal("Row 42", list.Items[42].Text);
            Assert.Equal(42, list.Items[42].Index);

            List<string> log = [];
            list.ItemSelectionChanged += (s, e) => log.Add($"item {e.ItemIndex} {e.IsSelected}");
            list.VirtualItemsSelectionRangeChanged += (s, e) => log.Add($"range {e.StartIndex}-{e.EndIndex} {e.IsSelected}");
            Click(form, list, Center(list.GetItemRect(2, ItemBoundsPortion.Label)));
            Assert.Equal(["item 2 True"], log);
            Click(form, list, Center(list.GetItemRect(5, ItemBoundsPortion.Label)), modifiers: Keys.Shift);
            Assert.Equal([2, 3, 4, 5], list.SelectedIndices.Cast<int>());
            Assert.Contains("range 2-5 True", log);
            list.SelectedIndices.Clear();
            Assert.Empty(list.SelectedIndices);

            list.VirtualListSize = 10;
            DoEvents();
            Assert.Equal(10, list.Items.Count);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Complex scenario 1: Details, 10,000 items x 6 columns, groups, images, check boxes
    // ---------------------------------------------------------------------------------------------------------

    private const int BigCount = 10_000;

    [Fact]
    public void Complex_Details_TenThousandItems()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.Details;
            l.FullRowSelect = true;
            l.CheckBoxes = true;
            l.LabelEdit = true;
            l.AllowColumnReorder = true;
            l.GridLines = false;
            l.HideSelection = false;
            l.SmallImageList = CreateSmallImages();
            AddColumns(l, 6);
        }, size: new Size(620, 420), formSize: new Size(640, 440));

        using (form)
        {
            Stopwatch sw = Stopwatch.StartNew();
            ListViewGroup[] groups = [.. Enumerable.Range(0, 5).Select(g => new ListViewGroup($"g{g}", $"Group {g}") { CollapsedState = ListViewGroupCollapsedState.Expanded })];
            ListViewItem[] items = new ListViewItem[BigCount];
            for (int i = 0; i < BigCount; i++)
            {
                items[i] = new ListViewItem([$"Item {i:D5}", $"{(i * 7919) % 100_000} KB", i % 3 == 0 ? "Folder" : "Document", $"2026-{(i % 12) + 1:D2}-{(i % 28) + 1:D2}", $"user{i % 17}", $"tag{i % 9}"], i % 3)
                {
                    Group = groups[i % 5],
                    Checked = i % 11 == 0,
                };
            }

            long build = sw.ElapsedMilliseconds;
            sw.Restart();
            list.BeginUpdate();
            list.Groups.AddRange(groups);
            list.Items.AddRange(items);
            list.EndUpdate();
            long insert = sw.ElapsedMilliseconds;
            sw.Restart();
            DoEvents();
            long firstPaint = sw.ElapsedMilliseconds;
            Assert.Equal(BigCount, list.Items.Count);
            Assert.Equal(BigCount / 11 + 1, list.CheckedIndices.Count);
            Snapshot(form, "listview-complex-details");

            // Sort by a column with a comparer (header click), twice for descending.
            list.ColumnClick += (s, e) =>
            {
                bool descending = list.Columns[e.Column].SortGlyphDirection == SortOrder.Ascending;
                foreach (ColumnHeader c in list.Columns)
                {
                    c.SortGlyphDirection = SortOrder.None;
                }

                list.Columns[e.Column].SortGlyphDirection = descending ? SortOrder.Descending : SortOrder.Ascending;
                list.ListViewItemSorter = new ColumnComparer(e.Column, descending);
            };

            sw.Restart();
            Click(form, list, Center(HeaderRect(list, 1)));
            long sort = sw.ElapsedMilliseconds;
            int[] sizes = [.. list.Items.Cast<ListViewItem>().Select(i => int.Parse(i.SubItems[1].Text.Split(' ')[0]))];
            Assert.Equal(sizes.Order(), sizes);
            Click(form, list, Center(HeaderRect(list, 1)));
            Assert.Equal(list.Items.Cast<ListViewItem>().Select(i => int.Parse(i.SubItems[1].Text.Split(' ')[0])).OrderDescending(),
                list.Items.Cast<ListViewItem>().Select(i => int.Parse(i.SubItems[1].Text.Split(' ')[0])));
            Snapshot(form, "listview-complex-details-sorted");

            // Resize a column by mouse, then reorder by mouse.
            Rectangle nameHeader = HeaderRect(list, 0);
            Drag(form, list, new Point(nameHeader.Right - 1, 6), new Point(nameHeader.Right + 29, 6), steps: 3);
            Assert.Equal(170, list.Columns[0].Width);
            Rectangle tags = HeaderRect(list, 5);
            if (tags.Right > list.ClientSize.Width)
            {
                list.Columns[4].Width = 60;
                DoEvents();
                tags = HeaderRect(list, 5);
            }

            Drag(form, list, Center(tags), new Point(HeaderRect(list, 1).Left + 5, 6), steps: 6);
            Assert.Equal(1, list.Columns[5].DisplayIndex);

            // Multi-select with Shift/Ctrl and a rubber band across visible rows.
            ListViewItem top = list.TopItem!;
            int first = top.Index;
            Point P(int index) => Center(list.Items[index].GetBounds(ItemBoundsPortion.Label));
            Click(form, list, P(first));
            Assert.Equal([first], list.SelectedIndices.Cast<int>());
            ListViewItem below = list.Items.Cast<ListViewItem>().First(i => i.Group == top.Group && i.Bounds.Top == top.Bounds.Bottom + 0);
            Click(form, list, P(below.Index), modifiers: Keys.Shift);
            Assert.Equal(2, list.SelectedIndices.Count);
            Click(form, list, P(list.HitTest(30, top.Bounds.Bottom + (5 * top.Bounds.Height) + 3).Item!.Index), modifiers: Keys.Control);
            Assert.Equal(3, list.SelectedIndices.Count);

            // Label edit: commit and cancel.
            ListViewItem edited = list.Items[first];
            edited.BeginEdit();
            W(form).Type("Renamed");
            Press(form, Keys.Enter);
            Assert.Equal("Renamed", edited.Text);
            edited.BeginEdit();
            W(form).Type("Nope");
            Press(form, Keys.Escape);
            Assert.Equal("Renamed", edited.Text);

            // Keyboard across groups: Down from the last item of a group reaches the first item of the next one.
            ListViewGroup g0 = list.Groups[0];
            ListViewItem lastOfG0 = g0.Items.Cast<ListViewItem>().OrderBy(i => i.Index).Last();
            ListViewItem firstOfG1 = list.Groups[1].Items.Cast<ListViewItem>().OrderBy(i => i.Index).First();
            list.SelectedIndices.Clear();
            lastOfG0.Selected = true;
            lastOfG0.Focused = true;
            sw.Restart();
            Press(form, Keys.Down);
            long keyAcross = sw.ElapsedMilliseconds;
            Assert.Same(firstOfG1, list.FocusedItem);
            Assert.True(list.ClientRectangle.IntersectsWith(firstOfG1.Bounds));

            // Collapse a group with the mouse and EnsureVisible at the end.
            sw.Restart();
            ListViewItem last = list.Items[^1];
            last.EnsureVisible();
            DoEvents();
            long ensureVisible = sw.ElapsedMilliseconds;
            Assert.True(InView(list, last.Bounds));
            ListViewItem visualLast = list.Groups[4].Items.Cast<ListViewItem>().OrderBy(i => i.Index).Last();
            Press(form, Keys.End);
            Assert.Same(visualLast, list.FocusedItem);
            Assert.True(InView(list, visualLast.Bounds));
            Snapshot(form, "listview-complex-details-end");

            // Scrolling performance: page through with the keyboard.
            sw.Restart();
            Press(form, Keys.Home);
            for (int i = 0; i < 20; i++)
            {
                Press(form, Keys.PageDown);
            }

            long paging = sw.ElapsedMilliseconds;

            // Shift+End selects all the 10,000 items (one notification per item, like comctl32).
            int selectionEvents = 0;
            list.SelectedIndexChanged += (s, e) => selectionEvents++;
            Press(form, Keys.Home);
            sw.Restart();
            Press(form, Keys.End | Keys.Shift);
            long selectAll = sw.ElapsedMilliseconds;
            Assert.Equal(BigCount, list.SelectedIndices.Count);
            Assert.Equal(BigCount, list.SelectedItems.Count);
            Assert.True(selectionEvents >= BigCount - 1);

            _output.WriteLine($"10,000 items x 6 columns, 5 groups: build {build} ms, AddRange {insert} ms, first paint {firstPaint} ms, sort {sort} ms, key across groups {keyAcross} ms, EnsureVisible(last) {ensureVisible} ms, 20 x PageDown {paging} ms, Shift+End (select 10,000) {selectAll} ms");
            Assert.True(insert < 3000, $"AddRange took {insert} ms");
            Assert.True(sort < 3000, $"sort took {sort} ms");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Complex scenario 2: virtual mode with 1,000,000 items
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Complex_Virtual_OneMillionItems()
    {
        const int Count = 1_000_000;
        int retrieved = 0;
        List<(int From, int To)> hints = [];
        List<string> searches = [];
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.Details;
            l.FullRowSelect = true;
            l.SmallImageList = CreateSmallImages();
            l.Columns.Add("Name", 160);
            l.Columns.Add("Square", 120, HorizontalAlignment.Right);
            l.Columns.Add("Hex", 100);
            l.VirtualMode = true;
            l.RetrieveVirtualItem += (s, e) =>
            {
                retrieved++;
                e.Item = new ListViewItem([$"Row {e.ItemIndex:D7}", $"{(long)e.ItemIndex * e.ItemIndex}", $"0x{e.ItemIndex:X}"], e.ItemIndex % 3);
            };

            l.CacheVirtualItems += (s, e) => hints.Add((e.StartIndex, e.EndIndex));
            l.SearchForVirtualItem += (s, e) =>
            {
                searches.Add($"{e.Text} {e.StartIndex} {e.IsPrefixSearch}");

                // "Row 0123456" -> the number.
                if (e.Text.StartsWith("Row ", StringComparison.OrdinalIgnoreCase) && int.TryParse(e.Text[4..].PadRight(7, '0'), out int n) && n < Count)
                {
                    e.Index = n;
                }
            };
        }, size: new Size(420, 320));

        using (form)
        {
            Stopwatch sw = Stopwatch.StartNew();
            list.VirtualListSize = Count;
            DoEvents();
            long firstPaint = sw.ElapsedMilliseconds;
            int visibleRows = (list.ClientSize.Height - list.GetItemRect(0).Top) / list.GetItemRect(0).Height + 1;
            Assert.InRange(retrieved, 1, visibleRows * 2);
            Assert.NotEmpty(hints);
            Assert.Equal(0, hints[^1].From);
            Assert.InRange(hints[^1].To, visibleRows - 3, visibleRows + 1);

            // End: the last item, painting asks only the visible ones.
            retrieved = 0;
            Click(form, list, Center(list.GetItemRect(0, ItemBoundsPortion.Label)));
            retrieved = 0;
            sw.Restart();
            Press(form, Keys.End);
            long end = sw.ElapsedMilliseconds;
            Assert.Equal([Count - 1], list.SelectedIndices.Cast<int>());
            Assert.Equal(Count - 1, list.FocusedItem!.Index);
            Assert.True(InView(list, list.GetItemRect(Count - 1)));
            Assert.InRange(retrieved, 1, (visibleRows * 3) + 4);
            Assert.InRange(hints[^1].To, Count - 2, Count - 1);
            Snapshot(form, "listview-virtual-end");

            // Shift+Home selects everything: one range notification.
            List<string> ranges = [];
            list.VirtualItemsSelectionRangeChanged += (s, e) => ranges.Add($"{e.StartIndex}-{e.EndIndex} {e.IsSelected}");
            sw.Restart();
            Press(form, Keys.Home | Keys.Shift);
            long selectAll = sw.ElapsedMilliseconds;
            Assert.Equal(["0-999999 True"], ranges);
            Assert.Equal(Count, list.SelectedIndices.Count);
            Assert.True(list.SelectedIndices.Contains(500_000));
            Assert.Equal(0, list.TopItem!.Index);

            // Home: back to one item.
            ranges.Clear();
            Press(form, Keys.Home);
            Assert.Equal([0], list.SelectedIndices.Cast<int>());
            Assert.Contains("0-999999 False", ranges);

            // Incremental search goes through SearchForVirtualItem.
            sw.Restart();
            W(form).Type("Row 05");
            DoEvents();
            long search = sw.ElapsedMilliseconds;
            Assert.Contains(searches, s => s.StartsWith("Row 05 ", StringComparison.Ordinal));
            Assert.Equal(500_000, list.SelectedIndices[0]);
            Assert.True(InView(list, list.GetItemRect(500_000)));
            Assert.Equal("Row 0500000", list.Items[500_000].Text);
            ListViewItem? found = list.FindItemWithText("Row 0777");
            Assert.Equal(777_000, found!.Index);

            // Scroll bar drag to the middle and wheel.
            retrieved = 0;
            sw.Restart();
            list.TopItem = list.Items[250_000];
            DoEvents();
            Assert.Equal(250_000, list.TopItem!.Index);
            Point p = S(list, new Point(50, 100));
            W(form).Wheel(p.X, p.Y, -360);
            DoEvents();
            long scroll = sw.ElapsedMilliseconds;
            Assert.Equal(250_009, list.TopItem!.Index);
            Assert.InRange(retrieved, 1, visibleRows * 6);

            // Hit testing at the end of the list.
            list.EnsureVisible(Count - 1);
            DoEvents();
            Rectangle lastRect = list.GetItemRect(Count - 1);
            Assert.Equal(Count - 1, list.HitTest(Center(lastRect)).Item!.Index);

            _output.WriteLine($"1,000,000 virtual items: first paint {firstPaint} ms, End {end} ms, Shift+Home (select all) {selectAll} ms, search {search} ms, TopItem + wheel {scroll} ms; {retrieved} items retrieved for the last scroll");
            Assert.True(end < 1000, $"End took {end} ms");
            Assert.True(selectAll < 1000, $"Shift+Home took {selectAll} ms");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Complex scenario 3: LargeIcon and Tile views
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Complex_LargeIcon_And_Tile_ArrangementAndKeyboard()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.LargeIcon;
            l.LargeImageList = CreateLargeImages();
            l.SmallImageList = CreateSmallImages();
            AddColumns(l, 4);
            l.Items.AddRange(SampleItems(500));
            l.LabelEdit = true;
        }, size: new Size(460, 340), formSize: new Size(480, 360));

        using (form)
        {
            Stopwatch sw = Stopwatch.StartNew();
            DoEvents();
            long paint = sw.ElapsedMilliseconds;

            // Arrangement: rows of equal cells.
            int perRow = list.Items.Cast<ListViewItem>().TakeWhile(i => i.Bounds.Top == list.Items[0].Bounds.Top).Count();
            Assert.True(perRow >= 4);
            Rectangle cell0 = list.GetItemRect(0, ItemBoundsPortion.Icon);
            Rectangle cell1 = list.GetItemRect(1, ItemBoundsPortion.Icon);
            Rectangle cellBelow = list.GetItemRect(perRow, ItemBoundsPortion.Icon);
            Assert.Equal(cell0.Top, cell1.Top);
            Assert.Equal(cell0.Left, cellBelow.Left);
            Assert.True(cell1.Left - cell0.Left >= 75);

            // Keyboard: Right, Down, End, Home, PageDown.
            Click(form, list, Center(list.Items[0].GetBounds(ItemBoundsPortion.Icon)));
            Press(form, Keys.Right);
            Press(form, Keys.Down);
            Assert.Equal(1 + perRow, list.FocusedItem!.Index);
            sw.Restart();
            Press(form, Keys.End);
            long end = sw.ElapsedMilliseconds;
            Assert.Equal(499, list.FocusedItem.Index);
            Assert.True(list.ClientRectangle.IntersectsWith(list.Items[499].Bounds));
            Press(form, Keys.PageUp);
            Assert.True(list.FocusedItem.Index < 499 - perRow);
            Assert.Equal(499 % perRow, list.FocusedItem.Index % perRow);
            Press(form, Keys.Home);
            Assert.Equal(0, list.FocusedItem.Index);
            Snapshot(form, "listview-complex-largeicon");

            // Resizing the control rearranges the icons.
            list.Width = 300;
            DoEvents();
            int perRowNarrow = list.Items.Cast<ListViewItem>().TakeWhile(i => i.Bounds.Top == list.Items[0].Bounds.Top).Count();
            Assert.True(perRowNarrow < perRow);

            // Alignment Left: column-major.
            list.Alignment = ListViewAlignment.Left;
            DoEvents();
            Assert.Equal(list.GetItemRect(0, ItemBoundsPortion.Icon).Left, list.GetItemRect(1, ItemBoundsPortion.Icon).Left);
            list.Alignment = ListViewAlignment.Top;
            list.Width = 460;

            // Tile view.
            list.View = View.Tile;
            list.TileSize = new Size(210, 56);
            DoEvents();
            int tilesPerRow = list.Items.Cast<ListViewItem>().TakeWhile(i => i.Bounds.Top == list.Items[0].Bounds.Top).Count();
            Assert.Equal(2, tilesPerRow);
            Click(form, list, Center(list.Items[0].Bounds));
            Press(form, Keys.Right);
            Press(form, Keys.Down);
            Assert.Equal(3, list.FocusedItem.Index);
            Press(form, Keys.Left);
            Assert.Equal(2, list.FocusedItem.Index);
            Snapshot(form, "listview-complex-tile");
            sw.Restart();
            Press(form, Keys.End);
            long tileEnd = sw.ElapsedMilliseconds;
            Assert.Equal(499, list.FocusedItem.Index);

            // Label edit in the icon view.
            list.View = View.LargeIcon;
            DoEvents();
            list.Items[499].BeginEdit();
            Assert.NotNull(list.NTEditBox);
            W(form).Type("Last");
            Press(form, Keys.Enter);
            Assert.Equal("Last", list.Items[499].Text);

            _output.WriteLine($"500 items: LargeIcon paint {paint} ms, End {end} ms, Tile End {tileEnd} ms");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Themes
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    [InlineData("classic")]
    [InlineData("macos-light")]
    public void Snapshots_AllViews_InThemes(string theme)
    {
        Application.SetTheme(theme);
        try
        {
            (Form form, ListView list) = Create(l =>
            {
                Details(l, 24);
                l.CheckBoxes = true;
                l.GridLines = false;
                AddGroups(l);
                l.Items[2].Checked = true;
                l.Items[5].Checked = true;
            }, size: new Size(500, 360), formSize: new Size(520, 380));

            using (form)
            {
                list.Columns[1].SortGlyphDirection = SortOrder.Ascending;
                list.Items[1].Selected = true;
                list.Items[3].Selected = true;
                list.Items[3].Focused = true;

                // The hot item.
                Point hot = S(list, Center(list.Items[6].GetBounds(ItemBoundsPortion.Label)));
                W(form).MouseMove(hot.X, hot.Y);
                DoEvents();
                Snapshot(form, $"listview-{theme}-details-groups");

                list.ShowGroups = false;
                list.GridLines = true;
                DoEvents();
                Snapshot(form, $"listview-{theme}-details-gridlines");

                // Not focused: selected-not-focused.
                list.HideSelection = false;
                Button other = new() { Location = new Point(512, 340), Size = new Size(40, 30) };
                form.Controls.Add(other);
                other.Focus();
                DoEvents();
                Snapshot(form, $"listview-{theme}-details-unfocused");
                list.Focus();

                list.CheckBoxes = false;
                list.ShowGroups = true;
                foreach (View view in new[] { View.LargeIcon, View.SmallIcon, View.List, View.Tile })
                {
                    list.View = view;
                    DoEvents();
                    W(form).MouseMove(hot.X, hot.Y + 1);
                    DoEvents();
                    Snapshot(form, $"listview-{theme}-{view.ToString().ToLowerInvariant()}");
                }
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void OverlayScrollBars_TakeNoSpace()
    {
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        try
        {
            (Form form, ListView list) = Create(l => Details(l, 80));
            using (form)
            {
                Assert.Equal(list.Width - 4, list.ClientSize.Width);
                Press(form, Keys.End);
                DoEvents();
                Snapshot(form, "listview-overlay-scrollbars");
                Assert.True(InView(list, list.Items[79].Bounds));
            }
        }
        finally
        {
            Application.ScrollBarMode = ScrollBarMode.Auto;
        }
    }


    [Fact]
    public void Columns_AutoSizeBeforeHandle_DisplayIndex_Remove()
    {
        ListView list = new() { View = View.Details, Size = new Size(400, 200) };
        list.Columns.Add("Name", -1);
        list.Columns.Add("Size", 70);
        list.Columns.Add("Comment", -2);
        list.Items.Add(new ListViewItem(["A rather long item name", "1 KB", "x"]));
        Assert.Equal(-1, list.Columns[0].Width);
        list.AutoResizeColumn(0, ColumnHeaderAutoResizeStyle.ColumnContent);

        Form form = new() { ClientSize = new Size(420, 220) };
        form.Controls.Add(list);
        form.Show();
        DoEvents();
        using (form)
        {
            int nameWidth = list.Columns[0].Width;
            Assert.InRange(nameWidth, 120, 220);

            // -2 on the last column fills the client area.
            Assert.Equal(list.ClientSize.Width - nameWidth - 70, list.Columns[2].Width);
            List<int> changed = [];
            list.ColumnWidthChanged += (s, e) => changed.Add(e.ColumnIndex);
            list.Columns[1].Width = 90;
            Assert.Equal([1], changed);
            Assert.Equal(nameWidth, list.Items[0].SubItems[1].Bounds.Left);

            // DisplayIndex set by code.
            list.Columns[2].DisplayIndex = 0;
            DoEvents();
            Assert.Equal(0, list.Items[0].SubItems[2].Bounds.Left);
            Assert.Equal(1, list.Columns[0].DisplayIndex);

            // Removing a column: the sub items keep their column (Columns[i] shows SubItems[i]).
            list.Columns.RemoveAt(2);
            DoEvents();
            Assert.Equal(2, list.Columns.Count);
            Assert.Equal(0, list.Columns[0].DisplayIndex);
            Assert.Equal(0, list.GetItemRect(0).Left);

            // Changing a sub item text repaints; the font change relayouts.
            list.Items[0].SubItems[1].Text = "2 KB";
            list.Font = new Font(list.Font.FontFamily, 12);
            DoEvents();
            Assert.True(list.Items[0].Bounds.Height > 18);
        }
    }

    [Fact]
    public void Tile_DefaultSize_And_Clear_ResetsScroll()
    {
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.Tile;
            l.LargeImageList = CreateLargeImages();
            AddColumns(l, 3);
            l.Items.AddRange(SampleItems(40, 3));
        });

        using (form)
        {
            Size tile = list.TileSize;
            Assert.True(tile.Width > 100 && tile.Height >= 40, tile.ToString());
            Assert.Throws<ArgumentOutOfRangeException>(() => list.TileSize = new Size(0, 10));
            Assert.Throws<NotSupportedException>(() => list.CheckBoxes = true);
            Press(form, Keys.End);
            Assert.True(list.Items[39].Bounds.Top > 0);
            list.Items.Clear();
            list.Items.AddRange(SampleItems(3, 3));
            DoEvents();
            Assert.Equal(TileMarginForTest, list.Items[0].Bounds.Top);
        }
    }

    [Fact]
    public void Details_SubItemsWithoutStyle_PaintWhenTheItemStyleIsNotUsed()
    {
        // UseItemStyleForSubItems = false with sub-items added by text only (no style of their own) next to one with a
        // back color: painting the row read the back color of a sub-item without a style (an assertion in Debug, a
        // NullReferenceException in Release).
        (Form form, ListView list) = Create(l =>
        {
            l.View = View.Details;
            l.FullRowSelect = true;
            AddColumns(l, 3);
            ListViewItem item = new("Report") { UseItemStyleForSubItems = false };
            item.SubItems.Add("12 KB");
            item.SubItems.Add("Document", Color.Black, Color.Gold, l.Font);
            l.Items.Add(item);
        });
        using (form)
        {
            using Bitmap bitmap = new(list.Width, list.Height);
            list.DrawToBitmap(bitmap, new Rectangle(0, 0, list.Width, list.Height));
            Rectangle cell = list.Items[0].SubItems[2].Bounds;
            Point origin = list.PointToScreen(Point.Empty);
            Point frame = list.RectangleToScreen(list.ClientRectangle).Location;
            int x = frame.X - origin.X + cell.Right - 6, y = frame.Y - origin.Y + cell.Top + (cell.Height / 2);
            Assert.Equal(Color.Gold.ToArgb(), bitmap.GetPixel(x, y).ToArgb());
            Snapshot(form, "listview-subitem-styles");
        }
    }

    private const int TileMarginForTest = 4;
}
