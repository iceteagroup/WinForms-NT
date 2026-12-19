// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Text.Json;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The script side shared by the native <see cref="IPlatformWebView"/> hosts (WebView2, WKWebView, WebKitGTK): the
///  prelude that defines the bridge functions of the <see cref="IPlatformWebView"/> contract on top of the engine's own
///  channels, the Tab hand-off and the host messages it sends. Each host injects <see cref="CreatePrelude"/> before
///  any other document script. No native code: the hosts only differ in the two transport functions.
/// </summary>
public static partial class WebViewHostScripts
{
    /// <summary>The message type of a host-internal message (never given to <see cref="IPlatformWebView.WebMessageReceived"/>).</summary>
    public const string FocusLeavingType = "__wfntFocusLeaving";

    /// <summary>The synchronous message sent by the page before the engine context menu opens (hosts without a native event).</summary>
    public const string ContextMenuType = "__wfntContextMenu";

    /// <summary>The message sent when the page gets the focus (hosts without a native focus event; see <see cref="CreatePrelude"/>).</summary>
    public const string GotFocusType = "__wfntGotFocus";

    /// <summary>The answer to a <see cref="ContextMenuType"/> message that suppresses the engine menu.</summary>
    public const string ContextMenuCancelReply = "cancel";

    private const string FocusScript = """
          function __wfntFocusable() {
            return Array.prototype.filter.call(
              document.querySelectorAll('a[href],area[href],button,input,select,textarea,iframe,[tabindex],[contenteditable=true]'),
              function (e) { return e.tabIndex >= 0 && !e.disabled && e.getClientRects().length > 0; });
          }
          window.__wfntFocusEdge = function (first) {
            var f = __wfntFocusable();
            if (f.length) { (first ? f[0] : f[f.length - 1]).focus(); } else if (document.body) { document.body.focus(); }
          };
        """;

    private const string TabScript = """
          document.addEventListener('keydown', function (e) {
            if (e.key !== 'Tab' || e.altKey || e.ctrlKey || e.metaKey) { return; }
            var f = __wfntFocusable(), i = f.indexOf(document.activeElement);
            if (!f.length || (!e.shiftKey && i === f.length - 1) || (e.shiftKey && i <= 0)) {
              e.preventDefault();
              window.__wfntPostMessage(JSON.stringify({ t: '__wfntFocusLeaving', forward: !e.shiftKey }));
            }
          }, true);
        """;

    private const string ContextMenuScript = """
          document.addEventListener('contextmenu', function (e) {
            if (!window.__wfntSendSync) { return; }
            var r = window.__wfntSendSync(JSON.stringify({ t: '__wfntContextMenu', x: Math.round(e.clientX), y: Math.round(e.clientY) }));
            if (r === 'cancel') { e.preventDefault(); }
          }, true);
        """;

    /// <summary>
    ///  Builds the prelude of a host: <c>window.__wfntPostMessage(s)</c> and (when the engine can answer synchronously)
    ///  <c>window.__wfntSendSync(s)</c> are the JavaScript function bodies given here (the argument is <c>s</c>, a string).
    /// </summary>
    /// <param name="postMessageBody">The body of <c>__wfntPostMessage(s)</c>, for example <c>window.chrome.webview.postMessage(s);</c>.</param>
    /// <param name="sendSyncBody">The body of <c>__wfntSendSync(s)</c> returning the reply string, or <see langword="null"/>.</param>
    /// <param name="tabHandOff">
    ///  Whether the page reports Tab on the last (Shift+Tab on the first) focusable element with a
    ///  <see cref="FocusLeavingType"/> message (engines without a native "focus leaving" event).
    /// </param>
    /// <param name="contextMenuBySendSync">
    ///  Whether the page asks the host about its context menu with a synchronous <see cref="ContextMenuType"/> message
    ///  (engines without a native context menu event; needs <paramref name="sendSyncBody"/>).
    /// </param>
    /// <param name="focusReport">Whether the page reports the focus of its window with a <see cref="GotFocusType"/> message.</param>
    public static string CreatePrelude(string postMessageBody, string? sendSyncBody, bool tabHandOff, bool contextMenuBySendSync = false, bool focusReport = false)
    {
        System.Text.StringBuilder script = new();
        script.Append("(function () {\n");
        script.Append("  if (window.__wfntPostMessage) { return; }\n");
        script.Append("  window.__wfntPostMessage = function (s) { s = String(s); ").Append(postMessageBody).Append(" };\n");
        if (sendSyncBody is not null)
        {
            script.Append("  window.__wfntSendSync = function (s) { s = String(s); ").Append(sendSyncBody).Append(" };\n");
        }

        script.Append(FocusScript);
        if (tabHandOff)
        {
            script.Append(TabScript);
        }

        if (contextMenuBySendSync && sendSyncBody is not null)
        {
            script.Append(ContextMenuScript);
        }

        if (focusReport)
        {
            script.Append("  window.addEventListener('focus', function () { window.__wfntPostMessage(JSON.stringify({ t: '__wfntGotFocus' })); }, true);\n");
        }

        script.Append("})();\n");
        return script.ToString();
    }

