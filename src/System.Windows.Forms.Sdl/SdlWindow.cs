// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Linux;
using SDL;
using static SDL.SDL3;

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  An SDL window that shows a WinForms-NT surface through a streaming texture. WinForms-NT works in logical units;
///  SDL window coordinates are pixels on Windows and X11 and points on macOS and Wayland. <see cref="Scale"/> is the
///  SDL display scale (surface pixels per logical unit) and <see cref="Factor"/> the SDL window units per logical
///  unit (the display scale divided by the pixel density): every coordinate that crosses the SDL boundary is
///  converted with it (screen positions through the <see cref="ScreenLayout"/> of the platform).
/// </summary>
internal sealed unsafe class SdlWindow : IPlatformWindow, IAtSpiWindowHost
{
    private readonly SdlPlatform _platform;
    private readonly PlatformWindowOptions _options;
    private SDL_Window* _window;
    private SDL_Renderer* _renderer;
    private SDL_Texture* _texture;
    private Size _textureSize;
    private GCHandle _self;
    private Rectangle _bounds;
    private string _title;
    private bool _visible;
    private FormWindowState _state;
    private bool _topMost;
    private double _opacity = 1;
    private Size _minimumSize;
    private Size _maximumSize;
    private Bitmap? _lastSurface;
    private float _scale = 1f;
    private float _factor = 1f;

    // The position of the window in SDL global coordinates (also for popups, whose SDL position is relative).
    private Point _nativeOrigin;

    // SDL popup windows (menus, dropdowns, tooltips) are positioned relative to their parent window.
    private readonly SdlWindow? _popupParent;
    private bool _mapped;

    internal SdlWindow(SdlPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        _options = options;
        Sink = sink;
        _bounds = options.Bounds;
        _title = options.Title;
        _topMost = options.TopMost;

        SDL_WindowFlags flags = SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_BORDERLESS;
        if (options.Transparent)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_TRANSPARENT;
        }

