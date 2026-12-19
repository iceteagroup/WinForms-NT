// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Cocoa;
using System.Windows.Forms.Platform.Mac;

namespace System.Windows.Forms.Tests;

/// <summary>The pure conversions of the native macOS backend (no AppKit needed).</summary>
public class MacBackendTests
{
    private const double PrimaryHeight = 900;

    [Fact]
    public void ScreenRectangles_FlipAroundThePrimaryScreen()
    {
        Rectangle logical = new(100, 50, 400, 300);
        CGRect cocoa = MacGeometry.ToCocoa(logical, PrimaryHeight);
        Assert.Equal(100, cocoa.X);
        Assert.Equal(900 - 50 - 300, cocoa.Y);
        Assert.Equal(400, cocoa.Width);
        Assert.Equal(300, cocoa.Height);
        Assert.Equal(logical, MacGeometry.ToLogical(cocoa, PrimaryHeight));

        // The menu bar (top 25 points of the primary screen) is outside the visible frame.
        Assert.Equal(new Rectangle(0, 25, 1440, 875), MacGeometry.ToLogical(new CGRect(0, 0, 1440, 875), PrimaryHeight));

        // A screen above the primary one has negative WinForms coordinates.
        Assert.Equal(new Rectangle(0, -1080, 1920, 1080), MacGeometry.ToLogical(new CGRect(0, 900, 1920, 1080), PrimaryHeight));
    }

    [Fact]
    public void MouseLocation_FlipsAndFloors()
    {
        Assert.Equal(new Point(10, 0), MacGeometry.ToLogical(new CGPoint(10.7, 900), PrimaryHeight));
        Assert.Equal(new Point(0, 899), MacGeometry.ToLogical(new CGPoint(0, 0.5), PrimaryHeight));
    }

    [Theory]
    [InlineData(PlatformHitTest.Right, 50, 0, 100, 200, 450, 300)]
    [InlineData(PlatformHitTest.Left, -50, 0, 50, 200, 450, 300)]
    [InlineData(PlatformHitTest.Top, 0, 40, 100, 200, 400, 340)]
    [InlineData(PlatformHitTest.Bottom, 0, -40, 100, 160, 400, 340)]
    [InlineData(PlatformHitTest.BottomRight, 20, -10, 100, 190, 420, 310)]
    [InlineData(PlatformHitTest.TopLeft, -20, 10, 80, 200, 420, 310)]
    public void Resize_MovesTheDraggedEdgesOnly(PlatformHitTest edge, double dx, double dy, double x, double y, double width, double height)
    {
        CGRect start = new(100, 200, 400, 300);
        CGRect frame = MacGeometry.Resize(start, edge, dx, dy, Size.Empty, Size.Empty);
        Assert.Equal((x, y, width, height), (frame.X, frame.Y, frame.Width, frame.Height));
    }

    [Fact]
    public void Resize_KeepsTheLimitsAndTheOppositeEdge()
    {
        CGRect start = new(100, 200, 400, 300);

        // Dragging the left edge far right stops at the minimum width; the right edge stays at 500.
        CGRect frame = MacGeometry.Resize(start, PlatformHitTest.Left, 380, 0, new Size(150, 100), Size.Empty);
        Assert.Equal(150, frame.Width);
        Assert.Equal(500, frame.X + frame.Width);

        // The bottom edge dragged down stops at the maximum height; the top edge (y + height) stays at 500.
        frame = MacGeometry.Resize(start, PlatformHitTest.Bottom, 0, -400, Size.Empty, new Size(0, 450));
        Assert.Equal(450, frame.Height);
        Assert.Equal(500, frame.Y + frame.Height);
    }

    [Fact]
    public void WheelDelta_NotchesAndPreciseDeltas()
    {
        (double X, double Y) remainder = default;

        // A mouse wheel notch up (content moves down): +120.
        Assert.Equal((0, 120), MacGeometry.WheelDelta(0, 1, precise: false, ref remainder));

        // Trackpad: 10 points per notch (12 per point); fractions add up across events.
        Assert.Equal((0, 6), MacGeometry.WheelDelta(0, 0.5, precise: true, ref remainder));
        Assert.Equal((0, 0), MacGeometry.WheelDelta(0, 0.05, precise: true, ref remainder));
        Assert.Equal((0, 1), MacGeometry.WheelDelta(0, 0.05, precise: true, ref remainder));

        // Horizontal deltas change sign (AppKit: content moves right; WinForms: positive scrolls right).
        remainder = default;
        Assert.Equal((-120, 0), MacGeometry.WheelDelta(1, 0, precise: false, ref remainder));
    }

    [Fact]
    public void Modifiers_CommandPlaysControl()
    {
        Assert.Equal(Keys.Control, MacGeometry.Modifiers(MacMapping.CommandFlag));
        Assert.Equal(Keys.Control, MacGeometry.Modifiers(MacMapping.ControlFlag));
        Assert.Equal(Keys.Shift | Keys.Alt, MacGeometry.Modifiers(MacMapping.ShiftFlag | MacMapping.OptionFlag));
        Assert.Equal((Keys.ShiftKey, true), MacGeometry.ModifierKey(0x38, MacMapping.ShiftFlag));
        Assert.Equal((Keys.ControlKey, false), MacGeometry.ModifierKey(0x37, 0));
        Assert.Equal((Keys.Menu, true), MacGeometry.ModifierKey(0x3A, MacMapping.OptionFlag));
        Assert.Equal((Keys.None, false), MacGeometry.ModifierKey(0x00, 0));
    }

