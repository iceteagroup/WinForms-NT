// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

/// <summary>The edit menu of text boxes and combo boxes without a ContextMenuStrip (the native EDIT control's menu).</summary>
public class EditContextMenuTests : HeadlessTest
{
    private static Form CreateForm(Control control)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(320, 240),
        };

        control.Location = new Point(10, 10);
        control.Width = 200;
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    private static void RightClick(Form form, Control control, int x = 20)
    {
        Point p = form.PointToClient(control.PointToScreen(new Point(x, control.Height / 2)));
        WindowOf(form).Click(p.X, p.Y, MouseButtons.Right);
        DoEvents();
    }

    private static string[] Texts(ContextMenuStrip menu)
        => [.. menu.Items.Cast<ToolStripItem>().Select(i => i is ToolStripSeparator ? "-" : i.Text!)];

    private static bool[] Enabled(ContextMenuStrip menu)
        => [.. menu.Items.Cast<ToolStripItem>().Where(i => i is not ToolStripSeparator).Select(i => i.Enabled)];

    private static void Save(Form form, ContextMenuStrip menu, string name)
    {
        Rectangle area = Rectangle.Union(form.Bounds, menu.Bounds);
        using Bitmap bitmap = new(area.Width, area.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Magenta);
            g.DrawImageUnscaled(WindowOf(form).Surface!, form.Left - area.Left, form.Top - area.Top);
            g.DrawImageUnscaled(WindowOf(menu).Surface!, menu.Left - area.Left, menu.Top - area.Top);
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    [Fact]
    public void TextBox_RightClick_ShowsTheEditMenu_AndItsItemsEdit()
    {
        TextBox box = new() { Text = "Hello world" };
        using Form form = CreateForm(box);
        box.Focus();
        box.Select(0, 5);
        Clipboard.SetText("Hi");

        RightClick(form, box);
        ContextMenuStrip menu = Assert.IsType<NTEditContextMenu>(box.NTEditMenu);
        Assert.True(menu.Visible);
        Assert.Same(box, menu.SourceControl);
        Assert.Equal(["&Undo", "-", "Cu&t", "&Copy", "&Paste", "&Delete", "-", "Select &All"], Texts(menu));
        Assert.Equal(["Ctrl+Z", "Ctrl+X", "Ctrl+C", "Ctrl+V", "Del", "Ctrl+A"], menu.Items.OfType<ToolStripMenuItem>().Select(i => i.ShortcutKeyDisplayString));

        // Nothing to undo; a selection to cut, copy and delete; text on the clipboard; not all selected.
        Assert.Equal([false, true, true, true, true, true], Enabled(menu));
        Save(form, menu, "EditContextMenu_TextBox");

        menu.Items["Cut"]!.PerformClick();
        DoEvents();
        Assert.Equal(" world", box.Text);
        Assert.Equal("Hello", Clipboard.GetText());

        RightClick(form, box);
        Assert.True(menu.Items["Undo"]!.Enabled);
        menu.Items["Undo"]!.PerformClick();
        DoEvents();
        Assert.Equal("Hello world", box.Text);

        RightClick(form, box);
        menu.Items["SelectAll"]!.PerformClick();
        DoEvents();
        Assert.Equal(box.TextLength, box.SelectionLength);

        RightClick(form, box);
        Assert.False(menu.Items["SelectAll"]!.Enabled);
        menu.Items["Paste"]!.PerformClick();
        DoEvents();
        Assert.Equal("Hello", box.Text);

        box.Select(1, 2);
        RightClick(form, box);
        menu.Items["Delete"]!.PerformClick();
        DoEvents();
        Assert.Equal("Hlo", box.Text);
    }

    [Fact]
    public void TextBox_ReadOnlyAndPassword_DisableTheItemsWindowsDisables()
    {
        TextBox box = new() { Text = "secret", ReadOnly = true };
        using Form form = CreateForm(box);
        box.Focus();
        box.Select(0, 3);
        Clipboard.SetText("x");

        RightClick(form, box);
        ContextMenuStrip menu = box.NTEditMenu!;

        // Undo, Cut, Copy, Paste, Delete, Select All.
        Assert.Equal([false, false, true, false, false, true], Enabled(menu));
        menu.Close();

        box.ReadOnly = false;
        box.UseSystemPasswordChar = true;
        box.Select(0, 3);
        RightClick(form, box);
        Assert.Equal([false, false, false, true, true, true], Enabled(menu));
        menu.Close();
    }

    [Fact]
    public void TextBox_OwnContextMenuStrip_OrNoShortcuts_NoEditMenu()
    {
        TextBox box = new() { Text = "abc" };
        using ContextMenuStrip own = new();
        own.Items.Add("Mine");
        using Form form = CreateForm(box);

        box.ContextMenuStrip = own;
        RightClick(form, box);
        Assert.True(own.Visible);
        Assert.Null(box.NTEditMenu);
        own.Close();

        // A parent's menu is not shown either: the EDIT control does not pass WM_CONTEXTMENU on.
        box.ContextMenuStrip = null;
        box.ShortcutsEnabled = false;
        using ContextMenuStrip parentMenu = new();
        parentMenu.Items.Add("Parent");
        form.ContextMenuStrip = parentMenu;
        RightClick(form, box);
        Assert.Null(box.NTEditMenu);
        Assert.False(parentMenu.Visible);
    }

    [Fact]
    public void TextBox_ShiftF10_ShowsTheEditMenu()
    {
        TextBox box = new() { Text = "abc" };
        using Form form = CreateForm(box);
        box.Focus();
        DoEvents();

        WindowOf(form).KeyPress(Keys.F10 | Keys.Shift);
        DoEvents();
        Assert.True(box.NTEditMenu?.Visible);
        box.NTEditMenu!.Close();
    }

    [Fact]
    public void RichTextBox_ShowsTheEditMenu()
    {
        RichTextBox box = new() { Text = "abc def", Height = 60 };
        using Form form = CreateForm(box);
        box.Focus();
        box.Select(0, 3);
        RightClick(form, box);
        ContextMenuStrip menu = Assert.IsType<NTEditContextMenu>(box.NTEditMenu);
        Assert.True(menu.Visible);
        menu.Items["Delete"]!.PerformClick();
        DoEvents();
        Assert.Equal(" def", box.Text);
    }

    [Fact]
    public void ComboBox_RightClickInTheEditField_ShowsTheEditMenu()
    {
        ComboBox combo = new() { DropDownStyle = ComboBoxStyle.DropDown };
        combo.Items.AddRange(["One", "Two"]);
        using Form form = CreateForm(combo);
        combo.Text = "Two words";
        combo.Focus();
        combo.SelectAll();
        DoEvents();

        RightClick(form, combo);
        ContextMenuStrip menu = Assert.IsType<NTEditContextMenu>(combo.NTEditMenu);
        Assert.True(menu.Visible);
        Assert.Same(combo, menu.SourceControl);
        Assert.False(combo.DroppedDown);
        menu.Items["Copy"]!.PerformClick();
        DoEvents();
        Assert.Equal("Two words", Clipboard.GetText());

        RightClick(form, combo);
        menu.Items["Delete"]!.PerformClick();
        DoEvents();
        Assert.Equal(string.Empty, combo.Text);

        ComboBox list = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        list.Items.Add("One");
        form.Controls.Add(list);
        list.Location = new Point(10, 60);
        DoEvents();
        RightClick(form, list);
        Assert.Null(list.NTEditMenu);
    }
}
