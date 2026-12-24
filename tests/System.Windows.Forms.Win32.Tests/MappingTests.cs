// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace System.Windows.Forms.Win32.Tests;

public class MappingTests
{
    [Theory]
    [InlineData(10, 20, 10, 20)]
    [InlineData(-5, -7, -5, -7)]          // captured mouse left of / above the window
    [InlineData(-32768, 32767, -32768, 32767)]
    [InlineData(65535, 65534, -1, -2)]     // GET_X_LPARAM sign-extends the low word
    public void GetXYLParam_AreSignedWords(int low, int high, int x, int y)
    {
        nint lParam = Win32Mapping.MakeLParam(low, high);
        Assert.Equal(x, Win32Mapping.GetXLParam(lParam));
        Assert.Equal(y, Win32Mapping.GetYLParam(lParam));
        Assert.Equal(new Point(x, y), Win32Mapping.GetPoint(lParam));
    }

    [Fact]
    public void GetXYLParam_IgnoreTheUpperHalfOf64BitValues()
    {
        // On 64-bit Windows, lParam of mouse messages may carry garbage in the upper 32 bits.
        nint lParam = unchecked((nint)0x1234_5678_FFFE_0003);
        if (IntPtr.Size == 8)
        {
            Assert.Equal(3, Win32Mapping.GetXLParam(lParam));
            Assert.Equal(-2, Win32Mapping.GetYLParam(lParam));
        }
    }

    [Theory]
    [InlineData(120, 120)]
    [InlineData(-120, -120)]
    [InlineData(240, 240)]
    [InlineData(-30, -30)]
    public void WheelDelta_IsTheSignedHighWord(int delta, int expected)
    {
        nint wParam = Win32Mapping.MakeLParam(0x0008 /* MK_SHIFT */, delta);
        Assert.Equal(expected, Win32Mapping.GetWheelDelta(wParam));
    }

    [Theory]
    [InlineData(WM_LBUTTONDOWN, 0, MouseButtons.Left, true, 1)]
    [InlineData(WM_LBUTTONDBLCLK, 0, MouseButtons.Left, true, 2)]
    [InlineData(WM_LBUTTONUP, 0, MouseButtons.Left, false, 1)]
    [InlineData(WM_RBUTTONDBLCLK, 0, MouseButtons.Right, true, 2)]
    [InlineData(WM_MBUTTONUP, 0, MouseButtons.Middle, false, 1)]
    [InlineData(WM_XBUTTONDOWN, 1, MouseButtons.XButton1, true, 1)]
    [InlineData(WM_XBUTTONUP, 2, MouseButtons.XButton2, false, 1)]
    [InlineData(WM_XBUTTONDBLCLK, 2, MouseButtons.XButton2, true, 2)]
    [InlineData(WM_NCLBUTTONDOWN, 0, MouseButtons.Left, true, 1)]
    [InlineData(WM_MOUSEMOVE, 0, MouseButtons.None, false, 1)]
    public void GetButton_MapsButtonMessages(uint message, int xButton, MouseButtons button, bool down, int clicks)
    {
        nint wParam = Win32Mapping.MakeLParam(0, xButton);
        Assert.Equal(button, Win32Mapping.GetButton(message, wParam, out bool isDown, out int count));
        Assert.Equal(down, isDown);
        Assert.Equal(clicks, count);
    }

    [Theory]
    [InlineData(0x41, Keys.A)]
    [InlineData(0x30, Keys.D0)]
    [InlineData(0x0D, Keys.Return)]
    [InlineData(0x10, Keys.ShiftKey)]
    [InlineData(0x11, Keys.ControlKey)]
    [InlineData(0x12, Keys.Menu)]
    [InlineData(0x79, Keys.F10)]
    [InlineData(0x87, Keys.F24)]
    [InlineData(0x60, Keys.NumPad0)]
    [InlineData(0x6E, Keys.Decimal)]
    [InlineData(0x2E, Keys.Delete)]
    [InlineData(0x5B, Keys.LWin)]
    [InlineData(0xBA, Keys.OemSemicolon)]
    [InlineData(0xE2, Keys.OemBackslash)]
    [InlineData(0xAD, Keys.VolumeMute)]
    [InlineData(0xE5, Keys.None)]   // VK_PROCESSKEY: the IME owns the key
    [InlineData(0xE7, Keys.None)]   // VK_PACKET: injected Unicode, delivered as WM_CHAR
    [InlineData(0, Keys.None)]
    [InlineData(0xFF, Keys.None)]
    public void MapVirtualKey_IsTheWindowsFormsKeyCode(int virtualKey, Keys expected)
        => Assert.Equal(expected, Win32Mapping.MapVirtualKey(virtualKey));

