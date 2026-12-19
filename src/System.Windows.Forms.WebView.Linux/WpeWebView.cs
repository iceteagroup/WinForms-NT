// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  <see cref="IPlatformOffscreenWebView"/> on WPE WebKit 2.0: the view renders offscreen and the WebBrowser (or WebView2)
///  control paints its frames, so it works without X11 (SDL on Wayland, or any display server) and has no airspace
///  limits: controls, menus and tooltips above the browser keep their z-order. The engine part (navigation, script,
///  events) is <see cref="WebKitWebViewBase"/>.
/// </summary>
/// <remarks>
///  <para>
///  The view backend is WPEBackend-fdo's "exportable" backend in SHM mode (<c>wpe_fdo_initialize_shm</c>): the web
///  process renders (with Mesa's software rasterizer when there is no GPU) into <c>wl_shm</c> buffers of WPEBackend-fdo's
///  internal Wayland display, which hands each frame to <c>export_shm_buffer</c>; the host copies it into a bitmap,
///  releases the buffer, completes the frame (the engine then renders the next one) and asks the control to repaint.
///  WPEBackend-fdo dispatches through the GLib main context, which the platform pumps (<see cref="WebKitGtk.Pump"/>).
///  </para>
///  <para>
///  Input comes from the control (<see cref="SendMouse"/>, <see cref="SendKey"/>, <see cref="SendCharacter"/>) and is
///  given to the view backend as libwpe events, in logical units (the device scale factor is the window's).
///  </para>
/// </remarks>
public sealed unsafe class WpeWebView : WebKitWebViewBase, IPlatformOffscreenWebView
{
    private static WpeNative.ExportableClient* s_client;

    // The exportable backend outlives the view (WebKit destroys it when it is done with it, see OnBackendDestroyed):
    // its callbacks find the view by an id that is never reused, not by a GCHandle that the view frees.
    private static readonly Dictionary<nint, WpeWebView> s_views = [];
    private static nint s_nextId;

    private readonly nint _id;

    private readonly IPlatformWindow _host;
    private readonly object _frameLock = new();
    private nint _exportable;
    private nint _backend;
    private Bitmap? _frame;
    private Size _size = new(1, 1);
    private float _scale = 1;
    private bool _visible;
    private bool _focused;
    private MouseButtons _buttons;

    internal WpeWebView(IPlatformWindow host)
    {
        _host = host;
        if (s_client is null)
        {
            s_client = (WpeNative.ExportableClient*)NativeMemory.AllocZeroed((nuint)sizeof(WpeNative.ExportableClient));
            s_client->ExportShmBuffer = (nint)(delegate* unmanaged<nint, nint, void>)&OnExportShmBuffer;
            s_client->ExportBufferResource = (nint)(delegate* unmanaged<nint, nint, void>)&OnExportBufferResource;
        }

        _id = ++s_nextId;
        s_views[_id] = this;
        _scale = Math.Max(1, host.Scale);
        _exportable = WpeNative.ExportableCreate(s_client, _id, (uint)Math.Ceiling(_size.Width * _scale), (uint)Math.Ceiling(_size.Height * _scale));
        _backend = WpeNative.ExportableGetViewBackend(_exportable);

        // WebKit owns the view backend: the exportable is destroyed when WebKit releases it.
        nint webKitBackend = WpeNative.WebViewBackendNew(_backend, (nint)(delegate* unmanaged<nint, void>)&OnBackendDestroyed, _exportable);
        InitializeView(WpeNative.WebViewNew(webKitBackend));
        WpeNative.ViewBackendSetDeviceScaleFactor(_backend, _scale);
        WpeNative.ViewBackendAddActivityState(_backend, WpeNative.ActivityInWindow);
    }

    /// <summary>Raised on the UI thread when a new frame was copied.</summary>
    public event EventHandler? FrameReady;

    /// <summary>The number of frames received (diagnostics, tests).</summary>
    public int FrameCount { get; private set; }

    // -----------------------------------------------------------------------------------------------------------
    // Frames
    // -----------------------------------------------------------------------------------------------------------

    private static WpeWebView? FromId(nint id) => s_views.TryGetValue(id, out WpeWebView? view) ? view : null;

    [UnmanagedCallersOnly]
    private static void OnBackendDestroyed(nint exportable) => WpeNative.ExportableDestroy(exportable);

