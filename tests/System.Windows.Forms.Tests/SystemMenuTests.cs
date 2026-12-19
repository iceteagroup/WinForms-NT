// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class SystemMenuTests : HeadlessTest
{
    private static Form CreateForm(FormBorderStyle style = FormBorderStyle.Sizable)
    {
        Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(100, 100, 400, 300),
            FormBorderStyle = style,
            Text = "Window",
        };
        form.Controls.Add(new TextBox { Location = new Point(10, 10) });
        return form;
    }

    private static string[] Texts(ToolStripDropDownMenu menu)
        => [.. menu.Items.Cast<ToolStripItem>().Select(i => i is ToolStripSeparator ? "-" : $"{i.Text}{(i.Enabled ? "" : " (disabled)")}")];

    [Fact]
    public void AltSpace_OpensSystemMenu_WithStatePerWindowState()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        using Form form = CreateForm();
        form.Show();
        DoEvents();

        WindowOf(form).KeyPress(Keys.Alt | Keys.Space, " ");
        DoEvents();
        ToolStripDropDownMenu menu = Assert.IsType<ToolStripDropDownMenu>(NTSystemMenu.OpenMenu);
        Assert.True(menu.Visible);
        Assert.Equal(["&Restore (disabled)", "&Move", "&Size", "Mi&nimize", "Ma&ximize", "-", "&Close"], Texts(menu));
        Assert.Equal("Alt+F4", ((ToolStripMenuItem)menu.Items[6]).ShortcutKeyDisplayString);
        Assert.True(menu.Items[6].Font.Bold);

        // Below the left end of the caption.
        Point expected = NTSystemMenu.GetDefaultMenuLocation(form);
        Assert.Equal(expected.X, menu.Bounds.X);
        Assert.Equal(expected.Y, menu.Bounds.Y);

        // Escape closes it; maximized: Restore enabled, Move/Size/Maximize disabled.
        WindowOf(menu).KeyPress(Keys.Escape);
        DoEvents();
        Assert.Null(NTSystemMenu.OpenMenu);
        form.WindowState = FormWindowState.Maximized;
        DoEvents();
        Assert.True(NTSystemMenu.Show(form));
        DoEvents();
        Assert.Equal(["&Restore", "&Move (disabled)", "&Size (disabled)", "Mi&nimize", "Ma&ximize (disabled)", "-", "&Close"], Texts(NTSystemMenu.OpenMenu!));

        // Restore from the menu.
        NTSystemMenu.OpenMenu!.Items[0].PerformClick();
        DoEvents();
        Assert.Equal(FormWindowState.Normal, form.WindowState);
        Assert.Null(NTSystemMenu.OpenMenu);
    }

    [Fact]
    public void SystemMenu_FollowsBorderStyleAndBoxes()
    {
        using Form dialog = CreateForm(FormBorderStyle.FixedDialog);
        dialog.MinimizeBox = false;
        dialog.MaximizeBox = false;
        dialog.Show();
        DoEvents();
        using (ToolStripDropDownMenu menu = NTSystemMenu.CreateMenu(dialog))
        {
            Assert.Equal(["&Move", "-", "&Close"], Texts(menu));
        }

        dialog.MaximizeBox = true;
        using (ToolStripDropDownMenu menu = NTSystemMenu.CreateMenu(dialog))
        {
            // A fixed border cannot be sized; Minimize is present but disabled without a minimize box.
            Assert.Equal(["&Restore (disabled)", "&Move", "&Size (disabled)", "Mi&nimize (disabled)", "Ma&ximize", "-", "&Close"], Texts(menu));
        }

        // No control box: no system menu (Alt+F4 still closes).
        dialog.ControlBox = false;
        Assert.False(NTSystemMenu.Show(dialog));
    }

    [Fact]
    public void IconClick_OpensSystemMenu_DoubleClickCloses_RightClickOnCaption()
    {
        using Form form = CreateForm();
        form.Show();
        DoEvents();
        Rectangle icon = NTFormChrome.GetIconRectangle(form);
        Assert.False(icon.IsEmpty);

        WindowOf(form).Click(icon.X + 4, icon.Y + 4);
        DoEvents();
        Assert.NotNull(NTSystemMenu.OpenMenu);
        NTSystemMenu.OpenMenu!.Close();
        DoEvents();

        Rectangle caption = NTFormChrome.GetCaptionRectangle(form);
        WindowOf(form).Click(caption.X + 150, caption.Y + 10, MouseButtons.Right);
        DoEvents();
        ToolStripDropDownMenu menu = Assert.IsType<ToolStripDropDownMenu>(NTSystemMenu.OpenMenu);
        Assert.Equal(form.Left + caption.X + 150, menu.Bounds.X);
        menu.Close();
        DoEvents();

        CloseReason reason = CloseReason.None;
        form.FormClosing += (_, e) => reason = e.CloseReason;
        WindowOf(form).MouseDown(icon.X + 4, icon.Y + 4, MouseButtons.Left, 2);
        DoEvents();
        Assert.Equal(CloseReason.UserClosing, reason);
        Assert.True(form.IsDisposed);
    }

    [Fact]
    public void AltF4_ClosesTheForm_UnlessHandled()
    {
        using Form form = CreateForm();
        form.ControlBox = false;
        form.KeyPreview = true;
        bool handle = true;
        form.KeyDown += (_, e) => e.Handled = handle && e.KeyCode == Keys.F4;
        form.Show();
        DoEvents();

        WindowOf(form).KeyPress(Keys.Alt | Keys.F4);
        DoEvents();
        Assert.False(form.IsDisposed);

        handle = false;
        CloseReason reason = CloseReason.None;
        form.FormClosing += (_, e) => reason = e.CloseReason;
        WindowOf(form).KeyPress(Keys.Alt | Keys.F4);
        DoEvents();
        Assert.Equal(CloseReason.UserClosing, reason);
        Assert.True(form.IsDisposed);
    }

    [Fact]
    public void KeyboardMove_ArrowsMove_EnterKeeps_EscapeRestores()
    {
        using Form form = CreateForm();
        form.Show();
        DoEvents();

        NTSystemMenu.Execute(form, NTSystemMenu.SC_MOVE);
        Assert.NotNull(NTSystemMenu.Tracking);
        WindowOf(form).KeyPress(Keys.Right);
        WindowOf(form).KeyPress(Keys.Right);
        WindowOf(form).KeyPress(Keys.Down);
        Assert.Equal(new Point(116, 108), form.Location);
        WindowOf(form).KeyPress(Keys.Enter);
        Assert.Null(NTSystemMenu.Tracking);
        Assert.Equal(new Point(116, 108), form.Location);

        // The keys of the loop do not reach the controls.
        NTSystemMenu.Execute(form, NTSystemMenu.SC_MOVE);
        WindowOf(form).KeyPress(Keys.A, "a");
        WindowOf(form).KeyPress(Keys.Left);
        Assert.Equal(new Point(108, 108), form.Location);
        WindowOf(form).KeyPress(Keys.Escape);
        Assert.Equal(new Point(116, 108), form.Location);
        Assert.Equal(string.Empty, form.Controls[0].Text);
        Assert.False(form.IsDisposed);
    }

    [Fact]
    public void KeyboardSize_FirstArrowSelectsBorder_ThenMovesIt_RespectingMinimumSize()
    {
        using Form form = CreateForm();
        form.MinimumSize = new Size(380, 200);
        form.Show();
        DoEvents();

        NTSystemMenu.Execute(form, NTSystemMenu.SC_SIZE);
        WindowOf(form).KeyPress(Keys.Left);
        Assert.Equal(new Rectangle(100, 100, 400, 300), form.Bounds);
        WindowOf(form).KeyPress(Keys.Left);
        Assert.Equal(new Rectangle(92, 100, 408, 300), form.Bounds);

        // Up adds the top border (the top-left corner), then moves it.
        WindowOf(form).KeyPress(Keys.Up);
        WindowOf(form).KeyPress(Keys.Down);
        Assert.Equal(new Rectangle(92, 108, 408, 292), form.Bounds);

        // The minimum size stops the left border.
        for (int i = 0; i < 5; i++)
        {
            WindowOf(form).KeyPress(Keys.Right);
        }

        Assert.Equal(380, form.Width);
        Assert.Equal(500, form.Right);
        WindowOf(form).KeyPress(Keys.Escape);
        Assert.Equal(new Rectangle(100, 100, 400, 300), form.Bounds);
    }

    [Fact]
    public void MdiChild_KeyboardMoveAndSize_AndAltMinus()
    {
        using Form parent = CreateForm();
        parent.IsMdiContainer = true;
        Form child = new() { MdiParent = parent, Text = "Doc", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(10, 10, 200, 150) };
        parent.Show();
        child.Show();
        DoEvents();

        Assert.True(NTSystemMenu.IsEnabled(child, NTSystemMenu.SC_MOVE));
        Assert.True(NTSystemMenu.IsEnabled(child, NTSystemMenu.SC_SIZE));
        NTSystemMenu.Execute(child, NTSystemMenu.SC_MOVE);
        WindowOf(parent).KeyPress(Keys.Down);
        WindowOf(parent).KeyPress(Keys.Enter);
        Assert.Equal(new Point(10, 18), child.Location);

        NTSystemMenu.Execute(child, NTSystemMenu.SC_SIZE);
        WindowOf(parent).KeyPress(Keys.Right);
        WindowOf(parent).KeyPress(Keys.Right);
        WindowOf(parent).KeyPress(Keys.Enter);
        Assert.Equal(208, child.Width);

        // Alt+- opens the system menu of the active child (Close with Ctrl+F4, Next).
        WindowOf(parent).KeyPress(Keys.Alt | Keys.OemMinus);
        DoEvents();
        ToolStripDropDownMenu menu = Assert.IsType<ToolStripDropDownMenu>(NTSystemMenu.OpenMenu);
        Assert.Equal(["&Restore (disabled)", "&Move", "&Size", "Mi&nimize", "Ma&ximize", "-", "&Close", "-", "Nex&t"], Texts(menu));
        Assert.Equal("Ctrl+F4", ((ToolStripMenuItem)menu.Items[6]).ShortcutKeyDisplayString);

        // Move from the menu starts the loop.
        menu.Items[1].PerformClick();
        DoEvents();
        Assert.Same(child, NTSystemMenu.Tracking?.Form);
        WindowOf(parent).KeyPress(Keys.Escape);
        Assert.Null(NTSystemMenu.Tracking);
    }
}
