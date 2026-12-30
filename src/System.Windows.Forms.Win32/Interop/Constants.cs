// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Win32.Interop;

/// <summary>Constants of the Windows SDK headers (winuser.h, wingdi.h, imm.h, ole2.h, shellapi.h, dwmapi.h).</summary>
internal static class Win32Const
{
    // Window messages
    public const uint WM_NULL = 0x0000;
    public const uint WM_CREATE = 0x0001;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_SIZE = 0x0005;
    public const uint WM_ACTIVATE = 0x0006;
    public const uint WM_PAINT = 0x000F;
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_SHOWWINDOW = 0x0018;
    public const uint WM_QUIT = 0x0012;
    public const uint WM_ERASEBKGND = 0x0014;
    public const uint WM_SETTINGCHANGE = 0x001A;
    public const uint WM_SETCURSOR = 0x0020;
    public const uint WM_MOUSEACTIVATE = 0x0021;
    public const uint WM_GETMINMAXINFO = 0x0024;
    public const uint WM_WINDOWPOSCHANGING = 0x0046;
    public const uint WM_WINDOWPOSCHANGED = 0x0047;
    public const uint WM_DISPLAYCHANGE = 0x007E;
    public const uint WM_SETICON = 0x0080;
    public const uint WM_NCCREATE = 0x0081;
    public const uint WM_NCDESTROY = 0x0082;
    public const uint WM_GETOBJECT = 0x003D;
    public const uint WM_NCCALCSIZE = 0x0083;
    public const uint WM_NCHITTEST = 0x0084;
    public const uint WM_NCPAINT = 0x0085;
    public const uint WM_NCACTIVATE = 0x0086;
    public const uint WM_NCMOUSEMOVE = 0x00A0;
    public const uint WM_NCLBUTTONDOWN = 0x00A1;
    public const uint WM_NCLBUTTONUP = 0x00A2;
    public const uint WM_NCLBUTTONDBLCLK = 0x00A3;
    public const uint WM_NCRBUTTONDOWN = 0x00A4;
    public const uint WM_NCRBUTTONUP = 0x00A5;
    public const uint WM_NCRBUTTONDBLCLK = 0x00A6;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_CHAR = 0x0102;
    public const uint WM_DEADCHAR = 0x0103;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSKEYUP = 0x0105;
    public const uint WM_SYSCHAR = 0x0106;
    public const uint WM_SYSDEADCHAR = 0x0107;
    public const uint WM_UNICHAR = 0x0109;
    public const uint WM_IME_STARTCOMPOSITION = 0x010D;
    public const uint WM_IME_ENDCOMPOSITION = 0x010E;
    public const uint WM_IME_COMPOSITION = 0x010F;
    public const uint WM_SYSCOMMAND = 0x0112;
    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_LBUTTONDBLCLK = 0x0203;
    public const uint WM_RBUTTONDOWN = 0x0204;
    public const uint WM_RBUTTONUP = 0x0205;
    public const uint WM_RBUTTONDBLCLK = 0x0206;
    public const uint WM_MBUTTONDOWN = 0x0207;
    public const uint WM_MBUTTONUP = 0x0208;
    public const uint WM_MBUTTONDBLCLK = 0x0209;
    public const uint WM_MOUSEWHEEL = 0x020A;
    public const uint WM_XBUTTONDOWN = 0x020B;
    public const uint WM_XBUTTONUP = 0x020C;
    public const uint WM_XBUTTONDBLCLK = 0x020D;
    public const uint WM_MOUSEHWHEEL = 0x020E;
    public const uint WM_CAPTURECHANGED = 0x0215;
    public const uint WM_DROPFILES = 0x0233;
    public const uint WM_IME_SETCONTEXT = 0x0281;
    public const uint WM_IME_CHAR = 0x0286;
    public const uint WM_NCMOUSELEAVE = 0x02A2;
    public const uint WM_MOUSELEAVE = 0x02A3;
    public const uint WM_DPICHANGED = 0x02E0;
    public const uint WM_GETDPISCALEDSIZE = 0x02E4;
    public const uint WM_APP = 0x8000;

    // Window styles
    public const uint WS_POPUP = 0x80000000;
    public const uint WS_CLIPCHILDREN = 0x02000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_SYSMENU = 0x00080000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_MINIMIZEBOX = 0x00020000;
    public const uint WS_MAXIMIZEBOX = 0x00010000;
    public const uint WS_EX_TOPMOST = 0x00000008;
    public const uint WS_EX_ACCEPTFILES = 0x00000010;
    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_APPWINDOW = 0x00040000;
    public const uint WS_EX_LAYERED = 0x00080000;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const uint CS_DBLCLKS = 0x0008;

    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;

