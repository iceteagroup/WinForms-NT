// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  A borderless <c>NSWindow</c> (WinForms-NT draws the caption and the borders) whose content view
///  (<c>WinFormsNTView</c>) shows the surface as the contents of its layer and receives the input. Bounds are AppKit
///  points in WinForms-NT screen coordinates (origin at the top-left of the primary screen); the surface is
///  <see cref="Scale"/> (the backing scale factor) times larger.
/// </summary>
internal sealed unsafe class MacWindow : IPlatformWindow, IPlatformSystemFileDialogs, IPlatformSystemMessageBox
{
    // NSWindowStyleMask
    private const ulong StyleBorderless = 0;
    private const ulong StyleMiniaturizable = 1 << 2;
    private const ulong StyleResizable = 1 << 3;

    // NSWindowLevel
    private const nint NormalLevel = 0;
    private const nint FloatingLevel = 3;
    private const nint PopUpMenuLevel = 101;

    // NSEvent types and masks of the resize loop.
    private const ulong LeftMouseUpEvent = 2;
    private const ulong LeftMouseUpMask = 1 << 2;
    private const ulong LeftMouseDraggedMask = 1 << 6;

    private readonly MacPlatform _platform;
    private readonly PlatformWindowOptions _options;
    private nint _window;
    private nint _view;
    private nint _layer;
    private Rectangle _bounds;
    private Rectangle _restoreBounds;
    private string _title;
    private bool _visible;
    private bool _shownOnce;
    private FormWindowState _state;
    private FormWindowState _stateBeforeMinimize;
    private bool _topMost;
    private double _opacity = 1;
    private Size _minimumSize;
    private Size _maximumSize;
    private float _scale = 1f;
    private bool _settingFrame;

    // The surface pixels in the layout of the CoreGraphics images (B, G, R, A bytes).
    private byte* _pixels;
    private Size _pixelSize;
    private nint _image;

    // Shows the surface while the GPU holds its pixels (PresentFromGpu), over the image.
    private nint _metalLayer;
    private WindowPresenter? _presenter;
    private bool _onGpu;
    private bool _presentWhenVisible;
    private Timer? _imageTimer;

    // Input state.
    private nint _cursor;
    private bool _textInput;
    private Rectangle _caret;
    private string _marked = string.Empty;
    private bool _controlClick;
    private (double X, double Y) _wheelRemainder;
    private bool _inside;

    internal MacWindow(MacPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        _options = options;
        Sink = sink;
        _bounds = new Rectangle(options.Bounds.Location, new Size(Math.Max(1, options.Bounds.Width), Math.Max(1, options.Bounds.Height)));
        _restoreBounds = _bounds;
        _title = options.Title;
        _topMost = options.TopMost;
        _minimumSize = options.MinimumSize;
        _maximumSize = options.MaximumSize;

        ulong style = StyleBorderless | StyleMiniaturizable;
        if (options.Resizable && !IsPopup)
        {
            style |= StyleResizable;
        }

        CGRect frame = MacGeometry.ToCocoa(_bounds, MacPlatform.PrimaryHeight);
        _window = ((delegate* unmanaged<nint, nint, CGRect, ulong, ulong, byte, nint>)ObjC.MsgSend)(
            ObjC.Send(MacClasses.WindowClass, "alloc"),
            ObjC.Sel("initWithContentRect:styleMask:backing:defer:"),
            frame,
            style,
            2 /* NSBackingStoreBuffered */,
            0);
        if (_window == 0)
        {
            throw new InvalidOperationException("NSWindow could not be created.");
        }

        MacClasses.Windows[_window] = this;
        ObjC.SendBool(_window, "setReleasedWhenClosed:", false);
        ObjC.Send(_window, "setDelegate:", _window);
        ObjC.SendBool(_window, "setHasShadow:", !options.Transparent);
        if (options.Transparent)
        {
            ObjC.SendBool(_window, "setOpaque:", false);
            ObjC.Send(_window, "setBackgroundColor:", ObjC.Send(ObjC.Class("NSColor"), "clearColor"));
        }

        if (options.Kind == PlatformWindowKind.Tooltip)
        {
            ObjC.SendBool(_window, "setIgnoresMouseEvents:", true);
        }

        if (!options.ShowInTaskbar || IsPopup)
        {
            // Not in the Window menu or the window cycling (Command-`).
            ObjC.SendBool(_window, "setExcludedFromWindowsMenu:", true);
        }

        ApplyLevel();
        ObjC.Send(_window, "setTitle:", ObjC.NSString(_title));

        // The content view: layer-backed, the first responder. It is not flipped (a flipped view's layer would show the
        // image upside down): event locations are converted to a top-left origin (ToViewPoint).
        _view = ObjC.SendRect(ObjC.Send(MacClasses.ViewClass, "alloc"), "initWithFrame:", new CGRect(0, 0, frame.Width, frame.Height));
        MacClasses.Views[_view] = this;
        ObjC.SendBool(_view, "setWantsLayer:", true);
        ObjC.Send(_view, "setLayerContentsRedrawPolicy:", 0 /* NSViewLayerContentsRedrawNever */);
        ObjC.Send(_view, "setAutoresizingMask:", 18 /* NSViewWidthSizable | NSViewHeightSizable */);
        ObjC.Send(_window, "setContentView:", _view);
        ObjC.Release(_view);
        _layer = ObjC.Send(_view, "layer");
        if (_layer != 0)
        {
            ObjC.Send(_layer, "setContentsGravity:", ObjC.NSString("topLeft"));
            ObjC.SendBool(_layer, "setOpaque:", !options.Transparent);
        }

        // Mouse moves (hover) and exits whether or not the window is key, and the cursor.
        nint area = ((delegate* unmanaged<nint, nint, CGRect, ulong, nint, nint, nint>)ObjC.MsgSend)(
            ObjC.Send(ObjC.Class("NSTrackingArea"), "alloc"),
            ObjC.Sel("initWithRect:options:owner:userInfo:"),
            default,
            0x01 | 0x02 | 0x04 | 0x80 | 0x200, // entered/exited, moved, cursor update, active always, in visible rect
            _view,
            0);
        ObjC.Send(_view, "addTrackingArea:", area);
        ObjC.Release(area);

        // Drags from other applications: files, text, HTML, RTF and images.
        nint types = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
        foreach (string type in new[] { "public.file-url", "public.utf8-plain-text", "public.html", "public.rtf", "public.png", "public.tiff" })
        {
            ObjC.Send(types, "addObject:", ObjC.NSString(type));
        }

        ObjC.Send(_view, "registerForDraggedTypes:", types);
        ObjC.Send(_window, "makeFirstResponder:", _view);

        _scale = BackingScale();
        ApplySizeLimits();
    }

