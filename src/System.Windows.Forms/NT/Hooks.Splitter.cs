// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class Control
{
    /// <summary>
    ///  The cursor shown over the client area: what WM_SETCURSOR set (<see cref="Cursor"/> unless the control
    ///  overrides it, like <see cref="SplitContainer"/> over its splitter).
    /// </summary>
    internal virtual Cursor NTCurrentCursor => Cursor;
}