    [Fact]
    public void DragOperations_MapToEffects()
    {
        // Finder moves are "generic" operations.
        Assert.Equal(DragDropEffects.Move, MacGeometry.ToEffects(MacGeometry.DragGeneric));
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Link, MacGeometry.ToEffects(MacGeometry.DragCopy | MacGeometry.DragLink));
        Assert.Equal(MacGeometry.DragCopy | MacGeometry.DragMove | MacGeometry.DragGeneric, MacGeometry.ToOperationMask(DragDropEffects.Copy | DragDropEffects.Move));

        // The target's effect becomes one operation the source allows: move first.
        nuint all = MacGeometry.DragCopy | MacGeometry.DragMove | MacGeometry.DragLink;
        Assert.Equal(MacGeometry.DragMove, MacGeometry.ToOperation(DragDropEffects.Copy | DragDropEffects.Move, all));
        Assert.Equal(MacGeometry.DragCopy, MacGeometry.ToOperation(DragDropEffects.Copy | DragDropEffects.Move, MacGeometry.DragCopy));
        Assert.Equal(MacGeometry.DragGeneric, MacGeometry.ToOperation(DragDropEffects.Move, MacGeometry.DragGeneric));
        Assert.Equal((nuint)0, MacGeometry.ToOperation(DragDropEffects.Link, MacGeometry.DragCopy));
    }

    [Fact]
    public void DragKeyState_ButtonsAndModifiers()
    {
        Assert.Equal(1, MacGeometry.KeyState(1, 0));
        Assert.Equal(1 | 4 | 8, MacGeometry.KeyState(1, MacMapping.ShiftFlag | MacMapping.CommandFlag));
        Assert.Equal(2 | 16 | 32, MacGeometry.KeyState(2 | 4, MacMapping.OptionFlag));
    }

    [Theory]
    [InlineData("&Open", "Open")]
    [InlineData("Save && Close", "Save & Close")]
    [InlineData("E&xit", "Exit")]
    [InlineData("Plain", "Plain")]
    public void StatusMenuText_DropsMnemonics(string text, string expected) => Assert.Equal(expected, MacNotifyIcon.MenuText(text));

    [Fact]
    public void Buttons_FromPressedMouseButtons()
    {
        Assert.Equal(MouseButtons.Left | MouseButtons.Middle, MacGeometry.Buttons(1 | 4));
        Assert.Equal(MouseButtons.Right | MouseButtons.XButton2, MacGeometry.Buttons(2 | 16));
        Assert.Equal(MouseButtons.XButton1, MacGeometry.OtherButton(3));
    }

    [Theory]
    [InlineData("a", true)]
    [InlineData("日本", true)]
    [InlineData("\r", false)]
    [InlineData("\u007f", false)]
    [InlineData("", false)]
    [InlineData("", false)]
    public void InsertableText(string text, bool expected) => Assert.Equal(expected, MacGeometry.IsInsertableText(text));

    [Fact]
    public void Html_RoundTripsThroughTheClipboardFormat()
    {
        string wrapped = MacGeometry.HtmlToClipboardFormat("<b>Héllo</b>");
        Assert.StartsWith("Version:0.9", wrapped, StringComparison.Ordinal);
        string html = MacGeometry.HtmlFromClipboardFormat(wrapped);
        Assert.Contains("<!--StartFragment--><b>Héllo</b><!--EndFragment-->", html, StringComparison.Ordinal);

        // The fragment offsets of the header point at the fragment (UTF-8 byte offsets).
        byte[] bytes = Text.Encoding.UTF8.GetBytes(wrapped);
        int start = int.Parse(wrapped.Substring(wrapped.IndexOf("StartFragment:", StringComparison.Ordinal) + 14, 10), Globalization.CultureInfo.InvariantCulture);
        int end = int.Parse(wrapped.Substring(wrapped.IndexOf("EndFragment:", StringComparison.Ordinal) + 12, 10), Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("<b>Héllo</b>", Text.Encoding.UTF8.GetString(bytes, start, end - start));

        // Plain HTML passes through.
        Assert.Equal("<p>x</p>", MacGeometry.HtmlFromClipboardFormat("<p>x</p>"));
    }

    [Fact]
    public void Pixels_PremultipliedOnlyForTransparentWindows()
    {
        uint[] source = [0xFF102030, 0x80FF8000, 0x00FFFFFF];
        uint[] opaque = new uint[3];
        uint[] premultiplied = new uint[3];
        MacPixels.CopyRow(source, opaque, premultiply: false);
        MacPixels.CopyRow(source, premultiplied, premultiply: true);

        Assert.Equal(source, opaque);
        Assert.Equal(0xFF102030u, premultiplied[0]);
        Assert.Equal(0x80804000u, premultiplied[1]);
        Assert.Equal(0u, premultiplied[2]);
    }
}
