// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  The hosting of an <see cref="IPlatformWebView"/> on a control, shared by <see cref="WebBrowser"/> and the
///  <c>WebView2</c> control (System.Windows.Forms.WebView2): the view lifetime (created in the window of the control,
///  destroyed with it), the placement of the view on the control (bounds and visible region in the window, pushed after
///  every layout and paint round), and the focus hand-off between the form and the page.
/// </summary>
/// <remarks>
///  The owner forwards its <c>OnLocationChanged</c>, <c>OnSizeChanged</c>, <c>OnVisibleChanged</c>,
///  <c>OnParentChanged</c> (<see cref="SyncPlacement"/>), <c>Select</c>, <c>OnGotFocus</c> and <c>OnLostFocus</c>
///  overrides to the site, and subscribes the other engine events in the <c>attach</c> callback.
/// </remarks>
internal sealed class NTWebViewSite
{
    private static readonly List<NTWebViewSite> s_placed = [];

    private readonly Control _owner;
    private readonly Action<IPlatformWebView> _attach;
    private readonly Action<IPlatformWebView> _detach;
    private Rectangle _placedBounds;
    private Rectangle[]? _placedClip = [];
    private bool _placedVisible;
    private float _placedScale;
    private bool _placementValid;
    private WebViewFocusReason _focusReason;
    private bool _focusFromEngine;

    // An ancestor animates (docs/ANIMATIONS.md, native child views): the native view is hidden and its picture painted.
    private bool _snapshotMode;
    private Bitmap? _snapshot;
    private int _captureGeneration;

    /// <param name="owner">The control the view is placed on.</param>
    /// <param name="attach">Called when a view was created, before it is placed: add scripts, subscribe events.</param>
    /// <param name="detach">Called before the view is disposed: unsubscribe events.</param>
    public NTWebViewSite(Control owner, Action<IPlatformWebView> attach, Action<IPlatformWebView> detach)
    {
        _owner = owner;
        _attach = attach;
        _detach = detach;
    }

    /// <summary>The engine view, or <see langword="null"/> when the control is not shown or the platform has no engine.</summary>
    public IPlatformWebView? View { get; private set; }

    /// <summary>The window the view lives in.</summary>
    public IPlatformWindow? ViewWindow { get; private set; }

    /// <summary>Whether the control was shown on a platform without a web engine.</summary>
    public bool NoEngine { get; private set; }

    private static string? s_printedEngineError;

    /// <summary>
    ///  Why the platform gave no web engine view the last time it was asked (a missing library, with how to install it;
    ///  no display), or <see langword="null"/> when it did not say. Set by the backends.
    /// </summary>
    internal static string? EngineError { get; private set; }

    /// <summary>
    ///  A reason the user of the application can act on, which the controls show in place of their general text; set by
    ///  an engine host (WebKit's sandbox cannot start).
    /// </summary>
    internal static string? EngineNotice { get; set; }

    /// <summary>
    ///  The backend's web engine host gave no view: the reason is kept (<see cref="EngineError"/>, in the exception of
    ///  the WebView2 control) and printed once to the standard error.
    /// </summary>
    internal static void ReportEngineUnavailable(string? reason)
    {
        EngineError = reason;
        if (!string.IsNullOrEmpty(reason) && reason != s_printedEngineError)
        {
            s_printedEngineError = reason;
            Console.Error.WriteLine($"WinForms-NT: no web engine: {reason}");
        }
    }

    /// <summary>The window the control is in now (<see langword="null"/> when it has no handle or no top-level window).</summary>
    public IPlatformWindow? CurrentWindow => _owner.IsHandleCreated ? _owner.NTTopLevel?.Window : null;

    /// <summary>Whether the view lives in another window than the control (the control moved to another form).</summary>
    public bool IsInOtherWindow => View is not null && CurrentWindow != ViewWindow;

