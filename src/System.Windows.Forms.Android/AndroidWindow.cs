// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using APaint = Android.Graphics.Paint;
using SdmBitmap = System.Drawing.Bitmap;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  A top-level surface: an Android bitmap (at device resolution) that the view draws. Normal and owned windows cover
///  the working area (the screen above the soft keyboard); popups and tooltips keep the bounds they ask for.
/// </summary>
internal sealed class AndroidWindow : IPlatformWindow, IPlatformLayerComposition
{
    private readonly AndroidPlatform _platform;
    private readonly APaint _paint = new() { FilterBitmap = false };
    private double _opacity = 1;
    private Rectangle _bounds;
    private readonly object _sync = new();
    private ABitmap? _bitmap;               // main thread only
    private int[] _buffer = [];             // the last presented surface (UI thread writes, main thread reads)
    private Size _bufferSize;
    private readonly List<Rectangle> _pending = [];  // pixels of _buffer not yet uploaded to _bitmap
    private bool _uploadPosted;

    // The scroll layer composed over the window (IPlatformLayerComposition). Its pixels change only on the main thread,
    // in the order of the calls, between two frames: the operations queued by the UI thread run in Upload.
    private ABitmap? _layer;                // main thread only
    private int _layerGeneration;           // main thread: a release drops the bitmap later unless a new layer came
    private readonly List<Action> _layerOps = [];
    private Composition _composition;       // main thread only: what Draw shows
    private Composition? _pendingComposition;

    private readonly record struct Composition(bool Show, Point Origin, Rectangle Clip, Rectangle Above);
    private bool _disposed;
    private string _title;

    /// <summary>The bounds WinForms-NT last asked for or was told about (full-screen windows may differ from them).</summary>
    private Rectangle _requested;

    internal AndroidWindow(AndroidPlatform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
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
    }

    internal PlatformWindowKind Kind { get; }

    internal IPlatformWindowSink Sink { get; }

    /// <summary>The accessibility bridge of the window (see <see cref="WinFormsAccessibilityProvider"/>).</summary>
    internal AndroidAccessibility AccessibilityBridge => _accessibility ??= new AndroidAccessibility(this, _platform);

    private AndroidAccessibility? _accessibility;

    /// <inheritdoc/>
    public IPlatformAccessibility? Accessibility => AccessibilityBridge;

    /// <summary>The WinForms-NT window behind the sink (touch services, text editing state).</summary>
    internal NTTopLevelWindow? TopLevel => Sink as NTTopLevelWindow;

    internal bool IsFullScreen => Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned;

    internal bool MouseCaptured { get; private set; }

    /// <summary>Whether a control that edits text has the focus (<see cref="SetTextEditing"/>).</summary>
    internal bool TextEditing { get; private set; }

    /// <summary>The caret of the edited control, in window coordinates.</summary>
    internal Rectangle TextEditingCaret { get; private set; }

