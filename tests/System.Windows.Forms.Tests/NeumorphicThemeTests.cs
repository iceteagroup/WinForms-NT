// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms.Tests;

/// <summary>The neumorphic themes, and the soft shadows of part styles they are made of.</summary>
public class NeumorphicThemeTests : HeadlessTest
{
    private static double Luminance(Color c)
    {
        static double Channel(int v)
        {
            double s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void TextContrast_IsAA(string name)
    {
        NTThemeDefinition theme = NTTheme.GetBuiltInTheme(name)!;
        (string Text, string Back)[] pairs =
        [
            ("ControlText", "Control"), ("WindowText", "Window"), ("GrayText", "Control"), ("GrayText", "Window"),
            ("HotTrack", "Control"), ("HighlightText", "Highlight"), ("InfoText", "Info"), ("MenuText", "Menu.Fill"),
            ("InactiveCaptionText", "InactiveCaption"), ("MutedText", "Control"),
            ("Button.Text", "Button.Face"), ("Button.Text", "Button.HotFace"), ("Button.Text", "Button.PressedFace"),
            ("Button.DefaultText", "Button.DefaultFace"), ("Button.DefaultText", "Button.DefaultHotFace"),
            ("Tab.Text", "Control"), ("Tab.SelectedText", "Tab.SelectedFace"), ("Header.Text", "Window"),
            ("Header.Text", "Header.PressedFace"), ("Item.SelectedText", "Item.SelectedFace"),
            ("Item.SelectedText", "Item.SelectedNoFocusFace"), ("Menu.HotText", "Menu.HotFace"),
            ("ChipLabel.Primary", "ChipLabel.PrimarySoft"), ("ChipLabel.Success", "ChipLabel.SuccessSoft"),
            ("ChipLabel.Warning", "ChipLabel.WarningSoft"), ("ChipLabel.Danger", "ChipLabel.DangerSoft"),
            ("ChipLabel.Neutral", "ChipLabel.NeutralSoft"), ("SegmentedButton.Text", "SegmentedButton.Track"),
            ("Stepper.Text", "Control"),
        ];
        foreach ((string text, string back) in pairs)
        {
            double contrast = Contrast(theme.ParseColor("@" + text)!.Value, theme.ParseColor("@" + back)!.Value);
            Assert.True(contrast >= 4.5, $"{name}: {text} on {back} is {contrast:0.00}:1");
        }

        // White text on the filled accent.
        Assert.True(Contrast(Color.White, theme.ParseColor("@ChipLabel.PrimaryFilled")!.Value) >= 4.5);
    }

    [Theory]
    [InlineData("neumorphic-light")]
    [InlineData("neumorphic-dark")]
    public void Button_IsRaised_PressedIsInset(string name)
    {
        Application.SetTheme(name);
        using Form form = new() { ClientSize = new Size(300, 60), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        Button raised = new() { Bounds = new Rectangle(10, 10, 100, 32), TabStop = false };
        CheckBox pressed = new() { Appearance = Appearance.Button, Checked = true, Bounds = new Rectangle(150, 10, 100, 32), TabStop = false };
        form.Controls.AddRange([raised, pressed]);
        form.Show();
        using Bitmap image = Snapshot(form, "Neumorphic_Buttons_" + name);
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        double At(int x, int y) => Luminance(image.GetPixel(origin.X + x, origin.Y + y));
        double surface = At(130, 26);

        // Raised: light above the button, shade below it.
        Assert.True(At(60, 9) > surface, "light above");
        Assert.True(At(60, 44) < surface, "shade below");

        // Inset: shade inside the top edge, lighter at the bottom edge.
        Assert.True(At(200, 13) < At(200, 26), "shade inside the top");
        Assert.True(At(200, 36) > At(200, 26), "light inside the bottom");
    }

    [Fact]
    public void Well_StaysInPlace_WhenTheContentScrolls()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(260, 160), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        ListBox list = new() { Bounds = new Rectangle(10, 10, 220, 130), IntegralHeight = false };
        for (int i = 0; i < 100; i++)
        {
            list.Items.Add(string.Empty);
        }

        form.Controls.Add(list);
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        Rectangle edge = new(origin.X + 10, origin.Y + 10, 60, 130);
        using Bitmap before = Snapshot(form, "Neumorphic_Well");
        Assert.True(Luminance(before.GetPixel(edge.X + 30, edge.Y + 1)) < Luminance(before.GetPixel(edge.X + 30, edge.Y + 60)), "shade");

        // The corner outside of the well has the color of the form.
        Assert.Equal(before.GetPixel(edge.X - 5, edge.Y), before.GetPixel(edge.X, edge.Y));

        list.TopIndex = 3;
        list.TopIndex = 17;
        using Bitmap after = Snapshot(form, "Neumorphic_Well_Scrolled");
        for (int y = edge.Top; y < edge.Bottom; y++)
        {
            for (int x = edge.Left; x < edge.Right; x++)
            {
                Assert.True(before.GetPixel(x, y) == after.GetPixel(x, y), $"{x - edge.X},{y - edge.Y}");
            }
        }
    }

    [Fact]
    public void RaisedShadow_ContinuesAroundTheControl_AndFollowsIt()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(300, 160), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };

        // In a container as small as the button: the shadow leaves it.
        Panel row = new() { Bounds = new Rectangle(30, 30, 100, 32) };
        Button button = new() { Dock = DockStyle.Fill, TabStop = false };
        row.Controls.Add(button);
        form.Controls.Add(row);
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        Color At(Bitmap image, int x, int y) => image.GetPixel(origin.X + x, origin.Y + y);

        using Bitmap raised = Snapshot(form, "Neumorphic_Halo");
        Color surface = At(raised, 250, 140), shade = At(raised, 80, 65);   // (the surface is painted on)
        Assert.True(Luminance(At(raised, 80, 28)) > Luminance(surface), "light above the row");
        Assert.True(Luminance(shade) < Luminance(surface), "shade below the row");

        // Flat when disabled.
        button.Enabled = false;
        using Bitmap disabled = Snapshot(form, "Neumorphic_Halo_Disabled");
        Assert.Equal(surface, At(disabled, 80, 28));
        Assert.Equal(surface, At(disabled, 80, 65));

        // Moved with its container: nothing stays where it was.
        button.Enabled = true;
        using Bitmap again = Snapshot(form, "Neumorphic_Halo_Enabled");
        Assert.Equal(shade, At(again, 80, 65));
        row.Location = new Point(150, 90);
        using Bitmap moved = Snapshot(form, "Neumorphic_Halo_Moved");
        Assert.Equal(surface, At(moved, 80, 28));
        Assert.Equal(surface, At(moved, 80, 65));
        Assert.Equal(shade, At(moved, 200, 125));

        row.Visible = false;
        using Bitmap hidden = Snapshot(form, "Neumorphic_Halo_Hidden");
        Assert.Equal(surface, At(hidden, 200, 125));
    }

