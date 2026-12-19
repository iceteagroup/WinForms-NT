// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class UpDownTests : HeadlessTest
{
    private static Form CreateForm(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(240, 120), BackColor = SystemColors.Control };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static Point Center(Form form, Control control, Rectangle rect)
        => form.PointToClient(control.PointToScreen(new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2)));

    [Fact]
    public void NumericUpDown_ArrowKeysAndButtons_ChangeTheValue()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10), Minimum = 0, Maximum = 10, Increment = 2 };
        Form form = CreateForm(upDown);
        using (form)
        {
            List<decimal> values = [];
            upDown.ValueChanged += (s, e) => values.Add(upDown.Value);
            upDown.Focus();
            Assert.True(upDown.Focused);
            Assert.True(upDown.TextBox.Focused);

            WindowOf(form).KeyPress(Keys.Up);
            WindowOf(form).KeyPress(Keys.Up);
            Assert.Equal(4, upDown.Value);
            Assert.Equal("4", upDown.Text);

            WindowOf(form).KeyPress(Keys.Down);
            Assert.Equal(2, upDown.Value);

            // The spin buttons: upper half increments, lower half decrements.
            Control buttons = upDown.UpDownButtonsInternal;
            Point up = Center(form, buttons, new Rectangle(0, 0, buttons.Width, buttons.Height / 2));
            Point down = Center(form, buttons, new Rectangle(0, buttons.Height / 2, buttons.Width, buttons.Height / 2));
            WindowOf(form).Click(up.X, up.Y);
            Assert.Equal(4, upDown.Value);
            WindowOf(form).Click(down.X, down.Y);
            WindowOf(form).Click(down.X, down.Y);
            WindowOf(form).Click(down.X, down.Y);
            Assert.Equal(0, upDown.Value);

            // Clamped to Maximum.
            for (int i = 0; i < 10; i++)
            {
                upDown.UpButton();
            }

            Assert.Equal(10, upDown.Value);
            Assert.Equal([2, 4, 2, 4, 2, 0, 2, 4, 6, 8, 10], values);
        }
    }

    [Fact]
    public void NumericUpDown_TypedText_IsParsedOnValidation()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10), Maximum = 1000, DecimalPlaces = 2, ThousandsSeparator = false };
        TextBox other = new() { Location = new Point(10, 60) };
        Form form = CreateForm(upDown, other);
        using (form)
        {
            upDown.Focus();
            upDown.Select(0, upDown.Text.Length);
            WindowOf(form).Type("12.5");
            Assert.Equal("12.5", upDown.TextBox.Text);

            // Enter validates the typed text.
            WindowOf(form).KeyPress(Keys.Enter);
            Assert.Equal(12.5m, upDown.Value);
            Assert.Equal("12.50", upDown.Text);

            // Letters are rejected by the NumericUpDown KeyPress handler.
            upDown.Select(0, upDown.Text.Length);
            WindowOf(form).Type("ab9");
            Assert.Equal("9", upDown.TextBox.Text);

            // Leaving the control validates as well; out of range values are clamped.
            upDown.Select(0, upDown.Text.Length);
            WindowOf(form).Type("5000");
            other.Focus();
            Assert.Equal(1000, upDown.Value);
        }
    }

    [Fact]
    public void NumericUpDown_Formats_HexadecimalAndThousands()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10), Maximum = 100000, Value = 12345, ThousandsSeparator = true };
        Form form = CreateForm(upDown);
        using (form)
        {
            Assert.Equal(12345.ToString("N0", Globalization.CultureInfo.CurrentCulture), upDown.Text);
            upDown.ThousandsSeparator = false;
            upDown.Hexadecimal = true;
            Assert.Equal("3039", upDown.Text);
        }
    }

    [Fact]
    public void NumericUpDown_Accelerations()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10), Maximum = 1000 };
        upDown.Accelerations.Add(new NumericUpDownAcceleration(2, 5));
        upDown.Accelerations.Add(new NumericUpDownAcceleration(0, 50));
        Assert.Equal(2, upDown.Accelerations.Count);
        Assert.Equal(0, upDown.Accelerations[0].Seconds);
        Assert.Equal(2, upDown.Accelerations[1].Seconds);
        Form form = CreateForm(upDown);
        using (form)
        {
            upDown.UpButton();
            Assert.Equal(1, upDown.Value);
        }
    }

    [Fact]
    public void NumericUpDown_MouseWheel_Spins()
    {
        NumericUpDown upDown = new() { Location = new Point(10, 10) };
        Form form = CreateForm(upDown);
        using (form)
        {
            upDown.Focus();
            Point p = form.PointToClient(upDown.TextBox.PointToScreen(new Point(5, 5)));
            // One notch spins SystemInformation.MouseWheelScrollLines steps, like Windows Forms.
            WindowOf(form).Wheel(p.X, p.Y, 120);
            Assert.Equal(SystemInformation.MouseWheelScrollLines, upDown.Value);
            WindowOf(form).Wheel(p.X, p.Y, -240);
            Assert.Equal(0, upDown.Value);
        }
    }

    [Fact]
    public void DomainUpDown_SpinsThroughItems_AndMatchesTypedText()
    {
        DomainUpDown upDown = new() { Location = new Point(10, 10) };
        upDown.Items.AddRange(new[] { "Apple", "Banana", "Cherry" });
        Form form = CreateForm(upDown);
        using (form)
        {
            int changed = 0;
            upDown.SelectedItemChanged += (s, e) => changed++;
            upDown.SelectedIndex = 0;
            Assert.Equal("Apple", upDown.Text);

            upDown.Focus();
            WindowOf(form).KeyPress(Keys.Down);
            Assert.Equal("Banana", upDown.Text);
            Assert.Equal(1, upDown.SelectedIndex);
            WindowOf(form).KeyPress(Keys.Up);
            WindowOf(form).KeyPress(Keys.Up);
            Assert.Equal("Apple", upDown.Text);

            upDown.Wrap = true;
            WindowOf(form).KeyPress(Keys.Up);
            Assert.Equal("Cherry", upDown.Text);
            Assert.True(changed >= 4);

            // ReadOnly: typing selects the item starting with the character.
            upDown.ReadOnly = true;
            WindowOf(form).Type("b");
            Assert.Equal("Banana", upDown.Text);
        }
    }

    [Fact]
    public void Visuals()
    {
        NumericUpDown numeric = new() { Location = new Point(10, 10), Value = 42 };
        DomainUpDown domain = new() { Location = new Point(10, 45), Text = "Domain" };
        NumericUpDown disabled = new() { Location = new Point(10, 80), Value = 7, Enabled = false };
        Form form = CreateForm(numeric, domain, disabled);
        using (form)
        {
            Assert.Equal(numeric.Font.Height + 7, numeric.Height);
            numeric.Focus();
            Bitmap surface = Snapshot(form, "UpDown");
            Assert.Equal(NTTheme.ControlBorderFocused.ToArgb(), surface.GetPixel(numeric.Left + 30, numeric.Top).ToArgb());
            Assert.Equal(NTTheme.ControlBorder.ToArgb(), surface.GetPixel(domain.Left + 30, domain.Top).ToArgb());
        }
    }

    /// <summary>
    ///  The spin buttons reach the border on whole device pixels at every scale, as Windows lays them out: their frame
    ///  right inside the border at the top and the right, and at the bottom too, or after a row of the back color when
    ///  they are an odd number of device pixels high. Laid out in logical units, the band between the buttons and the
    ///  border (1.25 to 1.75 device pixels at fractional scales) was filled with the back color, white lines around the
    ///  buttons; and at 175 % the up-down control and the buttons (moved by less than a device pixel) each drew a right
    ///  frame, a column apart.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    public void SpinButtons_ReachTheBorder_OnWholeDevicePixels(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        NumericUpDown upDown = new() { Location = new Point(14, 15), Width = 86, Value = 12, BackColor = Color.White };
        Form form = CreateForm(upDown);
        using (form)
        {
            Bitmap surface = Snapshot(form, $"UpDown_SpinButtons_{scale}");

            // The device pixels of the control: those whose centers are inside its logical bounds.
            Rectangle window = WindowOf(form).Bounds;
            Point screen = upDown.PointToScreen(Point.Empty);
            static int Edge(float v) => (int)MathF.Ceiling(v - 0.5f - 1e-4f);
            int right = Edge((screen.X - window.X + upDown.Width) * scale);
            int top = Edge((screen.Y - window.Y) * scale), bottom = Edge((screen.Y - window.Y + upDown.Height) * scale);
            int stroke = scale >= 2f ? 2 : 1;
            NTThemeDefinition theme = NTTheme.Current;
            NTPartStyle style = NTVisualStyles.GetStyle("SPIN", 1, 1);
            int frame = theme.ParseColor(style.Border)!.Value.ToArgb();
            int fill = theme.ParseColor(style.Fill)!.Value.ToArgb();
            int back = Color.White.ToArgb();

            // The right frame, through the middle of the up button: inside the border, one stroke wide.
            Control buttons = upDown.UpDownButtonsInternal;
            int y = Edge((buttons.PointToScreen(Point.Empty).Y - window.Y + (buttons.Height / 4f)) * scale);
            for (int i = 0; i < stroke; i++)
            {
                Assert.Equal(frame, surface.GetPixel(right - stroke - 1 - i, y).ToArgb());
            }

            Assert.Equal(fill, surface.GetPixel(right - (2 * stroke) - 1, y).ToArgb());

            // The top and bottom frames, beside the arrows.
            int x = right - (2 * stroke) - 2;
            for (int i = 0; i < stroke; i++)
            {
                Assert.Equal(frame, surface.GetPixel(x, top + stroke + i).ToArgb());
            }

            Assert.Equal(fill, surface.GetPixel(x, top + (2 * stroke)).ToArgb());
            int last = bottom - stroke - 1;
            if (surface.GetPixel(x, last).ToArgb() == back)
            {
                // The row under buttons of an odd height (in device pixels), as Windows.
                int height = bottom - top - (2 * stroke);
                Assert.True(height % 2 != 0, $"A row of the back color under buttons {height} device pixels high.");
                last--;
            }

            for (int i = 0; i < stroke; i++)
            {
                Assert.Equal(frame, surface.GetPixel(x, last - i).ToArgb());
            }

            Assert.Equal(fill, surface.GetPixel(x, last - stroke).ToArgb());
        }
    }
}
