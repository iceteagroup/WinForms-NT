// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  A window moved by the platform (the user drags its caption) keeps its frame: the platform moves the content (DWM on
///  Windows), so nothing is repainted. Repainting the whole form on every position of a drag made the move choppy.
/// </summary>
public class WindowMoveTests : HeadlessTest
{

    [Fact]
    public void PlatformMove_DoesNotRepaint_ButResizeDoes()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 400, 300), Text = "Move" };
        int paints = 0;
        form.Controls.Add(new Button { Text = "Button", Bounds = new Rectangle(20, 20, 100, 30) });
        form.Paint += (s, e) => paints++;
        form.Show();
        DoEvents();
        DoEvents();

        HeadlessWindow window = WindowOf(form);
        int presents = window.PresentCount;
        paints = 0;

        // A drag: many positions, the same size.
        for (int i = 1; i <= 20; i++)
        {
            window.Sink.OnBoundsChanged(new Rectangle(100 + i * 7, 100 + i * 3, 400, 300));
        }

        int paintsDuringMove = paints;
        DoEvents();
        Assert.Equal(new Point(240, 160), form.Location);
        // No paint for the positions of the drag; after it, at most the frame still pending from showing the form (one,
        // not one per position).
        Assert.Equal(0, paintsDuringMove);
        Assert.InRange(paints, 0, 1);
        Assert.InRange(window.PresentCount - presents, 0, 1);

        // A resize repaints.
        window.Sink.OnBoundsChanged(new Rectangle(240, 160, 500, 350));
        DoEvents();
        Assert.Equal(new Size(500, 350), form.Size);
        Assert.True(paints > 0);
        Assert.True(window.PresentCount > presents);
    }
}
