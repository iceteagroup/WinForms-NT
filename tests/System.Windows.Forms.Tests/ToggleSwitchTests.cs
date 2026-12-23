// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Animation;
using System.Windows.Forms.ButtonInternal;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="Appearance.ToggleSwitch"/> (NTToggleSwitchAdapter): check boxes and radio buttons drawn as the switch of
///  the theme (parts TOGGLESWITCH/1 and /2), with upstream's layout and preferred size, the thumb sliding when the state
///  changes.
/// </summary>
public class ToggleSwitchTests : HeadlessTest
{
    private static readonly Color s_accent = Color.FromArgb(0x00, 0x78, 0xD7);
    private static readonly Color s_offThumb = Color.FromArgb(0x5D, 0x5D, 0x5D);

    public static TheoryData<FlatStyle> FlatStyles => [FlatStyle.Standard, FlatStyle.System, FlatStyle.Flat, FlatStyle.Popup];

    [Theory]
    [MemberData(nameof(FlatStyles))]
    public void ToggleSwitch_IsDrawnAsASwitch_WhateverTheFlatStyle(FlatStyle flatStyle)
    {
        using CheckBox checkBox = new() { Appearance = Appearance.ToggleSwitch, FlatStyle = flatStyle };
        using RadioButton radioButton = new() { Appearance = Appearance.ToggleSwitch, FlatStyle = flatStyle };
        Assert.True(checkBox.IsToggleSwitch);
        Assert.IsType<NTToggleSwitchAdapter>(checkBox.Adapter);
        Assert.True(radioButton.IsToggleSwitch);
        Assert.IsType<NTToggleSwitchAdapter>(radioButton.Adapter);

        checkBox.Appearance = Appearance.Normal;
        radioButton.Appearance = Appearance.Normal;
        Assert.IsNotType<NTToggleSwitchAdapter>(checkBox.Adapter);
        Assert.IsNotType<NTToggleSwitchAdapter>(radioButton.Adapter);
    }

    /// <summary>As upstream: a three-state check box stays a check box, and so does a control without visual styles.</summary>
    [Fact]
    public void ThreeStateAndDisabledVisualStyles_KeepTheCheckBox()
    {
        using CheckBox checkBox = new() { Appearance = Appearance.ToggleSwitch, ThreeState = true };
        Assert.False(checkBox.IsToggleSwitch);
        Assert.IsType<CheckBoxStandardAdapter>(checkBox.Adapter);
        checkBox.ThreeState = false;
        Assert.IsType<NTToggleSwitchAdapter>(checkBox.Adapter);

        checkBox.VisualStylesMode = VisualStylesMode.Disabled;
        Assert.False(checkBox.IsToggleSwitch);
        Assert.IsType<CheckBoxStandardAdapter>(checkBox.Adapter);
    }

    /// <summary>
    ///  The preferred size of upstream (ToggleSwitchMetrics): the switch (26x13 in windows11 at the default font), the
    ///  text gap (4) and the text; a larger font makes a larger switch.
    /// </summary>
    [Fact]
    public void PreferredSize_IsTheSwitchTheGapAndTheText()
    {
        Application.SetTheme("windows11-light");
        using CheckBox empty = new() { Appearance = Appearance.ToggleSwitch, Text = string.Empty };
        Assert.Equal(new Size(28, 13), empty.GetPreferredSize(Size.Empty));

        using CheckBox labeled = new() { Appearance = Appearance.ToggleSwitch, Text = "Wi-Fi" };
        Size text = TextRenderer.MeasureText(labeled.Text, labeled.Font, new Size(int.MaxValue, int.MaxValue), labeled.CreateTextFormatFlags() & ~TextFormatFlags.WordBreak);
        Assert.Equal(new Size(26 + 4 + text.Width, Math.Max(13, text.Height)), labeled.GetPreferredSize(Size.Empty));

        using CheckBox large = new() { Appearance = Appearance.ToggleSwitch, Text = string.Empty, Font = new Font(Control.DefaultFont.FontFamily, Control.DefaultFont.SizeInPoints * 2) };
        Size size = large.GetPreferredSize(Size.Empty);
        Assert.InRange(size.Height, 22, 30);
        Assert.Equal((size.Height * 2) + 2, size.Width, tolerance: 2);
    }