    /// <summary>The icon set by the form, for the recent apps.</summary>
    internal ABitmap? Icon { get; private set; }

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
            _platform.View.PostInvalidate();
            _platform.UpdateWebViews();
        }
    }

    /// <summary>The display density: WinForms-NT renders the back buffer at device resolution.</summary>
    public float Scale => _platform.Density;

    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            _platform.UpdateTaskDescription(this);
        }
    }

    public bool Visible { get; private set; }

    public FormWindowState WindowState { get; set; }

    public bool TopMost { get; set; }

    /// <summary>The alpha the window is drawn with (<see cref="Draw"/>).</summary>
    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0, 1);
            _platform.View.PostInvalidate();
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
        bool moved = _bounds != area;
        _bounds = area;
        if (moved)
        {
            _platform.UpdateWebViews();
        }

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
    ///  Called on the UI thread: copies the dirty pixels into a buffer the size of the surface, and asks the main
    ///  thread to upload them to the Android bitmap (bitmaps are only touched on the main thread, which draws them).
    /// </summary>
    public void Present(SdmBitmap surface, Rectangle dirty)
    {
        int width = surface.Width;
        int height = surface.Height;
        lock (_sync)
        {
            if (_bufferSize.Width != width || _bufferSize.Height != height)
            {
                _buffer = new int[width * height];
                _bufferSize = new Size(width, height);
                dirty = new Rectangle(0, 0, width, height);
                _pending.Clear();
            }

            dirty.Intersect(new Rectangle(0, 0, width, height));
            if (dirty.IsEmpty)
            {
                return;
            }

            // The buffer holds the pixels in the memory layout of an ARGB_8888 Android bitmap (R, G, B, A bytes,
            // premultiplied), so the main thread copies them into the bitmap as they are.
            long convertStart = System.Diagnostics.Stopwatch.GetTimestamp();
            BitmapData data = surface.LockBits(dirty, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                unsafe
                {
                    fixed (int* buffer = _buffer)
                    {
                        for (int y = 0; y < dirty.Height; y++)
                        {
                            ToAndroidPixels(
                                (uint*)(data.Scan0 + y * data.Stride),
                                (uint*)(buffer + ((dirty.Y + y) * width) + dirty.X),
                                dirty.Width);
                        }
                    }
                }
            }
            finally
            {
                surface.UnlockBits(data);
            }

            _platform.RecordPresent(System.Diagnostics.Stopwatch.GetElapsedTime(convertStart).TotalMilliseconds, dirty.Width * dirty.Height);

            AddPending(dirty);
            if (!PostUploadLocked())
            {
                return;
            }
        }

        _platform.RunOnMainThread(Upload);
    }

    /// <summary>
    ///  Adds a rectangle to upload, merged with those it overlaps: the presents of a frame where the scroll layer is
    ///  composed are a strip and an indicator, whose union would be the whole screen.
    /// </summary>
    private void AddPending(Rectangle dirty)
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].Contains(dirty))
            {
                return;
            }

            if (_pending[i].IntersectsWith(dirty))
            {
                dirty = Rectangle.Union(dirty, _pending[i]);
                _pending.RemoveAt(i);
            }
        }

        _pending.Add(dirty);
        if (_pending.Count > 8)
        {
            Rectangle union = _pending[0];
            foreach (Rectangle r in _pending)
            {
                union = Rectangle.Union(union, r);
            }

            _pending.Clear();
            _pending.Add(union);
        }
    }

    /// <summary>Under <see cref="_sync"/>: whether the caller must post <see cref="Upload"/> (not posted yet).</summary>
    private bool PostUploadLocked()
    {
        if (_uploadPosted)
        {
            return false;
        }

        _uploadPosted = true;
        return true;
    }

    /// <summary>Main thread: copies the pending pixels to the Android bitmap and redraws the view.</summary>
    private void Upload()
    {
        lock (_sync)
        {
            _uploadPosted = false;
            if (_disposed)
            {
                _pending.Clear();
                _layerOps.Clear();
                return;
            }

            if (_pending.Count > 0 && !_bufferSize.IsEmpty)
            {
                long copyStart = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_bitmap is null || _bitmap.Width != _bufferSize.Width || _bitmap.Height != _bufferSize.Height)
                {
                    _bitmap?.Recycle();
                    _bitmap = ABitmap.CreateBitmap(_bufferSize.Width, _bufferSize.Height, ABitmap.Config.Argb8888!)!;
                    CopyToBitmap(new Rectangle(Point.Empty, _bufferSize));
                }
                else
                {
                    foreach (Rectangle dirty in _pending)
                    {
                        CopyToBitmap(dirty);
                    }
                }

                _platform.RecordUpload(System.Diagnostics.Stopwatch.GetElapsedTime(copyStart).TotalMilliseconds);
            }

            _pending.Clear();

            // The layer's pixels, then what is shown: in the order of the calls, before the next frame.
            foreach (Action op in _layerOps)
            {
                op();
            }

            _layerOps.Clear();
            if (_pendingComposition is { } composition)
            {
                _composition = composition;
                _pendingComposition = null;
            }
        }

        _platform.View.Invalidate();
        _platform.InvalidateWebViewOverlay();
    }

    /// <summary>
    ///  Main thread: copies the dirty rows of the buffer straight into the pixels of the Android bitmap
    ///  (AndroidBitmap_lockPixels). Bitmap.setPixels copied the whole region through two Java arrays and converted it
    ///  again on every frame.
    /// </summary>
    private unsafe void CopyToBitmap(Rectangle dirty)
    {
        nint env = global::Android.Runtime.JNIEnv.Handle;
        nint bitmap = _bitmap!.Handle;
        AndroidBitmapInfo info;
        void* pixels;
        if (AndroidBitmap_getInfo(env, bitmap, &info) != 0 || AndroidBitmap_lockPixels(env, bitmap, &pixels) != 0)
        {
            System.Diagnostics.Debug.WriteLine("AndroidBitmap_lockPixels failed.");
            return;
        }

        try
        {
            int width = _bufferSize.Width;
            int rowBytes = dirty.Width * sizeof(int);
            fixed (int* buffer = _buffer)
            {
                // libc memcpy: Buffer.MemoryCopy took 11 ms for a full-screen frame under the Debug JIT.
                if (dirty.X == 0 && dirty.Width == width && info.Stride == width * sizeof(int))
                {
                    // Whole rows, the same stride in the buffer and the bitmap: one block.
                    memcpy((byte*)pixels + ((long)dirty.Y * info.Stride), buffer + ((long)dirty.Y * width), (nuint)((long)rowBytes * dirty.Height));
                }
                else
                {
                    for (int y = 0; y < dirty.Height; y++)
                    {
                        int row = dirty.Y + y;
                        memcpy(
                            (byte*)pixels + ((long)row * info.Stride) + (dirty.X * sizeof(int)),
                            buffer + ((long)row * width) + dirty.X,
                            (nuint)rowBytes);
                    }
                }
            }
        }
        finally
        {
            AndroidBitmap_unlockPixels(env, bitmap);
        }

        // AndroidBitmap_unlockPixels tells the bitmap its pixels changed: the next draw uploads them again.
    }

    // ---------------------------------------------------------------------------------------------------------
    // Scroll layer composition (IPlatformLayerComposition)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>UI thread: converts the changed pixels of the layer; the main thread copies them into its bitmap.</summary>
    public void UpdateLayer(SdmBitmap layer, Rectangle changed)
    {
        Size size = layer.Size;
        changed.Intersect(new Rectangle(Point.Empty, size));
        if (changed.IsEmpty)
        {
            return;
        }

        int count = changed.Width * changed.Height;
        int[] staging = ArrayPool<int>.Shared.Rent(count);
        BitmapData data = layer.LockBits(changed, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            unsafe
            {
                fixed (int* target = staging)
                {
                    for (int y = 0; y < changed.Height; y++)
                    {
                        ToAndroidPixels((uint*)(data.Scan0 + y * data.Stride), (uint*)(target + (y * changed.Width)), changed.Width);
                    }
                }
            }
        }
        finally
        {
            layer.UnlockBits(data);
        }

        QueueLayerOp(() =>
        {
            try
            {
                _layerGeneration++;
                if (_layer is null || _layer.Width != size.Width || _layer.Height != size.Height)
                {
                    // A new layer (the old one may still be in a frame being drawn: it is left to the garbage collector).
                    _layer = ABitmap.CreateBitmap(size.Width, size.Height, ABitmap.Config.Argb8888!)!;
                }

                WriteLayer(staging, changed);
            }
            finally
            {
                ArrayPool<int>.Shared.Return(staging);
            }
        });
    }

    /// <summary>UI thread: the main thread moves the pixels of its layer like the layer's.</summary>
    public void ScrollLayer(int dx, int dy)
    {
        if (dx != 0 || dy != 0)
        {
            QueueLayerOp(() => MoveLayer(dx, dy));
        }
    }

    /// <summary>UI thread: what Draw shows from the next upload on.</summary>
    public void SetLayerComposition(bool show, Point origin, Rectangle clip, Rectangle above)
    {
        bool post;
        lock (_sync)
        {
            _pendingComposition = new Composition(show, origin, clip, above);
            post = PostUploadLocked();
        }

        if (post)
        {
            _platform.RunOnMainThread(Upload);
        }
    }

    /// <summary>
    ///  UI thread: the layer is no longer used. Its bitmap is kept for the next layer of the same size (the next drag)
    ///  for half a minute, then dropped.
    /// </summary>
    public void ReleaseLayer()
    {
        QueueLayerOp(() =>
        {
            int generation = ++_layerGeneration;
            System.Threading.Tasks.Task.Delay(30_000).ContinueWith(_ => _platform.RunOnMainThread(() =>
            {
                if (_layerGeneration == generation && !_composition.Show)
                {
                    _layer = null;
                }
            }));
        });
    }

    private void QueueLayerOp(Action op)
    {
        bool post;
        lock (_sync)
        {
            _layerOps.Add(op);
            post = PostUploadLocked();
        }

        if (post)
        {
            _platform.RunOnMainThread(Upload);
        }
    }

    /// <summary>Main thread: copies converted pixels (rows of <paramref name="rect"/>'s width) into the layer at <paramref name="rect"/>.</summary>
    private unsafe void WriteLayer(int[] pixels, Rectangle rect)
    {
        nint env = global::Android.Runtime.JNIEnv.Handle;
        nint bitmap = _layer!.Handle;
        AndroidBitmapInfo info;
        void* target;
        if (AndroidBitmap_getInfo(env, bitmap, &info) != 0 || AndroidBitmap_lockPixels(env, bitmap, &target) != 0)
        {
            return;
        }

        try
        {
            int rowBytes = rect.Width * sizeof(int);
            fixed (int* source = pixels)
            {
                for (int y = 0; y < rect.Height; y++)
                {
                    memcpy((byte*)target + ((long)(rect.Y + y) * info.Stride) + (rect.X * sizeof(int)), source + ((long)y * rect.Width), (nuint)rowBytes);
                }
            }
        }
        finally
        {
            AndroidBitmap_unlockPixels(env, bitmap);
        }
    }

    /// <summary>Main thread: moves the pixels of the layer by (<paramref name="dx"/>, <paramref name="dy"/>), as NTTopLevelWindow.MovePixels.</summary>
    private unsafe void MoveLayer(int dx, int dy)
    {
        if (_layer is null)
        {
            return;
        }

        nint env = global::Android.Runtime.JNIEnv.Handle;
        nint bitmap = _layer.Handle;
        AndroidBitmapInfo info;
        void* pixels;
        if (AndroidBitmap_getInfo(env, bitmap, &info) != 0 || AndroidBitmap_lockPixels(env, bitmap, &pixels) != 0)
        {
            return;
        }

        try
        {
            int width = (int)info.Width - Math.Abs(dx);
            int height = (int)info.Height - Math.Abs(dy);
            if (width <= 0 || height <= 0)
            {
                return;
            }

            int sourceX = dx > 0 ? 0 : -dx;
            int targetX = dx > 0 ? dx : 0;
            nuint bytes = (nuint)(width * sizeof(int));
            for (int i = 0; i < height; i++)
            {
                // Rows are copied away from the direction of the move, so that no source row is overwritten before it is read.
                int row = dy > 0 ? height - 1 - i : i;
                int sourceY = dy > 0 ? row : row - dy;
                int targetY = dy > 0 ? row + dy : row;
                memmove(
                    (byte*)pixels + ((long)targetY * info.Stride) + (targetX * sizeof(int)),
                    (byte*)pixels + ((long)sourceY * info.Stride) + (sourceX * sizeof(int)),
                    bytes);
            }
        }
        finally
        {
            AndroidBitmap_unlockPixels(env, bitmap);
        }
    }

    /// <summary>
    ///  Converts Format32bppArgb pixels (0xAARRGGBB, straight alpha) to the layout of an ARGB_8888 Android bitmap: bytes
    ///  R, G, B, A in memory (0xAABBGGRR on a little-endian CPU), premultiplied.
    /// </summary>
    private static unsafe void ToAndroidPixels(uint* source, uint* target, int count)
    {
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            // Four pixels at a time while they are opaque (almost all of a frame): swap the R and B bytes.
            Vector128<uint> alpha = Vector128.Create(0xFF000000u);
            Vector128<byte> swap = Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15);
            for (; i <= count - 4; i += 4)
            {
                Vector128<uint> p = Vector128.Load(source + i);
                if ((p & alpha) != alpha)
                {
                    ConvertScalar(source + i, target + i, 4);
                    continue;
                }

                Vector128.Shuffle(p.AsByte(), swap).AsUInt32().Store(target + i);
            }
        }

        ConvertScalar(source + i, target + i, count - i);
    }

    private static unsafe void ConvertScalar(uint* source, uint* target, int count)
    {
        for (int i = 0; i < count; i++)
        {
            uint p = source[i];
            uint a = p >> 24;
            if (a == 255)
            {
                target[i] = (p & 0xFF00FF00u) | ((p >> 16) & 0xFFu) | ((p & 0xFFu) << 16);
            }
            else if (a == 0)
            {
                target[i] = 0;
            }
            else
            {
                uint r = (((p >> 16) & 0xFFu) * a + 127) / 255;
                uint g = (((p >> 8) & 0xFFu) * a + 127) / 255;
                uint b = ((p & 0xFFu) * a + 127) / 255;
                target[i] = (a << 24) | (b << 16) | (g << 8) | r;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AndroidBitmapInfo
    {
        public uint Width;
        public uint Height;
        public uint Stride;
        public int Format;
        public uint Flags;
    }

    [DllImport("libc")]
    private static extern unsafe void* memcpy(void* destination, void* source, nuint count);

    [DllImport("libc")]
    private static extern unsafe void* memmove(void* destination, void* source, nuint count);

    [DllImport("jnigraphics")]
    private static extern unsafe int AndroidBitmap_getInfo(nint env, nint bitmap, AndroidBitmapInfo* info);

    [DllImport("jnigraphics")]
    private static extern unsafe int AndroidBitmap_lockPixels(nint env, nint bitmap, void** pixels);

    [DllImport("jnigraphics")]
    private static extern int AndroidBitmap_unlockPixels(nint env, nint bitmap);

    /// <summary>The Android bitmap is gone (new activity): WinForms-NT presents the whole surface again.</summary>
    internal void OnSurfaceLost()
    {
        lock (_sync)
        {
            _bufferSize = Size.Empty;
        }

        Sink.OnExposed();
    }

    /// <summary>Main thread: draws the window at its bounds; the bitmap is at device resolution (one pixel per pixel).</summary>
    internal void Draw(ACanvas canvas, float density)
    {
        if (_bitmap is null || _bitmap.IsRecycled)
        {
            return;
        }

        Rectangle bounds = _bounds;
        _paint.Alpha = (int)Math.Round(_opacity * 255);
        float x = (float)Math.Floor(bounds.X * density);
        float y = (float)Math.Floor(bounds.Y * density);
        canvas.DrawBitmap(_bitmap, x, y, _paint);

        // The scroll layer at the scroll position, over the stale pixels of the scrolled area (drawn by the GPU: a scroll
        // step moves it instead of copying the area), then what is drawn over the scrolled content.
        Composition composition = _composition;
        if (composition.Show && _layer is { IsRecycled: false } layer)
        {
            Rectangle clip = composition.Clip;
            canvas.Save();
            canvas.ClipRect(x + clip.Left, y + clip.Top, x + clip.Right, y + clip.Bottom);
            canvas.DrawBitmap(layer, x + composition.Origin.X, y + composition.Origin.Y, _paint);
            canvas.Restore();
            Rectangle above = composition.Above;
            if (!above.IsEmpty)
            {
                canvas.DrawBitmap(
                    _bitmap,
                    new global::Android.Graphics.Rect(above.Left, above.Top, above.Right, above.Bottom),
                    new global::Android.Graphics.RectF(x + above.Left, y + above.Top, x + above.Right, y + above.Bottom),
                    _paint);
            }
        }
    }

    /// <summary>Commits the text the soft keyboard is composing (ImmNotifyIME CPS_COMPLETE).</summary>
    public void CompleteComposition() => _platform.RunOnMainThread(() => _platform.View.CompleteComposition());

    public void SetIcon(SdmBitmap? icon)
    {
        Icon = null;
        if (icon is not null)
        {
            try
            {
                using SdmBitmap copy = new(icon.Width, icon.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(copy))
                {
                    g.DrawImage(icon, 0, 0, icon.Width, icon.Height);
                }

                BitmapData data = copy.LockBits(new Rectangle(0, 0, copy.Width, copy.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int[] pixels = new int[copy.Width * copy.Height];
                for (int y = 0; y < copy.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * copy.Width, copy.Width);
                }

                copy.UnlockBits(data);
                Icon = ABitmap.CreateBitmap(pixels, copy.Width, copy.Height, ABitmap.Config.Argb8888!);
            }
            catch (Exception ex) when (ex is ArgumentException or Java.Lang.Exception)
            {
                Icon = null;
            }
        }

        _platform.UpdateTaskDescription(this);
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

    /// <summary>A text editor got or lost the focus: the platform shows or hides the soft keyboard.</summary>
    public void SetTextInputOptions(PlatformTextInputOptions options) => _platform.SetTextInputOptions(options);

    public void SetTextEditing(bool editing, Rectangle caret)
    {
        TextEditing = editing;
        TextEditingCaret = caret;
        _platform.UpdateTextInput();
    }

    public void Dispose()
    {
        Visible = false;
        lock (_sync)
        {
            _disposed = true;
            _buffer = [];
            _bufferSize = Size.Empty;
        }

        _platform.RunOnMainThread(() =>
        {
            _bitmap?.Recycle();
            _bitmap = null;
            _layer = null;
        });
        Icon = null;
        _platform.Remove(this);
    }
}
