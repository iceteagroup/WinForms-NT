// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices.Marshalling;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>The IDropSource of a drag started by the application (<see cref="Win32Platform.DoDragDrop"/>).</summary>
[GeneratedComClass]
internal sealed partial class Win32DropSource : IComDropSource
{
    private readonly Func<DragDropEffects, bool>? _giveFeedback;

    public Win32DropSource(Func<DragDropEffects, bool>? giveFeedback) => _giveFeedback = giveFeedback;

    /// <summary>Escape cancels; releasing the mouse buttons drops (as the default OLE behavior).</summary>
    public int QueryContinueDrag(int escapePressed, uint keyState)
        => escapePressed != 0 ? DRAGDROP_S_CANCEL
            : !Win32Mapping.AnyButton(keyState) ? DRAGDROP_S_DROP
            : S_OK;

    public int GiveFeedback(uint effect)
    {
        try
        {
            return _giveFeedback is null || _giveFeedback((DragDropEffects)effect) ? DRAGDROP_S_USEDEFAULTCURSORS : S_OK;
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            return DRAGDROP_S_USEDEFAULTCURSORS;
        }
    }
}

/// <summary>
///  The IDropTarget of a window (RegisterDragDrop): reads the formats WinForms-NT understands from the dragged data
///  object once when the drag enters, and forwards the drag to the window sink (<see cref="IPlatformDropTarget"/>, or
///  just the dropped files for sinks without it).
/// </summary>
[GeneratedComClass]
internal sealed unsafe partial class Win32DropTarget : IComDropTarget
{
    private readonly Win32Window _window;
    private PlatformDataContent? _content;

    public Win32DropTarget(Win32Window window) => _window = window;

    public int DragEnter(nint dataObject, uint keyState, POINTL point, uint* effect)
    {
        try
        {
            _content = ClipboardFormats.Read(new OleDataObjectReader(dataObject), _window.Platform.ClipboardFormatIds);
            return Over(keyState, point, effect);
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            *effect = 0;
            return S_OK;
        }
    }

    public int DragOver(uint keyState, POINTL point, uint* effect)
    {
        try
        {
            return Over(keyState, point, effect);
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            *effect = 0;
            return S_OK;
        }
    }

    public int DragLeave()
    {
        try
        {
            _content = null;
            (_window.Sink as IPlatformDropTarget)?.OnDragLeave();
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
        }

        return S_OK;
    }

    public int Drop(nint dataObject, uint keyState, POINTL point, uint* effect)
    {
        try
        {
            PlatformDataContent content = _content ?? ClipboardFormats.Read(new OleDataObjectReader(dataObject), _window.Platform.ClipboardFormatIds);
            _content = null;
            Point location = _window.ScreenToLogicalClient(new Point(point.x, point.y));
            DragDropEffects allowed = (DragDropEffects)(*effect);
            if (_window.Sink is IPlatformDropTarget target)
            {
                *effect = (uint)(target.OnDragDrop(location, content, (int)keyState, allowed) & allowed);
            }
            else if (content.Files is { Count: > 0 } files && (allowed & DragDropEffects.Copy) != 0)
            {
                _window.Sink.OnFilesDropped(location, [.. files]);
                *effect = (uint)DragDropEffects.Copy;
            }
            else
            {
                *effect = 0;
            }
        }
        catch (Exception ex)
        {
            Win32Platform.Report(ex);
            *effect = 0;
        }

        return S_OK;
    }

    private int Over(uint keyState, POINTL point, uint* effect)
    {
        DragDropEffects allowed = (DragDropEffects)(*effect);
        Point location = _window.ScreenToLogicalClient(new Point(point.x, point.y));
        PlatformDataContent content = _content ?? new PlatformDataContent();
        DragDropEffects result = _window.Sink is IPlatformDropTarget target
            ? target.OnDragOver(location, content, (int)keyState, allowed)
            : content.Files is { Count: > 0 } ? DragDropEffects.Copy : DragDropEffects.None;
        *effect = (uint)(result & allowed);
        return S_OK;
    }
}
