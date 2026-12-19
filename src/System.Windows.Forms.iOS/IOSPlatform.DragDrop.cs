// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using CoreGraphics;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

// Drag and drop with other apps (iPad: split view, slide over, Stage Manager) and inside the app (iPhone too, iOS 15+).
//  - Drop target: a UIDropInteraction on the WinFormsView. Its session updates become IPlatformDropTarget.OnDragOver of
//    the window under the finger (with the operations the session allows), the proposal is the effect the control
//    chose; another app's items give their data only when they are dropped: until then the drop targets see the formats
//    of their type identifiers (PlatformDataContent.IsPending). On the drop the NSItemProviders are loaded: text, HTML,
//    RTF, images (as PNG, also as a file) and files (copied into a folder of the temporary directory).
//  - Drag source: UIKit starts drags only from its own gesture (a long press, then a move): there is no API to start one
//    from code. WinForms starts a drag from a mouse move (Control.DoDragDrop). The touch layer therefore probes on a long
//    press: a still finger is moved by the drag size for the control (and back when it starts no drag). When the control
//    calls DoDragDrop then, the drag waits for UIKit's lift (UIDragInteraction asks for its items a little later); the
//    session carries the content to other apps, the app's own windows get its original data object through the drop
//    interaction, and the operation of the session's end is the result. When UIKit does not lift the drag (the finger
//    moved first, or the drag started from a quick move), the drag stays inside the app: the touches drive the drop
//    targets of the app's windows, as with the desktop's drag loop.
public sealed partial class IOSPlatform : IPlatformDragSource
{
    /// <summary>The largest drag preview, in points.</summary>
    private static readonly Size MaxPreviewSize = new(220, 220);

    /// <summary>The marker of this app's drag items (<c>UIDragItem.localObject</c>).</summary>
    private static readonly NSString s_dragMarker = new("WinFormsNT.Drag");

    private UIDropInteraction? _dropInteraction;
    private UIDragInteraction? _dragInteraction;
    private WinFormsDropDelegate? _dropDelegate;     // the interactions hold their delegates weakly
    private WinFormsDragDelegate? _dragDelegate;
    private OwnDrag? _ownDrag;                       // the drag started by DoDragDrop
    private bool _probing;                           // the touch layer's long-press probe is running
    private IOSWindow? _dropWindow;                  // the window under the current drag
    private PlatformDataContent? _dropContent;       // what the drop targets see during the current drag
    private DragDropEffects _dropAllowed;
    private DragDropEffects _dropEffect;
    private bool _dropLoading;                       // a drop of another app is loading its items

    /// <summary>Drags run in UIKit's drag and drop, so other apps can be drop targets and drag sources.</summary>
    public IPlatformDragSource? DragSource => this;

    /// <summary>Adds the drop and drag interactions to the view (main thread).</summary>
    internal void InstallDragAndDrop()
    {
        _dropDelegate = new WinFormsDropDelegate(this);
        _dropInteraction = new UIDropInteraction(_dropDelegate);
        View.AddInteraction(_dropInteraction);

        // Disabled by default on iPhone, where drags stay inside the app (iOS 15+).
        _dragDelegate = new WinFormsDragDelegate(this);
        _dragInteraction = new UIDragInteraction(_dragDelegate) { Enabled = true };
        View.AddInteraction(_dragInteraction);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag source
    // ---------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        if (_ownDrag is not null || data.IsEmpty || allowedEffects == DragDropEffects.None || _touchMode != TouchMode.Mouse || _touchWindow is null)
        {
            // Drags follow a finger: none is down.
            return DragDropEffects.None;
        }

        _dragCount++;
        OwnDrag drag = new(data, allowedEffects, giveFeedback)
        {
            // Started by the long-press probe: UIKit may lift it; else it stays in the app.
            State = _probing ? DragState.Waiting : DragState.Local,
            Preview = CreatePreview(),
        };
        _ownDrag = drag;
        StartDrop(data, allowedEffects);
        try
        {
            while (!drag.Ended)
            {
                ProcessEvents(TimeSpan.FromMilliseconds(100));

                // UIKit canceled the touch without lifting a drag.
                if (drag.State == DragState.Waiting && drag.CanceledAt != 0 && Environment.TickCount64 - drag.CanceledAt > 1000)
                {
                    DropLeave();
                    drag.End(DragDropEffects.None);
                }
            }

            return drag.Result & allowedEffects;
        }
        finally
        {
            _ownDrag = null;
            drag.Preview?.Dispose();
            ResetDrop();

            // The finger that started the drag belongs to the drag: the touch ends without a click.
            CancelLongPress();
            _buttons = MouseButtons.None;
            _touchMode = TouchMode.Ignore;
            _touchWindow = null;
        }
    }

