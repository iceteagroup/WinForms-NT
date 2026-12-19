// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  A window message. WinForms-NT does not use window messages; the framework only creates instances of this
///  type to call the <c>ref Message</c> overloads that applications override (<see cref="Control.ProcessCmdKey"/>,
///  <see cref="IMessageFilter.PreFilterMessage"/>...), with <see cref="Msg"/> set to the equivalent Windows message
///  identifier (for example WM_KEYDOWN) so that existing code keeps working.
/// </summary>
[Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
public struct Message : IEquatable<Message>
{
    public IntPtr HWnd { get; set; }

    public int Msg { get; set; }

    public IntPtr WParam { get; set; }

    public IntPtr LParam { get; set; }

    public IntPtr Result { get; set; }

    /// <summary>Not supported: returns <see langword="null"/>.</summary>
    public readonly object? GetLParam(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)]
        Type cls) => null;

    public static Message Create(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam)
        => new() { HWnd = hWnd, Msg = msg, WParam = wparam, LParam = lparam };

    public override readonly bool Equals(object? o) => o is Message m && Equals(m);

    public readonly bool Equals(Message other)
        => HWnd == other.HWnd && Msg == other.Msg && WParam == other.WParam && LParam == other.LParam && Result == other.Result;

    public static bool operator ==(Message a, Message b) => a.Equals(b);

    public static bool operator !=(Message a, Message b) => !a.Equals(b);

    public override readonly int GetHashCode() => HashCode.Combine(HWnd, Msg);

    public override readonly string ToString() => $"msg=0x{Msg:x} hwnd=0x{HWnd:x} wparam=0x{WParam:x} lparam=0x{LParam:x} result=0x{Result:x}";

    // The Windows message identifiers synthesized by WinForms-NT.
    internal const int WM_KEYDOWN = 0x0100;
    internal const int WM_KEYUP = 0x0101;
    internal const int WM_CHAR = 0x0102;
    internal const int WM_SYSKEYDOWN = 0x0104;
    internal const int WM_SYSKEYUP = 0x0105;
    internal const int WM_SYSCHAR = 0x0106;
    internal const int WM_MOUSEMOVE = 0x0200;
    internal const int WM_LBUTTONDOWN = 0x0201;
    internal const int WM_LBUTTONUP = 0x0202;
    internal const int WM_LBUTTONDBLCLK = 0x0203;
    internal const int WM_RBUTTONDOWN = 0x0204;
    internal const int WM_RBUTTONUP = 0x0205;
    internal const int WM_RBUTTONDBLCLK = 0x0206;
    internal const int WM_MBUTTONDOWN = 0x0207;
    internal const int WM_MBUTTONUP = 0x0208;
    internal const int WM_MBUTTONDBLCLK = 0x0209;
    internal const int WM_MOUSEWHEEL = 0x020A;
    internal const int WM_XBUTTONDOWN = 0x020B;
    internal const int WM_XBUTTONUP = 0x020C;
    internal const int WM_MOUSEHWHEEL = 0x020E;

    internal static Message Create(Control? target, int msg, nint wparam, nint lparam)
        => new() { HWnd = target?.HandleInternal ?? 0, Msg = msg, WParam = wparam, LParam = lparam };

    internal static nint MakeLParam(int low, int high) => (nint)(((high & 0xFFFF) << 16) | (low & 0xFFFF));
}
