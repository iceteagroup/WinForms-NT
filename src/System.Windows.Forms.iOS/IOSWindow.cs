// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CoreAnimation;
using CoreGraphics;
using SdmBitmap = System.Drawing.Bitmap;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  A top-level surface: a <see cref="CALayer"/> of the view whose contents are the back buffer (at device
///  resolution). Normal and owned windows cover the working area (the safe area above the keyboard); popups and
///  tooltips keep the bounds they ask for.
/// </summary>
internal sealed unsafe class IOSWindow : IPlatformWindow
{
    private static readonly CGColorSpace s_colorSpace = CGColorSpace.CreateSrgb();

    private readonly IOSPlatform _platform;
    private readonly Stack<nint> _free = new();
    private readonly object _poolLock = new();
    private Rectangle _bounds;
    private double _opacity = 1;
    private byte* _shadow;                  // the last presented surface, 32-bit BGRA (Format32bppArgb)
    private Size _shadowSize;
    private int _shadowBytes;
    private bool _contentsChanged;
    private bool _disposed;
    private string _title;

    /// <summary>The bounds WinForms-NT last asked for or was told about (full-screen windows may differ from them).</summary>
    private Rectangle _requested;

    internal IOSWindow(IOSPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        _platform = platform;
        Kind = options.Kind;
        Sink = sink;
        _title = options.Title;
        TopMost = options.TopMost;
        MinimumSize = options.MinimumSize;
        MaximumSize = options.MaximumSize;
        _requested = options.Bounds;
        _bounds = IsFullScreen ? platform.WorkingArea : options.Bounds;
        Layer = new CALayer
        {
            ContentsGravity = CALayer.GravityTopLeft,
            MagnificationFilter = CALayer.FilterNearest,
            Hidden = true,
            AnchorPoint = CGPoint.Empty,
        };
    }

    internal PlatformWindowKind Kind { get; }

    internal IPlatformWindowSink Sink { get; }

    /// <summary>The UIAccessibility bridge of the window (see <see cref="IOSAccessibility"/>).</summary>
    internal IOSAccessibility AccessibilityBridge => _accessibility ??= new IOSAccessibility(this, _platform);

    private IOSAccessibility? _accessibility;

    /// <inheritdoc/>
    public IPlatformAccessibility? Accessibility => AccessibilityBridge;

    /// <summary>The layer that shows the window.</summary>
    internal CALayer Layer { get; }

    /// <summary>The WinForms-NT window behind the sink (touch services, text editing state).</summary>
    internal NTTopLevelWindow? TopLevel => Sink as NTTopLevelWindow;

    internal bool IsFullScreen => Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned;

    internal bool MouseCaptured { get; private set; }

    /// <summary>Whether a control that edits text has the focus (<see cref="SetTextEditing"/>).</summary>
    internal bool TextEditing { get; private set; }

    /// <summary>The caret of the edited control, in window coordinates.</summary>
    internal Rectangle TextEditingCaret { get; private set; }

    /// <summary>The scale of the last presented surface.</summary>
    internal float LastScale { get; private set; }

    /// <summary>Normal and owned windows always cover the working area; popups keep the bounds they ask for.</summary>
    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (IsFullScreen)
            {
                _requested = value;
                if (value != _platform.WorkingArea)
                {
                    // Refuse the move/resize, like a window manager would: tell WinForms-NT the real bounds.
                    _platform.Post(FitScreen);
                }

                return;
            }

            _bounds = value;
            _platform.ScheduleFlush();
        }
    }

    /// <summary>The screen scale: WinForms-NT renders the back buffer at device resolution.</summary>
    public float Scale => _platform.Scale;

    public string Title
    {
        get => _title;
        set => _title = value;
    }

    public bool Visible { get; private set; }

    public FormWindowState WindowState { get; set; }

    public bool TopMost { get; set; }

    /// <summary>The alpha of the layer (applied on the main thread by the next flush).</summary>
    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0, 1);
            _platform.ScheduleFlush();
        }
    }

    public Size MinimumSize { get; set; }

    public Size MaximumSize { get; set; }

    internal void FitScreen()
    {
        if (!IsFullScreen)
        {
            return;
        }

        Rectangle area = _platform.WorkingArea;
        _bounds = area;
        if (_requested != area)
        {
            _requested = area;
            Sink.OnBoundsChanged(area);
        }
    }

    public void Show(bool activate)
    {
        Visible = true;
        _platform.BringToFront(this);
        if (IsFullScreen)
        {
            _platform.Post(FitScreen);
        }

        if (activate)
        {
            Activate();
        }

        _platform.OnWindowsChanged();
    }

    public void Hide()
    {
        Visible = false;
        _platform.OnWindowsChanged();
    }

    public void Activate()
    {
        if (Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip)
        {
            return;
        }

        _platform.Post(() => Sink.OnActivated(true));
    }

    /// <summary>
    ///  Copies the dirty pixels into the shadow buffer (the size of the surface); the layer gets a new image of it when
    ///  the platform flushes (once per turn of the message loop).
    /// </summary>
    public void Present(SdmBitmap surface, Rectangle dirty)
    {
        int width = surface.Width;
        int height = surface.Height;
        LastScale = _platform.Scale;
        if (_shadowSize.Width != width || _shadowSize.Height != height || _shadow is null)
        {
            if (_shadow is not null)
            {
                NativeMemory.Free(_shadow);
            }

            _shadowBytes = checked(width * height * 4);
            _shadow = (byte*)NativeMemory.AllocZeroed((nuint)_shadowBytes);
            _shadowSize = new Size(width, height);
            dirty = new Rectangle(0, 0, width, height);
            ClearPool();
        }

        dirty.Intersect(new Rectangle(0, 0, width, height));
        if (dirty.IsEmpty)
        {
            return;
        }

        BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = dirty.Width * 4;
            for (int y = 0; y < dirty.Height; y++)
            {
                byte* source = (byte*)data.Scan0 + (y * data.Stride);
                byte* target = _shadow + ((((dirty.Y + y) * width) + dirty.X) * 4);
                Buffer.MemoryCopy(source, target, rowBytes, rowBytes);
            }
        }
        finally
        {
            surface.UnlockBits(data);
        }

        _contentsChanged = true;
        _platform.ScheduleFlush();
    }

    /// <summary>
    ///  The surface is gone (the view was recreated): WinForms-NT presents the whole surface again.
    /// </summary>
    internal void OnSurfaceLost() => Sink.OnExposed();

    /// <summary>Main thread, in a transaction: the layer's frame (points) and, when presented, its new image.</summary>
    internal void UpdateLayer()
    {
        Rectangle bounds = _bounds;
        float scale = LastScale > 0 ? LastScale : _platform.Scale;
        Layer.ContentsScale = scale;
        Layer.Frame = new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        Layer.Opacity = (float)_opacity;
        if (!_contentsChanged || _shadow is null || _disposed)
        {
            return;
        }

        _contentsChanged = false;

        // Core Animation keeps the image until it has drawn it: each image owns a copy of the shadow buffer, recycled
        // when the image is released.
        nint block = Rent();
        Buffer.MemoryCopy(_shadow, (void*)block, _shadowBytes, _shadowBytes);
        int bytes = _shadowBytes;
        using CGDataProvider provider = new(block, bytes, released => Return(released, bytes));
        using CGImage image = new(_shadowSize.Width, _shadowSize.Height, 8, 32, _shadowSize.Width * 4, s_colorSpace,
            CGBitmapFlags.ByteOrder32Little | (CGBitmapFlags)CGImageAlphaInfo.First, provider, null, false, CGColorRenderingIntent.Default);
        Layer.Contents = image;
    }

    private nint Rent()
    {
        lock (_poolLock)
        {
            if (_free.Count > 0)
            {
                return _free.Pop();
            }
        }

        return (nint)NativeMemory.Alloc((nuint)_shadowBytes);
    }

    /// <summary>An image was released (any thread): its buffer goes back to the pool, unless the size changed.</summary>
    private void Return(nint block, int bytes)
    {
        lock (_poolLock)
        {
            if (!_disposed && _free.Count < 3 && bytes == _poolBytes)
            {
                _free.Push(block);
                return;
            }
        }

        NativeMemory.Free((void*)block);
    }

    private int _poolBytes;

    /// <summary>Frees the spare frame buffers (also on a low-memory warning).</summary>
    internal void ClearPool()
    {
        lock (_poolLock)
        {
            while (_free.Count > 0)
            {
                NativeMemory.Free((void*)_free.Pop());
            }

            _poolBytes = _shadowBytes;
        }
    }

    /// <summary>Commits the marked text of the keyboard (ImmNotifyIME CPS_COMPLETE).</summary>
    public void CompleteComposition()
        => IOSPlatform.RunOnMainThread(() =>
        {
            if (_platform.TextInputWindow == this)
            {
                _platform.TextInput.CompleteComposition();
            }
        });

    public void SetIcon(SdmBitmap? icon)
    {
    }

    /// <summary>Touch screens have no pointer.</summary>
    public void SetCursor(PlatformCursorShape shape, SdmBitmap? custom = null, Point hotSpot = default)
    {
    }

    public void SetMouseCapture(bool capture) => MouseCaptured = capture;

    public void StartTextInput(Rectangle caret)
    {
    }

    public void StopTextInput()
    {
    }

    /// <summary>The keyboard options of the focused text editor.</summary>
    public void SetTextInputOptions(PlatformTextInputOptions options) => _platform.SetTextInputOptions(options);

    /// <summary>A text editor got or lost the focus: the platform shows or hides the keyboard.</summary>
    public void SetTextEditing(bool editing, Rectangle caret)
    {
        TextEditing = editing;
        TextEditingCaret = caret;
        _platform.UpdateTextInput();
    }

    public void Dispose()
    {
        Visible = false;
        lock (_poolLock)
        {
            _disposed = true;
        }

        ClearPool();
        if (_shadow is not null)
        {
            NativeMemory.Free(_shadow);
            _shadow = null;
        }

        Layer.RemoveFromSuperLayer();
        _platform.Remove(this);
    }
}
