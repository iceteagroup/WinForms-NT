// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

/// <summary>The focus and the mouse don't keep the controls of a closed window in memory.</summary>
public class ClosedWindowMemoryTests : HeadlessTest
{
    [Fact]
    public void ControlThatHadTheFocus_IsReleased() => AssertReleased(Open(hover: false));

    [Fact]
    public void ControlUnderTheMouse_IsReleased() => AssertReleased(Open(hover: true));

    // Its own frame: no local keeps the controls alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Open(bool hover)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(300, 200) };
        TextBox first = new();
        TextBox second = new() { Top = 60 };
        form.Controls.AddRange([first, second]);
        ToolTip toolTip = new();
        toolTip.SetToolTip(second, "Help");
        form.Show();
        first.Focus();
        DoEvents();
        if (hover)
        {
            WindowOf(form).MouseMove(second.Left + 5, second.Top + 5);
        }
        else
        {
            second.Focus();
        }

        DoEvents();
        form.Close();
        form.Dispose();
        toolTip.Dispose();
        DoEvents();
        return new WeakReference(hover ? second : first);
    }

    private static void AssertReleased(WeakReference control)
    {
        for (int i = 0; i < 10 && control.IsAlive; i++)
        {
            DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(control.IsAlive);
    }
}
