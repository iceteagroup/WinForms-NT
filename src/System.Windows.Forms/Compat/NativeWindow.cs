// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Provides a low-level encapsulation of a window handle and a window procedure.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT has no native windows and no window messages. A <see cref="NativeWindow"/> is kept for source
///   compatibility: <see cref="CreateHandle"/> assigns a unique identifier (the same kind of value as
///   <see cref="Control.Handle"/>) that <see cref="FromHandle"/> maps back to the window, and
///   <see cref="OnHandleChange"/> is raised as in Windows Forms; but no message is ever delivered to
///   <see cref="WndProc"/>, and <see cref="AssignHandle"/> does not subclass anything.
///  </para>
/// </remarks>
[Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
public class NativeWindow : MarshalByRefObject, IWin32Window
{
    private static readonly Dictionary<nint, WeakReference<NativeWindow>> s_windows = [];
    private nint _handle;
    private bool _ownHandle;

    public NativeWindow()
    {
    }

    ~NativeWindow()
    {
        lock (s_windows)
        {
            if (_handle != 0)
            {
                s_windows.Remove(_handle);
            }
        }
    }

    /// <summary>The identifier of this window, or zero when it has none.</summary>
    public IntPtr Handle => _handle;

    /// <summary>Returns the window that has the given identifier, if it is a <see cref="NativeWindow"/>.</summary>
    public static NativeWindow? FromHandle(IntPtr handle)
    {
        lock (s_windows)
        {
            return handle != 0 && s_windows.TryGetValue(handle, out WeakReference<NativeWindow>? reference)
                && reference.TryGetTarget(out NativeWindow? window) ? window : null;
        }
    }

    /// <summary>Associates the window with an identifier. Nothing is subclassed: no message is received.</summary>
    public void AssignHandle(IntPtr handle)
    {
        ReleaseHandleCore();
        SetHandle(handle, own: false);
    }

    /// <summary>Assigns a new unique identifier to the window (no native window is created).</summary>
    public virtual void CreateHandle(CreateParams cp)
    {
        ArgumentNullException.ThrowIfNull(cp);
        if (_handle != 0)
        {
            return;
        }

        SetHandle(Control.NTAllocateHandle(), own: true);
    }

    /// <summary>Does nothing: there is no default window procedure.</summary>
    public void DefWndProc(ref Message m)
    {
    }

    /// <summary>Releases the identifier assigned by <see cref="CreateHandle"/>.</summary>
    public virtual void DestroyHandle()
    {
        if (_handle != 0 && _ownHandle)
        {
            ReleaseHandle();
        }
    }

    /// <summary>Releases the identifier and raises <see cref="OnHandleChange"/>.</summary>
    public virtual void ReleaseHandle() => ReleaseHandleCore();

    private void ReleaseHandleCore()
    {
        if (_handle == 0)
        {
            return;
        }

        lock (s_windows)
        {
            s_windows.Remove(_handle);
        }

        _handle = 0;
        _ownHandle = false;
        OnHandleChange();
    }

    private void SetHandle(nint handle, bool own)
    {
        _handle = handle;
        _ownHandle = own;
        if (handle != 0)
        {
            lock (s_windows)
            {
                s_windows[handle] = new WeakReference<NativeWindow>(this);
            }
        }

        OnHandleChange();
    }

    /// <summary>Called when the identifier of the window changes.</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnHandleChange()
    {
    }

    /// <summary>Called when an exception escapes the window procedure: reports it to the application.</summary>
    protected virtual void OnThreadException(Exception e) => Application.OnThreadException(e);

    /// <summary>Never called: there are no window messages.</summary>
    protected virtual void WndProc(ref Message m) => DefWndProc(ref m);

    /// <summary>Never called: there are no window messages.</summary>
    protected virtual void WmDpiChangedAfterParent(ref Message m)
    {
    }

    /// <summary>Never called: there are no window messages.</summary>
    protected virtual void WmDpiChangedBeforeParent(ref Message m)
    {
    }
}
