// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The highlighted item of list-like popups (menus, the drop-downs of the rich text toolbar, combo box drop-downs, list
///  boxes): its text must stay readable on its highlight. The rich text toolbar's block drop-down used to draw the
///  highlighted item with white text and no highlight (the base <see cref="ToolStripRenderer"/> paints no menu item
///  background); the windows11 themes now draw the Windows 11 menus (<see cref="NTFluentMenu"/>): a subtle rounded
///  highlight, dark text, the accent pill on the chosen item of a combo box drop-down.
/// </summary>
public class ListHighlightTests : HeadlessTest
{
    public static TheoryData<string> Themes => new() { "windows11-light", "windows11-dark", "classic", "macos-light", "react-dark" };

    private sealed class Scene : IDisposable
    {
        internal required Form Form { get; init; }
        internal required RichTextBox Box { get; init; }
        internal required ComboBox Combo { get; init; }
        internal required ToolStripMenuItem File { get; init; }
        internal required ListBox List { get; init; }

        public void Dispose() => Form.Dispose();
    }

    private static Scene Create(string theme)
    {
        Application.SetTheme(theme);
        Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(500, 300) };
        RichTextBox box = new() { Location = new Point(10, 30), Size = new Size(480, 180), ShowToolbar = true };
        ComboBox combo = new() { Location = new Point(10, 220), Width = 150, DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["Apple", "Banana", "Cherry", "Grape"]);
        MenuStrip menu = new();
        ToolStripMenuItem file = new("File");
        file.DropDownItems.Add("Open");
        file.DropDownItems.Add("Save");
        file.DropDownItems.Add("Exit");
        menu.Items.Add(file);
        ListBox list = new() { Location = new Point(200, 220), Size = new Size(120, 70) };
        list.Items.AddRange(["One", "Two", "Three"]);
        form.Controls.AddRange([box, combo, list, menu]);
        form.MainMenuStrip = menu;
        form.Show();
        DoEvents();
        return new Scene { Form = form, Box = box, Combo = combo, File = file, List = list };
    }

    private static double Luminance(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;

    /// <summary>The most frequent color of the area (the background) and the largest luminance difference to it (the text).</summary>
    private static (Color Back, double Contrast) Measure(Bitmap surface, Rectangle area)
    {
        area.Intersect(new Rectangle(Point.Empty, surface.Size));
        Dictionary<int, int> counts = [];
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                int argb = surface.GetPixel(x, y).ToArgb();
                counts[argb] = counts.GetValueOrDefault(argb) + 1;
            }
        }

        Color back = Color.FromArgb(counts.MaxBy(p => p.Value).Key);
        double contrast = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                contrast = Math.Max(contrast, Math.Abs(Luminance(surface.GetPixel(x, y)) - Luminance(back)));
            }
        }

        return (back, contrast);
    }

    /// <summary>The highlighted item is readable and stands out from the others.</summary>
    private static void AssertHighlighted(Bitmap surface, Rectangle hot, Rectangle other, string what)
    {
        (Color hotBack, double hotContrast) = Measure(surface, hot);
        (Color otherBack, double otherContrast) = Measure(surface, other);
        Assert.True(hotContrast >= 0.6 * otherContrast && hotContrast > 90, $"{what}: the highlighted item's text is not readable (contrast {hotContrast:F0}, other items {otherContrast:F0}, background {hotBack})");
        Assert.True(hotBack.ToArgb() != otherBack.ToArgb(), $"{what}: the highlighted item has no highlight ({hotBack})");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void RichTextToolbarDropDown_HighlightedItem_IsReadable(string theme)
    {
        using Scene scene = Create(theme);
        ToolStripDropDownButton block = (ToolStripDropDownButton)scene.Box.NTToolbar!.ItemOf("BlockFormat")!;
        block.ShowDropDown();
        DoEvents();
        block.DropDownItems[1].Select();
        DoEvents();
        Bitmap surface = Snapshot(block.DropDown, $"ListHighlight_Block_{theme}");
        AssertHighlighted(surface, block.DropDownItems[1].Bounds, block.DropDownItems[2].Bounds, "block drop-down");
        block.HideDropDown();
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void MenuDropDown_HighlightedItem_IsReadable(string theme)
    {
        using Scene scene = Create(theme);
        scene.File.ShowDropDown();
        DoEvents();
        scene.File.DropDownItems[1].Select();
        DoEvents();
        Bitmap surface = Snapshot(scene.File.DropDown, $"ListHighlight_Menu_{theme}");
        AssertHighlighted(surface, scene.File.DropDownItems[1].Bounds, scene.File.DropDownItems[2].Bounds, "menu");
        scene.File.HideDropDown();
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void ComboDropDown_HotItem_IsReadable(string theme)
    {
        using Scene scene = Create(theme);
        ComboBox combo = scene.Combo;
        combo.SelectedIndex = 0;
        combo.DroppedDown = true;
        DoEvents();
        Rectangle hot = combo.NTList.GetItemRectangle(2);
        WindowOf(combo.NTDropDownPopup!).MouseMove(hot.X + 10, hot.Y + 5);
        DoEvents();
        Bitmap surface = Snapshot(combo.NTDropDownPopup!, $"ListHighlight_Combo_{theme}");

        // The list is inside the 1 pixel border of the popup.
        hot.Offset(1, 1);
        Rectangle other = combo.NTList.GetItemRectangle(3);
        other.Offset(1, 1);
        AssertHighlighted(surface, hot, other, "combo box drop-down");
        if (NTFluentMenu.IsEnabled)
        {
            // Windows 11: the chosen item (Apple) shows the accent pill at its start; the hot item none.
            Rectangle chosen = combo.NTList.GetItemRectangle(0);
            chosen.Offset(1, 1);
            Color pill = NTFluentMenu.Pill;
            bool HasPill(Rectangle r) => Enumerable.Range(r.X, 8).Any(x => surface.GetPixel(x, r.Y + r.Height / 2).ToArgb() == pill.ToArgb());
            Assert.True(HasPill(chosen), "no accent pill on the chosen item");
            Assert.False(HasPill(hot), "accent pill on the hot item");
        }

        combo.DroppedDown = false;
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void ListBox_SelectedItem_IsReadable(string theme)
    {
        using Scene scene = Create(theme);
        scene.List.SelectedIndex = 1;
        DoEvents();
        Bitmap surface = Snapshot(scene.Form, $"ListHighlight_ListBox_{theme}");
        float scale = WindowOf(scene.Form).Scale;
        Rectangle Item(int index)
        {
            Rectangle r = scene.List.GetItemRectangle(index);
            Point p = scene.Form.PointToClient(scene.List.PointToScreen(r.Location));
            Padding nc = scene.Form.NTNonClientPadding;
            return new Rectangle((int)((p.X + nc.Left) * scale), (int)((p.Y + nc.Top) * scale), (int)(r.Width * scale), (int)(r.Height * scale));
        }

        AssertHighlighted(surface, Item(1), Item(2), "list box");
    }
}
