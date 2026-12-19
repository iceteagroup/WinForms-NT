// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using AClipData = Android.Content.ClipData;
using AClipDescription = Android.Content.ClipDescription;
using ADragAction = Android.Views.DragAction;
using ADragEvent = Android.Views.DragEvent;
using AUri = Android.Net.Uri;

namespace System.Windows.Forms.Platform.Android;

// Drag and drop with other apps (split screen, multi-window, tablets, ChromeOS, DeX) and inside the app.
//  - Drop target: the OnDragListener of the WinFormsView (WinFormsDragListener, main thread) queues the drag to the
//    UI thread, where the window under the finger gets IPlatformDropTarget.OnDragOver/OnDragLeave/OnDragDrop. Android
//    gives the data of another app's drag only with ACTION_DROP: until then the drop targets see the formats of its
//    ClipDescription (PlatformDataContent.IsPending). On the drop, text, HTML and URIs are read (content:// URIs
//    through the ContentResolver, with the drag and drop permissions of the activity, into files of the cache folder;
//    the first image also as PNG).
//  - Drag source: DoDragDrop (UI thread, from a mouse move with the finger down: the touch layer turns a long press
//    then a move into a mouse drag) starts View.startDragAndDrop with DRAG_FLAG_GLOBAL on the main thread, with a drag
//    shadow (the image given to DoDragDrop or a snapshot of the source control) and files shared through
//    WinFormsFileProvider (DRAG_FLAG_GLOBAL_URI_READ), then runs the UI thread's events until ACTION_DRAG_ENDED: the
//    app's own windows are drop targets with the original data object; another app's answer (accepted or not) is the
//    effect.
public sealed partial class AndroidPlatform : IPlatformDragSource
{
    /// <summary>The largest drag shadow, in logical units.</summary>
    private static readonly Size MaxShadowSize = new(220, 220);

    private WinFormsDragListener? _dragListener;
    private OwnDrag? _ownDrag;                       // the drag started by DoDragDrop (UI thread)
    private AndroidWindow? _dropWindow;              // the window under the current drag (UI thread)
    private PlatformDataContent? _dropContent;       // what the drop targets see during the current drag (UI thread)
    private DragDropEffects _dropAllowed;
    private DragDropEffects _dropEffect;

    /// <summary>Drags run in Android's drag and drop, so other apps can be drop targets and drag sources.</summary>
    public IPlatformDragSource? DragSource => this;

    /// <summary>The object that marks the drags of this app (<c>DragEvent.getLocalState</c>).</summary>
    private readonly Java.Lang.Object _dragToken = new Java.Lang.String("WinFormsNT.Drag");

    /// <summary>Makes <paramref name="view"/> a drop target (main thread).</summary>
    internal void AttachDragAndDrop(WinFormsView view)
    {
        _dragListener ??= new WinFormsDragListener(this);
        view.SetOnDragListener(_dragListener);
    }

    /// <summary>Whether a drag started by the application is running (touches are not delivered meanwhile).</summary>
    internal bool IsDraggingOut => _ownDrag is not null;

    // ---------------------------------------------------------------------------------------------------------
    // Drag source (UI thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        if (_ownDrag is not null || data.IsEmpty || allowedEffects == DragDropEffects.None || _touchMode != TouchMode.Mouse)
        {
            // Android drags follow a finger (or a pressed mouse button): none is down.
            return DragDropEffects.None;
        }

        byte[]? shadow = null;
        Point touchPoint = Point.Empty;
        using (Bitmap? image = NTDragDrop.CreatePlatformDragImage(MaxShadowSize, out touchPoint))
        {
            if (image is not null)
            {
                using MemoryStream stream = new();
                image.Save(stream, ImageFormat.Png);
                shadow = stream.ToArray();
            }
        }

