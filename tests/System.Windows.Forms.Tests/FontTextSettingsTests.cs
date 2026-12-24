// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="Font.Weight"/>, <see cref="Font.LetterSpacing"/> and <see cref="Font.LineHeight"/> in the controls: the
///  autosized controls, the lines of the lists and the text boxes follow them.
/// </summary>
public class FontTextSettingsTests : HeadlessTest
{
    private const float Size = 12f;

    private static Font Plain => new(Control.DefaultFont.FontFamily, Size);

    private static Font Spaced => new(Control.DefaultFont.FontFamily, Size) { LetterSpacing = 3f }; // 4 px at 96 dpi

    private static Font Tall => new(Control.DefaultFont.FontFamily, Size) { LineHeight = 3f }; // 48 px

    public static TheoryData<Type> AutoSizedControls => [typeof(Label), typeof(Button), typeof(CheckBox), typeof(RadioButton), typeof(LinkLabel)];

    private static Size Preferred(Type type, Font font, string text = "Letter spacing")
    {
        using Control control = (Control)Activator.CreateInstance(type)!;
        control.AutoSize = true;
        control.Font = font;
        control.Text = text;
        return control.GetPreferredSize(Drawing.Size.Empty);
    }

    [Theory]
    [MemberData(nameof(AutoSizedControls))]
    public void AutoSize_FollowsLetterSpacingAndLineHeight(Type type)
    {
        Size plain = Preferred(type, Plain);
        Size spaced = Preferred(type, Spaced);
        Size tall = Preferred(type, Tall);

        // 14 characters of 4 px, with or without the space after the last one.
        Assert.InRange(spaced.Width - plain.Width, (13 * 4) - 2, (14 * 4) + 2);
        Assert.Equal(plain.Height, spaced.Height);
        Assert.InRange(tall.Height - plain.Height, 48 - Plain.Height - 2, 48 - Plain.Height + 2);
        Assert.Equal(plain.Width, tall.Width);
    }

    [Fact]
    public void AutoSize_FollowsWeight()
    {
        Size bold = Preferred(typeof(Label), new Font(Plain, FontStyle.Bold));
        Size weight = Preferred(typeof(Label), new Font(Plain.FontFamily, Size) { Weight = 700 });
        Assert.NotEqual(Preferred(typeof(Label), Plain).Width, weight.Width);
        Assert.Equal(bold, weight);
    }

