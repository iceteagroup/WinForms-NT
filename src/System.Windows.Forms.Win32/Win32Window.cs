// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  One HWND per WinForms-NT top-level surface. The whole window is client area (WM_NCCALCSIZE) and WinForms-NT paints
///  everything; the window answers WM_NCHITTEST from the managed hit test, so that moving, resizing, Aero Snap, the
///  snap layouts of the maximize button and the minimize animations stay native.
/// </summary>
/// <remarks>
///  <para>
///   <b>Presenting.</b> The surface is copied into a 32bpp top-down DIB section the size of the window (only the dirty
///   rectangle). Surfaces with per-pixel alpha (<see cref="PlatformWindowOptions.Transparent"/>: the invisible resize
///   margin and the rounded corners of the managed chrome, regions) are layered windows updated with
///   UpdateLayeredWindowIndirect (premultiplied alpha, the dirty rectangle as prcDirty). The others are blitted with
///   BitBlt, and WM_PAINT blits the DIB again (no repaint by WinForms-NT is needed after an expose).
///  </para>
///  <para>
///   <b>The visible frame.</b> A form's bounds include the invisible resize margin of its managed chrome, like Windows
///   Forms on Windows 10 and 11, but the HWND only covers the visible frame: the surface is presented from the margin's
///   offset (<see cref="NTFormChrome.GetInvisibleMarginDevice"/>, the device pixels the chrome leaves transparent).
///   Windows then sees the window where it is drawn: DWMWA_EXTENDED_FRAME_BOUNDS (Snipping Tool, Alt+PrtScn, window
///   sharing, Snap, thumbnails) is the window rectangle of a layered window, whatever WM_NCCALCSIZE answers, and the
///   margin was captured as padding there. The margin keeps resizing the window from just outside its border, as the
///   invisible border of a native window does: <see cref="Win32ResizeBorder"/> covers it with owned windows. A maximized
///   window keeps the form's bounds: Windows places it with its border outside the monitor (that border is the form's
///   maximized margin), whatever WM_GETMINMAXINFO says.
///  </para>
///  <para>
///   <b>Coordinates.</b> The process is per-monitor DPI aware (v2). <see cref="Scale"/> is the window DPI / 96; the
///   positions are mapped to logical units by the <see cref="ScreenLayout"/> of the monitors (<see cref="Win32Screens"/>),
///   sizes and mouse coordinates are divided by the scale (<see cref="DesktopScaling"/>, the rounding of the back buffer).
///  </para>
///  <para>
///   <b>Reentrancy.</b> Win32 sends some messages synchronously from the calls WinForms-NT makes (SetWindowPos,
///   ShowWindow, DestroyWindow...). The sink is never called back from inside such a call: the notification is queued
///   and delivered by the next <see cref="IPlatform.ProcessEvents"/> (as SDL queues its events), see
///   <see cref="Win32Platform.Notify"/>.
///  </para>
/// </remarks>
internal sealed unsafe partial class Win32Window : IPlatformWindow, IPlatformTextSmoothing, IPlatformSystemFileDialogs, IPlatformSystemMessageBox
{
    private readonly PlatformWindowOptions _options;
    private nint _hwnd;
    private float _scale = 1f;
    private Win32Accessibility? _accessibility;
    private Rectangle _bounds;
    private Point _nativeOrigin;     // the physical position of _bounds.Location (no rounding drift when it is unchanged)
    private Size _clientSize;
    private string _title;
    private bool _visible;

    /// <summary>The last WM_SHOWWINDOW hides the window with its minimized owner: the form stays visible.</summary>
    private bool _hiddenWithOwner;

    /// <summary>DefWindowProc is handling the WM_SHOWWINDOW of the owner.</summary>
    private bool _inOwnerShowWindow;
    private FormWindowState _state;
    private bool _topMost;
    private double _opacity = 1;
    private Size _minimumSize;
    private Size _maximumSize;

    // The invisible margin of the form's chrome (device pixels) around the HWND, which is the visible frame.
    private Padding _margin;

    // The logical size of the form the last time it was neither maximized nor minimized: at 1.25, 1.5 and 1.75 two sizes
    // can have the same visible frame, and a restore gives back this one.
    private Size _normalSize;
    private Win32ResizeBorder? _resizeBorder;

    // Presenting
    private readonly bool _layeredSurface;      // UpdateLayeredWindow (per-pixel alpha)
    private bool _regionMode;                   // a native child (web view) forced BitBlt + a window region
    private List<Rectangle>? _region;
    private nint _memDc;
    private nint _dib;
    private nint _oldBitmap;
    private uint* _dibBits;
    private Size _dibSize;
    private WindowPresenter? _presenter;        // shows the surface while the GPU holds its pixels (PresentFromGpu)
    private bool _onGpu;

    // Icons, cursor, drop target
    private nint _bigIcon;
    private nint _smallIcon;
    private nint _cursor;
    private nint _dropTarget;