        AClipData clip;
        bool uris;
        try
        {
            (clip, uris) = CreateClipData(data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            global::Android.Util.Log.Warn("WinFormsNT", $"Cannot start the drag: {ex.Message}");
            return DragDropEffects.None;
        }

        OwnDrag drag = new(data, allowedEffects, giveFeedback);
        _ownDrag = drag;
        float density = Density;
        global::Android.Views.DragFlags flags = global::Android.Views.DragFlags.Global
            | (uris ? global::Android.Views.DragFlags.GlobalUriRead : 0);
        RunOnMainThread(() =>
        {
            bool started = false;
            try
            {
                WinFormsDragShadow builder = new(View, shadow, touchPoint, density);
                started = View.StartDragAndDrop(clip, builder, _dragToken, (int)flags);
            }
            catch (Java.Lang.Exception ex)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"startDragAndDrop failed: {ex.Message}");
            }

            if (!started)
            {
                Post(() => drag.End(DragDropEffects.None));
            }
        });

        try
        {
            // The drag runs in Android; its events (and the drops on this app's windows) come back as posted events.
            while (!drag.Ended)
            {
                ProcessEvents(TimeSpan.FromMilliseconds(100));
            }

            return drag.Result & allowedEffects;
        }
        finally
        {
            _ownDrag = null;

            // The finger that started the drag belongs to the drag: the touch ends without a click.
            _buttons = MouseButtons.None;
            _touchMode = TouchMode.Ignore;
            _touchWindow = null;
        }
    }

    /// <summary>The clip of a drag started by the application, and whether it holds content URIs.</summary>
    private (AClipData Clip, bool Uris) CreateClipData(PlatformDataContent data)
    {
        List<AClipData.Item> items = [];
        bool uris = false;
        string? html = data.Html is null ? null : MobileDragData.HtmlFromClipboardFormat(data.Html);
        if (data.Text is not null || html is not null)
        {
            items.Add(html is null ? new AClipData.Item(data.Text) : new AClipData.Item(data.Text ?? string.Empty, html));
        }

        global::Android.Content.Context context = Activity;
        if (data.Png is { Length: > 0 } png)
        {
            string directory = Path.Combine(context.CacheDir!.AbsolutePath, "winformsnt-drag", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "image.png");
            File.WriteAllBytes(path, png);
            items.Add(new AClipData.Item(WinFormsFileProvider.GetUriForFile(context, path)));
            uris = true;
        }

        foreach (string file in data.Files ?? [])
        {
            if (File.Exists(file))
            {
                items.Add(new AClipData.Item(WinFormsFileProvider.GetUriForFile(context, file)));
                uris = true;
            }
        }

        if (items.Count == 0)
        {
            items.Add(new AClipData.Item(string.Empty));
        }

        AClipData clip = new(new AClipDescription("WinForms-NT", MobileDragData.MimeTypes(data)), items[0]);
        for (int i = 1; i < items.Count; i++)
        {
            clip.AddItem(items[i]);
        }

        return (clip, uris);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag events (posted by WinFormsDragListener; UI thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A drag started (this app's or another app's): the formats it announces.</summary>
    private void OnDragStarted(MobileDragData.Kinds kinds, bool own)
    {
        ResetDrop();
        _dropContent = own && _ownDrag is { } drag ? drag.Content : MobileDragData.PendingContent(kinds);
        _dropAllowed = own && _ownDrag is { } ownDrag ? ownDrag.Allowed : MobileDragData.ExternalAllowedEffects;
    }

    /// <summary>The drag moved to <paramref name="screen"/> (logical units): the window under it is the drop target.</summary>
    private DragDropEffects OnDragLocation(Point screen)
    {
        if (_dropContent is null)
        {
            return DragDropEffects.None;
        }

        AndroidWindow? window = DropWindowAt(screen);
        if (window != _dropWindow)
        {
            (_dropWindow?.Sink as IPlatformDropTarget)?.OnDragLeave();
            _dropWindow = window;
        }

        DragDropEffects effect = window?.Sink is IPlatformDropTarget target
            ? target.OnDragOver(Local(window, screen), _dropContent, 1, _dropAllowed) & _dropAllowed
            : DragDropEffects.None;
        if (effect != _dropEffect && _ownDrag is { } drag)
        {
            drag.GiveFeedback?.Invoke(effect);
        }

        _dropEffect = effect;
        _cursor = screen;
        return effect;
    }

    /// <summary>The drag left the view.</summary>
    private void OnDragExited()
    {
        (_dropWindow?.Sink as IPlatformDropTarget)?.OnDragLeave();
        _dropWindow = null;
        if (_dropEffect != DragDropEffects.None && _ownDrag is { } drag)
        {
            drag.GiveFeedback?.Invoke(DragDropEffects.None);
        }

        _dropEffect = DragDropEffects.None;
    }

    /// <summary>
    ///  The drag was dropped at <paramref name="screen"/>: the target under it decides, then gets the data. The decision
    ///  is given to <paramref name="answer"/> before the data is read (the main thread waits for it), which returns
    ///  whether the drop still goes on (not when the main thread stopped waiting and refused it).
    /// </summary>
    private void OnDragDropped(Point screen, Func<PlatformDataContent>? read, Func<bool, bool> answer)
    {
        DragDropEffects effect = OnDragLocation(screen);
        AndroidWindow? window = _dropWindow;
        if (!answer(effect != DragDropEffects.None))
        {
            effect = DragDropEffects.None;
        }

        if (effect == DragDropEffects.None || window?.Sink is not IPlatformDropTarget target)
        {
            OnDragExited();
            return;
        }

        PlatformDataContent content = _ownDrag is not null || read is null ? _dropContent! : read();
        DragDropEffects result = target.OnDragDrop(Local(window, screen), content, 0, _dropAllowed) & _dropAllowed;
        if (_ownDrag is { } drag)
        {
            drag.DropEffect = result;
        }

        _dropWindow = null;
        _dropEffect = DragDropEffects.None;
    }

    /// <summary>The drag ended (after a drop anywhere, or canceled); <paramref name="result"/> tells whether a target accepted it.</summary>
    private void OnDragEnded(bool own, bool result)
    {
        if (_dropWindow is not null)
        {
            OnDragExited();
        }

        ResetDrop();
        if (own && _ownDrag is { } drag)
        {
            // Dropped on a window of this app: the effect its target performed; on another app: a copy.
            drag.End(drag.DropEffect ?? MobileDragData.ExternalResult(result, drag.Allowed));
        }
    }

    private void ResetDrop()
    {
        _dropWindow = null;
        _dropContent = null;
        _dropEffect = DragDropEffects.None;
        _dropAllowed = DragDropEffects.None;
    }

    /// <summary>The topmost visible window under <paramref name="screen"/> (tooltips excluded).</summary>
    private AndroidWindow? DropWindowAt(Point screen)
    {
        IReadOnlyList<AndroidWindow> windows = VisibleWindows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            AndroidWindow window = windows[i];
            if (window.Kind != PlatformWindowKind.Tooltip && window.Bounds.Contains(screen))
            {
                return window;
            }
        }

        return null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // From the listener (main thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A drag event of the view, converted to logical units and queued to the UI thread. Main thread.</summary>
    internal bool OnDragEvent(ADragEvent e)
    {
        bool own = e.LocalState is { } state && ReferenceEquals(state, _dragToken);
        float density = Density;
        Point screen = new((int)(e.GetX() / density), (int)(e.GetY() / density));
        switch (e.Action)
        {
            case ADragAction.Started:
                MobileDragData.Kinds kinds = own ? MobileDragData.Kinds.None : MobileDragData.FromMimeTypes(MimeTypes(e.ClipDescription));
                Post(() => OnDragStarted(kinds, own));
                return true;
            case ADragAction.Entered:
                return true;
            case ADragAction.Location:
                Post(() => OnDragLocation(screen));
                return true;
            case ADragAction.Exited:
                Post(OnDragExited);
                return true;
            case ADragAction.Drop:
                return Drop(screen, own ? null : ReadClipItems(e.ClipData), own ? null : e);
            case ADragAction.Ended:
                bool result = e.Result;
                Post(() => OnDragEnded(own, result));
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    ///  A drop on the view (main thread): asks for the permissions to read another app's URIs, then lets the UI thread
    ///  decide and waits (at most 2 s) for its answer, which Android reports to the source.
    /// </summary>
    private bool Drop(Point screen, List<DropItem>? items, ADragEvent? e)
    {
        global::Android.Views.DragAndDropPermissions? permissions = null;
        if (e is not null && items is not null && items.Exists(i => i.Uri?.StartsWith("content:", StringComparison.OrdinalIgnoreCase) == true))
        {
            try
            {
                permissions = Activity.RequestDragAndDropPermissions(e);
            }
            catch (Java.Lang.Exception ex)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"No drag and drop permissions: {ex.Message}");
            }
        }

        // 0: waiting, 1: answered, 2: the main thread stopped waiting (Android waits 5 s for the result of a drop).
        int state = 0;
        bool accepted = false;
        ManualResetEventSlim answered = new();
        Post(() =>
        {
            try
            {
                OnDragDropped(screen, items is null ? null : () => ReadContent(items), value =>
                {
                    accepted = value;
                    bool inTime = Interlocked.CompareExchange(ref state, 1, 0) == 0;
                    answered.Set();
                    return inTime;
                });
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("WinFormsNT", ex.ToString());
            }
            finally
            {
                answered.Set();
                try
                {
                    permissions?.Release();
                }
                catch (Java.Lang.Exception)
                {
                }
            }
        });
        answered.Wait(4000);
        if (Interlocked.CompareExchange(ref state, 2, 0) == 0)
        {
            // The UI thread is busy: the drop is refused (and will not be performed).
            return false;
        }

        return Volatile.Read(ref accepted);
    }

    private static List<string> MimeTypes(AClipDescription? description)
    {
        List<string> types = [];
        for (int i = 0; description is not null && i < description.MimeTypeCount; i++)
        {
            if (description.GetMimeType(i) is { } type)
            {
                types.Add(type);
            }
        }

        return types;
    }

    /// <summary>An item of a dropped clip.</summary>
    private sealed record DropItem(string? Text, string? Html, string? Uri);

    private static List<DropItem> ReadClipItems(AClipData? clip)
    {
        List<DropItem> items = [];
        for (int i = 0; clip is not null && i < clip.ItemCount; i++)
        {
            AClipData.Item? item = clip.GetItemAt(i);
            if (item is not null)
            {
                items.Add(new DropItem(item.Text, item.HtmlText, item.Uri?.ToString()));
            }
        }

        return items;
    }

    /// <summary>
    ///  The data of dropped items: text, HTML, and URIs: content and file URIs become files of the cache folder (the
    ///  first image also PNG), other links text. UI thread (while the drag and drop permissions are held).
    /// </summary>
    private PlatformDataContent ReadContent(List<DropItem> items)
    {
        MobileDragData.ContentBuilder builder = new();
        string? directory = null;
        global::Android.Content.ContentResolver? resolver = Activity.ContentResolver;
        foreach (DropItem item in items)
        {
            builder.AddText(item.Text);
            builder.AddHtml(item.Html);
            if (item.Uri is not { Length: > 0 } text)
            {
                continue;
            }

            AUri uri = AUri.Parse(text)!;
            string scheme = uri.Scheme?.ToLowerInvariant() ?? string.Empty;
            try
            {
                if (scheme == "content" && resolver is not null)
                {
                    string? mime = resolver.GetType(uri);
                    directory ??= MobileDragData.CreateDropDirectory(Activity.CacheDir!.AbsolutePath);
                    string path = MobileDragData.DropFilePath(directory, DisplayName(resolver, uri), mime);
                    using (Stream? input = resolver.OpenInputStream(uri))
                    {
                        if (input is null)
                        {
                            continue;
                        }

                        using FileStream output = File.Create(path);
                        input.CopyTo(output);
                    }

                    builder.AddFile(path);
                    if (mime?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        builder.AddImage(File.ReadAllBytes(path));
                    }
                }
                else if (scheme == "file" && uri.Path is { } local && File.Exists(local))
                {
                    builder.AddFile(local);
                    if (NTMimeTypes.FromFileName(local).StartsWith("image/", StringComparison.Ordinal))
                    {
                        builder.AddImage(File.ReadAllBytes(local));
                    }
                }
                else
                {
                    builder.AddLink(text);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
            {
                global::Android.Util.Log.Warn("WinFormsNT", $"Cannot read the dropped {text}: {ex.Message}");
            }
        }

        return builder.Build();
    }

    private static string? DisplayName(global::Android.Content.ContentResolver resolver, AUri uri)
    {
        try
        {
            using global::Android.Database.ICursor? cursor = resolver.Query(uri, [global::Android.Provider.IOpenableColumns.DisplayName], null, null, null);
            if (cursor is not null && cursor.MoveToFirst() && !cursor.IsNull(0))
            {
                return cursor.GetString(0);
            }
        }
        catch (Java.Lang.Exception)
        {
        }

        return uri.LastPathSegment;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Automation (tests, the samples)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Simulates a drag of another app that moves from <paramref name="from"/> to <paramref name="to"/> (logical screen
    ///  coordinates) and is dropped there, carrying <paramref name="text"/>, <paramref name="html"/> and
    ///  <paramref name="uris"/>, through the same path as the events of the drag listener (without the permission
    ///  request, which needs a real drag event). Returns whether the drop was accepted. Do not call it from the UI
    ///  thread: it waits for it.
    /// </summary>
    public bool SimulateDrop(Point from, Point to, string? text = null, string? html = null, IReadOnlyList<string>? uris = null)
    {
        List<string> types = [];
        if (html is not null)
        {
            types.Add(MobileDragData.HtmlMime);
        }

        if (text is not null)
        {
            types.Add(MobileDragData.TextMime);
        }

        List<DropItem> items = [];
        if (text is not null || html is not null)
        {
            items.Add(new DropItem(text, html, null));
        }

        foreach (string uri in uris ?? [])
        {
            AUri parsed = AUri.Parse(uri)!;
            types.Add(parsed.Scheme == "content" ? Activity.ContentResolver?.GetType(parsed) ?? "application/octet-stream" : "text/uri-list");
            items.Add(new DropItem(null, null, uri));
        }

        MobileDragData.Kinds kinds = MobileDragData.FromMimeTypes(types);
        Post(() => OnDragStarted(kinds, own: false));
        for (int i = 0; i <= 4; i++)
        {
            Point at = new(from.X + ((to.X - from.X) * i / 4), from.Y + ((to.Y - from.Y) * i / 4));
            Post(() => OnDragLocation(at));
        }

        bool accepted = Drop(to, items, null);
        Post(() => OnDragEnded(own: false, accepted));
        return accepted;
    }

    /// <summary>A drag started by <see cref="DoDragDrop"/>.</summary>
    private sealed class OwnDrag(PlatformDataContent content, DragDropEffects allowed, Func<DragDropEffects, bool>? giveFeedback)
    {
        public PlatformDataContent Content { get; } = content;

        public DragDropEffects Allowed { get; } = allowed;

        public Func<DragDropEffects, bool>? GiveFeedback { get; } = giveFeedback;

        /// <summary>The effect performed by a window of this app the drag was dropped on.</summary>
        public DragDropEffects? DropEffect { get; set; }

        public bool Ended { get; private set; }

        public DragDropEffects Result { get; private set; }

        public void End(DragDropEffects result)
        {
            Result = result;
            Ended = true;
        }
    }
}

/// <summary>The drag listener of the <see cref="WinFormsView"/>: forwards the drag events to the platform (main thread).</summary>
internal sealed class WinFormsDragListener(AndroidPlatform platform) : Java.Lang.Object, global::Android.Views.View.IOnDragListener
{
    public bool OnDrag(global::Android.Views.View? v, ADragEvent? e)
    {
        if (e is null)
        {
            return false;
        }

        try
        {
            return platform.OnDragEvent(e);
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("WinFormsNT", ex.ToString());
            return false;
        }
    }
}

/// <summary>
///  The drag shadow of a drag started by the application: the image of the drag (scaled to the display density), or a
///  small generic badge.
/// </summary>
internal sealed class WinFormsDragShadow : global::Android.Views.View.DragShadowBuilder
{
    private readonly global::Android.Graphics.Bitmap? _bitmap;
    private readonly float _density;
    private readonly Point _touchPoint;

    internal WinFormsDragShadow(global::Android.Views.View view, byte[]? png, Point touchPoint, float density)
        : base(view)
    {
        _density = density;
        _touchPoint = touchPoint;
        if (png is not null)
        {
            _bitmap = global::Android.Graphics.BitmapFactory.DecodeByteArray(png, 0, png.Length);
        }
    }

    private (int Width, int Height) Size => _bitmap is null
        ? ((int)(40 * _density), (int)(40 * _density))
        : (Math.Max(1, (int)(_bitmap.Width * _density)), Math.Max(1, (int)(_bitmap.Height * _density)));

    public override void OnProvideShadowMetrics(global::Android.Graphics.Point? outShadowSize, global::Android.Graphics.Point? outShadowTouchPoint)
    {
        (int width, int height) = Size;
        outShadowSize?.Set(width, height);
        if (_bitmap is null)
        {
            outShadowTouchPoint?.Set(width / 2, height / 2);
        }
        else
        {
            outShadowTouchPoint?.Set(Math.Clamp((int)(_touchPoint.X * _density), 0, width), Math.Clamp((int)(_touchPoint.Y * _density), 0, height));
        }
    }

    public override void OnDrawShadow(global::Android.Graphics.Canvas? canvas)
    {
        if (canvas is null)
        {
            return;
        }

        (int width, int height) = Size;
        using global::Android.Graphics.Paint paint = new() { AntiAlias = true, FilterBitmap = true };
        if (_bitmap is not null)
        {
            paint.Alpha = 200;
            canvas.DrawBitmap(_bitmap, null, new global::Android.Graphics.Rect(0, 0, width, height), paint);
            return;
        }

        paint.Color = global::Android.Graphics.Color.Argb(200, 0, 120, 215);
        float radius = 8 * _density;
        canvas.DrawRoundRect(new global::Android.Graphics.RectF(0, 0, width, height), radius, radius, paint);
    }
}
