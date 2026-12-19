// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using ACanvas = Android.Graphics.Canvas;
using AContext = Android.Content.Context;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;

namespace System.Windows.Forms.Platform.Android;

/// <summary>The web views of <see cref="WebBrowser"/> and the WebView2 control (<see cref="AndroidWebView"/>).</summary>
public sealed partial class AndroidPlatform
{
    private readonly List<AndroidWebView> _webViews = [];      // UI thread
    private readonly List<AndroidWebView.ClipContainer> _webViewContainers = [];   // main thread
    private WebViewOverlay? _webViewOverlay;                    // main thread

    /// <summary>
    ///  Creates an <c>android.webkit.WebView</c> above the view, placed on the control (see <see cref="AndroidWebView"/>).
    ///  Set the environment variable WINFORMSNT_WEBVIEW=None (NativeUI.WebView) to disable web views.
    /// </summary>
    public IPlatformWebView? CreateWebView(IPlatformWindow host)
    {
        if (host is not AndroidWindow window || NativeUI.WebViewIs("None"))
        {
            return null;
        }

        AndroidWebView view = new(this, window);
        lock (_lock)
        {
            _webViews.Add(view);
        }

        return view;
    }

    internal void UnregisterWebView(AndroidWebView view)
    {
        lock (_lock)
        {
            _webViews.Remove(view);
        }

        RunOnMainThread(() => _webViewOverlay?.Invalidate());
    }

    /// <summary>UI thread: the windows changed (shown, hidden, moved, a popup opened): the web views follow.</summary>
    internal void UpdateWebViews()
    {
        AndroidWebView[] views;
        lock (_lock)
        {
            views = [.. _webViews];
        }

        if (views.Length == 0)
        {
            return;
        }

        foreach (AndroidWebView view in views)
        {
            view.UpdatePlacement();
        }

        RunOnMainThread(() => _webViewOverlay?.Invalidate());
    }

    /// <summary>Main thread: a window drew a new frame: the popups drawn above the web views follow.</summary>
    internal void InvalidateWebViewOverlay() => _webViewOverlay?.Invalidate();

    /// <summary>
    ///  Main thread: adds a web view container to the layout of the activity, above the WinForms-NT view and below the
    ///  overlay that redraws the menus, dropdowns and tooltips above the web views.
    /// </summary>
    internal void AddWebViewContainer(AndroidWebView.ClipContainer container)
    {
        _webViewContainers.Add(container);
        AttachWebViewContainer(container);
    }

    private void AttachWebViewContainer(AndroidWebView.ClipContainer container)
    {
        if (View.Parent is not AViewGroup parent)
        {
            global::Android.Util.Log.Warn("WinFormsNT", "WebView: the WinForms-NT view has no parent layout.");
            return;
        }

        (container.Parent as AViewGroup)?.RemoveView(container);
        if (_webViewOverlay is null || _webViewOverlay.Parent != parent)
        {
            (_webViewOverlay?.Parent as AViewGroup)?.RemoveView(_webViewOverlay);
            _webViewOverlay = new WebViewOverlay(View.Context!, this);
            parent.AddView(_webViewOverlay, new global::Android.Widget.FrameLayout.LayoutParams(AViewGroup.LayoutParams.MatchParent, AViewGroup.LayoutParams.MatchParent));
        }

        parent.AddView(container, parent.IndexOfChild(_webViewOverlay));
    }

    internal void RemoveWebViewContainer(AndroidWebView.ClipContainer container)
    {
        _webViewContainers.Remove(container);
        (container.Parent as AViewGroup)?.RemoveView(container);
        if (_webViewContainers.Count == 0 && _webViewOverlay is { } overlay)
        {
            _webViewOverlay = null;
            (overlay.Parent as AViewGroup)?.RemoveView(overlay);
        }
    }

    /// <summary>Main thread: the activity is paused or resumed: the web views pause their timers, media and layout.</summary>
    private void PauseWebViews(bool pause)
    {
        foreach (AndroidWebView.ClipContainer container in _webViewContainers)
        {
            if (container.ChildCount > 0 && container.GetChildAt(0) is global::Android.Webkit.WebView webView)
            {
                if (pause)
                {
                    webView.OnPause();
                }
                else
                {
                    webView.OnResume();
                }
            }
        }
    }

    /// <summary>Main thread: a new activity took over the windows: the web views move to its layout.</summary>
    private void ReattachWebViews()
    {
        foreach (AndroidWebView.ClipContainer container in _webViewContainers.ToArray())
        {
            AttachWebViewContainer(container);
        }
    }

    /// <summary>
    ///  Main thread: draws the popups and tooltips that are above the topmost window holding a web view again, above the
    ///  web views (the native web views cover the WinForms-NT view, which drew them first).
    /// </summary>
    private void DrawAboveWebViews(ACanvas canvas)
    {
        IReadOnlyList<AndroidWindow> windows = VisibleWindows;
        int host = -1;
        AndroidWebView[] views;
        lock (_lock)
        {
            views = [.. _webViews];
        }

        for (int i = windows.Count - 1; i >= 0 && host < 0; i--)
        {
            foreach (AndroidWebView view in views)
            {
                if (view.Host == windows[i])
                {
                    host = i;
                    break;
                }
            }
        }

        if (host < 0)
        {
            return;
        }

        float density = Density;
        for (int i = host + 1; i < windows.Count; i++)
        {
            if (!windows[i].IsFullScreen)
            {
                windows[i].Draw(canvas, density);
            }
        }
    }

    /// <summary>The transparent view above the web views that redraws the popups (it takes no touches).</summary>
    private sealed class WebViewOverlay : AView
    {
        private readonly AndroidPlatform _platform;

        public WebViewOverlay(AContext context, AndroidPlatform platform)
            : base(context)
        {
            _platform = platform;
            Clickable = false;
            Focusable = false;
        }

        protected override void OnDraw(ACanvas? canvas)
        {
            if (canvas is not null)
            {
                _platform.DrawAboveWebViews(canvas);
            }
        }

        public override bool OnTouchEvent(global::Android.Views.MotionEvent? e) => false;
    }
}
