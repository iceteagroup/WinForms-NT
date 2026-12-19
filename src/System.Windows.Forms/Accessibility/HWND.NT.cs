// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Windows.Win32.Foundation;

/// <summary>
///  A window handle, as the internal API of upstream Windows Forms types it (the CsWin32 struct): the members that
///  upstream builds on child windows (the edit field of a combo box) take one. WinForms-NT's handles are the platform
///  handles of its surfaces (<see cref="System.Windows.Forms.Control.Handle"/>).
/// </summary>
internal readonly struct HWND : IEquatable<HWND>
{
    public readonly nint Value;

    public HWND(nint value) => Value = value;

    public static HWND Null => default;

    public bool IsNull => Value == 0;

    public static implicit operator nint(HWND handle) => handle.Value;

    public static explicit operator HWND(nint value) => new(value);

    public static bool operator ==(HWND left, HWND right) => left.Value == right.Value;

    public static bool operator !=(HWND left, HWND right) => left.Value != right.Value;

    public bool Equals(HWND other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is HWND other && Equals(other);

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => $"0x{Value:x}";
}
