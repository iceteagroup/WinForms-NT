// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The menu loop (ToolStripManager.ModalMenuFilter) ends with the window it started on. A menu bar whose drop-down
///  was closed with HideDropDown stays in menu mode (as after one Escape); its form closed then left the filter in menu
///  mode with the closed form as its window, and the first menu opened in the next form was closed at once by the
///  activation check (AppFocusChange): the theme gallery showed its File menu open for every other theme only.
/// </summary>
public class MenuModeTests : HeadlessTest
{
    private static (Form Form, ToolStripMenuItem File) Show()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(300, 200) };
        MenuStrip menu = new();
        ToolStripMenuItem file = new("File");
        file.DropDownItems.Add("New");
        menu.Items.Add(file);
        form.Controls.Add(menu);
        form.Show();
        DoEvents();
        return (form, file);
    }

    [Fact]
    public void ClosingTheForm_EndsTheMenuMode_AndTheNextFormsMenuStaysOpen()
    {
        (Form first, ToolStripMenuItem firstFile) = Show();
        firstFile.ShowDropDown();
        DoEvents();
        firstFile.HideDropDown();
        DoEvents();
        Assert.True(ToolStripManager.ModalMenuFilter.InMenuMode);
        first.Close();
        DoEvents();
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);

        (Form second, ToolStripMenuItem secondFile) = Show();
        using (second)
        {
            secondFile.ShowDropDown();
            DoEvents();
            Assert.Same(second, ToolStripManager.ModalMenuFilter.ActiveWindow);

            // The activation is checked every 500 ms while in menu mode.
            Thread.Sleep(600);
            DoEvents();
            Assert.True(secondFile.DropDown.Visible);
            secondFile.HideDropDown();
        }
    }

    [Fact]
    public void DropDownMenu_TooLong_ScrollsWithTheMouseWheel()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual };
        form.Show();
        using ContextMenuStrip menu = new() { MaximumSize = new Size(300, 150) };
        for (int i = 0; i < 20; i++)
        {
            menu.Items.Add($"Item {i}");
        }

        menu.Show(form, Point.Empty);
        DoEvents();
        ToolStripItem first = menu.Items[0];
        ToolStripItem last = menu.Items[19];
        int top = first.Bounds.Top;
        int itemHeight = menu.Items[1].Bounds.Top - top;

        // A notch scrolls as many items as it scrolls lines elsewhere.
        Wheel(-120);
        Assert.Equal(top - (SystemInformation.MouseWheelScrollLines * itemHeight), first.Bounds.Top);
        Assert.True(menu.Visible);

        // Small steps (a touchpad) add up to an item.
        int before = first.Bounds.Top;
        int step = 120 / SystemInformation.MouseWheelScrollLines / 2;
        Wheel(-step);
        Assert.Equal(before, first.Bounds.Top);
        Wheel(-step);
        Assert.Equal(before - itemHeight, first.Bounds.Top);

        // It stops at the last item, and at the first one on the way back.
        for (int i = 0; i < 10; i++)
        {
            Wheel(-120);
        }

        Assert.False(menu.DownScrollButton.Enabled);
        Assert.True(last.Bounds.Bottom <= menu.DisplayRectangle.Bottom);
        for (int i = 0; i < 10; i++)
        {
            Wheel(120);
        }

        Assert.False(menu.UpScrollButton.Enabled);
        Assert.Equal(top, first.Bounds.Top);

        // An application that handles the wheel itself.
        menu.MouseWheel += (_, e) => ((HandledMouseEventArgs)e).Handled = true;
        Wheel(-120);
        Assert.Equal(top, first.Bounds.Top);
        menu.Close();

        void Wheel(int delta)
        {
            Rectangle display = menu.DisplayRectangle;
            WindowOf(menu).Wheel(display.X + 5, display.Y + 5, delta);
            DoEvents();
        }
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(5, 4)]
    public void DropDownMenu_WithHiddenItems_ScrollsToTheLastItemAndBack(int firstHidden, int hiddenCount)
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual };
        form.Show();
        using ContextMenuStrip menu = new() { MaximumSize = new Size(300, 150) };
        for (int i = 0; i < 20; i++)
        {
            // Hidden before the item is added: it never gets bounds.
            menu.Items.Add(new ToolStripMenuItem($"Item {i}") { Available = i <= firstHidden || i > firstHidden + hiddenCount });
        }

        menu.Show(form, Point.Empty);
        DoEvents();
        Rectangle display = menu.DisplayRectangle;
        ToolStripItem first = menu.Items[0];
        ToolStripItem last = menu.Items[19];
        Assert.False(menu.UpScrollButton.Enabled);
        Assert.True(menu.DownScrollButton.Enabled);

        for (int i = 0; i < 20 && menu.DownScrollButton.Enabled; i++)
        {
            int before = first.Bounds.Top;
            menu.ScrollInternal(up: false);
            DoEvents();
            Assert.True(first.Bounds.Top < before, $"Scroll {i} down did not move the items.");
        }

        Assert.False(menu.DownScrollButton.Enabled);
        Assert.True(last.Bounds.Bottom <= display.Bottom, $"{last.Bounds} {display}");

        for (int i = 0; i < 20 && menu.UpScrollButton.Enabled; i++)
        {
            int before = first.Bounds.Top;
            menu.ScrollInternal(up: true);
            DoEvents();
            Assert.True(first.Bounds.Top > before, $"Scroll {i} up did not move the items.");
        }

        Assert.False(menu.UpScrollButton.Enabled);
        Assert.Equal(display.Top, first.Bounds.Top);
        menu.Close();
    }

    /// <summary>
    ///  A menu stays on the screen it is opened on (dotnet/winforms#11289): with most of it beyond the right side, it
    ///  opened on the next screen.
    /// </summary>
    [Theory]
    [InlineData(1000)]
    [InlineData(1150)]
    [InlineData(1200)]
    [InlineData(1270)]
    public void ContextMenu_NearTheNextScreen_StaysOnItsScreen(int x)
    {
        WithTwoScreens(form =>
        {
            using ContextMenuStrip menu = CreateMenuWithSubmenu();
            ToolStripMenuItem first = (ToolStripMenuItem)menu.Items[0];
            Action[] show =
            [
                () => menu.Show(form, new Point(x, 100)),
                () => menu.Show(new Point(x, 100)),
                () => menu.Show(x, 100),
                () => menu.Show(form, new Point(x, 100), ToolStripDropDownDirection.BelowRight),
                () => menu.Show(new Point(x, 100), ToolStripDropDownDirection.BelowRight),
            ];
            foreach (Action action in show)
            {
                action();
                DoEvents();
                Assert.True(menu.Bounds.Right <= 1280, $"menu {menu.Bounds}");
                Assert.True(menu.Bounds.Left >= x - menu.Width, $"menu {menu.Bounds}");
                first.ShowDropDown();
                DoEvents();
                Rectangle submenu = first.DropDown.Bounds;
                Assert.True(submenu.Right <= 1280, $"submenu {submenu} of {menu.Bounds}");
                Assert.True(Rectangle.Intersect(submenu, menu.Bounds).Width <= 8, $"submenu {submenu} covers {menu.Bounds}");
                menu.Close();
                DoEvents();
            }
        });
    }

    /// <summary>
    ///  The other sides: a menu to the left of a point at the right side of the screen, a menu at the left side of the
    ///  second screen, and a menu of a control that ends where the next screen begins.
    /// </summary>
    [Fact]
    public void ContextMenu_AtTheSidesOfTheScreens_StaysWithItsPoint()
    {
        WithTwoScreens(form =>
        {
            using ContextMenuStrip menu = CreateMenuWithSubmenu();
            Button button = new() { Bounds = new Rectangle(1180, 0, 100, 23) };
            form.Controls.Add(button);

            menu.Show(new Point(1280, 100), ToolStripDropDownDirection.BelowLeft);
            Assert.Equal(1280, menu.Right);
            menu.Close();
            menu.Show(button, new Point(100, 23), ToolStripDropDownDirection.BelowLeft);
            Assert.Equal(1280, menu.Right);
            menu.Close();
            menu.Show(new Point(1280, 100));
            Assert.Equal(1280, menu.Left);
            menu.Close();

            // The form is on the second screen; the point of the menu is a little outside of it.
            form.Bounds = new Rectangle(1300, 0, 600, 700);
            menu.Show(form, new Point(-40, 100));
            Assert.Equal(1280, menu.Left);
            menu.Close();
        });
    }

    private static ContextMenuStrip CreateMenuWithSubmenu()
    {
        ContextMenuStrip menu = new();
        for (int i = 0; i < 5; i++)
        {
            menu.Items.Add($"Item number {i}");
        }

        ((ToolStripMenuItem)menu.Items[0]).DropDownItems.Add("An item of the submenu");
        return menu;
    }

    private void WithTwoScreens(Action<Form> test)
    {
        var screens = Platform.Screens;
        try
        {
            Platform.Screens =
            [
                new PlatformScreen("LEFT", new Rectangle(0, 0, 1280, 800), new Rectangle(0, 0, 1280, 760), true),
                new PlatformScreen("RIGHT", new Rectangle(1280, 0, 1280, 800), new Rectangle(1280, 0, 1280, 760), false),
            ];
            using Form form = new() { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None, Bounds = new Rectangle(0, 0, 1280, 760) };
            form.Show();
            test(form);
        }
        finally
        {
            Platform.Screens = screens;
        }
    }
}