    internal IPlatformWindowSink Sink { get; }

    /// <summary>The NSAccessibility bridge of the window (see <see cref="MacAccessibility"/>).</summary>
    internal MacAccessibility AccessibilityBridge => _accessibility ??= new MacAccessibility(this);

    private MacAccessibility? _accessibility;

    /// <inheritdoc/>
    public IPlatformAccessibility? Accessibility => AccessibilityBridge;

    internal PlatformWindowKind Kind => _options.Kind;

    internal bool IsPopup => _options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip;

    internal bool IsDisposed => _window == 0;

    /// <summary>Popups and tooltips never take the keyboard focus (the owner keeps it, as with WS_EX_NOACTIVATE).</summary>
    internal bool CanBecomeKey => !IsPopup;

    public nint NativeHandle => _window;

    /// <summary>
    ///  The system file dialogs of this window's platform, owned by this window: also when the process's platform is
    ///  another one (a designer whose platform is headless shows its editor dialogs as windows of this backend).
    /// </summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => ((IPlatformSystemFileDialogs)_platform).ShowFileDialogAsync(this, request);

    /// <summary>The system message box of this window's platform.</summary>
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
        => ((IPlatformSystemMessageBox)_platform).ShowMessageBoxAsync(this, request);

    public float Scale => _scale;

    private float BackingScale()
    {
        double scale = _window == 0 ? 1 : ObjC.SendReturnDouble(_window, "backingScaleFactor");
        return scale > 0 && double.IsFinite(scale) ? (float)scale : 1f;
    }

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            value.Width = Math.Max(1, value.Width);
            value.Height = Math.Max(1, value.Height);
            if (_bounds == value || _window == 0)
            {
                return;
            }

            _bounds = value;
            if (_state == FormWindowState.Normal)
            {
                _restoreBounds = value;
            }