    [Fact]
    public void ButtonThatPaintsItself_HasNoShadowAround()
    {
        Application.SetTheme("neumorphic-light");
        using Form form = new() { ClientSize = new Size(200, 100), StartPosition = FormStartPosition.Manual, Location = new Point(5, 5) };
        form.Controls.Add(new PaintedButton { Bounds = new Rectangle(30, 30, 100, 32) });
        form.Show();
        Point origin = form.PointToScreen(Point.Empty) - (Size)form.Location;
        using Bitmap image = Snapshot(form, "Neumorphic_Halo_OwnPaint");
        Assert.Equal(image.GetPixel(origin.X + 180, origin.Y + 90), image.GetPixel(origin.X + 80, origin.Y + 65));
    }

    private sealed class PaintedButton : Button
    {
        protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Color.Red);
    }

    [Fact]
    public void Shadows_AreInherited_AndRemovedWithAnEmptyList()
    {
        Application.SetTheme("neumorphic-dark");
        Assert.Equal(2, NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows!.Count);
        Assert.All(NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows!, s => Assert.False(s.Inner));
        Assert.All(NTVisualStyles.GetStyle("BUTTON", 1, 3).Shadows!, s => Assert.True(s.Inner));
        Assert.True(NTVisualStyles.GetStyle("BUTTON", 1, 4).Shadows is null or { Count: 0 });

        Application.SetTheme("react-light");
        Assert.True(NTVisualStyles.GetStyle("BUTTON", 1, 1).Shadows is null or { Count: 0 });
    }

    [Fact]
    public void Shadow_Parse_RejectsUnknownMembers()
    {
        using JsonDocument good = JsonDocument.Parse("""{ "inner": true, "x": 1, "y": -2.5, "blur": 3, "color": "#102030" }""");
        Assert.Equal(new NTShadow(true, 1, -2.5f, 3, "#102030"), NTShadow.Parse(good.RootElement));
        using JsonDocument bad = JsonDocument.Parse("""{ "spread": 1 }""");
        Assert.Throws<InvalidDataException>(() => NTShadow.Parse(bad.RootElement));
    }
}