    /// <summary>
    ///  windows11-light: the switch of upstream. On: the accent track, the white thumb on the right; off: the gray
    ///  thumb on the left. CheckAlign on the right puts the switch on the right of the text.
    /// </summary>
    [Fact]
    public void Switch_IsTheThemes_OnTheSideOfCheckAlign()
    {
        Application.SetTheme("windows11-light");
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(300, 120) };
        CheckBox on = new() { Appearance = Appearance.ToggleSwitch, Text = "On", Checked = true, Location = new Point(10, 10), AutoSize = true };
        CheckBox off = new() { Appearance = Appearance.ToggleSwitch, Text = "Off", Location = new Point(10, 40), AutoSize = true };
        CheckBox right = new() { Appearance = Appearance.ToggleSwitch, Text = "Right", Checked = true, CheckAlign = ContentAlignment.MiddleRight, Location = new Point(10, 70), Size = new Size(200, 24) };
        form.Controls.AddRange([on, off, right]);
        form.Show();
        Bitmap surface = Snapshot(form, "ToggleSwitch_windows11-light");

        Rectangle onSwitch = SwitchBounds(on);
        Assert.True(Count(surface, onSwitch, s_accent) >= 100, $"{Count(surface, onSwitch, s_accent)} accent pixels");
        Assert.True(Count(surface, RightHalf(onSwitch), Color.White) >= 20, "the thumb of the on switch is on the right");
        Assert.Equal(0, Count(surface, LeftHalf(onSwitch), Color.White));

        Rectangle offSwitch = SwitchBounds(off);
        Assert.Equal(0, Count(surface, offSwitch, s_accent));
        Assert.True(Count(surface, LeftHalf(offSwitch), s_offThumb) >= 20, "the thumb of the off switch is on the left");
        Assert.Equal(0, Count(surface, RightHalf(offSwitch), s_offThumb));

        Rectangle rightSwitch = SwitchBounds(right);
        Assert.InRange(rightSwitch.Right, right.Right - 2, right.Right);
        (Rectangle rightTrack, Rectangle text) = Adapter(right).GetLayout(Adapter(right).GetMetrics());
        Assert.True(text.Right <= rightTrack.Left, $"text {text}, switch {rightTrack}");
        Assert.True(Count(surface, rightSwitch, s_accent) >= 100, "the right switch is on");

