// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

extern alias X11Backend;

using System.Buffers.Binary;
using System.Text;
using System.Windows.Forms.Platform;
using X11Backend::System.Windows.Forms.Platform.Linux.Session;
using X11Backend::System.Windows.Forms.Platform.X11;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The pure parts of the native X11 backend (System.Windows.Forms.X11), tested on every OS: keysyms to Keys, modifier
///  and button masks, wheel steps, text filtering, XSETTINGS and Xft.dpi, the RandR screen layout with per-monitor
///  scales, window shapes, the interactive move and resize, _NET_WM_STATE, XIM compositions and the tray encodings.
///  The backend itself is driven under Xvfb by tests/X11Interop/run.sh, tools/linux/atspi-smoke.sh and Gallery --smoke.
/// </summary>
public class X11BackendTests
{
    // ---------------------------------------------------------------------------------------------------------
    // Keys
    // ---------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x61L, 0x61L, 38, Keys.A)]           // a
    [InlineData(0x41L, 0x41L, 38, Keys.A)]           // A (Shift)
    [InlineData(0x31L, 0x21L, 10, Keys.D1)]          // 1 / ! (Shift)
    [InlineData(0xffbeL, 0xffbeL, 67, Keys.F1)]      // F1
    [InlineData(0xffc9L, 0xffc9L, 76, Keys.F12)]     // F12
    [InlineData(0xff0dL, 0xff0dL, 36, Keys.Return)]
    [InlineData(0xff1bL, 0xff1bL, 9, Keys.Escape)]
    [InlineData(0xff08L, 0xff08L, 22, Keys.Back)]
    [InlineData(0xff09L, 0xfe20L, 23, Keys.Tab)]     // Shift+Tab is ISO_Left_Tab
    [InlineData(0xff51L, 0xff51L, 113, Keys.Left)]
    [InlineData(0xffffL, 0xffffL, 119, Keys.Delete)]
    [InlineData(0xffe1L, 0xffe1L, 50, Keys.ShiftKey)] // Shift_L
    [InlineData(0xffe2L, 0xffe2L, 62, Keys.ShiftKey)] // Shift_R
    [InlineData(0xffe3L, 0xffe3L, 37, Keys.ControlKey)]
    [InlineData(0xffe9L, 0xffe9L, 64, Keys.Menu)]     // Alt_L
    [InlineData(0xfe03L, 0xfe03L, 108, Keys.Menu)]    // ISO_Level3_Shift (AltGr)
    [InlineData(0xffebL, 0xffebL, 133, Keys.LWin)]    // Super_L
    [InlineData(0xff95L, 0xffb7L, 79, Keys.NumPad7)]  // keypad 7 with NumLock
    [InlineData(0xff95L, 0xff95L, 79, Keys.Home)]     // keypad 7 without NumLock
    [InlineData(0x2dL, 0x2dL, 20, Keys.OemMinus)]
    [InlineData(0x6c1L, 0x6c1L, 38, Keys.A)]          // Cyrillic ф: the US position of the key
    public void ToKeys_MapsKeysymsToVirtualKeys(long baseKeysym, long effective, int keycode, Keys expected)
        => Assert.Equal(expected, X11Input.ToKeys(baseKeysym, effective, keycode));

    [Fact]
    public void Modifiers_FollowTheStateMask()
    {
        Assert.Equal(Keys.None, X11Input.Modifiers(0));
        Assert.Equal(Keys.Shift | Keys.Control | Keys.Alt, X11Input.Modifiers(1 | 4 | 8));

        // Caps Lock, Num Lock (Mod2) and Super (Mod4) are not WinForms modifiers.
        Assert.Equal(Keys.None, X11Input.Modifiers(2 | 16 | 64));

        // The KeyDown of Shift has Shift; its KeyUp has not (X reports the state before the event).
        Assert.Equal(Keys.Shift, X11Input.ModifiersAfter(Keys.None, Keys.ShiftKey, down: true));
        Assert.Equal(Keys.None, X11Input.ModifiersAfter(Keys.Shift, Keys.ShiftKey, down: false));
        Assert.Equal(Keys.Control | Keys.Alt, X11Input.ModifiersAfter(Keys.Control, Keys.Menu, down: true));
    }

