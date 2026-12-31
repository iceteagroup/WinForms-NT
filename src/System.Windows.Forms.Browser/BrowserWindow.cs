// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace System.Windows.Forms.Platform.Browser;

/// <summary>
///  A top-level surface: a canvas positioned in the desktop element. Its bounds are CSS pixels of the page (logical
///  units); the canvas has the size of the back buffer (logical size times devicePixelRatio). The managed caption and
///  borders move and resize it (<see cref="IPlatformWindowSink.HitTest"/>), as the window manager does on a desktop.
/// </summary>
internal sealed unsafe class BrowserWindow : IPlatformWindow, INTTouchWindow, IPlatformTextMirror
{
    private const int DragThreshold = 4;

    private readonly BrowserPlatform _platform;
    private readonly PlatformWindowOptions _options;
    private Rectangle _bounds;
    private Rectangle _restoreBounds;
    private float _scale;
    private string _title;
    private bool _visible;
    private bool _disposed;
    private FormWindowState _state;
    private bool _topMost;
    private double _opacity = 1;
    private string _cursor = "default";
    private string _shownCursor = "default";

    // The size of the surface last presented: a new size is presented whole (the canvas was cleared).
    private Size _presentedSize;

    // The band of a present converted to RGBA for the canvas (an ImageData over WebAssembly memory), one for every
    // window: a window keeps no copy of its surface, and WebAssembly memory never shrinks.
    private const int BandBytes = 1 << 20;
    private static byte* s_band;
    private static int s_bandBytes;

    // An interactive move (caption) or resize (border) in progress.
    private PlatformHitTest _drag = PlatformHitTest.Client;
    private PointF _dragStart;
    private Rectangle _dragBounds;
    private bool _dragMoved;

    internal BrowserWindow(BrowserPlatform platform, int id, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        Id = id;
        _options = options;
        Sink = sink;
        _title = options.Title;
        _topMost = options.TopMost;
        _scale = platform.Scale;
        MinimumSize = options.MinimumSize;
        MaximumSize = options.MaximumSize;
        Bridge = BrowserApplication.Accessibility == BrowserAccessibilityMode.Never ? null : new BrowserAccessibility(platform, this);
        BrowserInterop.CreateWindow(id, (int)options.Kind, options.Transparent);
        _bounds = options.Bounds;
        UpdateBounds();
    }

    internal int Id { get; }

    internal IPlatformWindowSink Sink { get; }

    /// <summary>The elements of the window for assistive technologies, or <see langword="null"/>.</summary>
    internal BrowserAccessibility? Bridge { get; }

    public IPlatformAccessibility? Accessibility => Bridge;

    /// <summary>The WinForms-NT window (touch services: what a finger scrolls, TouchPan).</summary>
    internal NTTopLevelWindow? TopLevel => Sink as NTTopLevelWindow;

    internal PlatformWindowKind Kind => _options.Kind;

    internal IPlatformWindow? Owner => _options.Owner;

    internal bool CanActivate => _options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned;

    internal bool Captured { get; private set; }

    /// <summary>The stacking layer: the page (the main form in page mode), forms, topmost forms, popups, tooltips.</summary>
    internal int Layer => _options.Kind switch
    {
        PlatformWindowKind.Tooltip => 3,
        PlatformWindowKind.Popup => 2,
        _ => _surface ? -1 : _topMost ? 1 : 0,
    };

    private bool _surface;
    private string? _iconUrl;