    // ShowWindow
    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_MAXIMIZE = 3;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_SHOW = 5;
    public const int SW_MINIMIZE = 6;
    public const int SW_SHOWMINNOACTIVE = 7;
    public const int SW_SHOWNA = 8;
    public const int SW_RESTORE = 9;

    // SetWindowPos
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_HIDEWINDOW = 0x0080;
    public const uint SWP_NOOWNERZORDER = 0x0200;
    public static readonly nint HWND_TOP = 0;
    public static readonly nint HWND_TOPMOST = -1;
    public const uint GW_HWNDPREV = 3;
    public const uint GW_OWNER = 4;
    public static readonly nint HWND_NOTOPMOST = -2;

    // WM_NCHITTEST results
    public const int HTTRANSPARENT = -1;
    public const int HTNOWHERE = 0;
    public const int HTCLIENT = 1;
    public const int HTCAPTION = 2;
    public const int HTMAXBUTTON = 9;
    public const int HTMINBUTTON = 8;
    public const int HTCLOSE = 20;
    public const int HTLEFT = 10;
    public const int HTRIGHT = 11;
    public const int HTTOP = 12;
    public const int HTTOPLEFT = 13;
    public const int HTTOPRIGHT = 14;
    public const int HTBOTTOM = 15;
    public const int HTBOTTOMLEFT = 16;
    public const int HTBOTTOMRIGHT = 17;

    public const int MA_NOACTIVATE = 3;
    public const uint TME_LEAVE = 0x00000002;
    public const uint TME_NONCLIENT = 0x00000010;
    public const int WA_INACTIVE = 0;
    public const uint SC_KEYMENU = 0xF100;
    public const uint ULW_ALPHA = 0x00000002;
    public const uint LWA_ALPHA = 0x00000002;
    public const byte AC_SRC_OVER = 0x00;
    public const byte AC_SRC_ALPHA = 0x01;

    // Message loop
    public const uint QS_ALLINPUT = 0x04FF;
    public const uint MWMO_INPUTAVAILABLE = 0x0004;
    public const uint PM_REMOVE = 0x0001;
    public const uint INFINITE = 0xFFFFFFFF;

    // GDI
    public const uint DIB_RGB_COLORS = 0;
    public const uint BI_RGB = 0;
    public const uint BI_BITFIELDS = 3;
    public const uint SRCCOPY = 0x00CC0020;
    public const uint CAPTUREBLT = 0x40000000;
    public const uint RDH_RECTANGLES = 1;
    public const uint PW_RENDERFULLCONTENT = 0x00000002;

    // Monitors and DPI
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint MONITORINFOF_PRIMARY = 1;
    public const int MDT_EFFECTIVE_DPI = 0;
    public static readonly nint DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4;

    // Icons, cursors and metrics
    public const int ICON_SMALL = 0;
    public const int ICON_BIG = 1;
    public const int SM_CXICON = 11;
    public const int SM_MOUSEPRESENT = 19;
    public const int SM_SWAPBUTTON = 23;
    public const int SM_CXDOUBLECLK = 36;
    public const int SM_CYDOUBLECLK = 37;
    public const int SM_CMOUSEBUTTONS = 43;
    public const int SM_CXSMICON = 49;
    public const int SM_CXDRAG = 68;
    public const int SM_CYDRAG = 69;
    public const int SM_MOUSEWHEELPRESENT = 75;
    public const uint SPI_GETKEYBOARDSPEED = 0x000A;
    public const uint SPI_GETKEYBOARDDELAY = 0x0016;
    public const uint SPI_GETMOUSEHOVERWIDTH = 0x0062;
    public const uint SPI_GETMOUSEHOVERHEIGHT = 0x0064;
    public const uint SPI_GETMOUSEHOVERTIME = 0x0066;
    public const uint SPI_GETWHEELSCROLLLINES = 0x0068;
    public const uint SPI_GETWHEELSCROLLCHARS = 0x006C;
    public const uint SPI_GETFONTSMOOTHING = 0x004A;
    public const uint SPI_GETFONTSMOOTHINGTYPE = 0x200A;
    public const uint SPI_GETFONTSMOOTHINGCONTRAST = 0x200C;
    public const uint SPI_GETFONTSMOOTHINGORIENTATION = 0x2012;
    public const int FE_FONTSMOOTHINGCLEARTYPE = 2;
    public const int FE_FONTSMOOTHINGORIENTATIONBGR = 0;
    public const uint SPI_SETDESKWALLPAPER = 0x0014;
    public const uint SPI_GETDESKWALLPAPER = 0x0073;
    public const uint WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
    public const int COLOR_DESKTOP = 1;
    public const int IDC_ARROW = 32512;
    public const int IDC_IBEAM = 32513;
    public const int IDC_WAIT = 32514;
    public const int IDC_CROSS = 32515;
    public const int IDC_UPARROW = 32516;
    public const int IDC_SIZENWSE = 32642;
    public const int IDC_SIZENESW = 32643;
    public const int IDC_SIZEWE = 32644;
    public const int IDC_SIZENS = 32645;
    public const int IDC_SIZEALL = 32646;
    public const int IDC_NO = 32648;
    public const int IDC_HAND = 32649;
    public const int IDC_APPSTARTING = 32650;
    public const int IDC_HELP = 32651;

