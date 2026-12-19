// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  The menu loop (ToolStripManager.ModalMenuFilter) ends with the window it started on. A menu bar whose drop-down
///  was closed with HideDropDown stays in menu mode (as after one Escape); its form closed then left the filter in menu
///  mode with the closed form as its window, and the first menu opened in the next form was closed at once by the
///  activation check (AppFocusChange): the theme gallery showed its File menu open for every other theme only.
/// </summary>
public class MenuModeTests : HeadlessTest
{
    private static (Form Form, ToolStripMenuItem File) Show()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(300, 200) };
        MenuStrip menu = new();
        ToolStripMenuItem file = new("File");
        file.DropDownItems.Add("New");
        menu.Items.Add(file);
        form.Controls.Add(menu);
        form.Show();
        DoEvents();
        return (form, file);
    }

    [Fact]
    public void ClosingTheForm_EndsTheMenuMode_AndTheNextFormsMenuStaysOpen()
    {
        (Form first, ToolStripMenuItem firstFile) = Show();
        firstFile.ShowDropDown();
        DoEvents();
        firstFile.HideDropDown();
        DoEvents();
        Assert.True(ToolStripManager.ModalMenuFilter.InMenuMode);
        first.Close();
        DoEvents();
        Assert.False(ToolStripManager.ModalMenuFilter.InMenuMode);

        (Form second, ToolStripMenuItem secondFile) = Show();
        using (second)
        {
            secondFile.ShowDropDown();
            DoEvents();
            Assert.Same(second, ToolStripManager.ModalMenuFilter.ActiveWindow);

            // The activation is checked every 500 ms while in menu mode.
            Thread.Sleep(600);
            DoEvents();
            Assert.True(secondFile.DropDown.Visible);
            secondFile.HideDropDown();
        }
    }
}
