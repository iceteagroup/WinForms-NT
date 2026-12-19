// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  <see cref="IPlatformWebView"/> on WebKitGTK 6.0 (GTK 4), embedded in an X11 window: the web view lives in a GTK
///  toplevel window that is reparented under the host's X11 window (<c>XReparentWindow</c>) before it is mapped, then
///  moved and resized on the control's bounds and shaped to its visible region (<c>XShapeCombineRectangles</c>).
///  GTK events are dispatched by the host platform's event loop (<see cref="WebKitGtk.Pump"/>). The engine part
///  (navigation, script, events) is <see cref="WebKitWebViewBase"/>.
/// </summary>
public sealed unsafe class WebKitGtkWebView : WebKitWebViewBase
{
    private readonly IPlatformWindow _host;
    private readonly nint _hostXDisplay;
    private readonly nuint _hostXWindow;
    private nint _window;
    private nint _xDisplay;
    private nuint _xWindow;
    private Rectangle _bounds = new(0, 0, 1, 1);
    private bool _visible;
    private bool _mapped;
    private bool _hadFocus;

    internal WebKitGtkWebView(IPlatformWindow host, nint hostXDisplay, nuint hostXWindow)
    {
        _host = host;
        _hostXDisplay = hostXDisplay;
        _hostXWindow = hostXWindow;
        nint self = GCHandle.ToIntPtr(_self);

        _window = Gtk.WindowNew();
        Gtk.WindowSetDecorated(_window, false);
        nint webView = WebKitNative.WebViewNew();
        Gtk.WindowSetChild(_window, webView);
        Gtk.WindowSetDefaultSize(_window, 1, 1);
        InitializeView(webView);
        GObject.Connect(_webView, "notify::has-focus", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnHasFocusChanged, self);

        nint keys = Gtk.EventControllerKeyNew();
        Gtk.EventControllerSetPropagationPhase(keys, Gtk.PhaseCapture);
        GObject.Connect(keys, "key-pressed", (nint)(delegate* unmanaged<nint, uint, uint, uint, nint, int>)&OnKeyPressed, self);
        Gtk.WidgetAddController(_window, keys);

        // Realize (creates the X window) but do not map: the window becomes a child of the host window first, so
        // that no window manager ever manages it as a toplevel.
        Gtk.WidgetRealize(_window);
        nint surface = Gtk.NativeGetSurface(_window);
        _xDisplay = Gtk.GdkX11DisplayGetXDisplay(Gtk.GdkDisplayGetDefault());
        _xWindow = Gtk.GdkX11SurfaceGetXid(surface);
        X11.ReparentWindow(_xDisplay, _xWindow, _hostXWindow, 0, 0);
        X11.Flush(_xDisplay);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Placement
    // -----------------------------------------------------------------------------------------------------------

    private bool _inspectorHooked;
    private bool _inspectorInWindow;

    /// <summary>
    ///  The Web Inspector of the page (<c>webkit_web_inspector_show</c>) in its own window, as Edge's DevTools. WebKit
    ///  docks it into the view when the view is large enough, a little later (taking part of the view's area inside the
    ///  form): right after that attach (the "attach" signal) the inspector is detached, which moves it into WebKit's
    ///  inspector window. The inspector's own dock button, and "Inspect Element" in the context menu, keep WebKit's behavior.
    /// </summary>
    public override void OpenDevTools()
    {
        if (_disposed || _webView == 0 || !DevToolsEnabled)
        {
            return;
        }

        nint inspector = WebKitNative.GetInspector(_webView);
        if (inspector == 0)
        {
            return;
        }

        if (!_inspectorHooked)
        {
            _inspectorHooked = true;
            GObject.Connect(inspector, "attach", (nint)(delegate* unmanaged<nint, nint, int>)&OnInspectorAttach, GCHandle.ToIntPtr(_self));
        }

        _inspectorInWindow = true;
        WebKitNative.InspectorShow(inspector);
        if (WebKitNative.InspectorIsAttached(inspector))
        {
            // Docked already (opened before from the context menu): into its window.
            _inspectorInWindow = false;
            WebKitNative.InspectorDetach(inspector);
        }
    }

    [UnmanagedCallersOnly]
    private static int OnInspectorAttach(nint inspector, nint data)
    {
        if (From(data) is not WebKitGtkWebView { _inspectorInWindow: true } self)
        {
            return 0;
        }

        // Detached once the attach is over, which moves the inspector into its window. (Declining the attach instead
        // leaves WebKit with an inspector that is neither docked nor in a window.)
        self._inspectorInWindow = false;
        GLib.IdleAdd((nint)(delegate* unmanaged<nint, int>)&DetachInspector, inspector);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int DetachInspector(nint inspector)
    {
        WebKitNative.InspectorDetach(inspector);
        return 0;
    }

    public override void SetBounds(Rectangle bounds)
    {
        float scale = _host.Scale;
        _bounds = new Rectangle((int)(bounds.X * scale), (int)(bounds.Y * scale), Math.Max(1, (int)(bounds.Width * scale)), Math.Max(1, (int)(bounds.Height * scale)));
        Gtk.WidgetSetSizeRequest(_webView, _bounds.Width, _bounds.Height);
        Gtk.WindowSetDefaultSize(_window, _bounds.Width, _bounds.Height);
        X11.MoveResizeWindow(_xDisplay, _xWindow, _bounds.X, _bounds.Y, (uint)_bounds.Width, (uint)_bounds.Height);
        X11.Flush(_xDisplay);
    }

    public override void SetClip(Rectangle[]? visibleRegion)
    {
        if (visibleRegion is null)
        {
            X11.ShapeCombineMask(_xDisplay, _xWindow, X11.ShapeBounding, 0, 0, 0, X11.ShapeSet);
        }
        else
        {
            float scale = _host.Scale;
            X11.XRectangle* rects = stackalloc X11.XRectangle[Math.Max(1, visibleRegion.Length)];
            for (int i = 0; i < visibleRegion.Length; i++)
            {
                // Window surface coordinates -> coordinates of the view window.
                Rectangle r = visibleRegion[i];
                rects[i] = new X11.XRectangle
                {
                    X = (short)((r.X * scale) - _bounds.X),
                    Y = (short)((r.Y * scale) - _bounds.Y),
                    Width = (ushort)(r.Width * scale),
                    Height = (ushort)(r.Height * scale),
                };
            }

            X11.ShapeCombineRectangles(_xDisplay, _xWindow, X11.ShapeBounding, 0, 0, rects, visibleRegion.Length, X11.ShapeSet, 0);
        }

        X11.Flush(_xDisplay);
    }

    public override void SetVisible(bool visible)
    {
        _visible = visible;
        Gtk.WidgetSetVisible(_window, visible);
        if (visible && !_mapped)
        {
            _mapped = true;
            X11.MoveResizeWindow(_xDisplay, _xWindow, _bounds.X, _bounds.Y, (uint)_bounds.Width, (uint)_bounds.Height);
        }

        X11.Flush(_xDisplay);
    }

    public override void Focus(WebViewFocusReason reason)
    {
        if (!_visible)
        {
            return;
        }

        X11.SetInputFocus(_xDisplay, _xWindow, X11.RevertToParent, 0);
        X11.Flush(_xDisplay);
        Gtk.WidgetGrabFocus(_webView);
        if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
        {
            _ = ExecuteScriptAsync(script);
        }
    }

    public override bool HasFocus => _webView != 0 && Gtk.WidgetHasFocus(_webView);

    public override void ReleaseFocus()
    {
        // The keyboard focus goes back to the SDL window (the GTK window keeps it otherwise).
        X11.SetInputFocus(_xDisplay, _hostXWindow, X11.RevertToParent, 0);
        X11.Flush(_xDisplay);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Capture
    // -----------------------------------------------------------------------------------------------------------

    public override Task<Bitmap?> CaptureAsync()
    {
        TaskCompletionSource<Bitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        GCHandle state = GCHandle.Alloc(completion);
        WebKitNative.GetSnapshot(_webView, 0, 0, 0, (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnSnapshotFinished, GCHandle.ToIntPtr(state));
        return completion.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnSnapshotFinished(nint source, nint result, nint data)
    {
        GCHandle state = GCHandle.FromIntPtr(data);
        TaskCompletionSource<Bitmap?> completion = (TaskCompletionSource<Bitmap?>)state.Target!;
        state.Free();
        nint error = 0;
        nint texture = WebKitNative.GetSnapshotFinish(source, result, &error);
        if (texture == 0)
        {
            GLib.ErrorFree(error);
            completion.SetResult(null);
            return;
        }

        int width = Gtk.GdkTextureGetWidth(texture);
        int height = Gtk.GdkTextureGetHeight(texture);
        Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            // B8G8R8A8 premultiplied; web content is opaque, so the bytes are the ARGB pixels.
            Gtk.GdkTextureDownload(texture, (byte*)bits.Scan0, (nuint)bits.Stride);
        }
        finally
        {
            bitmap.UnlockBits(bits);
            GObject.Unref(texture);
        }

        completion.SetResult(bitmap);
    }

    [UnmanagedCallersOnly]
    private static void OnHasFocusChanged(nint obj, nint spec, nint data)
    {
        if (From(data) is WebKitGtkWebView self)
        {
            bool focused = self.HasFocus;
            if (focused && !self._hadFocus)
            {
                Guard(self.RaiseGotFocus);
            }

            self._hadFocus = focused;
        }
    }

    [UnmanagedCallersOnly]
    private static int OnKeyPressed(nint controller, uint keyval, uint keycode, uint state, nint data)
    {
        if (From(data) is not WebKitGtkWebView self)
        {
            return 0;
        }

        Keys key = MapKey(keyval);
        bool command = (state & (Gtk.ControlMask | Gtk.AltMask)) != 0 || key is >= Keys.F1 and <= Keys.F24;
        if (key == Keys.None || !command)
        {
            return 0;
        }

        if ((state & Gtk.ShiftMask) != 0)
        {
            key |= Keys.Shift;
        }

        if ((state & Gtk.ControlMask) != 0)
        {
            key |= Keys.Control;
        }

        if ((state & Gtk.AltMask) != 0)
        {
            key |= Keys.Alt;
        }

        bool handled = false;
        Guard(() => handled = self.RaiseAcceleratorKeyPressed(key));

        return handled ? 1 : 0;
    }

    /// <summary>Maps the GDK key values that matter for shortcuts (letters, digits, function keys).</summary>
    internal static Keys MapKey(uint keyval) => keyval switch
    {
        >= 'a' and <= 'z' => (Keys)(keyval - 'a' + 'A'),
        >= 'A' and <= 'Z' => (Keys)keyval,
        >= '0' and <= '9' => (Keys)keyval,
        >= 0xFFBE and <= 0xFFD5 => Keys.F1 + (int)(keyval - 0xFFBE),
        0xFF1B => Keys.Escape,
        0xFF0D => Keys.Enter,
        0xFFFF => Keys.Delete,
        0xFF50 => Keys.Home,
        0xFF57 => Keys.End,
        0xFF51 => Keys.Left,
        0xFF52 => Keys.Up,
        0xFF53 => Keys.Right,
        0xFF54 => Keys.Down,
        _ => Keys.None,
    };

    private protected override void DisposeHost()
    {
        Gtk.WindowDestroy(_window);
        _window = 0;
        WebKitGtk.Unregister(this);
    }
}
