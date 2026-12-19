// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

public class FontTests : HeadlessTest
{
    [Fact]
    public void DefaultFont_IsSegoeUIOrSelawik_9pt()
    {
        Font font = Control.DefaultFont;
        Assert.True(font.Name is "Segoe UI" or "Selawik", font.Name);
        Assert.Equal(9f, font.SizeInPoints);
    }

    [Fact]
    public void SegoeUI_IsSubstituted_WhenNotInstalled()
    {
        using Control control = new() { Font = new Font("Segoe UI", 12f, FontStyle.Italic) };
        Assert.True(control.Font.Name is "Segoe UI" or "Selawik", control.Font.Name);
        Assert.Equal(12f, control.Font.SizeInPoints);
        Assert.True(control.Font.Italic);
    }

    [Fact]
    public void DesignerForm_WithSegoeUIAutoScaleDimensions_IsNotRescaled()
    {
        // What the Visual Studio designer generates for a Segoe UI 9pt form.
        using Form form = new();
        form.SuspendLayout();
        form.AutoScaleDimensions = new SizeF(7F, 15F);
        form.AutoScaleMode = AutoScaleMode.Font;
        form.ClientSize = new Size(400, 300);
        Panel button = new() { Location = new Point(10, 10), Size = new Size(75, 23) };
        form.Controls.Add(button);
        form.ResumeLayout(false);
        form.Show();

        Assert.Equal(new SizeF(7F, 15F), form.CurrentAutoScaleDimensions);
        Assert.Equal(new Size(400, 300), form.ClientSize);
        Assert.Equal(new Rectangle(10, 10, 75, 23), button.Bounds);
    }
}
