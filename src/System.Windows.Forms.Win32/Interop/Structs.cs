// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Win32.Interop;

// Win32 structures. All are blittable and declared with LayoutKind.Sequential and the natural alignment of their
// fields, which is the layout of the Windows SDK headers (8-byte packing): handles and pointers are nint, BOOL is int,
// DWORD/UINT are uint, WORD is ushort, WCHAR arrays are fixed char buffers. Their sizes on 32 and 64-bit processes are
// checked by Win32StructLayoutTests against the SDK values.

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int x;
    public int y;

    public POINT(int x, int y)
    {
        this.x = x;
        this.y = y;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct POINTL
{
    public int x;
    public int y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SIZE
{
    public int cx;
    public int cy;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int left;
    public int top;
    public int right;
    public int bottom;

    public RECT(int left, int top, int right, int bottom)
    {
        this.left = left;
        this.top = top;
        this.right = right;
        this.bottom = bottom;
    }

    public readonly int Width => right - left;

    public readonly int Height => bottom - top;

    public readonly Drawing.Rectangle ToRectangle() => Drawing.Rectangle.FromLTRB(left, top, right, bottom);

    public static RECT From(Drawing.Rectangle r) => new(r.Left, r.Top, r.Right, r.Bottom);
}

/// <summary>WNDCLASSEXW: 48 bytes (x86), 80 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WNDCLASSEXW
{
    public uint cbSize;
    public uint style;
    public nint lpfnWndProc;
    public int cbClsExtra;
    public int cbWndExtra;
    public nint hInstance;
    public nint hIcon;
    public nint hCursor;
    public nint hbrBackground;
    public nint lpszMenuName;
    public nint lpszClassName;
    public nint hIconSm;
}

/// <summary>MSG: 28 bytes (x86), 48 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MSG
{
    public nint hwnd;
    public uint message;
    public nint wParam;
    public nint lParam;
    public uint time;
    public POINT pt;
    public uint lPrivate;
}

/// <summary>PAINTSTRUCT: 64 bytes (x86), 72 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PAINTSTRUCT
{
    public nint hdc;
    public int fErase;
    public RECT rcPaint;
    public int fRestore;
    public int fIncUpdate;
    public fixed byte rgbReserved[32];
}

/// <summary>TRACKMOUSEEVENT: 16 bytes (x86), 24 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TRACKMOUSEEVENT
{
    public uint cbSize;
    public uint dwFlags;
    public nint hwndTrack;
    public uint dwHoverTime;
}

/// <summary>MINMAXINFO: 40 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MINMAXINFO
{
    public POINT ptReserved;
    public POINT ptMaxSize;
    public POINT ptMaxPosition;
    public POINT ptMinTrackSize;
    public POINT ptMaxTrackSize;
}

/// <summary>WINDOWPOS: 28 bytes (x86), 40 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WINDOWPOS
{
    public nint hwnd;
    public nint hwndInsertAfter;
    public int x;
    public int y;
    public int cx;
    public int cy;
    public uint flags;
}

/// <summary>BITMAPINFOHEADER: 40 bytes. Used alone as the BITMAPINFO of 32bpp BI_RGB DIB sections (no color table).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BITMAPINFOHEADER
{
    public uint biSize;
    public int biWidth;
    public int biHeight;
    public ushort biPlanes;
    public ushort biBitCount;
    public uint biCompression;
    public uint biSizeImage;
    public int biXPelsPerMeter;
    public int biYPelsPerMeter;
    public uint biClrUsed;
    public uint biClrImportant;
}

/// <summary>BLENDFUNCTION: 4 bytes (BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct BLENDFUNCTION
{
    public byte BlendOp;
    public byte BlendFlags;
    public byte SourceConstantAlpha;
    public byte AlphaFormat;
}

/// <summary>UPDATELAYEREDWINDOWINFO: 40 bytes (x86), 80 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct UPDATELAYEREDWINDOWINFO
{
    public uint cbSize;
    public nint hdcDst;
    public POINT* pptDst;
    public SIZE* psize;
    public nint hdcSrc;
    public POINT* pptSrc;
    public uint crKey;
    public BLENDFUNCTION* pblend;
    public uint dwFlags;
    public RECT* prcDirty;
}

/// <summary>ICONINFO: 20 bytes (x86), 32 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ICONINFO
{
    public int fIcon;
    public uint xHotspot;
    public uint yHotspot;
    public nint hbmMask;
    public nint hbmColor;
}

/// <summary>MONITORINFOEXW: 104 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MONITORINFOEXW
{
    public uint cbSize;
    public RECT rcMonitor;
    public RECT rcWork;
    public uint dwFlags;
    public fixed char szDevice[32];
}

/// <summary>COMPOSITIONFORM (imm.h): 28 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct COMPOSITIONFORM
{
    public uint dwStyle;
    public POINT ptCurrentPos;
    public RECT rcArea;
}

/// <summary>CANDIDATEFORM (imm.h): 32 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CANDIDATEFORM
{
    public uint dwIndex;
    public uint dwStyle;
    public POINT ptCurrentPos;
    public RECT rcArea;
}

/// <summary>NOTIFYICONDATAW (Vista and later layout): 956 bytes (x86), 976 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NOTIFYICONDATAW
{
    public uint cbSize;
    public nint hWnd;
    public uint uID;
    public uint uFlags;
    public uint uCallbackMessage;
    public nint hIcon;
    public fixed char szTip[128];
    public uint dwState;
    public uint dwStateMask;
    public fixed char szInfo[256];
    public uint uTimeoutOrVersion;
    public fixed char szInfoTitle[64];
    public uint dwInfoFlags;
    public Guid guidItem;
    public nint hBalloonIcon;
}

/// <summary>SHELLEXECUTEINFOW: 60 bytes (x86), 112 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SHELLEXECUTEINFOW
{
    public uint cbSize;
    public uint fMask;
    public nint hwnd;
    public nint lpVerb;
    public nint lpFile;
    public nint lpParameters;
    public nint lpDirectory;
    public int nShow;
    public nint hInstApp;
    public nint lpIDList;
    public nint lpClass;
    public nint hkeyClass;
    public uint dwHotKey;
    public nint hIconOrMonitor;
    public nint hProcess;
}

/// <summary>FORMATETC: 20 bytes (x86), 32 bytes (x64).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FORMATETC
{
    public ushort cfFormat;
    public nint ptd;
    public uint dwAspect;
    public int lindex;
    public uint tymed;
}

/// <summary>STGMEDIUM: 12 bytes (x86), 24 bytes (x64). The union is pointer-sized (HGLOBAL for TYMED_HGLOBAL).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct STGMEDIUM
{
    public uint tymed;
    public nint unionmember;
    public nint pUnkForRelease;
}

/// <summary>RGNDATAHEADER: 32 bytes, followed by the RECTs of the region.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RGNDATAHEADER
{
    public uint dwSize;
    public uint iType;
    public uint nCount;
    public uint nRgnSize;
    public RECT rcBound;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct OPENFILENAMEW
{
    public uint lStructSize;
    public nint hwndOwner;
    public nint hInstance;
    public char* lpstrFilter;
    public char* lpstrCustomFilter;
    public uint nMaxCustFilter;
    public uint nFilterIndex;
    public char* lpstrFile;
    public uint nMaxFile;
    public char* lpstrFileTitle;
    public uint nMaxFileTitle;
    public char* lpstrInitialDir;
    public char* lpstrTitle;
    public uint Flags;
    public ushort nFileOffset;
    public ushort nFileExtension;
    public char* lpstrDefExt;
    public nint lCustData;
    public nint lpfnHook;
    public char* lpTemplateName;
    public void* pvReserved;
    public uint dwReserved;
    public uint FlagsEx;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DWM_BLURBEHIND
{
    public uint dwFlags;
    public int fEnable;
    public nint hRgnBlur;
    public int fTransitionOnMaximized;
}
