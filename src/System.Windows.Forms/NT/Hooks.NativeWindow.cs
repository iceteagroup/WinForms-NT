// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// NativeWindow identifiers come from the same sequence as the control identifiers, so that Control.FromHandle and
// NativeWindow.FromHandle never confuse them.
public partial class Control
{
    internal static nint NTAllocateHandle() => (nint)Interlocked.Increment(ref s_nextHandle);
}
