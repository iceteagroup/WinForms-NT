// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>AutoScaleMode.Font: a container scales its controls when its font changes.</summary>
public class AutoScaleFontTests : HeadlessTest
{
    /// <summary>A form as the designer writes it.</summary>
    private static (Form Form, Button Button) Create()
    {
        Form form = new();
        Button button = new() { Location = new Point(20, 20), Size = new Size(100, 30) };
        form.SuspendLayout();
        form.AutoScaleDimensions = form.CurrentAutoScaleDimensions;
        form.AutoScaleMode = AutoScaleMode.Font;
        form.ClientSize = new Size(300, 200);
        form.Controls.Add(button);
        form.ResumeLayout(false);
        form.PerformLayout();
        return (form, button);
    }

    private static Font Larger(Font font) => new(font.FontFamily, font.Size * 2, font.Style);

    [Fact]
    public void Font_SetBeforeTheFormIsShown_ScalesAsAfter()
    {
        (Form before, Button buttonBefore) = Create();
        (Form after, Button buttonAfter) = Create();
        using (before)
        using (after)
        {
            before.Font = Larger(before.Font);
            before.Show();
            after.Show();
            after.Font = Larger(after.Font);
            DoEvents();

            Assert.True(buttonAfter.Width > 150, buttonAfter.Size.ToString());
            Assert.Equal(buttonAfter.Bounds, buttonBefore.Bounds);
            Assert.Equal(after.ClientSize, before.ClientSize);
        }
    }

    [Fact]
    public void MdiChild_WithTheFontOfItsParent_IsScaled()
    {
        using Form parent = new() { IsMdiContainer = true, ClientSize = new Size(1000, 700) };
        parent.Font = Larger(parent.Font);
        parent.Show();
        (Form child, Button button) = Create();
        using (child)
        {
            child.MdiParent = parent;
            child.Show();
            DoEvents();

            Assert.Equal(parent.Font.Size, child.Font.Size);
            Assert.True(button.Width > 150, button.Size.ToString());
        }
    }

    [Fact]
    public void ControlsOfPageNotShownYet_AreScaledOnce()
    {
        (Form form, Button reference) = Create();
        using (form)
        {
            TabControl tabs = new() { Dock = DockStyle.Fill };
            TabPage first = new();
            TabPage second = new();
            SplitContainer split = new() { Dock = DockStyle.Fill };
            Button nested = new() { Location = new Point(20, 20), Size = new Size(100, 30) };
            split.Panel1.Controls.Add(nested);
            second.Controls.Add(split);
            tabs.TabPages.Add(first);
            tabs.TabPages.Add(second);
            form.Controls.Add(tabs);
            form.Show();
            DoEvents();

            form.Font = Larger(form.Font);
            DoEvents();
            tabs.SelectedTab = second;
            DoEvents();

            Assert.True(reference.Width > 150, reference.Size.ToString());
            Assert.Equal(reference.Size, nested.Size);
        }
    }

    /// <summary>
    ///  A form as the designer writes it on a screen at 150 %, with its own font: the scaling to this screen is still
    ///  waiting when the font is set, and the first layout does it.
    /// </summary>
    private static (Form Form, Button Button) CreateDesignedAt150(AutoScaleMode mode, bool setFont)
    {
        Form form = new();
        Button button = new() { Location = new Point(30, 30), Size = new Size(150, 45) };
        Font font = setFont ? Larger(form.Font) : form.Font;
        form.SuspendLayout();
        form.AutoScaleDimensions = mode == AutoScaleMode.Dpi ? new SizeF(144F, 144F) : Times(DimensionsOf(font), 1.5f);
        form.AutoScaleMode = mode;
        form.ClientSize = new Size(450, 300);
        form.Controls.Add(button);
        if (setFont)
        {
            form.Font = font;
        }

        form.ResumeLayout(false);
        form.PerformLayout();
        return (form, button);
    }

    private static SizeF Times(SizeF size, float factor) => new(size.Width * factor, size.Height * factor);

    private static SizeF DimensionsOf(Font font)
    {
        using UserControl control = new() { AutoScaleMode = AutoScaleMode.Font, Font = font };
        return control.CurrentAutoScaleDimensions;
    }

    [Theory]
    [InlineData(AutoScaleMode.Dpi, false)]
    [InlineData(AutoScaleMode.Dpi, true)]
    [InlineData(AutoScaleMode.Font, false)]
    [InlineData(AutoScaleMode.Font, true)]
    public void FormDesignedAt150Percent_WithItsOwnFont_IsStillScaledToTheScreen(AutoScaleMode mode, bool setFont)
    {
        (Form form, Button button) = CreateDesignedAt150(mode, setFont);
        using (form)
        {
            form.Show();
            DoEvents();

            Assert.Equal(new Rectangle(20, 20, 100, 30), button.Bounds);
            Assert.Equal(new Size(300, 200), form.ClientSize);
        }
    }

