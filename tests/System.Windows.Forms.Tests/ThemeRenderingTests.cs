// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Tests;

/// <summary>
///  ControlPaint, the classic frame controls and the ToolStrip renderers drawn by the theme engine: every theme family
///  on the same representative controls (tool strips, menus, status strips, ControlPaint buttons and borders).
/// </summary>
public class ThemeRenderingTests : HeadlessTest
{
    /// <summary>One theme of each family, light and dark.</summary>
    public static TheoryData<string> Families =>
    [
        "windows11-light", "windows11-dark", "classic", "react-light", "react-dark", "bootstrap-light", "bootstrap-dark",
        "macos-light", "macos-dark", "gnome-light", "gnome-dark", "android-light", "android-dark", "ios-light", "ios-dark",
        "neumorphic-light", "neumorphic-dark",
    ];

    private static readonly Rectangle s_button = new(0, 0, 60, 24);

    /// <summary>Draws the ControlPaint frame controls and borders (the same layout in every theme).</summary>
    internal static void DrawControlPaint(Graphics g)
    {
        ButtonState[] states = [ButtonState.Normal, ButtonState.Pushed, ButtonState.Checked, ButtonState.Inactive];
        for (int i = 0; i < states.Length; i++)
        {
            int x = 8 + i * 70;
            ControlPaint.DrawButton(g, new Rectangle(x, 8, 60, 24), states[i]);
            ControlPaint.DrawCheckBox(g, new Rectangle(x, 40, 13, 13), states[i] | (i == 0 ? ButtonState.Checked : 0));
            ControlPaint.DrawMixedCheckBox(g, new Rectangle(x + 20, 40, 13, 13), states[i] | ButtonState.Checked);
            ControlPaint.DrawRadioButton(g, new Rectangle(x + 40, 40, 13, 13), states[i] | (i == 0 ? ButtonState.Checked : 0));
            ControlPaint.DrawScrollButton(g, new Rectangle(x, 60, 17, 17), ScrollButton.Up, states[i]);
            ControlPaint.DrawScrollButton(g, new Rectangle(x + 20, 60, 17, 17), ScrollButton.Right, states[i]);
            ControlPaint.DrawComboButton(g, new Rectangle(x + 40, 60, 17, 20), states[i]);
            ControlPaint.DrawCaptionButton(g, new Rectangle(x, 86, 20, 18), CaptionButton.Close, states[i]);
            ControlPaint.DrawCaptionButton(g, new Rectangle(x + 24, 86, 20, 18), CaptionButton.Maximize, states[i]);
        }

        Border3DStyle[] borders = [Border3DStyle.Raised, Border3DStyle.Sunken, Border3DStyle.Etched, Border3DStyle.Bump, Border3DStyle.Flat, Border3DStyle.SunkenOuter];
        for (int i = 0; i < borders.Length; i++)
        {
            ControlPaint.DrawBorder3D(g, new Rectangle(8 + i * 46, 112, 40, 24), borders[i]);
        }

        ControlPaint.DrawSizeGrip(g, SystemColors.Control, new Rectangle(270, 86, 16, 16));
    }

