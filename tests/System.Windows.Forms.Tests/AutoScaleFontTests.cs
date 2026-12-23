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
}