    [Theory]
    [InlineData(AutoScaleMode.Dpi)]
    [InlineData(AutoScaleMode.None)]
    public void Font_SetBeforeTheFormIsShown_DoesNotScaleOtherModes(AutoScaleMode mode)
    {
        using Form form = new() { AutoScaleMode = mode, ClientSize = new Size(300, 200) };
        Button button = new() { Bounds = new Rectangle(20, 20, 100, 30) };
        form.Controls.Add(button);
        form.Font = Larger(form.Font);
        form.Show();
        DoEvents();

        Assert.Equal(new Rectangle(20, 20, 100, 30), button.Bounds);
        Assert.Equal(new Size(300, 200), form.ClientSize);
    }

    /// <summary>A user control with font scaling, as the designer writes it, with a button.</summary>
    private static (UserControl Control, Button Button) CreateUserControl()
    {
        UserControl control = new() { Name = "user" };
        Button button = new() { Location = new Point(20, 20), Size = new Size(100, 30) };
        control.SuspendLayout();
        control.AutoScaleDimensions = DimensionsOf(control.Font);
        control.AutoScaleMode = AutoScaleMode.Font;
        control.Size = new Size(200, 100);
        control.Controls.Add(button);
        control.ResumeLayout(false);
        control.PerformLayout();
        return (control, button);
    }

    /// <summary>
    ///  As in .NET Framework: the font scales the content of the user control, but its own size belongs to the form,
    ///  which does not scale with the font.
    /// </summary>
    [Theory]
    [InlineData(AutoScaleMode.Dpi)]
    [InlineData(AutoScaleMode.None)]
    public void UserControl_InAFormThatDoesNotScaleWithTheFont_KeepsItsSize(AutoScaleMode mode)
    {
        (UserControl control, Button button) = CreateUserControl();
        using Form form = new();
        form.SuspendLayout();
        form.AutoScaleDimensions = new SizeF(96F, 96F);
        form.AutoScaleMode = mode;
        form.ClientSize = new Size(500, 400);
        form.Controls.Add(control);
        form.ResumeLayout(false);
        form.PerformLayout();

        form.Font = Larger(form.Font);
        form.Show();
        DoEvents();

        Assert.Equal(new Size(200, 100), control.Size);
        Assert.True(button.Width > 150, button.Size.ToString());
    }

    [Fact]
    public void UserControl_InAFormThatScalesWithTheFont_ScalesAsAfter()
    {
        (Form before, Button referenceBefore) = Create();
        (Form after, Button _) = Create();
        (UserControl controlBefore, Button buttonBefore) = CreateUserControl();
        (UserControl controlAfter, Button buttonAfter) = CreateUserControl();
        using (before)
        using (after)
        {
            before.Controls.Add(controlBefore);
            after.Controls.Add(controlAfter);
            before.Font = Larger(before.Font);
            before.Show();
            after.Show();
            after.Font = Larger(after.Font);
            DoEvents();

            Assert.True(controlBefore.Width > 300, controlBefore.Size.ToString());
            Assert.Equal(controlAfter.Bounds, controlBefore.Bounds);
            Assert.Equal(buttonAfter.Bounds, buttonBefore.Bounds);
            Assert.Equal(referenceBefore.Size, buttonBefore.Size);
        }
    }

    /// <summary>
    ///  On a screen at 150 % the layout is in logical units: the font scales once, and moving the form to a screen of
    ///  another density does not scale it again.
    /// </summary>
    [Theory]
    [InlineData(1f, 1.5f)]
    [InlineData(1.5f, 1f)]
    [InlineData(1.5f, 1.5f)]
    public void Font_SetBeforeTheFormIsShown_ScalesOnce_OnScreensOfAnyDensity(float from, float to)
    {
        (Form reference, Button expected) = Create();
        using (reference)
        {
            reference.Show();
            reference.Font = Larger(reference.Font);
            DoEvents();

            Platform.WindowScale = from;
            (Form form, Button button) = Create();
            using (form)
            {
                form.Font = Larger(form.Font);
                form.Show();
                DoEvents();
                Assert.Equal(expected.Bounds, button.Bounds);
                Assert.Equal(reference.ClientSize, form.ClientSize);

                Platform.WindowScale = to;
                WindowOf(form).SetScale(to);
                DoEvents();
                Assert.Equal(expected.Bounds, button.Bounds);
                Assert.Equal(reference.ClientSize, form.ClientSize);
            }
        }
    }
}