    internal Win32Window(Win32Platform platform, PlatformWindowOptions options, IPlatformWindowSink sink)
    {
        Platform = platform;
        Sink = sink;
        _options = options;
        _bounds = options.Bounds;
        _title = options.Title ?? string.Empty;
        _topMost = options.TopMost;
        _minimumSize = options.MinimumSize;
        _maximumSize = options.MaximumSize;
        _layeredSurface = options.Transparent;
        _cursor = Win32Icons.GetCursor(PlatformCursorShape.Default, null, default);

        (uint style, uint exStyle) = Win32Mapping.GetStyles(options);
        nint owner = options.Owner is Win32Window ownerWindow ? ownerWindow._hwnd : 0;

        // Create the window at the device size of the monitor it will be on; WM_DPICHANGED fixes it otherwise. The
        // window is the visible frame: the form's bounds without the invisible margin (normal: the window is shown
        // maximized later).
        Win32Screens screens = platform.Screens;
        _scale = screens.ScaleAt(_bounds.Location);
        _nativeOrigin = screens.ToPhysical(_bounds.Location);
        _margin = MarginFor(_bounds.Size, _scale, maximized: false);
        Rectangle rect = WindowRect(_bounds.Size);
        using (platform.EnterCall())
        {
            _hwnd = platform.CreateNativeWindow(this, exStyle, style, rect, owner, _title);
        }

        if (_hwnd == 0)
        {
            throw new InvalidOperationException($"CreateWindowEx failed ({Runtime.InteropServices.Marshal.GetLastPInvokeError()}).");
        }

        float actual = Win32Screens.ScaleOf(User32.GetDpiForWindow(_hwnd));
        if (actual != _scale)
        {
            _scale = actual;
            _margin = MarginFor(_bounds.Size, _scale, maximized: false);
            rect = WindowRect(_bounds.Size);
            using (platform.EnterCall())
            {
                User32.SetWindowPos(_hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
        }

        UpdateClientSize();
        if ((exStyle & WS_EX_LAYERED) != 0 && !_layeredSurface)
        {
            // Layered only to let the mouse through (tooltips): GDI painting with a constant alpha.
            User32.SetLayeredWindowAttributes(_hwnd, 0, 255, LWA_ALPHA);
        }

        ApplyDarkMode();
        if (options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned)
        {
            RegisterDropTarget();
        }
    }

    internal Win32Platform Platform { get; }

    /// <summary>
    ///  The desktop's font smoothing, also where the process's platform is another one (a designer whose platform is
    ///  headless shows its editor dialogs as windows of this backend): their text is ClearType text, as on Windows.
    /// </summary>
    NTTextSmoothing IPlatformTextSmoothing.TextSmoothing => ((IPlatformTextSmoothing)Platform).TextSmoothing;

    /// <summary>
    ///  The system file dialogs of this window's platform, owned by this window: also when the process's platform is
    ///  another one (a designer whose platform is headless shows its editor dialogs as windows of this backend).
    /// </summary>
    Task<PlatformSystemFileResult?> IPlatformSystemFileDialogs.ShowFileDialogAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
        => ((IPlatformSystemFileDialogs)Platform).ShowFileDialogAsync(this, request);

    /// <summary>The system message box of this window's platform, owned by this window.</summary>
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
        => ((IPlatformSystemMessageBox)Platform).ShowMessageBoxAsync(this, request);

    internal IPlatformWindowSink Sink { get; }

    internal nint Hwnd => _hwnd;

    internal bool IsPopup => _options.Kind is PlatformWindowKind.Popup or PlatformWindowKind.Tooltip;

    internal PlatformWindowKind Kind => _options.Kind;

    public nint NativeHandle => _hwnd;

    /// <summary>The UI Automation provider of the window (see <see cref="Win32Accessibility"/>).</summary>
    public IPlatformAccessibility? Accessibility => _accessibility ??= new Win32Accessibility(this);

    public float Scale => _scale;

    /// <summary>Whether the surface is presented with UpdateLayeredWindow.</summary>
    internal bool UsesLayeredPresent => _layeredSurface && !_regionMode && !_onGpu;

    /// <summary>The physical size of a logical size at the window's scale (the size of its back buffer).</summary>
    private Size NativeSize(Size logical) => DesktopScaling.ToNativeSize(new Size(Math.Max(1, logical.Width), Math.Max(1, logical.Height)), _scale);

    // ---------------------------------------------------------------------------------------------------------
    // The visible frame: the HWND without the invisible margin of the form's chrome
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The invisible margin (device pixels) around the HWND: where the surface is presented from.</summary>
    internal Padding Margin => _margin;

    /// <summary>
    ///  The invisible margin (device pixels) of the form of this window at <paramref name="logical"/> size and
    ///  <paramref name="scale"/>: the bands of its surface left out of the HWND
    ///  (<see cref="NTFormChrome.GetInvisibleMarginDevice"/>). Empty for the other windows (popups, tooltips), for forms
    ///  without one, and <paramref name="maximized"/>: Windows places a maximized captioned window with its border outside
    ///  the monitor on the four sides whatever WM_GETMINMAXINFO and WM_WINDOWPOSCHANGING answer (Chromium insets its
    ///  client area there), and that border is the form's maximized margin (8 logical units, the frame of Windows at
    ///  every DPI): the window keeps the form's bounds, the margin off screen, as before.
    /// </summary>
    private Padding MarginFor(Size logical, float scale, bool maximized)
    {
        if (maximized || _options.Kind is not (PlatformWindowKind.Normal or PlatformWindowKind.Owned))
        {
            return Padding.Empty;
        }

        try
        {
            return Sink is NTTopLevelWindow { Root: Form { TopLevel: true, IsDisposed: false } form }
                ? NTFormChrome.GetInvisibleMarginDevice(form, logical, scale, maximized)
                : Padding.Empty;
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            return Padding.Empty;
        }
    }

    /// <summary>The physical rectangle of the HWND for the form at <see cref="_nativeOrigin"/> with <paramref name="logical"/> size: its visible frame.</summary>
    private Rectangle WindowRect(Size logical)
    {
        Size device = NativeSize(logical);
        return new Rectangle(
            _nativeOrigin.X + _margin.Left,
            _nativeOrigin.Y + _margin.Top,
            Math.Max(1, device.Width - _margin.Horizontal),
            Math.Max(1, device.Height - _margin.Vertical));
    }

    /// <summary>
    ///  The logical size of the form whose visible frame is a window of <paramref name="window"/> device pixels, and its
    ///  margin. At 1.25, 1.5 and 1.75 the right and bottom margins depend on the size by a pixel, and the frame grows with
    ///  the logical size: the size whose frame is exactly the window, else the largest whose frame fits in it
    ///  (<paramref name="cover"/>: the smallest that covers it, for a maximized window).
    /// </summary>
    private (Size Logical, Padding Margin) FormSizeOf(Size window, bool maximized, bool cover = false)
    {
        Padding guess = MarginFor(_bounds.Size, _scale, maximized);
        Size estimate = DesktopScaling.ToLogicalSize(new Size(window.Width + guess.Horizontal, window.Height + guess.Vertical), _scale);
        if (guess == Padding.Empty)
        {
            return (estimate, guess);
        }

        int width = FitLength(estimate.Width, window.Width, w => DesktopScaling.ToNativeLength(w, _scale) - MarginFor(new Size(w, estimate.Height), _scale, maximized).Horizontal, cover);
        int height = FitLength(estimate.Height, window.Height, h => DesktopScaling.ToNativeLength(h, _scale) - MarginFor(new Size(width, h), _scale, maximized).Vertical, cover);
        Size logical = new(width, height);
        return (logical, MarginFor(logical, _scale, maximized));
    }

    /// <summary>
    ///  The logical length whose visible frame (<paramref name="frame"/>: its device length without the margin) is
    ///  <paramref name="target"/> device pixels, searched around <paramref name="estimate"/>: the frame grows with the
    ///  length, so there is one. Off the grid, the largest length whose frame fits in the target (<paramref name="cover"/>:
    ///  the smallest that covers it).
    /// </summary>
    internal static int FitLength(int estimate, int target, Func<int, int> frame, bool cover = false)
    {
        int best = -1;
        for (int candidate = Math.Max(1, estimate - 3); candidate <= estimate + 3; candidate++)
        {
            int length = frame(candidate);
            if (length == target)
            {
                return candidate;
            }

            if (cover ? length > target && best < 0 : length < target)
            {
                best = candidate;
            }
        }

        return best > 0 ? best : estimate;
    }

    /// <summary>Moves and sizes the HWND to the visible frame of the form's bounds, and the resize border around it.</summary>
    private void PlaceWindow()
    {
        Rectangle rect = WindowRect(_bounds.Size);
        using (Platform.EnterCall())
        {
            User32.SetWindowPos(_hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        UpdateClientSize();
        UpdateResizeBorder();
    }

    /// <summary>
    ///  Keeps the HWND on the visible frame when the form's margin changed while the window did not move or resize (a
    ///  theme with other margins, another border style): the window is placed again. A window maximized since its last
    ///  report (it has no margin): its bounds are reported again.
    /// </summary>
    private void CheckMargin()
    {
        if (User32.IsIconic(_hwnd) != 0)
        {
            return;
        }

        bool maximized = User32.IsZoomed(_hwnd) != 0;
        Padding margin = MarginFor(_bounds.Size, _scale, maximized);
        if (margin == _margin)
        {
            return;
        }

        _margin = margin;
        if (maximized)
        {
            Platform.Notify(this, _ => ReportBoundsAndState());
            return;
        }

        PlaceWindow();
    }

    /// <summary>Shows the resize border over the margin of a sizable window in the normal state, or hides it.</summary>
    private void UpdateResizeBorder()
    {
        if (_hwnd == 0)
        {
            return;
        }

        bool show = _visible && _margin != Padding.Empty
            && (User32.GetWindowLong(_hwnd, GWL_STYLE) & (int)WS_THICKFRAME) != 0
            && User32.IsIconic(_hwnd) == 0 && User32.IsZoomed(_hwnd) == 0 && User32.IsWindowVisible(_hwnd) != 0;
        if (!show && _resizeBorder is null)
        {
            return;
        }

        RECT rect;
        if (User32.GetWindowRect(_hwnd, &rect) == 0)
        {
            return;
        }

        _resizeBorder ??= new Win32ResizeBorder(this);
        using (Platform.EnterCall())
        {
            _resizeBorder.Update(rect.ToRectangle(), _margin, show);
        }
    }

    /// <summary>The windows of the resize border, for tests.</summary>
    internal IReadOnlyList<nint> ResizeBorderHandles => _resizeBorder?.Handles ?? [];

    /// <summary>
    ///  A press on the resize border (<see cref="Win32ResizeBorder"/>) with the hit test code <paramref name="hit"/>: the
    ///  window is activated and the press (or double click) is sent to it as one on its own border, so that DefWindowProc
    ///  handles it as for a native border (the sizing loop of Windows).
    /// </summary>
    internal void BeginResizeFromBorder(uint message, nint hit, nint lParam)
    {
        if (_hwnd == 0)
        {
            return;
        }

        if (User32.GetForegroundWindow() != _hwnd)
        {
            User32.SetForegroundWindow(_hwnd);
        }

        User32.SendMessage(_hwnd, message, hit, lParam);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Properties
    // ---------------------------------------------------------------------------------------------------------

    public Rectangle Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds == value)
            {
                return;
            }

            _bounds = value;
            if (_hwnd == 0 || User32.IsIconic(_hwnd) != 0 || User32.IsZoomed(_hwnd) != 0)
            {
                return;
            }

            // The size at the window's current DPI: when the new position is on a monitor of another DPI, Windows sends
            // WM_DPICHANGED with the rectangle scaled to it. The HWND is the visible frame of the new bounds.
            _nativeOrigin = Platform.Screens.ToPhysical(value.Location);
            _margin = MarginFor(value.Size, _scale, maximized: false);
            PlaceWindow();
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            if (_hwnd != 0)
            {
                using (Platform.EnterCall())
                {
                    fixed (char* text = _title)
                    {
                        User32.SetWindowText(_hwnd, text);
                    }
                }
            }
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
            if (_hwnd == 0 || !_visible)
            {
                // Applied by Show.
                return;
            }

            using (Platform.EnterCall())
            {
                User32.ShowWindow(_hwnd, value switch
                {
                    FormWindowState.Maximized => SW_MAXIMIZE,
                    FormWindowState.Minimized => SW_MINIMIZE,
                    _ => SW_RESTORE,
                });
            }

            UpdateClientSize();
        }
    }

    public bool TopMost
    {
        get => _topMost;
        set
        {
            _topMost = value;
            if (_hwnd != 0 && !IsPopup)
            {
                // A window stays above its owner: HWND_NOTOPMOST would put it below an owner that is top-most
                // (dotnet/winforms#6190).
                using (Platform.EnterCall())
                {
                    User32.SetWindowPos(_hwnd, value || IsOwnerTopMost() ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                }
            }
        }
    }

    /// <summary>Whether the owner is top-most now, also when another process made it the owner.</summary>
    private bool IsOwnerTopMost()
    {
        nint owner = User32.GetWindow(_hwnd, GW_OWNER);
        return owner != 0 && (User32.GetWindowLong(owner, GWL_EXSTYLE) & (int)WS_EX_TOPMOST) != 0;
    }

    public double Opacity
    {
        get => _opacity;
        set
        {
            value = Math.Clamp(value, 0, 1);
            if (_opacity == value)
            {
                return;
            }

            _opacity = value;
            if (_hwnd == 0)
            {
                return;
            }

            using (Platform.EnterCall())
            {
                if (_onGpu)
                {
                    // The next frame comes from memory, with the opacity (PresentFromGpu).
                    ExposeLater();
                    if (_layeredSurface)
                    {
                        return;
                    }
                }

                if (UsesLayeredPresent)
                {
                    // The constant alpha of UpdateLayeredWindow: present the DIB again (unless the window changed size: a
                    // different psize would resize it; the next present uses the new opacity).
                    if (_dibSize == _clientSize)
                    {
                        UpdateLayered(null);
                    }

                    return;
                }

                int exStyle = User32.GetWindowLong(_hwnd, GWL_EXSTYLE);
                bool tooltip = _options.Kind == PlatformWindowKind.Tooltip;
                if (value < 1 || tooltip)
                {
                    User32.SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | (int)WS_EX_LAYERED);
                    User32.SetLayeredWindowAttributes(_hwnd, 0, OpacityByte, LWA_ALPHA);
                }
                else if ((exStyle & (int)WS_EX_LAYERED) != 0)
                {
                    User32.SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle & ~(int)WS_EX_LAYERED);
                    User32.InvalidateRect(_hwnd, null, 0);
                }
            }
        }
    }

    private byte OpacityByte => (byte)Math.Round(_opacity * 255);

    public Size MinimumSize
    {
        get => _minimumSize;
        set => _minimumSize = value;
    }

    public Size MaximumSize
    {
        get => _maximumSize;
        set => _maximumSize = value;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Visibility and activation
    // ---------------------------------------------------------------------------------------------------------

    public void Show(bool activate)
    {
        if (_hwnd == 0)
        {
            return;
        }

        _visible = true;
        activate &= !IsPopup;
        int command = _state switch
        {
            FormWindowState.Maximized => activate ? SW_SHOWMAXIMIZED : SW_MAXIMIZE,
            FormWindowState.Minimized => activate ? SW_SHOWMINIMIZED : SW_SHOWMINNOACTIVE,
            _ => IsPopup ? SW_SHOWNOACTIVATE : activate ? SW_SHOW : SW_SHOWNA,
        };

        using (Platform.EnterCall())
        {
            User32.ShowWindow(_hwnd, command);
            if (IsPopup)
            {
                // Above the owner and the other top-most windows, without taking the activation.
                User32.SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
            else if (activate)
            {
                User32.SetForegroundWindow(_hwnd);
            }
        }

        UpdateClientSize();
        UpdateResizeBorder();
    }

    /// <summary>
    ///  DWMWA_TRANSITIONS_FORCEDISABLED: the DWM animations of the window (show, hide, destroy, minimize, restore). The
    ///  forms with the managed chrome have WS_CAPTION, so DWM animates them; while WinForms-NT plays its own show
    ///  animation or close ghost they are off, or both played at once (closing, the ghost shrank while DWM faded the
    ///  window out behind it: the window seemed to come back before going away).
    /// </summary>
    public bool SystemTransitionsEnabled
    {
        get => _systemTransitions;
        set
        {
            if (_systemTransitions == value)
            {
                return;
            }

            _systemTransitions = value;
            if (_hwnd != 0)
            {
                int disabled = value ? 0 : 1;
                Dwmapi.DwmSetWindowAttribute(_hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, &disabled, sizeof(int));
            }
        }
    }

    private bool _systemTransitions = true;

    public void Hide()
    {
        _visible = false;
        if (_hwnd != 0)
        {
            using (Platform.EnterCall())
            {
                _resizeBorder?.Hide();
                EnableForeignOwner();
                User32.ShowWindow(_hwnd, SW_HIDE);
            }
        }
    }

    /// <summary>
    ///  A window that another process made the owner of this one (an IDE's main window, set through GWLP_HWNDPARENT so
    ///  that a dialog of this process is modal over it) and disabled while this one is shown: it is enabled before this
    ///  window hides or is destroyed, as EndDialog does. Windows activates the owner of the active window that goes
    ///  away only when the owner is enabled; otherwise it activated another application's window, and the IDE went
    ///  behind it until its own code enabled and activated it again (it seemed to disappear and come back).
    /// </summary>
    private void EnableForeignOwner()
    {
        if (User32.IsWindowVisible(_hwnd) == 0)
        {
            return;
        }

        nint owner = User32.GetWindow(_hwnd, GW_OWNER);
        if (owner == 0 || User32.IsWindowEnabled(owner) != 0)
        {
            return;
        }

        uint process = 0;
        User32.GetWindowThreadProcessId(owner, &process);
        if (process != 0 && process != (uint)Environment.ProcessId)
        {
            User32.EnableWindow(owner, 1);
        }
    }

    public void Activate()
    {
        if (_hwnd == 0 || IsPopup)
        {
            return;
        }

        using (Platform.EnterCall())
        {
            if (User32.IsIconic(_hwnd) != 0)
            {
                User32.ShowWindow(_hwnd, SW_RESTORE);
            }

            User32.SetForegroundWindow(_hwnd);
            User32.SetFocus(_hwnd);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Presenting
    // ---------------------------------------------------------------------------------------------------------

    public void Present(Bitmap surface, Rectangle dirty)
    {
        if (_hwnd == 0)
        {
            return;
        }

        using Win32Platform.CallScope call = Platform.EnterCall();
        CheckMargin();
        Size window = _clientSize.Width > 0 && _clientSize.Height > 0
            ? _clientSize
            : new Size(Math.Max(1, surface.Width - _margin.Horizontal), Math.Max(1, surface.Height - _margin.Vertical));
        if (!PixelConversion.MatchesScale(surface.Size, new Size(window.Width + _margin.Horizontal, window.Height + _margin.Vertical)))
        {
            // A surface painted at another scale (a partial present between WM_DPICHANGED and the repaint at the new
            // scale): presenting it would show the old frame cropped or stretched in the resized window. The repaint
            // that follows the scale change presents the whole new surface.
            return;
        }

        if (PresentFromGpu(surface, window))
        {
            return;
        }

        // The window shows the visible frame: the surface from the margin's offset. area is in surface pixels, target
        // the same pixels in the DIB (window pixels).
        bool full = EnsureDib(window);
        Point origin = new(_margin.Left, _margin.Top);
        Rectangle area = PixelConversion.ClipPresent(dirty, surface.Size, _dibSize, full, origin);
        Rectangle target = area.IsEmpty ? Rectangle.Empty : new Rectangle(area.X - origin.X, area.Y - origin.Y, area.Width, area.Height);
        if (!area.IsEmpty)
        {
            PixelMode mode = Win32Mapping.GetPixelMode(_options, UsesLayeredPresent, User32.IsZoomed(_hwnd) == 0);
            BitmapData data = surface.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < area.Height; y++)
                {
                    uint* source = (uint*)((byte*)data.Scan0 + (long)y * data.Stride);
                    uint* destination = _dibBits + (long)(target.Y + y) * _dibSize.Width + target.X;
                    PixelConversion.ConvertRow(source, destination, area.Width, mode);
                }
            }
            finally
            {
                surface.UnlockBits(data);
            }
        }

        if (UsesLayeredPresent)
        {
            UpdateLayered(full ? null : target);
            return;
        }

        if (_regionMode && (full || PixelConversion.TouchesEdges(target, _dibSize, RegionBand)))
        {
            UpdateRegion(surface);
        }

        if (!target.IsEmpty || full)
        {
            Rectangle blit = full ? new Rectangle(Point.Empty, _dibSize) : target;
            nint hdc = User32.GetDC(_hwnd);
            if (hdc != 0)
            {
                Gdi32.BitBlt(hdc, blit.X, blit.Y, blit.Width, blit.Height, _memDc, blit.X, blit.Y, SRCCOPY);
                User32.ReleaseDC(_hwnd, hdc);
            }
        }
    }

    /// <summary>
    ///  Lets System.Drawing.Managed show the surface when the GPU holds its pixels, without a copy to memory. Returns
    ///  <see langword="false"/> when the pixels are in memory, always without its GPU package.
    /// </summary>
    /// <remarks>
    ///  The picture is a DirectComposition visual over what GDI draws in the window. A layered window has no place for one:
    ///  while the GPU shows its picture, the window is not layered, and DWM blends it by the alpha of its pixels.
    /// </remarks>
    private bool PresentFromGpu(Bitmap surface, Size window)
    {
        Rectangle area = new(_margin.Left, _margin.Top, window.Width, window.Height);
        bool possible = !_regionMode && _opacity >= 1 && _options.Kind is PlatformWindowKind.Normal or PlatformWindowKind.Owned
            && new Rectangle(Point.Empty, surface.Size).Contains(area) && WindowPresenter.CanPresent(surface);
        PresentResult result = PresentResult.InMemory;
        if (possible)
        {
            _presenter ??= WindowPresenter.ForWin32Window(_hwnd, opaque: !_layeredSurface);
            result = _presenter.TryPresent(surface, area);
        }

        if (result is PresentResult.Shown or PresentResult.NotVisible)
        {
            if (!_onGpu)
            {
                _onGpu = true;
                if (_layeredSurface)
                {
                    SetBlendedByDwm(true);
                }
            }

            return true;
        }

        if (_onGpu)
        {
            StopGpu();
        }

        if (result != PresentResult.PixelsLost)
        {
            return false;
        }

        // The GPU failed with the only copy of the pixels: the window is painted again, in memory.
        ExposeLater();
        return true;
    }

    /// <summary>The window shows the DIB again.</summary>
    private void StopGpu()
    {
        // The DIB is older than the last picture of the GPU: a new one is filled completely.
        _onGpu = false;
        _dibSize = Size.Empty;
        if (_layeredSurface)
        {
            SetBlendedByDwm(false);
        }

        _presenter?.Dispose();
        _presenter = null;
    }

    /// <summary>Paints the window again, not from inside a call of WinForms-NT.</summary>
    private void ExposeLater()
    {
        Platform.Defer(() =>
        {
            if (_hwnd != 0)
            {
                Sink.OnExposed();
            }
        });
        Platform.Wakeup();
    }

    /// <summary>
    ///  Switches a window with transparent pixels between UpdateLayeredWindow and the blending of DWM, which honors the
    ///  alpha of a window whose blurred region is empty.
    /// </summary>
    private void SetBlendedByDwm(bool blended)
    {
        nint region = blended ? Gdi32.CreateRectRgn(0, 0, -1, -1) : 0;
        DWM_BLURBEHIND blur = new() { dwFlags = blended ? DWM_BB_ENABLE | DWM_BB_BLURREGION : DWM_BB_ENABLE, fEnable = blended ? 1 : 0, hRgnBlur = region };
        Dwmapi.DwmEnableBlurBehindWindow(_hwnd, &blur);
        if (region != 0)
        {
            Gdi32.DeleteObject(region);
        }

        int exStyle = User32.GetWindowLong(_hwnd, GWL_EXSTYLE);
        User32.SetWindowLong(_hwnd, GWL_EXSTYLE, blended ? exStyle & ~(int)WS_EX_LAYERED : exStyle | (int)WS_EX_LAYERED);
        if (blended)
        {
            // Under the picture: black with an alpha of 0, which is see-through.
            User32.InvalidateRect(_hwnd, null, 0);
        }
    }

    /// <summary>(Re)creates the DIB section for a window of <paramref name="size"/>; returns whether it is new.</summary>
    private bool EnsureDib(Size size)
    {
        if (_dib != 0 && _dibSize == size)
        {
            return false;
        }

        if (_memDc == 0)
        {
            _memDc = Gdi32.CreateCompatibleDC(0);
        }

        if (_dib != 0)
        {
            Gdi32.SelectObject(_memDc, _oldBitmap);
            Gdi32.DeleteObject(_dib);
            _dib = 0;
            _dibBits = null;
        }

        BITMAPINFOHEADER header = new()
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = size.Width,
            biHeight = -size.Height, // top-down: row 0 is the top row, like the surface
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
        };

        void* bits;
        _dib = Gdi32.CreateDIBSection(_memDc, &header, DIB_RGB_COLORS, &bits, 0, 0);
        if (_dib == 0)
        {
            throw new InvalidOperationException($"CreateDIBSection failed for {size.Width}x{size.Height}.");
        }

        _dibBits = (uint*)bits;
        _dibSize = size;
        _oldBitmap = Gdi32.SelectObject(_memDc, _dib);
        return true;
    }

    /// <summary>UpdateLayeredWindowIndirect with the DIB (premultiplied), the opacity and the dirty rectangle.</summary>
    private void UpdateLayered(Rectangle? dirty)
    {
        if (_memDc == 0 || _dib == 0)
        {
            return;
        }

        // GDI may batch writes to the DIB section memory.
        Gdi32.GdiFlush();
        SIZE size = new() { cx = _dibSize.Width, cy = _dibSize.Height };
        POINT source = default;
        BLENDFUNCTION blend = new() { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = OpacityByte, AlphaFormat = AC_SRC_ALPHA };
        RECT rect = dirty is { } d ? RECT.From(d) : default;
        UPDATELAYEREDWINDOWINFO info = new()
        {
            cbSize = (uint)sizeof(UPDATELAYEREDWINDOWINFO),
            hdcDst = 0,
            pptDst = null,          // keep the position
            psize = &size,          // the current window size (the DIB follows it): prcDirty is honored
            hdcSrc = _memDc,
            pptSrc = &source,
            crKey = 0,
            pblend = &blend,
            dwFlags = ULW_ALPHA,
            prcDirty = dirty is null ? null : &rect,
        };

        if (User32.UpdateLayeredWindowIndirect(_hwnd, &info) == 0 && dirty is not null)
        {
            info.prcDirty = null;
            User32.UpdateLayeredWindowIndirect(_hwnd, &info);
        }
    }

    private void OnPaint()
    {
        PAINTSTRUCT paint;
        nint hdc = User32.BeginPaint(_hwnd, &paint);
        if (hdc != 0 && _onGpu)
        {
            if (_layeredSurface)
            {
                RECT all = paint.rcPaint;
                User32.FillRect(hdc, &all, Gdi32.GetStockObject(BLACK_BRUSH));
            }
        }
        else if (hdc != 0 && _dib != 0 && !UsesLayeredPresent)
        {
            RECT r = paint.rcPaint;
            Gdi32.BitBlt(hdc, r.left, r.top, r.Width, r.Height, _memDc, r.left, r.top, SRCCOPY);
        }

        User32.EndPaint(_hwnd, &paint);
    }

    private const int RegionBand = 24;

    /// <summary>
    ///  Switches a layered window to BitBlt presenting with a window region computed from the surface alpha: native child
    ///  windows (the WebView2 view) are not drawn in windows updated with UpdateLayeredWindow. The transparent margin
    ///  is cut out (so resizing works from the visible border only) and the rounded corners are not antialiased.
    /// </summary>
    internal void UseRegionInsteadOfLayered()
    {
        if (!_layeredSurface || _regionMode || _hwnd == 0)
        {
            return;
        }

        using (Platform.EnterCall())
        {
            if (_onGpu)
            {
                StopGpu();
            }

            _regionMode = true;
            int exStyle = User32.GetWindowLong(_hwnd, GWL_EXSTYLE);
            User32.SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle & ~(int)WS_EX_LAYERED);
            if (_opacity < 1)
            {
                User32.SetWindowLong(_hwnd, GWL_EXSTYLE, exStyle | (int)WS_EX_LAYERED);
                User32.SetLayeredWindowAttributes(_hwnd, 0, OpacityByte, LWA_ALPHA);
            }

            User32.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        // The DIB holds premultiplied pixels: ask for a full repaint.
        if (_dib != 0)
        {
            Gdi32.SelectObject(_memDc, _oldBitmap);
            Gdi32.DeleteObject(_dib);
            _dib = 0;
            _dibBits = null;
            _dibSize = Size.Empty;
        }

        // Deferred: the web view is created while WinForms-NT lays out or paints.
        ExposeLater();
    }

    private void UpdateRegion(Bitmap surface)
    {
        // From the alpha of the part of the surface the window shows (the visible frame: the rounded corners).
        Rectangle shown = Rectangle.Intersect(new Rectangle(_margin.Left, _margin.Top, _dibSize.Width, _dibSize.Height), new Rectangle(Point.Empty, surface.Size));
        if (shown.IsEmpty)
        {
            return;
        }

        Size size = shown.Size;
        List<Rectangle> rects;
        BitmapData data = surface.LockBits(shown, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            rects = AlphaRegion.Compute((uint*)data.Scan0, size.Width, size.Height, data.Stride / 4);
        }
        finally
        {
            surface.UnlockBits(data);
        }

        if (_region is not null && _region.SequenceEqual(rects))
        {
            return;
        }

        _region = rects;
        if (AlphaRegion.IsFull(rects, _dibSize) || rects.Count == 0)
        {
            User32.SetWindowRgn(_hwnd, 0, 1);
            return;
        }

        int bytes = sizeof(RGNDATAHEADER) + rects.Count * sizeof(RECT);
        byte[] buffer = new byte[bytes];
        fixed (byte* p = buffer)
        {
            RGNDATAHEADER* header = (RGNDATAHEADER*)p;
            header->dwSize = (uint)sizeof(RGNDATAHEADER);
            header->iType = RDH_RECTANGLES;
            header->nCount = (uint)rects.Count;
            header->nRgnSize = (uint)(rects.Count * sizeof(RECT));
            header->rcBound = new RECT(0, 0, size.Width, size.Height);
            RECT* r = (RECT*)(p + sizeof(RGNDATAHEADER));
            for (int i = 0; i < rects.Count; i++)
            {
                r[i] = RECT.From(rects[i]);
            }

            nint region = Gdi32.ExtCreateRegion(null, (uint)bytes, p);
            if (region != 0 && User32.SetWindowRgn(_hwnd, region, 1) == 0)
            {
                // On success the system owns the region.
                Gdi32.DeleteObject(region);
            }
        }
    }

    /// <summary>
    ///  A copy of what the window shows (the DIB, straight alpha), for tests and diagnostics, in the coordinates of the
    ///  form's surface: the window's pixels at the margin's offset, the invisible margin (outside the window) transparent.
    /// </summary>
    internal Bitmap? CaptureContent()
    {
        if (_dib == 0 || _onGpu)
        {
            return null;
        }

        Gdi32.GdiFlush();
        int width = _dibSize.Width + _margin.Horizontal;
        int height = _dibSize.Height + _margin.Vertical;
        byte[] pixels = new byte[width * height * 4];
        fixed (byte* p = pixels)
        {
            uint* target = (uint*)p;
            for (int y = 0; y < _dibSize.Height; y++)
            {
                uint* row = target + (long)(y + _margin.Top) * width + _margin.Left;
                uint* source = _dibBits + (long)y * _dibSize.Width;
                for (int x = 0; x < _dibSize.Width; x++)
                {
                    row[x] = UsesLayeredPresent ? PixelConversion.Unpremultiply(source[x]) : source[x];
                }
            }
        }

        return ClipboardFormats.CreateBitmap(width, height, pixels);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Icon, cursor, capture, text input
    // ---------------------------------------------------------------------------------------------------------

    public void SetIcon(Bitmap? icon)
    {
        if (_hwnd == 0)
        {
            return;
        }

        nint big = 0;
        nint small = 0;
        if (icon is not null)
        {
            uint dpi = Math.Max(96, User32.GetDpiForWindow(_hwnd));
            int bigSize = User32.GetSystemMetricsForDpi(SM_CXICON, dpi);
            int smallSize = User32.GetSystemMetricsForDpi(SM_CXSMICON, dpi);
            big = Win32Icons.Create(icon, cursor: false, size: new Size(bigSize, bigSize));
            small = Win32Icons.Create(icon, cursor: false, size: new Size(smallSize, smallSize));
        }

        using (Platform.EnterCall())
        {
            User32.SendMessage(_hwnd, WM_SETICON, ICON_BIG, big);
            User32.SendMessage(_hwnd, WM_SETICON, ICON_SMALL, small);
        }

        DestroyIcons();
        _bigIcon = big;
        _smallIcon = small;
    }

    private void DestroyIcons()
    {
        if (_bigIcon != 0)
        {
            User32.DestroyIcon(_bigIcon);
        }

        if (_smallIcon != 0)
        {
            User32.DestroyIcon(_smallIcon);
        }

        _bigIcon = 0;
        _smallIcon = 0;
    }

    public void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default)
    {
        _cursor = Win32Icons.GetCursor(shape, custom, hotSpot);
        if (_hwnd != 0 && IsMouseOver())
        {
            User32.SetCursor(_cursor);
        }
    }

    private bool IsMouseOver()
    {
        if (User32.GetCapture() == _hwnd)
        {
            return true;
        }

        POINT p;
        return User32.GetCursorPos(&p) != 0 && User32.WindowFromPoint(p) == _hwnd;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Bounds and state reported by Windows
    // ---------------------------------------------------------------------------------------------------------

    private void UpdateClientSize()
    {
        if (_hwnd == 0)
        {
            return;
        }

        RECT client;
        if (User32.GetClientRect(_hwnd, &client) != 0 && client.Width > 0 && client.Height > 0)
        {
            _clientSize = new Size(client.Width, client.Height);
        }
    }

    /// <summary>The live bounds and state of the window, reported to the sink when they differ from the last known ones.</summary>
    private void ReportBoundsAndState()
    {
        if (_hwnd == 0)
        {
            return;
        }

        FormWindowState state = User32.IsIconic(_hwnd) != 0 ? FormWindowState.Minimized
            : User32.IsZoomed(_hwnd) != 0 ? FormWindowState.Maximized
            : FormWindowState.Normal;
        if (!IsPopup && state != _state && _visible)
        {
            _state = state;
            Sink.OnWindowStateChanged(state);
        }

        if (state == FormWindowState.Minimized || IsPopup)
        {
            // Popups are placed by the application only; minimized windows are at (-32000, -32000).
            UpdateResizeBorder();
            return;
        }

        RECT rect;
        if (User32.GetWindowRect(_hwnd, &rect) == 0)
        {
            return;
        }

        // The window is the visible frame: the form's bounds add the invisible margin around it, the margin of the state
        // reported above (maximized: outside the monitor on the four sides; the window covers the working area). An
        // unchanged window keeps the logical size (no rounding drift at fractional scales).
        bool maximized = state == FormWindowState.Maximized;
        Size window = new(rect.Width, rect.Height);
        Size logical = _bounds.Size;
        Padding margin = MarginFor(logical, _scale, maximized);
        Size device = NativeSize(logical);
        if (margin != _margin || window != new Size(Math.Max(1, device.Width - margin.Horizontal), Math.Max(1, device.Height - margin.Vertical)))
        {
            Padding normalMargin = maximized || _normalSize.IsEmpty ? Padding.Empty : MarginFor(_normalSize, _scale, maximized: false);
            Size normal = maximized || _normalSize.IsEmpty ? Size.Empty : NativeSize(_normalSize);
            if (!maximized && !_normalSize.IsEmpty && window == new Size(Math.Max(1, normal.Width - normalMargin.Horizontal), Math.Max(1, normal.Height - normalMargin.Vertical)))
            {
                // Restored (or back to the size it had): the size it had, not another one with the same frame.
                (logical, margin) = (_normalSize, normalMargin);
            }
            else
            {
                (logical, margin) = FormSizeOf(window, maximized, cover: maximized);
            }
        }

        if (!maximized)
        {
            _normalSize = logical;
        }


        _margin = margin;
        Rectangle bounds = _bounds;
        Point origin = new(rect.left - margin.Left, rect.top - margin.Top);
        if (origin != _nativeOrigin)
        {
            _nativeOrigin = origin;
            bounds.Location = Platform.Screens.ToLogical(origin);
        }

        bounds.Size = logical;
        if (bounds != _bounds)
        {
            _bounds = bounds;
            Sink.OnBoundsChanged(bounds);
        }

        UpdateResizeBorder();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Theme, drag and drop
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The DWM attributes of the window. DWMWA_USE_IMMERSIVE_DARK_MODE: the native parts (system menu, scroll
    ///  animations, the frame of the region mode) follow the color mode. DWMWA_WINDOW_CORNER_PREFERENCE =
    ///  DWMWCP_DONOTROUND and DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE (Windows 11; ignored before): WinForms-NT draws the
    ///  rounded corners and the border of the visible frame itself (theme metric Window.CornerRadius). DWM would round
    ///  and outline the bounds of the HWND (a maximized window's include the margin off screen), draw a second border
    ///  over the theme's in the BitBlt/region mode (web views), and it does not round layered windows at all: the
    ///  result would depend on the presenting mode.
    ///  DWMWA_SYSTEMBACKDROP_TYPE (Mica) is not used: a system backdrop needs a non-layered window whose client area
    ///  is extended into the frame and painted with transparent pixels where the backdrop shows, while the surfaces of
    ///  WinForms-NT are layered (per-pixel alpha for the margin and the corners) and opaque; the windows11 themes paint
    ///  a Mica-like caption color instead (see docs/ARCHITECTURE.md, Win32 backend).
    /// </summary>
    internal void ApplyDarkMode()
    {
        if (_hwnd == 0)
        {
            return;
        }

        int dark = Application.IsDarkModeEnabled ? 1 : 0;
        if (Dwmapi.DwmSetWindowAttribute(_hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(int)) < 0)
        {
            Dwmapi.DwmSetWindowAttribute(_hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, &dark, sizeof(int));
        }

        int corners = DWMWCP_DONOTROUND;
        Dwmapi.DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(int));
        uint border = DWMWA_COLOR_NONE;
        Dwmapi.DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, &border, sizeof(uint));
    }

    private void RegisterDropTarget()
    {
        if (Platform.OleInitialized)
        {
            _dropTarget = ComObjects.GetInterfacePointer<IComDropTarget>(new Win32DropTarget(this));
            if (Ole32.RegisterDragDrop(_hwnd, _dropTarget) >= 0)
            {
                return;
            }

            OleDataObjectReader.Release(_dropTarget);
            _dropTarget = 0;
        }

        // Without OLE: files dropped from Explorer (WM_DROPFILES).
        Shell32.DragAcceptFiles(_hwnd, 1);
    }

    /// <summary>The logical point of the form (its bounds' coordinates, margin included) of a physical screen point.</summary>
    internal Point ScreenToLogicalClient(Point screen)
    {
        Point p = ScreenToSurface(screen);
        return DesktopScaling.ToLogicalPoint(p.X, p.Y, _scale);
    }

    /// <summary>A physical screen point in device pixels of the surface: from the form's origin, the margin outside the HWND included.</summary>
    internal Point ScreenToSurface(Point screen)
    {
        POINT p = new(screen.X, screen.Y);
        User32.ScreenToClient(_hwnd, &p);
        return new Point(p.x + _margin.Left, p.y + _margin.Top);
    }

    /// <summary>The physical screen position of the surface's origin: the form's top-left corner, the margin before the HWND.</summary>
    internal Point SurfaceOriginOnScreen()
    {
        POINT p = default;
        User32.ClientToScreen(_hwnd, &p);
        return new Point(p.x - _margin.Left, p.y - _margin.Top);
    }

    /// <summary>The device pixels of the surface of a point of the HWND's client area (a window message's coordinates).</summary>
    private Point ClientToSurface(Point client) => new(client.X + _margin.Left, client.Y + _margin.Top);

    // ---------------------------------------------------------------------------------------------------------
    // Lifetime
    // ---------------------------------------------------------------------------------------------------------

    public void Dispose()
    {
        if (_hwnd != 0)
        {
            using (Platform.EnterCall())
            {
                _presenter?.Dispose();
                _presenter = null;
                _resizeBorder?.Dispose();
                EnableForeignOwner();
                User32.DestroyWindow(_hwnd);
            }
        }

        OnDestroyed();
    }

    /// <summary>The HWND is gone (destroyed by <see cref="Dispose"/>, or with its owner): release everything.</summary>
    private void OnDestroyed()
    {
        if (_hwnd != 0)
        {
            Platform.Unregister(_hwnd);
            _hwnd = 0;
        }

        _visible = false;
        _onGpu = false;
        _presenter?.Dispose();
        _presenter = null;
        _resizeBorder?.Dispose();
        _resizeBorder = null;
        OleDataObjectReader.Release(_dropTarget);
        _dropTarget = 0;
        if (_memDc != 0)
        {
            if (_dib != 0)
            {
                Gdi32.SelectObject(_memDc, _oldBitmap);
                Gdi32.DeleteObject(_dib);
            }

            Gdi32.DeleteDC(_memDc);
            _memDc = 0;
            _dib = 0;
            _dibBits = null;
        }

        DestroyIcons();
    }
}