    [UnmanagedCallersOnly]
    private static void OnExportShmBuffer(nint data, nint exportedBuffer)
    {
        if (FromId(data) is not { } self || self._exportable == 0)
        {
            return;
        }

        try
        {
            self.CopyFrame(exportedBuffer);
        }
        catch (Exception ex)
        {
            WebKitGtk.ReportException(ex);
        }
        finally
        {
            WpeNative.ExportableReleaseShmBuffer(self._exportable, exportedBuffer);
            WpeNative.ExportableDispatchFrameComplete(self._exportable);
        }

        Guard(() => self.FrameReady?.Invoke(self, EventArgs.Empty));
    }

    [UnmanagedCallersOnly]
    private static void OnExportBufferResource(nint data, nint bufferResource)
    {
        // An EGL (GPU) buffer: the host reads SHM buffers only. Released at once so that the engine is not blocked;
        // WpeWebKit.Create forces software rendering, so this only happens when the environment overrides it.
        if (FromId(data) is { } self && self._exportable != 0)
        {
            WebKitGtk.ReportException(new NotSupportedException("WPE exported a GPU buffer; set LIBGL_ALWAYS_SOFTWARE=1."));
            WpeNative.ExportableReleaseBuffer(self._exportable, bufferResource);
            WpeNative.ExportableDispatchFrameComplete(self._exportable);
        }
    }

