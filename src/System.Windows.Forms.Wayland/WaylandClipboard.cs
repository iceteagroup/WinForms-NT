// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Sdl;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The clipboard through the seat's <c>wl_data_device</c>: the selection offer of another client is read through a
///  pipe (<c>wl_data_offer.receive</c>, every format WinForms-NT knows, in the MIME types of <see cref="SdlDataFormats"/>
///  shared with the SDL3 and X11 backends: text, HTML, RTF, PNG and other images, file lists), and what the application
///  copies is published as a <c>wl_data_source</c> that writes each format when another client asks for it. The
///  compositor only accepts a selection set with the serial of a recent input event of the focused window. Without a
///  seat or a data device manager, an in-process clipboard.
/// </summary>
internal sealed unsafe class WaylandClipboard : IPlatformClipboard, IDisposable
{
    private static readonly TimeSpan s_readTimeout = TimeSpan.FromSeconds(2);

    private readonly WaylandPlatform _platform;
    private readonly Dictionary<WlProxy, WaylandOffer> _offers = [];
    private WlProxy? _device;
    private WlProxy? _selection;
    private WlProxy? _source;
    private PlatformDataContent? _own;

    internal WaylandClipboard(WaylandPlatform platform)
    {
        _platform = platform;
        if (platform.DataDeviceManager is { } manager && platform.Seat is { } seat)
        {
            _device = manager.Create(1 /* get_data_device */, WlProtocols.Core.DataDevice, [Wl.NewId, Wl.Object(seat.Proxy)]);
            _device.Handler = OnDevice;
        }
    }

    /// <summary>The seat's data device (also the one of drag and drop), or <see langword="null"/>.</summary>
    internal WlProxy? Device => _device;

    /// <summary>Whether the clipboard is the system's (a data device), not an in-process one.</summary>
    internal bool IsSystemClipboard => _device is not null;

    public bool? IsOwnedByApplication => _own is not null;

