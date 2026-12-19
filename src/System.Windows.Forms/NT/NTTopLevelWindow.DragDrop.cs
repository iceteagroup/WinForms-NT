// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// Native drop target of the window, for platforms with drag and drop between applications (NTDragDrop.Platform.cs).
internal sealed partial class NTTopLevelWindow : IPlatformDropTarget
{
    DragDropEffects IPlatformDropTarget.OnDragOver(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects)
        => IsDisposed ? DragDropEffects.None : NTDragDrop.PlatformDragOver(this, location, data, keyState, allowedEffects);

    void IPlatformDropTarget.OnDragLeave() => NTDragDrop.PlatformDragLeave();

    DragDropEffects IPlatformDropTarget.OnDragDrop(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects)
        => IsDisposed ? DragDropEffects.None : NTDragDrop.PlatformDragDrop(this, location, data, keyState, allowedEffects);
}