    // Virtual keys
    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;
    public const int VK_MBUTTON = 0x04;
    public const int VK_XBUTTON1 = 0x05;
    public const int VK_XBUTTON2 = 0x06;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_CAPITAL = 0x14;
    public const int VK_SPACE = 0x20;
    public const int VK_INSERT = 0x2D;
    public const int VK_F4 = 0x73;
    public const int VK_F10 = 0x79;
    public const int VK_NUMLOCK = 0x90;
    public const int VK_SCROLL = 0x91;
    public const int VK_PROCESSKEY = 0xE5;
    public const int VK_PACKET = 0xE7;

    // IMM32
    public const uint GCS_COMPSTR = 0x0008;
    public const uint GCS_COMPATTR = 0x0010;
    public const uint GCS_CURSORPOS = 0x0080;
    public const uint GCS_RESULTSTR = 0x0800;
    public const uint CFS_POINT = 0x0002;
    public const uint CFS_EXCLUDE = 0x0080;
    public const uint ISC_SHOWUICOMPOSITIONWINDOW = 0x80000000;
    public const uint IACE_DEFAULT = 0x0010;
    public const uint NI_COMPOSITIONSTR = 0x0015;
    public const uint CPS_COMPLETE = 0x0001;
    public const byte ATTR_TARGET_CONVERTED = 0x01;
    public const byte ATTR_TARGET_NOTCONVERTED = 0x03;

    // Clipboard, OLE
    public const ushort CF_TEXT = 1;
    public const ushort CF_DIB = 8;
    public const ushort CF_UNICODETEXT = 13;
    public const ushort CF_HDROP = 15;
    public const ushort CF_DIBV5 = 17;
    public const uint GMEM_MOVEABLE = 0x0002;
    public const uint TYMED_HGLOBAL = 1;
    public const uint DVASPECT_CONTENT = 1;
    public const uint DATADIR_GET = 1;
    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_NOTIMPL = unchecked((int)0x80004001);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int E_UNEXPECTED = unchecked((int)0x8000FFFF);
    public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);
    public const int DV_E_FORMATETC = unchecked((int)0x80040064);
    public const int DV_E_TYMED = unchecked((int)0x80040069);
    public const int DV_E_DVASPECT = unchecked((int)0x8004006B);
    public const int OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003);
    public const int DATA_S_SAMEFORMATETC = 0x00040130;
    public const int DRAGDROP_S_DROP = 0x00040100;
    public const int DRAGDROP_S_CANCEL = 0x00040101;
    public const int DRAGDROP_S_USEDEFAULTCURSORS = 0x00040102;
    public const uint MK_LBUTTON = 0x0001;
    public const uint MK_RBUTTON = 0x0002;
    public const uint MK_MBUTTON = 0x0010;

    // Shell
    public const uint NIM_ADD = 0;
    public const uint NIM_MODIFY = 1;
    public const uint NIM_DELETE = 2;
    public const uint NIF_MESSAGE = 0x01;
    public const uint NIF_ICON = 0x02;
    public const uint NIF_TIP = 0x04;
    public const uint MF_STRING = 0x0000;
    public const uint MF_GRAYED = 0x0001;
    public const uint MF_CHECKED = 0x0008;
    public const uint MF_POPUP = 0x0010;
    public const uint MF_SEPARATOR = 0x0800;
    public const uint TPM_RIGHTBUTTON = 0x0002;
    public const uint TPM_NONOTIFY = 0x0080;
    public const uint TPM_RETURNCMD = 0x0100;
    public const uint SEE_MASK_NOASYNC = 0x00000100;

    // DWM
    public const uint DWM_BB_ENABLE = 1;
    public const uint DWM_BB_BLURREGION = 2;
    public const int BLACK_BRUSH = 4;
    public const uint DWMWA_TRANSITIONS_FORCEDISABLED = 3;
    public const uint DWMWA_EXCLUDED_FROM_PEEK = 12;
    public const uint DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    public const uint DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const uint DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const uint DWMWA_BORDER_COLOR = 34;
    public const int DWMWCP_DONOTROUND = 1;
    public const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

    public const uint MB_OK = 0x00000000;
}