    /// <summary>
    ///  After a long press of a still finger (touch layer): moves the pointer by the drag size so that a drag source
    ///  starts its drag (<see cref="DoDragDrop"/>) while UIKit can still lift it, and back when no drag started.
    /// </summary>
    private void ProbeDrag()
    {
        if (_touchWindow is not { } window || _ownDrag is not null || window.TopLevel is not { } top)
        {
            return;
        }

        Point local = Local(window, _touchDown);
        if (top.HitTest(local, out _) is not { Enabled: true } hit || hit.NTIsTouchDragged)
        {
            // Scroll bars, track bars, splitters: their thumb would move.
            return;
        }

        Size size = Metrics.DragSize;
        bool dragged;
        _probing = true;
        try
        {
            long before = _dragCount;
            window.Sink.OnMouseMove(new Point(local.X + size.Width + 1, local.Y));
            dragged = _dragCount != before;
        }
        finally
        {
            _probing = false;
        }

        if (!dragged && _touchWindow == window && _touchMode == TouchMode.Mouse)
        {
            window.Sink.OnMouseMove(local);
        }
    }

    /// <summary>Counts the drags started (the probe tells whether its move started one).</summary>
    private long _dragCount;

    /// <summary>
    ///  A touch while the application's drag runs (touch layer). Returns whether the drag took it: without a UIKit session,
    ///  the finger moves the drag over the app's windows and drops it when lifted.
    /// </summary>
    private bool OnDragTouch(IOSTouchSample e)
    {
        if (_ownDrag is not { } drag)
        {
            return false;
        }

        Point screen = new((int)e.X, (int)e.Y);
        if (drag.State == DragState.Waiting && e.Action == IOSTouchAction.Move
            && Math.Abs(e.X - _touchDownX) + Math.Abs(e.Y - _touchDownY) > TouchSlop)
        {
            // The finger moved before UIKit lifted the drag: it stays in the app.
            drag.State = DragState.Local;
        }

        if (drag.State == DragState.Waiting && e.Action == IOSTouchAction.Cancel)
        {
            // Maybe UIKit took the touch to lift the drag: wait a little for its session.
            drag.CanceledAt = Environment.TickCount64;
            return true;
        }

        if (drag.State is DragState.Local or DragState.Waiting)
        {
            switch (e.Action)
            {
                case IOSTouchAction.Move:
                    _cursor = screen;
                    if (drag.State == DragState.Local)
                    {
                        DropOver(screen);
                    }

                    break;
                case IOSTouchAction.Up:
                    _cursor = screen;
                    DragDropEffects effect = DropAt(screen, null);
                    drag.End(drag.DropEffect ?? effect);
                    break;
                case IOSTouchAction.Cancel:
                    DropLeave();
                    drag.End(DragDropEffects.None);
                    break;
            }
        }

        // In a UIKit session the touches were canceled: the session reports the drag.
        return true;
    }

    /// <summary>The drag preview: the image given to DoDragDrop, or a snapshot of the source control.</summary>
    private static UIImage? CreatePreview()
    {
        using Bitmap? image = NTDragDrop.CreatePlatformDragImage(MaxPreviewSize, out _);
        if (image is null)
        {
            return null;
        }

        using MemoryStream stream = new();
        image.Save(stream, ImageFormat.Png);
        using NSData data = NSData.FromArray(stream.ToArray());
        return UIImage.LoadFromData(data);
    }

