// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Linux.Session;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  Reads back what an output shows (<see cref="IPlatformScreenCapture"/>, the "screen" source of the MCP's screenshots
///  and of the winforms-nt scripts), with the first way the session offers:
///  <list type="number">
///   <item><c>ext-image-copy-capture-v1</c> with <c>ext-output-image-capture-source-v1</c> (the standard protocol:
///   wlroots 0.18 and later, KWin, ...);</item>
///   <item><c>wlr-screencopy-unstable-v1</c> (wlroots compositors before it, such as sway 1.9);</item>
///   <item>the <c>Screenshot</c> method of the XDG desktop portal over D-Bus, non-interactive (GNOME, KDE, or any
///   compositor with a portal backend; the portal may ask the user the first time).</item>
///  </list>
///  Wayland does not tell clients where their windows are, so the picture is the whole output that the application's
///  windows are on (the one most of them entered), at its pixel size: the area WinForms-NT asks for is in the
///  application's own coordinates and cannot be cropped faithfully.
/// </summary>
internal sealed unsafe class WaylandScreenCapture(WaylandPlatform platform)
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    /// <summary>Which way a capture took last (for the tests and traces): "ext-image-copy-capture", "wlr-screencopy", "portal".</summary>
    internal string? LastMethod { get; private set; }

    internal Bitmap? Capture(WaylandOutput? output)
    {
        // WINFORMS_NT_WAYLAND_CAPTURE=portal skips the protocols, =none turns the capture off.
        string? choice = Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_CAPTURE");
        if (choice is "none")
        {
            return null;
        }

        if (output is not null && choice is not "portal")
        {
            if (platform.ImageCopyCaptureManager is { } copyCapture && platform.OutputCaptureSourceManager is { } sources && CaptureExt(copyCapture, sources, output) is { } ext)
            {
                LastMethod = "ext-image-copy-capture";
                return ext;
            }

            if (platform.ScreencopyManager is { } screencopy && CaptureWlr(screencopy, output) is { } wlr)
            {
                LastMethod = "wlr-screencopy";
                return wlr;
            }
        }

        if (Environment.GetEnvironmentVariable("WINFORMS_NT_WAYLAND_PORTAL") is not "0" && CapturePortal() is { } portal)
        {
            LastMethod = "portal";
            return portal;
        }

        return null;
    }

    // Waits for the events of the compositor (other events are handled too, as in a nested loop).
    private bool Wait(Func<bool> done)
    {
        long deadline = Environment.TickCount64 + (long)s_timeout.TotalMilliseconds;
        while (!done() && Environment.TickCount64 < deadline)
        {
            platform.Connection.Roundtrip();
            if (!done())
            {
                platform.PumpConnection(10);
                platform.Connection.DrainEvents();
            }
        }

        return done();
    }

    private Bitmap? CaptureWlr(WlProxy manager, WaylandOutput output)
    {
        WlProxy frame = manager.Create(0 /* capture_output */, WlProtocols.Get("zwlr_screencopy_frame_v1"), [Wl.NewId, Wl.Int(0), Wl.Object(output.Proxy)]);
        WaylandBuffer? buffer = null;
        bool done = false;
        bool failed = false;
        uint flags = 0;
        frame.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // buffer: format, width, height, stride
                    buffer = WaylandBuffer.Create(platform.Shm!, (int)args[1].U, (int)args[2].U, args[0].U);
                    if (buffer is null)
                    {
                        failed = done = true;
                    }
                    else
                    {
                        frame.Send(0 /* copy */, [Wl.Object(buffer.Buffer)]);
                    }

                    break;
                case 1: // flags
                    flags = args[0].U;
                    break;
                case 2: // ready
                    done = true;
                    break;
                case 3: // failed
                    failed = done = true;
                    break;
            }
        };
        bool answered = Wait(() => done);
        frame.Destroy(1 /* destroy */);
        try
        {
            return answered && !failed && buffer is not null ? ToBitmap(buffer, yInverted: (flags & 1) != 0) : null;
        }
        finally
        {
            buffer?.Dispose();
        }
    }

    private Bitmap? CaptureExt(WlProxy manager, WlProxy sources, WaylandOutput output)
    {
        WlProxy source = sources.Create(0 /* create_source */, WlProtocols.Get("ext_image_capture_source_v1"), [Wl.NewId, Wl.Object(output.Proxy)]);
        WlProxy session = manager.Create(0 /* create_session */, WlProtocols.Get("ext_image_copy_capture_session_v1"), [Wl.NewId, Wl.Object(source), Wl.UInt(0)]);
        Size size = Size.Empty;
        List<uint> formats = [];
        bool constraints = false;
        bool stopped = false;
        session.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // buffer_size
                    size = new Size((int)args[0].U, (int)args[1].U);
                    break;
                case 1: // shm_format
                    formats.Add(args[0].U);
                    break;
                case 4: // done
                    constraints = true;
                    break;
                case 5: // stopped
                    stopped = true;
                    break;
            }
        };
        WaylandBuffer? buffer = null;
        try
        {
            if (!Wait(() => constraints || stopped) || stopped || size.IsEmpty)
            {
                return null;
            }

            uint format = formats.Contains(WaylandBuffer.FormatXrgb8888) ? WaylandBuffer.FormatXrgb8888
                : formats.Contains(WaylandBuffer.FormatArgb8888) ? WaylandBuffer.FormatArgb8888
                : formats.FirstOrDefault(IsSupported, uint.MaxValue);
            if (format == uint.MaxValue || WaylandBuffer.Create(platform.Shm!, size.Width, size.Height, format) is not { } created)
            {
                return null;
            }

            buffer = created;
            WlProxy frame = session.Create(0 /* create_frame */, WlProtocols.Get("ext_image_copy_capture_frame_v1"), [Wl.NewId]);
            bool ready = false;
            bool failed = false;
            frame.Handler = (opcode, _) =>
            {
                if (opcode == 3)
                {
                    ready = true;
                }
                else if (opcode == 4)
                {
                    failed = true;
                }
            };
            frame.Send(1 /* attach_buffer */, [Wl.Object(buffer.Buffer)]);
            frame.Send(2 /* damage_buffer */, [Wl.Int(0), Wl.Int(0), Wl.Int(size.Width), Wl.Int(size.Height)]);
            frame.Send(3 /* capture */);
            bool answered = Wait(() => ready || failed);
            frame.Destroy(0 /* destroy */);
            return answered && ready ? ToBitmap(buffer, yInverted: false) : null;
        }
        finally
        {
            session.Destroy(1 /* destroy */);
            source.Destroy(0 /* destroy */);
            buffer?.Dispose();
        }
    }

    // ARGB8888 and XRGB8888 (wl_shm 0 and 1), and the DRM fourcc codes of the same layouts and the BGR ones.
    private static bool IsSupported(uint format) => format is 0 or 1 or 0x34325241 or 0x34325258 or 0x34324241 or 0x34324258;

    /// <summary>A captured buffer as a 32-bit opaque image (pure): red and blue swapped for the BGR formats, rows flipped when y-inverted.</summary>
    internal static Bitmap ToBitmap(WaylandBuffer buffer, bool yInverted)
    {
        bool swapRedBlue = buffer.Format is 0x34324258 or 0x34324241; // XBGR8888, ABGR8888
        Bitmap bitmap = new(buffer.Width, buffer.Height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, buffer.Width, buffer.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < buffer.Height; y++)
            {
                uint* source = (uint*)(buffer.Data + ((long)(yInverted ? buffer.Height - 1 - y : y) * buffer.Stride));
                uint* target = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < buffer.Width; x++)
                {
                    uint pixel = source[x];
                    if (swapRedBlue)
                    {
                        pixel = (pixel & 0xFF00FF00) | ((pixel >> 16) & 0xFF) | ((pixel & 0xFF) << 16);
                    }

                    target[x] = pixel | 0xFF000000;
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    // ---------------------------------------------------------------------------------------------------------
    // The desktop portal
    // ---------------------------------------------------------------------------------------------------------

    private static Bitmap? CapturePortal()
    {
        if (DBusSession.Open() is not { } bus)
        {
            return null;
        }

        using (bus)
        {
            const string Portal = "org.freedesktop.portal.Desktop";
            if (!bus.NameHasOwner(Portal))
            {
                WaylandPlatform.Log("screen capture: no desktop portal on the session bus");
                return null;
            }

            string token = "winformsnt" + Environment.ProcessId + "_" + Environment.TickCount64;
            string? uri = null;
            bool answered = false;
            uint response = 2;
            bus.AddSignalHandler("type='signal',interface='org.freedesktop.portal.Request',member='Response'", "org.freedesktop.portal.Request", "Response", reader =>
            {
                response = (uint)reader.Int32();
                reader.Next();
                uri = PortalUri(reader);
                answered = true;
            });
            using (DBusReply? reply = bus.Call(Portal, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Screenshot", "Screenshot",
                w => w.String(string.Empty).Array("{sv}", a => a
                    .DictEntry(e => e.String("handle_token").Variant("s", v => v.String(token)))
                    .DictEntry(e => e.String("interactive").Variant("b", v => v.Boolean(false)))), 3000))
            {
                if (reply is null)
                {
                    return null;
                }
            }

            long deadline = Environment.TickCount64 + 30000;
            while (!answered && Environment.TickCount64 < deadline)
            {
                if (bus.HasPending)
                {
                    bus.Dispatch();
                }
                else
                {
                    Thread.Sleep(10);
                }
            }

            WaylandPlatform.Log($"screen capture: portal response {response}, {uri}");
            if (response != 0 || uri is null || !Uri.TryCreate(uri, UriKind.Absolute, out Uri? file) || !file.IsFile || !File.Exists(file.LocalPath))
            {
                return null;
            }

            try
            {
                using Bitmap image = new(file.LocalPath);
                return new Bitmap(image);
            }
            finally
            {
                // The portal saves the screenshot in the user's pictures: it was only wanted in memory.
                try
                {
                    File.Delete(file.LocalPath);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    /// <summary>The <c>uri</c> of the results (<c>a{sv}</c>) of a portal response, or <see langword="null"/>.</summary>
    private static string? PortalUri(DBusReader results)
    {
        string? uri = null;
        results.Recurse(array =>
        {
            do
            {
                array.Recurse(entry =>
                {
                    if (entry.String() == "uri" && entry.Next())
                    {
                        entry.Recurse(value => uri = value.String());
                    }
                });
            }
            while (uri is null && array.Next());
        });
        return uri;
    }
}
