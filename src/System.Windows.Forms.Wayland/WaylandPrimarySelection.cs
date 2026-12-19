// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform.Sdl;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The PRIMARY selection of Wayland (<c>zwp_primary_selection_device_manager_v1</c>): the text selected in a text box,
///  pasted elsewhere with the middle button (docs/ARCHITECTURE.md, Text editing engines, PRIMARY selection). Text only,
///  in the text MIME types of <see cref="SdlDataFormats"/>; read through a pipe from the selecting client, published as
///  a source that writes the text when another client asks. As with the clipboard, the compositor only accepts a
///  selection set with the serial of a recent input event, and sends the selection when a window gets the keyboard.
/// </summary>
internal sealed unsafe class WaylandPrimarySelection : IDisposable
{
    private readonly WaylandPlatform _platform;
    private readonly Dictionary<WlProxy, List<string>> _offers = [];
    private WlProxy? _device;
    private WlProxy? _selection;
    private WlProxy? _source;
    private string? _own;

    internal WaylandPrimarySelection(WaylandPlatform platform, WlProxy manager, WaylandSeat seat)
    {
        _platform = platform;
        _device = manager.Create(1 /* get_device */, WlProtocols.Get("zwp_primary_selection_device_v1"), [Wl.NewId, Wl.Object(seat.Proxy)]);
        _device.Handler = OnDevice;
    }

    /// <summary>The text this application selected last (while it owns the selection), or <see langword="null"/>.</summary>
    internal string? OwnText => _own;

    private void OnDevice(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // data_offer
                if (args[0].O is { } offer)
                {
                    List<string> types = [];
                    _offers[offer] = types;
                    offer.Handler = (o, a) =>
                    {
                        if (o == 0 && a[0].S is { } type)
                        {
                            types.Add(type);
                        }
                    };
                }

                break;
            case 1: // selection
                if (_selection is not null && _selection != args[0].O)
                {
                    Destroy(_selection);
                }

                _selection = args[0].O;
                break;
        }
    }

    private void Destroy(WlProxy offer)
    {
        _offers.Remove(offer);
        offer.Destroy(1 /* destroy */);
    }

    /// <summary>The text of the selection: this application's own, else read from the client that owns it.</summary>
    internal string? GetText()
    {
        if (_own is not null)
        {
            return _own;
        }

        _platform.Connection.DrainEvents();
        if (_selection is not { IsDestroyed: false } offer || !_offers.TryGetValue(offer, out List<string>? types)
            || SdlDataFormats.Pick(types, SdlDataFormats.TextTypes) is not { } type)
        {
            return null;
        }

        return WaylandClipboard.Receive(_platform, offer, 0 /* receive */, type) is { } data ? SdlDataFormats.DecodeText(data, type) : null;
    }

    /// <summary>Owns the selection with <paramref name="text"/>, or gives it up (<see langword="null"/>).</summary>
    internal void SetText(string? text)
    {
        if (_device is null || _platform.Seat is not { } seat || _platform.PrimarySelectionManager is not { } manager)
        {
            return;
        }

        _source?.Destroy(1 /* destroy */);
        _source = null;
        _own = text;
        if (text is null)
        {
            _device.Send(0 /* set_selection */, [Wl.Object(null), Wl.UInt(seat.LastSerial)]);
            _platform.Connection.Flush();
            return;
        }

        WlProxy source = manager.Create(0 /* create_source */, WlProtocols.Get("zwp_primary_selection_source_v1"), [Wl.NewId]);
        foreach (string type in SdlDataFormats.TextTypes)
        {
            unsafe
            {
                fixed (byte* p = Wl.Utf8(type))
                {
                    source.Send(0 /* offer */, [Wl.String(p)]);
                }
            }
        }

        PlatformDataContent content = new() { Text = text };
        source.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // send
                    WaylandClipboard.Send(content, args[0].S ?? string.Empty, args[1].Fd);
                    break;
                case 1: // cancelled: another client selected text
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
        _device.Send(0 /* set_selection */, [Wl.Object(source), Wl.UInt(seat.LastSerial)]);
        _platform.Connection.Flush();
        WaylandPlatform.Log($"primary selection: {Encoding.UTF8.GetByteCount(text)} bytes, serial {seat.LastSerial}");
    }

    public void Dispose()
    {
        _source?.Destroy(1);
        _source = null;
        foreach (WlProxy offer in _offers.Keys.ToArray())
        {
            Destroy(offer);
        }

        _device?.Destroy(1);
        _device = null;
    }
}
