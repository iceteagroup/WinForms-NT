// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Tests;

/// <summary>A closed window is released also when the calendar of a DateTimePicker in it was opened.</summary>
public class DateTimePickerMemoryTests : HeadlessTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClosedWindowWithOpenedCalendar_IsReleased(bool closeCalendarFirst)
    {
        int windows = NTWindowManager.Windows.Count;
        WeakReference form = Open(closeCalendarFirst);
        for (int i = 0; i < 10 && form.IsAlive; i++)
        {
            DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(form.IsAlive);
        Assert.Equal(windows, NTWindowManager.Windows.Count);
    }

    // Its own frame: no local keeps the form alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Open(bool closeCalendarFirst)
    {
        Form form = new() { ClientSize = new Size(300, 120) };
        DateTimePicker picker = new() { Location = new Point(10, 10) };
        form.Controls.Add(picker);
        form.Show();
        picker.Focus();
        DoEvents();
        WindowOf(form).KeyPress(Keys.F4);
        DoEvents();
        Assert.True(picker.NTDroppedDown);
        if (closeCalendarFirst)
        {
            WindowOf(form).KeyPress(Keys.F4);
            DoEvents();
            Assert.False(picker.NTDroppedDown);
        }

        form.Close();
        form.Dispose();
        DoEvents();
        return new WeakReference(form);
    }
}
