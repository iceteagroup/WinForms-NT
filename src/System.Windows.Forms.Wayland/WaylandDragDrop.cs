// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Sdl;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  Drag and drop with other applications through the seat's <c>wl_data_device</c> (version 3: actions), both ways.
///  <list type="bullet">
///   <item>Drops: the device's enter, motion, leave and drop events of a window are its <see cref="IPlatformDropTarget"/>
///   calls. A drag of another client announces its formats (the MIME types of <see cref="SdlDataFormats"/>: text, URIs
///   and files, HTML, RTF, PNG and other images) with empty values (<see cref="PlatformDataContent.IsPending"/>): the
///   data is only read, through pipes, when it is dropped, so a slow source never blocks the moves. The effect the
///   control under the pointer accepts is the feedback (<c>wl_data_offer.accept</c> and <c>set_actions</c>); a drop
///   is finished (<c>finish</c>) with the action the compositor chose.</item>
///   <item>Drags (<see cref="IPlatformDragSource"/>): a <c>wl_data_source</c> offering every format of the data and
///   the allowed actions, <c>start_drag</c> from the window under the pointer with the serial of the button press (the
///   compositor shows its own drag cursor, under the drag's image: <see cref="DragIcon"/>), and a loop of the event loop
///   until the source is finished or cancelled; each format is written when the target asks. The effect is the compositor's last action
///   (<c>dnd_finished</c>), none when cancelled. Escape cancels. A drag between the application's own windows gives the
///   drop targets the original data (no pipe to the application's own UI thread).</item>
///  </list>
///  Links (<see cref="DragDropEffects.Link"/>) have no Wayland action: they are not offered.
/// </summary>
internal sealed unsafe class WaylandDragDrop(WaylandPlatform platform, WaylandClipboard clipboard) : IPlatformDragSource
{
    // wl_data_device_manager.dnd_action.
    internal const uint ActionCopy = 1;
    internal const uint ActionMove = 2;
    internal const uint ActionAsk = 4;

    // The drag over a window of the application.
    private WlProxy? _offer;
    private WaylandOffer? _offerInfo;
    private WaylandWindow? _target;
    private uint _enterSerial;
    private PointF _position;
    private PlatformDataContent? _content;
    private DragDropEffects _effect;

    // The drag this application started.
    private PlatformDataContent? _localData;
    private DragDropEffects _localAllowed;
    private WlProxy? _source;

    /// <summary>Whether a drag started by this application runs.</summary>
    internal bool IsDragging => _source is not null;

    /// <summary>The actions of <paramref name="effects"/> (pure).</summary>
    internal static uint ToActions(DragDropEffects effects)
        => ((effects & DragDropEffects.Copy) != 0 ? ActionCopy : 0) | ((effects & DragDropEffects.Move) != 0 ? ActionMove : 0);

    /// <summary>The effects of actions (pure): ask lets the target choose copy or move.</summary>
    internal static DragDropEffects ToEffects(uint actions)
        => ((actions & ActionCopy) != 0 ? DragDropEffects.Copy : DragDropEffects.None)
            | ((actions & ActionMove) != 0 ? DragDropEffects.Move : DragDropEffects.None)
            | ((actions & ActionAsk) != 0 ? DragDropEffects.Copy | DragDropEffects.Move : DragDropEffects.None);