        if (options.Resizable)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
        }

        if (options.TopMost)
        {
            flags |= SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP;
        }

        // HiDPI: as many pixels as the display has (macOS, Wayland; no effect where window units are pixels).
        flags |= SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY;

        // The factor of the monitor the window opens on; corrected below once SDL reports the window's display scale.
        ScreenLayout layout = platform.Layout;
        _factor = layout.FactorAt(_bounds.Location);
        _scale = _factor;
        Size nativeSize = NativeSize(_bounds.Size);
        int width = nativeSize.Width;
        int height = nativeSize.Height;
        _nativeOrigin = layout.ToNative(_bounds.Location);
        SdlWindow? owner = options.Owner as SdlWindow;
        if (options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip && owner is not null)
        {
            flags |= options.Kind == PlatformWindowKind.Tooltip ? SDL_WindowFlags.SDL_WINDOW_TOOLTIP : SDL_WindowFlags.SDL_WINDOW_POPUP_MENU;
            flags &= ~SDL_WindowFlags.SDL_WINDOW_BORDERLESS;
            _popupParent = owner;
            _window = SDL_CreatePopupWindow(owner._window, _nativeOrigin.X - owner._nativeOrigin.X, _nativeOrigin.Y - owner._nativeOrigin.Y, width, height, flags);
        }
        else
        {
            if (options.Kind == PlatformWindowKind.Tooltip)
            {
                flags |= SDL_WindowFlags.SDL_WINDOW_UTILITY | SDL_WindowFlags.SDL_WINDOW_NOT_FOCUSABLE;
            }
            else if (options.Kind == PlatformWindowKind.Popup)
            {
                flags |= SDL_WindowFlags.SDL_WINDOW_UTILITY | SDL_WindowFlags.SDL_WINDOW_NOT_FOCUSABLE | SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP;
            }
            else if (!options.ShowInTaskbar)
            {
                flags |= SDL_WindowFlags.SDL_WINDOW_UTILITY;
            }

            _window = SDL_CreateWindow(_title, width, height, flags);
            if (_window is not null)
            {
                SDL_SetWindowPosition(_window, _nativeOrigin.X, _nativeOrigin.Y);
                if (owner is not null && options.Kind == PlatformWindowKind.Owned)
                {
                    SDL_SetWindowParent(_window, owner._window);
                }
            }
        }

        if (_window is null)
        {
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL_GetError()}");
        }

        Id = SDL_GetWindowID(_window);

        // The actual scale of the window (a popup or window placed across monitors may differ from the prediction).
        (float scale, float factor) = ComputeScale();
        _scale = scale;
        if (factor != _factor)
        {
            _factor = factor;
            Size size = NativeSize(_bounds.Size);
            SDL_SetWindowSize(_window, size.Width, size.Height);
        }
        _renderer = SDL_CreateRenderer(_window, (string?)null);
        if (_renderer is null)
        {
            throw new InvalidOperationException($"SDL_CreateRenderer failed: {SDL_GetError()}");
        }

        SDL_SetRenderDrawBlendMode(_renderer, SDL_BlendMode.SDL_BLENDMODE_NONE);
        if (options.MinimumSize != Size.Empty)
        {
            MinimumSize = options.MinimumSize;
        }

        if (options.MaximumSize != Size.Empty)
        {
            MaximumSize = options.MaximumSize;
        }

        // WinForms-NT draws the caption and borders: SDL asks it which areas move or resize the window.
        _self = GCHandle.Alloc(this);
        SDL_SetWindowHitTest(_window, &HitTestCallback, GCHandle.ToIntPtr(_self));
    }

    internal SDL_WindowID Id { get; }

    /// <summary>The X11 display and window of this window, or (0, 0) when the video driver is not X11.</summary>
    internal (nint Display, ulong Window) X11Handles
    {
        get
        {
            SDL_PropertiesID props = SDL_GetWindowProperties(_window);
            nint display = SDL_GetPointerProperty(props, SDL_PROP_WINDOW_X11_DISPLAY_POINTER, 0);
            long window = SDL_GetNumberProperty(props, SDL_PROP_WINDOW_X11_WINDOW_NUMBER, 0);
            return (display, (ulong)window);
        }
    }

    /// <summary>The Win32 window handle (HWND) of this window, or 0 when the video driver is not Windows.</summary>
    internal nint Win32Handle
        => _window is null ? 0 : SDL_GetPointerProperty(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0);

    /// <summary>The <c>NSWindow</c> of this window, or 0 when the video driver is not Cocoa.</summary>
    internal nint CocoaWindow
        => _window is null ? 0 : SDL_GetPointerProperty(SDL_GetWindowProperties(_window), SDL_PROP_WINDOW_COCOA_WINDOW_POINTER, 0);

    internal IPlatformWindowSink Sink { get; }

    internal SdlPlatform Platform => _platform;

    /// <summary>The kind of the window (normal, owned, popup, tooltip).</summary>
    internal PlatformWindowKind Kind => _options.Kind;

    /// <summary>The position of the window in SDL global coordinates (pixels on X11).</summary>
    internal Point NativeOrigin => _nativeOrigin;

    private AtSpiWindow? _accessibility;
    private bool _accessibilityCreated;

    /// <summary>
    ///  The AT-SPI2 bridge of the window on Linux (Orca), see <see cref="AtSpiApplication"/>; none for tooltips, on the
    ///  other systems (whose SDL windows get no accessibility) or when disabled (NO_AT_BRIDGE=1, WINFORMS_NT_ATSPI=0).
    /// </summary>
    public IPlatformAccessibility? Accessibility
    {
        get
        {
            if (!_accessibilityCreated)
            {
                _accessibilityCreated = true;
                if (_options.Kind != PlatformWindowKind.Tooltip && AtSpiApplication.Enabled)
                {
                    _accessibility = new AtSpiWindow(this, screenCoordinates: SDL_GetCurrentVideoDriver() == "x11");
                }
            }

            return _accessibility;
        }
    }

    /// <summary>The window got or lost the keyboard focus (from <see cref="SdlPlatform"/>).</summary>
    internal void OnActivatedByPlatform(bool active) => _accessibility?.OnActivated(active);

    PlatformWindowKind IAtSpiWindowHost.Kind => Kind;

    float IAtSpiWindowHost.Factor => Factor;

    Point IAtSpiWindowHost.NativeOrigin => NativeOrigin;

    void IAtSpiWindowHost.Defer(Action action) => _platform.Defer(action);

    public void SetTextEditing(bool editing, Rectangle caret)
    {
        if (editing)
        {
            _accessibility?.OnCaretMoved();
        }
    }

    /// <summary>The HWND (Windows), NSWindow (macOS) or X11 window id (X11) of this window; 0 on Wayland.</summary>
    public nint NativeHandle
        => _window is null ? 0
            : OperatingSystem.IsWindows() ? Win32Handle
            : OperatingSystem.IsMacOS() ? CocoaWindow
            : (nint)X11Handles.Window;

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds == value || _window is null)
            {
                return;
            }

            _bounds = value;
            _nativeOrigin = _platform.Layout.ToNative(value.Location);
            Point origin = PopupParentOrigin;
            SDL_SetWindowPosition(_window, _nativeOrigin.X - origin.X, _nativeOrigin.Y - origin.Y);
            Size size = NativeSize(value.Size);
            SDL_SetWindowSize(_window, size.Width, size.Height);
        }
    }

    /// <summary>Surface pixels per logical unit: the SDL display scale of the window, or the WINFORMS_NT_SCALE override.</summary>
    public float Scale => _scale;

    /// <summary>SDL window units (pixels on Windows/X11, points on macOS/Wayland) per logical unit.</summary>
    internal float Factor => _factor;

    /// <summary>A position in SDL window coordinates (mouse, wheel, drop) in logical units.</summary>
    internal Point ToLogical(float x, float y) => DesktopScaling.ToLogicalPoint(x, y, _factor);

    private Size NativeSize(Size logical) => DesktopScaling.ToNativeSize(new Size(Math.Max(1, logical.Width), Math.Max(1, logical.Height)), _factor);

    /// <summary>The display scale and the factor (display scale / pixel density) SDL reports for the window now.</summary>
    private (float Scale, float Factor) ComputeScale()
    {
        float density = SDL_GetWindowPixelDensity(_window);
        if (!(density > 0) || !float.IsFinite(density))
        {
            density = 1f;
        }

        float scale = _platform.ScaleOverride ?? SDL_GetWindowDisplayScale(_window);
        if (!(scale > 0) || !float.IsFinite(scale))
        {
            scale = density;
        }

        return (scale, scale / density);
    }

    /// <summary>
    ///  Follows the display scale of the window (moved to another monitor, monitor settings changed): keeps the
    ///  logical size (resizes the native window when its units are pixels) and reports the new scale to WinForms-NT,
    ///  which reallocates the back buffer and repaints. Returns whether the scale or the factor changed.
    /// </summary>
    private bool RefreshScale(bool notify)
    {
        if (_window is null)
        {
            return false;
        }

        (float scale, float factor) = ComputeScale();
        if (scale == _scale && factor == _factor)
        {
            return false;
        }

        bool scaleChanged = scale != _scale;
        _scale = scale;
        if (factor != _factor)
        {
            _factor = factor;
            ApplySizeLimits();
            if (_state == FormWindowState.Normal)
            {
                Size size = NativeSize(_bounds.Size);
                int w;
                int h;
                SDL_GetWindowSize(_window, &w, &h);
                if (w != size.Width || h != size.Height)
                {
                    SDL_SetWindowSize(_window, size.Width, size.Height);
                    SDL_SyncWindow(_window);
                }
            }
        }

        if (notify && scaleChanged)
        {
            Sink.OnScaleChanged(scale);
        }

        return true;
    }

    internal void OnScaleChangedByPlatform()
    {
        if (RefreshScale(notify: true))
        {
            OnBoundsChangedByPlatform();
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            SDL_SetWindowTitle(_window, _title);
        }
    }

    public bool Visible => _visible;

    public FormWindowState WindowState
    {
        get => _state;
        set
        {
            if (_state == value)
            {
                return;
            }

            _state = value;
            switch (value)
            {
                case FormWindowState.Maximized:
                    SDL_MaximizeWindow(_window);
                    break;
                case FormWindowState.Minimized:
                    SDL_MinimizeWindow(_window);
                    break;
                default:
                    SDL_RestoreWindow(_window);
                    break;
            }
        }
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            _topMost = value;
            SDL_SetWindowAlwaysOnTop(_window, value);
        }
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = value;
            SDL_SetWindowOpacity(_window, (float)value);
        }
    }

    public Size MinimumSize
    {
        get => _minimumSize;
        set
        {
            _minimumSize = value;
            ApplySizeLimits();
        }
    }

    public Size MaximumSize
    {
        get => _maximumSize;
        set
        {
            _maximumSize = value;
            ApplySizeLimits();
        }
    }

    private void ApplySizeLimits()
    {
        Size min = DesktopScaling.ToNativeSize(_minimumSize, _factor);
        Size max = DesktopScaling.ToNativeSize(_maximumSize, _factor);
        SDL_SetWindowMinimumSize(_window, min.Width, min.Height);
        SDL_SetWindowMaximumSize(_window, max.Width, max.Height);
    }

    public void Show(bool activate)
    {
        _visible = true;
        SDL_ShowWindow(_window);
        if (!_mapped)
        {
            // SDL X11 maps a borderless window where it was created (centered), ignoring a position set while hidden.
            _mapped = true;
            if (_popupParent is null)
            {
                SDL_SetWindowPosition(_window, _nativeOrigin.X, _nativeOrigin.Y);
            }
        }

        if (activate && _options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned)
        {
            SDL_RaiseWindow(_window);
        }

        _accessibility?.AnnounceShown();
    }

    public void Hide()
    {
        _visible = false;
        SDL_HideWindow(_window);
        _accessibility?.AnnounceHidden();
    }

    public void Activate() => SDL_RaiseWindow(_window);

    public void Present(Bitmap surface, Rectangle dirty)
    {
        if (_window is null)
        {
            return;
        }

        _lastSurface = surface;
        Size size = surface.Size;
        if (_texture is null || _textureSize != size)
        {
            if (_texture is not null)
            {
                SDL_DestroyTexture(_texture);
            }

            _texture = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, size.Width, size.Height);
            SDL_SetTextureBlendMode(_texture, SDL_BlendMode.SDL_BLENDMODE_NONE);
            _textureSize = size;
            dirty = new Rectangle(Point.Empty, size);
        }

        dirty.Intersect(new Rectangle(Point.Empty, size));
        if (!dirty.IsEmpty)
        {
            // Format32bppArgb is laid out like SDL_PIXELFORMAT_ARGB8888 (BGRA bytes on little-endian machines).
            BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                SDL_Rect rect = new() { x = dirty.X, y = dirty.Y, w = dirty.Width, h = dirty.Height };
                SDL_UpdateTexture(_texture, &rect, data.Scan0, data.Stride);
            }
            finally
            {
                surface.UnlockBits(data);
            }
        }

        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 0);
        RenderFrame();
    }

    /// <summary>
    ///  Draws the texture: pixel for pixel when it differs from the window's pixel size only by the rounding of a
    ///  fractional scale (no resampling blur), stretched otherwise (a frame of the previous size during a resize).
    /// </summary>
    private void RenderFrame()
    {
        SDL_RenderClear(_renderer);
        int w;
        int h;
        if (SDL_GetCurrentRenderOutputSize(_renderer, &w, &h)
            && (w != _textureSize.Width || h != _textureSize.Height)
            && Math.Abs(w - _textureSize.Width) <= 2 && Math.Abs(h - _textureSize.Height) <= 2)
        {
            SDL_FRect dst = new() { x = 0, y = 0, w = _textureSize.Width, h = _textureSize.Height };
            SDL_RenderTexture(_renderer, _texture, null, &dst);
        }
        else
        {
            SDL_RenderTexture(_renderer, _texture, null, null);
        }

        SDL_RenderPresent(_renderer);
    }

    internal void OnExposed()
    {
        Redraw();
        Sink.OnExposed();
    }

    /// <summary>Presents the last frame again (after an expose or a resize, when the renderer has the new size).</summary>
    private void Redraw()
    {
        if (_lastSurface is not null && _texture is not null)
        {
            RenderFrame();
        }
    }

    /// <summary>The SDL global position SDL measures the coordinates of this popup window from.</summary>
    private Point PopupParentOrigin => _popupParent?._nativeOrigin ?? Point.Empty;

    internal void OnBoundsChangedByPlatform()
    {
        if (_window is null)
        {
            return;
        }

        // A move to a monitor with another scale: adopt it first, so that the new size is read with the new factor.
        RefreshScale(notify: true);
        int x;
        int y;
        int w;
        int h;
        SDL_GetWindowPosition(_window, &x, &y);
        SDL_GetWindowSize(_window, &w, &h);
        Point origin = PopupParentOrigin;
        Point nativeOrigin = new(x + origin.X, y + origin.Y);
        Size expectedSize = NativeSize(_bounds.Size);

        // Unchanged native values keep the logical ones (no rounding drift at fractional factors).
        Rectangle bounds = _bounds;
        if (nativeOrigin != _nativeOrigin)
        {
            _nativeOrigin = nativeOrigin;
            bounds.Location = _platform.Layout.ToLogical(nativeOrigin);
        }

        if (w != expectedSize.Width || h != expectedSize.Height)
        {
            bounds.Size = DesktopScaling.ToLogicalSize(new Size(w, h), _factor);
        }

        // Popups (menus, dropdowns, the command palette) are placed and sized by the application only. A geometry
        // reported by the window system that differs from the requested one (a late event for an earlier size, or a
        // window manager constraint) must not resize the control: the window would then be taller or shorter than
        // the popup it shows. Ask for the requested geometry again and repaint the last frame at the new size.
        if (_popupParent is not null || _options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip)
        {
            if (bounds.Size != _bounds.Size)
            {
                SDL_SetWindowSize(_window, expectedSize.Width, expectedSize.Height);
            }

            Redraw();
            return;
        }

        if (bounds != _bounds)
        {
            _bounds = bounds;
            Sink.OnBoundsChanged(bounds);
        }
    }

    internal void OnStateChangedByPlatform(FormWindowState state)
    {
        _state = state;
        Sink.OnWindowStateChanged(state);
        OnBoundsChangedByPlatform();
    }

    public void SetIcon(Bitmap? icon)
    {
        if (icon is null || _window is null)
        {
            return;
        }

        BitmapData data = icon.LockBits(new Rectangle(Point.Empty, icon.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            SDL_Surface* surface = SDL_CreateSurfaceFrom(icon.Width, icon.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, data.Scan0, data.Stride);
            if (surface is not null)
            {
                SDL_SetWindowIcon(_window, surface);
                SDL_DestroySurface(surface);
            }
        }
        finally
        {
            icon.UnlockBits(data);
        }
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
        => SDL_SetCursor(SdlCursors.Get(shape, custom, hotSpot, _factor, _scale));

    public void SetMouseCapture(bool capture) => SDL_CaptureMouse(capture);

    public void StartTextInput(Rectangle caret)
    {
        if (!caret.IsEmpty)
        {
            Rectangle native = DesktopScaling.ToNativeRectangle(caret, _factor);
            SDL_Rect rect = new() { x = native.X, y = native.Y, w = native.Width, h = native.Height };
            SDL_SetTextInputArea(_window, &rect, 0);
        }

        SDL_StartTextInput(_window);
    }

    public void StopTextInput() => SDL_StopTextInput(_window);

    /// <summary>The input method composition in progress (from SDL_EVENT_TEXT_EDITING), empty when none.</summary>
    internal string Composition { get; set; } = string.Empty;

    /// <summary>
    ///  Commits the composition in progress (ImmNotifyIME CPS_COMPLETE): SDL3 has no commit call, so the composed text is
    ///  delivered as text input and the input method's composition is cleared.
    /// </summary>
    public void CompleteComposition()
    {
        string text = Composition;
        if (_window is null || text.Length == 0)
        {
            return;
        }

        Composition = string.Empty;
        Sink.OnTextComposition(string.Empty, 0, 0);
        Sink.OnTextInput(text);
        SDL_ClearComposition(_window);
    }

    public void Dispose()
    {
        if (_window is null)
        {
            return;
        }

        _platform.Remove(this);
        if (_texture is not null)
        {
            SDL_DestroyTexture(_texture);
            _texture = null;
        }

        SDL_DestroyRenderer(_renderer);
        _renderer = null;
        SDL_DestroyWindow(_window);
        _window = null;
        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static SDL_HitTestResult HitTestCallback(SDL_Window* window, SDL_Point* point, IntPtr data)
    {
        try
        {
            if (GCHandle.FromIntPtr(data).Target is not SdlWindow self)
            {
                return SDL_HitTestResult.SDL_HITTEST_NORMAL;
            }

            return self.Sink.HitTest(self.ToLogical(point->x, point->y)) switch
            {
                PlatformHitTest.Caption => SDL_HitTestResult.SDL_HITTEST_DRAGGABLE,
                PlatformHitTest.Left => SDL_HitTestResult.SDL_HITTEST_RESIZE_LEFT,
                PlatformHitTest.Right => SDL_HitTestResult.SDL_HITTEST_RESIZE_RIGHT,
                PlatformHitTest.Top => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOP,
                PlatformHitTest.Bottom => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOM,
                PlatformHitTest.TopLeft => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPLEFT,
                PlatformHitTest.TopRight => SDL_HitTestResult.SDL_HITTEST_RESIZE_TOPRIGHT,
                PlatformHitTest.BottomLeft => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMLEFT,
                PlatformHitTest.BottomRight => SDL_HitTestResult.SDL_HITTEST_RESIZE_BOTTOMRIGHT,
                _ => SDL_HitTestResult.SDL_HITTEST_NORMAL,
            };
        }
        catch
        {
            return SDL_HitTestResult.SDL_HITTEST_NORMAL;
        }
    }
}

/// <summary>Caches the SDL cursors.</summary>
internal static unsafe class SdlCursors
{
    private static readonly Dictionary<PlatformCursorShape, IntPtr> s_system = [];
    private static readonly Dictionary<(Bitmap Image, float Factor, float Scale), IntPtr> s_custom = [];

    /// <summary>
    ///  Gets the SDL cursor of <paramref name="shape"/>. A custom image is in logical units: its base image is resampled
    ///  to SDL window units (<paramref name="factor"/>: the device pixels on Windows and X11) and, where the pixel
    ///  density does the scaling (macOS, Wayland), an alternate image at the device <paramref name="scale"/> lets SDL
    ///  show it crisp. The hot spot is converted the same way.
    /// </summary>
    internal static SDL_Cursor* Get(PlatformCursorShape shape, Bitmap? custom, Point hotSpot, float factor = 1f, float scale = 1f)
    {
        if (shape == PlatformCursorShape.Custom && custom is not null)
        {
            if (!s_custom.TryGetValue((custom, factor, scale), out IntPtr cached))
            {
                SDL_Surface* surface = ToSurface(custom, factor);
                if (surface is not null && scale != factor)
                {
                    SDL_Surface* alternate = ToSurface(custom, scale);
                    if (alternate is not null)
                    {
                        SDL_AddSurfaceAlternateImage(surface, alternate);
                        SDL_DestroySurface(alternate);
                    }
                }

                cached = surface is null ? 0 : (IntPtr)SDL_CreateColorCursor(surface, (int)Math.Round(hotSpot.X * factor), (int)Math.Round(hotSpot.Y * factor));
                SDL_DestroySurface(surface);
                s_custom[(custom, factor, scale)] = cached;
            }

            return (SDL_Cursor*)cached;
        }

        if (!s_system.TryGetValue(shape, out IntPtr cursor))
        {
            SDL_SystemCursor id = shape switch
            {
                PlatformCursorShape.IBeam => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
                PlatformCursorShape.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
                PlatformCursorShape.AppStarting => SDL_SystemCursor.SDL_SYSTEM_CURSOR_PROGRESS,
                PlatformCursorShape.Cross => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
                PlatformCursorShape.Hand => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
                PlatformCursorShape.Help => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
                PlatformCursorShape.No => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED,
                PlatformCursorShape.SizeAll => SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE,
                PlatformCursorShape.SizeNESW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE,
                PlatformCursorShape.SizeNS or PlatformCursorShape.HSplit => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
                PlatformCursorShape.SizeNWSE => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE,
                PlatformCursorShape.SizeWE or PlatformCursorShape.VSplit => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
                _ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
            };

            cursor = (IntPtr)SDL_CreateSystemCursor(id);
            s_system[shape] = cursor;
        }

        return (SDL_Cursor*)cursor;
    }

    /// <summary>A copy of <paramref name="image"/> resampled by <paramref name="scale"/> in an SDL surface.</summary>
    private static SDL_Surface* ToSurface(Bitmap image, float scale)
    {
        using Bitmap? resampled = scale == 1f ? null : Resample(image, scale);
        Bitmap source = resampled ?? image;
        SDL_Surface* surface = SDL_CreateSurface(source.Width, source.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
        if (surface is null)
        {
            return null;
        }

        BitmapData data = source.LockBits(new Rectangle(Point.Empty, source.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < source.Height; y++)
            {
                Buffer.MemoryCopy((byte*)data.Scan0 + ((long)y * data.Stride), (byte*)surface->pixels + ((long)y * surface->pitch), surface->pitch, source.Width * 4L);
            }
        }
        finally
        {
            source.UnlockBits(data);
        }

        return surface;
    }

    /// <summary>Resamples an image: nearest neighbor at whole scales (crisp pixel art), bicubic otherwise.</summary>
    internal static Bitmap Resample(Bitmap image, float scale)
    {
        int width = Math.Max(1, (int)Math.Ceiling((image.Width * scale) - 0.001f));
        int height = Math.Max(1, (int)Math.Ceiling((image.Height * scale) - 0.001f));
        Bitmap result = new(width, height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.InterpolationMode = scale == MathF.Round(scale) ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        g.DrawImage(image, new Rectangle(0, 0, width, height));
        return result;
    }

    internal static void Dispose()
    {
        foreach (IntPtr cursor in s_system.Values.Concat(s_custom.Values))
        {
            SDL_DestroyCursor((SDL_Cursor*)cursor);
        }

        s_system.Clear();
        s_custom.Clear();
    }
}
