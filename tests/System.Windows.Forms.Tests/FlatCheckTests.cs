// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="FlatStyle.Flat"/> and <see cref="FlatStyle.Popup"/> check boxes and radio buttons drawn with the theme's
///  check box and radio button (CheckableControlBaseAdapter.DrawThemedFlatCheck) at the size of the flat check, so
///  the layout of upstream is kept: the theme's colors (the accent fill of bootstrap), and in classic a flat box in the
///  frame color instead of the sunken 3D edge. An application that sets the ForeColor keeps the classic flat drawing.
/// </summary>
public class FlatCheckTests : HeadlessTest
{
    private static readonly Color s_bootstrapPrimary = Color.FromArgb(0x0D, 0x6E, 0xFD);
    private static readonly Color s_classicShadow = Color.FromArgb(0x80, 0x80, 0x80);

    [Theory]
    [InlineData(FlatStyle.Flat)]
    [InlineData(FlatStyle.Popup)]
    public void FlatAndPopup_AreDrawnWithTheThemesColors(FlatStyle flatStyle)
    {
        Application.SetTheme("bootstrap-light");
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(300, 120) };
        CheckBox checkBox = new() { Text = "Check", FlatStyle = flatStyle, Checked = true, Location = new Point(10, 10), AutoSize = true };
        RadioButton radioButton = new() { Text = "Radio", FlatStyle = flatStyle, Checked = true, Location = new Point(10, 40), AutoSize = true };
        CheckBox custom = new() { Text = "Red", FlatStyle = flatStyle, Checked = true, ForeColor = Color.Red, Location = new Point(10, 70), AutoSize = true };
        form.Controls.AddRange([checkBox, radioButton, custom]);
        form.Show();
        Bitmap surface = Snapshot(form, $"FlatCheck_{flatStyle}");

        Assert.True(Count(surface, CheckArea(checkBox), s_bootstrapPrimary) >= 40, $"{Count(surface, CheckArea(checkBox), s_bootstrapPrimary)} primary pixels in the check box");
        Assert.True(Count(surface, CheckArea(radioButton), s_bootstrapPrimary) >= 40, $"{Count(surface, CheckArea(radioButton), s_bootstrapPrimary)} primary pixels in the radio button");

        // The application's ForeColor: the classic flat check, in red.
        Assert.Equal(0, Count(surface, CheckArea(custom), s_bootstrapPrimary));
        Rectangle red = CheckArea(custom);
        int reddish = 0;
        for (int y = red.Top; y < red.Bottom; y++)
        {
            for (int x = red.Left; x < red.Right; x++)
            {
                Color pixel = surface.GetPixel(x, y);
                reddish += pixel.R - Math.Max(pixel.G, pixel.B) > 80 ? 1 : 0;
            }
        }

        Assert.True(reddish >= 5, $"{reddish} red pixels in the classic check");
    }

    /// <summary>The layout is upstream's: theming the flat check does not change the preferred size.</summary>
    [Theory]
    [InlineData(FlatStyle.Flat)]
    [InlineData(FlatStyle.Popup)]
    public void FlatAndPopup_KeepTheirPreferredSize(FlatStyle flatStyle)
    {
        Application.SetTheme("bootstrap-light");
        using CheckBox themed = new() { Text = "Check", FlatStyle = flatStyle };
        using CheckBox classic = new() { Text = "Check", FlatStyle = flatStyle, ForeColor = Color.Black };
        Assert.True(themed.Adapter is ButtonInternal.CheckableControlBaseAdapter { UsesThemedFlatCheck: true });
        Assert.True(classic.Adapter is ButtonInternal.CheckableControlBaseAdapter { UsesThemedFlatCheck: false });
        Assert.Equal(classic.GetPreferredSize(Size.Empty), themed.GetPreferredSize(Size.Empty));
    }

    /// <summary>classic: the Flat check box is a flat box in the frame color, the standard one keeps its sunken edge.</summary>
    [Fact]
    public void Classic_FlatCheckBox_IsFlat()
    {
        Application.SetTheme("classic");
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(300, 80) };
        CheckBox flat = new() { Text = "Flat", FlatStyle = FlatStyle.Flat, Location = new Point(10, 10), AutoSize = true };
        CheckBox standard = new() { Text = "Standard", Location = new Point(10, 40), AutoSize = true };
        form.Controls.AddRange([flat, standard]);
        form.Show();
        Bitmap surface = Snapshot(form, "FlatCheck_classic");

        Assert.Equal(0, Count(surface, CheckArea(flat), s_classicShadow));
        Assert.True(Count(surface, CheckArea(flat), Color.Black) >= 30, $"{Count(surface, CheckArea(flat), Color.Black)} frame pixels");
        Assert.True(Count(surface, CheckArea(standard), s_classicShadow) >= 10, "the standard check box keeps its sunken edge");
    }

    private static Rectangle CheckArea(ButtonBase control)
    {
        Rectangle check = control.Adapter.CommonLayout().Layout().CheckBounds;
        check.Inflate(2, 2);
        check.Offset(control.Location);
        return check;
    }

    private static int Count(Bitmap surface, Rectangle area, Color color)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(surface.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(surface.Width, area.Right); x++)
            {
                Color pixel = surface.GetPixel(x, y);
                if (Math.Abs(pixel.R - color.R) + Math.Abs(pixel.G - color.G) + Math.Abs(pixel.B - color.B) <= 12)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
