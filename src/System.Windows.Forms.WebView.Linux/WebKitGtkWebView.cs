// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  <see cref="IPlatformOffscreenWebView"/> on WebKitGTK 4.1 (GTK 3): the web view lives in a GTK offscreen window
///  (<see cref="WebKitGtkFrameWindow"/>). The window's damage is copied (cairo) into a bitmap that the control paints, and
///  the control's mouse and keyboard input is replayed as GDK events. It works the same on X11, XWayland and Wayland. GTK
///  runs on the UI thread: the host platform's event loop dispatches its events (<see cref="WebKitGtk.Pump"/>). The
///  engine part (navigation, script, events) is <see cref="WebKitWebViewBase"/>.
/// </summary>
/// <remarks>
///  The view has the control's size in device pixels, and WebKit's zoom is <see cref="IPlatformWebView.ZoomFactor"/> times
///  the scale of the window, so that CSS pixels are logical units.
/// </remarks>
public sealed unsafe partial class WebKitGtkWebView : WebKitWebViewBase, IPlatformOffscreenWebView
{
    // GdkEventType
    private const int MotionNotify = 3;
    private const int ButtonPress = 4;
    private const int DoubleButtonPress = 5;
    private const int TripleButtonPress = 6;
    private const int ButtonRelease = 7;
    private const int KeyPress = 8;
    private const int KeyRelease = 9;
    private const int EnterNotify = 10;
    private const int LeaveNotify = 11;
    private const int FocusChange = 12;
    private const int Scroll = 31;

    private readonly IPlatformWindow _host;
    private nint _window;
    private Size _size = new(1, 1);
    private Bitmap? _frame;
    private Rectangle _damage;
    private uint _copySource;
    private bool _focused;
    private bool _inside;
    private MouseButtons _buttons;
    private Point _pointer;
    private bool _menuFromKeyboard = true;
    private char _highSurrogate;
    private readonly WebKitInputMethod _inputMethod;

