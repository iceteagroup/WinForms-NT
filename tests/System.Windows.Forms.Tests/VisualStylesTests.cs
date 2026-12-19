// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Tests;

public class VisualStylesTests : HeadlessTest
{
    private static readonly Font s_font = new("Segoe UI", 9f);

    private static int CountChangedPixels(Bitmap bitmap, Rectangle area, Color background)
    {
        int count = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                if (bitmap.GetPixel(x, y).ToArgb() != background.ToArgb())
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Draws every renderer and a selection of elements, row by row.</summary>
    private static Bitmap DrawGallery(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        Bitmap bitmap = new(560, 460, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(NTTheme.Get(KnownColor.Control));
        DrawRenderers(g);
        return bitmap;
    }

    /// <summary>Draws every renderer and a selection of elements with the current theme (560 x 460).</summary>
    internal static void DrawRenderers(Graphics g)
    {
        // Row 1: push buttons.
        int x = 8;
        foreach (PushButtonState state in Enum.GetValues<PushButtonState>())
        {
            ButtonRenderer.DrawButton(g, new Rectangle(x, 8, 80, 23), state.ToString(), s_font, focused: state == PushButtonState.Default, state);
            x += 88;
        }

        // Row 2: check boxes and radio buttons.
        x = 8;
        foreach (CheckBoxState state in Enum.GetValues<CheckBoxState>())
        {
            CheckBoxRenderer.DrawCheckBox(g, new Point(x, 42), state);
            x += 20;
        }

        x = 8;
        foreach (RadioButtonState state in Enum.GetValues<RadioButtonState>())
        {
            RadioButtonRenderer.DrawRadioButton(g, new Point(x, 62), state);
            x += 20;
        }

        CheckBoxRenderer.DrawCheckBox(g, new Point(260, 42), new Rectangle(276, 40, 100, 16), "Check box", s_font, focused: true, CheckBoxState.CheckedNormal);
        RadioButtonRenderer.DrawRadioButton(g, new Point(260, 62), new Rectangle(276, 60, 100, 16), "Radio", s_font, focused: false, RadioButtonState.CheckedHot);

        // Row 3: group box, text boxes, combo boxes.
        GroupBoxRenderer.DrawGroupBox(g, new Rectangle(8, 84, 150, 60), "Group box", s_font, GroupBoxState.Normal);
        TextBoxRenderer.DrawTextBox(g, new Rectangle(170, 90, 110, 23), "Text box", s_font, TextBoxState.Normal);
        TextBoxRenderer.DrawTextBox(g, new Rectangle(170, 118, 110, 23), "Disabled", s_font, TextBoxState.Disabled);
        ComboBoxRenderer.DrawTextBox(g, new Rectangle(290, 90, 120, 23), "Combo", s_font, ComboBoxState.Hot);
        ComboBoxRenderer.DrawDropDownButton(g, new Rectangle(392, 91, 17, 21), ComboBoxState.Hot);
        new VisualStyleRenderer(VisualStyleElement.ComboBox.Border.Normal).DrawBackground(g, new Rectangle(290, 118, 120, 23));
        ComboBoxRenderer.DrawDropDownButton(g, new Rectangle(392, 119, 17, 21), ComboBoxState.Normal);

        // Row 4: scroll bars.
        ScrollBarRenderer.DrawArrowButton(g, new Rectangle(8, 154, 17, 17), ScrollBarArrowButtonState.UpNormal);
        ScrollBarRenderer.DrawUpperVerticalTrack(g, new Rectangle(8, 171, 17, 40), ScrollBarState.Normal);
        ScrollBarRenderer.DrawVerticalThumb(g, new Rectangle(8, 190, 17, 30), ScrollBarState.Hot);
        ScrollBarRenderer.DrawArrowButton(g, new Rectangle(8, 220, 17, 17), ScrollBarArrowButtonState.DownPressed);
        ScrollBarRenderer.DrawArrowButton(g, new Rectangle(40, 154, 17, 17), ScrollBarArrowButtonState.LeftHot);
        ScrollBarRenderer.DrawLeftHorizontalTrack(g, new Rectangle(57, 154, 100, 17), ScrollBarState.Normal);
        ScrollBarRenderer.DrawHorizontalThumb(g, new Rectangle(80, 154, 40, 17), ScrollBarState.Pressed);
        ScrollBarRenderer.DrawArrowButton(g, new Rectangle(157, 154, 17, 17), ScrollBarArrowButtonState.RightDisabled);
        ScrollBarRenderer.DrawSizeBox(g, new Rectangle(157, 220, 17, 17), ScrollBarSizeBoxState.RightAlign);

        // Track bars and progress bars.
        TrackBarRenderer.DrawHorizontalTrack(g, new Rectangle(190, 170, 150, 4));
        TrackBarRenderer.DrawBottomPointingThumb(g, new Rectangle(220, 160, 11, 21), TrackBarThumbState.Normal);
        TrackBarRenderer.DrawBottomPointingThumb(g, new Rectangle(260, 160, 11, 21), TrackBarThumbState.Hot);
        TrackBarRenderer.DrawHorizontalThumb(g, new Rectangle(300, 160, 11, 21), TrackBarThumbState.Pressed);
        TrackBarRenderer.DrawHorizontalTicks(g, new Rectangle(195, 186, 140, 4), 11, EdgeStyle.Raised);
        TrackBarRenderer.DrawVerticalTrack(g, new Rectangle(360, 150, 4, 80));
        TrackBarRenderer.DrawRightPointingThumb(g, new Rectangle(352, 170, 21, 11), TrackBarThumbState.Normal);
        ProgressBarRenderer.DrawHorizontalBar(g, new Rectangle(190, 205, 150, 15));
        ProgressBarRenderer.DrawHorizontalChunks(g, new Rectangle(191, 206, 90, 13));
        ProgressBarRenderer.DrawVerticalBar(g, new Rectangle(390, 150, 15, 80));
        ProgressBarRenderer.DrawVerticalChunks(g, new Rectangle(391, 190, 13, 39));

        // Tabs.
        TabRenderer.DrawTabPage(g, new Rectangle(8, 270, 250, 60));
        TabRenderer.DrawTabItem(g, new Rectangle(8, 249, 70, 21), "Selected", s_font, TabItemState.Selected);
        TabRenderer.DrawTabItem(g, new Rectangle(78, 251, 60, 19), "Hot", s_font, TabItemState.Hot);
        TabRenderer.DrawTabItem(g, new Rectangle(138, 251, 60, 19), "Normal", s_font, TabItemState.Normal);

        // Other elements through VisualStyleRenderer.
        (VisualStyleElement Element, Rectangle Bounds)[] elements =
        [
            (VisualStyleElement.Header.Item.Normal, new Rectangle(270, 250, 80, 24)),
            (VisualStyleElement.Header.Item.Hot, new Rectangle(350, 250, 80, 24)),
            (VisualStyleElement.Header.SortArrow.SortedUp, new Rectangle(330, 250, 9, 5)),
            (VisualStyleElement.TreeView.Glyph.Closed, new Rectangle(270, 280, 16, 16)),
            (VisualStyleElement.TreeView.Glyph.Opened, new Rectangle(290, 280, 16, 16)),
            (VisualStyleElement.Status.Bar.Normal, new Rectangle(270, 310, 160, 22)),
            (VisualStyleElement.Status.Gripper.Normal, new Rectangle(415, 317, 13, 13)),
            (VisualStyleElement.ToolTip.Standard.Normal, new Rectangle(8, 345, 120, 24)),
            (VisualStyleElement.ToolTip.Balloon.Normal, new Rectangle(140, 340, 140, 34)),
            (VisualStyleElement.ToolTip.Close.Hot, new Rectangle(262, 342, 16, 16)),
            (VisualStyleElement.Window.Caption.Active, new Rectangle(8, 385, 300, 30)),
            (VisualStyleElement.Window.MinButton.Normal, new Rectangle(170, 385, 46, 30)),
            (VisualStyleElement.Window.MaxButton.Hot, new Rectangle(216, 385, 46, 30)),
            (VisualStyleElement.Window.CloseButton.Hot, new Rectangle(262, 385, 46, 30)),
            (VisualStyleElement.Spin.Up.Normal, new Rectangle(320, 385, 15, 11)),
            (VisualStyleElement.Spin.Down.Hot, new Rectangle(320, 396, 15, 11)),
            (VisualStyleElement.Spin.UpHorizontal.Pressed, new Rectangle(340, 385, 11, 15)),
            (VisualStyleElement.ListView.Item.Selected, new Rectangle(360, 385, 100, 20)),
            (VisualStyleElement.Rebar.Gripper.Normal, new Rectangle(470, 385, 4, 30)),
            (VisualStyleElement.ExplorerBar.HeaderBackground.Normal, new Rectangle(480, 385, 70, 30)),
            (VisualStyleElement.Taskbar.BackgroundBottom.Normal, new Rectangle(8, 425, 540, 25)),
        ];

        foreach ((VisualStyleElement element, Rectangle bounds) in elements)
        {
            VisualStyleRenderer renderer = new(element);
            renderer.DrawBackground(g, bounds);
        }

        new VisualStyleRenderer(VisualStyleElement.ToolTip.Standard.Normal).DrawText(g, new Rectangle(8, 345, 120, 24), "Tooltip text", false, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        new VisualStyleRenderer(VisualStyleElement.Window.Caption.Active).DrawText(g, new Rectangle(16, 385, 150, 30), "Caption", false, TextFormatFlags.VerticalCenter);
        new VisualStyleRenderer(VisualStyleElement.Header.Item.Normal).DrawText(g, new Rectangle(273, 250, 74, 24), "Header", false, TextFormatFlags.VerticalCenter);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Renderers_DrawEveryElement(bool dark)
    {
        try
        {
            using Bitmap bitmap = DrawGallery(dark);
            ImageListTests.Save(bitmap, dark ? "VisualStyles_Dark" : "VisualStyles_Light");
            Color background = NTTheme.Get(KnownColor.Control);

            // Each renderer produced pixels.
            Assert.True(CountChangedPixels(bitmap, new Rectangle(8, 8, 80, 23), background) > 500);   // button
            Assert.True(CountChangedPixels(bitmap, new Rectangle(8, 42, 13, 13), background) > 40);   // check box
            Assert.True(CountChangedPixels(bitmap, new Rectangle(8, 62, 13, 13), background) > 20);   // radio
            Assert.True(CountChangedPixels(bitmap, new Rectangle(8, 84, 150, 60), background) > 200); // group box
            Assert.True(CountChangedPixels(bitmap, new Rectangle(190, 205, 150, 15), background) > 1000); // progress
            Assert.True(CountChangedPixels(bitmap, new Rectangle(8, 385, 300, 30), background) > 1000); // caption
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    [Fact]
    public void ManagedScrollBars_PaintWithThemeParts()
    {
        using Form form = new() { ClientSize = new Size(200, 150), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual };
        Panel panel = new() { Bounds = new Rectangle(10, 10, 180, 130), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
        panel.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, 400, 400), BackColor = Color.White });
        form.Controls.Add(panel);
        form.Show();

        Bitmap surface = Snapshot(form, "VisualStyles_ScrollBars");

        // Vertical bar on the right (Windows 11: collapsed, the track and a thin thumb line in its middle).
        Assert.Equal(NTTheme.Get("ScrollBar.Fluent.TrackCollapsed").ToArgb(), surface.GetPixel(175, 100).ToArgb());
        Assert.Contains(Enumerable.Range(172, 17), x => surface.GetPixel(x, 35).ToArgb() == NTTheme.Get("ScrollBar.Fluent.Thumb").ToArgb());

        // The classic parts of a theme without Fluent scroll bars: track color, thumb color.
        Application.SetTheme("react-light");
        DoEvents();
        surface = Snapshot(form, "VisualStyles_ScrollBars_Classic");
        Assert.Equal(NTTheme.Get("ScrollBar.Track").ToArgb(), surface.GetPixel(180, 100).ToArgb());
        Assert.Equal(NTTheme.Get("ScrollBar.Thumb").ToArgb(), surface.GetPixel(180, 35).ToArgb());
    }

    [Fact]
    public void PushButton_UsesWindows10Colors()
    {
        using Bitmap bitmap = new(40, 30, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 40, 30), PushButtonState.Normal);
        Assert.Equal(Color.FromArgb(0xAD, 0xAD, 0xAD).ToArgb(), bitmap.GetPixel(0, 15).ToArgb());
        Assert.Equal(Color.FromArgb(0xE1, 0xE1, 0xE1).ToArgb(), bitmap.GetPixel(20, 15).ToArgb());
        ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 40, 30), PushButtonState.Hot);
        Assert.Equal(Color.FromArgb(0x00, 0x78, 0xD7).ToArgb(), bitmap.GetPixel(0, 15).ToArgb());
    }

    [Fact]
    public void Metrics_AreWindows10Values()
    {
        using Bitmap bitmap = new(1, 1);
        using Graphics g = Graphics.FromImage(bitmap);
        Assert.True(VisualStyleRenderer.IsSupported);
        Assert.Equal(new Size(13, 13), CheckBoxRenderer.GetGlyphSize(g, CheckBoxState.UncheckedNormal));
        Assert.Equal(new Size(13, 13), RadioButtonRenderer.GetGlyphSize(g, RadioButtonState.CheckedNormal));
        Assert.Equal(new Size(11, 21), TrackBarRenderer.GetBottomPointingThumbSize(g, TrackBarThumbState.Normal));

        VisualStyleRenderer button = new(VisualStyleElement.Button.PushButton.Normal);
        Assert.Equal(new Padding(3), button.GetMargins(g, MarginProperty.ContentMargins));
        Assert.Equal(new Rectangle(3, 3, 94, 17), button.GetBackgroundContentRectangle(g, new Rectangle(0, 0, 100, 23)));
        Assert.Equal(new Rectangle(0, 0, 100, 23), button.GetBackgroundExtent(g, new Rectangle(3, 3, 94, 17)));
        Assert.Equal(Color.Black.ToArgb(), button.GetColor(ColorProperty.TextColor).ToArgb());
        Assert.Equal(Color.FromArgb(0xE1, 0xE1, 0xE1).ToArgb(), button.GetColor(ColorProperty.FillColor).ToArgb());
        Assert.Equal(1, button.GetInteger(IntegerProperty.BorderSize));
        Assert.Equal(0, button.LastHResult);
        Assert.Equal(0, button.GetInteger(IntegerProperty.AlphaLevel));
        Assert.NotEqual(0, button.LastHResult);

        Assert.Equal(Color.FromArgb(0x7A, 0x7A, 0x7A).ToArgb(), VisualStyleInformation.TextControlBorder.ToArgb());
        Assert.Equal("Aero", VisualStyleInformation.DisplayName);
        Assert.True(VisualStyleRenderer.IsElementDefined(VisualStyleElement.Taskbar.BackgroundBottom.Normal));
        Assert.False(VisualStyleRenderer.IsElementDefined(VisualStyleElement.CreateElement("NOSUCHCLASS", 1, 1)));
        Assert.Equal(8, ProgressBarRenderer.ChunkThickness);
        Assert.True(new VisualStyleRenderer(VisualStyleElement.Button.RadioButton.CheckedNormal).IsBackgroundPartiallyTransparent());
        Assert.False(new VisualStyleRenderer(VisualStyleElement.Button.PushButton.Normal).IsBackgroundPartiallyTransparent());
    }

    [Fact]
    public void Theme_IsDataDriven_AndCanBeReplaced()
    {
        const string json = """
            {
              "name": "Test.Light",
              "basedOn": "windows11-light",
              "palette": { "Control": "#102030", "Button.Face": "@Accent", "Accent": "#FF0000" },
              "parts": {
                "Button.PushButton.Hot": { "radius": 4, "fill": "#00FF00" },
                "BUTTON/3": { "size": [20, 20] }
              }
            }
            """;
        NTThemeDefinition theme = NTTheme.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        try
        {
            NTTheme.SetTheme(theme);
            Assert.Equal(Color.FromArgb(0x10, 0x20, 0x30).ToArgb(), NTTheme.Resolve(SystemColors.Control).ToArgb());
            Assert.Equal(Color.FromArgb(0, 0, 0).ToArgb(), NTTheme.Resolve(SystemColors.ControlText).ToArgb()); // inherited

            using Bitmap bitmap = new(40, 30, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(bitmap);
            ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 40, 30), PushButtonState.Normal);
            Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(20, 15).ToArgb()); // Button.Face -> @Accent (overridden)

            g.Clear(Color.Transparent);
            ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 40, 30), PushButtonState.Hot);
            Assert.Equal(Color.Lime.ToArgb(), bitmap.GetPixel(20, 15).ToArgb());
            Assert.True(bitmap.GetPixel(0, 0).A < 255); // rounded corner

            Assert.Equal(new Size(20, 20), CheckBoxRenderer.GetGlyphSize(g, CheckBoxState.CheckedNormal));
        }
        finally
        {
            NTTheme.ResetThemes();
        }

        Assert.Equal(Color.FromArgb(0xF0, 0xF0, 0xF0).ToArgb(), NTTheme.Resolve(SystemColors.Control).ToArgb());
    }

    [Fact]
    public void Theme_ReadsTheThemesDocumentFormat()
    {
        // The model of docs/THEMES.md: "base", "colors", "styles" with element names, border/fill objects.
        const string json = """
            {
              "name": "classic",
              "base": "windows11-light",
              "dark": false,
              "colors": { "Control": "#D4D0C8", "Highlight": "#0A246A", "Accent": "#0A246A" },
              "fonts": { "default": "Segoe UI, 9pt", "caption": "Segoe UI, 9pt, Bold" },
              "metrics": { "ScrollBarSize": 16 },
              "styles": {
                "BUTTON/PushButton/Normal":  { "fill": "Control", "border": { "style": "raised3d" } },
                "BUTTON/PushButton/Pressed": { "fill": "Control", "border": { "style": "sunken3d" } },
                "WINDOW/Caption/Active":     { "fill": { "gradient": ["#0A246A", "#A6CAF0"], "angle": 0 }, "text": "#FFFFFF" },
                "EDIT/EditText/Normal":      { "fill": "Window", "border": { "style": "sunken3d" } }
              }
            }
            """;
        NTThemeDefinition theme = NTTheme.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Assert.Equal(16, theme.GetMetric("ScrollBarSize", 0));
        Assert.Equal("Segoe UI, 9pt, Bold", theme.GetFontSpec("caption"));
        try
        {
            NTTheme.SetTheme(theme);
            using Bitmap bitmap = new(300, 60, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(bitmap);
            g.Clear(Color.Magenta);
            ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 80, 24), "Classic", s_font, false, PushButtonState.Normal);
            ButtonRenderer.DrawButton(g, new Rectangle(90, 0, 80, 24), "Pressed", s_font, false, PushButtonState.Pressed);
            new VisualStyleRenderer(VisualStyleElement.Window.Caption.Active).DrawBackground(g, new Rectangle(0, 30, 300, 24));
            ImageListTests.Save(bitmap, "VisualStyles_ClassicFormat");

            Assert.Equal(NTTheme.Get(KnownColor.ControlLight).ToArgb(), bitmap.GetPixel(0, 0).ToArgb()); // raised: light top-left
            Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
            Assert.Equal(Color.FromArgb(0xD4, 0xD0, 0xC8).ToArgb(), bitmap.GetPixel(40, 4).ToArgb());
            Assert.NotEqual(Color.White.ToArgb(), bitmap.GetPixel(90, 0).ToArgb());          // sunken
            Assert.True(bitmap.GetPixel(1, 42).B > bitmap.GetPixel(1, 42).R);
            Assert.NotEqual(bitmap.GetPixel(1, 42).ToArgb(), bitmap.GetPixel(298, 42).ToArgb()); // horizontal gradient
            Assert.Equal(Color.White.ToArgb(), new VisualStyleRenderer(VisualStyleElement.Window.Caption.Active).GetColor(ColorProperty.TextColor).ToArgb());
            Assert.Equal(new Padding(2), new VisualStyleRenderer(VisualStyleElement.TextBox.TextEdit.Normal).GetMargins(g, MarginProperty.ContentMargins));
        }
        finally
        {
            NTTheme.ResetThemes();
        }
    }

    [Fact]
    public void DarkTheme_ResolvesSystemColors()
    {
        try
        {
            Application.SetColorMode(SystemColorMode.Dark);
            Assert.True(NTTheme.Current.IsDark);
            Assert.Equal(Color.FromArgb(0x20, 0x20, 0x20).ToArgb(), NTTheme.Resolve(SystemColors.Control).ToArgb());
            Assert.Equal(Color.FromArgb(0x4D, 0x4D, 0x4D).ToArgb(), NTTheme.ScrollBarThumb.ToArgb());

            // Parts are inherited from the light theme, colors come from the dark palette.
            using Bitmap bitmap = new(1, 1);
            using Graphics g = Graphics.FromImage(bitmap);
            VisualStyleRenderer button = new(VisualStyleElement.Button.PushButton.Normal);
            Assert.Equal(Color.FromArgb(0x33, 0x33, 0x33).ToArgb(), button.GetColor(ColorProperty.FillColor).ToArgb());
            Assert.Equal(Color.White.ToArgb(), button.GetColor(ColorProperty.TextColor).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }
}