    private static Form CreateForm()
    {
        Form form = new()
        {
            Text = "Theme rendering",
            ClientSize = new Size(560, 300),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
        };

        MenuStrip menu = new();
        menu.Items.Add(new ToolStripMenuItem("&File"));
        menu.Items.Add(new ToolStripMenuItem("&Edit"));
        menu.Items.Add(new ToolStripMenuItem("&View"));

        ToolStrip professional = new() { RenderMode = ToolStripRenderMode.Professional };
        professional.Items.Add(new ToolStripButton("Bold") { Checked = true });
        professional.Items.Add(new ToolStripSeparator());
        professional.Items.Add(new ToolStripButton("Italic"));
        professional.Items.Add(new ToolStripDropDownButton("Drop"));
        professional.Items.Add(new ToolStripSplitButton("Split"));
        professional.Items.Add(new ToolStripLabel("Label"));

        ToolStrip system = new() { RenderMode = ToolStripRenderMode.System };
        system.Items.Add(new ToolStripButton("System") { Checked = true });
        system.Items.Add(new ToolStripSeparator());
        system.Items.Add(new ToolStripButton("Button"));
        system.Items.Add(new ToolStripDropDownButton("Drop"));

        StatusStrip status = new() { SizingGrip = true };
        status.Items.Add(new ToolStripStatusLabel("Ready") { BorderSides = ToolStripStatusLabelBorderSides.All, BorderStyle = Border3DStyle.SunkenOuter });
        status.Items.Add(new ToolStripStatusLabel("Raised") { BorderSides = ToolStripStatusLabelBorderSides.All, BorderStyle = Border3DStyle.RaisedInner });
        status.Items.Add(new ToolStripProgressBar { Value = 40 });

        Panel paint = new() { Bounds = new Rectangle(0, 80, 560, 150) };
        paint.Paint += (s, e) => DrawControlPaint(e.Graphics);

        // Docked controls: the last added is docked first.
        form.Controls.Add(paint);
        form.Controls.Add(system);
        form.Controls.Add(professional);
        form.Controls.Add(menu);
        form.Controls.Add(status);
        form.MainMenuStrip = menu;
        return form;
    }

    /// <summary>Renders <paramref name="draw"/> on a transparent bitmap.</summary>
    private static Bitmap Render(Size size, Action<Graphics> draw)
    {
        Bitmap bitmap = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        draw(g);
        return bitmap;
    }

