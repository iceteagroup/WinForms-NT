// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace System.Windows.Forms.Platform.Cocoa;

/// <summary>
///  <see cref="IPlatformWebView"/> on <c>WKWebView</c>. The web view lives in a clipping container view
///  (<c>WFNTClipView</c>: flipped, layer-backed, <c>masksToBounds</c>) added on top of the SDL window's content view;
///  the container covers the visible part of the control and the web view sits inside it at the control's bounds
///  (<see cref="WebViewClipLayout"/>). A visible part that is not a rectangle becomes a <c>CAShapeLayer</c> mask, and
///  the container's <c>hitTest:</c> lets the clicks outside it through to the SDL view.
/// </summary>
/// <remarks>
///  <para>
///   One run-time class (<c>WFNTWebViewDelegate</c>) is the <c>WKNavigationDelegate</c>, <c>WKUIDelegate</c>,
///   <c>WKScriptMessageHandler</c>, <c>WKDownloadDelegate</c> and key-value observer (<c>title</c>, <c>URL</c>,
///   <c>canGoBack</c>, <c>canGoForward</c>, <c>estimatedProgress</c>, the window's <c>firstResponder</c>) of a view.
///   Its callbacks queue the events (<see cref="WebViewEventQueue"/>), which run from
///   <c>performSelectorOnMainThread:</c> after the WebKit callback returned; the decision and completion handlers of
///   WebKit are copied and called then (and with a default answer when the view is disposed first: WebKit requires every
///   handler to be called).
///  </para>
///  <para>
///   <b>Script bridge.</b> <c>__wfntPostMessage</c> posts to the <c>wfnt</c> script message handler;
///   <c>__wfntSendSync</c> is a <c>prompt()</c> with a marker that
///   <c>webView:runJavaScriptTextInputPanelWithPrompt:defaultText:initiatedByFrame:completionHandler:</c> answers (the
///   page waits until the completion handler runs; <c>WKScriptMessageHandlerWithReply</c> would only give a promise).
///   The engine context menu is announced by a synchronous message from a <c>contextmenu</c> listener; Tab hand-off and
///   focus edges are done by the prelude script (<see cref="WebViewHostScripts"/>).
///  </para>
/// </remarks>
public sealed unsafe class CocoaWebView : IPlatformWebView
{
    private const string SyncMarker = "__wfnt_sync__";
    private const string MessageHandler = "wfnt";
    private const nint NavigationActionPolicyCancel = 0;
    private const nint NavigationActionPolicyAllow = 1;
    private const nint NavigationPolicyDownload = 2;
    private const ulong EventMaskKeyDown = 1UL << 10;
    private const nint NSViewMinYMargin = 8;

    private static readonly string[] s_observedKeys = ["title", "URL", "canGoBack", "canGoForward", "estimatedProgress"];
    private static readonly Dictionary<nint, CocoaWebView> s_byDelegate = [];
    private static readonly Dictionary<nint, CocoaWebView> s_byContainer = [];
    private static nint s_delegateClass;
    private static nint s_clipViewClass;
    private static BlockFactory? s_scriptBlocks;
    private static BlockFactory? s_snapshotBlocks;
    private static nint s_keyMonitor;

    internal static readonly string Prelude = WebViewHostScripts.CreatePrelude(
        "window.webkit.messageHandlers.wfnt.postMessage(s);",
        "return window.prompt('" + SyncMarker + "', s);",
        tabHandOff: true,
        contextMenuBySendSync: true,
        focusReport: true);

    private readonly IPlatformWindow _host;
    private readonly nint _window;
    private readonly Action _wakeup;
    private readonly WebViewEventQueue _events;
    private readonly Dictionary<nint, Action<nint>> _pendingBlocks = [];
    private readonly List<WebViewPermissionRequestedEventArgs> _permissions = [];
    private readonly List<string> _userScripts = [];
    private nint _contentView;
    private nint _container;
    private nint _webView;
    private nint _configuration;
    private nint _contentController;
    private nint _delegate;
    private Rectangle _bounds = new(0, 0, 1, 1);
    private Rectangle[]? _clip;
    private Rectangle[]? _mask;
    private Rectangle[]? _appliedMask;
    private bool _visible;
    private bool _hadFocus;
    private bool _canGoBack;
    private bool _canGoForward;
    private int _lastStatusCode;
    private bool _disposed;

    internal CocoaWebView(IPlatformWindow host, nint nsWindow, Action wakeup)
    {
        _host = host;
        _window = nsWindow;
        _wakeup = wakeup;
        _events = new WebViewEventQueue(ScheduleDrain, WKWebViewHost.ReportException);

        using AutoreleasePool pool = new();
        RegisterClasses();

        _delegate = ObjC.New("WFNTWebViewDelegate");
        s_byDelegate[_delegate] = this;

        _configuration = ObjC.New("WKWebViewConfiguration");
        _contentController = ObjC.New("WKUserContentController");
        ObjC.Send(_contentController, "addScriptMessageHandler:name:", _delegate, ObjC.NSString(MessageHandler));
        ObjC.Send(_configuration, "setUserContentController:", _contentController);

        _webView = ObjC.SendRect(ObjC.Send(ObjC.Class("WKWebView"), "alloc"), "initWithFrame:configuration:", new CGRect(0, 0, 1, 1), _configuration);
        if (_webView == 0)
        {
            throw new InvalidOperationException("-[WKWebView initWithFrame:configuration:] failed.");
        }

        ObjC.Send(_webView, "setNavigationDelegate:", _delegate);
        ObjC.Send(_webView, "setUIDelegate:", _delegate);
        ApplyInspectable();

        _container = ObjC.SendRect(ObjC.Send(s_clipViewClass, "alloc"), "initWithFrame:", new CGRect(0, 0, 1, 1));
        ObjC.SendBool(_container, "setWantsLayer:", true);
        if (ObjC.Send(_container, "layer") is nint layer && layer != 0)
        {
            ObjC.SendBool(layer, "setMasksToBounds:", true);
        }

        if (ObjC.RespondsTo(_container, "setClipsToBounds:"))
        {
            // macOS 14 no longer clips subviews by default.
            ObjC.SendBool(_container, "setClipsToBounds:", true);
        }

        ObjC.Send(_container, "addSubview:", _webView);
        ObjC.SendBool(_container, "setHidden:", true);
        s_byContainer[_container] = this;

        _contentView = ObjC.Send(_window, "contentView");
        ObjC.Send(_contentView, "addSubview:positioned:relativeTo:", _container, 1 /* NSWindowAbove */, 0);

        foreach (string key in s_observedKeys)
        {
            ObjC.Send(_webView, "addObserver:forKeyPath:options:context:", _delegate, ObjC.NSString(key), 1 /* NSKeyValueObservingOptionNew */, 0);
        }

        ObjC.Send(_window, "addObserver:forKeyPath:options:context:", _delegate, ObjC.NSString("firstResponder"), 1, 0);

        AddScriptToExecuteOnDocumentCreated(Prelude);
        EnsureKeyMonitor();
        EngineVersion = ReadEngineVersion();
    }