    /// <summary>
    ///  What a drag of another client announces before it is dropped (pure): one empty value for each kind of format it
    ///  offers, <see cref="PlatformDataContent.IsPending"/>.
    /// </summary>
    internal static PlatformDataContent Announced(IReadOnlyCollection<string> types) => new()
    {
        Text = SdlDataFormats.Pick(types, SdlDataFormats.TextTypes) is not null ? string.Empty : null,
        Png = SdlDataFormats.Pick(types, SdlDataFormats.ImageTypes) is not null ? [] : null,
        Files = types.Contains(SdlDataFormats.UriList) || types.Contains(SdlDataFormats.GnomeCopiedFiles) ? [] : null,
        Html = types.Contains(SdlDataFormats.Html) ? string.Empty : null,
        Rtf = SdlDataFormats.Pick(types, [SdlDataFormats.Rtf, SdlDataFormats.RtfApplication, SdlDataFormats.RichText]) is not null ? string.Empty : null,
        IsPending = true,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Drop target
    // ---------------------------------------------------------------------------------------------------------

    internal void OnEnter(uint serial, WlProxy? surface, double x, double y, WlProxy? offer, WaylandOffer? info)
    {
        ReleaseOffer();
        _offer = offer;
        _offerInfo = info;
        _enterSerial = serial;
        _target = WaylandPlatform.WindowOf(surface);
        _position = new PointF((float)x, (float)y);
        _content = _localData is { } local ? local
            : info is not null ? Announced(info.Types)
            : null;
        WaylandPlatform.Log($"drag entered {_target} with [{string.Join(", ", info?.Types ?? [])}]{(_localData is null ? string.Empty : " (own drag)")}");
        Update();
    }

    internal void OnMotion(double x, double y)
    {
        _position = new PointF((float)x, (float)y);
        Update();
    }

    internal void OnLeave()
    {
        if (_target is { IsClosed: false } window && _content is not null)
        {
            (window.Sink as IPlatformDropTarget)?.OnDragLeave();
        }

        ReleaseOffer();
    }

    private DragDropEffects Allowed()
        => _localData is not null ? _localAllowed & (DragDropEffects.Copy | DragDropEffects.Move)
            : _offerInfo is { SourceActions: not 0 } info ? ToEffects(info.SourceActions)
            : DragDropEffects.Copy;

    private static Point Logical(PointF p) => new((int)Math.Floor(p.X), (int)Math.Floor(p.Y));

    // The control under the pointer chooses an effect: the compositor and the source are told.
    private void Update()
    {
        DragDropEffects effect = DragDropEffects.None;
        if (_target is { IsClosed: false } window && window.Sink is IPlatformDropTarget target && _content is not null)
        {
            DragDropEffects allowed = Allowed();
            effect = Xdnd.Single(target.OnDragOver(Logical(_position), _content, KeyState(), allowed) & allowed);
        }

        _effect = effect;
        if (_offer is not { IsDestroyed: false } offer)
        {
            return;
        }

        string? type = effect == DragDropEffects.None ? null : _offerInfo?.Types.FirstOrDefault();
        if (type is null)
        {
            offer.Send(0 /* accept */, [Wl.UInt(_enterSerial), Wl.String(null)]);
        }
        else
        {
            unsafe
            {
                fixed (byte* p = Wl.Utf8(type))
                {
                    offer.Send(0 /* accept */, [Wl.UInt(_enterSerial), Wl.String(p)]);
                }
            }
        }

        if (offer.Version >= 3)
        {
            uint action = ToActions(effect);
            offer.Send(4 /* set_actions */, [Wl.UInt(action), Wl.UInt(action)]);
        }

        platform.Connection.Flush();
    }

    internal void OnDrop()
    {
        WlProxy? offer = _offer;
        WaylandOffer? info = _offerInfo;
        WaylandWindow? window = _target;
        PlatformDataContent? content = _content;
        DragDropEffects effect = _effect;
        if (offer is null || window is not { IsClosed: false } || window.Sink is not IPlatformDropTarget target || content is null)
        {
            ReleaseOffer();
            return;
        }

        // The compositor's choice among the actions of both sides (version 3), else the target's.
        DragDropEffects chosen = info is { Action: not 0 } ? ToEffects(info.Action) & Allowed() : effect;
        if (chosen == DragDropEffects.None)
        {
            target.OnDragLeave();
            ReleaseOffer();
            return;
        }

        if (content.IsPending && info is not null)
        {
            List<string> types = info.Types;
            content = SdlDataFormats.Decode(types, type => clipboard.Receive(offer, type));
        }

        DragDropEffects done = target.OnDragDrop(Logical(_position), content, KeyState(), chosen) & chosen;
        WaylandPlatform.Log($"dropped on {window}: {done} (the compositor chose action {info?.Action})");
        if (!offer.IsDestroyed && offer.Version >= 3 && done != DragDropEffects.None && (info?.Action ?? 0) != 0)
        {
            offer.Send(3 /* finish */);
        }

        _content = null;
        ReleaseOffer();
    }

    private void ReleaseOffer()
    {
        if (_offer is { IsDestroyed: false } offer)
        {
            clipboard.DestroyOffer(offer);
        }

        _offer = null;
        _offerInfo = null;
        _target = null;
        _content = null;
        _effect = DragDropEffects.None;
    }

    // The keys and buttons of DragEventArgs.KeyState: the drag's button (a drag always has one) and the modifiers.
    private int KeyState() => Xdnd.KeyState((platform.Seat?.XStateMask() ?? 0) | 0x100);

    // ---------------------------------------------------------------------------------------------------------
    // Drag source
    // ---------------------------------------------------------------------------------------------------------

    public DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (_source is not null || platform.DataDeviceManager is not { } manager || clipboard.Device is not { } device
            || platform.Seat is not { PointerWindow: { IsClosed: false } origin } seat || seat.Buttons == MouseButtons.None)
        {
            // No pointer button held over a window (the drag must start from its implicit grab).
            return DragDropEffects.None;
        }

        WlProxy source = manager.Create(0 /* create_data_source */, WlProtocols.Core.DataSource, [Wl.NewId]);
        foreach (string type in SdlDataFormats.MimeTypes(data))
        {
            unsafe
            {
                fixed (byte* p = Wl.Utf8(type))
                {
                    source.Send(0 /* offer */, [Wl.String(p)]);
                }
            }
        }

        if (source.Version >= 3)
        {
            source.Send(2 /* set_actions */, [Wl.UInt(Math.Max(ActionCopy, ToActions(allowedEffects)))]);
        }

        bool done = false;
        bool dropped = false;
        DragDropEffects action = DragDropEffects.None;
        DragDropEffects dropAction = DragDropEffects.None;
        DragDropEffects result = DragDropEffects.None;
        source.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // target: a MIME type the target accepts, or none
                    if (source.Version < 3)
                    {
                        action = args[0].S is null ? DragDropEffects.None : DragDropEffects.Copy;
                        giveFeedback?.Invoke(action);
                    }

                    break;
                case 1: // send: a format for the target
                    WaylandClipboard.Send(data, args[0].S ?? string.Empty, args[1].Fd);
                    if (source.Version < 3)
                    {
                        // Without actions there is no dnd_finished: the data was asked for, so it was dropped.
                        dropped = true;
                        result = action == DragDropEffects.None ? DragDropEffects.Copy : action;
                        done = true;
                    }

                    break;
                case 2: // cancelled (wlroots also sends it after dnd_finished: the drag is over then)
                    if (!done)
                    {
                        result = DragDropEffects.None;
                        done = true;
                    }

                    break;
                case 3: // dnd_drop_performed: the action at the drop is the one performed
                    dropped = true;
                    dropAction = action;
                    break;
                case 4: // dnd_finished
                    result = dropped && dropAction != DragDropEffects.None ? dropAction : action;
                    done = true;
                    break;
                case 5: // action: the action the compositor chose (none again once the drag is over, on some compositors)
                    action = ToEffects(args[0].U) & allowedEffects;
                    WaylandPlatform.Log($"drag action {action}");
                    if (!dropped)
                    {
                        giveFeedback?.Invoke(action);
                    }

                    break;
            }
        };

        _source = source;
        _localData = data;
        _localAllowed = allowedEffects;
        CancelRequested = false;
        using DragIcon? icon = DragIcon.Create(platform, origin.Scale);
        device.Send(0 /* start_drag */, [Wl.Object(source), Wl.Object(origin.Surface), Wl.Object(icon?.Surface), Wl.UInt(seat.ButtonSerial)]);
        icon?.Commit();
        platform.Connection.Flush();
        WaylandPlatform.Log($"drag started from {origin} with [{string.Join(", ", SdlDataFormats.MimeTypes(data))}], {allowedEffects}");
        try
        {
            long deadline = Environment.TickCount64 + (long)TimeSpan.FromMinutes(5).TotalMilliseconds;
            while (!done && !CancelRequested && Environment.TickCount64 < deadline && !platform.IsDisposed)
            {
                platform.ProcessEvents(TimeSpan.FromMilliseconds(8));
            }

            return done ? result : DragDropEffects.None;
        }
        finally
        {
            // Destroying the source cancels a drag still running; the button that ended it went to the drag.
            source.Destroy(1 /* destroy */);
            platform.Connection.Flush();
            _source = null;
            _localData = null;
            seat.OnDragEnded();
            WaylandPlatform.Log($"drag ended: {(dropped ? "dropped" : "not dropped")}, {result}");
        }
    }

    /// <summary>The image of a drag and its point under the pointer (WinForms-NT's; the tests give their own).</summary>
    internal delegate Bitmap? DragImageSource(Size maxSize, out Point offset);

    /// <summary>Where the drag image comes from: <see cref="NTDragDrop.CreatePlatformDragImage"/>.</summary>
    internal static DragImageSource IconSource { get; set; } = NTDragDrop.CreatePlatformDragImage;

    /// <summary>The largest drag image, in logical units.</summary>
    internal static readonly Size MaxIconSize = new(192, 192);

    /// <summary>The opacity of the drag image (its alpha times 3/4: what is under it shows through, as on Windows).</summary>
    internal const uint IconOpacity = 192;

    /// <summary>
    ///  The icon surface of a drag (the <c>dnd_icon</c> role): the image of the drag, as the Android and iOS backends show
    ///  it (the image given to DoDragDrop, else a snapshot of the source control, at most <see cref="MaxIconSize"/>),
    ///  translucent, drawn at the scale of the source window (a viewport gives it its logical size, else an integer
    ///  buffer scale), its point under the pointer where the pointer was on the source (<c>wl_surface.offset</c>).
    ///  None when there is no image: the compositor's drag cursor alone, as on X11.
    /// </summary>
    internal sealed class DragIcon : IDisposable
    {
        private readonly WlProxy? _viewport;
        private readonly WaylandBuffer _buffer;
        private readonly Point _offset;
        private readonly Size _logical;

        private DragIcon(WlProxy surface, WlProxy? viewport, WaylandBuffer buffer, Point offset, Size logical)
        {
            Surface = surface;
            _viewport = viewport;
            _buffer = buffer;
            _offset = offset;
            _logical = logical;
        }

        internal WlProxy Surface { get; }

        /// <summary>The image of the drag in surface pixels at <paramref name="scale"/>, or <see langword="null"/>.</summary>
        internal static DragIcon? Create(WaylandPlatform platform, float scale)
        {
            if (platform.Compositor is not { } compositor || platform.Shm is not { } shm)
            {
                return null;
            }

            using Bitmap? image = IconSource(MaxIconSize, out Point offset);
            if (image is null || image.Width <= 0 || image.Height <= 0)
            {
                return null;
            }

            bool viewport = platform.Viewporter is not null;
            float pixelsPerUnit = viewport ? scale : MathF.Max(1, MathF.Round(scale));
            Size pixels = DesktopScaling.ToNativeSize(image.Size, pixelsPerUnit);
            if (WaylandBuffer.Create(shm, pixels.Width, pixels.Height, WaylandBuffer.FormatArgb8888) is not { } buffer)
            {
                return null;
            }

            using (Bitmap scaled = new(pixels.Width, pixels.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, new Rectangle(Point.Empty, pixels));
                }

                System.Drawing.Imaging.BitmapData bits = scaled.LockBits(new Rectangle(Point.Empty, pixels), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    Span<uint> target = buffer.Pixels;
                    for (int y = 0; y < pixels.Height; y++)
                    {
                        uint* row = (uint*)((byte*)bits.Scan0 + ((long)y * bits.Stride));
                        for (int x = 0; x < pixels.Width; x++)
                        {
                            target[(y * pixels.Width) + x] = WaylandBuffer.Premultiply(row[x], IconOpacity);
                        }
                    }
                }
                finally
                {
                    scaled.UnlockBits(bits);
                }
            }

            WlProxy surface = compositor.Create(0 /* create_surface */, WlProtocols.Core.Surface, [Wl.NewId]);
            WlProxy? view = null;
            if (platform.Viewporter is { } viewporter)
            {
                view = viewporter.Create(1 /* get_viewport */, WlProtocols.Get("wp_viewport"), [Wl.NewId, Wl.Object(surface)]);
            }

            // No input on the image: the drag's pointer goes to what is under it.
            WlProxy region = compositor.Create(1 /* create_region */, WlProtocols.Core.Region, [Wl.NewId]);
            surface.Send(5 /* set_input_region */, [Wl.Object(region)]);
            region.Destroy(0);
            return new DragIcon(surface, view, buffer, offset, image.Size);
        }

        /// <summary>The image, its size and its place under the pointer, once the surface is the drag's icon.</summary>
        internal void Commit()
        {
            Surface.Send(1 /* attach */, [Wl.Object(_buffer.Buffer), Wl.Int(0), Wl.Int(0)]);
            if (_viewport is not null)
            {
                _viewport.Send(2 /* set_destination */, [Wl.Int(_logical.Width), Wl.Int(_logical.Height)]);
            }
            else if (Surface.Version >= 3 && _buffer.Width != _logical.Width)
            {
                Surface.Send(8 /* set_buffer_scale */, [Wl.Int(Math.Max(1, _buffer.Width / Math.Max(1, _logical.Width)))]);
            }

            if (Surface.Version >= 5)
            {
                Surface.Send(10 /* offset */, [Wl.Int(-_offset.X), Wl.Int(-_offset.Y)]);
            }

            Surface.Send(Surface.Version >= 4 ? 9u /* damage_buffer */ : 2u /* damage */, [Wl.Int(0), Wl.Int(0), Wl.Int(_buffer.Width), Wl.Int(_buffer.Height)]);
            Surface.Send(6 /* commit */);
        }

        /// <summary>The place of the drag point in the image (logical units), for the tests.</summary>
        internal Point Offset => _offset;

        internal Size LogicalSize => _logical;

        public void Dispose()
        {
            _viewport?.Destroy(0);
            Surface.Destroy(0);
            _buffer.Dispose();
        }
    }

    /// <summary>Escape during a drag of this application cancels it.</summary>
    internal bool CancelRequested { get; set; }
}