    private void CopyFrame(nint exportedBuffer)
    {
        nint shm = WpeNative.ShmExportedBufferGetShmBuffer(exportedBuffer);
        if (shm == 0)
        {
            return;
        }

        int width = WpeNative.ShmBufferGetWidth(shm);
        int height = WpeNative.ShmBufferGetHeight(shm);
        int stride = WpeNative.ShmBufferGetStride(shm);
        uint format = WpeNative.ShmBufferGetFormat(shm);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        lock (_frameLock)
        {
            if (_frame is null || _frame.Width != width || _frame.Height != height)
            {
                _frame?.Dispose();
                _frame = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            }

            BitmapData bits = _frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            WpeNative.ShmBufferBeginAccess(shm);
            try
            {
                // ARGB8888/XRGB8888 are B, G, R, A bytes on little-endian: the layout of Format32bppArgb. Web content is
                // opaque; XRGB has no alpha.
                byte* source = (byte*)WpeNative.ShmBufferGetData(shm);
                for (int y = 0; y < height; y++)
                {
                    uint* from = (uint*)(source + ((long)y * stride));
                    uint* to = (uint*)((byte*)bits.Scan0 + ((long)y * bits.Stride));
                    if (format == WpeNative.WlShmFormatXrgb8888)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            to[x] = from[x] | 0xFF000000;
                        }
                    }
                    else
                    {
                        Buffer.MemoryCopy(from, to, bits.Stride, width * 4);
                    }
                }
            }
            finally
            {
                WpeNative.ShmBufferEndAccess(shm);
                _frame.UnlockBits(bits);
            }
        }

        FrameCount++;
    }

    public bool PaintFrame(Graphics graphics, Rectangle destination)
    {
        lock (_frameLock)
        {
            if (_frame is null)
            {
                return false;
            }

            // The frame is in device pixels (logical size × scale): drawn at the logical size of the control.
            Rectangle source = new(0, 0, Math.Min(_frame.Width, (int)Math.Ceiling(destination.Width * _scale)), Math.Min(_frame.Height, (int)Math.Ceiling(destination.Height * _scale)));
            Rectangle target = new(destination.X, destination.Y, (int)Math.Round(source.Width / _scale), (int)Math.Round(source.Height / _scale));
            graphics.DrawImage(_frame, target, source, GraphicsUnit.Pixel);
            return true;
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Placement and focus
    // -----------------------------------------------------------------------------------------------------------

    public override void SetBounds(Rectangle bounds)
    {
        Size size = new(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
        float scale = Math.Max(1, _host.Scale);
        if (scale != _scale)
        {
            _scale = scale;
            WpeNative.ViewBackendSetDeviceScaleFactor(_backend, scale);
        }

        if (size != _size)
        {
            _size = size;
            WpeNative.ViewBackendSetSize(_backend, (uint)size.Width, (uint)size.Height);
        }
    }

    public override void SetClip(Rectangle[]? visibleRegion)
    {
        // The control paints the frames: what covers it is painted above them.
    }

    public override void SetVisible(bool visible)
    {
        if (visible == _visible)
        {
            return;
        }

        _visible = visible;
        if (visible)
        {
            WpeNative.ViewBackendAddActivityState(_backend, WpeNative.ActivityVisible);
        }
        else
        {
            WpeNative.ViewBackendRemoveActivityState(_backend, WpeNative.ActivityVisible);
        }
    }

    public override void Focus(WebViewFocusReason reason)
    {
        if (!_focused)
        {
            _focused = true;
            WpeNative.ViewBackendAddActivityState(_backend, WpeNative.ActivityFocused);
        }

        if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
        {
            _ = ExecuteScriptAsync(script);
        }
    }

    public override bool HasFocus => _focused;

    public override void ReleaseFocus()
    {
        if (_focused)
        {
            _focused = false;
            WpeNative.ViewBackendRemoveActivityState(_backend, WpeNative.ActivityFocused);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Input
    // -----------------------------------------------------------------------------------------------------------

    private static uint Time => (uint)Environment.TickCount;

    public void SendMouse(WebViewMouseKind kind, Point location, MouseButtons button, int clicks, int delta, Keys modifiers)
    {
        if (_disposed)
        {
            return;
        }

        switch (kind)
        {
            case WebViewMouseKind.Down:
                _buttons |= button;
                SendPointer(WpeNative.PointerButton, location, WpeInput.Button(button), 1, modifiers);
                break;
            case WebViewMouseKind.Up:
                _buttons &= ~button;
                SendPointer(WpeNative.PointerButton, location, WpeInput.Button(button), 0, modifiers);
                break;
            case WebViewMouseKind.Move:
                SendPointer(WpeNative.PointerMotion, location, 0, 0, modifiers);
                break;
            case WebViewMouseKind.Wheel:
            case WebViewMouseKind.HorizontalWheel:
                WpeNative.Axis2DEvent axis = default;
                axis.Base.Type = WpeNative.AxisMotionSmooth | WpeNative.AxisMask2D;
                axis.Base.Time = Time;
                axis.Base.X = location.X;
                axis.Base.Y = location.Y;
                axis.Base.Modifiers = WpeInput.Modifiers(modifiers, _buttons);
                double pixels = WpeInput.WheelPixels(delta);

                // A positive Windows Forms delta scrolls up (or left): libwpe's smooth deltas grow downwards.
                if (kind == WebViewMouseKind.Wheel)
                {
                    axis.YAxis = -pixels;
                }
                else
                {
                    axis.XAxis = pixels;
                }

                WpeNative.ViewBackendDispatchAxisEvent(_backend, &axis.Base);
                break;
            case WebViewMouseKind.Leave:
                break;
        }
    }

    private void SendPointer(int type, Point location, uint button, uint state, Keys modifiers)
    {
        WpeNative.PointerEvent e = new()
        {
            Type = type,
            Time = Time,
            X = location.X,
            Y = location.Y,
            Button = button,
            State = state,
            Modifiers = WpeInput.Modifiers(modifiers, _buttons),
        };
        WpeNative.ViewBackendDispatchPointerEvent(_backend, &e);
    }

    public void SendKey(Keys keyData, bool down)
    {
        uint keysym = WpeInput.KeyKeysym(keyData);
        if (keysym != 0 && !_disposed)
        {
            SendKeysym(keysym, down, keyData & Keys.Modifiers);
        }
    }

    public void SendCharacter(char character, Keys modifiers)
    {
        if (_disposed)
        {
            return;
        }

        uint keysym = WpeInput.CharacterKeysym(character);
        SendKeysym(keysym, true, modifiers & Keys.Shift);
        SendKeysym(keysym, false, modifiers & Keys.Shift);
    }

    private void SendKeysym(uint keysym, bool pressed, Keys modifiers)
    {
        WpeNative.KeyboardEvent e = new()
        {
            Time = Time,
            KeyCode = keysym,
            HardwareKeyCode = 0,
            Pressed = pressed ? (byte)1 : (byte)0,
            Modifiers = WpeInput.Modifiers(modifiers),
        };
        WpeNative.ViewBackendDispatchKeyboardEvent(_backend, &e);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Capture and dispose
    // -----------------------------------------------------------------------------------------------------------

    public override Task<Bitmap?> CaptureAsync()
    {
        lock (_frameLock)
        {
            return Task.FromResult(_frame is null ? null : (Bitmap?)_frame.Clone(new Rectangle(0, 0, _frame.Width, _frame.Height), PixelFormat.Format32bppArgb));
        }
    }

    private protected override void DisposeHost()
    {
        s_views.Remove(_id);
        _exportable = 0;

        // The last reference: WebKit closes the page and later destroys the view backend (OnBackendDestroyed).
        GObject.Unref(_webView);

        lock (_frameLock)
        {
            _frame?.Dispose();
            _frame = null;
        }

        WpeWebKit.Unregister(this);
    }
}
