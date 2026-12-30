// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Win32.Interop;

// The Win32 functions of the backend, with source-generated LibraryImport stubs. Every signature is blittable: handles
// and pointer-sized values are nint/nuint, BOOL is int (never marshalled as bool), strings are passed as char* to the
// W entry points, out parameters are pointers. All functions are WINAPI (__stdcall on x86, the only convention on x64
// and arm64), which is LibraryImport's default (StdCall on x86). GetWindowLong/SetWindowLong are only used for
// GWL_STYLE and GWL_EXSTYLE, which are 32-bit values on both 32 and 64-bit Windows (SetWindowLongPtr is only needed
// for pointer-sized values, which this backend does not store in windows: it maps HWNDs to objects itself).

internal static unsafe partial class User32
{
    private const string Lib = "user32.dll";

    [LibraryImport(Lib, EntryPoint = "RegisterClassExW", SetLastError = true)]
    public static partial ushort RegisterClassEx(WNDCLASSEXW* wc);

    [LibraryImport(Lib, EntryPoint = "MessageBoxW")]
    public static partial int MessageBox(nint hwnd, char* text, char* caption, uint type);

    [LibraryImport(Lib, EntryPoint = "CreateWindowExW", SetLastError = true)]
    public static partial nint CreateWindowEx(uint exStyle, char* className, char* windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport(Lib)]
    public static partial int DestroyWindow(nint hwnd);