    /// <summary>
    ///  The drag items of a content: one item with its text, HTML, RTF and image representations (richest first), and one
    ///  item per file.
    /// </summary>
    public static NSItemProvider[] CreateItemProviders(PlatformDataContent content)
    {
        List<NSItemProvider> providers = [];
        List<(string Type, byte[] Data)> representations = [];
        if (content.Html is not null)
        {
            representations.Add((MobileDragData.HtmlType, Encoding.UTF8.GetBytes(MobileDragData.HtmlFromClipboardFormat(content.Html))));
        }

        if (content.Rtf is not null)
        {
            representations.Add((MobileDragData.RtfType, Encoding.UTF8.GetBytes(content.Rtf)));
        }

        if (content.Png is { Length: > 0 } png)
        {
            representations.Add((MobileDragData.PngType, png));
        }

        if (content.Text is not null)
        {
            representations.Add((MobileDragData.TextType, Encoding.UTF8.GetBytes(content.Text)));
        }

        if (representations.Count > 0)
        {
            NSItemProvider provider = new();
            foreach ((string type, byte[] bytes) in representations)
            {
                provider.RegisterDataRepresentation(type, NSItemProviderRepresentationVisibility.All, completion =>
                {
                    completion(NSData.FromArray(bytes), null!);
                    return null!;
                });
            }

            if (content.Png is not null && content.Text is null)
            {
                provider.SuggestedName = "image.png";
            }

            providers.Add(provider);
        }

        foreach (string file in content.Files ?? [])
        {
            if (File.Exists(file) && NSUrl.FromFilename(file) is { } url)
            {
                providers.Add(new NSItemProvider(url) { SuggestedName = Path.GetFileName(file) });
            }
        }

        return [.. providers];
    }

    /// <summary>UIKit lifts a drag (main thread): the items of the application's drag waiting for it, or none.</summary>
    internal UIDragItem[] GetItemsForBeginningSession(IUIDragSession session)
    {
        if (_ownDrag is not { State: DragState.Waiting } drag)
        {
            return [];
        }

        UIDragItem[] items = [.. CreateItemProviders(drag.Content).Select(p => new UIDragItem(p) { LocalObject = s_dragMarker })];
        if (items.Length > 0)
        {
            drag.State = DragState.Session;
            session.LocalContext = s_dragMarker;
        }

        return items;
    }

    /// <summary>
    ///  The lift preview of the application's drag items: the preview image under the finger, or a small badge (the
    ///  default preview would be a snapshot of the whole view).
    /// </summary>
    internal UITargetedDragPreview? GetPreviewForLiftingItem(UIDragItem item, IUIDragSession session)
    {
        if (_ownDrag is not { } drag)
        {
            return null;
        }

        UIView view = drag.Preview is { } image
            ? new UIImageView(image) { Frame = new CGRect(0, 0, image.Size.Width, image.Size.Height) }
            : new UIView(new CGRect(0, 0, 44, 44)) { BackgroundColor = UIColor.SystemBlue };
        CGPoint center = session.LocationInView(View);
        return new UITargetedDragPreview(view, new UIDragPreviewParameters(), new UIDragPreviewTarget(View, center));
    }

    /// <summary>Whether the application's drag allows a move.</summary>
    internal bool SessionAllowsMove => _ownDrag is { } drag && (drag.Allowed & DragDropEffects.Move) != 0;