    private static void AssertSamePixels(Bitmap expected, Bitmap actual, string what, Rectangle? area = null)
    {
        Assert.Equal(expected.Size, actual.Size);
        Rectangle r = area ?? new Rectangle(Point.Empty, expected.Size);
        for (int y = r.Top; y < r.Bottom; y++)
        {
            for (int x = r.Left; x < r.Right; x++)
            {
                Assert.True(expected.GetPixel(x, y).ToArgb() == actual.GetPixel(x, y).ToArgb(), $"{what}: pixel ({x}, {y}) is {actual.GetPixel(x, y)}, expected {expected.GetPixel(x, y)}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Families))]
    public void ToolStripsAndControlPaint_RenderInEveryTheme(string theme)
    {
        Application.SetTheme(theme);
        using Form form = CreateForm();
        form.Show();
        DoEvents();
        using Bitmap shot = new(Snapshot(form, $"ThemeRendering_{theme}"));

        // The tool strips and the status strip follow the theme: dark themes paint dark strips.
        bool dark = NTTheme.IsDark;
        foreach (Control control in form.Controls)
        {
            if (control is not ToolStrip strip)
            {
                continue;
            }

            Rectangle bounds = form.RectangleToScreen(strip.Bounds);
            Rectangle window = WindowOf(form).Bounds;
            Color back = shot.GetPixel(bounds.Right - window.X - 30, bounds.Top - window.Y + bounds.Height / 2);
            Assert.True(dark == back.GetBrightness() < 0.5f, $"{theme} {strip.GetType().Name} {strip.RenderMode}: {back}");
        }
    }

    [Theory]
    [MemberData(nameof(Families))]
    public void ControlPaint_DrawsTheThemeParts(string theme)
    {
        Application.SetTheme(theme);
        Size size = s_button.Size;
        if (theme == "classic")
        {
            // The classic theme keeps the Windows classic frame controls, pixel for pixel.
            Assert.False(NTThemedFrames.UseTheme);
            using Bitmap classic = Render(size, g => NTClassic.DrawFrameControl(g, s_button, DFC_TYPE.DFC_BUTTON, DFCS_STATE.DFCS_BUTTONPUSH));
            using Bitmap drawn = Render(size, g => ControlPaint.DrawButton(g, s_button, ButtonState.Normal));
            AssertSamePixels(classic, drawn, "classic DrawButton");
            return;
        }

        // ControlPaint draws what the visual styles renderers draw: the same theme part.
        Assert.True(NTThemedFrames.UseTheme);
        (Action<Graphics> ControlPaint, VisualStyleElement Element, Rectangle Bounds)[] cases =
        [
            (g => ControlPaint.DrawButton(g, s_button, ButtonState.Normal), VisualStyleElement.Button.PushButton.Normal, s_button),
            (g => ControlPaint.DrawButton(g, s_button, ButtonState.Pushed), VisualStyleElement.Button.PushButton.Pressed, s_button),
            (g => ControlPaint.DrawButton(g, s_button, ButtonState.Inactive), VisualStyleElement.Button.PushButton.Disabled, s_button),
            (g => ControlPaint.DrawCheckBox(g, new Rectangle(0, 0, 13, 13), ButtonState.Checked), VisualStyleElement.Button.CheckBox.CheckedNormal, new Rectangle(0, 0, 13, 13)),
            (g => ControlPaint.DrawCheckBox(g, new Rectangle(0, 0, 13, 13), ButtonState.Flat), VisualStyleElement.Button.CheckBox.UncheckedNormal, new Rectangle(0, 0, 13, 13)),
            (g => ControlPaint.DrawMixedCheckBox(g, new Rectangle(0, 0, 13, 13), ButtonState.Checked), VisualStyleElement.Button.CheckBox.MixedNormal, new Rectangle(0, 0, 13, 13)),
            (g => ControlPaint.DrawRadioButton(g, new Rectangle(0, 0, 13, 13), ButtonState.Checked | ButtonState.Inactive), VisualStyleElement.Button.RadioButton.CheckedDisabled, new Rectangle(0, 0, 13, 13)),
            (g => ControlPaint.DrawScrollButton(g, new Rectangle(0, 0, 17, 17), ScrollButton.Down, ButtonState.Normal), VisualStyleElement.ScrollBar.ArrowButton.DownNormal, new Rectangle(0, 0, 17, 17)),
            (g => ControlPaint.DrawCaptionButton(g, new Rectangle(0, 0, 20, 18), CaptionButton.Close, ButtonState.Normal), VisualStyleElement.Window.CloseButton.Normal, new Rectangle(0, 0, 20, 18)),
        ];

        foreach ((Action<Graphics> draw, VisualStyleElement element, Rectangle bounds) in cases)
        {
            using Bitmap expected = Render(size, g => new VisualStyleRenderer(element).DrawBackground(g, bounds));
            using Bitmap drawn = Render(size, draw);
            // (ControlPaint clips to the bounds: anti-aliased edges of rounded parts may spill out of them.)
            AssertSamePixels(expected, drawn, $"{theme} {element.ClassName}/{element.Part}/{element.State}", bounds);
        }

        // 3D borders become the theme's one pixel borders: a sunken edge has the color of text box borders.
        using Bitmap sunken = Render(size, g => ControlPaint.DrawBorder3D(g, s_button, Border3DStyle.Sunken));
        Assert.Equal(NTTheme.ControlBorder.ToArgb(), sunken.GetPixel(10, 0).ToArgb());
        Assert.Equal(NTTheme.ControlBorder.ToArgb(), sunken.GetPixel(10, s_button.Height - 1).ToArgb());
        Assert.Equal(0, sunken.GetPixel(10, 1).A);
    }

    [Fact]
    public void ControlPaint_WithoutVisualStyles_DrawsClassicFrames()
    {
        // As on Windows: without visual styles in the client area, ControlPaint and the renderers draw the classic
        // frame controls (in the theme's system colors).
        Assert.True(Application.RenderWithVisualStyles);
        Application.VisualStyleState = VisualStyleState.NonClientAreaEnabled;
        Assert.False(Application.RenderWithVisualStyles);
        Assert.False(NTThemedFrames.UseTheme);

        using Bitmap classic = Render(s_button.Size, g => NTClassic.DrawFrameControl(g, s_button, DFC_TYPE.DFC_BUTTON, DFCS_STATE.DFCS_BUTTONPUSH | DFCS_STATE.DFCS_PUSHED));
        using Bitmap drawn = Render(s_button.Size, g => ControlPaint.DrawButton(g, s_button, ButtonState.Pushed));
        AssertSamePixels(classic, drawn, "DrawButton without visual styles");
        using Bitmap renderer = Render(s_button.Size, g => ButtonRenderer.DrawButton(g, s_button, PushButtonState.Pressed));
        AssertSamePixels(classic, renderer, "ButtonRenderer without visual styles");

        // A form still paints.
        using Form form = CreateForm();
        form.Show();
        Snapshot(form, "ThemeRendering_NoVisualStyles");

        Application.VisualStyleState = VisualStyleState.ClientAndNonClientAreasEnabled;
        Assert.True(NTThemedFrames.UseTheme);
    }

    [Fact]
    public void Border3D_Classic_IsTheClassicEdge()
    {
        Application.SetTheme("classic");
        using Bitmap sunken = Render(s_button.Size, g => ControlPaint.DrawBorder3D(g, s_button, Border3DStyle.Sunken));

        // Sunken: ControlDark then ControlDarkDark at the top left, ControlLightLight at the bottom right.
        Assert.Equal(Color.FromArgb(0x80, 0x80, 0x80).ToArgb(), sunken.GetPixel(10, 0).ToArgb());
        Assert.Equal(Color.FromArgb(0x40, 0x40, 0x40).ToArgb(), sunken.GetPixel(10, 1).ToArgb());
        Assert.Equal(Color.White.ToArgb(), sunken.GetPixel(10, s_button.Height - 1).ToArgb());
    }

    [Fact]
    public void ToolStripRenderers_UseTheThemeColors()
    {
        // The system renderer's separators and borders use the theme's system colors, not the fixed table.
        Application.SetTheme("react-dark");
        Assert.Equal(NTTheme.Get(KnownColor.ButtonHighlight).ToArgb(), NTThemeBrushes.Pen(SystemColors.ButtonHighlight).Color.ToArgb());

        // The professional renderer's colors are computed from the theme.
        Color menuBack = new ProfessionalColorTable().ToolStripDropDownBackground;
        Assert.True(menuBack.GetBrightness() < 0.5f, $"Dark dropdown background: {menuBack}");

        // The modern dark mode buttons (up-down, scroll buttons) use the theme's buttons.
        Assert.Equal(NTTheme.Get("Button.Face").ToArgb(), NTTheme.Get("ModernButton.Face").ToArgb());
        Application.SetTheme("windows11-dark");
        Assert.Equal(Color.FromArgb(0x3C, 0x3C, 0x3C).ToArgb(), NTTheme.Get("ModernButton.Face").ToArgb());
    }

    [Fact]
    public void ThemeFamilies_SideBySide()
    {
        // The documentation images: the same tool strips and ControlPaint drawing in every family.
        List<Bitmap> shots = [];
        using Form form = CreateForm();
        form.Show();
        foreach (string theme in Families)
        {
            Application.SetTheme(theme);
            DoEvents();
            shots.Add(new Bitmap(Snapshot(form, $"ThemeRendering_Family_{theme}")));
        }

        int columns = 3;
        int rows = (shots.Count + columns - 1) / columns;
        Size cell = shots[0].Size;
        using Bitmap all = new(columns * (cell.Width + 10), rows * (cell.Height + 10), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(all))
        {
            g.Clear(Color.FromArgb(0x60, 0x70, 0x80));
            for (int i = 0; i < shots.Count; i++)
            {
                g.DrawImage(shots[i], (i % columns) * (cell.Width + 10), (i / columns) * (cell.Height + 10));
            }
        }

        all.Save(Path.Combine(AppContext.BaseDirectory, "screenshots", "ThemeRendering_AllFamilies.png"), ImageFormat.Png);
        shots.ForEach(s => s.Dispose());
    }
}