    /// <summary>The WebKit framework version (<c>CFBundleVersion</c>).</summary>
    public Version EngineVersion { get; }

    private static Version ReadEngineVersion()
    {
        nint bundle = ObjC.Send(ObjC.Class("NSBundle"), "bundleForClass:", ObjC.Class("WKWebView"));
        nint version = bundle == 0 ? 0 : ObjC.Send(bundle, "objectForInfoDictionaryKey:", ObjC.NSString("CFBundleVersion"));
        return MacMapping.ParseVersion(ObjC.IsKindOf(version, "NSString") ? ObjC.ToManagedString(version) : null);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Run-time classes
    // -----------------------------------------------------------------------------------------------------------

    private static void RegisterClasses()
    {
        if (s_delegateClass != 0)
        {
            return;
        }

        nint cls = ObjC.AllocateClassPair(ObjC.Class("NSObject"), "WFNTWebViewDelegate", 0);
        if (cls != 0)
        {
            // WKNavigationDelegate
            ObjC.AddMethod(cls, "webView:decidePolicyForNavigationAction:decisionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DecidePolicyForNavigationAction, "v@:@@@?");
            ObjC.AddMethod(cls, "webView:decidePolicyForNavigationResponse:decisionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DecidePolicyForNavigationResponse, "v@:@@@?");
            ObjC.AddMethod(cls, "webView:didCommitNavigation:", (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&DidCommitNavigation, "v@:@@");
            ObjC.AddMethod(cls, "webView:didFinishNavigation:", (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&DidFinishNavigation, "v@:@@");
            ObjC.AddMethod(cls, "webView:didFailNavigation:withError:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidFailNavigation, "v@:@@@");
            ObjC.AddMethod(cls, "webView:didFailProvisionalNavigation:withError:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidFailNavigation, "v@:@@@");
            ObjC.AddMethod(cls, "webViewWebContentProcessDidTerminate:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&WebContentProcessDidTerminate, "v@:@");
            ObjC.AddMethod(cls, "webView:navigationResponse:didBecomeDownload:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidBecomeDownload, "v@:@@@");
            ObjC.AddMethod(cls, "webView:navigationAction:didBecomeDownload:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&DidBecomeDownload, "v@:@@@");

            // WKDownloadDelegate (macOS 11.3+)
            ObjC.AddMethod(cls, "download:decideDestinationUsingResponse:suggestedFilename:completionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, void>)&DecideDownloadDestination, "v@:@@@@?");

            // WKUIDelegate
            ObjC.AddMethod(cls, "webView:createWebViewWithConfiguration:forNavigationAction:windowFeatures:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint>)&CreateWebView, "@@:@@@@");
            ObjC.AddMethod(cls, "webView:runJavaScriptTextInputPanelWithPrompt:defaultText:initiatedByFrame:completionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint, void>)&RunTextInputPanel, "v@:@@@@@?");

            // macOS 12; earlier versions never ask it.
            ObjC.AddMethod(cls, "webView:requestMediaCapturePermissionForOrigin:initiatedByFrame:type:decisionHandler:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint, void>)&RequestMediaCapturePermission, "v@:@@@q@?");

            // WKScriptMessageHandler
            ObjC.AddMethod(cls, "userContentController:didReceiveScriptMessage:", (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&DidReceiveScriptMessage, "v@:@@");

            // NSKeyValueObserving
            ObjC.AddMethod(cls, "observeValueForKeyPath:ofObject:change:context:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, void>)&ObserveValue, "v@:@@@^v");

            // The deferred events (performSelectorOnMainThread:).
            ObjC.AddMethod(cls, "wfntDrain", (nint)(delegate* unmanaged<nint, nint, void>)&Drain, "v@:");

            foreach (string protocol in (string[])["WKNavigationDelegate", "WKUIDelegate", "WKScriptMessageHandler", "WKDownloadDelegate"])
            {
                nint p = ObjC.GetProtocol(protocol);
                if (p != 0)
                {
                    ObjC.AddProtocol(cls, p);
                }
            }

            ObjC.RegisterClassPair(cls);
        }

        nint clip = ObjC.AllocateClassPair(ObjC.Class("NSView"), "WFNTClipView", 0);
        if (clip != 0)
        {
            ObjC.AddMethod(clip, "isFlipped", (nint)(delegate* unmanaged<nint, nint, byte>)&IsFlipped, ObjC.BoolEncoding + "@:");
            ObjC.AddMethod(clip, "hitTest:", (nint)(delegate* unmanaged<nint, nint, CGPoint, nint>)&HitTest, "@@:{CGPoint=dd}");
            ObjC.RegisterClassPair(clip);
        }

        // objc_allocateClassPair returns 0 when the class exists (another load of this assembly): reuse it.
        s_delegateClass = ObjC.Class("WFNTWebViewDelegate");
        s_clipViewClass = ObjC.Class("WFNTClipView");
        s_scriptBlocks = new BlockFactory((nint)(delegate* unmanaged<nint, nint, nint, void>)&OnScriptResult, "v@?@@");
        s_snapshotBlocks = new BlockFactory((nint)(delegate* unmanaged<nint, nint, nint, void>)&OnSnapshot, "v@?@@");
    }

    private static CocoaWebView? FromDelegate(nint self) => s_byDelegate.TryGetValue(self, out CocoaWebView? view) && !view._disposed ? view : null;

    private void ScheduleDrain()
    {
        if (_delegate != 0)
        {
            // Runs from the main run loop after the current callback (the target is retained until then).
            ObjC.SendObjectIntegerBool(_delegate, "performSelectorOnMainThread:withObject:waitUntilDone:", ObjC.Sel("wfntDrain"), 0, false);
        }
    }

    [UnmanagedCallersOnly]
    private static void Drain(nint self, nint cmd)
    {
        if (FromDelegate(self) is not { } view)
        {
            return;
        }

        using AutoreleasePool pool = new();
        if (view._events.Drain())
        {
            view._wakeup();
        }
    }

    private static void Guard(Action action)
    {
        // Exceptions must not unwind through native frames.
        try
        {
            action();
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    /// <summary>Keeps a WebKit handler block for a deferred answer; <paramref name="abandon"/> answers it if the view goes away first.</summary>
    private nint KeepBlock(nint block, Action<nint> abandon)
    {
        nint copy = ObjC.BlockCopy(block);
        _pendingBlocks[copy] = abandon;
        return copy;
    }

    private void CompleteBlock(nint copy, Action<nint> answer)
    {
        if (_pendingBlocks.Remove(copy))
        {
            using AutoreleasePool pool = new();
            try
            {
                answer(copy);
            }
            finally
            {
                ObjC.BlockRelease(copy);
            }
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Placement
    // -----------------------------------------------------------------------------------------------------------

    public void SetBounds(Rectangle bounds)
    {
        _bounds = bounds;
        ApplyPlacement();
    }

    public void SetClip(Rectangle[]? visibleRegion)
    {
        _clip = visibleRegion;
        ApplyPlacement();
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        ApplyPlacement();
    }

    private void ApplyPlacement()
    {
        if (_disposed)
        {
            return;
        }

        using AutoreleasePool pool = new();

        // AppKit works in points, which are the logical units of the SDL window: no scaling.
        WebViewClipLayout layout = WebViewClipLayout.Compute(_bounds, _clip);
        bool show = _visible && !layout.IsEmpty;
        if (!layout.IsEmpty)
        {
            bool flipped = ObjC.SendReturnBool(_contentView, "isFlipped");
            CGRect superBounds = ObjC.SendReturnRect(_contentView, "bounds");
            CGRect frame = MacMapping.ToSuperview(layout.Container, superBounds.Height, flipped);
            frame.X += superBounds.X;
            frame.Y += superBounds.Y;
            ObjC.SendRect(_container, "setFrame:", frame);

            // In a bottom-left superview, keep the distance to the top when the window is resized.
            ObjC.Send(_container, "setAutoresizingMask:", flipped ? 0 : NSViewMinYMargin);

            Rectangle content = layout.Content;
            ObjC.SendRect(_webView, "setFrame:", new CGRect(content.X, content.Y, content.Width, content.Height));
            _mask = layout.Mask;
            ApplyMask(layout.Container.Size);
            EnsureOnTop();
        }

        ObjC.SendBool(_container, "setHidden:", !show);
    }

    private void ApplyMask(Size size)
    {
        if (_mask is null && _appliedMask is null)
        {
            return;
        }

        if (_mask is not null && _appliedMask is not null && _mask.AsSpan().SequenceEqual(_appliedMask) && _maskSize == size)
        {
            return;
        }

        _appliedMask = _mask;
        _maskSize = size;
        nint layer = ObjC.Send(_container, "layer");
        if (layer == 0)
        {
            return;
        }

        if (_mask is null)
        {
            ObjC.Send(layer, "setMask:", 0);
            return;
        }

        // The mask is in the coordinates of the container's layer, whose y axis points up unless its geometry is flipped.
        bool downwards = ObjC.SendReturnBool(layer, "contentsAreFlipped");
        nint shape = ObjC.Send(ObjC.Class("CAShapeLayer"), "layer");
        nint path = CoreGraphics.CGPathCreateMutable();
        foreach (Rectangle r in _mask)
        {
            double y = downwards ? r.Y : size.Height - r.Bottom;
            CoreGraphics.CGPathAddRect(path, 0, new CGRect(r.X, y, r.Width, r.Height));
        }

        ObjC.Send(shape, "setPath:", path);
        CoreGraphics.CGPathRelease(path);
        ObjC.SendRect(shape, "setFrame:", new CGRect(0, 0, size.Width, size.Height));
        ObjC.Send(layer, "setMask:", shape);
    }

    private Size _maskSize;

    private void EnsureOnTop()
    {
        // SDL may add its own subviews (Metal view) later: the web view stays above them.
        nint last = ObjC.Send(ObjC.Send(_contentView, "subviews"), "lastObject");
        if (last != _container)
        {
            ObjC.Send(_contentView, "addSubview:positioned:relativeTo:", _container, 1 /* NSWindowAbove */, 0);
        }
    }

    [UnmanagedCallersOnly]
    private static byte IsFlipped(nint self, nint cmd) => 1;

    [UnmanagedCallersOnly]
    private static nint HitTest(nint self, nint cmd, CGPoint point)
    {
        // Clicks on the masked-out parts (WinForms-NT controls drawn over the browser) go to the SDL view below.
        if (s_byContainer.TryGetValue(self, out CocoaWebView? view) && view._mask is { } mask)
        {
            nint superview = ObjC.Send(self, "superview");
            CGPoint local = ObjC.SendPointObjectReturnPoint(self, "convertPoint:fromView:", point, superview);
            bool inside = false;
            foreach (Rectangle r in mask)
            {
                if (local.X >= r.Left && local.X < r.Right && local.Y >= r.Top && local.Y < r.Bottom)
                {
                    inside = true;
                    break;
                }
            }

            if (!inside)
            {
                return 0;
            }
        }

        return ObjC.SendSuperPoint(self, ObjC.Class("NSView"), "hitTest:", point);
    }

    // -----------------------------------------------------------------------------------------------------------
    // Focus
    // -----------------------------------------------------------------------------------------------------------

    public void Focus(WebViewFocusReason reason)
    {
        if (_disposed || !_visible)
        {
            return;
        }

        using (AutoreleasePool pool = new())
        {
            ObjC.Send(_window, "makeFirstResponder:", _webView);
        }

        _hadFocus = true;
        if (WebViewHostScripts.FocusEdgeScript(reason) is { } script)
        {
            _ = ExecuteScriptAsync(script);
        }
    }

    public bool HasFocus
    {
        get
        {
            if (_disposed)
            {
                return false;
            }

            using AutoreleasePool pool = new();
            nint responder = ObjC.Send(_window, "firstResponder");
            return responder == _webView
                || (ObjC.IsKindOf(responder, "NSView") && ObjC.SendReturnBool(responder, "isDescendantOf:", _webView));
        }
    }

    public void ReleaseFocus()
    {
        if (_disposed || !HasFocus)
        {
            return;
        }

        using AutoreleasePool pool = new();
        ObjC.Send(_window, "makeFirstResponder:", _contentView);
        _hadFocus = false;
    }

    private void CheckFocus()
    {
        bool focused = HasFocus;
        if (focused && !_hadFocus)
        {
            _hadFocus = true;
            _events.Enqueue(() => GotFocus?.Invoke(this, EventArgs.Empty));
        }
        else if (!focused)
        {
            _hadFocus = false;
        }
    }

    private static void EnsureKeyMonitor()
    {
        if (s_keyMonitor != 0)
        {
            return;
        }

        BlockFactory factory = new((nint)(delegate* unmanaged<nint, nint, nint>)&OnKeyDown, "@@?@");
        nint block = factory.Create(null);
        s_keyMonitor = ObjC.Retain(ObjC.SendMask(ObjC.Class("NSEvent"), "addLocalMonitorForEventsMatchingMask:handler:", EventMaskKeyDown, block));
    }

    /// <summary>The local key-down monitor: shortcuts typed in a web view go to the host first (<see cref="AcceleratorKeyPressed"/>).</summary>
    [UnmanagedCallersOnly]
    private static nint OnKeyDown(nint block, nint nsEvent)
    {
        try
        {
            using AutoreleasePool pool = new();
            nint window = ObjC.Send(nsEvent, "window");
            foreach (CocoaWebView view in s_byDelegate.Values)
            {
                if (view._disposed || view._window != window || !view.HasFocus)
                {
                    continue;
                }

                ushort keyCode = ObjC.SendReturnUInt16(nsEvent, "keyCode");
                string? characters = ObjC.ToManagedString(ObjC.Send(nsEvent, "charactersIgnoringModifiers"));
                ulong flags = (ulong)ObjC.SendReturnInteger(nsEvent, "modifierFlags");
                Keys key = MacMapping.MapShortcut(keyCode, characters, flags);
                if (key == Keys.None)
                {
                    return nsEvent;
                }

                WebViewAcceleratorKeyEventArgs args = new(key);
                view.AcceleratorKeyPressed?.Invoke(view, args);
                return args.Handled ? 0 : nsEvent;
            }
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }

        return nsEvent;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Navigation
    // -----------------------------------------------------------------------------------------------------------

    public void Navigate(Uri uri, byte[]? postData = null, string? headers = null)
    {
        if (_disposed)
        {
            return;
        }

        using AutoreleasePool pool = new();
        if (uri.IsFile)
        {
            nint file = ObjC.Send(ObjC.Class("NSURL"), "fileURLWithPath:", ObjC.NSString(uri.LocalPath));
            nint directory = ObjC.Send(file, "URLByDeletingLastPathComponent");
            ObjC.Send(_webView, "loadFileURL:allowingReadAccessToURL:", file, directory);
            return;
        }

        nint url = ObjC.Send(ObjC.Class("NSURL"), "URLWithString:", ObjC.NSString(uri.AbsoluteUri));
        if (url == 0)
        {
            return;
        }

        nint request = ObjC.Send(ObjC.Class("NSMutableURLRequest"), "requestWithURL:", url);
        if (postData is { Length: > 0 })
        {
            ObjC.Send(request, "setHTTPMethod:", ObjC.NSString("POST"));
            ObjC.Send(request, "setHTTPBody:", ObjC.NSData(postData));
        }

        foreach ((string name, string value) in ParseHeaders(headers))
        {
            ObjC.Send(request, "setValue:forHTTPHeaderField:", ObjC.NSString(value), ObjC.NSString(name));
        }

        ObjC.Send(_webView, "loadRequest:", request);
    }

    /// <summary>Windows Forms headers ("Name: value" lines) as name/value pairs.</summary>
    internal static IEnumerable<(string Name, string Value)> ParseHeaders(string? headers)
    {
        if (string.IsNullOrEmpty(headers))
        {
            yield break;
        }

        foreach (string line in headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                yield return (line[..colon].Trim(), line[(colon + 1)..].Trim());
            }
        }
    }

    public void NavigateToString(string html)
    {
        if (_disposed)
        {
            return;
        }

        using AutoreleasePool pool = new();
        ObjC.Send(_webView, "loadHTMLString:baseURL:", ObjC.NSString(html), 0);
    }

    public bool CanGoBack => !_disposed && ObjC.SendReturnBool(_webView, "canGoBack");

    public bool CanGoForward => !_disposed && ObjC.SendReturnBool(_webView, "canGoForward");

    public void GoBack() => SendIfAlive("goBack");

    public void GoForward() => SendIfAlive("goForward");

    public void Reload() => SendIfAlive("reload");

    public void Stop() => SendIfAlive("stopLoading");

    private void SendIfAlive(string selector)
    {
        if (!_disposed)
        {
            using AutoreleasePool pool = new();
            ObjC.Send(_webView, selector);
        }
    }

    public Uri? Source
    {
        get
        {
            if (_disposed)
            {
                return null;
            }

            using AutoreleasePool pool = new();
            return ToUri(ObjC.Send(_webView, "URL"));
        }
    }

    public string DocumentTitle
    {
        get
        {
            if (_disposed)
            {
                return string.Empty;
            }

            using AutoreleasePool pool = new();
            return ObjC.ToManagedString(ObjC.Send(_webView, "title")) ?? string.Empty;
        }
    }

    public bool IsLoading => !_disposed && ObjC.SendReturnBool(_webView, "isLoading");

    private static Uri? ToUri(nint nsUrl)
    {
        string? text = nsUrl == 0 ? null : ObjC.ToManagedString(ObjC.Send(nsUrl, "absoluteString"));
        return string.IsNullOrEmpty(text) ? null : Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri : null;
    }

    private void CheckHistory()
    {
        bool back = CanGoBack;
        bool forward = CanGoForward;
        if (back != _canGoBack || forward != _canGoForward)
        {
            _canGoBack = back;
            _canGoForward = forward;
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [UnmanagedCallersOnly]
    private static void DecidePolicyForNavigationAction(nint self, nint cmd, nint webView, nint action, nint decisionHandler)
    {
        CocoaWebView? view = FromDelegate(self);
        if (view is null)
        {
            ObjC.InvokeBlock(decisionHandler, NavigationActionPolicyCancel);
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            nint frame = ObjC.Send(action, "targetFrame");
            Uri? uri = ToUri(ObjC.Send(ObjC.Send(action, "request"), "URL"));
            bool download = ObjC.RespondsTo(action, "shouldPerformDownload") && ObjC.SendReturnBool(action, "shouldPerformDownload");

            // A new window (targetFrame nil) is announced by webView:createWebViewWithConfiguration:...; subframes are
            // not navigations of the control.
            if (!download && (frame == 0 || !ObjC.SendReturnBool(frame, "isMainFrame")))
            {
                ObjC.InvokeBlock(decisionHandler, NavigationActionPolicyAllow);
                return;
            }

            nint navigationType = ObjC.SendReturnInteger(action, "navigationType");
            bool user = navigationType is 0 /* LinkActivated */ or 1 /* FormSubmitted */;
            nint handler = view.KeepBlock(decisionHandler, h => ObjC.InvokeBlock(h, NavigationActionPolicyCancel));
            view._events.Enqueue(() =>
            {
                nint policy = NavigationActionPolicyCancel;
                try
                {
                    WebViewNavigationStartingEventArgs args = new(uri, user);
                    if (download)
                    {
                        view.DownloadStarting?.Invoke(view, args);
                        policy = args.Cancel || !DownloadsSupported ? NavigationActionPolicyCancel : NavigationPolicyDownload;
                    }
                    else
                    {
                        view.NavigationStarting?.Invoke(view, args);
                        policy = args.Cancel ? NavigationActionPolicyCancel : NavigationActionPolicyAllow;
                    }
                }
                finally
                {
                    view.CompleteBlock(handler, h => ObjC.InvokeBlock(h, policy));
                }
            });
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    private static bool DownloadsSupported => ObjC.Class("WKDownload") != 0;

    [UnmanagedCallersOnly]
    private static void DecidePolicyForNavigationResponse(nint self, nint cmd, nint webView, nint navigationResponse, nint decisionHandler)
    {
        CocoaWebView? view = FromDelegate(self);
        if (view is null)
        {
            ObjC.InvokeBlock(decisionHandler, NavigationActionPolicyCancel);
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            nint response = ObjC.Send(navigationResponse, "response");
            bool mainFrame = ObjC.SendReturnBool(navigationResponse, "isForMainFrame");
            if (mainFrame && ObjC.RespondsTo(response, "statusCode"))
            {
                view._lastStatusCode = (int)ObjC.SendReturnInteger(response, "statusCode");
            }

            if (!mainFrame || ObjC.SendReturnBool(navigationResponse, "canShowMIMEType"))
            {
                ObjC.InvokeBlock(decisionHandler, NavigationActionPolicyAllow);
                return;
            }

            // A document the engine cannot show: a download (FileDownload).
            Uri? uri = ToUri(ObjC.Send(response, "URL"));
            nint handler = view.KeepBlock(decisionHandler, h => ObjC.InvokeBlock(h, NavigationActionPolicyCancel));
            view._events.Enqueue(() =>
            {
                nint policy = NavigationActionPolicyCancel;
                try
                {
                    WebViewNavigationStartingEventArgs args = new(uri);
                    view.DownloadStarting?.Invoke(view, args);
                    policy = args.Cancel || !DownloadsSupported ? NavigationActionPolicyCancel : NavigationPolicyDownload;
                }
                finally
                {
                    view.CompleteBlock(handler, h => ObjC.InvokeBlock(h, policy));
                }
            });
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    [UnmanagedCallersOnly]
    private static void DidBecomeDownload(nint self, nint cmd, nint webView, nint navigation, nint download)
    {
        if (FromDelegate(self) is { } view)
        {
            // The download asks this delegate for its destination (weak reference).
            ObjC.Send(download, "setDelegate:", view._delegate);
        }
    }

    [UnmanagedCallersOnly]
    private static void DecideDownloadDestination(nint self, nint cmd, nint download, nint response, nint suggestedFilename, nint completionHandler)
    {
        try
        {
            using AutoreleasePool pool = new();
            string name = ObjC.ToManagedString(suggestedFilename) is { Length: > 0 } suggested ? suggested : "download";
            string path = UniqueDownloadPath(name);
            ObjC.InvokeBlock(completionHandler, ObjC.Send(ObjC.Class("NSURL"), "fileURLWithPath:", ObjC.NSString(path)));
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
            ObjC.InvokeBlock(completionHandler, 0);
        }
    }

    /// <summary>A file in ~/Downloads that does not exist yet (WKDownload fails on an existing file).</summary>
    internal static string UniqueDownloadPath(string suggestedName, string? folder = null)
    {
        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(folder);
        string name = Path.GetFileName(suggestedName);
        if (string.IsNullOrEmpty(name))
        {
            name = "download";
        }

        string candidate = Path.Combine(folder, name);
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        for (int i = 2; File.Exists(candidate) || Directory.Exists(candidate); i++)
        {
            candidate = Path.Combine(folder, $"{stem} ({i}){extension}");
        }

        return candidate;
    }

    [UnmanagedCallersOnly]
    private static void DidCommitNavigation(nint self, nint cmd, nint webView, nint navigation)
    {
        if (FromDelegate(self) is { } view)
        {
            view._events.Enqueue(() =>
            {
                view.NavigationCommitted?.Invoke(view, new WebViewNavigationEventArgs(view.Source));
                view.CheckHistory();
            });
        }
    }

    [UnmanagedCallersOnly]
    private static void DidFinishNavigation(nint self, nint cmd, nint webView, nint navigation)
    {
        if (FromDelegate(self) is { } view)
        {
            int status = view._lastStatusCode;
            view._events.Enqueue(() =>
            {
                view.CheckHistory();
                view.NavigationCompleted?.Invoke(view, new WebViewNavigationCompletedEventArgs(view.Source, true, status));
            });
        }
    }

    [UnmanagedCallersOnly]
    private static void DidFailNavigation(nint self, nint cmd, nint webView, nint navigation, nint error)
    {
        if (FromDelegate(self) is not { } view)
        {
            return;
        }

        (long code, string domain, string message) = ObjC.ErrorInfo(error);

        // Canceled (a new navigation replaced it, NSURLErrorCancelled) or interrupted by a policy decision (a canceled
        // navigation, a download: WebKitErrorFrameLoadInterruptedByPolicyChange): no document, no event.
        if ((domain == "NSURLErrorDomain" && code == -999) || (domain == "WebKitErrorDomain" && code == 102))
        {
            return;
        }

        int status = view._lastStatusCode;
        view._events.Enqueue(() =>
        {
            view.CheckHistory();
            view.NavigationCompleted?.Invoke(view, new WebViewNavigationCompletedEventArgs(view.Source, false, status, message));
        });
    }

    [UnmanagedCallersOnly]
    private static void WebContentProcessDidTerminate(nint self, nint cmd, nint webView)
    {
        if (FromDelegate(self) is { } view)
        {
            WKWebViewHost.ReportError("The web content process terminated; reloading.");
            ObjC.Send(view._webView, "reload");
        }
    }

    [UnmanagedCallersOnly]
    private static nint CreateWebView(nint self, nint cmd, nint webView, nint configuration, nint action, nint windowFeatures)
    {
        if (FromDelegate(self) is not { } view)
        {
            return 0;
        }

        try
        {
            using AutoreleasePool pool = new();
            Uri? uri = ToUri(ObjC.Send(ObjC.Send(action, "request"), "URL"));
            bool user = ObjC.SendReturnInteger(action, "navigationType") == 0;
            view._events.Enqueue(() =>
            {
                WebViewNewWindowRequestedEventArgs args = new(uri, user);
                view.NewWindowRequested?.Invoke(view, args);

                // No separate browser windows: not canceled, the page opens in this view.
                if (!args.Cancel && uri is not null)
                {
                    view.Navigate(uri);
                }
            });
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }

        return 0;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Script
    // -----------------------------------------------------------------------------------------------------------

    public Task<string> ExecuteScriptAsync(string script)
    {
        TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed)
        {
            completion.SetException(new ObjectDisposedException(nameof(CocoaWebView)));
            return completion.Task;
        }

        using AutoreleasePool pool = new();
        nint block = s_scriptBlocks!.Create(completion);
        ObjC.Send(_webView, "evaluateJavaScript:completionHandler:", ObjC.NSString(script), block);
        return completion.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnScriptResult(nint block, nint result, nint error)
    {
        if (BlockFactory.Take(block) is not TaskCompletionSource<string> completion)
        {
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            if (error != 0)
            {
                (long code, string domain, string message) = ObjC.ErrorInfo(error);

                // WKErrorJavaScriptResultTypeIsUnsupported: the script ran, its value has no JSON form (a function, a node).
                if (domain == "WKErrorDomain" && code == 5)
                {
                    completion.TrySetResult("null");
                }
                else
                {
                    completion.TrySetException(new InvalidOperationException(message));
                }

                return;
            }

            completion.TrySetResult(ToJson(result));
        }
        catch (Exception ex)
        {
            completion.TrySetException(ex);
        }
    }

    /// <summary>
    ///  The JSON of a script result (<c>NSString</c>, <c>NSNumber</c>, <c>NSArray</c>, <c>NSDictionary</c>, <c>NSNull</c>,
    ///  nil for undefined): serialized by <c>NSJSONSerialization</c> inside a one-element array (top-level fragments
    ///  need macOS 10.15), then unwrapped.
    /// </summary>
    private static string ToJson(nint value)
    {
        if (value == 0)
        {
            return "null";
        }

        nint array = ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", value);
        nint serialization = ObjC.Class("NSJSONSerialization");
        if (ObjC.SendReturnBool(serialization, "isValidJSONObject:", array))
        {
            nint data = ObjC.Send(serialization, "dataWithJSONObject:options:error:", array, 0, 0);
            if (data != 0)
            {
                string json = Marshal.PtrToStringUTF8(ObjC.Send(data, "bytes"), (int)ObjC.SendReturnInteger(data, "length"));
                if (json.Length >= 2 && json[0] == '[' && json[^1] == ']')
                {
                    return json[1..^1].Trim() is { Length: > 0 } inner ? inner : "null";
                }
            }
        }

        return JsonSerializer.Serialize(ObjC.ToManagedString(ObjC.Send(value, "description")));
    }

    public void AddScriptToExecuteOnDocumentCreated(string script)
    {
        if (_disposed)
        {
            return;
        }

        _userScripts.Add(script);
        AddUserScript(script);
    }

    private void AddUserScript(string script)
    {
        using AutoreleasePool pool = new();
        nint userScript = ObjC.SendObjectIntegerBool(
            ObjC.Send(ObjC.Class("WKUserScript"), "alloc"),
            "initWithSource:injectionTime:forMainFrameOnly:",
            ObjC.NSString(script),
            0 /* WKUserScriptInjectionTimeAtDocumentStart */,
            true);
        ObjC.Send(_contentController, "addUserScript:", userScript);
        ObjC.Release(userScript);
    }

    public bool RemoveScriptToExecuteOnDocumentCreated(string script)
    {
        if (_disposed || !_userScripts.Remove(script))
        {
            return !_disposed;
        }

        // WKUserContentController removes scripts all at once: add the others again, in order.
        ObjC.Send(_contentController, "removeAllUserScripts");
        foreach (string remaining in _userScripts)
        {
            AddUserScript(remaining);
        }

        return true;
    }

    public void PostWebMessage(string message) => _ = ExecuteScriptAsync(WebViewHostScripts.ReceiveMessageScript(message));

    [UnmanagedCallersOnly]
    private static void DidReceiveScriptMessage(nint self, nint cmd, nint userContentController, nint message)
    {
        if (FromDelegate(self) is not { } view)
        {
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            nint body = ObjC.Send(message, "body");
            string text = (ObjC.IsKindOf(body, "NSString") ? ObjC.ToManagedString(body) : ObjC.ToManagedString(ObjC.Send(body, "description"))) ?? string.Empty;
            if (WebViewHostScripts.TryParseHostMessage(text, out WebViewHostMessage host))
            {
                switch (host.Kind)
                {
                    case WebViewHostMessageKind.FocusLeaving:
                        view._events.Enqueue(() => view.FocusLeaving?.Invoke(view, new WebViewFocusLeavingEventArgs(host.Forward)));
                        break;
                    case WebViewHostMessageKind.GotFocus:
                        view._events.Enqueue(view.CheckFocus);
                        break;
                }

                return;
            }

            view._events.Enqueue(() => view.WebMessageReceived?.Invoke(view, new WebMessageReceivedEventArgs(text)));
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    [UnmanagedCallersOnly]
    private static void RunTextInputPanel(nint self, nint cmd, nint webView, nint prompt, nint defaultText, nint frame, nint completionHandler)
    {
        CocoaWebView? view = FromDelegate(self);
        try
        {
            using AutoreleasePool pool = new();
            if (view is null || ObjC.ToManagedString(prompt) != SyncMarker)
            {
                // A prompt() of the page: no dialog UI in the host, the prompt is canceled.
                ObjC.InvokeBlock(completionHandler, 0);
                return;
            }

            // window.__wfntSendSync: the page waits until the completion handler runs.
            string message = ObjC.ToManagedString(defaultText) ?? string.Empty;
            nint handler = view.KeepBlock(completionHandler, h => ObjC.InvokeBlock(h, 0));
            view._events.Enqueue(() =>
            {
                string reply = "{}";
                try
                {
                    reply = view.AnswerSyncMessage(message);
                }
                finally
                {
                    view.CompleteBlock(handler, h => ObjC.InvokeBlock(h, ObjC.NSString(reply)));
                }
            });
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    /// <summary>
    ///  A page asks for the microphone, the camera or both (<c>WKMediaCaptureType</c>). The answer is a
    ///  <c>WKPermissionDecision</c>; the default, prompt, is WebKit's own without this method.
    /// </summary>
    [UnmanagedCallersOnly]
    private static void RequestMediaCapturePermission(nint self, nint sel, nint webView, nint origin, nint frame, nint type, nint decisionHandler)
    {
        const nint Prompt = 0, Grant = 1, Deny = 2;
        try
        {
            using AutoreleasePool pool = new();
            if (FromDelegate(self) is not { } view || view.PermissionRequested is null)
            {
                ObjC.InvokeBlock(decisionHandler, Prompt);
                return;
            }

            nint handler = view.KeepBlock(decisionHandler, h => ObjC.InvokeBlock(h, Deny));
            WebViewPermissionRequestedEventArgs? args = null;
            args = new(
                type switch
                {
                    0 => [WebViewPermissionKind.Camera],
                    1 => [WebViewPermissionKind.Microphone],
                    _ => [WebViewPermissionKind.Microphone, WebViewPermissionKind.Camera],
                },
                OriginUri(origin),
                isUserInitiated: false,
                (allow, _) =>
                {
                    view._permissions.Remove(args!);
                    view.CompleteBlock(handler, h => ObjC.InvokeBlock(h, allow switch { true => Grant, false => Deny, null => Prompt }));
                });
            view._permissions.Add(args);
            view._events.Enqueue(() =>
            {
                if (view.PermissionRequested is { } requested)
                {
                    requested(view, args);
                }
                else
                {
                    args.Decide(null);
                }
            });
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    /// <summary>The address of a <c>WKSecurityOrigin</c> (its port is 0 for the scheme's default).</summary>
    private static Uri? OriginUri(nint origin)
    {
        string host = ObjC.ToManagedString(ObjC.Send(origin, "host")) ?? string.Empty;
        nint port = ObjC.Send(origin, "port");
        return Uri.TryCreate($"{ObjC.ToManagedString(ObjC.Send(origin, "protocol"))}://{host}{(port > 0 ? $":{port}" : string.Empty)}/", UriKind.Absolute, out Uri? uri) ? uri : null;
    }

    private string AnswerSyncMessage(string message)
    {
        if (WebViewHostScripts.TryParseHostMessage(message, out WebViewHostMessage host))
        {
            if (host.Kind == WebViewHostMessageKind.ContextMenu)
            {
                WebViewContextMenuRequestedEventArgs args = new(host.Location);
                ContextMenuRequested?.Invoke(this, args);
                return args.Cancel ? WebViewHostScripts.ContextMenuCancelReply : string.Empty;
            }

            return string.Empty;
        }

        WebMessageReceivedEventArgs e = new(message, isSynchronous: true);
        WebMessageReceived?.Invoke(this, e);
        return e.Reply ?? "{}";
    }

    [UnmanagedCallersOnly]
    private static void ObserveValue(nint self, nint cmd, nint keyPath, nint obj, nint change, nint context)
    {
        if (FromDelegate(self) is not { } view)
        {
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            switch (ObjC.ToManagedString(keyPath))
            {
                case "title":
                    view._events.Enqueue(() => view.DocumentTitleChanged?.Invoke(view, EventArgs.Empty));
                    break;
                case "URL":
                    view._events.Enqueue(() => view.SourceChanged?.Invoke(view, EventArgs.Empty));
                    break;
                case "canGoBack":
                case "canGoForward":
                    view._events.Enqueue(view.CheckHistory);
                    break;
                case "estimatedProgress":
                    long progress = (long)Math.Round(ObjC.SendReturnDouble(view._webView, "estimatedProgress") * 100);
                    view._events.Enqueue(() => view.ProgressChanged?.Invoke(view, new WebViewProgressChangedEventArgs(progress, 100)));
                    break;
                case "firstResponder":
                    view._events.Enqueue(view.CheckFocus);
                    break;
            }
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
        }
    }

    // -----------------------------------------------------------------------------------------------------------
    // Capture and settings
    // -----------------------------------------------------------------------------------------------------------

    public Task<Bitmap?> CaptureAsync()
    {
        TaskCompletionSource<Bitmap?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_disposed || !ObjC.RespondsTo(_webView, "takeSnapshotWithConfiguration:completionHandler:"))
        {
            completion.SetResult(null);
            return completion.Task;
        }

        using AutoreleasePool pool = new();
        nint block = s_snapshotBlocks!.Create(completion);
        ObjC.Send(_webView, "takeSnapshotWithConfiguration:completionHandler:", 0, block);
        return completion.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnSnapshot(nint block, nint image, nint error)
    {
        if (BlockFactory.Take(block) is not TaskCompletionSource<Bitmap?> completion)
        {
            return;
        }

        try
        {
            using AutoreleasePool pool = new();
            completion.TrySetResult(image == 0 ? null : ToBitmap(image));
        }
        catch (Exception ex)
        {
            WKWebViewHost.ReportException(ex);
            completion.TrySetResult(null);
        }
    }

    /// <summary>Draws an <c>NSImage</c> into a 32 bpp ARGB bitmap (BGRA bytes) through a CoreGraphics bitmap context.</summary>
    private static Bitmap? ToBitmap(nint nsImage)
    {
        // -[NSImage CGImageForProposedRect:context:hints:] with a NULL rect: the best representation, full size.
        nint cgImage = ObjC.Send(nsImage, "CGImageForProposedRect:context:hints:", 0, 0, 0);
        if (cgImage == 0)
        {
            return null;
        }

        int width = (int)CoreGraphics.CGImageGetWidth(cgImage);
        int height = (int)CoreGraphics.CGImageGetHeight(cgImage);
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        nint space = CoreGraphics.CGColorSpaceCreateDeviceRGB();
        try
        {
            nint context = CoreGraphics.CGBitmapContextCreate((void*)bits.Scan0, (nuint)width, (nuint)height, 8, (nuint)bits.Stride, space, CoreGraphics.BitmapBgraPremultiplied);
            if (context != 0)
            {
                // A bitmap context keeps the image upright in memory: row 0 is the top of the picture.
                CoreGraphics.CGContextDrawImage(context, new CGRect(0, 0, width, height), cgImage);
                CoreGraphics.CGContextRelease(context);
            }
        }
        finally
        {
            CoreGraphics.CGColorSpaceRelease(space);
            bitmap.UnlockBits(bits);
        }

        return bitmap;
    }

    public double ZoomFactor
    {
        get
        {
            if (_disposed)
            {
                return 1;
            }

            return ObjC.RespondsTo(_webView, "pageZoom") ? ObjC.SendReturnDouble(_webView, "pageZoom") : ObjC.SendReturnDouble(_webView, "magnification");
        }

        set
        {
            if (_disposed || value <= 0)
            {
                return;
            }

            if (ObjC.RespondsTo(_webView, "setPageZoom:"))
            {
                ObjC.SendDouble(_webView, "setPageZoom:", value);
            }
            else
            {
                ObjC.SendDouble(_webView, "setMagnification:", value);
            }
        }
    }

    public string? UserAgent
    {
        get
        {
            if (_disposed)
            {
                return null;
            }

            using AutoreleasePool pool = new();
            string? custom = ObjC.ToManagedString(ObjC.Send(_webView, "customUserAgent"));
            return string.IsNullOrEmpty(custom) ? null : custom;
        }

        set
        {
            if (_disposed)
            {
                return;
            }

            using AutoreleasePool pool = new();
            ObjC.Send(_webView, "setCustomUserAgent:", string.IsNullOrEmpty(value) ? 0 : ObjC.NSString(value));
        }
    }

    // WKWebView shows no script error dialogs; the bridge reports uncaught errors as messages.
    public bool ScriptErrorsSuppressed { get; set; }

    /// <summary>The developer tools are on by default, as in Microsoft's WebView2 (<c>CoreWebView2Settings.AreDevToolsEnabled</c>).</summary>
    internal const bool DefaultDevToolsEnabled = true;

    private bool _devToolsEnabled = DefaultDevToolsEnabled;
    private static bool s_devToolsHintShown;

    /// <summary>
    ///  Whether Web Inspector can attach to the view: <c>WKWebView.isInspectable</c> (macOS 13.3 and later; Safari's
    ///  Develop menu then lists the page). Earlier macOS versions have no public switch: the value is kept.
    /// </summary>
    public bool DevToolsEnabled
    {
        get => _devToolsEnabled;
        set
        {
            _devToolsEnabled = value;
            ApplyInspectable();
        }
    }

    private void ApplyInspectable()
    {
        if (_webView != 0 && !_disposed && ObjC.RespondsTo(_webView, "setInspectable:"))
        {
            ObjC.SendBool(_webView, "setInspectable:", _devToolsEnabled);
        }
    }

    /// <summary>
    ///  Not supported: WKWebView has no public API to open Web Inspector from the application. With
    ///  <see cref="DevToolsEnabled"/> on, Safari's Develop menu (Develop, then this Mac, then the page) attaches to the
    ///  view; this says so once on the standard error instead of doing nothing silently.
    /// </summary>
    public void OpenDevTools()
    {
        if (s_devToolsHintShown)
        {
            return;
        }

        s_devToolsHintShown = true;
        Console.Error.WriteLine(_devToolsEnabled && ObjC.RespondsTo(_webView, "setInspectable:")
            ? "WinForms-NT: WKWebView cannot open Web Inspector from the application; it attaches from Safari's Develop menu "
                + "(Safari Settings, Advanced: Show features for web developers; then Develop, this Mac, the page)."
            : "WinForms-NT: WKWebView cannot open Web Inspector from the application, and inspecting the page needs "
                + "AreDevToolsEnabled on macOS 13.3 or later.");
    }

    // -----------------------------------------------------------------------------------------------------------
    // Events
    // -----------------------------------------------------------------------------------------------------------

    public event EventHandler<WebViewNavigationStartingEventArgs>? NavigationStarting;

    public event EventHandler<WebViewNavigationEventArgs>? NavigationCommitted;

    public event EventHandler<WebViewNavigationCompletedEventArgs>? NavigationCompleted;

    public event EventHandler? SourceChanged;

    public event EventHandler? DocumentTitleChanged;

    public event EventHandler? HistoryChanged;

    public event EventHandler<WebViewNewWindowRequestedEventArgs>? NewWindowRequested;

    public event EventHandler<WebViewProgressChangedEventArgs>? ProgressChanged;

    // WKWebView reports no status text (link under the mouse) through its public API.
    public event EventHandler<WebViewStatusTextChangedEventArgs>? StatusTextChanged
    {
        add { }
        remove { }
    }

    public event EventHandler<WebMessageReceivedEventArgs>? WebMessageReceived;

    public event EventHandler? GotFocus;

    public event EventHandler<WebViewFocusLeavingEventArgs>? FocusLeaving;

    public event EventHandler<WebViewContextMenuRequestedEventArgs>? ContextMenuRequested;

    public event EventHandler<WebViewAcceleratorKeyEventArgs>? AcceleratorKeyPressed;

    public event EventHandler<WebViewNavigationStartingEventArgs>? DownloadStarting;

    public event EventHandler<WebViewPermissionRequestedEventArgs>? PermissionRequested;

    // Uncaught errors are reported by the WinForms-NT bridge script (window 'error' listener).
    public event EventHandler<WebViewScriptErrorEventArgs>? ScriptError
    {
        add { }
        remove { }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        bool hadFocus = HasFocus;
        _disposed = true;
        _events.Clear();

        using AutoreleasePool pool = new();

        foreach (WebViewPermissionRequestedEventArgs permission in _permissions.ToArray())
        {
            Guard(() => permission.Decide(false));
        }

        // WebKit requires every decision/completion handler to be called: answer the pending ones.
        foreach ((nint block, Action<nint> abandon) in _pendingBlocks.ToArray())
        {
            _pendingBlocks.Remove(block);
            Guard(() => abandon(block));
            ObjC.BlockRelease(block);
        }

        foreach (string key in s_observedKeys)
        {
            ObjC.Send(_webView, "removeObserver:forKeyPath:", _delegate, ObjC.NSString(key));
        }

        ObjC.Send(_window, "removeObserver:forKeyPath:", _delegate, ObjC.NSString("firstResponder"));
        if (hadFocus)
        {
            ObjC.Send(_window, "makeFirstResponder:", _contentView);
        }

        ObjC.Send(_webView, "stopLoading");
        ObjC.Send(_webView, "setNavigationDelegate:", 0);
        ObjC.Send(_webView, "setUIDelegate:", 0);
        ObjC.Send(_contentController, "removeScriptMessageHandlerForName:", ObjC.NSString(MessageHandler));
        ObjC.Send(_contentController, "removeAllUserScripts");
        ObjC.Send(_webView, "removeFromSuperview");
        ObjC.Send(_container, "removeFromSuperview");

        s_byContainer.Remove(_container);
        s_byDelegate.Remove(_delegate);
        ObjC.Release(_webView);
        ObjC.Release(_container);
        ObjC.Release(_contentController);
        ObjC.Release(_configuration);
        ObjC.Release(_delegate);
        _webView = _container = _contentController = _configuration = _delegate = 0;
    }
}