    /// <summary>The UIKit session of the application's drag ended with <paramref name="operation"/>.</summary>
    internal void OnDragSessionEnded(UIDropOperation operation)
    {
        if (_ownDrag is { State: DragState.Session } drag)
        {
            drag.End(drag.DropEffect ?? MobileDragData.FromDropOperation((MobileDragData.DropOperation)(ulong)operation));
            Wakeup();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drop target
    // ---------------------------------------------------------------------------------------------------------

    private void StartDrop(PlatformDataContent content, DragDropEffects allowed)
    {
        _dropContent = content;
        _dropAllowed = allowed;
        _dropEffect = DragDropEffects.None;
    }

    private void ResetDrop()
    {
        _dropWindow = null;
        _dropContent = null;
        _dropEffect = DragDropEffects.None;
        _dropAllowed = DragDropEffects.None;
    }

    /// <summary>The drag is at <paramref name="screen"/>: the window under it is the drop target. Returns its effect.</summary>
    private DragDropEffects DropOver(Point screen)
    {
        if (_dropContent is null)
        {
            return DragDropEffects.None;
        }

        IOSWindow? window = DropWindowAt(screen);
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
        ScheduleFlush();
        return effect;
    }

    private void DropLeave()
    {
        (_dropWindow?.Sink as IPlatformDropTarget)?.OnDragLeave();
        _dropWindow = null;
        _dropEffect = DragDropEffects.None;
        ScheduleFlush();
    }

    /// <summary>
    ///  Drops at <paramref name="screen"/> with <paramref name="content"/> (the data loaded from another app's items, or
    ///  <see langword="null"/> for the current content). Returns the effect performed.
    /// </summary>
    private DragDropEffects DropAt(Point screen, PlatformDataContent? content)
    {
        if (content is not null)
        {
            _dropContent ??= content;
        }

        DragDropEffects effect = DropOver(screen);
        IOSWindow? window = _dropWindow;
        if (effect == DragDropEffects.None || window?.Sink is not IPlatformDropTarget target)
        {
            DropLeave();
            return DragDropEffects.None;
        }

        DragDropEffects result = target.OnDragDrop(Local(window, screen), content ?? _dropContent!, 0, _dropAllowed) & _dropAllowed;
        if (_ownDrag is { } drag)
        {
            drag.DropEffect = result;
        }

        _dropWindow = null;
        _dropEffect = DragDropEffects.None;
        ScheduleFlush();
        return result;
    }

    /// <summary>The topmost visible window under <paramref name="screen"/> (tooltips excluded).</summary>
    private IOSWindow? DropWindowAt(Point screen)
    {
        IReadOnlyList<IOSWindow> windows = VisibleWindows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            IOSWindow window = windows[i];
            if (window.Kind != PlatformWindowKind.Tooltip && window.Bounds.Contains(screen))
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>Whether a drop session comes from the application's own drag.</summary>
    private bool IsOwnSession(IUIDropSession session)
        => _ownDrag is { State: DragState.Session } && session.LocalDragSession?.LocalContext is NSString context && context == s_dragMarker;

    /// <summary>A drop session entered or moved over the view (main thread): the proposal of the target under it.</summary>
    internal UIDropOperation OnDropSessionUpdated(IUIDropSession session)
    {
        CGPoint point = session.LocationInView(View);
        Point screen = new((int)point.X, (int)point.Y);
        if (IsOwnSession(session))
        {
            OwnDrag own = _ownDrag!;
            _dropContent ??= own.Content;
            _dropAllowed = own.Allowed;
        }
        else if (_dropContent is null)
        {
            MobileDragData.Kinds kinds = MobileDragData.Kinds.None;
            foreach (UIDragItem item in session.Items)
            {
                kinds |= MobileDragData.FromTypeIdentifiers(item.ItemProvider.RegisteredTypeIdentifiers);
            }

            StartDrop(MobileDragData.PendingContent(kinds), MobileDragData.SessionAllowedEffects(null, allowsMove: false));
        }

        return (UIDropOperation)(ulong)UpdateDrop(screen);
    }

    /// <summary>Runs the drag over (WinForms code) for a UIKit callback, and the proposal of its effect.</summary>
    private MobileDragData.DropOperation UpdateDrop(Point screen)
        => MobileDragData.ToDropOperation(DropOver(screen));

    /// <summary>The drop session left the view.</summary>
    internal void OnDropSessionExited()
    {
        if (!_dropLoading)
        {
            DropLeave();
        }
    }

    /// <summary>The drop session ended (after a drop or not).</summary>
    internal void OnDropSessionEnded()
    {
        if (_dropLoading)
        {
            return;
        }

        if (_dropWindow is not null)
        {
            DropLeave();
        }

        if (_ownDrag is null)
        {
            ResetDrop();
        }
    }

    /// <summary>The session was dropped on the view (main thread): the application's data, or the loaded items of another app.</summary>
    internal void OnPerformDrop(IUIDropSession session)
    {
        CGPoint point = session.LocationInView(View);
        Point screen = new((int)point.X, (int)point.Y);
        if (IsOwnSession(session))
        {
            DropAt(screen, null);
            return;
        }

        PerformDrop(screen, [.. session.Items.Select(i => i.ItemProvider)]);
    }

    private void PerformDrop(Point screen, NSItemProvider[] providers)
    {
        _dropLoading = true;
        LoadContent(providers, content => Post(() =>
        {
            _dropLoading = false;
            DropAt(screen, content);
            ResetDrop();
        }));
    }

    /// <summary>
    ///  Loads the data of dropped items (their providers call back on other threads), then calls
    ///  <paramref name="completed"/> with the content (on any thread).
    /// </summary>
    internal static void LoadContent(NSItemProvider[] providers, Action<PlatformDataContent> completed)
    {
        object sync = new();
        MobileDragData.ContentBuilder builder = new();
        string? directory = null;
        int pending = 1;

        void Done()
        {
            if (Interlocked.Decrement(ref pending) == 0)
            {
                PlatformDataContent content;
                lock (sync)
                {
                    content = builder.Build();
                }

                completed(content);
            }
        }

        string DropDirectory()
        {
            lock (sync)
            {
                return directory ??= MobileDragData.CreateDropDirectory(Path.GetTempPath());
            }
        }

        void LoadData(NSItemProvider provider, string type, Action<byte[]> use)
        {
            Interlocked.Increment(ref pending);
            provider.LoadDataRepresentation(type, (data, error) =>
            {
                try
                {
                    if (data is not null)
                    {
                        byte[] bytes = data.ToArray();
                        lock (sync)
                        {
                            use(bytes);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"cannot read the dropped {type}: {ex.Message}");
                }
                finally
                {
                    Done();
                }
            });
        }

        foreach (NSItemProvider provider in providers)
        {
            string[] types = provider.RegisteredTypeIdentifiers ?? [];
            MobileDragData.Kinds kinds = MobileDragData.FromTypeIdentifiers(types);
            string? name = provider.SuggestedName;
            if ((kinds & MobileDragData.Kinds.Html) != 0)
            {
                LoadData(provider, MobileDragData.HtmlType, bytes => builder.AddHtml(MobileDragData.DecodeText(bytes)));
            }

            if ((kinds & MobileDragData.Kinds.Rtf) != 0)
            {
                LoadData(provider, MobileDragData.RtfType, bytes => builder.AddRtf(Encoding.Latin1.GetString(bytes)));
            }

            if ((kinds & MobileDragData.Kinds.Text) != 0 && MobileDragData.PickTypeIdentifier(types, MobileDragData.Kinds.Text) is { } textType)
            {
                LoadData(provider, textType, bytes => builder.AddText(MobileDragData.DecodeText(bytes, textType.Contains("utf16", StringComparison.Ordinal))));
            }

            if ((kinds & MobileDragData.Kinds.Image) != 0 && MobileDragData.PickTypeIdentifier(types, MobileDragData.Kinds.Image) is { } imageType)
            {
                // The image as PNG, and as a file.
                LoadData(provider, imageType, bytes =>
                {
                    builder.AddImage(bytes);
                    string mime = imageType switch
                    {
                        "public.png" => "image/png",
                        "public.jpeg" => "image/jpeg",
                        "com.compuserve.gif" => "image/gif",
                        "public.tiff" => "image/tiff",
                        "public.heic" => "image/heic",
                        _ => "image/png",
                    };
                    string path = MobileDragData.DropFilePath(DropDirectory(), name, mime);
                    File.WriteAllBytes(path, bytes);
                    builder.AddFile(path);
                });
            }
            else if ((kinds & MobileDragData.Kinds.File) != 0 && FileType(types) is { } fileType)
            {
                Interlocked.Increment(ref pending);
                provider.LoadFileRepresentation(fileType, (url, error) =>
                {
                    try
                    {
                        // The file exists only during the callback: copied into the drop folder.
                        if (url?.Path is { } source && File.Exists(source))
                        {
                            // The copy keeps the file's own name; the suggested name can be a generic type
                            // description ("PDF document" for a file URL on iOS 26), so it is only the fallback.
                            string fileName = Path.GetFileName(source) is { Length: > 0 } own ? own
                                : name is null ? "item" : Path.HasExtension(name) ? name : name + Path.GetExtension(source);
                            string path = MobileDragData.DropFilePath(DropDirectory(), fileName, null);
                            File.Copy(source, path);
                            lock (sync)
                            {
                                builder.AddFile(path);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"cannot copy the dropped {fileType}: {ex.Message}");
                    }
                    finally
                    {
                        Done();
                    }
                });
            }

            if ((kinds & MobileDragData.Kinds.Url) != 0 && provider.CanLoadObject(typeof(NSUrl)))
            {
                Interlocked.Increment(ref pending);
                provider.LoadObject<NSUrl>((url, error) =>
                {
                    try
                    {
                        if (url?.AbsoluteString is { } link)
                        {
                            lock (sync)
                            {
                                builder.AddLink(link);
                            }
                        }
                    }
                    finally
                    {
                        Done();
                    }
                });
            }
        }

        Done();
    }

    /// <summary>The type a file item is read as: its first public type that is not text, a URL or private to Apple.</summary>
    private static string? FileType(string[] types)
        => types.FirstOrDefault(t => t != "public.url" && !t.StartsWith("com.apple.", StringComparison.Ordinal) && !t.StartsWith("dyn.", StringComparison.Ordinal))
            ?? types.FirstOrDefault();

    // ---------------------------------------------------------------------------------------------------------
    // Automation (UI tests, the smoke mode of the samples)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Simulates a drag of another app carrying <paramref name="providers"/> that moves from <paramref name="from"/> to
    ///  <paramref name="to"/> (logical screen coordinates) and is dropped there, through the same path as the drop
    ///  interaction's session callbacks. Returns the proposal at the drop point (the drop then loads the items).
    /// </summary>
    public UIDropOperation SimulateDrop(Point from, Point to, NSItemProvider[] providers)
    {
        MobileDragData.Kinds kinds = MobileDragData.Kinds.None;
        foreach (NSItemProvider provider in providers)
        {
            kinds |= MobileDragData.FromTypeIdentifiers(provider.RegisteredTypeIdentifiers ?? []);
        }

        StartDrop(MobileDragData.PendingContent(kinds), MobileDragData.SessionAllowedEffects(null, allowsMove: false));
        MobileDragData.DropOperation operation = MobileDragData.DropOperation.Cancel;
        for (int i = 0; i <= 4; i++)
        {
            operation = UpdateDrop(new Point(from.X + ((to.X - from.X) * i / 4), from.Y + ((to.Y - from.Y) * i / 4)));
        }

        if (operation is MobileDragData.DropOperation.Copy or MobileDragData.DropOperation.Move)
        {
            PerformDrop(to, providers);
        }
        else
        {
            DropLeave();
            ResetDrop();
        }

        return (UIDropOperation)(ulong)operation;
    }

    /// <summary>
    ///  Simulates a finger that goes down at <paramref name="from"/>, stays still <paramref name="holdMilliseconds"/>
    ///  (a long press: 450 ms or more), moves to <paramref name="to"/> in <paramref name="moveMilliseconds"/> and is
    ///  lifted, through the same path as real touches (UIKit does not lift a drag for simulated touches: a drag started
    ///  by the application stays inside it).
    /// </summary>
    public void SimulateDrag(Point from, Point to, int holdMilliseconds = 600, int moveMilliseconds = 400)
    {
        long now = (long)(NSProcessInfo.ProcessInfo.SystemUptime * 1000);
        OnTouch(new IOSTouchSample(IOSTouchAction.Down, from.X, from.Y, 1, from.X, from.Y, now));
        const int Steps = 8;
        for (int i = 1; i <= Steps; i++)
        {
            int step = i;
            int at = holdMilliseconds + (moveMilliseconds * step / Steps);
            float x = from.X + ((to.X - from.X) * step / (float)Steps);
            float y = from.Y + ((to.Y - from.Y) * step / (float)Steps);
            NSTimer.CreateScheduledTimer(at / 1000.0, false, _ => OnTouch(new IOSTouchSample(IOSTouchAction.Move, x, y, 1, x, y, now + at)));
        }

        int end = holdMilliseconds + moveMilliseconds + 50;
        NSTimer.CreateScheduledTimer(end / 1000.0, false, _ => OnTouch(new IOSTouchSample(IOSTouchAction.Up, to.X, to.Y, 1, to.X, to.Y, now + end)));
    }

    /// <summary>Whether a drag started by the application is running.</summary>
    public bool IsDragging => _ownDrag is not null;

    private enum DragState
    {
        /// <summary>Started by the long-press probe: UIKit may lift it (then <see cref="Session"/>).</summary>
        Waiting,

        /// <summary>A UIKit drag session carries it (to other apps and to the app's windows).</summary>
        Session,

        /// <summary>Inside the app: the touches drive it.</summary>
        Local,
    }

    /// <summary>A drag started by <see cref="DoDragDrop"/>.</summary>
    private sealed class OwnDrag(PlatformDataContent content, DragDropEffects allowed, Func<DragDropEffects, bool>? giveFeedback)
    {
        public PlatformDataContent Content { get; } = content;

        public DragDropEffects Allowed { get; } = allowed;

        public Func<DragDropEffects, bool>? GiveFeedback { get; } = giveFeedback;

        public DragState State { get; set; }

        public UIImage? Preview { get; init; }

        /// <summary>When UIKit canceled the touch of a waiting drag (<see cref="Environment.TickCount64"/>), or 0.</summary>
        public long CanceledAt { get; set; }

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

/// <summary>The drop interaction delegate of the <see cref="WinFormsView"/> (main thread).</summary>
internal sealed class WinFormsDropDelegate(IOSPlatform platform) : UIDropInteractionDelegate
{
    public override bool CanHandleSession(UIDropInteraction interaction, IUIDropSession session) => true;

    public override UIDropProposal SessionDidUpdate(UIDropInteraction interaction, IUIDropSession session)
        => new(platform.OnDropSessionUpdated(session));

    public override void SessionDidExit(UIDropInteraction interaction, IUIDropSession session) => platform.OnDropSessionExited();

    public override void SessionDidEnd(UIDropInteraction interaction, IUIDropSession session) => platform.OnDropSessionEnded();

    public override void PerformDrop(UIDropInteraction interaction, IUIDropSession session) => platform.OnPerformDrop(session);
}

/// <summary>The drag interaction delegate of the <see cref="WinFormsView"/> (main thread).</summary>
internal sealed class WinFormsDragDelegate(IOSPlatform platform) : UIDragInteractionDelegate
{
    public override UIDragItem[] GetItemsForBeginningSession(UIDragInteraction interaction, IUIDragSession session)
        => platform.GetItemsForBeginningSession(session);

    public override UITargetedDragPreview? GetPreviewForLiftingItem(UIDragInteraction interaction, UIDragItem item, IUIDragSession session)
        => platform.GetPreviewForLiftingItem(item, session);

    public override bool SessionAllowsMoveOperation(UIDragInteraction interaction, IUIDragSession session) => platform.SessionAllowsMove;

    public override bool SessionIsRestrictedToDraggingApplication(UIDragInteraction interaction, IUIDragSession session) => false;

    public override void SessionDidEnd(UIDragInteraction interaction, IUIDragSession session, UIDropOperation operation)
        => platform.OnDragSessionEnded(operation);
}
