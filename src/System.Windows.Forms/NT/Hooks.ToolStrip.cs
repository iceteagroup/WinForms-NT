// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// Core hooks used by the ToolStrip family.
public partial class Control
{
    /// <summary>
    ///  WM_NCHITTEST of a child control: what the window part under <paramref name="clientLocation"/> is when the
    ///  platform asks (moving/resizing undecorated windows). <see cref="PlatformHitTest.Client"/> lets the window
    ///  decide. The StatusStrip sizing grip answers <see cref="PlatformHitTest.BottomRight"/>.
    /// </summary>
    internal virtual PlatformHitTest NTChildHitTest(Point clientLocation) => PlatformHitTest.Client;

    /// <summary>Whether the in-process drag and drop delivers drag events to this control (AllowDrop).</summary>
    internal virtual bool NTAcceptsDrop => AllowDrop;
}
