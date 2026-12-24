// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class ButtonTests : HeadlessTest
{
    private static Form CreateForm(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300) };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>The center of <paramref name="c"/> in the coordinates of its window (which include the form chrome).</summary>
    private static Point Center(Control c)
    {
        Point p = c.Parent!.PointToScreen(new Point(c.Left + c.Width / 2, c.Top + c.Height / 2));
        Form form = c.FindForm()!;
        return new Point(p.X - form.Left, p.Y - form.Top);
    }

    /// <summary>Shows a dialog; closes it after a few seconds if the test did not (so that a failure cannot hang).</summary>
    private static DialogResult ShowDialogWithWatchdog(Form dialog)
    {
        using Timer watchdog = new() { Interval = 5000 };
        watchdog.Tick += (s, e) =>
        {
            watchdog.Stop();
            dialog.DialogResult = DialogResult.Abort;
        };
        watchdog.Start();
        return dialog.ShowDialog();
    }

    private static void ClickOn(Control c)
    {
        Point p = Center(c);
        WindowOf(c.FindForm()!).Click(p.X, p.Y);
    }

    [Fact]
    public void Button_Click_RaisesClickOnce()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        using Form form = CreateForm(button);
        int clicks = 0;
        int mouseClicks = 0;
        button.Click += (s, e) => clicks++;
        button.MouseClick += (s, e) => mouseClicks++;

        ClickOn(button);

        Assert.Equal(1, clicks);
        Assert.Equal(1, mouseClicks);
        Assert.True(button.Focused);
    }

    [Fact]
    public void Button_ReleasedOutside_DoesNotClick_AndPopsUp()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        using Form form = CreateForm(button);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        HeadlessWindow w = WindowOf(form);

        w.MouseDown(20, 20);
        Assert.True(button.MouseIsDown);
        w.MouseMove(200, 200);
        Assert.False(button.MouseIsDown);
        Assert.True(button.MouseIsPressed);
        w.MouseUp(200, 200);

        Assert.Equal(0, clicks);
        Assert.False(button.MouseIsPressed);
    }

    [Fact]
    public void Button_RightClick_DoesNotClick()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        using Form form = CreateForm(button);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        WindowOf(form).Click(20, 20, MouseButtons.Right);
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Button_MouseEnterLeave_TracksHotState()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        using Form form = CreateForm(button);
        HeadlessWindow w = WindowOf(form);
        w.MouseMove(20, 20);
        Assert.True(button.MouseIsOver);
        w.MouseMove(200, 200);
        Assert.False(button.MouseIsOver);
    }

    [Fact]
    public void Button_Space_PressesAndClicksOnRelease()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        TextBox other = new() { Bounds = new Rectangle(10, 50, 75, 23) };
        using Form form = CreateForm(button, other);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        button.Focus();

        WindowOf(form).KeyPress(Keys.Space, " ");
        Assert.Equal(1, clicks);
        Assert.False(button.MouseIsDown);
    }

    [Fact]
    public void Button_Enter_ClicksTheFocusedButton()
    {
        Button a = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "A" };
        Button b = new() { Bounds = new Rectangle(100, 10, 75, 23), Text = "B" };
        using Form form = CreateForm(a, b);
        int clicksA = 0, clicksB = 0;
        a.Click += (s, e) => clicksA++;
        b.Click += (s, e) => clicksB++;
        form.AcceptButton = a;

        b.Focus();
        Assert.True(b.IsDefault);
        Assert.False(a.IsDefault);
        WindowOf(form).KeyPress(Keys.Enter);
        Assert.Equal((0, 1), (clicksA, clicksB));
    }

    [Fact]
    public void AcceptButton_IsDefault_AndEnterClicksIt()
    {
        Button ok = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK" };
        TextBox text = new() { Bounds = new Rectangle(10, 50, 100, 23) };
        using Form form = CreateForm(ok, text);
        int clicks = 0;
        ok.Click += (s, e) => clicks++;
        form.AcceptButton = ok;
        text.Focus();
        Assert.True(ok.IsDefault);

        WindowOf(form).KeyPress(Keys.Enter);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ShowDialog_EnterClicksAcceptButton_ReturnsItsDialogResult()
    {
        using Form dialog = CreateDialog(out Button ok, out _, out _);
        int clicks = 0;
        ok.Click += (s, e) => clicks++;
        dialog.Shown += (s, e) => dialog.BeginInvoke(() => WindowOf(dialog).KeyPress(Keys.Enter));

        DialogResult result = ShowDialogWithWatchdog(dialog);

        Assert.Equal(DialogResult.OK, result);
        Assert.Equal(1, clicks);
        Assert.False(dialog.Visible);
    }

    [Fact]
    public void ShowDialog_EscapeClicksCancelButton()
    {
        using Form dialog = CreateDialog(out _, out Button cancel, out _);
        int clicks = 0;
        cancel.Click += (s, e) => clicks++;
        dialog.Shown += (s, e) => dialog.BeginInvoke(() => WindowOf(dialog).KeyPress(Keys.Escape));

        Assert.Equal(DialogResult.Cancel, ShowDialogWithWatchdog(dialog));
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ShowDialog_ClickingAButtonWithDialogResult_ClosesTheDialog()
    {
        using Form dialog = CreateDialog(out _, out _, out Button retry);
        using Timer timer = new() { Interval = 10 };
        timer.Tick += (s, e) =>
        {
            timer.Stop();
            Point p = Center(retry);
            WindowOf(dialog).Click(p.X, p.Y);
        };
        dialog.Shown += (s, e) => timer.Start();

        Assert.Equal(DialogResult.Retry, ShowDialogWithWatchdog(dialog));
    }

    [Fact]
    public void ShowDialog_PerformClick_SetsTheDialogResult()
    {
        using Form dialog = CreateDialog(out Button ok, out _, out _);
        dialog.Shown += (s, e) => dialog.BeginInvoke(ok.PerformClick);
        Assert.Equal(DialogResult.OK, ShowDialogWithWatchdog(dialog));
    }

    private static Form CreateDialog(out Button ok, out Button cancel, out Button retry)
    {
        Form dialog = new() { ClientSize = new Size(300, 100), StartPosition = FormStartPosition.Manual, Location = new Point(50, 50) };
        ok = new() { Text = "OK", DialogResult = DialogResult.OK, Bounds = new Rectangle(10, 60, 75, 23) };
        cancel = new() { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(95, 60, 75, 23) };
        retry = new() { Text = "Retry", DialogResult = DialogResult.Retry, Bounds = new Rectangle(180, 60, 75, 23) };
        TextBox text = new() { Bounds = new Rectangle(10, 10, 200, 23), TabIndex = 0 };
        dialog.Controls.AddRange([text, ok, cancel, retry]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog;
    }

    [Fact]
    public void Button_Mnemonic_ClicksWithAlt()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "&Save" };
        TextBox text = new() { Bounds = new Rectangle(10, 50, 100, 23) };
        using Form form = CreateForm(button, text);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        text.Focus();

        WindowOf(form).KeyPress(Keys.S | Keys.Alt);
        Assert.Equal(1, clicks);

        button.UseMnemonic = false;
        WindowOf(form).KeyPress(Keys.S | Keys.Alt);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Button_Disabled_DoesNotClick()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK", Enabled = false };
        using Form form = CreateForm(button);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        ClickOn(button);
        button.PerformClick();
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void CheckBox_ClickToggles_AndThreeStateCycles()
    {
        CheckBox check = new() { Bounds = new Rectangle(10, 10, 120, 24), Text = "Check" };
        using Form form = CreateForm(check);
        List<CheckState> states = [];
        int checkedChanged = 0;
        check.CheckStateChanged += (s, e) => states.Add(check.CheckState);
        check.CheckedChanged += (s, e) => checkedChanged++;

        ClickOn(check);
        Assert.True(check.Checked);
        ClickOn(check);
        Assert.False(check.Checked);

        check.ThreeState = true;
        ClickOn(check);
        ClickOn(check);
        ClickOn(check);
        Assert.Equal(
            [CheckState.Checked, CheckState.Unchecked, CheckState.Checked, CheckState.Indeterminate, CheckState.Unchecked],
            states);

        // Checked -> Indeterminate does not change Checked.
        Assert.Equal(4, checkedChanged);
    }

    [Fact]
    public void CheckBox_AutoCheckFalse_DoesNotToggle()
    {
        CheckBox check = new() { Bounds = new Rectangle(10, 10, 120, 24), Text = "Check", AutoCheck = false };
        using Form form = CreateForm(check);
        int clicks = 0;
        check.Click += (s, e) => clicks++;
        ClickOn(check);
        Assert.Equal(1, clicks);
        Assert.False(check.Checked);
    }

    [Fact]
    public void CheckBox_SpaceToggles()
    {
        CheckBox check = new() { Bounds = new Rectangle(10, 10, 120, 24), Text = "Check" };
        using Form form = CreateForm(check);
        check.Focus();
        WindowOf(form).KeyPress(Keys.Space, " ");
        Assert.True(check.Checked);
        WindowOf(form).KeyPress(Keys.Space, " ");
        Assert.False(check.Checked);
    }

    [Fact]
    public void CheckBox_Mnemonic_FocusesAndToggles()
    {
        CheckBox check = new() { Bounds = new Rectangle(10, 10, 120, 24), Text = "&Bold" };
        TextBox text = new() { Bounds = new Rectangle(10, 50, 100, 23) };
        using Form form = CreateForm(check, text);
        text.Focus();
        WindowOf(form).KeyPress(Keys.B | Keys.Alt);
        Assert.True(check.Checked);
        Assert.True(check.Focused);
    }

    [Fact]
    public void RadioButtons_OnlyOneIsCheckedPerContainer()
    {
        RadioButton a = new() { Bounds = new Rectangle(10, 10, 100, 24), Text = "A", Checked = true };
        RadioButton b = new() { Bounds = new Rectangle(10, 40, 100, 24), Text = "B" };
        RadioButton c = new() { Bounds = new Rectangle(10, 70, 100, 24), Text = "C" };
        Panel panel = new() { Bounds = new Rectangle(150, 10, 200, 100) };
        RadioButton other = new() { Bounds = new Rectangle(10, 10, 100, 24), Text = "Other", Checked = true };
        panel.Controls.Add(other);
        using Form form = CreateForm(a, b, c, panel);

        ClickOn(b);
        Assert.Equal((false, true, false), (a.Checked, b.Checked, c.Checked));
        Assert.True(other.Checked);

        c.Checked = true;
        Assert.Equal((false, false, true), (a.Checked, b.Checked, c.Checked));
        Assert.True(c.TabStop);
        Assert.False(a.TabStop);
    }

    [Fact]
    public void RadioButtons_ArrowKeysMoveAndCheckWithinTheGroup()
    {
        RadioButton a = new() { Bounds = new Rectangle(10, 10, 100, 24), Text = "A", TabIndex = 0 };
        RadioButton b = new() { Bounds = new Rectangle(10, 40, 100, 24), Text = "B", TabIndex = 1 };
        RadioButton c = new() { Bounds = new Rectangle(10, 70, 100, 24), Text = "C", TabIndex = 2 };
        using Form form = CreateForm(a, b, c);
        a.Checked = true;
        a.Focus();

        WindowOf(form).KeyPress(Keys.Down);
        Assert.True(b.Focused);
        Assert.Equal((false, true, false), (a.Checked, b.Checked, c.Checked));

        WindowOf(form).KeyPress(Keys.Down);
        Assert.Equal((false, false, true), (a.Checked, b.Checked, c.Checked));

        // Wraps around.
        WindowOf(form).KeyPress(Keys.Down);
        Assert.True(a.Focused);
        Assert.True(a.Checked);

        WindowOf(form).KeyPress(Keys.Up);
        Assert.True(c.Checked);
    }

    [Fact]
    public void RadioButtons_TabEntersTheCheckedButton_WithoutChangingIt()
    {
        TextBox text = new() { Bounds = new Rectangle(10, 100, 100, 23), TabIndex = 0 };
        RadioButton a = new() { Bounds = new Rectangle(10, 10, 100, 24), Text = "A", TabIndex = 1 };
        RadioButton b = new() { Bounds = new Rectangle(10, 40, 100, 24), Text = "B", TabIndex = 2 };
        Button button = new() { Bounds = new Rectangle(150, 10, 75, 23), Text = "OK", TabIndex = 3 };
        using Form form = CreateForm(text, a, b, button);
        b.Checked = true;
        text.Focus();

        WindowOf(form).KeyPress(Keys.Tab);
        Assert.True(b.Focused);
        Assert.True(b.Checked);
        Assert.False(a.Checked);

        WindowOf(form).KeyPress(Keys.Tab);
        Assert.True(button.Focused);
    }

    [Fact]
    public void AutoSize_GrowsWithTheText()
    {
        Button button = new() { Location = new Point(10, 10), AutoSize = true, Text = "OK" };
        CheckBox check = new() { Location = new Point(10, 50), AutoSize = true, Text = "Short" };
        RadioButton radio = new() { Location = new Point(10, 80), AutoSize = true, Text = "Short" };
        using Form form = CreateForm(button, check, radio);

        // GrowOnly: never smaller than the default size (the height is the text height + 12).
        Assert.Equal(75, button.Width);
        Assert.Equal(button.Font.Height + 12, button.Height);
        int checkWidth = check.Width;
        int radioWidth = radio.Width;
        Assert.True(check.Height >= check.Font.Height + 2 && check.Height <= check.Font.Height + 7, $"check {check.Size}");
        Assert.True(radio.Height >= radio.Font.Height + 2 && radio.Height <= radio.Font.Height + 7, $"radio {radio.Size}");

        button.Text = "A much longer button text";
        check.Text = "A much longer check box text";
        radio.Text = "A much longer radio button text";
        DoEvents();
        Assert.True(button.Width > 75);
        Assert.True(check.Width > checkWidth);
        Assert.True(radio.Width > radioWidth);

        Size preferred = TextRenderer.MeasureText(button.Text, button.Font);
        Assert.True(button.Width >= preferred.Width && button.Width <= preferred.Width + 20, $"button {button.Size} text {preferred}");

        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.Text = "X";
        DoEvents();
        Assert.True(button.Width < 40);
    }

    [Fact]
    public void FlatStyleSystem_BehavesLikeStandard()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 23), Text = "OK", FlatStyle = FlatStyle.System };
        using Form form = CreateForm(button);
        int clicks = 0;
        button.Click += (s, e) => clicks++;
        ClickOn(button);
        Assert.Equal(1, clicks);

        Bitmap surface = Snapshot(form, "Button_System");
        Assert.NotEqual(surface.GetPixel(5, 5).ToArgb(), surface.GetPixel(10, 20).ToArgb());
    }

    [Fact]
    public void Button_ImageAndTextImageRelation()
    {
        using Bitmap image = new(16, 16);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.Clear(Color.Red);
        }

        Button button = new()
        {
            Bounds = new Rectangle(10, 10, 120, 40),
            Text = "Image",
            Image = image,
            TextImageRelation = TextImageRelation.ImageBeforeText,
        };
        using Form form = CreateForm(button);
        Bitmap surface = Snapshot(form, "Button_Image");
        int red = 0;
        for (int x = 10; x < 130; x++)
        {
            if (surface.GetPixel(x, 30).ToArgb() == Color.Red.ToArgb())
            {
                red++;
            }
        }

        Assert.Equal(16, red);
    }

    [Fact]
    public void Button_ImageList()
    {
        using ImageList list = new() { ImageSize = new Size(16, 16) };
        Bitmap blue = new(16, 16);
        using (Graphics g = Graphics.FromImage(blue))
        {
            g.Clear(Color.Blue);
        }

        list.Images.Add("blue", blue);
        Button button = new() { Bounds = new Rectangle(10, 10, 75, 30), ImageList = list, ImageKey = "blue" };
        using Form form = CreateForm(button);
        Assert.NotNull(button.Image);
        Bitmap surface = Snapshot(form, "Button_ImageList");
        Assert.Equal(Color.Blue.ToArgb(), surface.GetPixel(47, 25).ToArgb());
    }

    // ------------------------------------------------------------------------------------------------------
    // Snapshots
    // ------------------------------------------------------------------------------------------------------

    private enum VisualState
    {
        Normal,
        Hot,
        Pressed,
        Focused,
        Disabled,
    }

    private static readonly MethodInfo s_setFlag = typeof(ButtonBase).GetMethod("SetFlag", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static void SetState(ButtonBase button, VisualState state)
    {
        switch (state)
        {
            case VisualState.Hot:
                s_setFlag.Invoke(button, [0x0001, true]);
                break;
            case VisualState.Pressed:
                s_setFlag.Invoke(button, [0x0001, true]);
                s_setFlag.Invoke(button, [0x0002, true]);
                break;
            case VisualState.Disabled:
                button.Enabled = false;
                break;
        }
    }

    private static Form CreateGallery(out List<(ButtonBase Control, VisualState State)> focusList)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(710, 676), Font = new Font("Segoe UI", 9f) };
        focusList = [];
        int y = 6;
        foreach (FlatStyle style in Enum.GetValues<FlatStyle>())
        {
            int x = 10;
            foreach (VisualState state in Enum.GetValues<VisualState>())
            {
                Func<ButtonBase>[] factories =
                [
                    () => new Button { Text = state.ToString(), Size = new Size(120, 25) },
                    () => new CheckBox { Text = "Check", Size = new Size(120, 20), Checked = true },
                    () => new CheckBox { Text = "Mixed", Size = new Size(120, 20), CheckState = CheckState.Indeterminate },
                    () => new CheckBox { Text = "Unchecked", Size = new Size(120, 20) },
                    () => new RadioButton { Text = "Radio", Size = new Size(120, 20), Checked = true },
                    () => new RadioButton { Text = "Unchecked", Size = new Size(120, 20) },
                    () => new CheckBox { Text = "Toggle", Appearance = Appearance.Button, Size = new Size(120, 25), Checked = true },
                ];

                int cy = y;
                foreach (Func<ButtonBase> factory in factories)
                {
                    ButtonBase control = factory();
                    control.FlatStyle = style;
                    control.Location = new Point(x, cy);
                    control.TabStop = false;
                    form.Controls.Add(control);
                    SetState(control, state);
                    // (Focusing an unchecked radio button checks it, as on Windows.)
                    if (state == VisualState.Focused && control is not RadioButton { Checked: false })
                    {
                        focusList.Add((control, state));
                    }

                    cy += control.Height + 2;
                }

                x += 140;
            }

            y += 168;
        }

        return form;
    }

    private static void ShowGallery(string name, bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            using Form form = CreateGallery(out List<(ButtonBase Control, VisualState State)> focused);
            form.Show();
            DoEvents();

            // Show focus cues on all the "Focused" column (only one control can have the focus: paint each focused).
            WindowOf(form).KeyPress(Keys.Tab);
            foreach ((ButtonBase control, _) in focused)
            {
                control.TabStop = true;
                control.Focus();
                Assert.True(control.Focused);
                if (control is Button button)
                {
                    button.NotifyDefault(true);
                }

                DoEvents();
                Bitmap crop = new(control.Width, control.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(crop))
                {
                    g.DrawImage(WindowOf(form).Surface!, new Rectangle(0, 0, control.Width, control.Height), control.Bounds, GraphicsUnit.Pixel);
                }

                FocusedCaptures.Add((control.Bounds, crop));
            }

            Bitmap surface = Snapshot(form, name);
            using Bitmap composed = new(surface);
            using (Graphics g = Graphics.FromImage(composed))
            {
                foreach ((Rectangle bounds, Bitmap image) in FocusedCaptures)
                {
                    g.DrawImage(image, bounds.Location);
                    image.Dispose();
                }
            }

            FocusedCaptures.Clear();
            ImageListTests.Save(composed, name);
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    private static readonly List<(Rectangle, Bitmap)> FocusedCaptures = [];

    [Fact]
    public void Snapshot_AllFlatStylesAndStates_Light() => ShowGallery("Buttons_Light", dark: false);

    [Fact]
    public void Snapshot_AllFlatStylesAndStates_Dark() => ShowGallery("Buttons_Dark", dark: true);

    [Fact]
    public void Snapshot_UsesTheThemeForStandardButtons()
    {
        Button button = new() { Bounds = new Rectangle(10, 10, 100, 30), Text = "Themed" };
        using Form form = CreateForm(button);
        Bitmap surface = Snapshot(form, "Button_Themed");

        // The standard button is drawn by ButtonRenderer (the theme's BUTTON/PushButton part).
        using Bitmap expected = new(100, 30, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(expected))
        {
            g.Clear(NTTheme.Get(KnownColor.Control));
            // The only control of the form has the focus, so it is the default button.
            ButtonRenderer.DrawButton(g, new Rectangle(0, 0, 100, 30), Windows.Forms.VisualStyles.PushButtonState.Default);
        }

        foreach (Point p in new Point[] { new(1, 1), new(0, 15), new(5, 5), new(50, 0), new(99, 29), new(95, 25) })
        {
            Assert.True(
                expected.GetPixel(p.X, p.Y).ToArgb() == surface.GetPixel(10 + p.X, 10 + p.Y).ToArgb(),
                $"{p}: {expected.GetPixel(p.X, p.Y)} != {surface.GetPixel(10 + p.X, 10 + p.Y)}");
        }
    }

    /// <summary>
    ///  With AutoEllipsis the tooltip with the whole text is only for a text that is cut (dotnet/winforms#5527). The
    ///  button compared its size with its preferred size, which is higher than its default height: the default button
    ///  always had the tooltip.
    /// </summary>
    [Theory]
    [InlineData(FlatStyle.Standard, "button1", 75, false, false)]
    [InlineData(FlatStyle.Flat, "button1", 75, false, false)]
    [InlineData(FlatStyle.System, "button1", 75, false, false)]
    [InlineData(FlatStyle.Standard, "A text that is too long", 75, true, false)]
    [InlineData(FlatStyle.Flat, "A text that is too long", 75, true, false)]
    [InlineData(FlatStyle.Standard, "Unbreakabletextwithoutspaces", 75, true, false)]
    [InlineData(FlatStyle.Standard, "A text that is too long", 200, false, false)]
    [InlineData(FlatStyle.Standard, "button1", 75, false, true)]
    [InlineData(FlatStyle.Flat, "button1", 75, false, true)]
    [InlineData(FlatStyle.System, "button1", 75, false, true)]
    [InlineData(FlatStyle.Standard, "A text that is too long", 75, true, true)]
    [InlineData(FlatStyle.Flat, "A text that is too long", 75, true, true)]
    [InlineData(FlatStyle.Standard, "Unbreakabletextwithoutspaces", 75, true, true)]
    [InlineData(FlatStyle.Standard, "A text that is too long", 200, false, true)]
    public void AutoEllipsis_ShowsTheToolTipOnlyForACutText(FlatStyle flatStyle, string text, int width, bool expected, bool compatibleTextRendering)
    {
        using Form form = new();
        Button button = new() { Text = text, AutoEllipsis = true, FlatStyle = flatStyle, UseCompatibleTextRendering = compatibleTextRendering, Size = new Size(width, 23) };
        form.Controls.Add(button);
        form.Show();
        button.Refresh();
        DoEvents();

        Assert.Equal(expected, button.ShowToolTip);
    }

    /// <summary>The text of a toggle switch only has the space next to the switch.</summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(60, true)]
    public void AutoEllipsis_ShowsTheToolTipForACutText_NextToAToggleSwitch(int width, bool expected)
    {
        using Form form = new() { VisualStylesMode = VisualStylesMode.Net11 };
        CheckBox checkBox = new() { Text = "button1", Appearance = Appearance.ToggleSwitch, AutoEllipsis = true, AutoSize = false, Size = new Size(width, 17) };
        form.Controls.Add(checkBox);
        form.Show();
        checkBox.Refresh();
        DoEvents();

        Assert.Equal(expected, checkBox.ShowToolTip);
    }

    /// <summary>
    ///  The text of a disabled themed button is ControlDark, as Windows Forms on Windows, unless that cannot be seen on
    ///  the theme's disabled face: then the theme's Button.DisabledText. In macos-dark and ios-dark ControlDark is about
    ///  the disabled face, and the text of a disabled button was invisible (the theme gallery).
    /// </summary>
    [Theory]
    [InlineData("windows11-light", 0xA0)]
    [InlineData("windows11-dark", 0x4A)]
    [InlineData("macos-dark", 0x6E)]
    [InlineData("ios-dark", 0x5A)]
    public void DisabledText_IsVisibleOnTheDisabledFace(string theme, int text)
    {
        Application.SetTheme(theme);
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(160, 60) };
        Button button = new() { Text = "MMMM", Font = new Font(Control.DefaultFont.FontFamily, 14f), Location = new Point(10, 10), Size = new Size(140, 40), Enabled = false };
        form.Controls.Add(button);
        form.Show();
        Bitmap surface = Snapshot(form, $"Button_DisabledText_{theme}");

        // The extreme of the text over the face: its stems reach the color of the text.
        int face = surface.GetPixel(14, 30).R;
        int extreme = face;
        for (int y = 18; y < 42; y++)
        {
            for (int x = 40; x < 120; x++)
            {
                int value = surface.GetPixel(x, y).R;
                extreme = text > face ? Math.Max(extreme, value) : Math.Min(extreme, value);
            }
        }

        Assert.InRange(extreme, text - 6, text + 6);
        Assert.True(Math.Abs(extreme - face) >= 20, $"text {extreme} on face {face}");
    }
}
