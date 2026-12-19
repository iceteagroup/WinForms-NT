// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Windows kept on the screen (IPlatform.KeepsWindowsOnScreen, the browser backend; docs/WASM.md, "Dialogs and other
///  windows"): dialogs and other forms open centered on the working area unless placed by the application, never larger
///  than it (as far as MinimumSize allows), with the caption on screen, and are fitted again when the screen changes.
///  Run on the headless platform with its KeepsWindowsOnScreen switch and a phone-sized screen.
/// </summary>
public class KeepOnScreenTests : HeadlessTest
{
    private static readonly Size s_screen = new(1280, 800);

    private static void Run(Size screen, Action test)
    {
        Platform.KeepsWindowsOnScreen = true;
        Platform.ResizeSurface(screen);
        try
        {
            test();
        }
        finally
        {
            Platform.KeepsWindowsOnScreen = false;
            Platform.Screens = [new PlatformScreen("HEADLESS1", new Rectangle(Point.Empty, s_screen), new Rectangle(0, 0, s_screen.Width, s_screen.Height - 40), true)];
        }
    }

    private static Form CreateOwner()
    {
        Form owner = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 400, 700) };
        owner.Show();
        DoEvents();
        return owner;
    }

    private static void AssertCentered(Form form, Size screen)
    {
        Rectangle b = form.Bounds;
        Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= screen.Width && b.Bottom <= screen.Height, $"{b} inside {screen}");
        Assert.InRange(b.X + b.Width / 2 - screen.Width / 2, -1, 1);
        Assert.InRange(b.Y + b.Height / 2 - screen.Height / 2, -1, 1);
    }

    [Fact]
    public void ALargeDialog_IsShrunkToTheScreen_CenteredWithItsCaption() => Run(new Size(400, 700), () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { FormBorderStyle = FormBorderStyle.Sizable, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(900, 700), Owner = owner };
        dialog.Show(owner);
        DoEvents();
        AssertCentered(dialog, new Size(400, 700));
        Assert.Equal(400, dialog.Width);
        Assert.Equal(700, dialog.Height);
        Rectangle client = dialog.RectangleToScreen(dialog.ClientRectangle);
        Assert.True(client.Y - dialog.Top >= 20, "the caption is above the client area, on screen");
    });

    [Theory]
    [InlineData(FormStartPosition.WindowsDefaultLocation)]
    [InlineData(FormStartPosition.WindowsDefaultBounds)]
    [InlineData(FormStartPosition.CenterScreen)]
    [InlineData(FormStartPosition.CenterParent)]
    public void EveryStartPosition_ButManual_IsCentered(FormStartPosition position) => Run(new Size(400, 700), () =>
    {
        using Form owner = CreateOwner();
        using Form form = new() { StartPosition = position, Size = new Size(300, 200) };
        form.Show(owner);
        DoEvents();
        AssertCentered(form, new Size(400, 700));
    });

    [Fact]
    public void Manual_KeepsItsPlace_OrIsMovedInside() => Run(new Size(400, 700), () =>
    {
        using Form visible = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(20, 30, 200, 100) };
        visible.Show();
        DoEvents();
        Assert.Equal(new Rectangle(20, 30, 200, 100), visible.Bounds);

        using Form outside = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(300, -50, 200, 100) };
        outside.Show();
        DoEvents();
        Assert.Equal(new Rectangle(200, 0, 200, 100), outside.Bounds);

        // A form that centered itself (a message box on its owner, the page) is kept centered on a rotation.
        using Form centered = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 300, 200, 100) };
        centered.Show();
        DoEvents();
        Platform.ResizeSurface(new Size(700, 400));
        DoEvents();
        Assert.Equal(new Rectangle(250, 150, 200, 100), centered.Bounds);
        Assert.Equal(new Rectangle(200, 0, 200, 100), outside.Bounds);
    });

    [Fact]
    public void MinimumSize_WinsOverTheScreen_TheTopLeftCornerStaysOnScreen() => Run(new Size(400, 700), () =>
    {
        // Windows Forms keeps MinimumSize within the working area itself; the form is as small as it may be, its
        // top-left corner on the screen.
        using Form form = new() { Size = new Size(800, 300), StartPosition = FormStartPosition.CenterScreen };
        form.MinimumSize = new Size(380, 300);
        form.Show();
        DoEvents();
        form.MinimumSize = new Size(500, 300);
        Assert.True(form.Left >= 0 && form.Top >= 0, $"{form.Bounds}");
        Assert.True(form.Right <= 400 || form.Left == 0, $"{form.Bounds}");
    });

    [Fact]
    public void ARotation_FitsTheDialogAgain_AndItGrowsBack() => Run(new Size(700, 400), () =>
    {
        using Form owner = CreateOwner();
        using Form dialog = new() { StartPosition = FormStartPosition.CenterParent, Size = new Size(600, 300) };
        dialog.Show(owner);
        DoEvents();
        Assert.Equal(new Size(600, 300), dialog.Size);
        AssertCentered(dialog, new Size(700, 400));

        // Portrait: narrower, centered.
        Platform.ResizeSurface(new Size(400, 700));
        DoEvents();
        Assert.Equal(new Size(400, 300), dialog.Size);
        AssertCentered(dialog, new Size(400, 700));

        // Landscape again: the size it had.
        Platform.ResizeSurface(new Size(700, 400));
        DoEvents();
        Assert.Equal(new Size(600, 300), dialog.Size);
        AssertCentered(dialog, new Size(700, 400));

        // Bounds set by code on the shown form stay inside.
        dialog.Bounds = new Rectangle(-100, 350, 600, 200);
        Assert.Equal(new Rectangle(0, 200, 600, 200), dialog.Bounds);

        // A form the user moved is kept where it is (inside), not centered again.
        dialog.Location = new Point(10, 10);
        Platform.ResizeSurface(new Size(800, 450));
        DoEvents();
        Assert.Equal(new Point(10, 10), dialog.Location);
    });

    [Fact]
    public void WithoutTheSwitch_FormsArePlacedAsOnADesktop() => Run(new Size(700, 400), () =>
    {
        Platform.KeepsWindowsOnScreen = false;
        using Form owner = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(0, 0, 400, 380) };
        owner.Show();
        DoEvents();
        using Form dialog = new() { StartPosition = FormStartPosition.CenterParent, Size = new Size(600, 300) };
        dialog.Show(owner);
        DoEvents();
        Assert.Equal(new Size(600, 300), dialog.Size);
        Assert.Equal(-100, dialog.Left);
    });

    [Fact]
    public void ACompactMessageBox_IsLaidOutAgainForTheRotatedScreen() => Run(new Size(400, 700), () =>
    {
        using Form owner = CreateOwner();
        using NTMessageBoxForm box = new(owner, "Hello", "Caption", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
        box.Show(owner);
        DoEvents();
        Assert.True(box.NTCompact);
        Assert.Equal(new Rectangle(0, 0, 400, 700), box.Bounds);

        // Landscape is wide enough for a regular message box: a dialog with its caption, centered.
        Platform.ResizeSurface(new Size(1000, 500));
        DoEvents();
        Assert.False(box.NTCompact);
        Assert.Equal(FormBorderStyle.FixedDialog, box.FormBorderStyle);
        AssertCentered(box, new Size(1000, 500));

        // Portrait again: the card over the screen.
        Platform.ResizeSurface(new Size(400, 700));
        DoEvents();
        Assert.True(box.NTCompact);
        Assert.Equal(new Rectangle(0, 0, 400, 700), box.Bounds);
        Assert.True(box.NTCardBounds.Right <= 400 && box.NTCardBounds.Bottom <= 700);
    });
}
