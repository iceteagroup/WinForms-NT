// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Free positioning of the items (LVS_ICON / LVS_SMALLICON without LVS_AUTOARRANGE).</summary>
public class ListViewPositionTests : HeadlessTest
{
    private static (Form Form, ListView List) Create(View view, bool autoArrange, int count = 6)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(460, 340),
        };

        ListView list = new() { Location = new Point(10, 10), Size = new Size(440, 320), View = view, AutoArrange = autoArrange };
        for (int i = 0; i < count; i++)
        {
            list.Items.Add($"Item {i}");
        }

        form.Controls.Add(list);
        form.Show();
        list.Focus();
        DoEvents();
        return (form, list);
    }

    private static Point S(ListView list, Point client)
    {
        Point origin = list.NTClientOriginOnSurface;
        return new Point(origin.X + client.X, origin.Y + client.Y);
    }

    private static Point Center(Rectangle r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    [Fact]
    public void AutoArrangeOff_ItemsStartArranged_AndKeepTheirPositionsWhenResized()
    {
        (Form form, ListView list) = Create(View.LargeIcon, autoArrange: false);
        using (form)
        {
            Point first = list.Items[0].Position;
            Point fifth = list.Items[4].Position;
            using (Form arranged = Create(View.LargeIcon, autoArrange: true).Form)
            {
                ListView other = (ListView)arranged.Controls[0];
                Assert.Equal(other.Items[0].Position, first);
                Assert.Equal(other.Items[4].Position, fifth);
            }

            Assert.True(fifth.X > first.X);

            // Narrower: an arranged list moves the fifth item to another row, a free one does not.
            list.Width = 160;
            DoEvents();
            Assert.Equal(fifth, list.Items[4].Position);
        }
    }

    [Fact]
    public void Position_SetByCode_MovesTheItem_HitTestAndPaintFollow()
    {
        (Form form, ListView list) = Create(View.LargeIcon, autoArrange: false);
        using (form)
        {
            Point slot = list.Items[2].Position;
            list.Items[2].Position = new Point(250, 180);
            DoEvents();
            Assert.Equal(new Point(250, 180), list.Items[2].Position);
            Assert.Equal(new Point(250, 180), list.GetItemRect(2).Location);
            Point icon = Center(list.GetItemRect(2, ItemBoundsPortion.Icon));
            Assert.Same(list.Items[2], list.GetItemAt(icon.X, icon.Y));

            // A new item takes the first free cell: the one item 2 left.
            ListViewItem added = list.Items.Add("New");
            DoEvents();
            Assert.Equal(slot.Y, added.Position.Y);
            Assert.InRange(added.Position.X, slot.X - 10, slot.X + 10);

            // Far away: the content grows and scrolls.
            list.Items[0].Position = new Point(900, 20);
            DoEvents();
            list.EnsureVisible(0);
            DoEvents();
            Rectangle r = list.GetItemRect(0);
            Assert.True(r.Right <= list.ClientSize.Width && r.Left >= 0, r.ToString());
        }
    }

    [Fact]
    public void AutoArrangeOn_PositionIsIgnored_ArrangeIconsRearranges()
    {
        (Form form, ListView list) = Create(View.SmallIcon, autoArrange: true);
        using (form)
        {
            Point before = list.Items[1].Position;
            list.Items[1].Position = new Point(200, 200);
            DoEvents();
            Assert.Equal(before, list.Items[1].Position);

            list.AutoArrange = false;
            DoEvents();
            Assert.Equal(before, list.Items[1].Position);
            list.Items[1].Position = new Point(200, 200);
            DoEvents();
            Assert.Equal(new Point(200, 200), list.Items[1].Position);

            list.ArrangeIcons();
            DoEvents();
            Assert.Equal(before, list.Items[1].Position);
        }
    }

    [Fact]
    public void UserDrag_MovesSelectedItems_EscapeCancels_ItemDragHandlerTakesOver()
    {
        (Form form, ListView list) = Create(View.LargeIcon, autoArrange: false);
        using (form)
        {
            HeadlessWindow window = WindowOf(form);
            Point start = list.Items[0].Position;
            Point icon = S(list, Center(list.GetItemRect(0, ItemBoundsPortion.Icon)));
            window.MouseDown(icon.X, icon.Y);
            window.MouseMove(icon.X + 20, icon.Y + 10);
            window.MouseMove(icon.X + 120, icon.Y + 150);
            Assert.True(list.NTIsMovingItemsForTest);
            window.MouseUp(icon.X + 120, icon.Y + 150);
            DoEvents();
            Assert.False(list.NTIsMovingItemsForTest);
            Assert.Equal(new Point(start.X + 120, start.Y + 150), list.Items[0].Position);

            // Escape puts them back.
            Point moved = list.Items[0].Position;
            icon = S(list, Center(list.GetItemRect(0, ItemBoundsPortion.Icon)));
            window.MouseDown(icon.X, icon.Y);
            window.MouseMove(icon.X + 40, icon.Y);
            window.KeyPress(Keys.Escape);
            window.MouseUp(icon.X + 40, icon.Y);
            DoEvents();
            Assert.Equal(moved, list.Items[0].Position);

            // With an ItemDrag handler the application drags.
            int drags = 0;
            list.ItemDrag += (_, _) => drags++;
            window.MouseDown(icon.X, icon.Y);
            window.MouseMove(icon.X + 40, icon.Y);
            window.MouseUp(icon.X + 40, icon.Y);
            DoEvents();
            Assert.Equal(1, drags);
            Assert.Equal(moved, list.Items[0].Position);
        }
    }

    [Fact]
    public void Arrows_MoveToTheNearestItemInTheDirection()
    {
        (Form form, ListView list) = Create(View.LargeIcon, autoArrange: false, count: 3);
        using (form)
        {
            list.Items[0].Position = new Point(10, 10);
            list.Items[1].Position = new Point(10, 200);
            list.Items[2].Position = new Point(250, 30);
            DoEvents();
            list.Items[0].Focused = true;
            list.Items[0].Selected = true;

            WindowOf(form).KeyPress(Keys.Right);
            DoEvents();
            Assert.True(list.Items[2].Focused);
            WindowOf(form).KeyPress(Keys.Left);
            WindowOf(form).KeyPress(Keys.Down);
            DoEvents();
            Assert.True(list.Items[1].Focused);
            Snapshot(form, "ListView_FreePositions");
        }
    }
}