    private void OnDevice(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // data_offer: a new offer; its MIME types follow
                if (args[0].O is { } created)
                {
                    WaylandOffer info = new();
                    _offers[created] = info;
                    created.Handler = (o, a) =>
                    {
                        switch (o)
                        {
                            case 0 when a[0].S is { } type: // offer
                                info.Types.Add(type);
                                break;
                            case 1: // source_actions
                                info.SourceActions = a[0].U;
                                break;
                            case 2: // action
                                info.Action = a[0].U;
                                break;
                        }
                    };
                }

                break;
            case 1: // enter (drag and drop): serial, surface, x, y, offer
                if (_platform.DragDrop is { } enter)
                {
                    enter.OnEnter(args[0].U, args[1].O, args[2].F, args[3].F, args[4].O, args[4].O is { } o1 ? _offers.GetValueOrDefault(o1) : null);
                }
                else if (args[4].O is { } dragOffer)
                {
                    DestroyOffer(dragOffer);
                }

                break;
            case 2: // leave
                _platform.DragDrop?.OnLeave();
                break;
            case 3: // motion: time, x, y
                _platform.DragDrop?.OnMotion(args[1].F, args[2].F);
                break;
            case 4: // drop
                _platform.DragDrop?.OnDrop();
                break;
            case 5: // selection: the clipboard's offer, or none
                {
                    WlProxy? offer = args[0].O;
                    if (_selection is not null && _selection != offer)
                    {
                        DestroyOffer(_selection);
                    }

                    _selection = offer;
                    WaylandPlatform.Log($"clipboard: selection {(offer is null ? "cleared" : string.Join(", ", _offers.GetValueOrDefault(offer)?.Types ?? []))}");
                    if (offer is not null && _source is not null && _own is not null)
                    {
                        // The compositor shows us our own selection back: still ours.
                        WaylandPlatform.Log("clipboard: own selection offered back");
                    }

                    break;
                }
        }
    }

    /// <summary>Destroys an offer (a selection replaced, a drag that left or was dropped).</summary>
    internal void DestroyOffer(WlProxy offer)
    {
        _offers.Remove(offer);
        offer.Destroy(2 /* destroy */);
    }

    /// <summary>The MIME types of the selection of another client.</summary>
    internal List<string> GetTypes()
    {
        _platform.Connection.DrainEvents();
        return _selection is not null && _offers.TryGetValue(_selection, out WaylandOffer? info) ? [.. info.Types] : [];
    }

    /// <summary>Reads a format of the selection of another client (a pipe the client writes into), or <see langword="null"/>.</summary>
    internal byte[]? GetData(string mimeType) => _selection is { IsDestroyed: false } offer ? Receive(offer, mimeType) : null;

    /// <summary>Reads a format of an offer (the selection, or a drag that was dropped), or <see langword="null"/>.</summary>
    internal byte[]? Receive(WlProxy offer, string mimeType) => Receive(_platform, offer, 1 /* wl_data_offer.receive */, mimeType);

    /// <summary>
    ///  Reads a format of an offer through a pipe the offering client writes into (2 s at most): a data offer, or a
    ///  primary selection offer (its receive request is <paramref name="receiveOpcode"/>).
    /// </summary>
    internal static byte[]? Receive(WaylandPlatform platform, WlProxy offer, uint receiveOpcode, string mimeType)
    {
        if (offer.IsDestroyed)
        {
            return null;
        }

        int* fds = stackalloc int[2];
        if (LibC.pipe2(fds, LibC.O_CLOEXEC) != 0)
        {
            return null;
        }

        byte[] type = Wl.Utf8(mimeType);
        fixed (byte* p = type)
        {
            offer.Send(receiveOpcode, [Wl.String(p), Wl.Fd(fds[1])]);
        }

        LibC.close(fds[1]);
        platform.Connection.Flush();
        try
        {
            using MemoryStream data = new();
            byte* buffer = stackalloc byte[16384];
            long deadline = Environment.TickCount64 + (long)s_readTimeout.TotalMilliseconds;
            while (true)
            {
                int wait = (int)Math.Max(0, deadline - Environment.TickCount64);
                PollFd poll = new() { Fd = fds[0], Events = LibC.POLLIN };
                if (LibC.poll(&poll, 1, wait) <= 0)
                {
                    WaylandPlatform.Log($"clipboard: no answer for {mimeType}");
                    return data.Length > 0 ? data.ToArray() : null;
                }

                nint read = LibC.read(fds[0], buffer, 16384);
                if (read < 0)
                {
                    if (Marshal.GetLastSystemError() is LibC.EINTR or LibC.EAGAIN)
                    {
                        continue;
                    }

                    return null;
                }

                if (read == 0)
                {
                    return data.ToArray();
                }

                data.Write(new ReadOnlySpan<byte>(buffer, (int)read));
            }
        }
        finally
        {
            LibC.close(fds[0]);
        }
    }

    public void SetContent(PlatformDataContent content)
    {
        _source?.Destroy(1 /* destroy */);
        _source = null;
        bool empty = content.IsEmpty;
        _own = empty ? null : content;
        if (_device is null || _platform.DataDeviceManager is not { } manager || _platform.Seat is not { } seat)
        {
            return;
        }

        if (empty)
        {
            _device.Send(1 /* set_selection */, [Wl.Object(null), Wl.UInt(seat.LastSerial)]);
            _platform.Connection.Flush();
            return;
        }

        WlProxy source = manager.Create(0 /* create_data_source */, WlProtocols.Core.DataSource, [Wl.NewId]);
        foreach (string type in SdlDataFormats.MimeTypes(content))
        {
            byte[] bytes = Wl.Utf8(type);
            fixed (byte* p = bytes)
            {
                source.Send(0 /* offer */, [Wl.String(p)]);
            }
        }

        source.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 1: // send: mime type, fd
                    WaylandPlatform.Log($"clipboard: {args[0].S} asked for");
                    Send(content, args[0].S ?? string.Empty, args[1].Fd);
                    break;
                case 2: // cancelled: another client owns the clipboard now
                    source.Destroy(1 /* destroy */);
                    if (_source == source)
                    {
                        _source = null;
                        _own = null;
                    }

                    break;
            }
        };
        _source = source;
        WaylandPlatform.Log($"clipboard: set with serial {seat.LastSerial}");
        _device.Send(1 /* set_selection */, [Wl.Object(source), Wl.UInt(seat.LastSerial)]);
        _platform.Connection.Flush();
    }

    // Writes a format for another client on a thread of its own (the pipe may be slow to drain).
    internal static void Send(PlatformDataContent content, string mimeType, int fd)
    {
        byte[]? data = SdlDataFormats.Encode(content, mimeType);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                if (data is null)
                {
                    return;
                }

                fixed (byte* p = data)
                {
                    int written = 0;
                    while (written < data.Length)
                    {
                        nint count = LibC.write(fd, p + written, (nuint)(data.Length - written));
                        if (count < 0)
                        {
                            if (Marshal.GetLastSystemError() is LibC.EINTR or LibC.EAGAIN)
                            {
                                Thread.Sleep(1);
                                continue;
                            }

                            break;
                        }

                        written += (int)count;
                    }
                }
            }
            finally
            {
                LibC.close(fd);
            }
        });
    }

    public string? GetText()
    {
        if (_own is { } own)
        {
            return own.Text;
        }

        return SdlDataFormats.Pick(GetTypes(), SdlDataFormats.TextTypes) is { } type && GetData(type) is { } data
            ? SdlDataFormats.DecodeText(data, type)
            : null;
    }

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText()
        => _own is { } own ? own.Text is not null : SdlDataFormats.Pick(GetTypes(), SdlDataFormats.TextTypes) is not null;

    public byte[]? GetImage()
    {
        if (_own is { } own)
        {
            return own.Png;
        }

        if (SdlDataFormats.Pick(GetTypes(), SdlDataFormats.ImageTypes) is not { } type || GetData(type) is not { Length: > 0 } data)
        {
            return null;
        }

        return type == SdlDataFormats.Png ? data : SdlDataFormats.ToPng(data);
    }

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public string? GetHtml()
    {
        if (_own is { } own)
        {
            return own.Html;
        }

        return GetTypes().Contains(SdlDataFormats.Html) && GetData(SdlDataFormats.Html) is { } data
            ? SdlDataFormats.HtmlToClipboardFormat(SdlDataFormats.DecodeText(data, SdlDataFormats.Html))
            : null;
    }

    public string? GetRtf()
    {
        if (_own is { } own)
        {
            return own.Rtf;
        }

        return SdlDataFormats.Pick(GetTypes(), [SdlDataFormats.Rtf, SdlDataFormats.RtfApplication, SdlDataFormats.RichText]) is { } type && GetData(type) is { } data
            ? SdlDataFormats.DecodeText(data, type)
            : null;
    }

    public IReadOnlyList<string>? GetFileDropList()
    {
        if (_own is { } own)
        {
            return own.Files;
        }

        List<string> types = GetTypes();
        if (types.Contains(SdlDataFormats.UriList) && GetData(SdlDataFormats.UriList) is { } list)
        {
            List<string> files = SdlDataFormats.ParseUriList(SdlDataFormats.DecodeText(list, SdlDataFormats.UriList)).Files;
            if (files.Count > 0)
            {
                return files;
            }
        }

        return types.Contains(SdlDataFormats.GnomeCopiedFiles) && GetData(SdlDataFormats.GnomeCopiedFiles) is { } gnome
            ? SdlDataFormats.ParseGnomeCopiedFiles(SdlDataFormats.DecodeText(gnome, SdlDataFormats.GnomeCopiedFiles))
            : null;
    }

    public void Clear() => SetContent(new PlatformDataContent());

    public void Dispose()
    {
        _source?.Destroy(1);
        _source = null;
        foreach (WlProxy offer in _offers.Keys.ToArray())
        {
            DestroyOffer(offer);
        }

        if (_device is not null)
        {
            if (_device.Version >= 2)
            {
                _device.Destroy(2 /* release */);
            }
            else
            {
                _device.DestroyLocal();
            }

            _device = null;
        }
    }
}

/// <summary>An offer of the data device: its MIME types and, for drags (version 3), the source's actions and the chosen one.</summary>
internal sealed class WaylandOffer
{
    internal List<string> Types { get; } = [];

    /// <summary>The <c>wl_data_device_manager.dnd_action</c> bits the source allows (copy 1, move 2, ask 4).</summary>
    internal uint SourceActions { get; set; }

    /// <summary>The action the compositor chose (one bit, 0 for none).</summary>
    internal uint Action { get; set; }
}