    [LibraryImport(Lib, EntryPoint = "DefWindowProcW")]
    public static partial nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Lib, EntryPoint = "PeekMessageW")]
    public static partial int PeekMessage(MSG* msg, nint hwnd, uint filterMin, uint filterMax, uint remove);

    [LibraryImport(Lib)]
    public static partial int TranslateMessage(MSG* msg);

    [LibraryImport(Lib, EntryPoint = "DispatchMessageW")]
    public static partial nint DispatchMessage(MSG* msg);

    [LibraryImport(Lib)]
    public static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint milliseconds, uint wakeMask, uint flags);

    [LibraryImport(Lib, EntryPoint = "PostMessageW")]
    public static partial int PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Lib, EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Lib)]
    public static partial int ShowWindow(nint hwnd, int command);

    [LibraryImport(Lib)]
    public static partial int SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport(Lib)]
    public static partial int GetWindowRect(nint hwnd, RECT* rect);

    [LibraryImport(Lib)]
    public static partial int GetClientRect(nint hwnd, RECT* rect);

    [LibraryImport(Lib)]
    public static partial int ScreenToClient(nint hwnd, POINT* point);

    [LibraryImport(Lib)]
    public static partial int ClientToScreen(nint hwnd, POINT* point);

    [LibraryImport(Lib, EntryPoint = "SetWindowTextW")]
    public static partial int SetWindowText(nint hwnd, char* text);

    [LibraryImport(Lib, EntryPoint = "GetWindowLongW")]
    public static partial int GetWindowLong(nint hwnd, int index);

    [LibraryImport(Lib, EntryPoint = "SetWindowLongW", SetLastError = true)]
    public static partial int SetWindowLong(nint hwnd, int index, int value);

    [LibraryImport(Lib)]
    public static partial int SetLayeredWindowAttributes(nint hwnd, uint colorKey, byte alpha, uint flags);

    [LibraryImport(Lib, SetLastError = true)]
    public static partial int UpdateLayeredWindowIndirect(nint hwnd, UPDATELAYEREDWINDOWINFO* info);

    [LibraryImport(Lib)]
    public static partial nint GetDC(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int ReleaseDC(nint hwnd, nint hdc);

    [LibraryImport(Lib)]
    public static partial nint BeginPaint(nint hwnd, PAINTSTRUCT* paint);

    [LibraryImport(Lib)]
    public static partial int FillRect(nint hdc, RECT* rect, nint brush);

    [LibraryImport(Lib)]
    public static partial int EndPaint(nint hwnd, PAINTSTRUCT* paint);

    [LibraryImport(Lib)]
    public static partial int InvalidateRect(nint hwnd, RECT* rect, int erase);

    [LibraryImport(Lib)]
    public static partial int SetWindowRgn(nint hwnd, nint region, int redraw);

    [LibraryImport(Lib)]
    public static partial nint SetCapture(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int ReleaseCapture();

    [LibraryImport(Lib)]
    public static partial nint GetCapture();

    [LibraryImport(Lib)]
    public static partial int TrackMouseEvent(TRACKMOUSEEVENT* track);

    [LibraryImport(Lib)]
    public static partial nint SetCursor(nint cursor);

    [LibraryImport(Lib, EntryPoint = "LoadCursorW")]
    public static partial nint LoadCursor(nint instance, nint name);

    [LibraryImport(Lib)]
    public static partial int GetCursorPos(POINT* point);

    [LibraryImport(Lib)]
    public static partial nint WindowFromPoint(POINT point);

    [LibraryImport(Lib)]
    public static partial nint CreateIconIndirect(ICONINFO* info);

    [LibraryImport(Lib)]
    public static partial int DestroyIcon(nint icon);

    [LibraryImport(Lib)]
    public static partial short GetKeyState(int virtualKey);

    [LibraryImport(Lib)]
    public static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport(Lib)]
    public static partial int SetForegroundWindow(nint hwnd);

    [LibraryImport(Lib)]
    public static partial nint SetFocus(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int IsZoomed(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int IsIconic(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int IsWindow(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int IsWindowVisible(nint hwnd);

    [LibraryImport(Lib)]
    public static partial nint GetWindow(nint hwnd, uint command);

    [LibraryImport(Lib)]
    public static partial nint GetForegroundWindow();

    [LibraryImport(Lib)]
    public static partial int IsWindowEnabled(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int EnableWindow(nint hwnd, int enable);

    [LibraryImport(Lib)]
    public static partial uint GetWindowThreadProcessId(nint hwnd, uint* processId);

    [LibraryImport(Lib)]
    public static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int SetProcessDpiAwarenessContext(nint context);

    [LibraryImport(Lib)]
    public static partial int GetSystemMetrics(int index);

    [LibraryImport(Lib)]
    public static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport(Lib, EntryPoint = "SystemParametersInfoW")]
    public static partial int SystemParametersInfo(uint action, uint param, void* value, uint winIni);

    [LibraryImport(Lib)]
    public static partial uint GetSysColor(int index);

    [LibraryImport(Lib)]
    public static partial uint GetDoubleClickTime();

    [LibraryImport(Lib)]
    public static partial uint GetCaretBlinkTime();

    [LibraryImport(Lib)]
    public static partial int EnumDisplayMonitors(nint hdc, RECT* clip, nint callback, nint data);

    [LibraryImport(Lib, EntryPoint = "GetMonitorInfoW")]
    public static partial int GetMonitorInfo(nint monitor, MONITORINFOEXW* info);

    [LibraryImport(Lib)]
    public static partial nint MonitorFromWindow(nint hwnd, uint flags);

    [LibraryImport(Lib)]
    public static partial int MessageBeep(uint type);

    [LibraryImport(Lib, EntryPoint = "RegisterWindowMessageW")]
    public static partial uint RegisterWindowMessage(char* name);

    [LibraryImport(Lib)]
    public static partial nint CreatePopupMenu();

    [LibraryImport(Lib, EntryPoint = "AppendMenuW")]
    public static partial int AppendMenu(nint menu, uint flags, nuint idOrSubmenu, char* text);

    [LibraryImport(Lib)]
    public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint parameters);

    [LibraryImport(Lib)]
    public static partial int DestroyMenu(nint menu);

    [LibraryImport(Lib, SetLastError = true)]
    public static partial int OpenClipboard(nint owner);

    [LibraryImport(Lib)]
    public static partial int CloseClipboard();

    [LibraryImport(Lib)]
    public static partial int EmptyClipboard();

    [LibraryImport(Lib)]
    public static partial nint SetClipboardData(uint format, nint data);

    [LibraryImport(Lib)]
    public static partial nint GetClipboardData(uint format);

    [LibraryImport(Lib)]
    public static partial int IsClipboardFormatAvailable(uint format);

    [LibraryImport(Lib, EntryPoint = "RegisterClipboardFormatW")]
    public static partial uint RegisterClipboardFormat(char* name);

    [LibraryImport(Lib)]
    public static partial uint GetClipboardSequenceNumber();

    [LibraryImport(Lib)]
    public static partial int PrintWindow(nint hwnd, nint hdc, uint flags);
}

internal static unsafe partial class Gdi32
{
    private const string Lib = "gdi32.dll";

    [LibraryImport(Lib)]
    public static partial nint CreateDIBSection(nint hdc, BITMAPINFOHEADER* info, uint usage, void** bits, nint section, uint offset);

    [LibraryImport(Lib)]
    public static partial nint CreateCompatibleDC(nint hdc);

    [LibraryImport(Lib)]
    public static partial nint SelectObject(nint hdc, nint obj);

    [LibraryImport(Lib)]
    public static partial int DeleteObject(nint obj);

    [LibraryImport(Lib)]
    public static partial int DeleteDC(nint hdc);

    [LibraryImport(Lib)]
    public static partial nint CreateRectRgn(int x1, int y1, int x2, int y2);

    [LibraryImport(Lib)]
    public static partial nint GetStockObject(int index);

    [LibraryImport(Lib)]
    public static partial int BitBlt(nint hdc, int x, int y, int cx, int cy, nint hdcSrc, int x1, int y1, uint rop);

    [LibraryImport(Lib)]
    public static partial nint CreateBitmap(int width, int height, uint planes, uint bitCount, void* bits);

    [LibraryImport(Lib)]
    public static partial nint ExtCreateRegion(void* xform, uint count, void* data);

    [LibraryImport(Lib)]
    public static partial int GdiFlush();
}

internal static unsafe partial class Kernel32
{
    private const string Lib = "kernel32.dll";

    [LibraryImport(Lib, EntryPoint = "GetModuleHandleW")]
    public static partial nint GetModuleHandle(char* name);

    [LibraryImport(Lib)]
    public static partial nint GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport(Lib)]
    public static partial void* GlobalLock(nint memory);

    [LibraryImport(Lib)]
    public static partial int GlobalUnlock(nint memory);

    [LibraryImport(Lib)]
    public static partial nuint GlobalSize(nint memory);

    [LibraryImport(Lib)]
    public static partial nint GlobalFree(nint memory);
}

internal static unsafe partial class Ole32
{
    private const string Lib = "ole32.dll";

    [LibraryImport(Lib)]
    public static partial int OleInitialize(nint reserved);

    [LibraryImport(Lib)]
    public static partial void OleUninitialize();

    [LibraryImport(Lib)]
    public static partial int OleSetClipboard(nint dataObject);

    [LibraryImport(Lib)]
    public static partial int OleGetClipboard(nint* dataObject);

    [LibraryImport(Lib)]
    public static partial int OleFlushClipboard();

    [LibraryImport(Lib)]
    public static partial int OleIsCurrentClipboard(nint dataObject);

    [LibraryImport(Lib)]
    public static partial int RegisterDragDrop(nint hwnd, nint dropTarget);

    [LibraryImport(Lib)]
    public static partial int RevokeDragDrop(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int DoDragDrop(nint dataObject, nint dropSource, uint okEffects, uint* effect);

    [LibraryImport(Lib)]
    public static partial void ReleaseStgMedium(STGMEDIUM* medium);

    [LibraryImport(Lib)]
    public static partial int CoInitializeEx(nint reserved, uint coInit);

    [LibraryImport(Lib)]
    public static partial void CoUninitialize();

    [LibraryImport(Lib)]
    public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* result);

    [LibraryImport(Lib)]
    public static partial void CoTaskMemFree(nint memory);
}

internal static unsafe partial class Shell32
{
    private const string Lib = "shell32.dll";

    [LibraryImport(Lib, EntryPoint = "Shell_NotifyIconW")]
    public static partial int Shell_NotifyIcon(uint message, NOTIFYICONDATAW* data);

    [LibraryImport(Lib, EntryPoint = "ShellExecuteExW", SetLastError = true)]
    public static partial int ShellExecuteEx(SHELLEXECUTEINFOW* info);

    [LibraryImport(Lib)]
    public static partial void DragAcceptFiles(nint hwnd, int accept);

    [LibraryImport(Lib, EntryPoint = "DragQueryFileW")]
    public static partial uint DragQueryFile(nint drop, uint index, char* file, uint length);

    [LibraryImport(Lib)]
    public static partial int DragQueryPoint(nint drop, POINT* point);

    [LibraryImport(Lib)]
    public static partial void DragFinish(nint drop);

    [LibraryImport(Lib)]
    public static partial int SHCreateItemFromParsingName(char* path, nint bindContext, Guid* iid, nint* item);
}

internal static unsafe partial class Imm32
{
    private const string Lib = "imm32.dll";

    [LibraryImport(Lib)]
    public static partial nint ImmGetContext(nint hwnd);

    [LibraryImport(Lib)]
    public static partial int ImmReleaseContext(nint hwnd, nint context);

    [LibraryImport(Lib, EntryPoint = "ImmGetCompositionStringW")]
    public static partial int ImmGetCompositionString(nint context, uint index, void* buffer, uint bufferLength);

    [LibraryImport(Lib)]
    public static partial int ImmSetCompositionWindow(nint context, COMPOSITIONFORM* form);

    [LibraryImport(Lib)]
    public static partial int ImmSetCandidateWindow(nint context, CANDIDATEFORM* form);

    [LibraryImport(Lib)]
    public static partial int ImmAssociateContextEx(nint hwnd, nint context, uint flags);

    [LibraryImport(Lib)]
    public static partial int ImmNotifyIME(nint context, uint action, uint index, uint value);
}

internal static unsafe partial class Dwmapi
{
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmEnableBlurBehindWindow(nint hwnd, DWM_BLURBEHIND* blur);

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmGetColorizationColor(uint* color, int* opaqueBlend);

    /// <summary>Waits for the next composition pass of DWM (the display's vertical blank): the frame clock of animations.</summary>
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmFlush();
}

internal static unsafe partial class Shcore
{
    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(nint monitor, int type, uint* dpiX, uint* dpiY);
}

internal static unsafe partial class Comdlg32
{
    private const string Lib = "comdlg32.dll";

    [LibraryImport(Lib, EntryPoint = "GetOpenFileNameW")]
    public static partial int GetOpenFileName(OPENFILENAMEW* ofn);

    [LibraryImport(Lib, EntryPoint = "GetSaveFileNameW")]
    public static partial int GetSaveFileName(OPENFILENAMEW* ofn);

    [LibraryImport(Lib)]
    public static partial uint CommDlgExtendedError();
}
