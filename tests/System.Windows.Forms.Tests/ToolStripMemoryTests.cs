// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

/// <summary>A closed window with a tool strip is released, whether its overflow menu had items, was open or neither.</summary>
public class ToolStripMemoryTests : HeadlessTest
{
    [Theory]
    [InlineData(300, false)]
    [InlineData(60, false)]
    [InlineData(60, true)]
    public void ClosedWindowWithToolStrip_IsReleased(int width, bool openOverflow)
    {
        WeakReference form = Open(width, openOverflow);
        for (int i = 0; i < 10 && form.IsAlive; i++)
        {
            DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(form.IsAlive);
    }

    [Fact]
    public void DisposedToolStrip_DisposesItsEmptyOverflow()
    {
        using ToolStrip strip = new();
        ToolStripDropDown overflow = strip.OverflowButton.DropDown;
        overflow.CreateControl();
        Assert.False(strip.OverflowButton.HasDropDownItems);

        strip.Dispose();

        Assert.True(overflow.IsDisposed);
    }

    // Its own frame: no local keeps the form alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Open(int width, bool openOverflow)
    {
        Form form = new() { ClientSize = new Size(300, 120) };
        ToolStrip strip = new() { Dock = DockStyle.None, AutoSize = false, Size = new Size(width, 25) };
        for (int i = 0; i < 4; i++)
        {
            strip.Items.Add($"Item {i}");
        }

        form.Controls.Add(strip);
        form.Show();
        DoEvents();
        if (openOverflow)
        {
            strip.OverflowButton.ShowDropDown();
            DoEvents();
        }

        form.Close();
        form.Dispose();
        DoEvents();
        return new WeakReference(form);
    }
}
