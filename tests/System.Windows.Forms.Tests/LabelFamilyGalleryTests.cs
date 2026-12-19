// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>Labels, links, group boxes, progress bars, track bars and error icons in the light and dark themes.</summary>
public class LabelFamilyGalleryTests : HeadlessTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Gallery(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            using Form form = new()
            {
                FormBorderStyle = FormBorderStyle.FixedSingle,
                ClientSize = new Size(480, 300),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(50, 50),
                Text = "Labels and indicators",
            };

            GroupBox group = new() { Bounds = new Rectangle(10, 10, 220, 150), Text = "&Account" };
            Label name = new() { Location = new Point(12, 28), AutoSize = true, Text = "&Name:" };
            TextBox nameBox = new() { Bounds = new Rectangle(70, 25, 120, 23) };
            Label sunken = new() { Bounds = new Rectangle(12, 60, 190, 22), Text = "Fixed3D, MiddleCenter", BorderStyle = BorderStyle.Fixed3D, TextAlign = ContentAlignment.MiddleCenter };
            Label ellipsis = new() { Bounds = new Rectangle(12, 90, 190, 20), Text = "A label with AutoEllipsis and a long text", AutoEllipsis = true };
            LinkLabel link = new() { Location = new Point(12, 118), AutoSize = true, Text = "Read the terms and the privacy policy" };
            link.Links.Clear();
            link.Links.Add(9, 5);
            link.Links.Add(23, 14);
            link.Links[1].Visited = true;
            group.Controls.AddRange([name, nameBox, sunken, ellipsis, link]);

            GroupBox system = new() { Bounds = new Rectangle(240, 10, 230, 150), Text = "FlatStyle.System", FlatStyle = FlatStyle.System };
            Label systemLabel = new() { Bounds = new Rectangle(10, 25, 200, 40), Text = "A system label wraps its text on several lines", FlatStyle = FlatStyle.System };
            Label disabled = new() { Location = new Point(10, 75), AutoSize = true, Text = "Disabled label", Enabled = false };
            Label single = new() { Bounds = new Rectangle(10, 100, 200, 30), Text = "FixedSingle, BottomRight", BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.BottomRight };
            system.Controls.AddRange([systemLabel, disabled, single]);

            ProgressBar blocks = new() { Bounds = new Rectangle(10, 175, 220, 20), Value = 60 };
            ProgressBar marquee = new() { Bounds = new Rectangle(10, 205, 220, 20), Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0 };
            TrackBar track = new() { Location = new Point(240, 170), Width = 230, Value = 4 };
            TrackBar both = new() { Location = new Point(240, 220), Width = 230, Value = 7, TickStyle = TickStyle.Both, Maximum = 20, TickFrequency = 2 };
            form.Controls.AddRange([group, system, blocks, marquee, track, both]);
            form.Show();

            using ErrorProvider errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
            errors.SetError(nameBox, "The name is required.");

            Bitmap s = Snapshot(form, dark ? "LabelFamily_Dark" : "LabelFamily_Light");
            Assert.False(name.NTPaintFailed || link.NTPaintFailed || group.NTPaintFailed || system.NTPaintFailed || blocks.NTPaintFailed || track.NTPaintFailed);

            Color back = NTTheme.Get(KnownColor.Control);
            Point client = form.PointToScreen(Point.Empty);
            Point origin = new(client.X - form.Location.X, client.Y - form.Location.Y);
            Assert.Equal(back.ToArgb(), s.GetPixel(origin.X + 5, origin.Y + 290).ToArgb());
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }
}