    [Fact]
    public void AutoSizedLabel_GrowsWhenTheFontChanges_AndShowsAllTheText()
    {
        using Form form = new() { ClientSize = new Size(500, 200), BackColor = Color.White };
        Label label = new() { AutoSize = true, Location = new Point(10, 10), Font = Plain, Text = "Letter spacing", BackColor = Color.White, ForeColor = Color.Black };
        form.Controls.Add(label);
        form.Show();
        DoEvents();
        int before = label.Width;

        label.Font = Spaced;
        Assert.True(label.Width > before + 40, $"{before} -> {label.Width}");

        using Bitmap autoSized = Ink(label);
        Size size = label.Size;
        label.AutoSize = false;
        label.Size = size + new Size(100, 0);
        using Bitmap wide = Ink(label);
        Assert.Equal(InkRight(wide), InkRight(autoSized));

        static Bitmap Ink(Control control)
        {
            Bitmap bitmap = new(control.Width, control.Height);
            control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));
            return bitmap;
        }

        static int InkRight(Bitmap bitmap)
        {
            for (int x = bitmap.Width - 1; x >= 0; x--)
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    if (bitmap.GetPixel(x, y).GetBrightness() < 0.6f)
                    {
                        return x;
                    }
                }
            }

            return -1;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrappedText_HasLinesOfTheLineHeight(bool gdi)
    {
        const string text = "one two three\none two three\none two three";
        using Label label = new() { UseCompatibleTextRendering = !gdi, AutoSize = true, Font = Tall, Text = text };
        Assert.InRange(label.GetPreferredSize(Drawing.Size.Empty).Height, 3 * 48, (3 * 48) + 6);
        if (gdi)
        {
            Assert.Equal(3 * 48, TextRenderer.MeasureText(text, Tall).Height);
        }
    }

    [Fact]
    public void MeasureText_LineHeightDoesNotChangeTheMargins()
        => Assert.Equal(TextRenderer.MeasureText("Text", Plain).Width, TextRenderer.MeasureText("Text", Tall).Width);

    [Fact]
    public void ListsAndGrids_HaveLinesOfTheLineHeight()
    {
        using Form form = new() { ClientSize = new Size(400, 300) };
        ListBox tall = new() { Font = Tall, Dock = DockStyle.Right };
        ComboBox combo = new() { Font = Tall, Dock = DockStyle.Bottom };
        form.Controls.AddRange([tall, combo]);
        DataGridView grid = new() { Dock = DockStyle.Fill, Font = Tall, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells };
        grid.Columns.Add("a", "A");
        grid.Rows.Add("text");
        form.Controls.Add(grid);
        form.Show();
        DoEvents();
        Assert.InRange(grid.Rows[0].Height, 48, 60);
        Assert.InRange(tall.ItemHeight, 48, 50);
        Assert.InRange(combo.Height, 48, 60);
    }

    [Fact]
    public void TextBox_FollowsTheFont()
    {
        const string text = "spaced text";
        using Form form = new() { ClientSize = new Size(500, 300) };
        TextBox plain = new() { Font = Plain, Text = text, Width = 400 };
        TextBox spaced = new() { Font = Spaced, Text = text, Width = 400, Top = 40 };
        TextBox tall = new() { Font = Tall, Text = text, Width = 400, Top = 80 };
        TextBox lines = new() { Font = Tall, Multiline = true, Text = "a\r\nb\r\nc", Size = new Size(200, 160), Top = 140 };
        form.Controls.AddRange([plain, spaced, tall, lines]);
        form.Show();
        DoEvents();

        Assert.Equal(48 - Plain.Height, tall.Height - plain.Height, 1f);
        for (int i = 1; i < text.Length; i++)
        {
            Assert.Equal(plain.GetPositionFromCharIndex(i).X + (4 * i), spaced.GetPositionFromCharIndex(i).X, 3f);
            Point p = spaced.GetPositionFromCharIndex(i);
            Assert.Equal(i, spaced.GetCharIndexFromPosition(new Point(p.X + 1, p.Y + 5)));
        }

        Assert.Equal(48, lines.GetPositionFromCharIndex(3).Y - lines.GetPositionFromCharIndex(0).Y);
    }

    [Fact]
    public void RichTextBox_FollowsTheFont_AlsoWhenItChanges()
    {
        using Form form = new() { ClientSize = new Size(500, 300) };
        RichTextBox box = new() { Font = Plain, Text = "abc\ndef\nghi", Dock = DockStyle.Fill };
        form.Controls.Add(box);
        form.Show();
        DoEvents();
        int line = LineHeight();
        int x = box.GetPositionFromCharIndex(2).X;

        box.Font = Tall;
        Assert.InRange(LineHeight(), 48, 49);
        Assert.Equal(x, box.GetPositionFromCharIndex(2).X);

        box.Font = Spaced;
        Assert.Equal(line, LineHeight());
        Assert.Equal(x + 8, box.GetPositionFromCharIndex(2).X, 1f);

        box.Font = Plain;
        Assert.Equal(line, LineHeight());
        Assert.Equal(x, box.GetPositionFromCharIndex(2).X);

        int LineHeight() => box.GetPositionFromCharIndex(4).Y - box.GetPositionFromCharIndex(0).Y;
    }

    [Fact]
    public void ScaledAndSubstitutedFonts_KeepTheSettings()
    {
        using Font font = new("Segoe UI", 10f) { Weight = 600, LetterSpacing = 1f, LineHeight = 1.5f };
        using Font scaled = font.WithSize(20f);
        Assert.Equal((600, 2f, 1.5f), (scaled.Weight, scaled.LetterSpacing, scaled.LineHeight));

        using Control control = new() { Font = font };
        Assert.Equal((600, 1f, 1.5f), (control.Font.Weight, control.Font.LetterSpacing, control.Font.LineHeight));

        using Font unset = Plain.WithSize(20f);
        Assert.Equal(new Font(Plain.FontFamily, 20f), unset);
        Assert.False(NTFonts.HasTextSettings(unset));
    }

    [Fact]
    public void SubstitutedAndScaledFonts_KeepTheFamilyThatWasAskedFor()
    {
        FontConverter converter = new();
        using Label label = new() { Font = new Font("Segoe UI", 12f, FontStyle.Bold) };
        Assert.Equal("Segoe UI, 12pt, style=Bold", converter.ConvertToInvariantString(label.Font));
        Assert.Equal("Segoe UI, 24pt, style=Bold", converter.ConvertToInvariantString(label.Font.WithSize(24f)));
        Assert.Equal("Segoe UI, 9pt", converter.ConvertToInvariantString(Control.DefaultFont));

        // What the font dialog gives.
        using Font set = new(label.Font.FontFamily, 14.25f) { Weight = 600, LetterSpacing = 1f, LineHeight = 1.5f };
        using FontDialog dialog = new() { Font = label.Font };
        using NTFontDialogForm form = new(dialog, set, Color.Black);
        form.Show();
        ((Button)form.AcceptButton!).PerformClick();
        Assert.Equal(set, ControlPaint.FontInPoints(form.NTSelectedFont));
        Assert.Equal("Segoe UI, 12pt, style=Bold", converter.ConvertToInvariantString(ControlPaint.FontInPoints(label.Font)));

        // The same font again is not another one.
        Font font = label.Font;
        using Label other = new() { Font = font };
        Assert.Same(font, other.Font);

        // Selawik itself is a family of its own.
        using Label selawik = new() { Font = new Font("Selawik", 10f) };
        Assert.Equal("Selawik, 10pt", converter.ConvertToInvariantString(selawik.Font));
    }

    /// <summary>The weight, letter spacing and line height of the font dialog: shown, changed, and left to the font itself.</summary>
    [Fact]
    public void TheFontDialog_EditsTheSettings()
    {
        using FontDialog dialog = new();
        using Font set = new("Segoe UI", 10f) { Weight = 600, LetterSpacing = 1f / 3f };
        using NTFontDialogForm form = new(dialog, set, Color.Black);
        form.Show();
        Assert.Equal(("600", SR.NTFontDialog_Default), (form.NTWeightBox.Text, form.NTLineHeightBox.Text));
        static bool IsSet(Font font, string name) => System.ComponentModel.TypeDescriptor.GetProperties(font)[name]!.ShouldSerializeValue(font);
        Font Chosen()
        {
            ((Button)form.AcceptButton!).PerformClick();
            return form.NTSelectedFont!;
        }

        // The number shown is rounded; the font keeps its own.
        Font font = Chosen();
        Assert.Equal((600, 1f / 3f), (font.Weight, font.LetterSpacing));
        Assert.False(IsSet(font, "LineHeight"));

        form.NTSpacingBox.Text = SR.NTFontDialog_Default;
        form.NTLineHeightBox.Text = 1.5f.ToString(Globalization.CultureInfo.CurrentCulture);
        font = Chosen();
        Assert.False(IsSet(font, "LetterSpacing"));
        Assert.Equal((600, 1.5f), (font.Weight, font.LineHeight));

        // A weight wins over the style, so choosing bold leaves the weight to it.
        form.NTStyleList.SelectedIndex = 2;
        font = Chosen();
        Assert.True(font.Bold);
        Assert.False(IsSet(font, "Weight"));
    }

    /// <summary>A control's Segoe UI is drawn with Selawik where it is not installed: the font chosen is still Segoe UI.</summary>
    [Fact]
    public void TheFontDialog_KeepsTheNameThatWasAskedFor()
    {
        using FontDialog dialog = new();
        using Label label = new() { Font = new Font("Segoe UI", 10f) };
        using NTFontDialogForm form = new(dialog, label.Font, Color.Black);
        form.Show();
        form.NTWeightBox.Text = "600";
        ((Button)form.AcceptButton!).PerformClick();
        Assert.Equal("Segoe UI, 10pt", new FontConverter().ConvertToInvariantString(form.NTSelectedFont!)!.Split(", w")[0]);
        Assert.Equal(600, form.NTSelectedFont!.Weight);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1001")]
    [InlineData("450.5")]
    [InlineData("heavy")]
    public void TheFontDialog_RefusesAWeightThatIsNone(string weight)
    {
        using FontDialog dialog = new();
        using NTFontDialogForm form = new(dialog, Plain, Color.Black);
        form.Show();
        form.NTWeightBox.Text = weight;
        Assert.Null(form.NTCurrentFont);
        form.NTWeightBox.Text = "450";
        Assert.Equal(450, form.NTCurrentFont!.Weight);
    }

    [Fact]
    public void PropertyGrid_EditsTheSettings_AndLeavesTheOthersUnset()
    {
        using Form form = new() { ClientSize = new Size(400, 600) };
        Label label = new() { Font = Plain };
        PropertyGrid grid = new() { Dock = DockStyle.Fill, PropertySort = PropertySort.Alphabetical, SelectedObject = label };
        form.Controls.Add(grid);
        form.Show();
        DoEvents();

        GridItem font = Find("Font");
        Assert.True(font.Expandable);
        font.Expanded = true;
        Edit("LineHeight", "2");
        Assert.Equal(2f, label.Font.LineHeight);
        Assert.Equal(Size, label.Font.Size);
        Assert.False(IsSet("Weight"));
        Assert.False(IsSet("LetterSpacing"));

        Edit("Weight", "600");
        Assert.Equal((600, 2f), (label.Font.Weight, label.Font.LineHeight));

        Edit("LineHeight", "");
        Assert.False(IsSet("LineHeight"));
        Assert.Equal(600, label.Font.Weight);

        bool IsSet(string name) => System.ComponentModel.TypeDescriptor.GetProperties(label.Font)[name]!.ShouldSerializeValue(label.Font);

        GridItem Find(string name)
        {
            GridItem root = grid.SelectedGridItem!;
            while (root.Parent is { } parent)
            {
                root = parent;
            }

            return All(root).First(i => i.Label == name && i.GridItemType == GridItemType.Property);
        }

        static IEnumerable<GridItem> All(GridItem item)
            => item.GridItems.Cast<GridItem>().SelectMany(i => (i.Expandable && !i.Expanded) ? [i] : All(i).Prepend(i));

        void Edit(string name, string text)
        {
            Find("Font").Expanded = true;
            grid.SelectedGridItem = Find("Font").GridItems.Cast<GridItem>().First(i => i.Label == name);
            DoEvents();
            Rectangle value = grid.NTGridView.NTGetItemBounds(grid.SelectedGridItem, true);
            Point p = grid.NTGridView.PointToScreen(new Point(value.X + 8, value.Y + (value.Height / 2)));
            WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
            DoEvents();
            Assert.True(grid.NTGridView.NTEditTextBox.Focused);
            WindowOf(form).KeyPress(Keys.Control | Keys.A);
            WindowOf(form).KeyPress(Keys.Delete);
            WindowOf(form).Type(text);
            DoEvents();
            WindowOf(form).KeyPress(Keys.Enter);
            DoEvents();
        }
    }
}