        Rectangle ToForm(Control control, Rectangle r) => new(control.Left + r.X, control.Top + r.Y, r.Width, r.Height);
        Rectangle SwitchBounds(CheckBox checkBox) => ToForm(checkBox, Adapter(checkBox).GetLayout(Adapter(checkBox).GetMetrics()).Switch);
    }

    /// <summary>Every built-in theme draws a switch that is visible on the page and different on and off.</summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void EveryTheme_DrawsAVisibleSwitch_OnAndOff(string themeName)
    {
        Application.SetTheme(themeName);
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(200, 80) };
        CheckBox on = new() { Appearance = Appearance.ToggleSwitch, Checked = true, Text = string.Empty, Location = new Point(10, 10), Size = new Size(60, 30) };
        CheckBox off = new() { Appearance = Appearance.ToggleSwitch, Text = string.Empty, Location = new Point(100, 10), Size = new Size(60, 30) };
        form.Controls.AddRange([on, off]);
        form.Show();
        Bitmap surface = Snapshot(form, $"ToggleSwitch_{themeName}");

        Rectangle onSwitch = Adapter(on).GetLayout(Adapter(on).GetMetrics()).Switch;
        Color background = surface.GetPixel(on.Left + 1, on.Top + 1);
        int different = 0, visibleOn = 0, visibleOff = 0;
        for (int y = 0; y < onSwitch.Height; y++)
        {
            for (int x = 0; x < onSwitch.Width; x++)
            {
                Color a = surface.GetPixel(on.Left + onSwitch.X + x, on.Top + onSwitch.Y + y);
                Color b = surface.GetPixel(off.Left + onSwitch.X + x, off.Top + onSwitch.Y + y);
                different += Distance(a, b) > 40 ? 1 : 0;
                visibleOn += Distance(a, background) > 40 ? 1 : 0;
                visibleOff += Distance(b, background) > 25 ? 1 : 0;
            }
        }

        int area = onSwitch.Width * onSwitch.Height;
        Assert.True(different > area / 4, $"{different} of {area} pixels differ between on and off");
        Assert.True(visibleOn > area / 3, $"{visibleOn} of {area} pixels of the on switch stand out");
        Assert.True(visibleOff > area / 8, $"{visibleOff} of {area} pixels of the off switch stand out");
    }

    public static TheoryData<string> Themes => [.. Application.BuiltInThemes];

    /// <summary>Checking a radio button switch slides its thumb on, and the one of the button it unchecks off.</summary>
    [Fact]
    public void RadioButtons_SwitchEachOtherOff()
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(200, 80) };
        RadioButton first = new() { Appearance = Appearance.ToggleSwitch, Text = "First", Checked = true, Location = new Point(10, 10), AutoSize = true };
        RadioButton second = new() { Appearance = Appearance.ToggleSwitch, Text = "Second", Location = new Point(10, 40), AutoSize = true };
        form.Controls.AddRange([first, second]);
        form.Show();
        DoEvents();
        Assert.Equal(1, Adapter(first).Position);
        Assert.Equal(0, Adapter(second).Position);

        second.Checked = true;
        DoEvents();
        Assert.False(first.Checked);
        Assert.Equal(0, Adapter(first).Position);
        Assert.Equal(1, Adapter(second).Position);
    }

    [Fact]
    public void TheThumbSlides_WhenTheStateChanges()
    {
        HeadlessFrameClock clock = new();
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = clock;
        try
        {
            Application.SetTheme("windows11-light");
            AnimationSettings.ThemeAnimationsEnabled = false;
            using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(200, 80) };
            CheckBox checkBox = new() { Appearance = Appearance.ToggleSwitch, Text = "Slide", Location = new Point(10, 10), AutoSize = true };
            form.Controls.Add(checkBox);
            form.Show();
            DoEvents();

            // Without the theme animations the thumb jumps.
            checkBox.Checked = true;
            Assert.Equal(1, Adapter(checkBox).Position);
            checkBox.Checked = false;
            Assert.Equal(0, Adapter(checkBox).Position);

            // With them it slides in the duration of the theme (150 ms in windows11).
            AnimationSettings.ThemeAnimationsEnabled = true;
            checkBox.Checked = true;
            Assert.Equal(0, Adapter(checkBox).Position);
            clock.Advance(TimeSpan.FromMilliseconds(60));
            Assert.InRange(Adapter(checkBox).Position, 0.2, 0.9);
            clock.Advance(TimeSpan.FromMilliseconds(120));
            Assert.Equal(1, Adapter(checkBox).Position);

            // Turned back half-way, it goes back from where it is.
            checkBox.Checked = false;
            clock.Advance(TimeSpan.FromMilliseconds(60));
            double halfWay = Adapter(checkBox).Position;
            Assert.InRange(halfWay, 0.1, 0.8);
            checkBox.Checked = true;
            clock.Advance(TimeSpan.FromMilliseconds(16));
            Assert.InRange(Adapter(checkBox).Position, halfWay, 1);
            clock.Advance(TimeSpan.FromMilliseconds(200));
            Assert.Equal(1, Adapter(checkBox).Position);

            // Stopped by the application, the thumb is put where the state says.
            checkBox.Checked = false;
            clock.Advance(TimeSpan.FromMilliseconds(30));
            checkBox.StopAnimations();
            Assert.Equal(0, Adapter(checkBox).Position);
        }
        finally
        {
            Platform.AnimationClock = null;
            Platform.PrefersReducedMotion = true;
        }
    }

    private static NTToggleSwitchAdapter Adapter(ButtonBase control) => Assert.IsType<NTToggleSwitchAdapter>(control.Adapter);

    private static Rectangle LeftHalf(Rectangle r) => new(r.X, r.Y, r.Width / 2, r.Height);

    private static Rectangle RightHalf(Rectangle r) => new(r.X + (r.Width / 2), r.Y, r.Width - (r.Width / 2), r.Height);

    private static int Distance(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);

    private static int Count(Bitmap surface, Rectangle area, Color color)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(surface.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(surface.Width, area.Right); x++)
            {
                if (Distance(surface.GetPixel(x, y), color) <= 6)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    ///  A toggle switch shows its image next to the switch, placed by TextImageRelation, and AutoSize makes room for it
    ///  (dotnet/winforms#15265, #15292).
    /// </summary>
    [Theory]
    [InlineData(TextImageRelation.ImageBeforeText)]
    [InlineData(TextImageRelation.TextBeforeImage)]
    [InlineData(TextImageRelation.ImageAboveText)]
    [InlineData(TextImageRelation.TextAboveImage)]
    [InlineData(TextImageRelation.Overlay)]
    public void ToggleSwitch_ShowsItsImage(TextImageRelation relation)
    {
        using Bitmap image = new(20, 20);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.Clear(Color.Magenta);
        }

        using Form form = new() { VisualStylesMode = VisualStylesMode.Net11, ClientSize = new Size(300, 100), FormBorderStyle = FormBorderStyle.None };
        CheckBox plain = new() { Text = "Switch", Appearance = Appearance.ToggleSwitch, AutoSize = true, Location = new Point(10, 60) };
        CheckBox checkBox = new() { Text = "Switch", Appearance = Appearance.ToggleSwitch, AutoSize = true, Location = new Point(10, 5), Image = image, TextImageRelation = relation };
        form.Controls.Add(plain);
        form.Controls.Add(checkBox);
        form.Show();
        Bitmap surface = Snapshot(form, $"ToggleSwitch_Image_{relation}");

        Rectangle found = Rectangle.Empty;
        for (int y = checkBox.Top; y < checkBox.Bottom; y++)
        {
            for (int x = checkBox.Left; x < checkBox.Right; x++)
            {
                Color color = surface.GetPixel(x, y);
                if (color.R > 230 && color.G < 30 && color.B > 230)
                {
                    Rectangle pixel = new(x - checkBox.Left, y - checkBox.Top, 1, 1);
                    found = found.IsEmpty ? pixel : Rectangle.Union(found, pixel);
                }
            }
        }

        Assert.Equal(new Size(20, 20), found.Size);
        Assert.True(found.Left >= 26, $"{found}");
        bool beside = relation is TextImageRelation.ImageBeforeText or TextImageRelation.TextBeforeImage;
        bool stacked = relation is TextImageRelation.ImageAboveText or TextImageRelation.TextAboveImage;
        Assert.Equal(plain.Width + (beside ? 20 : 0), checkBox.Width);
        Assert.Equal(stacked ? plain.Height + 20 : 20, checkBox.Height, tolerance: 2);
        switch (relation)
        {
            case TextImageRelation.ImageBeforeText: Assert.True(found.Left < 40, $"{found}"); break;
            case TextImageRelation.TextBeforeImage: Assert.True(found.Right >= checkBox.Width - 2, $"{found}"); break;
            case TextImageRelation.ImageAboveText: Assert.True(found.Top <= 1, $"{found}"); break;
            case TextImageRelation.TextAboveImage: Assert.True(found.Bottom >= checkBox.Height - 1, $"{found}"); break;
        }
    }
}