    /// <summary>
    ///  Creates the view in the window of the control (nothing when it exists, the control has no window, or the
    ///  platform has no engine: <see cref="NoEngine"/> is then set). Returns the view, or <see langword="null"/>.
    /// </summary>
    public IPlatformWebView? CreateView()
    {
        if (View is not null)
        {
            return View;
        }

        if (_owner.NTTopLevel is not { } topLevel)
        {
            return null;
        }

        IPlatformWebView? view = NTPlatform.Current.CreateWebView(topLevel.Window);
        if (view is null)
        {
            NoEngine = true;
            _owner.Invalidate();
            return null;
        }

        NoEngine = false;
        View = view;
        ViewWindow = topLevel.Window;
        view.GotFocus += OnViewGotFocus;
        view.FocusLeaving += OnViewFocusLeaving;
        if (view is IPlatformOffscreenWebView offscreen)
        {
            offscreen.FrameReady += OnViewFrameReady;
            offscreen.PageCursorChanged += OnViewCursorChanged;
            offscreen.PageCaretChanged += OnViewCaretChanged;
            offscreen.CompositionEnded += OnViewCompositionEnded;
            offscreen.PageToolTipChanged += OnViewToolTipChanged;
            offscreen.MenuRequested += OnViewMenuRequested;
            offscreen.ScriptDialogRequested += OnViewScriptDialogRequested;
        }

        _attach(view);

        s_placed.Add(this);
        _placementValid = false;
        SyncPlacement();
        return view;
    }

