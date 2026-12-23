// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class GroupBoxTests : HeadlessTest
{
    private static Form CreateForm()
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(440, 140),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    [Fact]
    public void Defaults_And_DisplayRectangle()
    {
        using GroupBox box = new() { Text = "Options" };
        Assert.Equal(new Size(200, 100), box.Size);
        Assert.Equal(new Padding(3), box.Padding);
        Assert.Equal(FlatStyle.Standard, box.FlatStyle);
        Assert.False(box.TabStop);

        // The caption reserves the font height at the top.
        Rectangle display = box.DisplayRectangle;
        Assert.Equal(3, display.X);
        Assert.True(display.Y >= box.Font.Height, display.ToString());
        Assert.Equal(200 - 6, display.Width);
    }

    [Fact]
    public void Paints_ThemedFrame_AndCaption_InEveryFlatStyle()
    {
        using Form form = CreateForm();
        GroupBox standard = new() { Bounds = new Rectangle(10, 10, 100, 80), Text = "Standard" };
        GroupBox flat = new() { Bounds = new Rectangle(115, 10, 100, 80), Text = "Flat", FlatStyle = FlatStyle.Flat };
        GroupBox system = new() { Bounds = new Rectangle(220, 10, 100, 80), Text = "System", FlatStyle = FlatStyle.System };
        GroupBox disabled = new() { Bounds = new Rectangle(325, 10, 100, 80), Text = "Disabled", Enabled = false };
        form.Controls.AddRange([standard, flat, system, disabled]);
        form.Show();
        Bitmap s = Snapshot(form, "GroupBox_Styles");

        int border = NTTheme.Get("GroupBox.Border").ToArgb();
        foreach (GroupBox box in new[] { standard, flat, system, disabled })
        {
            // The frame: left and bottom edges, and the top edge right of the caption.
            Assert.Equal(border, s.GetPixel(box.Left, box.Top + 40).ToArgb());
            Assert.Equal(border, s.GetPixel(box.Left + 50, box.Bottom - 1).ToArgb());
            Assert.Equal(border, s.GetPixel(box.Right - 1, box.Top + 40).ToArgb());

            // The caption is drawn over the top edge.
            int ink = 0;
            for (int x = box.Left + 6; x < box.Left + 40; x++)
            {
                for (int y = box.Top; y < box.Top + 16; y++)
                {
                    Color c = s.GetPixel(x, y);
                    if (c.R < 200)
                    {
                        ink++;
                    }
                }
            }

            Assert.True(ink > 15, $"{box.Text}: {ink}");
        }

        Assert.False(system.NTPaintFailed);
    }

    [Fact]
    public void Mnemonic_FocusesTheFirstChild()
    {
        using Form form = CreateForm();
        TextBox outside = new() { Location = new Point(250, 10) };
        GroupBox box = new() { Bounds = new Rectangle(10, 10, 200, 100), Text = "&Group" };
        TextBox inner = new() { Location = new Point(10, 30) };
        box.Controls.Add(inner);
        form.Controls.AddRange([outside, box]);
        form.Show();
        outside.Focus();
        DoEvents();

        WindowOf(form).KeyPress(Keys.Alt | Keys.G);
        DoEvents();
        Assert.True(inner.Focused);
    }

    [Fact]
    public void AutoSize_GrowsAroundTheChildren()
    {
        using Form form = CreateForm();
        GroupBox box = new() { Location = new Point(10, 10), Text = "Auto", AutoSize = true };
        Panel child = new() { Bounds = new Rectangle(10, 30, 250, 60) };
        box.Controls.Add(child);
        form.Controls.Add(box);
        form.Show();
        DoEvents();

        Assert.True(box.Width >= child.Right + box.Padding.Right, box.Size.ToString());
        Assert.True(box.Height >= child.Bottom + box.Padding.Bottom, box.Size.ToString());
    }

    [Fact]
    public void ForeColor_OfTheParent_PaintsTheText()
    {
        static int RedPixels(Action<Form, GroupBox> setColor)
        {
            using Form form = new();
            GroupBox box = new() { Text = "HELLO", Size = new Size(200, 60) };
            form.Controls.Add(box);
            setColor(form, box);
            form.Show();
            DoEvents();
            using Bitmap bitmap = new(box.Width, box.Height);
            box.DrawToBitmap(bitmap, new Rectangle(Point.Empty, box.Size));
            int count = 0;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    count += pixel.R > pixel.G + 80 ? 1 : 0;
                }
            }

            return count;
        }

        int own = RedPixels((_, box) => box.ForeColor = Color.Red);
        Assert.True(own > 0);
        Assert.Equal(own, RedPixels((form, _) => form.ForeColor = Color.Red));
        Assert.Equal(0, RedPixels((_, _) => { }));
    }
}