    internal WebKitGtkWebView(IPlatformWindow host, nint context)
    {
        _host = host;
        nint webView = WebKitNative.WebViewNew(context);
        InitializeView(webView);
        nint self = GCHandle.ToIntPtr(_self);
        GObject.Connect(_webView, "show-option-menu", (nint)(delegate* unmanaged<nint, nint, nint, int*, nint, int>)&OnShowOptionMenu, self);
        GObject.Connect(_webView, "query-tooltip", (nint)(delegate* unmanaged<nint, int, int, int, nint, nint, int>)&OnQueryTooltip, self);
        GObject.Connect(_webView, "notify::has-tooltip", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnHasTooltipChanged, self);

        // The Web Inspector opens in a window of its own: attached, it would be inside the offscreen window.
        GObject.Connect(WebKitNative.GetInspector(_webView), "attach", (nint)(delegate* unmanaged<nint, nint, int>)&OnInspectorAttach, self);

        _inputMethod = new WebKitInputMethod(webView, OnPageCaret, () => CompositionEnded?.Invoke(this, EventArgs.Empty));

        _window = WebKitGtkFrameWindow.Create(webView);
        GObject.Connect(_window, "damage-event", (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnDamage, self);
        SetBounds(new Rectangle(0, 0, 1, 1));
        WebKitGtkFrameWindow.Show(_window);
    }

    private static WebKitGtkWebView? View(nint data) => From(data) as WebKitGtkWebView;

    // -----------------------------------------------------------------------------------------------------------
    // Frames
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>Raised on the UI thread when a new frame was copied.</summary>
    public event EventHandler? FrameReady;

    [UnmanagedCallersOnly]
    private static int OnDamage(nint widget, nint expose, nint data)
    {
        if (View(data) is { } self)
        {
            // GdkEventExpose: type, window, send_event, then the area (GdkRectangle) at offset 20.
            int* area = (int*)(expose + 20);
            Rectangle damage = new(area[0], area[1], area[2], area[3]);
            self._damage = self._damage.IsEmpty ? damage : Rectangle.Union(self._damage, damage);
            if (self._copySource == 0)
            {
                self._copySource = GLib.IdleAdd(GLib.PriorityAfterRedraw, (nint)(delegate* unmanaged<nint, int>)&OnCopyFrame, data, 0);
            }
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static int OnCopyFrame(nint data)
    {
        if (View(data) is { } self)
        {
            self._copySource = 0;
            Guard(() =>
            {
                if (self.CopyFrame())
                {
                    self.FrameReady?.Invoke(self, EventArgs.Empty);
                }
            });
        }

        return 0;
    }

    private bool CopyFrame()
    {
        nint surface = WebKitGtkFrameWindow.GetSurface(_window);
        if (surface == 0)
        {
            return false;
        }

        if (_frame is null || _frame.Size != _size)
        {
            _frame?.Dispose();
            _frame = new Bitmap(_size.Width, _size.Height, PixelFormat.Format32bppPArgb);
            _damage = new Rectangle(Point.Empty, _size);
        }

        Rectangle damage = Rectangle.Intersect(_damage, new Rectangle(Point.Empty, _size));
        _damage = Rectangle.Empty;
        if (damage.IsEmpty)
        {
            return false;
        }

        CopySurface(surface, _frame, damage);
        return true;
    }

    /// <summary>Copies <paramref name="area"/> of a cairo surface into the same place of <paramref name="bitmap"/>.</summary>
    private static void CopySurface(nint surface, Bitmap bitmap, Rectangle area)
    {
        BitmapData bits = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            nint target = Cairo.ImageSurfaceCreateForData(bits.Scan0, Cairo.FormatArgb32, bitmap.Width, bitmap.Height, bits.Stride);
            nint cr = Cairo.Create(target);
            Cairo.SetOperator(cr, Cairo.OperatorSource);
            Cairo.Rectangle(cr, area.X, area.Y, area.Width, area.Height);
            Cairo.Clip(cr);
            Cairo.SetSourceSurface(cr, surface, 0, 0);
            Cairo.Paint(cr);
            Cairo.Destroy(cr);
            Cairo.SurfaceFlush(target);
            Cairo.SurfaceDestroy(target);
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
    }

    public bool PaintFrame(Graphics graphics, Rectangle destination)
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

    // -----------------------------------------------------------------------------------------------------------
    // Placement and focus
    // -----------------------------------------------------------------------------------------------------------

    public override void SetBounds(Rectangle bounds)
    {
        double scale = Math.Max(1, _host.Scale);
        if (scale != _scale)
        {
            SetScale(scale);
        }

        Size size = new(Math.Max(1, (int)Math.Round(bounds.Width * scale)), Math.Max(1, (int)Math.Round(bounds.Height * scale)));
        if (size != _size)
        {
            _size = size;
            Gtk.WidgetSetSizeRequest(_webView, size.Width, size.Height);
            Gtk.WindowResize(_window, size.Width, size.Height);
        }
    }

    public override void SetClip(Rectangle[]? visibleRegion)
    {
        // The control paints the frames: what covers it is painted above them.
    }

    public override void SetVisible(bool visible)
    {
        if (visible)
        {
            WebKitGtkFrameWindow.Show(_window);
            SendFocus(_focused);
        }
        else
        {
            Gtk.WidgetHide(_window);
        }
    }

    public override void Focus(WebViewFocusReason reason)
    {
        _focused = true;
        Gtk.WidgetGrabFocus(_webView);
        SendFocus(true);
        if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
        {
            _ = ExecuteScriptAsync(script);
        }
    }

    public override bool HasFocus => _focused;

    public override void ReleaseFocus()
    {
        _focused = false;
        SendFocus(false);
    }

    /// <summary>The offscreen window gets the focus change that WebKit watches (is-active, has-toplevel-focus).</summary>
    private void SendFocus(bool focused)
    {
        nint window = Gtk.WidgetGetWindow(_window);
        if (window != 0)
        {
            // GdkEventFocus: in 18.
            nint gdkEvent = NewEvent(FocusChange, window, pointer: false);
            *(short*)(gdkEvent + 18) = (short)(focused ? 1 : 0);
            Dispatch(gdkEvent);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Input
    // -----------------------------------------------------------------------------------------------------------

    private static uint Time => (uint)Environment.TickCount;

    public void SendMouse(WebViewMouseKind kind, Point location, MouseButtons button, int clicks, int delta, Keys modifiers)
    {
        nint window = _disposed ? 0 : Gtk.WidgetGetWindow(_webView);
        if (window == 0)
        {
            return;
        }

        double x = location.X * _scale;
        double y = location.Y * _scale;
        uint state = GdkInput.State(modifiers, _buttons);
        _pointer = location;
        if (!_inside && kind != WebViewMouseKind.Leave)
        {
            _inside = true;
            SendCrossing(EnterNotify, window, x, y, state);
        }

        switch (kind)
        {
            case WebViewMouseKind.Down:
                _menuFromKeyboard = false;
                SendButton(ButtonPress, window, x, y, state, GdkInput.Button(button));
                if (clicks is 2 or 3)
                {
                    SendButton(clicks == 2 ? DoubleButtonPress : TripleButtonPress, window, x, y, state, GdkInput.Button(button));
                }

                _buttons |= button;
                break;
            case WebViewMouseKind.Up:
                SendButton(ButtonRelease, window, x, y, state, GdkInput.Button(button));
                _buttons &= ~button;
                break;
            case WebViewMouseKind.Move:
            {
                // GdkEventMotion: time 20, x 24, y 32, axes 40, state 48, is_hint 52, device 56, x_root 64, y_root 72.
                nint gdkEvent = NewEvent(MotionNotify, window, pointer: true);
                WritePosition(gdkEvent, x, y);
                *(uint*)(gdkEvent + 48) = state;
                *(double*)(gdkEvent + 64) = x;
                *(double*)(gdkEvent + 72) = y;
                Dispatch(gdkEvent);
                break;
            }

            case WebViewMouseKind.Wheel:
            case WebViewMouseKind.HorizontalWheel:
            {
                // GdkEventScroll: time 20, x 24, y 32, state 40, direction 44 (4: smooth), device 48, x_root 56, y_root 64,
                // delta_x 72, delta_y 80. A wheel notch is 1; positive is right and down, a Windows Forms delta right and up.
                nint gdkEvent = NewEvent(Scroll, window, pointer: true);
                WritePosition(gdkEvent, x, y);
                *(uint*)(gdkEvent + 40) = state;
                *(int*)(gdkEvent + 44) = 4;
                *(double*)(gdkEvent + 56) = x;
                *(double*)(gdkEvent + 64) = y;
                *(double*)(gdkEvent + 72) = kind == WebViewMouseKind.HorizontalWheel ? delta / 120.0 : 0;
                *(double*)(gdkEvent + 80) = kind == WebViewMouseKind.Wheel ? -delta / 120.0 : 0;
                Dispatch(gdkEvent);
                break;
            }

            case WebViewMouseKind.Leave:
                _inside = false;
                SetToolTip(null);
                SendCrossing(LeaveNotify, window, x, y, state);
                break;
        }
    }

    private static void SendButton(int type, nint window, double x, double y, uint state, uint button)
    {
        if (button == 0)
        {
            return;
        }

        // GdkEventButton: time 20, x 24, y 32, axes 40, state 48, button 52, device 56, x_root 64, y_root 72.
        nint gdkEvent = NewEvent(type, window, pointer: true);
        WritePosition(gdkEvent, x, y);
        *(uint*)(gdkEvent + 48) = state;
        *(uint*)(gdkEvent + 52) = button;
        *(double*)(gdkEvent + 64) = x;
        *(double*)(gdkEvent + 72) = y;
        Dispatch(gdkEvent);
    }

    private static void SendCrossing(int type, nint window, double x, double y, uint state)
    {
        // GdkEventCrossing: time 32, x 40, y 48, x_root 56, y_root 64, mode 72, detail 76 (3: nonlinear), focus 80, state 84.
        nint gdkEvent = NewEvent(type, window, pointer: true);
        *(uint*)(gdkEvent + 32) = Time;
        *(double*)(gdkEvent + 40) = x;
        *(double*)(gdkEvent + 48) = y;
        *(double*)(gdkEvent + 56) = x;
        *(double*)(gdkEvent + 64) = y;
        *(int*)(gdkEvent + 76) = 3;
        *(uint*)(gdkEvent + 84) = state;
        Dispatch(gdkEvent);
    }

    private static void WritePosition(nint gdkEvent, double x, double y)
    {
        *(uint*)(gdkEvent + 20) = Time;
        *(double*)(gdkEvent + 24) = x;
        *(double*)(gdkEvent + 32) = y;
    }

    private static nint NewEvent(int type, nint window, bool pointer)
    {
        nint gdkEvent = Gtk.GdkEventNew(type);

        // GdkEventAny: type, window (a reference the event owns), send_event.
        *(nint*)(gdkEvent + 8) = GObject.Ref(window);
        *(sbyte*)(gdkEvent + 16) = 1;
        nint seat = Gtk.GdkDisplayGetDefaultSeat(Gtk.GdkDisplayGetDefault());
        nint device = pointer ? Gtk.GdkSeatGetPointer(seat) : Gtk.GdkSeatGetKeyboard(seat);
        Gtk.GdkEventSetDevice(gdkEvent, device);
        Gtk.GdkEventSetSourceDevice(gdkEvent, device);
        return gdkEvent;
    }

    private static void Dispatch(nint gdkEvent)
    {
        Gtk.MainDoEvent(gdkEvent);
        Gtk.GdkEventFree(gdkEvent);
    }

    public void SendComposition(string text, int cursor)
    {
        if (!_disposed)
        {
            _inputMethod.Compose(text, cursor);
        }
    }

    public Rectangle PageCaret { get; private set; }

    public event EventHandler? PageCaretChanged;

    public event EventHandler? CompositionEnded;

    private void OnPageCaret(Rectangle caret)
    {
        float scale = (float)Math.Max(1, _host.Scale);
        PageCaret = new Rectangle(DesktopScaling.ToLogicalPoint(caret.X, caret.Y, scale), DesktopScaling.ToLogicalSize(caret.Size, scale));
        PageCaretChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SendKey(Keys keyData, bool down)
    {
        _inputMethod.End();
        uint keyValue = GdkInput.KeyValue(keyData);
        if (keyValue != 0)
        {
            _menuFromKeyboard = true;
            SendKeyEvent(down ? KeyPress : KeyRelease, keyValue, GdkInput.State(keyData), null);
        }
    }

    public void SendCharacter(char character, Keys modifiers)
    {
        if (_inputMethod.Append(character))
        {
            return;
        }

        if (char.IsHighSurrogate(character))
        {
            _highSurrogate = character;
            return;
        }

        int codePoint = char.IsLowSurrogate(character) && _highSurrogate != 0 ? char.ConvertToUtf32(_highSurrogate, character) : character;
        _highSurrogate = '\0';
        if (char.IsSurrogate(character) && codePoint == character)
        {
            return;
        }

        uint keyValue = GdkInput.CharacterKeyValue(codePoint);
        uint state = GdkInput.State(modifiers & Keys.Shift);
        string text = char.ConvertFromUtf32(codePoint);
        SendKeyEvent(KeyPress, keyValue, state, text);
        SendKeyEvent(KeyRelease, keyValue, state, text);
    }

    private void SendKeyEvent(int type, uint keyValue, uint state, string? text)
    {
        nint window = _disposed ? 0 : Gtk.WidgetGetWindow(_webView);
        if (window == 0)
        {
            return;
        }

        // GdkEventKey: time 20, state 24, keyval 28, length 32, string 40, hardware_keycode 48, group 50.
        nint gdkEvent = NewEvent(type, window, pointer: false);
        *(uint*)(gdkEvent + 20) = Time;
        *(uint*)(gdkEvent + 24) = state;
        *(uint*)(gdkEvent + 28) = keyValue;
        if (text is not null)
        {
            *(nint*)(gdkEvent + 40) = GLib.StrDup(text);
            *(int*)(gdkEvent + 32) = Encoding.UTF8.GetByteCount(text);
        }

        nint keys = 0;
        int count = 0;
        if (Gtk.GdkKeymapGetEntriesForKeyval(Gtk.GdkKeymapGetForDisplay(Gtk.GdkDisplayGetDefault()), keyValue, &keys, &count) && count > 0)
        {
            // GdkKeymapKey: keycode, group, level.
            *(ushort*)(gdkEvent + 48) = (ushort)*(uint*)keys;
            *(byte*)(gdkEvent + 50) = (byte)*(int*)(keys + 4);
        }

        GLib.Free(keys);
        Dispatch(gdkEvent);
    }

    // -----------------------------------------------------------------------------------------------------------
    // What the page shows outside of itself: cursor, tooltip, menus, dialogs (the control shows them)
    // -----------------------------------------------------------------------------------------------------------

    public Cursor? PageCursor { get; private set; }

    public event EventHandler? PageCursorChanged;

    private protected override void OnPointerTarget(bool link, bool editable)
    {
        Cursor? cursor = link ? Cursors.Hand : editable ? Cursors.IBeam : null;
        if (cursor != PageCursor)
        {
            PageCursor = cursor;
            PageCursorChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string? PageToolTip { get; private set; }

    public event EventHandler? PageToolTipChanged;

    private void SetToolTip(string? text)
    {
        if (text != PageToolTip)
        {
            PageToolTip = text;
            PageToolTipChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The pointer rests on an element with a tooltip: GTK asks for it, and would open it at the offscreen window's place on the screen.</summary>
    [UnmanagedCallersOnly]
    private static int OnQueryTooltip(nint webView, int x, int y, int keyboard, nint tooltip, nint data)
    {
        GObject.SignalStopEmissionByName(webView, "query-tooltip");
        if (View(data) is { } self)
        {
            Guard(self.QueryToolTip);
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static void OnHasTooltipChanged(nint webView, nint spec, nint data)
    {
        if (View(data) is { } self && !Gtk.WidgetGetHasTooltip(webView))
        {
            Guard(() => self.SetToolTip(null));
        }
    }

    public event EventHandler<WebViewMenuEventArgs>? MenuRequested;

    private protected override Point ContextMenuLocation => _menuFromKeyboard ? new Point(-1, -1) : _pointer;

    private protected override void ShowContextMenu(nint menu, nint hitTest, Point location)
    {
        string? link = Marshal.PtrToStringUTF8(WebKitNative.HitTestResultGetLinkUri(hitTest));
        string? image = Marshal.PtrToStringUTF8(WebKitNative.HitTestResultGetImageUri(hitTest));
        List<WebViewMenuItem> items = [];
        List<Action?> actions = [];
        foreach (nint item in GLib.ListItems(WebKitNative.ContextMenuGetItems(menu)))
        {
            if (WebKitNative.ContextMenuItemIsSeparator(item))
            {
                if (items.Count > 0 && !items[^1].IsSeparator)
                {
                    items.Add(new WebViewMenuItem(string.Empty, IsSeparator: true));
                    actions.Add(null);
                }

                continue;
            }

            // The items of WebKit's own menu only work inside it: what this host can do itself is offered.
            nint gtkAction = WebKitNative.ContextMenuItemGetAction(item);
            if (gtkAction != 0 && ContextMenuAction(WebKitNative.ContextMenuItemGetStockAction(item), link, image) is { } action)
            {
                string label = Marshal.PtrToStringUTF8(Gtk.ActionGetLabel(gtkAction)) ?? string.Empty;
                items.Add(new WebViewMenuItem(label.Replace("&", "&&", StringComparison.Ordinal).Replace('_', '&'), Gtk.ActionGetSensitive(gtkAction)));
                actions.Add(action);
            }
        }

        while (items.Count > 0 && items[^1].IsSeparator)
        {
            items.RemoveAt(items.Count - 1);
        }

        if (items.Count == 0)
        {
            return;
        }

        Point point = location.X == -1 ? new Point((int)(_size.Width / _scale / 2), (int)(_size.Height / _scale / 2)) : location;
        MenuRequested?.Invoke(this, new WebViewMenuEventArgs(items, new Rectangle(point, Size.Empty), index =>
        {
            if (index >= 0 && !_disposed)
            {
                actions[index]?.Invoke();
            }
        }));
    }

    /// <summary>What a WebKitContextMenuAction does here, or <see langword="null"/> when it is not offered.</summary>
    private Action? ContextMenuAction(int action, string? link, string? image) => action switch
    {
        1 when link is not null => () => WebKitNative.LoadUri(_webView, link),
        2 when link is not null => () => RequestNewWindow(link),
        3 when link is not null => () => Download(link),
        4 when link is not null => () => Clipboard.SetText(link),
        5 when image is not null => () => RequestNewWindow(image),
        6 when image is not null => () => Download(image),
        8 when image is not null => () => Clipboard.SetText(image),
        10 => GoBack,
        11 => GoForward,
        12 => Stop,
        13 => Reload,
        14 => () => WebKitNative.ExecuteEditingCommand(_webView, "Copy"),
        15 => () => WebKitNative.ExecuteEditingCommand(_webView, "Cut"),
        16 => () => WebKitNative.ExecuteEditingCommand(_webView, "Paste"),
        17 => () => WebKitNative.ExecuteEditingCommand(_webView, "Delete"),
        18 => () => WebKitNative.ExecuteEditingCommand(_webView, "SelectAll"),
        31 => OpenDevTools,
        45 => () => WebKitNative.ExecuteEditingCommand(_webView, "PasteAsPlainText"),
        _ => null,
    };

    private void Download(string address)
    {
        nint download = WebKitNative.DownloadUri(_webView, address);
        if (download != 0)
        {
            GObject.Unref(download);
        }
    }

    [UnmanagedCallersOnly]
    private static int OnShowOptionMenu(nint webView, nint menu, nint gdkEvent, int* rectangle, nint data)
    {
        if (View(data) is not { } self || self.MenuRequested is not { } show)
        {
            return 0;
        }

        List<WebViewMenuItem> items = [];
        uint count = WebKitNative.OptionMenuGetItemCount(menu);
        for (uint i = 0; i < count; i++)
        {
            nint item = WebKitNative.OptionMenuGetItem(menu, i);
            string label = Marshal.PtrToStringUTF8(WebKitNative.OptionMenuItemGetLabel(item)) ?? string.Empty;
            items.Add(new WebViewMenuItem(
                label.Replace("&", "&&", StringComparison.Ordinal),
                WebKitNative.OptionMenuItemIsEnabled(item),
                WebKitNative.OptionMenuItemIsSelected(item),
                IsHeader: WebKitNative.OptionMenuItemIsGroupLabel(item)));
        }

        Rectangle bounds = Rectangle.FromLTRB(
            (int)(rectangle[0] / self._scale),
            (int)(rectangle[1] / self._scale),
            (int)((rectangle[0] + rectangle[2]) / self._scale),
            (int)((rectangle[1] + rectangle[3]) / self._scale));
        GObject.Ref(menu);
        Guard(() => show(self, new WebViewMenuEventArgs(items, bounds, index =>
        {
            if (index >= 0)
            {
                WebKitNative.OptionMenuActivateItem(menu, (uint)index);
            }

            WebKitNative.OptionMenuClose(menu);
            GObject.Unref(menu);
        })));
        return 1;
    }

    public event EventHandler<WebViewScriptDialogEventArgs>? ScriptDialogRequested;

    private protected override void ShowScriptDialog(WebViewScriptDialogKind kind, string message, string defaultText, Action<bool, string> complete)
    {
        WebViewScriptDialogEventArgs e = new(kind, message, defaultText, complete);
        if (ScriptDialogRequested is { } show)
        {
            show(this, e);
        }
        else
        {
            e.Complete(kind == WebViewScriptDialogKind.BeforeUnload);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Developer tools
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Opens the Web Inspector of the page (<c>webkit_web_inspector_show</c>) in its own window, as Edge's DevTools.
    /// </summary>
    public override void OpenDevTools()
    {
        if (!_disposed && DevToolsEnabled)
        {
            WebKitNative.InspectorShow(WebKitNative.GetInspector(_webView));
        }
    }

    // WebKit attaches the inspector to the inspected view when it fits: here that is inside the offscreen window. The
    // attachment is taken over and undone at once (later WebKit has dropped the view without a parent), which opens the
    // inspector in a window of its own.
    [UnmanagedCallersOnly]
    private static int OnInspectorAttach(nint inspector, nint data)
    {
        WebKitNative.InspectorDetach(inspector);
        return 1;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Capture and dispose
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
        nint surface = WebKitNative.GetSnapshotFinish(source, result, &error);
        if (surface == 0)
        {
            GLib.ErrorFree(error);
            completion.SetResult(null);
            return;
        }

        Bitmap? bitmap = null;
        Guard(() =>
        {
            Size size = new(Cairo.ImageSurfaceGetWidth(surface), Cairo.ImageSurfaceGetHeight(surface));
            if (!size.IsEmpty)
            {
                bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                CopySurface(surface, bitmap, new Rectangle(Point.Empty, size));
            }
        });
        Cairo.SurfaceDestroy(surface);
        completion.SetResult(bitmap);
    }

    private protected override void DisposeHost()
    {
        nint self = GCHandle.ToIntPtr(_self);
        GObject.SignalHandlersDisconnectMatched(_window, GObject.SignalMatchData, 0, 0, 0, 0, self);
        GObject.SignalHandlersDisconnectMatched(WebKitNative.GetInspector(_webView), GObject.SignalMatchData, 0, 0, 0, 0, self);
        if (_copySource != 0)
        {
            GLib.SourceRemove(_copySource);
            _copySource = 0;
        }

        Gtk.WidgetDestroy(_window);
        _window = 0;
        _inputMethod.Dispose();
        _frame?.Dispose();
        _frame = null;
    }
}

/// <content>What awaits, which an unsafe context can't.</content>
public sealed partial class WebKitGtkWebView
{
    private async void QueryToolTip()
    {
        // WebKit has the text, but no function that tells it: the title of the element, as WebKit finds it. The place of
        // the signal can't be used: GTK also asks with the place in the offscreen window, where the pointer never is.
        string point = string.Create(CultureInfo.InvariantCulture, $"{_pointer.X / ZoomFactor}, {_pointer.Y / ZoomFactor}");
        try
        {
            string json = await ExecuteScriptAsync($"document.elementFromPoint({point})?.closest('[title]')?.title ?? ''").ConfigureAwait(true);
            if (!_disposed && Gtk.WidgetGetHasTooltip(_webView))
            {
                using JsonDocument text = JsonDocument.Parse(json);
                SetToolTip(text.RootElement.GetString() is { Length: > 0 } title ? title : null);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException)
        {
            // The page went away.
        }
    }
}
