// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace System.Windows.Forms.Platform.Remote;

/// <summary>
///  A top-level surface: a canvas positioned in the desktop element. Its bounds are CSS pixels of the page (logical
///  units); the canvas has the size of the back buffer (logical size times devicePixelRatio). The managed caption and
///  borders move and resize it (<see cref="IPlatformWindowSink.HitTest"/>), as the window manager does on a desktop.
/// </summary>
internal sealed unsafe class RemoteWindow : IPlatformWindow, INTTouchWindow, IPlatformTextMirror
{
    private const int DragThreshold = 4;

    private readonly RemotePlatform _platform;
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

    // The RGBA copy of the back buffer that the frames are made from.
    private Size _presentedSize;

    // An interactive move (caption) or resize (border) in progress.
    private PlatformHitTest _drag = PlatformHitTest.Client;
    private PointF _dragStart;
    private Rectangle _dragBounds;
    private bool _dragMoved;

    internal RemoteWindow(RemotePlatform platform, int id, PlatformWindowOptions options, IPlatformWindowSink sink)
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
        RemoteInterop.CreateWindow(id, (int)options.Kind, options.Transparent);
        _bounds = options.Bounds;
        UpdateBounds();
    }

    internal int Id { get; }

    internal IPlatformWindowSink Sink { get; }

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
    ///  The window is the page (the main form, docs/REMOTE.md): it covers the viewport exactly and follows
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
            RemoteInterop.SetPage(Id, value);
            if (value)
            {
                _bounds = new Rectangle(Point.Empty, _platform.Viewport);
                UpdateBounds();
                if (_visible)
                {
                    RemoteInterop.SetVisible(Id, true);
                }

                RemoteInterop.SetTitle(_title);
                if (_iconUrl is not null)
                {
                    RemoteInterop.SetFavicon(_iconUrl);
                }
            }
            else
            {
                RemoteInterop.SetFavicon(string.Empty);
                if (_state == FormWindowState.Minimized)
                {
                    RemoteInterop.SetVisible(Id, false);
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
        RemoteInterop.SetBounds(Id, _bounds.X, _bounds.Y, Math.Max(1, _bounds.Width), Math.Max(1, _bounds.Height), surface.Width, surface.Height);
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
                RemoteInterop.SetTitle(_title);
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
                    RemoteInterop.SetVisible(Id, _visible);
                    break;
                case FormWindowState.Minimized:
                    // No task bar: a minimized form is hidden until the program restores it.
                    if (previous == FormWindowState.Normal)
                    {
                        _restoreBounds = _bounds;
                    }

                    RemoteInterop.SetVisible(Id, false);
                    _platform.OnHidden(this);
                    break;
                default:
                    RemoteInterop.SetVisible(Id, _visible);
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
            RemoteInterop.SetOpacity(Id, _opacity);
        }
    }

    public Size MinimumSize { get; set; }

    public Size MaximumSize { get; set; }

    public void Show(bool activate)
    {
        _visible = true;
        if (_state != FormWindowState.Minimized)
        {
            RemoteInterop.SetVisible(Id, true);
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
        RemoteInterop.SetVisible(Id, false);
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
        // The encoder takes whole tiles, converted from the surface as they are copied (RemoteFrames): no other copy of
        // the window is kept here.
        int width = surface.Width;
        int height = surface.Height;
        if (_presentedSize != surface.Size)
        {
            _presentedSize = surface.Size;
            dirty = new Rectangle(0, 0, width, height);
        }

        dirty = RemoteFrames.Tiles(dirty, width, height);
        if (dirty.IsEmpty)
        {
            return;
        }

        double start = RemotePlatform.StatsEnabled ? RemotePlatform.StatsNow : 0;
        BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            // With the scroll regions and the input applied as of these pixels, taken together (local scrolling).
            RemoteInterop.Present(Id, width, height, dirty, data.Scan0, data.Stride, ScrollRegions(), _platform.AppliedInput);
        }
        finally
        {
            surface.UnlockBits(data);
        }

        if (RemotePlatform.StatsEnabled)
        {
            RemotePlatform.Stats(FormattableString.Invariant($"present {Id} {dirty.X},{dirty.Y} {dirty.Width}x{dirty.Height} copy={RemotePlatform.StatsNow - start:F1}ms"));
        }

        if (RemotePlatform.TraceEnabled)
        {
            RemotePlatform.Trace($"Present {Id} {width}x{height} dirty {dirty}");
        }

        UpdateTextAreas();
    }

    // The text areas the page was told about last.
    private int[] _textAreas = [];

    /// <summary>
    ///  Tells the page where a tap opens the on-screen keyboard (the visible controls that take text, as
    ///  <see cref="NTTopLevelWindow.AcceptsTextEditingAt"/> says), when that changed: the page opens it when the finger
    ///  lifts, inside the user's gesture as Safari requires, without waiting for the server's answer to the touch, which a
    ///  quick tap on a far link outlasts (docs/REMOTE.md, "Input").
    /// </summary>
    private void UpdateTextAreas()
    {
        List<int> rects = [];
        if (TopLevel is { Root: { Visible: true } root } top && !top.ModalBlocked)
        {
            Walk(root);
        }

        if (!rects.SequenceEqual(_textAreas))
        {
            _textAreas = [.. rects];
            RemoteInterop.SetTextAreas(Id, _textAreas);
        }

        void Walk(Control parent)
        {
            if (parent.ChildControls is not { } children)
            {
                return;
            }

            for (int i = 0; i < children.Count; i++)
            {
                Control child = children[i];
                if (!child.Visible || child.IsDisposed)
                {
                    continue;
                }

                if (child.NTAcceptsTextEditing)
                {
                    Rectangle bounds = child.NTVisibleBoundsOnSurface;
                    if (bounds.Width > 0 && bounds.Height > 0)
                    {
                        rects.AddRange([bounds.X, bounds.Y, bounds.Width, bounds.Height]);
                    }

                    continue;
                }

                Walk(child);
            }
        }
    }

    // The id of each panel, control or part of one in the scroll regions (stable while it lives).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> s_regionIds = new();
    private static int s_nextRegionId;

    /// <summary>
    ///  What the client may scroll ahead of the server in this window (docs/REMOTE.md, "Local scrolling"): the visible
    ///  ScrollableControls that scroll on an axis and handle the wheel as ScrollableControl does (one wheel unit, one
    ///  pixel), and the lists, trees and grids that say how they scroll (Control.NTScrollArea), with the parts of each
    ///  where a control in it takes the wheel itself. Outer before inner.
    /// </summary>
    private RemoteFrames.ScrollRegion[] ScrollRegions()
    {
        if (TopLevel is not { } top || top.Root is not { Visible: true } root)
        {
            return [];
        }

        float scale = top.SurfaceScale;
        List<(RemoteFrames.ScrollRegion Region, List<Rectangle> Opaque)> regions = [];
        Visit(root, null);

        if (root is Form { NTHandlesEdgeSwipe: true })
        {
            // A form with an EdgeSwipe handler: a finger from the left or right edge is the server's (an edge swipe).
            int edge = NTTouchInput.EdgeWidth;
            Size size = root.Size;
            foreach ((RemoteFrames.ScrollRegion _, List<Rectangle> opaque) in regions)
            {
                opaque.Add(NTTopLevelWindow.ToDeviceRectangle(new Rectangle(0, 0, edge, size.Height), scale));
                opaque.Add(NTTopLevelWindow.ToDeviceRectangle(new Rectangle(size.Width - edge, 0, edge, size.Height), scale));
            }
        }

        return [.. regions.Select(r => r.Region with { Opaque = [.. r.Region.Opaque, .. r.Opaque] })];

        // Where the page must wait for the server rather than scroll ahead: a control that takes the wheel, takes pans
        // itself (a Pan handler: docs/TOUCH-GESTURES.md, "Targets"), takes raw touches (TouchDown...), or refreshes when pulled.
        static bool TakesMovement(Control c)
            => c.NTMayTakeWheel || c.NTHandlesGesture(NTGesture.Pan) || c.NTHandlesGesture(NTGesture.Touch) || c.NTPullToRefresh;

        // opaque: the parts of the region around the control where the page predicts nothing.
        void Visit(Control control, List<Rectangle>? opaque)
        {
            if (Panel(control) is { } panel)
            {
                opaque = Add([panel]);
            }
            else if (Areas(control) is [{ } list, ..] areas)
            {
                // What does not scroll with the list (its scroll bars) is the server's.
                Rectangle bounds = Device(control.NTVisibleBoundsOnSurface);
                Rectangle inner = list.Bounds;
                AddOpaque(Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, inner.Top));
                AddOpaque(Rectangle.FromLTRB(bounds.Left, inner.Bottom, bounds.Right, bounds.Bottom));
                AddOpaque(Rectangle.FromLTRB(bounds.Left, inner.Top, inner.Left, inner.Bottom));
                AddOpaque(Rectangle.FromLTRB(inner.Right, inner.Top, bounds.Right, inner.Bottom));
                opaque = Add(areas);
            }
            else if (control != root && TakesMovement(control))
            {
                // The wheel stops at it: no prediction there (nor in what it contains).
                AddOpaque(Device(control.NTVisibleBoundsOnSurface));
                return;
            }

            if (control.ChildControls is { } children)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    if (children[i] is { Visible: true, IsDisposed: false } child)
                    {
                        Visit(child, opaque);
                    }
                }
            }

            void AddOpaque(Rectangle rect)
            {
                if (rect.Width > 0 && rect.Height > 0)
                {
                    opaque?.Add(rect);
                }
            }
        }

        // The regions of one control: what is opaque in it is so in all of them.
        List<Rectangle> Add(RemoteFrames.ScrollRegion[] parts)
        {
            List<Rectangle> opaque = [];
            regions.AddRange(parts.Select(p => (p, opaque)));
            return opaque;
        }

        Rectangle Device(Rectangle rect) => NTTopLevelWindow.ToDeviceRectangle(rect, scale);

        int Scaled(int value) => (int)Math.Round(value * scale);

        static int IdOf(object key) => (int)s_regionIds.GetValue(key, _ => Interlocked.Increment(ref s_nextRegionId));

        // NTTopLevelWindow.ScrollChain: a movement goes on to the parents at the end of a control.
        static RemoteFrames.RegionFlags Axes(bool horizontal, bool vertical)
            => RemoteFrames.RegionFlags.ChainsHorizontally | RemoteFrames.RegionFlags.ChainsVertically
                | (horizontal ? RemoteFrames.RegionFlags.Horizontal : 0) | (vertical ? RemoteFrames.RegionFlags.Vertical : 0);

        // The overlay scroll indicators drawn over a control's content.
        Rectangle[] Indicators(Control control, Rectangle client)
        {
            if (control.NTOverlayScrollBars is not { } bars)
            {
                return [];
            }

            List<Rectangle> found = [];
            foreach (NTScrollBar bar in bars)
            {
                if (bar.IsOverlayVisible)
                {
                    Rectangle thumb = bar.OverlayThumbBounds;
                    thumb.Offset(control.NTClientOriginOnSurface);
                    thumb = Device(Rectangle.Intersect(thumb, client));
                    if (thumb is { Width: > 0, Height: > 0 })
                    {
                        found.Add(thumb);
                    }
                }
            }

            return [.. found];
        }

        // The scroll bars whose thumb the page may drag, where all of their track shows.
        RemoteFrames.ScrollBarPart[] Bars(Control control, NTScrollBar[]? own = null)
        {
            List<RemoteFrames.ScrollBarPart> found = [];
            Rectangle visible = control.NTVisibleBoundsOnSurface;
            Point client = control.NTClientOriginOnSurface;
            foreach ((NTScrollBar bar, Point origin) in own?.Select(b => (b, client)) ?? control.NTDragBars)
            {
                if (bar.NTTryGetDragParts(out Rectangle track, out Rectangle thumb))
                {
                    track.Offset(origin);
                    thumb.Offset(origin);
                    if (visible.Contains(track))
                    {
                        found.Add(new(bar.Vertical, Device(track), Device(thumb)));
                    }
                }
            }

            return [.. found];
        }

        RemoteFrames.ScrollRegion? Panel(Control control)
        {
            if (control is not ScrollableControl { Enabled: true } panel || !(panel.NTShowsVScroll || panel.NTShowsHScroll)
                || TakesMovement(panel) || Device(panel.NTVisibleClientOnSurface) is not { IsEmpty: false } bounds)
            {
                return null;
            }

            (Point position, Size max) = panel.NTScrollState;
            Rectangle client = panel.NTVisibleClientOnSurface;
            return new(IdOf(panel), bounds, new Point(Scaled(position.X), Scaled(position.Y)), new Point(Scaled(max.Width), Scaled(max.Height)), Axes(panel.NTShowsHScroll, panel.NTShowsVScroll))
            {
                Wheel = panel.NTShowsVScroll ? 120 * scale : 0,
                WheelX = panel.NTShowsHScroll ? 120 * scale : 0,
                Fixed = Indicators(panel, client),
                Bars = Bars(panel),
            };
        }

        // The areas of a control that scrolls its own content, the one around the others first; none: not predicted.
        RemoteFrames.ScrollRegion[] Areas(Control control)
        {
            if (control is ScrollableControl || !control.Enabled || !control.NTHasLibraryWheel || control.NTHandlesGesture(NTGesture.Pan)
                || control.NTHandlesGesture(NTGesture.Touch) || control.NTPullToRefresh || control.BackgroundImage is not null)
            {
                return [];
            }

            return [.. control.NTScrollAreas.Select(a => Area(control, a)).OfType<RemoteFrames.ScrollRegion>()];
        }

        RemoteFrames.ScrollRegion? Area(Control control, NTScrollArea area)
        {
            Rectangle client = control.NTVisibleClientOnSurface;
            Point origin = control.NTClientOriginOnSurface;
            Rectangle OnSurface(Rectangle rect)
            {
                rect.Offset(origin);
                return Device(Rectangle.Intersect(rect, client));
            }

            IEnumerable<Rectangle> Shown(Rectangle[] rects) => rects.Select(OnSurface).Where(r => r is { Width: > 0, Height: > 0 });

            Rectangle bounds = OnSurface(area.Bounds);
            if (bounds is not { Width: > 0, Height: > 0 })
            {
                return null;
            }

            bool byRows = area.Line > 0;
            return new(
                IdOf(area.Key ?? control),
                bounds,
                new Point(Scaled(area.Position.X), byRows ? area.Position.Y : Scaled(area.Position.Y)),
                new Point(Scaled(area.Max.X), byRows ? area.Max.Y : Scaled(area.Max.Y)),
                Axes(area.Max.X > 0, area.Max.Y > 0) | (byRows ? RemoteFrames.RegionFlags.Lines : 0)
                    | (area.TurnsWheel ? RemoteFrames.RegionFlags.TurnsWheel : 0))
            {
                Wheel = area.Max.Y <= 0 ? 0 : byRows ? area.Wheel : area.Wheel * scale,
                WheelX = area.Max.X > 0 ? area.WheelX * scale : 0,
                WheelRule = !byRows ? RemoteFrames.WheelRule.Pixels
                    : area.KeepsWheelRest ? RemoteFrames.WheelRule.KeepsRest : RemoteFrames.WheelRule.AtLeastOneLine,
                Line = area.Line * scale,
                Before = [.. area.Before.Select(Scaled)],
                After = [.. area.After.Select(Scaled)],
                Fixed = [.. Indicators(control, client), .. Shown(area.Fixed)],
                Opaque = [.. Shown(area.Opaque)],
                Bars = Bars(control, area.Bars),
                Keys = area.Keys is not { } keys ? null : new RemoteFrames.ScrollKeys(
                    keys.Back, keys.Forward, byRows ? keys.Line : Scaled(keys.Line), byRows ? keys.Page : Scaled(keys.Page), (byte)keys.Ends),
                Parts = [.. area.Parts.Select(p => new RemoteFrames.ScrollPart(OnSurface(p.Bounds), p.Horizontal, p.Vertical)).Where(p => p.Bounds is { Width: > 0, Height: > 0 })],
            };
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
            RemoteInterop.SetFavicon(url);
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
            RemoteInterop.SetCursor(Id, css);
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
        RemoteInterop.SetTextInputOptions(mode, enter, capitalize, options.AutoCorrect && options.KeyboardType != SoftKeyboardType.Password);
    }

    /// <summary>The invisible text field over the focused text box (window coordinates), or none.</summary>
    public void SetTextMirror(PlatformTextMirror? mirror)
        => RemoteInterop.SetTextMirror(Id, PlatformTextMirror.ToValues(mirror), mirror?.Text ?? string.Empty, mirror?.FontFamily ?? string.Empty);

    private void UpdateTextInput(bool active, Rectangle caret)
        => RemoteInterop.SetTextInput(active, _editing, _bounds.X + caret.X, _bounds.Y + caret.Y, Math.Max(1, caret.Width), Math.Max(1, caret.Height), _platform.TouchUps);

    // -----------------------------------------------------------------------------------------------------------------
    // Input from the platform
    // -----------------------------------------------------------------------------------------------------------------

    private static Point ToPoint(PointF p) => new((int)Math.Floor(p.X), (int)Math.Floor(p.Y));

    private bool CanMoveResize => !_surface && _options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned;

    // A finger, as NTTouchInput turns it into the mouse (RemotePlatform.Touch.cs).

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
            double start = RemotePlatform.StatsEnabled ? RemotePlatform.StatsNow : 0;
            using (NTScrollLayer.BeginWheel())
            {
                if (TopLevel is { } top)
                {
                    top.ChainedMouseWheel(p, dx, dy);
                }
                else
                {
                    Sink.OnMouseWheel(p, dx, dy);
                }
            }

            if (RemotePlatform.StatsEnabled)
            {
                RemotePlatform.Stats(FormattableString.Invariant($"wheel {Id} dy={dy} handled={RemotePlatform.StatsNow - start:F1}ms"));
            }
        }
    }

    /// <summary>
    ///  Files or text dragged from the user's computer moved over the window (<see cref="RemotePlatform"/>'s drag
    ///  event): the control under the pointer gets DragEnter or DragOver and its answer is the browser's drop cursor.
    ///  <paramref name="content"/> only announces the formats (<see cref="PlatformDataContent.IsPending"/>): a page
    ///  cannot read what is dragged before the drop.
    /// </summary>
    internal DragDropEffects OnDragOver(PointF location, PlatformDataContent content, int keyState, DragDropEffects allowed)
    {
        if (Sink is IPlatformDropTarget target)
        {
            return target.OnDragOver(ToPoint(location), content, keyState, allowed);
        }

        // A sink without drop targets takes files only, at the drop (IPlatformWindowSink.OnFilesDropped).
        return content.Files is not null ? DragDropEffects.Copy & allowed : DragDropEffects.None;
    }

    /// <summary>The drag left the window, or the page, or was dropped elsewhere.</summary>
    internal void OnDragLeave()
    {
        if (Sink is IPlatformDropTarget target)
        {
            target.OnDragLeave();
        }
    }

    /// <summary>
    ///  Files (uploaded into the session's folder: <paramref name="files"/> are their paths on the server) or text were
    ///  dropped on the window: the control under the pointer gets DragOver, then DragDrop if it accepts them.
    /// </summary>
    internal void OnDrop(PointF location, string[] files, string? text, int keyState, DragDropEffects allowed)
    {
        Point p = ToPoint(location);
        if (Sink is IPlatformDropTarget target)
        {
            PlatformDataContent content = new() { Files = files.Length > 0 ? files : null, Text = text };
            target.OnDragDrop(p, content, keyState, allowed);
            return;
        }

        if (files.Length > 0)
        {
            Sink.OnFilesDropped(p, files);
        }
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
            RemoteInterop.SetFavicon(string.Empty);
        }

        _platform.Remove(this);
        RemoteInterop.DestroyWindow(Id);
    }
}