    /// <summary>The script that focuses the first (<see cref="WebViewFocusReason.Next"/>) or last element of the page.</summary>
    public static string? FocusEdgeScript(WebViewFocusReason reason) => reason switch
    {
        WebViewFocusReason.Next => "window.__wfntFocusEdge && window.__wfntFocusEdge(true)",
        WebViewFocusReason.Previous => "window.__wfntFocusEdge && window.__wfntFocusEdge(false)",
        _ => null,
    };

    /// <summary>The script that delivers <paramref name="message"/> to <c>window.__wfntReceiveMessage</c> (<see cref="IPlatformWebView.PostWebMessage"/>).</summary>
    public static string ReceiveMessageScript(string message)
        => "window.__wfntReceiveMessage && window.__wfntReceiveMessage(" + JsonSerializer.Serialize(message) + ")";

    /// <summary>
    ///  Recognizes the host-internal messages of the prelude (<see cref="FocusLeavingType"/>,
    ///  <see cref="ContextMenuType"/>). Other messages belong to the page bridge and go to
    ///  <see cref="IPlatformWebView.WebMessageReceived"/>.
    /// </summary>
    public static bool TryParseHostMessage(string message, out WebViewHostMessage hostMessage)
    {
        hostMessage = default;
        if (!message.StartsWith("{\"t\":\"__wfnt", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(message);
            JsonElement root = document.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case FocusLeavingType:
                    hostMessage = new WebViewHostMessage(WebViewHostMessageKind.FocusLeaving, root.TryGetProperty("forward", out JsonElement f) && f.ValueKind == JsonValueKind.True, Point.Empty);
                    return true;
                case GotFocusType:
                    hostMessage = new WebViewHostMessage(WebViewHostMessageKind.GotFocus, false, Point.Empty);
                    return true;
                case ContextMenuType:
                    int x = root.TryGetProperty("x", out JsonElement xe) && xe.TryGetInt32(out int xv) ? xv : -1;
                    int y = root.TryGetProperty("y", out JsonElement ye) && ye.TryGetInt32(out int yv) ? yv : -1;
                    hostMessage = new WebViewHostMessage(WebViewHostMessageKind.ContextMenu, false, new Point(x, y));
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>The kind of a <see cref="WebViewHostMessage"/>.</summary>
public enum WebViewHostMessageKind
{
    None,

    /// <summary>Tab moved past the last element (<see cref="WebViewHostMessage.Forward"/>) or Shift+Tab past the first.</summary>
    FocusLeaving,

    /// <summary>The page is about to show the engine context menu at <see cref="WebViewHostMessage.Location"/>.</summary>
    ContextMenu,

    /// <summary>The page got the keyboard focus.</summary>
    GotFocus,
}

/// <summary>A message of the host prelude (see <see cref="WebViewHostScripts.TryParseHostMessage"/>).</summary>
public readonly record struct WebViewHostMessage(WebViewHostMessageKind Kind, bool Forward, Point Location);

/// <summary>
///  How a native host realizes the placement of <see cref="IPlatformWebView.SetBounds"/> and
///  <see cref="IPlatformWebView.SetClip"/> with a clipping container (a child window or view): the container covers the
///  bounding box of the visible part, the engine view sits inside it at <see cref="Content"/> (possibly at a negative
///  offset), and <see cref="Mask"/> is set only when the visible part is not a rectangle.
/// </summary>
/// <param name="Container">The container in native window units (top-left origin); empty when nothing is visible.</param>
/// <param name="Content">The engine view, relative to the container.</param>
/// <param name="Mask">The visible rectangles relative to the container, or <see langword="null"/> when the whole container is visible.</param>
public readonly record struct WebViewClipLayout(Rectangle Container, Rectangle Content, Rectangle[]? Mask)
{
    /// <summary>Whether nothing of the view is visible (the container should be hidden).</summary>
    public bool IsEmpty => Container.Width <= 0 || Container.Height <= 0;

    /// <summary>
    ///  Computes the layout for the view on <paramref name="bounds"/> with the visible part
    ///  <paramref name="visibleRegion"/> (both in host window logical units, see <see cref="IPlatformWebView"/>), scaled
    ///  by <paramref name="scale"/> to the native units of the host.
    /// </summary>
    public static WebViewClipLayout Compute(Rectangle bounds, Rectangle[]? visibleRegion, float scale = 1)
    {
        Rectangle view = Scale(bounds, scale);
        view.Width = Math.Max(1, view.Width);
        view.Height = Math.Max(1, view.Height);
        if (visibleRegion is null)
        {
            return new WebViewClipLayout(view, new Rectangle(0, 0, view.Width, view.Height), null);
        }

        List<Rectangle> parts = new(visibleRegion.Length);
        foreach (Rectangle r in visibleRegion)
        {
            Rectangle part = Rectangle.Intersect(Scale(r, scale), view);
            if (part.Width > 0 && part.Height > 0)
            {
                parts.Add(part);
            }
        }

        if (parts.Count == 0)
        {
            return new WebViewClipLayout(Rectangle.Empty, new Rectangle(0, 0, view.Width, view.Height), []);
        }

        Rectangle container = parts[0];
        for (int i = 1; i < parts.Count; i++)
        {
            container = Rectangle.Union(container, parts[i]);
        }

        Rectangle content = new(view.X - container.X, view.Y - container.Y, view.Width, view.Height);
        if (CoveredArea(parts) >= (long)container.Width * container.Height)
        {
            return new WebViewClipLayout(container, content, null);
        }

        Rectangle[] mask = new Rectangle[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            mask[i] = new Rectangle(parts[i].X - container.X, parts[i].Y - container.Y, parts[i].Width, parts[i].Height);
        }

        return new WebViewClipLayout(container, content, mask);
    }

    private static Rectangle Scale(Rectangle r, float scale)
    {
        if (scale == 1)
        {
            return r;
        }

        int left = (int)Math.Round(r.Left * scale);
        int top = (int)Math.Round(r.Top * scale);
        int right = (int)Math.Round(r.Right * scale);
        int bottom = (int)Math.Round(r.Bottom * scale);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>The area of the union of <paramref name="rects"/> (coordinate compression; the regions are small).</summary>
    internal static long CoveredArea(IReadOnlyList<Rectangle> rects)
    {
        SortedSet<int> xs = [];
        foreach (Rectangle r in rects)
        {
            xs.Add(r.Left);
            xs.Add(r.Right);
        }

        int[] x = [.. xs];
        long area = 0;
        List<(int Top, int Bottom)> spans = [];
        for (int i = 0; i + 1 < x.Length; i++)
        {
            spans.Clear();
            foreach (Rectangle r in rects)
            {
                if (r.Left <= x[i] && r.Right >= x[i + 1])
                {
                    spans.Add((r.Top, r.Bottom));
                }
            }

            spans.Sort();
            long height = 0;
            int start = int.MinValue, end = int.MinValue;
            foreach ((int top, int bottom) in spans)
            {
                if (top > end)
                {
                    height += end - start;
                    (start, end) = (top, bottom);
                }
                else if (bottom > end)
                {
                    end = bottom;
                }
            }

            height += end - start;
            area += height * (x[i + 1] - x[i]);
        }

        return area;
    }
}

/// <summary>
///  The events a native host raises from engine callbacks, deferred so that they run after the callback returned
///  (WebView2 cannot run its callbacks reentrantly while an event handler runs a nested message loop, as the
///  synchronous <see cref="HtmlDocument"/> API does; WebKit must not be torn down inside its own delegate calls).
///  <see cref="Enqueue"/> may be called from any thread; the host schedules <see cref="Drain"/> on the UI thread
///  (a posted window message, the main dispatch queue) with the callback given to the constructor.
/// </summary>
public sealed class WebViewEventQueue
{
    private readonly Action _scheduleDrain;
    private readonly Action<Exception> _report;
    private readonly Queue<Action> _queue = new();
    private bool _scheduled;

    /// <param name="scheduleDrain">Arranges for <see cref="Drain"/> to run soon on the UI thread (called at most once per batch).</param>
    /// <param name="report">Receives the exceptions thrown by the queued actions (they must not unwind into native frames).</param>
    public WebViewEventQueue(Action scheduleDrain, Action<Exception> report)
    {
        _scheduleDrain = scheduleDrain;
        _report = report;
    }

    /// <summary>The number of queued actions.</summary>
    public int Count
    {
        get
        {
            lock (_queue)
            {
                return _queue.Count;
            }
        }
    }

    /// <summary>Queues <paramref name="action"/>.</summary>
    public void Enqueue(Action action)
    {
        bool schedule;
        lock (_queue)
        {
            _queue.Enqueue(action);
            schedule = !_scheduled;
            _scheduled = true;
        }

        if (schedule)
        {
            _scheduleDrain();
        }
    }

    /// <summary>Runs the queued actions in order (also the ones queued while draining). Returns whether any ran.</summary>
    public bool Drain()
    {
        bool any = false;
        while (true)
        {
            Action action;
            lock (_queue)
            {
                if (!_queue.TryDequeue(out action!))
                {
                    _scheduled = false;
                    return any;
                }
            }

            any = true;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _report(ex);
            }
        }
    }

    /// <summary>Forgets the queued actions (the view is disposed).</summary>
    public void Clear()
    {
        lock (_queue)
        {
            _queue.Clear();
        }
    }
}