    /// <summary>
    ///  The window is the page (the main form in page mode, docs/WASM.md): it covers the viewport exactly and follows
    ///  it, stays below the other windows, is not moved, resized, minimized or restored, and gives the tab its title
    ///  and its icon.
    /// </summary>
    public bool IsApplicationSurface
    {
        get => _surface;
        set
        {
            if (_surface == value)
            {
                return;
            }

            _surface = value;
            _drag = PlatformHitTest.Client;
            BrowserInterop.SetPage(Id, value);
            if (value)
            {
                _bounds = new Rectangle(Point.Empty, _platform.Viewport);
                UpdateBounds();
                if (_visible)
                {
                    BrowserInterop.SetVisible(Id, true);
                }

                BrowserInterop.SetTitle(_title);
                if (_iconUrl is not null)
                {
                    BrowserInterop.SetFavicon(_iconUrl);
                }
            }
            else
            {
                BrowserInterop.SetFavicon(string.Empty);
                if (_state == FormWindowState.Minimized)
                {
                    BrowserInterop.SetVisible(Id, false);
                }
            }

            _platform.OnSurfaceChanged(this);
        }
    }

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds == value)
            {
                return;
            }

            if (_surface)
            {
                // The page is where it is: refused, as a window manager refuses a move (the form is told its bounds).
                _platform.Post(() =>
                {
                    if (!_disposed && _surface)
                    {
                        Sink.OnBoundsChanged(_bounds);
                    }
                });
                return;
            }

            _bounds = value;
            UpdateBounds();
        }
    }

    private Size SurfaceSize => new(Math.Max(1, (int)Math.Ceiling(_bounds.Width * _scale - 0.001)), Math.Max(1, (int)Math.Ceiling(_bounds.Height * _scale - 0.001)));

    private void UpdateBounds()
    {
        Size surface = SurfaceSize;
        BrowserInterop.SetBounds(Id, _bounds.X, _bounds.Y, Math.Max(1, _bounds.Width), Math.Max(1, _bounds.Height), surface.Width, surface.Height);
    }

    public float Scale => _scale;

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            if (_surface || (_platform.Surface is null && _platform.Active == this))
            {
                BrowserInterop.SetTitle(_title);
            }
        }
    }

    public bool Visible => _visible;

    public FormWindowState WindowState
    {
        get => _state;
        set
        {
            if (_state == value || _surface)
            {
                // The page has no window state.
                return;
            }

            FormWindowState previous = _state;
            _state = value;
            switch (value)
            {
                case FormWindowState.Maximized:
                    if (previous == FormWindowState.Normal)
                    {
                        _restoreBounds = _bounds;
                    }

                    SetBoundsAndNotify(MaximizedBounds);
                    BrowserInterop.SetVisible(Id, _visible);
                    break;
                case FormWindowState.Minimized:
                    // No task bar: a minimized form is hidden until the program restores it.
                    if (previous == FormWindowState.Normal)
                    {
                        _restoreBounds = _bounds;
                    }

                    BrowserInterop.SetVisible(Id, false);
                    _platform.OnHidden(this);
                    break;
                default:
                    BrowserInterop.SetVisible(Id, _visible);
                    if (previous != FormWindowState.Normal && !_restoreBounds.IsEmpty)
                    {
                        SetBoundsAndNotify(_restoreBounds);
                    }

                    break;
            }

            _platform.Post(() => Sink.OnWindowStateChanged(_state));
        }
    }

    /// <summary>
    ///  The page, with the invisible margin of the managed frame outside it (as Windows and the X11 backend place a
    ///  maximized window), for forms drawn with a transparent frame (shadow, rounded corners).
    /// </summary>
    private Rectangle MaximizedBounds
    {
        get
        {
            Rectangle page = new(Point.Empty, _platform.Viewport);
            if (_options.Transparent)
            {
                page.Inflate(MaximizedMargin, MaximizedMargin);
            }

            return page;
        }
    }

    internal const int MaximizedMargin = 8;

    private void SetBoundsAndNotify(Rectangle bounds)
    {
        Bounds = bounds;
        _platform.Post(() =>
        {
            if (!_disposed)
            {
                Sink.OnBoundsChanged(_bounds);
            }
        });
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            _topMost = value;
            _platform.Restack();
        }
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0, 1);
            BrowserInterop.SetOpacity(Id, _opacity);
        }
    }

    public Size MinimumSize { get; set; }

    public Size MaximumSize { get; set; }

    public void Show(bool activate)
    {
        _visible = true;
        if (_state != FormWindowState.Minimized)
        {
            BrowserInterop.SetVisible(Id, true);
        }

        if (activate && CanActivate)
        {
            _platform.Activate(this);
        }
        else
        {
            _platform.Raise(this);
        }
    }

    public void Hide()
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        BrowserInterop.SetVisible(Id, false);
        _platform.OnHidden(this);
    }

    public void Activate()
    {
        if (_visible)
        {
            _platform.Activate(this);
        }
    }

    public void Present(Bitmap surface, Rectangle dirty)
    {
        int width = surface.Width;
        int height = surface.Height;
        if (_presentedSize != surface.Size)
        {
            _presentedSize = surface.Size;
            dirty = new Rectangle(0, 0, width, height);
        }

        dirty.Intersect(new Rectangle(0, 0, width, height));
        if (dirty.Width <= 0 || dirty.Height <= 0)
        {
            return;
        }

        // The rectangle in bands of at most BandBytes: each converted to RGBA and put on the canvas.
        int rowBytes = dirty.Width * 4;
        int bandRows = Math.Clamp(BandBytes / rowBytes, 1, dirty.Height);
        if (s_bandBytes < bandRows * rowBytes)
        {
            NativeMemory.Free(s_band);
            s_bandBytes = Math.Max(bandRows * rowBytes, Math.Min(BandBytes, s_bandBytes * 2));
            s_band = (byte*)NativeMemory.Alloc((nuint)s_bandBytes);
        }

        BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int top = 0; top < dirty.Height; top += bandRows)
            {
                int rows = Math.Min(bandRows, dirty.Height - top);
                for (int y = 0; y < rows; y++)
                {
                    ToRgba((uint*)((byte*)data.Scan0 + ((long)(top + y) * data.Stride)), (uint*)(s_band + ((long)y * rowBytes)), dirty.Width);
                }

                BrowserInterop.Present(Id, (int)s_band, width, height, dirty.X, dirty.Y + top, dirty.Width, rows);
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }
    }

    /// <summary>Format32bppArgb (0xAARRGGBB: bytes B, G, R, A) to the bytes R, G, B, A of ImageData; both straight alpha.</summary>
    internal static void ToRgba(uint* source, uint* target, int count)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<byte> swap = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i <= count - 4; i += 4)
            {
                Vector128.Shuffle(Vector128.Load(source + i).AsByte(), swap).AsUInt32().Store(target + i);
            }
        }

        for (; i < count; i++)
        {
            uint p = source[i];
            target[i] = (p & 0xFF00FF00u) | ((p >> 16) & 0xFFu) | ((p & 0xFFu) << 16);
        }
    }

    /// <summary>The icon of the form that is the page is the icon of the tab (not the default icon of forms).</summary>
    public void SetIcon(Bitmap? icon)
    {
        string url = string.Empty;
        if (icon is not null && !(TopLevel?.Root is Form form && ReferenceEquals(form.Icon, Form.DefaultIcon)))
        {
            using MemoryStream png = new();
            icon.Save(png, ImageFormat.Png);
            url = "data:image/png;base64," + Convert.ToBase64String(png.ToArray());
        }

        if (_iconUrl == url)
        {
            return;
        }

        _iconUrl = url;
        if (_surface)
        {
            BrowserInterop.SetFavicon(url);
        }
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
    {
        _cursor = shape switch
        {
            PlatformCursorShape.IBeam => "text",
            PlatformCursorShape.Wait => "wait",
            PlatformCursorShape.AppStarting => "progress",
            PlatformCursorShape.Cross => "crosshair",
            PlatformCursorShape.Hand => "pointer",
            PlatformCursorShape.Help => "help",
            PlatformCursorShape.No => "not-allowed",
            PlatformCursorShape.SizeAll => "move",
            PlatformCursorShape.SizeNESW => "nesw-resize",
            PlatformCursorShape.SizeNS => "ns-resize",
            PlatformCursorShape.SizeNWSE => "nwse-resize",
            PlatformCursorShape.SizeWE => "ew-resize",
            PlatformCursorShape.HSplit => "row-resize",
            PlatformCursorShape.VSplit => "col-resize",
            PlatformCursorShape.Hidden => "none",
            PlatformCursorShape.Custom when custom is not null => CustomCursor(custom, hotSpot),
            _ => "default",
        };
        ShowCursor(_cursor);
    }

    private static string CustomCursor(Bitmap image, Point hotSpot)
    {
        using MemoryStream png = new();
        image.Save(png, ImageFormat.Png);
        return $"url(data:image/png;base64,{Convert.ToBase64String(png.ToArray())}) {hotSpot.X} {hotSpot.Y}, default";
    }

    private void ShowCursor(string css)
    {
        if (_shownCursor != css)
        {
            _shownCursor = css;
            BrowserInterop.SetCursor(Id, css);
        }
    }

    public void SetMouseCapture(bool capture) => Captured = capture;

    public void StartTextInput(Rectangle caret) => UpdateTextInput(true, caret);

    public void StopTextInput()
    {
    }

    private bool _editing;

    public void SetTextEditing(bool editing, Rectangle caret)
    {
        _editing = editing;
        UpdateTextInput(editing, caret);
    }

    /// <summary>
    ///  The keyboard of the focused editor, as the page's attributes: inputmode (the layout: number pad, email, phone...),
    ///  enterkeyhint (the label of the return key) and autocapitalize. A signed number gets the text keyboard: the number
    ///  pads of phones have no minus key.
    /// </summary>
    public void SetTextInputOptions(PlatformTextInputOptions options)
    {
        string mode = options.KeyboardType switch
        {
            SoftKeyboardType.Number => options.Signed ? "text" : "numeric",
            SoftKeyboardType.Decimal => options.Signed ? "text" : "decimal",
            SoftKeyboardType.Phone => "tel",
            SoftKeyboardType.Email => "email",
            SoftKeyboardType.Url => "url",
            SoftKeyboardType.Search => "search",
            _ => "text",
        };
        string enter = options.ReturnKey switch
        {
            SoftKeyboardReturnKey.Done => "done",
            SoftKeyboardReturnKey.Next => "next",
            SoftKeyboardReturnKey.Go => "go",
            SoftKeyboardReturnKey.Search => "search",
            SoftKeyboardReturnKey.Send => "send",
            _ => options.Multiline ? "enter" : "",
        };
        string capitalize = options.Capitalization switch
        {
            SoftKeyboardCapitalization.Sentences => "sentences",
            SoftKeyboardCapitalization.Words => "words",
            SoftKeyboardCapitalization.Characters => "characters",
            _ => "off",
        };
        BrowserInterop.SetTextInputOptions(mode, enter, capitalize, options.AutoCorrect && options.KeyboardType != SoftKeyboardType.Password);
    }

    /// <summary>The invisible text field over the focused text box (window coordinates), or none.</summary>
    public void SetTextMirror(PlatformTextMirror? mirror)
        => BrowserInterop.SetTextMirror(Id, PlatformTextMirror.ToValues(mirror), mirror?.Text ?? string.Empty, mirror?.FontFamily ?? string.Empty);

    private void UpdateTextInput(bool active, Rectangle caret)
        => BrowserInterop.SetTextInput(active, _editing, _bounds.X + caret.X, _bounds.Y + caret.Y, Math.Max(1, caret.Width), Math.Max(1, caret.Height));

    // -----------------------------------------------------------------------------------------------------------------
    // Input from the platform
    // -----------------------------------------------------------------------------------------------------------------

    private static Point ToPoint(PointF p) => new((int)Math.Floor(p.X), (int)Math.Floor(p.Y));

    private bool CanMoveResize => !_surface && _options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned;

    // A finger, as NTTouchInput turns it into the mouse (BrowserPlatform.Touch.cs).

    IPlatformWindowSink INTTouchWindow.Sink => Sink;

    bool INTTouchWindow.IsClosed => _disposed;

    void INTTouchWindow.PointerEnter(PointF position)
    {
        _platform.SetMouseWindow(this);
        OnPointerMove(position);
    }

    void INTTouchWindow.PointerMotion(PointF position) => OnPointerMove(position);

    void INTTouchWindow.PointerButton(PointF position, MouseButtons button, bool down, int clicks)
    {
        if (down)
        {
            _platform.SetMouseWindow(this);
            OnPointerDown(position, button, clicks);
        }
        else
        {
            OnPointerUp(position, button);
        }
    }

    void INTTouchWindow.PointerLeave()
    {
        // There is no hover on a touch screen: the "mouse" leaves when the finger is lifted.
        if (!Captured)
        {
            Sink.OnMouseLeave();
        }

        _platform.ForgetMouseWindow(this);
    }

    internal void OnPointerDown(PointF location, MouseButtons button, int clicks)
    {
        Point p = ToPoint(location);
        _platform.SetCursorPosition(new Point(_bounds.X + p.X, _bounds.Y + p.Y));
        if (CanActivate)
        {
            _platform.Activate(this);
        }

        if (button == MouseButtons.Left && CanMoveResize && !Captured)
        {
            PlatformHitTest hit = Sink.HitTest(p);
            if (hit == PlatformHitTest.Transparent)
            {
                return;
            }

            if (hit == PlatformHitTest.Caption)
            {
                // The form sees the press (a double click maximizes or restores it); the window moves with the pointer.
                BeginDrag(hit, location);
                Sink.OnMouseDown(p, button, clicks);
                return;
            }

            if (IsBorder(hit) && _options.Resizable && _state == FormWindowState.Normal)
            {
                BeginDrag(hit, location);
                return;
            }
        }

        Sink.OnMouseDown(p, button, clicks);
    }

    private void BeginDrag(PlatformHitTest hit, PointF location)
    {
        _drag = hit;
        _dragStart = new PointF(_bounds.X + location.X, _bounds.Y + location.Y);
        _dragBounds = _bounds;
        _dragMoved = false;
    }

    private static bool IsBorder(PlatformHitTest hit) => hit is PlatformHitTest.Left or PlatformHitTest.Right or PlatformHitTest.Top or PlatformHitTest.Bottom
        or PlatformHitTest.TopLeft or PlatformHitTest.TopRight or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight;

    internal void OnPointerMove(PointF location)
    {
        Point p = ToPoint(location);
        _platform.SetCursorPosition(new Point(_bounds.X + p.X, _bounds.Y + p.Y));
        if (_drag != PlatformHitTest.Client)
        {
            DragTo(new PointF(_bounds.X + location.X, _bounds.Y + location.Y));
            return;
        }

        if (CanMoveResize && _options.Resizable && _state == FormWindowState.Normal && _platform.GetMouseButtons() == MouseButtons.None && !Captured)
        {
            PlatformHitTest hit = Sink.HitTest(p);
            ShowCursor(hit switch
            {
                PlatformHitTest.Left or PlatformHitTest.Right => "ew-resize",
                PlatformHitTest.Top or PlatformHitTest.Bottom => "ns-resize",
                PlatformHitTest.TopLeft or PlatformHitTest.BottomRight => "nwse-resize",
                PlatformHitTest.TopRight or PlatformHitTest.BottomLeft => "nesw-resize",
                _ => _cursor,
            });
        }

        Sink.OnMouseMove(p);
    }

    private void DragTo(PointF screen)
    {
        float dx = screen.X - _dragStart.X;
        float dy = screen.Y - _dragStart.Y;
        if (!_dragMoved && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold)
        {
            return;
        }

        if (_drag == PlatformHitTest.Caption && _state != FormWindowState.Normal)
        {
            return;
        }

        _dragMoved = true;
        int x = (int)Math.Round(dx);
        int y = (int)Math.Round(dy);
        Rectangle r = _dragBounds;
        if (_drag == PlatformHitTest.Caption)
        {
            // Keep a part of the caption reachable inside the page.
            Size viewport = _platform.Viewport;
            int left = Math.Clamp(r.X + x, 48 - r.Width, Math.Max(0, viewport.Width - 48));
            int top = Math.Clamp(r.Y + y, 0, Math.Max(0, viewport.Height - 24));
            Bounds = new Rectangle(left, top, r.Width, r.Height);
        }
        else
        {
            int left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
            if (_drag is PlatformHitTest.Left or PlatformHitTest.TopLeft or PlatformHitTest.BottomLeft)
            {
                left = Math.Min(left + x, right - MinWidth);
            }

            if (_drag is PlatformHitTest.Right or PlatformHitTest.TopRight or PlatformHitTest.BottomRight)
            {
                right = Math.Max(right + x, left + MinWidth);
            }

            if (_drag is PlatformHitTest.Top or PlatformHitTest.TopLeft or PlatformHitTest.TopRight)
            {
                top = Math.Min(top + y, bottom - MinHeight);
            }

            if (_drag is PlatformHitTest.Bottom or PlatformHitTest.BottomLeft or PlatformHitTest.BottomRight)
            {
                bottom = Math.Max(bottom + y, top + MinHeight);
            }

            Rectangle resized = Rectangle.FromLTRB(left, top, right, bottom);
            if (MaximumSize.Width > 0 && resized.Width > MaximumSize.Width)
            {
                resized.Width = MaximumSize.Width;
            }

            if (MaximumSize.Height > 0 && resized.Height > MaximumSize.Height)
            {
                resized.Height = MaximumSize.Height;
            }

            Bounds = resized;
        }

        Sink.OnBoundsChanged(_bounds);
    }

    private int MinWidth => Math.Max(MinimumSize.Width, 40);

    private int MinHeight => Math.Max(MinimumSize.Height, 24);

    internal void OnPointerUp(PointF location, MouseButtons button)
    {
        Point p = ToPoint(location);
        if (_drag != PlatformHitTest.Client)
        {
            PlatformHitTest drag = _drag;
            _drag = PlatformHitTest.Client;
            if (drag == PlatformHitTest.Caption)
            {
                Sink.OnMouseUp(p, button);
            }

            return;
        }

        Sink.OnMouseUp(p, button);
    }

    internal void OnWheel(PointF location, double deltaX, double deltaY)
    {
        Point p = ToPoint(location);
        int dx = (int)Math.Round(deltaX);
        int dy = (int)Math.Round(deltaY);
        if (dx != 0 || dy != 0)
        {
            // The scrolled control gets the pre-painted scroll margin (NTScrollLayer) as under a finger: a touchpad sends
            // many small pixel deltas, and a mouse notch uncovers 100 pixels that are then copied instead of painted.
            // Scroll chaining, as in a web page: a control scrolled to its end passes the wheel to the nearest parent
            // that can still scroll that way (NTTopLevelWindow.ChainedMouseWheel; the desktop backends keep the
            // Windows Forms behaviour).
            using NTScrollLayer.TouchPanScope scope = NTScrollLayer.BeginWheel();
            if (TopLevel is { } top)
            {
                top.ChainedMouseWheel(p, dx, dy);
            }
            else
            {
                Sink.OnMouseWheel(p, dx, dy);
            }
        }
    }

    internal void OnFilesDropped(PointF location, string[] files)
    {
        Point p = ToPoint(location);
        if (Sink is IPlatformDropTarget target)
        {
            PlatformDataContent content = new() { Files = files };
            DragDropEffects effect = target.OnDragOver(p, content, 0, DragDropEffects.Copy);
            if (effect == DragDropEffects.None)
            {
                target.OnDragLeave();
                return;
            }

            target.OnDragDrop(p, content, 0, DragDropEffects.Copy);
            return;
        }

        Sink.OnFilesDropped(p, files);
    }

    internal void OnViewportChanged()
    {
        if (_surface)
        {
            _bounds = new Rectangle(Point.Empty, _platform.Viewport);
            UpdateBounds();
            Sink.OnBoundsChanged(_bounds);
        }
        else if (_state == FormWindowState.Maximized)
        {
            Bounds = MaximizedBounds;
            Sink.OnBoundsChanged(_bounds);
        }
    }

    internal void OnScaleChanged(float scale)
    {
        _scale = scale;
        UpdateBounds();
        Sink.OnScaleChanged(scale);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _visible = false;
        if (_surface)
        {
            _surface = false;
            BrowserInterop.SetFavicon(string.Empty);
        }

        _platform.Remove(this);
        BrowserInterop.DestroyWindow(Id);
    }
}