    [Fact]
    public void Buttons_AndWheelSteps()
    {
        Assert.Equal(MouseButtons.Left | MouseButtons.Right, X11Input.Buttons(0x100 | 0x400));
        Assert.Equal(MouseButtons.Middle, X11Input.Button(2));
        Assert.Equal(MouseButtons.XButton1, X11Input.Button(8));
        Assert.Equal(MouseButtons.None, X11Input.Button(4));

        Assert.True(X11Input.WheelStep(4, out double dx, out double dy));
        Assert.Equal((0.0, 1.0), (dx, dy));
        Assert.True(X11Input.WheelStep(7, out dx, out dy));
        Assert.Equal((1.0, 0.0), (dx, dy));
        Assert.False(X11Input.WheelStep(1, out _, out _));

        // XInput 2 smooth scrolling: the valuator grows downwards; the wheel delta of Windows is positive upwards.
        Assert.Equal(-1.5, X11Input.ScrollNotches(10, 25, 10, vertical: true));
        Assert.Equal(0, X11Input.ScrollNotches(double.NaN, 25, 10, vertical: true));
    }

    [Fact]
    public void Text_OfKeysAndInputMethods()
    {
        Assert.Equal("é", X11Input.KeysymText(0xe9, Keys.None));
        Assert.Equal("€", X11Input.KeysymText(0x10020ac, Keys.None));
        Assert.Equal("7", X11Input.KeysymText(0xffb7, Keys.None));
        Assert.Null(X11Input.KeysymText(0x61, Keys.Control));
        Assert.Null(X11Input.KeysymText(0xff0d, Keys.None));

        Assert.Equal("ab", X11Input.FilterText("a\rb", Keys.None));
        Assert.Null(X11Input.FilterText("\t", Keys.None));
        Assert.Null(X11Input.FilterText("x", Keys.Alt));
    }