    /// <summary>Disposes the view (after the <c>detach</c> callback).</summary>
    public void DestroyView()
    {
        s_placed.Remove(this);
        if (View is not { } view)
        {
            return;
        }

        View = null;
        ViewWindow = null;
        view.GotFocus -= OnViewGotFocus;
        view.FocusLeaving -= OnViewFocusLeaving;
        if (view is IPlatformOffscreenWebView offscreen)
        {
            offscreen.FrameReady -= OnViewFrameReady;
            offscreen.PageCursorChanged -= OnViewCursorChanged;
            offscreen.PageCaretChanged -= OnViewCaretChanged;
            offscreen.CompositionEnded -= OnViewCompositionEnded;
            offscreen.PageToolTipChanged -= OnViewToolTipChanged;
            offscreen.MenuRequested -= OnViewMenuRequested;
            offscreen.ScriptDialogRequested -= OnViewScriptDialogRequested;
        }

        _toolTip?.Dispose();
        _toolTip = null;
        _detach(view);
        view.Dispose();
        _snapshotMode = false;
        _snapshot?.Dispose();
        _snapshot = null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Placement: bounds and visible region in the window
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Pushes the placement of every shown web view (after layout, scrolling, moves). Called by the window manager.</summary>
    public static void SyncPlacements()
    {
        for (int i = 0; i < s_placed.Count; i++)
        {
            s_placed[i].SyncPlacement();
        }
    }

    /// <summary>
    ///  The window <paramref name="window"/> changed its scale (it moved to a monitor of another density): its web views
    ///  are placed again now. Called by the window's sink from <c>OnScaleChanged</c>: on Win32 that is WM_DPICHANGED,
    ///  which arrives while the user drags the window to the other monitor, inside the modal move loop of Windows where
    ///  the layout and paint round (<see cref="SyncPlacements"/>) does not run, and the native view would keep its old
    ///  pixel bounds until the mouse is released.
    /// </summary>
    public static void OnScaleChanged(IPlatformWindow window)
    {
        for (int i = 0; i < s_placed.Count; i++)
        {
            if (s_placed[i].ViewWindow == window)
            {
                s_placed[i].SyncPlacement();
            }
        }
    }

    /// <summary>The bounds of the view in the window (surface coordinates).</summary>
    public Rectangle ViewBounds => new(_owner.NTClientOriginOnSurface, _owner.ClientSize);

    /// <summary>
    ///  Computes the bounds and the visible region of the control and gives them to the view when they changed, or when
    ///  the scale of the window changed.
    /// </summary>
    public void SyncPlacement()
    {
        if (View is not { } view)
        {
            return;
        }

        // The hosts convert the bounds and the region to native units (device pixels, X11 or Win32 window coordinates)
        // with the scale of the window when they receive them. A scale change keeps the logical values (the layout is
        // in logical units), so a cache of the logical values alone would never give them again: the native view kept
        // its old pixel size and position (on Win32, after a move to a monitor of another DPI, the page covered part
        // of the controls above it and left the rest of the control empty).
        float scale = ViewWindow?.Scale ?? 1f;
        bool rescaled = scale != _placedScale;
        Rectangle bounds = ViewBounds;
        bool visible = _owner.NTIsVisibleOnScreen && _owner.NTTopLevel is { } topLevel && topLevel.Window.Visible;
        UpdateSnapshotMode(view, visible && !IsOffscreen && Animation.NTControlVisual.IsTransformedForNativeViews(_owner));
        if (_snapshotMode)
        {
            // The native view cannot follow the transform: hidden, its picture is painted in the layer instead.
            visible = false;
        }

        Rectangle[]? clip = visible ? ComputeVisibleRegion(bounds) : [];

        _placedScale = scale;
        if (!_placementValid || rescaled || bounds != _placedBounds)
        {
            _placedBounds = bounds;
            view.SetBounds(bounds);
        }

        if (!_placementValid || rescaled || !SameRegion(clip, _placedClip))
        {
            _placedClip = clip;
            view.SetClip(clip);
        }

        if (!_placementValid || visible != _placedVisible)
        {
            _placedVisible = visible;
            view.SetVisible(visible);
        }

        _placementValid = true;
    }

    /// <summary>
    ///  The visible part of <paramref name="bounds"/>: clipped by the client areas of the ancestors, minus the visible
    ///  controls above the control or above one of its ancestors. <see langword="null"/> when everything is visible.
    /// </summary>
    private Rectangle[]? ComputeVisibleRegion(Rectangle bounds)
    {
        Rectangle visible = bounds;
        for (Control? parent = _owner.ParentInternal; parent is not null && !visible.IsEmpty; parent = parent.ParentInternal)
        {
            visible.Intersect(new Rectangle(parent.NTClientOriginOnSurface, parent.ClientSize));
        }

        if (visible.IsEmpty)
        {
            return [];
        }

        List<Rectangle> region = [visible];
        for (Control child = _owner; child.ParentInternal is { } parent; child = parent)
        {
            // Child windows (error provider icons...) are painted above all the children.
            if (parent.NTChildWindows is { } childWindows)
            {
                foreach (Control window in childWindows)
                {
                    if (window.Visible)
                    {
                        Subtract(region, new Rectangle(window.NTWindowOriginOnSurface, window.Size));
                    }
                }
            }

            // Controls[0] is the top of the z-order: the siblings before the child are above it.
            Control.ControlCollection siblings = parent.Controls;
            for (int i = 0; i < siblings.Count; i++)
            {
                Control sibling = siblings[i];
                if (sibling == child)
                {
                    break;
                }

                if (sibling.Visible)
                {
                    Subtract(region, new Rectangle(sibling.NTWindowOriginOnSurface, sibling.Size));
                }
            }
        }

        if (region.Count == 1 && region[0] == bounds)
        {
            return null;
        }

        return [.. region];
    }

    /// <summary>Removes <paramref name="hole"/> from a region made of disjoint rectangles.</summary>
    private static void Subtract(List<Rectangle> region, Rectangle hole)
    {
        for (int i = region.Count - 1; i >= 0; i--)
        {
            Rectangle r = region[i];
            if (!r.IntersectsWith(hole))
            {
                continue;
            }

            region.RemoveAt(i);
            Rectangle h = Rectangle.Intersect(r, hole);
            if (h.Top > r.Top)
            {
                region.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, h.Top));
            }

            if (h.Bottom < r.Bottom)
            {
                region.Add(Rectangle.FromLTRB(r.Left, h.Bottom, r.Right, r.Bottom));
            }

            if (h.Left > r.Left)
            {
                region.Add(Rectangle.FromLTRB(r.Left, h.Top, h.Left, h.Bottom));
            }

            if (h.Right < r.Right)
            {
                region.Add(Rectangle.FromLTRB(h.Right, h.Top, r.Right, h.Bottom));
            }
        }
    }

    private static bool SameRegion(Rectangle[]? a, Rectangle[]? b)
        => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    // ---------------------------------------------------------------------------------------------------------
    // Animated ancestors: the picture of the view instead of the native view
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether the native view is hidden and its picture painted (an ancestor animates).</summary>
    public bool IsShowingSnapshot => _snapshotMode;

    /// <summary>The picture of the view painted while an ancestor animates (the last one taken).</summary>
    internal Bitmap? Snapshot => _snapshot;

    /// <summary>
    ///  Enters or leaves the snapshot mode. Entering asks the engine for a picture of the view (before the view is
    ///  hidden); until it arrives, the last picture (from an earlier animation) or the background is painted.
    /// </summary>
    private void UpdateSnapshotMode(IPlatformWebView view, bool snapshot)
    {
        if (snapshot == _snapshotMode)
        {
            return;
        }

        _snapshotMode = snapshot;
        int generation = ++_captureGeneration;
        if (snapshot)
        {
            Task<Bitmap?> capture;
            try
            {
                capture = view.CaptureAsync();
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                capture = Task.FromResult<Bitmap?>(null);
            }

            if (capture.IsCompleted)
            {
                OnCaptured(capture, generation);
            }
            else
            {
                capture.ContinueWith(t => NTDispatcher.Post(() => OnCaptured(t, generation)), TaskScheduler.Default);
            }
        }

        _owner.Invalidate();
    }

    private void OnCaptured(Task<Bitmap?> capture, int generation)
    {
        Bitmap? picture = capture.IsCompletedSuccessfully ? capture.Result : null;
        if (picture is null || View is null)
        {
            picture?.Dispose();
            return;
        }

        _snapshot?.Dispose();
        _snapshot = picture;
        if (generation == _captureGeneration && _snapshotMode)
        {
            _owner.Invalidate();
        }
    }

    /// <summary>
    ///  Animated ancestors and windows changed (an animation started or ended): the web views take their picture and
    ///  hide, or show again.
    /// </summary>
    internal static void OnAnimationsChanged()
    {
        if (s_placed.Count > 0)
        {
            SyncPlacements();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Offscreen engines: the control paints the frames and forwards the input
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether the view renders offscreen (<see cref="IPlatformOffscreenWebView"/>): the owner paints it and forwards the input.</summary>
    public bool IsOffscreen => View is IPlatformOffscreenWebView;

    private void OnViewFrameReady(object? sender, EventArgs e) => _owner.Invalidate();

    /// <summary>The cursor of the page, which the owner has unless the application set one (<c>DefaultCursor</c>).</summary>
    public Cursor? PageCursor => (View as IPlatformOffscreenWebView)?.PageCursor;

    private void OnViewCursorChanged(object? sender, EventArgs e) => _owner.NTRefreshCursor();

    private ToolTip? _toolTip;

    private void OnViewToolTipChanged(object? sender, EventArgs e)
    {
        string? text = (View as IPlatformOffscreenWebView)?.PageToolTip;
        if (string.IsNullOrEmpty(text))
        {
            _toolTip?.Hide(_owner);
            return;
        }

        // Below the pointer, as Windows places tooltips. The engine waited for the pointer to rest.
        Point location = _owner.PointToClient(Control.MousePosition);
        location.Offset(0, 20);
        _toolTip ??= new ToolTip();
        _toolTip.Show(text, _owner, location);
    }

    /// <summary>
    ///  A menu of the page, as a <see cref="ContextMenuStrip"/>. Shown after the engine's event: the menu runs the form's
    ///  events, and the page may be closed by them.
    /// </summary>
    private void OnViewMenuRequested(object? sender, WebViewMenuEventArgs e)
        => NTDispatcher.Post(() =>
        {
            if (View != sender || !_owner.IsHandleCreated || !_owner.Visible)
            {
                e.Choose(-1);
                return;
            }

            ShowMenu(e);
        });

    private void ShowMenu(WebViewMenuEventArgs e)
    {
        ContextMenuStrip menu = new() { ShowImageMargin = false, ShowCheckMargin = e.Items.Any(i => i.Checked) };
        ToolStripMenuItem? selected = null;
        for (int i = 0; i < e.Items.Count; i++)
        {
            WebViewMenuItem item = e.Items[i];
            if (item.IsSeparator)
            {
                menu.Items.Add(new ToolStripSeparator());
                continue;
            }

            int index = i;
            ToolStripMenuItem entry = new(item.Text) { Enabled = item.Enabled && !item.IsHeader, Checked = item.Checked };
            entry.Click += (_, _) => e.Choose(index);
            menu.Items.Add(entry);
            selected ??= item.Checked ? entry : null;
        }

        menu.MinimumSize = new Size(e.Bounds.Width, 0);

        // The click of an item comes after the menu closed.
        menu.Closed += (_, _) => NTDispatcher.Post(() =>
        {
            e.Choose(-1);
            menu.Dispose();
        });
        menu.Show(_owner, e.Bounds.IsEmpty ? e.Bounds.Location : new Point(e.Bounds.Left, e.Bounds.Bottom));
        selected?.Select();
    }

    /// <summary>Whether a dialog of the page is open: its scripts wait for the answer, so a script of the application can't run.</summary>
    internal bool ScriptDialogOpen { get; private set; }

    /// <summary><c>alert</c>, <c>confirm</c> and <c>prompt</c> of the page, after the engine's event. The page waits for the answer.</summary>
    private void OnViewScriptDialogRequested(object? sender, WebViewScriptDialogEventArgs e)
        => NTDispatcher.Post(() =>
        {
            bool accepted = false;
            string text = string.Empty;
            try
            {
                if (View == sender && _owner.IsHandleCreated)
                {
                    ScriptDialogOpen = true;
                    accepted = NTWebScriptDialog.Show(_owner, e, out text);
                }
            }
            finally
            {
                ScriptDialogOpen = false;
                e.Complete(accepted, text);
            }
        });

    /// <summary>
    ///  The owner's <c>OnPaint</c>: paints the last frame of an offscreen view, or the picture of a native view while an
    ///  ancestor animates. Returns whether it painted one.
    /// </summary>
    public bool PaintOffscreen(Graphics graphics)
    {
        if (View is IPlatformOffscreenWebView offscreen)
        {
            return offscreen.PaintFrame(graphics, _owner.ClientRectangle);
        }

        if (_snapshotMode && _snapshot is { } snapshot)
        {
            InterpolationMode interpolation = graphics.InterpolationMode;
            graphics.InterpolationMode = snapshot.Size == _owner.ClientSize ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
            graphics.DrawImage(snapshot, _owner.ClientRectangle);
            graphics.InterpolationMode = interpolation;
            return true;
        }

        return false;
    }

    /// <summary>The owner's mouse events (<c>OnMouseMove</c>, <c>OnMouseDown</c>...) for an offscreen view.</summary>
    public void OnOwnerMouse(WebViewMouseKind kind, MouseEventArgs? e)
    {
        if (View is not IPlatformOffscreenWebView offscreen)
        {
            return;
        }

        if (kind == WebViewMouseKind.Down && !_owner.Focused && _owner.CanFocus)
        {
            // A click in the page focuses the control (and the page).
            _owner.Focus();
        }

        Point location = e?.Location ?? _owner.PointToClient(Control.MousePosition);
        offscreen.SendMouse(kind, location, e?.Button ?? MouseButtons.None, e?.Clicks ?? 0, e?.Delta ?? 0, Control.ModifierKeys);
    }

    /// <summary>The owner's <c>IsInputKey</c>: an offscreen page takes every key (Tab and arrows too; Tab past its last element moves on).</summary>
    public bool IsOwnerInputKey(Keys keyData) => IsOffscreen && (keyData & Keys.Alt) == 0;

    /// <summary>The owner's <c>OnKeyDown</c>/<c>OnKeyUp</c> for an offscreen view (after the form's shortcuts).</summary>
    public void OnOwnerKey(KeyEventArgs e, bool down)
    {
        if (View is IPlatformOffscreenWebView offscreen && !e.Handled)
        {
            offscreen.SendKey(e.KeyData, down);
            e.Handled = true;
        }
    }

    /// <summary>The owner's <c>OnKeyPress</c> for an offscreen view: the typed character.</summary>
    public void OnOwnerKeyPress(KeyPressEventArgs e)
    {
        if (View is IPlatformOffscreenWebView offscreen && !e.Handled && !char.IsControl(e.KeyChar))
        {
            if (!_dropsComposition)
            {
                offscreen.SendCharacter(e.KeyChar, Control.ModifierKeys);
            }

            e.Handled = true;
        }
    }

    /// <summary>The owner's <see cref="Control.NTOnTextComposition"/> for an offscreen view.</summary>
    public void OnOwnerComposition(string text, int cursor)
    {
        if (View is IPlatformOffscreenWebView offscreen && !_dropsComposition)
        {
            offscreen.SendComposition(text, cursor);
        }
    }

    // The windows of the input method open at the page's caret.
    private void OnViewCaretChanged(object? sender, EventArgs e)
    {
        if (View is IPlatformOffscreenWebView offscreen && _owner is { Focused: true, IsHandleCreated: true, NTTopLevel: { } window })
        {
            window.UpdateTextInputArea(_owner.NTClientToSurface(offscreen.PageCaret));
        }
    }

    // The page keeps what it showed: what the input method now commits is there already.
    private void OnViewCompositionEnded(object? sender, EventArgs e)
    {
        _dropsComposition = true;
        try
        {
            _owner.NTCompleteComposition();
        }
        finally
        {
            _dropsComposition = false;
        }
    }

    private bool _dropsComposition;

    // ---------------------------------------------------------------------------------------------------------
    // Focus
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The owner's <c>Select(directed, forward)</c>: remembers how the focus comes (Tab, Shift+Tab, code).</summary>
    public void OnSelect(bool directed, bool forward)
        => _focusReason = directed ? (forward ? WebViewFocusReason.Next : WebViewFocusReason.Previous) : WebViewFocusReason.Programmatic;

    /// <summary>The owner got the focus: the view gets it too (its first or last element for Tab and Shift+Tab).</summary>
    public void OnOwnerGotFocus()
    {
        WebViewFocusReason reason = _focusReason;
        _focusReason = WebViewFocusReason.Programmatic;
        if (!_focusFromEngine && View is { } view && !view.HasFocus)
        {
            view.Focus(reason);
        }
    }

    /// <summary>The owner lost the focus to another control of the form: the keys go to the form again.</summary>
    public void OnOwnerLostFocus()
    {
        if (View is { } view && view.HasFocus)
        {
            view.ReleaseFocus();
        }
    }

    private void OnViewGotFocus(object? sender, EventArgs e)
    {
        // The user clicked in the page: the control becomes the focused control of the form.
        if (NTWindowManager.FocusedControl == _owner || !_owner.CanFocus)
        {
            return;
        }

        _focusFromEngine = true;
        try
        {
            _owner.Focus();
        }
        finally
        {
            _focusFromEngine = false;
        }
    }

    private void OnViewFocusLeaving(object? sender, WebViewFocusLeavingEventArgs e)
    {
        // Tab past the last element of the page: the next control of the form, as IOleControlSite.TranslateAccelerator.
        Control root = _owner;
        while (root.ParentInternal is { } parent)
        {
            root = parent;
        }

        if (!root.SelectNextControl(_owner, e.Forward, tabStopOnly: true, nested: true, wrap: true))
        {
            View?.Focus(e.Forward ? WebViewFocusReason.Next : WebViewFocusReason.Previous);
        }
    }
}
