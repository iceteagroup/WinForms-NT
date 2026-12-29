// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>Tooltips of the keyboard focus whose delays are 0.</summary>
public class KeyboardToolTipDelayTests : HeadlessTest
{
    [Fact]
    public void TabToAControlWithAnInitialDelayOfZero_ShowsTheToolTip()
    {
        using Form form = new() { ClientSize = new Size(300, 200) };
        Button first = new() { Text = "First" };
        Button second = new() { Text = "Second", Top = 60 };
        form.Controls.AddRange([first, second]);
        using ToolTip toolTip = new() { InitialDelay = 0, ReshowDelay = 0, ShowAlways = true };
        int shown = 0;
        toolTip.Popup += (_, _) => shown++;
        toolTip.SetToolTip(second, "Help");
        form.Show();
        first.Focus();
        DoEvents();

        WindowOf(form).KeyPress(Keys.Tab);
        Assert.True(second.Focused);
        for (int i = 0; i < 50 && shown == 0; i++)
        {
            Thread.Sleep(10);
            DoEvents();
        }

        Assert.Equal(1, shown);
    }
}
