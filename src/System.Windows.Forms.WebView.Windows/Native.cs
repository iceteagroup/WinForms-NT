// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Edge;

/// <summary>The few Win32 functions of the WebView2 host: the clipping child window, its region, focus.</summary>
/// <remarks>
///  All functions are <c>WINAPI</c> (<c>__stdcall</c>, which is the only convention on x64 and arm64); handles are
///  pointer-sized, <c>BOOL</c> is a 4-byte <see cref="int"/>. Only blittable types are used, so no marshalling stubs run.
/// </remarks>
internal static unsafe partial class User32
{
    private const string Lib = "user32.dll";

    public const uint WS_CHILD = 0x40000000;
    public const uint WS_CLIPSIBLINGS = 0x04000000;
    public const uint WS_CLIPCHILDREN = 0x02000000;
    public const uint WS_EX_NOPARENTNOTIFY = 0x00000004;

    public const int SW_HIDE = 0;
    public const int SW_SHOWNOACTIVATE = 4;

    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_NOOWNERZORDER = 0x0200;

    public const uint WM_DESTROY = 0x0002;
    public const uint WM_ERASEBKGND = 0x0014;
    public const uint WM_APP = 0x8000;

    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const uint WINEVENT_OUTOFCONTEXT = 0;
    public const int OBJID_WINDOW = 0;

    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEXW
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

    [DllImport(Lib, EntryPoint = "RegisterClassExW", SetLastError = true)]
    public static extern ushort RegisterClassEx(WNDCLASSEXW* wc);

    [DllImport(Lib, EntryPoint = "CreateWindowExW", SetLastError = true)]
    public static extern nint CreateWindowEx(uint exStyle, char* className, char* windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport(Lib, EntryPoint = "DefWindowProcW")]
    public static extern nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport(Lib)]
    public static extern int DestroyWindow(nint hwnd);

    [DllImport(Lib)]
    public static extern int SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport(Lib)]
    public static extern int ShowWindow(nint hwnd, int command);

    [DllImport(Lib)]
    public static extern int SetWindowRgn(nint hwnd, nint region, int redraw);

    [DllImport(Lib)]
    public static extern nint SetFocus(nint hwnd);

    [DllImport(Lib)]
    public static extern nint GetFocus();

    [DllImport(Lib)]
    public static extern int IsChild(nint parent, nint hwnd);

    [DllImport(Lib)]
    public static extern int IsWindow(nint hwnd);

    [DllImport(Lib, EntryPoint = "PostMessageW")]
    public static extern int PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport(Lib, EntryPoint = "SendMessageW")]
    public static extern nint SendMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [DllImport(Lib, EntryPoint = "RegisterWindowMessageW")]
    public static extern uint RegisterWindowMessage(char* name);

    [DllImport(Lib)]
    public static extern short GetKeyState(int virtualKey);

    [DllImport(Lib)]
    public static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module, nint callback, uint processId, uint threadId, uint flags);

    [DllImport(Lib)]
    public static extern int UnhookWinEvent(nint hook);

    [DllImport(Lib)]
    public static extern uint GetWindowThreadProcessId(nint hwnd, uint* processId);
}

internal static partial class Gdi32
{
    private const string Lib = "gdi32.dll";

    public const int RGN_OR = 2;

    [DllImport(Lib)]
    public static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport(Lib)]
    public static extern int CombineRgn(nint destination, nint source1, nint source2, int mode);

    [DllImport(Lib)]
    public static extern int DeleteObject(nint handle);
}

internal static partial class Kernel32
{
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    public static extern nint GetModuleHandle(nint moduleName);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();
}