            SetFrame(MacGeometry.ToCocoa(value, MacPlatform.PrimaryHeight));
        }
    }

    private void SetFrame(CGRect frame)
    {
        _settingFrame = true;
        try
        {
            ObjC.SendRectBool(_window, "setFrame:display:", frame, true);
        }
        finally
        {
            _settingFrame = false;
        }
    }

    /// <summary>The frame of the window now, as WinForms-NT bounds.</summary>
    private Rectangle CurrentBounds() => MacGeometry.ToLogical(ObjC.SendReturnRect(_window, "frame"), MacPlatform.PrimaryHeight);

    /// <summary>The window moved or was resized by AppKit or the user: tells WinForms-NT.</summary>
    internal void OnFrameChanged()
    {
        if (_window == 0 || _settingFrame || _state == FormWindowState.Minimized)
        {
            return;
        }

        Rectangle bounds = CurrentBounds();
        if (IsPopup)
        {
            // Popups are placed and sized by the application only.
            if (bounds.Size != _bounds.Size)
            {
                SetFrame(MacGeometry.ToCocoa(_bounds, MacPlatform.PrimaryHeight));
            }

            return;
        }

        if (bounds != _bounds)
        {
            _bounds = bounds;
            if (_state == FormWindowState.Normal)
            {
                _restoreBounds = bounds;
            }

            Sink.OnBoundsChanged(bounds);
        }
    }

    /// <summary>The backing scale factor changed (moved to another display, display settings changed).</summary>
    internal void OnBackingChanged()
    {
        float scale = BackingScale();
        if (scale != _scale)
        {
            _scale = scale;
            Sink.OnScaleChanged(scale);
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            using AutoreleasePool pool = new();
            ObjC.Send(_window, "setTitle:", ObjC.NSString(_title));
        }
    }

    public bool Visible => _visible;

    public FormWindowState WindowState
    {
        get => _state;
        set
        {
            if (_state == value || _window == 0)
            {
                return;
            }

            FormWindowState previous = _state;
            _state = value;
            if (!_visible)
            {
                // Applied by Show.
                return;
            }

            ApplyState(previous, value);
        }
    }

    private void ApplyState(FormWindowState previous, FormWindowState state)
    {
        if (previous == FormWindowState.Minimized && state != FormWindowState.Minimized)
        {
            _stateBeforeMinimize = state;
            ObjC.Send(_window, "deminiaturize:", 0);
        }

        switch (state)
        {
            case FormWindowState.Minimized:
                _stateBeforeMinimize = previous;
                ObjC.Send(_window, "miniaturize:", 0);
                break;
            case FormWindowState.Maximized:
                if (previous == FormWindowState.Normal)
                {
                    _restoreBounds = _bounds;
                }

                SetFrameAndReport(ObjC.SendReturnRect(Screen(), "visibleFrame"));
                break;
            default:
                if (previous == FormWindowState.Maximized)
                {
                    SetFrameAndReport(MacGeometry.ToCocoa(_restoreBounds, MacPlatform.PrimaryHeight));
                }

                break;
        }
    }

    private nint Screen()
    {
        nint screen = ObjC.Send(_window, "screen");
        return screen != 0 ? screen : ObjC.Send(ObjC.Class("NSScreen"), "mainScreen");
    }

    private void SetFrameAndReport(CGRect frame)
    {
        SetFrame(frame);
        Rectangle bounds = CurrentBounds();
        if (bounds != _bounds)
        {
            _bounds = bounds;
            Sink.OnBoundsChanged(bounds);
        }
    }

    /// <summary>A double click on the caption: zoom or unzoom, as the user changed the state.</summary>
    private void ToggleMaximized()
    {
        FormWindowState state = _state == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        FormWindowState previous = _state;
        _state = state;
        ApplyState(previous, state);
        Sink.OnWindowStateChanged(state);
    }

    internal void OnMiniaturized()
    {
        if (_state != FormWindowState.Minimized)
        {
            _stateBeforeMinimize = _state;
            _state = FormWindowState.Minimized;
            Sink.OnWindowStateChanged(_state);
        }
    }

    internal void OnDeminiaturized()
    {
        if (_state == FormWindowState.Minimized)
        {
            _state = _stateBeforeMinimize;
            Sink.OnWindowStateChanged(_state);
            OnFrameChanged();
        }
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            _topMost = value;
            ApplyLevel();
        }
    }

    private void ApplyLevel()
        => ObjC.Send(_window, "setLevel:", IsPopup ? PopUpMenuLevel : _topMost ? FloatingLevel : NormalLevel);

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0, 1);
            ObjC.SendDouble(_window, "setAlphaValue:", _opacity);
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
        ObjC.SendSize(_window, "setContentMinSize:", new CGSize(Math.Max(1, _minimumSize.Width), Math.Max(1, _minimumSize.Height)));
        ObjC.SendSize(
            _window,
            "setContentMaxSize:",
            new CGSize(_maximumSize.Width > 0 ? _maximumSize.Width : float.MaxValue, _maximumSize.Height > 0 ? _maximumSize.Height : float.MaxValue));
    }

    public void Show(bool activate)
    {
        if (_window == 0)
        {
            return;
        }

        _visible = true;
        if (IsPopup)
        {
            ObjC.Send(_window, "orderFrontRegardless");
            return;
        }

        if (activate)
        {
            _platform.ActivateOnce();
            ObjC.Send(_window, "makeKeyAndOrderFront:", 0);
        }
        else
        {
            ObjC.Send(_window, "orderFront:", 0);
        }

        if (!_shownOnce)
        {
            _shownOnce = true;
            if (_state != FormWindowState.Normal)
            {
                ApplyState(FormWindowState.Normal, _state);
            }
        }
    }

    public void Hide()
    {
        _visible = false;
        if (_window != 0)
        {
            ObjC.Send(_window, "orderOut:", 0);
        }
    }

    public void Activate()
    {
        if (_window != 0 && CanBecomeKey)
        {
            ObjC.SendBool(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), "activateIgnoringOtherApps:", true);
            ObjC.Send(_window, "makeKeyAndOrderFront:", 0);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Presenting
    // -----------------------------------------------------------------------------------------------------------

    public void Present(Bitmap surface, Rectangle dirty)
    {
        if (_window == 0 || _layer == 0)
        {
            return;
        }

        if (PresentFromGpu(surface))
        {
            return;
        }

        Size size = surface.Size;
        if (_onGpu || _presentWhenVisible)
        {
            // The image is older than the last picture of the GPU.
            dirty = new Rectangle(Point.Empty, size);
            _presentWhenVisible = false;
        }

        int stride = size.Width * 4;
        if (_pixels is null || _pixelSize != size)
        {
            NativeMemory.Free(_pixels);
            _pixels = (byte*)NativeMemory.AllocZeroed((nuint)((long)stride * size.Height));
            _pixelSize = size;
            dirty = new Rectangle(Point.Empty, size);
        }

        dirty.Intersect(new Rectangle(Point.Empty, size));
        if (dirty.IsEmpty)
        {
            return;
        }

        bool transparent = _options.Transparent;
        BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < dirty.Height; y++)
            {
                MacPixels.CopyRow(
                    (uint*)((byte*)data.Scan0 + ((long)y * data.Stride)),
                    (uint*)(_pixels + ((long)(dirty.Y + y) * stride) + (dirty.X * 4)),
                    dirty.Width,
                    transparent);
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }

        using AutoreleasePool pool = new();
        nint image = MacNative.CreateImage(_pixels, size.Width, size.Height, stride, transparent);
        if (_image != 0)
        {
            MacNative.CGImageRelease(_image);
        }

        _image = image;
        ApplyContents(_onGpu);
    }

    /// <summary>
    ///  Lets System.Drawing.Managed show the surface when the GPU holds its pixels, without a copy to memory. Returns
    ///  <see langword="false"/> when the pixels are in memory, always without its GPU package.
    /// </summary>
    private bool PresentFromGpu(Bitmap surface)
    {
        if (!WindowPresenter.CanPresent(surface))
        {
            return false;
        }

        using AutoreleasePool pool = new();
        if (_presenter is null)
        {
            nint metalLayer = ObjC.Class("CAMetalLayer");
            if (metalLayer == 0)
            {
                return false;
            }

            _metalLayer = ObjC.Retain(ObjC.Send(metalLayer, "layer"));
            ObjC.Send(_metalLayer, "setContentsGravity:", ObjC.NSString("topLeft"));
            ObjC.Send(_metalLayer, "setAutoresizingMask:", 18 /* kCALayerWidthSizable | kCALayerHeightSizable */);
            ObjC.SendBool(_metalLayer, "setHidden:", true);

            // Below the layers of child views. In the window already now: the presenter finds out there whether it is visible.
            ObjC.Send(_layer, "insertSublayer:atIndex:", _metalLayer, 0);
            _presenter = WindowPresenter.ForMetalLayer(_metalLayer, opaque: !_options.Transparent);
        }

        nint transaction = ObjC.Class("CATransaction");
        ObjC.Send(transaction, "begin");
        ObjC.SendBool(transaction, "setDisableActions:", true);
        ObjC.SendRect(_metalLayer, "setFrame:", ObjC.SendReturnRect(_layer, "bounds"));
        ObjC.SendDouble(_metalLayer, "setContentsScale:", _scale);
        PresentResult result = _presenter.TryPresent(surface);
        if (result == PresentResult.Shown && !_onGpu)
        {
            // After the presenter, which sets the pixel format.
            ObjC.Send(_metalLayer, "setColorspace:", MacNative.SrgbColorSpace);
            ObjC.SendBool(_metalLayer, "setHidden:", false);
            _onGpu = true;
            if (_options.Transparent)
            {
                RemoveImageLater();
            }
        }

        ObjC.Send(transaction, "commit");
        if (result == PresentResult.PixelsLost)
        {
            // The GPU failed with the only copy of the pixels: the window is painted again, in memory.
            Sink.OnExposed();
            return true;
        }

        _presentWhenVisible = result == PresentResult.NotVisible;
        return result is PresentResult.Shown or PresentResult.NotVisible;
    }

    /// <summary>
    ///  Removes the image under the picture of the GPU, which would show through its transparent pixels: the rounded
    ///  corners. Not at once, because the picture reaches the screen a moment later and the window would flash.
    /// </summary>
    private void RemoveImageLater()
    {
        if (_imageTimer is null)
        {
            _imageTimer = new Timer { Interval = 100 };
            _imageTimer.Tick += (_, _) =>
            {
                _imageTimer.Stop();
                if (_onGpu && _layer != 0)
                {
                    nint transaction = ObjC.Class("CATransaction");
                    ObjC.Send(transaction, "begin");
                    ObjC.SendBool(transaction, "setDisableActions:", true);
                    ObjC.Send(_layer, "setContents:", 0);
                    ObjC.Send(transaction, "commit");
                }
            };
        }

        _imageTimer.Stop();
        _imageTimer.Start();
    }

    /// <summary>The window was covered or uncovered, or the screen locked or unlocked.</summary>
    internal void OnOcclusionChanged()
    {
        const nint Visible = 1 << 1;
        if (_presentWhenVisible && _window != 0 && (ObjC.Send(_window, "occlusionState") & Visible) != 0)
        {
            Sink.OnExposed();
        }
    }

    /// <summary>Puts the last image in the layer, without the implicit animation of the contents change.</summary>
    /// <param name="hideGpu">Whether the image replaces the picture of the GPU.</param>
    internal void ApplyContents(bool hideGpu = false)
    {
        if (_layer == 0 || _image == 0 || (_onGpu && !hideGpu && _options.Transparent))
        {
            return;
        }

        nint transaction = ObjC.Class("CATransaction");
        ObjC.Send(transaction, "begin");
        ObjC.SendBool(transaction, "setDisableActions:", true);
        ObjC.SendDouble(_layer, "setContentsScale:", _scale);
        ObjC.Send(_layer, "setContents:", _image);
        if (hideGpu)
        {
            ObjC.SendBool(_metalLayer, "setHidden:", true);
            _onGpu = false;
        }

        ObjC.Send(transaction, "commit");
    }

    // -----------------------------------------------------------------------------------------------------------
    // Icon, cursor, capture
    // -----------------------------------------------------------------------------------------------------------

    public void SetIcon(Bitmap? icon)
    {
        // The Dock shows the application's icon: the icon of the main window becomes it.
        if (_options.Kind != PlatformWindowKind.Normal || icon is null)
        {
            return;
        }

        using AutoreleasePool pool = new();
        nint image = MacNative.CreateNSImage(icon, new CGSize(icon.Width, icon.Height));
        ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), "setApplicationIconImage:", image);
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
    {
        _cursor = MacCursors.Get(shape, custom, hotSpot);
        if (_inside || shape == PlatformCursorShape.Hidden)
        {
            MacCursors.Apply(_cursor);
        }
    }

    internal void OnCursorUpdate() => MacCursors.Apply(_cursor == 0 ? MacCursors.Get(PlatformCursorShape.Default, null, default) : _cursor);

    /// <summary>AppKit sends the drags and the release to the window where a button went down: nothing to do.</summary>
    public void SetMouseCapture(bool capture)
    {
    }

    // -----------------------------------------------------------------------------------------------------------
    // Mouse
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>The location of a mouse event in the view (logical units, top-left origin).</summary>
    private Point LocationOf(nint ev) => ToViewPoint(ObjC.SendReturnPoint(ev, "locationInWindow"));

    /// <summary>A point in window coordinates (bottom-left origin) in logical units of the view (top-left origin).</summary>
    private Point ToViewPoint(CGPoint inWindow)
    {
        CGPoint inView = ObjC.SendPointObjectReturnPoint(_view, "convertPoint:fromView:", inWindow, 0);
        double height = ObjC.SendReturnRect(_view, "bounds").Height;
        return new Point((int)Math.Floor(inView.X), (int)Math.Floor(height - inView.Y));
    }

    internal void OnMouseDown(nint ev, MouseButtons button)
    {
        Point location = LocationOf(ev);
        ulong flags = (ulong)ObjC.Send(ev, "modifierFlags");
        int clicks = (int)ObjC.Send(ev, "clickCount");
        if (button == MouseButtons.Left)
        {
            // Control-click is the secondary click of one-button mice and trackpads.
            _controlClick = (flags & MacMapping.ControlFlag) != 0 && (flags & MacMapping.CommandFlag) == 0;
            if (_controlClick)
            {
                button = MouseButtons.Right;
            }
            else if (!IsPopup)
            {
                PlatformHitTest hit = Sink.HitTest(location);
                if (hit == PlatformHitTest.Caption)
                {
                    if (clicks == 2)
                    {
                        ToggleMaximized();
                    }
                    else
                    {
                        ObjC.Send(_window, "performWindowDragWithEvent:", ev);
                        OnFrameChanged();
                    }

                    return;
                }

                if (hit is >= PlatformHitTest.Left and <= PlatformHitTest.BottomRight && _options.Resizable && _state == FormWindowState.Normal)
                {
                    ResizeLoop(hit);
                    return;
                }
            }
        }

        Sink.OnMouseDown(location, button, Math.Max(1, clicks));
    }

    internal void OnMouseUp(nint ev, MouseButtons button)
    {
        if (button == MouseButtons.Left && _controlClick)
        {
            _controlClick = false;
            button = MouseButtons.Right;
        }

        Sink.OnMouseUp(LocationOf(ev), button);
    }

    internal void OnMouseMoved(nint ev)
    {
        _inside = true;
        Point location = LocationOf(ev);
        Sink.OnMouseMove(location);
        if (_window == 0)
        {
            return;
        }

        // The managed borders resize the window: show the resize cursors over them.
        if (!IsPopup && _options.Resizable && _state == FormWindowState.Normal && ObjC.Send(ObjC.Class("NSEvent"), "pressedMouseButtons") == 0)
        {
            PlatformCursorShape edge = Sink.HitTest(location) switch
            {
                PlatformHitTest.Left or PlatformHitTest.Right => PlatformCursorShape.SizeWE,
                PlatformHitTest.Top or PlatformHitTest.Bottom => PlatformCursorShape.SizeNS,
                PlatformHitTest.TopLeft or PlatformHitTest.BottomRight => PlatformCursorShape.SizeNWSE,
                PlatformHitTest.TopRight or PlatformHitTest.BottomLeft => PlatformCursorShape.SizeNESW,
                _ => PlatformCursorShape.Default,
            };

            if (edge != PlatformCursorShape.Default)
            {
                MacCursors.Apply(MacCursors.Get(edge, null, default));
            }
        }
    }

    internal void OnMouseEntered() => _inside = true;

    internal void OnMouseExited()
    {
        _inside = false;
        Sink.OnMouseLeave();
    }

    internal void OnScrollWheel(nint ev)
    {
        bool precise = ObjC.SendReturnBool(ev, "hasPreciseScrollingDeltas");
        double dx = ObjC.SendReturnDouble(ev, "scrollingDeltaX");
        double dy = ObjC.SendReturnDouble(ev, "scrollingDeltaY");
        (int x, int y) = MacGeometry.WheelDelta(dx, dy, precise, ref _wheelRemainder);
        if (x != 0 || y != 0)
        {
            Sink.OnMouseWheel(LocationOf(ev), x, y);
        }
    }

    /// <summary>Resizes the window through a managed border until the button is released.</summary>
    private void ResizeLoop(PlatformHitTest edge)
    {
        CGRect start = ObjC.SendReturnRect(_window, "frame");
        CGPoint origin = ObjC.SendReturnPoint(ObjC.Class("NSEvent"), "mouseLocation");
        nint mode = ObjC.NSString("NSEventTrackingRunLoopMode");
        nint distantFuture = ObjC.Send(ObjC.Class("NSDate"), "distantFuture");
        while (_window != 0)
        {
            nint ev = _platform.NextEvent(distantFuture, LeftMouseUpMask | LeftMouseDraggedMask, mode);
            if (ev == 0 || (ulong)ObjC.Send(ev, "type") == LeftMouseUpEvent)
            {
                break;
            }

            CGPoint now = ObjC.SendReturnPoint(ObjC.Class("NSEvent"), "mouseLocation");
            CGRect frame = MacGeometry.Resize(start, edge, now.X - origin.X, now.Y - origin.Y, _minimumSize, _maximumSize);
            ObjC.SendRectBool(_window, "setFrame:display:", frame, true);
            _platform.RethrowPending();
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Keyboard and text input (NSTextInputClient)
    // -----------------------------------------------------------------------------------------------------------

    internal void OnKeyDown(nint ev)
    {
        ushort keyCode = ObjC.SendReturnUInt16(ev, "keyCode");
        ulong flags = (ulong)ObjC.Send(ev, "modifierFlags");

        // While an input method composes, the keys are its own.
        if (_textInput && _marked.Length > 0)
        {
            InterpretKeyEvent(ev);
            return;
        }

        Keys key = MacMapping.MapKey(keyCode, ObjC.ToManagedString(ObjC.Send(ev, "charactersIgnoringModifiers")));
        if (key != Keys.None)
        {
            Sink.OnKeyDown(key | MacGeometry.Modifiers(flags), ObjC.SendReturnBool(ev, "isARepeat"));
        }

        // Then the text the key types, through the input methods (dead keys, Option characters, CJK input).
        // Command and Control shortcuts type nothing.
        if (_textInput && _window != 0 && (flags & (MacMapping.CommandFlag | MacMapping.ControlFlag)) == 0)
        {
            InterpretKeyEvent(ev);
        }
    }

    private void InterpretKeyEvent(nint ev)
        => ObjC.Send(_view, "interpretKeyEvents:", ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", ev));

    internal void OnKeyUp(nint ev)
    {
        Keys key = MacMapping.MapKey(ObjC.SendReturnUInt16(ev, "keyCode"), ObjC.ToManagedString(ObjC.Send(ev, "charactersIgnoringModifiers")));
        if (key != Keys.None)
        {
            Sink.OnKeyUp(key | MacGeometry.Modifiers((ulong)ObjC.Send(ev, "modifierFlags")));
        }
    }

    internal void OnFlagsChanged(nint ev)
    {
        ulong flags = (ulong)ObjC.Send(ev, "modifierFlags");
        (Keys key, bool down) = MacGeometry.ModifierKey(ObjC.SendReturnUInt16(ev, "keyCode"), flags);
        if (key == Keys.None)
        {
            return;
        }

        Keys modifiers = MacGeometry.Modifiers(flags);
        if (key == Keys.CapsLock)
        {
            // One event per press: a key press.
            Sink.OnKeyDown(key | modifiers, false);
            Sink.OnKeyUp(key | modifiers);
        }
        else if (down)
        {
            Sink.OnKeyDown(key | modifiers, false);
        }
        else
        {
            Sink.OnKeyUp(key | modifiers);
        }
    }

    public void StartTextInput(Rectangle caret)
    {
        _textInput = true;
        _caret = caret;
        if (_view != 0)
        {
            nint context = ObjC.Send(_view, "inputContext");
            if (context != 0)
            {
                ObjC.Send(context, "invalidateCharacterCoordinates");
            }
        }
    }

    public void StopTextInput()
    {
        _textInput = false;
        if (_marked.Length > 0)
        {
            _marked = string.Empty;
            nint context = _view == 0 ? 0 : ObjC.Send(_view, "inputContext");
            if (context != 0)
            {
                ObjC.Send(context, "discardMarkedText");
            }
        }
    }

    /// <summary>The text of an <c>NSString</c> or <c>NSAttributedString</c>.</summary>
    private static string TextOf(nint value)
    {
        if (value == 0)
        {
            return string.Empty;
        }

        if (ObjC.IsKindOf(value, "NSAttributedString"))
        {
            value = ObjC.Send(value, "string");
        }

        return ObjC.ToManagedString(value) ?? string.Empty;
    }

    internal void InsertText(nint value)
    {
        string text = TextOf(value);
        if (_marked.Length > 0)
        {
            _marked = string.Empty;
            Sink.OnTextComposition(string.Empty, 0, 0);
        }

        if (MacGeometry.IsInsertableText(text))
        {
            Sink.OnTextInput(text);
        }
    }

    internal void SetMarkedText(nint value, NSRange selected)
    {
        string text = TextOf(value);
        _marked = text;
        int cursor = (int)Math.Clamp(selected.Location, 0, text.Length);
        int length = (int)Math.Clamp(selected.Length, 0, text.Length - cursor);
        Sink.OnTextComposition(text, cursor, length);
    }

    /// <summary>The input method accepts the marked text as it is.</summary>
    internal void UnmarkText()
    {
        if (_marked.Length == 0)
        {
            return;
        }

        string text = _marked;
        _marked = string.Empty;
        Sink.OnTextComposition(string.Empty, 0, 0);
        Sink.OnTextInput(text);
    }

    /// <summary>
    ///  Commits the marked text (ImmNotifyIME CPS_COMPLETE): it is inserted as it is and the input method forgets its
    ///  composition.
    /// </summary>
    public void CompleteComposition()
    {
        if (_marked.Length == 0)
        {
            return;
        }

        UnmarkText();
        nint context = _view == 0 ? 0 : ObjC.Send(_view, "inputContext");
        if (context != 0)
        {
            ObjC.Send(context, "discardMarkedText");
        }
    }

    internal bool HasMarkedText => _marked.Length > 0;

    internal NSRange MarkedRange => _marked.Length > 0 ? new NSRange(0, _marked.Length) : new NSRange(NSRange.NotFound, 0);

    /// <summary>The caret in screen coordinates, where the input method shows its candidates.</summary>
    internal CGRect CaretOnScreen()
    {
        if (_window == 0)
        {
            return default;
        }

        CGRect frame = ObjC.SendReturnRect(_window, "frame");
        Rectangle caret = _caret.IsEmpty ? new Rectangle(0, 0, 1, 16) : _caret;
        return new CGRect(frame.X + caret.X, frame.Y + frame.Height - caret.Bottom, Math.Max(1, caret.Width), Math.Max(1, caret.Height));
    }

    // -----------------------------------------------------------------------------------------------------------
    // Drop target: drags from other applications (and from this one, see MacPlatform.DoDragDrop)
    // -----------------------------------------------------------------------------------------------------------

    private PlatformDataContent? _dragContent;

    internal nuint OnDraggingEntered(nint info)
    {
        _dragContent = MacClipboard.ReadContent(ObjC.Send(info, "draggingPasteboard"));
        return OnDraggingUpdated(info);
    }

    internal nuint OnDraggingUpdated(nint info)
    {
        PlatformDataContent content = _dragContent ??= MacClipboard.ReadContent(ObjC.Send(info, "draggingPasteboard"));
        nuint mask = (nuint)ObjC.Send(info, "draggingSourceOperationMask");
        DragDropEffects allowed = MacGeometry.ToEffects(mask);
        Point location = ToViewPoint(ObjC.SendReturnPoint(info, "draggingLocation"));
        DragDropEffects effect = Sink is IPlatformDropTarget target
            ? target.OnDragOver(location, content, DragKeyState(), allowed) & allowed
            : content.Files is { Count: > 0 } ? DragDropEffects.Copy & allowed : DragDropEffects.None;
        return MacGeometry.ToOperation(effect, mask);
    }

    internal void OnDraggingExited()
    {
        _dragContent = null;
        (Sink as IPlatformDropTarget)?.OnDragLeave();
    }

    internal bool PerformDrop(nint info)
    {
        PlatformDataContent content = _dragContent ?? MacClipboard.ReadContent(ObjC.Send(info, "draggingPasteboard"));
        _dragContent = null;
        nuint mask = (nuint)ObjC.Send(info, "draggingSourceOperationMask");
        DragDropEffects allowed = MacGeometry.ToEffects(mask);
        Point location = ToViewPoint(ObjC.SendReturnPoint(info, "draggingLocation"));
        if (Sink is IPlatformDropTarget target)
        {
            return (target.OnDragDrop(location, content, DragKeyState(), allowed) & allowed) != DragDropEffects.None;
        }

        if (content.Files is { Count: > 0 } files && (allowed & DragDropEffects.Copy) != 0)
        {
            Sink.OnFilesDropped(location, [.. files]);
            return true;
        }

        return false;
    }

    private static int DragKeyState()
        => MacGeometry.KeyState((nuint)ObjC.Send(ObjC.Class("NSEvent"), "pressedMouseButtons"), (ulong)ObjC.Send(ObjC.Class("NSEvent"), "modifierFlags"));

    /// <summary>The content view (drag sessions start from it).</summary>
    internal nint View => _view;

    /// <summary>A point of the view (top-left origin, logical units) in the view's own coordinates (bottom-left origin).</summary>
    internal CGPoint ToCocoaViewPoint(Point point)
        => new(point.X, ObjC.SendReturnRect(_view, "bounds").Height - point.Y);

    public void Dispose()
    {
        if (_window == 0)
        {
            return;
        }

        using AutoreleasePool pool = new();
        _imageTimer?.Dispose();
        _imageTimer = null;
        _presenter?.Dispose();
        _presenter = null;
        if (_metalLayer != 0)
        {
            ObjC.Send(_metalLayer, "removeFromSuperlayer");
            ObjC.Release(_metalLayer);
            _metalLayer = 0;
        }

        _platform.Remove(this);
        MacClasses.Windows.Remove(_window);
        MacClasses.Views.Remove(_view);
        ObjC.Send(_window, "setDelegate:", 0);
        ObjC.Send(_window, "orderOut:", 0);
        ObjC.Send(_window, "close");
        ObjC.Release(_window);
        _window = 0;
        _view = 0;
        _layer = 0;
        if (_image != 0)
        {
            MacNative.CGImageRelease(_image);
            _image = 0;
        }

        NativeMemory.Free(_pixels);
        _pixels = null;
        _visible = false;
    }
}