    [Fact]
    public void Modifiers_And_Repeat()
    {
        Assert.Equal(Keys.Shift | Keys.Alt, Win32Mapping.Modifiers(true, false, true));
        Assert.Equal(Keys.Control, Win32Mapping.Modifiers(false, true, false));
        Assert.Equal(Keys.None, Win32Mapping.Modifiers(false, false, false));
        Assert.True(Win32Mapping.IsRepeat(0x4000_0001));
        Assert.False(Win32Mapping.IsRepeat(0x0000_0001));
        Assert.False(Win32Mapping.SysKeyGoesToDefault(VK_F4));
        Assert.False(Win32Mapping.SysKeyGoesToDefault(VK_F10));
        Assert.False(Win32Mapping.SysKeyGoesToDefault(VK_MENU));
    }

    [Fact]
    public void Characters_ControlCharactersAreNotText_SurrogatePairsAreJoined()
    {
        char pending = '\0';
        Assert.Equal("a", Win32Mapping.AccumulateCharacter(ref pending, 'a'));
        Assert.Equal("é", Win32Mapping.AccumulateCharacter(ref pending, 'é'));
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, '\b'));
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, '\r'));
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, (char)1));    // Ctrl+A
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, (char)0x7F)); // Ctrl+Backspace

        string emoji = "😀";
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, emoji[0]));
        Assert.Equal(emoji, Win32Mapping.AccumulateCharacter(ref pending, emoji[1]));
        Assert.Equal('\0', pending);

        // A lone low surrogate is dropped.
        Assert.Null(Win32Mapping.AccumulateCharacter(ref pending, emoji[1]));

        Assert.Equal(emoji, Win32Mapping.FromCodePoint(0x1F600));
        Assert.Null(Win32Mapping.FromCodePoint(0x0D));
        Assert.Null(Win32Mapping.FromCodePoint(0xD800));
    }

    [Fact]
    public void CompositionSelection_IsTheTargetClause()
    {
        // "かんじ|へんかん" with the second clause being converted.
        byte[] attributes = [2, 2, 2, ATTR_TARGET_CONVERTED, ATTR_TARGET_CONVERTED, ATTR_TARGET_CONVERTED, ATTR_TARGET_CONVERTED];
        Assert.Equal((3, 4), Win32Mapping.CompositionSelection(attributes, 7));
        Assert.Equal((5, 0), Win32Mapping.CompositionSelection([0, 0, 0, 0, 0], 5));
        Assert.Equal((0, 0), Win32Mapping.CompositionSelection([], -1));
    }

    [Theory]
    [InlineData(PlatformHitTest.Client, HTCLIENT)]
    [InlineData(PlatformHitTest.Caption, HTCAPTION)]
    [InlineData(PlatformHitTest.Left, HTLEFT)]
    [InlineData(PlatformHitTest.Right, HTRIGHT)]
    [InlineData(PlatformHitTest.Top, HTTOP)]
    [InlineData(PlatformHitTest.Bottom, HTBOTTOM)]
    [InlineData(PlatformHitTest.TopLeft, HTTOPLEFT)]
    [InlineData(PlatformHitTest.TopRight, HTTOPRIGHT)]
    [InlineData(PlatformHitTest.BottomLeft, HTBOTTOMLEFT)]
    [InlineData(PlatformHitTest.BottomRight, HTBOTTOMRIGHT)]
    [InlineData(PlatformHitTest.Transparent, HTTRANSPARENT)]
    [InlineData(PlatformHitTest.MaximizeButton, HTMAXBUTTON)]
    [InlineData(PlatformHitTest.MinimizeButton, HTMINBUTTON)]
    [InlineData(PlatformHitTest.CloseButton, HTCLOSE)]
    public void HitTest_MapsToWmNcHitTestCodes(PlatformHitTest hit, int expected)
        => Assert.Equal(expected, Win32Mapping.ToNativeHitTest(hit));

    [Fact]
    public void HitTest_CodesHaveTheSdkValues()
    {
        Assert.Equal(-1, HTTRANSPARENT);
        Assert.Equal(1, HTCLIENT);
        Assert.Equal(2, HTCAPTION);
        Assert.Equal(8, HTMINBUTTON);
        Assert.Equal(9, HTMAXBUTTON);
        Assert.Equal(10, HTLEFT);
        Assert.Equal(17, HTBOTTOMRIGHT);
        Assert.Equal(20, HTCLOSE);
    }

    [Theory]
    [InlineData(HTMAXBUTTON, true)]
    [InlineData(HTMINBUTTON, true)]
    [InlineData(HTCLOSE, true)]
    [InlineData(HTCAPTION, false)]
    [InlineData(HTCLIENT, false)]
    [InlineData(HTLEFT, false)]
    [InlineData(HTTRANSPARENT, false)]
    public void HitTest_CaptionButtonsStayManaged(int hit, bool managed)
        => Assert.Equal(managed, Win32Mapping.IsManagedCaptionButton(hit));

    /// <summary>
    ///  WindowChrome (docs/WINDOWCHROME.md): the WM_NCHITTEST answers of a form with a custom title bar, through the
    ///  managed hit test and the mapping (the theme buttons, the caption band, a control set as maximize button).
    /// </summary>
    [Fact]
    public void WindowChrome_WmNcHitTestCodes()
    {
        System.Windows.Forms.Platform.Headless.HeadlessPlatform platform = new(new System.Drawing.Size(1280, 800));
        TestPlatforms.DisposeLeftover();
        System.Windows.Forms.NTPlatform.Reset(platform);
        System.Windows.Forms.NTDispatcher.Reset();
        System.Windows.Forms.NTDispatcher.EnsureUIThread();
        try
        {
            System.Windows.Forms.Application.SetTheme("windows11-light");
            using System.Windows.Forms.Form form = new()
            {
                StartPosition = System.Windows.Forms.FormStartPosition.Manual,
                Bounds = new System.Drawing.Rectangle(0, 0, 400, 300),
                WindowChrome = new System.Windows.Forms.WindowChrome(),
            };
            System.Windows.Forms.Button maximize = new() { Bounds = new System.Drawing.Rectangle(100, 100, 40, 30) };
            System.Windows.Forms.WindowChrome.SetHitTest(maximize, System.Windows.Forms.WindowChromeHitTest.Maximize);
            form.Controls.Add(maximize);
            form.Show();
            var window = (System.Windows.Forms.Platform.Headless.HeadlessWindow)form.NTOwnWindow!.Window;
            int Code(int x, int y) => Win32Mapping.ToNativeHitTest(window.Sink.HitTest(new System.Drawing.Point(x, y)));

            Assert.Equal(HTCAPTION, Code(150, 15));
            Assert.Equal(HTCLOSE, Code(370, 15));
            Assert.Equal(HTMAXBUTTON, Code(325, 15));
            Assert.Equal(HTMINBUTTON, Code(280, 15));
            Assert.Equal(HTMAXBUTTON, Code(7 + 110, 110));
            Assert.Equal(HTCLIENT, Code(200, 200));
            Assert.Equal(HTLEFT, Code(3, 150));
            Assert.Equal(HTBOTTOMRIGHT, Code(396, 297));
        }
        finally
        {
            System.Windows.Forms.NTPlatform.Reset(null);
            System.Windows.Forms.NTDispatcher.Reset();
        }
    }

    [Fact]
    public void Cursors_MapToSystemCursors()
    {
        Assert.Equal(IDC_ARROW, Win32Mapping.ToSystemCursor(PlatformCursorShape.Default));
        Assert.Equal(IDC_IBEAM, Win32Mapping.ToSystemCursor(PlatformCursorShape.IBeam));
        Assert.Equal(IDC_HAND, Win32Mapping.ToSystemCursor(PlatformCursorShape.Hand));
        Assert.Equal(IDC_SIZEWE, Win32Mapping.ToSystemCursor(PlatformCursorShape.VSplit));
        Assert.Equal(IDC_SIZENS, Win32Mapping.ToSystemCursor(PlatformCursorShape.HSplit));
        Assert.Equal(0, Win32Mapping.ToSystemCursor(PlatformCursorShape.Hidden));
        foreach (PlatformCursorShape shape in Enum.GetValues<PlatformCursorShape>())
        {
            int id = Win32Mapping.ToSystemCursor(shape);
            Assert.True(id == 0 || id is >= 32512 and <= 32651, $"{shape}: {id}");
        }
    }

    [Fact]
    public void Styles_SizableForm_IsPopupWithNativeSizingAndAnimations()
    {
        (uint style, uint ex) = Win32Mapping.GetStyles(new PlatformWindowOptions { Kind = PlatformWindowKind.Normal, Resizable = true, Transparent = true });
        Assert.Equal(WS_POPUP, style & WS_POPUP);
        Assert.Equal(WS_CAPTION, style & WS_CAPTION);
        Assert.Equal(WS_THICKFRAME | WS_MAXIMIZEBOX | WS_MINIMIZEBOX | WS_SYSMENU, style & (WS_THICKFRAME | WS_MAXIMIZEBOX | WS_MINIMIZEBOX | WS_SYSMENU));
        Assert.Equal(WS_EX_LAYERED | WS_EX_APPWINDOW, ex);
        Assert.Equal(PixelMode.PremultipliedHitTestable, Win32Mapping.GetPixelMode(new PlatformWindowOptions { Resizable = true, Transparent = true }, layered: true));
        Assert.Equal(PixelMode.Premultiplied, Win32Mapping.GetPixelMode(new PlatformWindowOptions { Resizable = true, Transparent = true }, layered: true, normalState: false));
    }

    [Fact]
    public void Styles_BorderlessForm_HasNoFrame_AndIsOpaque()
    {
        (uint style, uint ex) = Win32Mapping.GetStyles(new PlatformWindowOptions { Kind = PlatformWindowKind.Normal, Resizable = false, ShowInTaskbar = false });
        Assert.Equal(0u, style & (WS_CAPTION | WS_THICKFRAME | WS_MAXIMIZEBOX));
        Assert.Equal(WS_EX_TOOLWINDOW, ex);
        Assert.Equal(PixelMode.Opaque, Win32Mapping.GetPixelMode(new PlatformWindowOptions(), layered: false));
    }

    [Fact]
    public void Styles_PopupsAndTooltips_NeverActivate()
    {
        (uint popupStyle, uint popup) = Win32Mapping.GetStyles(new PlatformWindowOptions { Kind = PlatformWindowKind.Popup });
        Assert.Equal(WS_POPUP | WS_CLIPCHILDREN, popupStyle);
        Assert.Equal(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST, popup);
        (_, uint tooltip) = Win32Mapping.GetStyles(new PlatformWindowOptions { Kind = PlatformWindowKind.Tooltip });
        Assert.Equal(WS_EX_TRANSPARENT | WS_EX_LAYERED, tooltip & (WS_EX_TRANSPARENT | WS_EX_LAYERED));
        Assert.Equal(PixelMode.Premultiplied, Win32Mapping.GetPixelMode(new PlatformWindowOptions { Kind = PlatformWindowKind.Popup, Transparent = true }, layered: true));
        (_, uint owned) = Win32Mapping.GetStyles(new PlatformWindowOptions { Kind = PlatformWindowKind.Owned, TopMost = true });
        Assert.Equal(WS_EX_TOPMOST, owned);
    }
}