    [Fact]
    public void ScanCodes_AreThoseOfWindows()
    {
        Assert.Equal(0x1E, X11Input.ScanCode(38));  // A
        Assert.Equal(0x48, X11Input.ScanCode(111)); // Up
        Assert.Equal(0, X11Input.ScanCode(3));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Settings and scale
    // ---------------------------------------------------------------------------------------------------------

    private static byte[] XSettings(params (string Name, object Value)[] settings)
    {
        List<byte> data = [0, 0, 0, 0];
        void U32(uint v)
        {
            byte[] b = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(b, v);
            data.AddRange(b);
        }

        void Pad()
        {
            while (data.Count % 4 != 0)
            {
                data.Add(0);
            }
        }

        U32(1); // serial
        U32((uint)settings.Length);
        foreach ((string name, object value) in settings)
        {
            byte[] nameBytes = Encoding.UTF8.GetBytes(name);
            data.Add(value is int ? (byte)0 : (byte)1);
            data.Add(0);
            data.Add((byte)nameBytes.Length);
            data.Add((byte)(nameBytes.Length >> 8));
            data.AddRange(nameBytes);
            Pad();
            U32(0); // last change serial
            if (value is int i)
            {
                U32((uint)i);
            }
            else
            {
                byte[] text = Encoding.UTF8.GetBytes((string)value);
                U32((uint)text.Length);
                data.AddRange(text);
                Pad();
            }
        }

        return [.. data];
    }

    [Fact]
    public void XSettings_AreParsed()
    {
        Dictionary<string, object> values = X11Settings.ParseXSettings(XSettings(("Net/DoubleClickTime", 250), ("Net/ThemeName", "Adwaita-dark"), ("Xft/DPI", 192 * 1024)));
        Assert.Equal(250, values["Net/DoubleClickTime"]);
        Assert.Equal("Adwaita-dark", values["Net/ThemeName"]);

        X11Settings settings = new();
        Assert.True(settings.Update(values, 0));
        Assert.Equal(2f, settings.Scale);
        PlatformMetrics metrics = settings.ToMetrics(portalDark: null);
        Assert.Equal(250, metrics.DoubleClickTime);
        Assert.True(metrics.PrefersDarkMode);

        // The color scheme of the desktop portal wins over the theme name.
        Assert.False(settings.ToMetrics(portalDark: false).PrefersDarkMode);
        Assert.Empty(X11Settings.ParseXSettings([1, 2, 3]));
    }

    [Fact]
    public void XSettings_EnableAnimations_IsReduceMotion()
    {
        X11Settings settings = new();
        Assert.False(settings.AnimationsDisabled);
        settings.Update(X11Settings.ParseXSettings(XSettings(("Gtk/EnableAnimations", 1))), 0);
        Assert.False(settings.AnimationsDisabled);
        settings.Update(X11Settings.ParseXSettings(XSettings(("Gtk/EnableAnimations", 0))), 0);
        Assert.True(settings.AnimationsDisabled);
    }

    [Theory]
    [InlineData(148_500_000UL, 2200u, 1125u, 0UL, 60.0)]                // 1920x1080@60 (CEA)
    [InlineData(148_350_000UL, 2200u, 1125u, 0UL, 59.94)]               // 1920x1080@59.94
    [InlineData(74_250_000UL, 2200u, 1125u, 0x10UL, 60.0)]              // 1080i: interlaced doubles
    [InlineData(25_175_000UL, 800u, 525u, 0x20UL, 29.97)]               // double scan halves
    [InlineData(0UL, 2200u, 1125u, 0UL, 0.0)]
    public void RandrMode_RefreshRate(ulong dotClock, uint hTotal, uint vTotal, ulong flags, double expected)
        => Assert.Equal(expected, X11FrameClock.ModeRefreshRate(dotClock, hTotal, vTotal, flags), 2);

    [Fact]
    public void Present_CompleteNotifyWire()
    {
        // xPresentCompleteNotify: GenericEvent 35, the opcode, sequence, length 2, evtype 1, kind 1 (NotifyMSC), mode,
        // eid, window, serial, ust and msc (little-endian, as a local server sends them).
        byte[] wire = new byte[40];
        wire[0] = 35;
        wire[1] = 148;
        BinaryPrimitives.WriteUInt32LittleEndian(wire.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(wire.AsSpan(8), 1);
        wire[10] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(wire.AsSpan(12), 0x400001);
        BinaryPrimitives.WriteUInt32LittleEndian(wire.AsSpan(16), 0x200002);
        BinaryPrimitives.WriteUInt32LittleEndian(wire.AsSpan(20), 77);
        BinaryPrimitives.WriteUInt64LittleEndian(wire.AsSpan(24), 123_456_789);
        BinaryPrimitives.WriteUInt64LittleEndian(wire.AsSpan(32), 4242);
        (int evType, uint serial, ulong ust, ulong msc) = X11FrameClock.ReadWire(wire);
        Assert.Equal(X11FrameClock.PresentCompleteNotify, evType);
        Assert.Equal(77u, serial);
        Assert.Equal(123_456_789UL, ust);
        Assert.Equal(4242UL, msc);
        Assert.Equal(TimeSpan.FromMicroseconds(123_456_789), X11FrameClock.UstToTime(ust));
    }

    [Theory]
    [InlineData(null, null, null, 0.0, 1f)]
    [InlineData(null, null, null, 96.0, 1f)]
    [InlineData(null, null, null, 144.0, 1.5f)]
    [InlineData(null, null, null, 192.0, 2f)]
    [InlineData(null, null, 120 * 1024, 192.0, 1.25f)]   // XSETTINGS Xft/DPI wins over Xft.dpi
    [InlineData(2, 96 * 1024, 192 * 1024, 0.0, 2f)]      // GNOME: window scale 2, text scale 1
    [InlineData(2, 120 * 1024, 240 * 1024, 0.0, 2.5f)]   // GNOME: window scale 2, text scale 1.25
    [InlineData(null, null, null, 20.0, 1f)]             // implausible
    public void Scale_OfTheDesktop(int? windowScalingFactor, int? unscaledDpi, int? xftDpi, double resourceDpi, float expected)
        => Assert.Equal(expected, X11Settings.ScaleFrom(windowScalingFactor, unscaledDpi, xftDpi, resourceDpi));

    [Fact]
    public void ResourceDpi_IsRead()
    {
        Assert.Equal(192, X11Settings.ParseResourceDpi("Xcursor.size:\t24\nXft.dpi:\t192\n"));
        Assert.Equal(0, X11Settings.ParseResourceDpi("Xft.antialias: 1"));
        Assert.True(X11Settings.IsDarkThemeName("Breeze Dark"));
        Assert.False(X11Settings.IsDarkThemeName("Adwaita"));
    }

    [Fact]
    public void Screens_HaveTheirWorkAreasAndScales()
    {
        Dictionary<string, float> scales = X11Platform.ParseMonitorScales("HDMI-1=2, DP-1=125%;bad;X=");
        Assert.Equal(2f, scales["HDMI-1"]);
        Assert.Equal(1.25f, scales["DP-1"]);
        Assert.Equal(2, scales.Count);

        // DP-1 (1920x1080, primary, scale 1) and HDMI-1 (3840x2160 at its right, scale 2); a panel of 40 pixels at the
        // bottom of the desktop work area.
        (ScreenLayout layout, PlatformScreen[] screens) = X11Platform.BuildLayout(
            [("HDMI-1", new Rectangle(1920, 0, 3840, 2160), false), ("DP-1", new Rectangle(0, 0, 1920, 1080), true)],
            new Rectangle(0, 0, 5760, 1040), 1f, null, new Dictionary<string, float> { ["HDMI-1"] = 2f });
        Assert.Equal("DP-1", screens[0].DeviceName);
        Assert.True(screens[0].Primary);
        Assert.Equal(new Rectangle(0, 0, 1920, 1080), screens[0].Bounds);
        Assert.Equal(new Rectangle(0, 0, 1920, 1040), screens[0].WorkingArea);

        // The monitor at the right keeps its bounds (the cut of the work area is less than half of it) and is placed
        // against the primary one in logical units.
        Assert.Equal(new Rectangle(1920, 0, 1920, 1080), screens[1].Bounds);
        Assert.Equal(2f, screens[1].Scale);
        Assert.Equal(2f, layout.FactorAt(new Point(2500, 500)));
        Assert.Equal(new Point(1920 + 1160, 200), layout.ToNative(new Point(2500, 100)));

        // WINFORMS_NT_SCALE overrides every monitor.
        (_, PlatformScreen[] forced) = X11Platform.BuildLayout([("A", new Rectangle(0, 0, 2000, 1000), true)], null, 1f, 2f, scales);
        Assert.Equal(new Rectangle(0, 0, 1000, 500), forced[0].Bounds);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ShapeRectangles_CoverTheOpaquePixels()
    {
        // 4x3: row 0 has a transparent corner on each side, rows 1 and 2 are opaque.
        uint o = 0xFF000000;
        uint[] pixels =
        [
            0, o, o, 0,
            o, o, o, o,
            o, o, o, o,
        ];
        List<Rectangle> rectangles = X11Window.ShapeRectangles(pixels, 4, 3);
        Assert.Equal([new Rectangle(1, 0, 2, 1), new Rectangle(0, 1, 4, 2)], rectangles);

        // Half transparent pixels with a threshold (the tray icon).
        Assert.Empty(X11Window.ShapeRectangles([0x40FFFFFFu], 1, 1, alphaThreshold: 128));
    }

    [Fact]
    public void DBusWriter_BuildsTheSignature_AndTheValuesReadBack()
    {
        // The dbusmenu GetLayout reply shape: u(ia{sv}av) with a nested variant, and the portal's v(v(u)).
        (string signature, var body) = DBusWriter.Build(w => w.UInt32(7).Struct(node => node.Int32(0)
            .Array("{sv}", d => d.Property("label", "s", v => v.String("Open")).Property("enabled", "b", v => v.Boolean(true)))
            .Array("v", a => a.Variant("(ia{sv}av)", v => v.Struct(child => child.Int32(1).Array("{sv}", _ => { }).Array("v", _ => { })))))
            .Variant("v", v => v.Variant("u", u => u.UInt32(1)))
            .Bytes([1, 2, 3]));
        Assert.Equal("u(ia{sv}av)vay", signature);

        List<DBusValue> values = DBusValue.ParseBody(body.ToArray(), signature, bigEndian: false);
        Assert.Equal(4, values.Count);
        Assert.Equal(7u, values[0].Value);
        DBusValue node = values[1];
        Assert.Equal('r', node.TypeCode);
        Assert.Equal(0, node.Children![0].Value);
        DBusValue label = node.Children[1].Children![0];
        Assert.Equal("label", label.Children![0].Value);
        Assert.Equal("Open", label.Children[1].Children![0].Value);
        Assert.Equal(true, node.Children[1].Children[1].Children![1].Children![0].Value);
        DBusValue child = node.Children[2].Children![0].Children![0];
        Assert.Equal("(ia{sv}av)", child.Signature);
        Assert.Equal(1, child.Children![0].Value);
        Assert.Equal(1u, values[2].Children![0].Children![0].Value);
        Assert.Equal(new object?[] { (byte)1, (byte)2, (byte)3 }, values[3].Children!.Select(b => b.Value));
    }

    [Fact]
    public void ShapedResizeProbe_MapsTheEdgesOfTheVisibleFrameToTheCutMargin()
    {
        // A 400x300 visible frame at (8, 8) in a surface with an 8-unit margin.
        Rectangle visible = new(8, 8, 400, 300);

        // Edges (6 units; 4 at the top) map just outside, in the margin.
        Assert.Equal(new Point(7, 150), X11Window.ShapedResizeProbe(new Point(10, 150), visible));
        Assert.Equal(new Point(408, 150), X11Window.ShapedResizeProbe(new Point(405, 150), visible));
        Assert.Equal(new Point(200, 7), X11Window.ShapedResizeProbe(new Point(200, 10), visible));
        Assert.Equal(new Point(200, 308), X11Window.ShapedResizeProbe(new Point(200, 303), visible));

        // Near a corner along an edge: the corner.
        Assert.Equal(new Point(7, 308), X11Window.ShapedResizeProbe(new Point(9, 300), visible));
        Assert.Equal(new Point(408, 7), X11Window.ShapedResizeProbe(new Point(400, 9), visible));

        // Inside, below the top zone (the caption), or outside the frame: nothing.
        Assert.Null(X11Window.ShapedResizeProbe(new Point(200, 150), visible));
        Assert.Null(X11Window.ShapedResizeProbe(new Point(200, 12), visible));
        Assert.Null(X11Window.ShapedResizeProbe(new Point(4, 150), visible));
        Assert.Null(X11Window.ShapedResizeProbe(new Point(10, 150), Rectangle.Empty));
    }

    [Theory]
    [InlineData(PlatformHitTest.Caption, 10, 20, 110, 70, 200, 100)]
    [InlineData(PlatformHitTest.Right, 10, 20, 100, 50, 210, 100)]
    [InlineData(PlatformHitTest.BottomLeft, -30, 40, 70, 50, 230, 140)]
    [InlineData(PlatformHitTest.Left, 190, 0, 250, 50, 50, 100)] // stopped by the minimum width (50)
    [InlineData(PlatformHitTest.Bottom, 0, 500, 100, 50, 200, 300)] // stopped by the maximum height (300)
    public void ResizedRectangle_MovesAndResizes(PlatformHitTest hit, int dx, int dy, int x, int y, int width, int height)
        => Assert.Equal(new Rectangle(x, y, width, height), X11Window.ResizedRectangle(new Rectangle(100, 50, 200, 100), hit, dx, dy, new Size(50, 40), new Size(0, 300)));

    [Fact]
    public void WindowState_FromNetWmState()
    {
        IntPtr hidden = 1, vertical = 2, horizontal = 3, fullscreen = 4, above = 5;
        Assert.Equal(FormWindowState.Normal, X11Window.StateFrom([above], hidden, vertical, horizontal, fullscreen));
        Assert.Equal(FormWindowState.Normal, X11Window.StateFrom([vertical], hidden, vertical, horizontal, fullscreen));
        Assert.Equal(FormWindowState.Maximized, X11Window.StateFrom([vertical, horizontal], hidden, vertical, horizontal, fullscreen));
        Assert.Equal(FormWindowState.Maximized, X11Window.StateFrom([fullscreen], hidden, vertical, horizontal, fullscreen));
        Assert.Equal(FormWindowState.Minimized, X11Window.StateFrom([vertical, horizontal, hidden], hidden, vertical, horizontal, fullscreen));
    }

    [Fact]
    public void Cursors_ArePremultipliedAndNamed()
    {
        Assert.Equal(0xFF102030u, X11Cursors.Premultiply(0xFF102030u));
        Assert.Equal(0u, X11Cursors.Premultiply(0x00FFFFFFu));
        Assert.Equal(0x80808080u, X11Cursors.Premultiply(0x80FFFFFFu));
        Assert.Equal("text", X11Cursors.ThemeNames(PlatformCursorShape.IBeam)[0]);
        Assert.Equal("nwse-resize", X11Cursors.ThemeNames(PlatformCursorShape.SizeNWSE)[0]);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input methods
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Preedit_DrawsAreApplied()
    {
        List<int> text = [];
        List<ulong> feedback = [];
        X11InputContext.ApplyDraw(text, feedback, 0, 0, [.. "nihon".Select(c => (int)c)], []);
        Assert.Equal("nihon", new string([.. text.Select(c => (char)c)]));

        // The input method converts the whole text to 日本 and highlights it (the target clause).
        X11InputContext.ApplyDraw(text, feedback, 0, 5, [0x65E5, 0x672C], [4, 4]);
        (string composition, int start, int length) = X11InputContext.ToComposition(text, feedback);
        Assert.Equal("日本", composition);
        Assert.Equal((0, 2), (start, length));

        // A code point beyond the BMP counts two UTF-16 units.
        Assert.Equal(3, X11InputContext.ToUtf16Index([0x1F600, 'a', 'b'], 2));
    }

    [Fact]
    public void InputStyle_PrefersOnTheSpot()
    {
        const long callbacks = 0x0002, position = 0x0004, nothing = 0x0008, statusNothing = 0x0400;
        HashSet<long> all = [callbacks | statusNothing, position | statusNothing, nothing | statusNothing];
        Assert.Equal(callbacks | statusNothing, X11InputMethod.PickStyle(all, null));
        Assert.Equal(position | statusNothing, X11InputMethod.PickStyle(all, "overthespot"));
        Assert.Equal(nothing | statusNothing, X11InputMethod.PickStyle(all, "root"));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Tray
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Tray_EncodesMenusAndIcons()
    {
        Assert.Equal("_Open", X11Tray.MenuLabel("&Open"));
        Assert.Equal("Save & close", X11Tray.MenuLabel("Save && close"));
        Assert.Equal("snake__case", X11Tray.MenuLabel("snake_case"));

        using Bitmap icon = new(2, 1);
        icon.SetPixel(0, 0, Color.FromArgb(0x80, 0x10, 0x20, 0x30));
        icon.SetPixel(1, 0, Color.FromArgb(0xFF, 0xFF, 0x00, 0x00));
        Assert.Equal(new byte[] { 0x80, 0x10, 0x20, 0x30, 0xFF, 0xFF, 0x00, 0x00 }, X11Tray.ArgbNetworkOrder(icon));
    }
}
