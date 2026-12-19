// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The frame clock of animations on X11: the Present extension notifies each refresh of the monitor a window of the
///  application is on (<c>PresentNotifyMSC</c> for the next media stream counter, answered by
///  <c>PresentCompleteNotify</c> with the time of the vertical blank), while frames are requested
///  (<see cref="DisplayLinkFrameClock"/>). Without Present, without a mapped window, or when the server does not answer
///  (a window off every monitor, a fake 1 Hz counter), a <see cref="PacedFrameClock"/> at the refresh rate of the
///  RandR mode paces the frames.
/// </summary>
/// <remarks>
///  The requests go through XCB on the connection of Xlib (libX11-xcb, libxcb-present: no libXpresent). Xlib drops the
///  generic events of extensions it does not know, so a wire-to-cookie converter is registered for the Present opcode
///  (<c>XESetWireToEventCookie</c>): it reads the notification from the wire event (in the thread that reads the
///  connection, the UI thread) and queues it; the event loop delivers it when it dispatches the event.
/// </remarks>
internal sealed unsafe class X11FrameClock : IDisposable
{
    /// <summary>PresentCompleteNotify (the event type) and its mask.</summary>
    internal const int PresentCompleteNotify = 1;
    internal const uint PresentCompleteNotifyMask = 2;

    /// <summary>RandR mode flags.</summary>
    internal const ulong RR_Interlace = 0x10;
    internal const ulong RR_DoubleScan = 0x20;

    private static X11FrameClock? s_current;

    private readonly X11Platform _platform;
    private readonly IntPtr _xcb;
    private readonly ConcurrentQueue<(uint Serial, ulong Ust, ulong Msc)> _completions = new();
    private readonly Dictionary<IntPtr, uint> _selected = [];
    private uint _serial;
    private volatile bool _running;
    private bool _requested;

    private X11FrameClock(X11Platform platform, IntPtr xcb, int opcode, PacedFrameClock fallback)
    {
        _platform = platform;
        _xcb = xcb;
        Opcode = opcode;
        Clock = new DisplayLinkFrameClock(Start, Stop, fallback);
    }

    /// <summary>The major opcode of the Present extension.</summary>
    internal int Opcode { get; }

    /// <summary>The clock given to the animations.</summary>
    internal DisplayLinkFrameClock Clock { get; }

    /// <summary>
    ///  Creates the clock of <paramref name="platform"/>: Present when the server has it (and WINFORMS_NT_X11_PRESENT
    ///  is not 0), else <see langword="null"/> (the caller uses <paramref name="fallback"/> alone).
    /// </summary>
    internal static X11FrameClock? TryCreate(X11Platform platform, int presentOpcode, PacedFrameClock fallback)
    {
        if (presentOpcode < 0 || Environment.GetEnvironmentVariable("WINFORMS_NT_X11_PRESENT") is "0" || s_current is not null)
        {
            return null;
        }

        try
        {
            IntPtr xcb = XPresent.XGetXCBConnection(platform.Display);
            if (xcb == IntPtr.Zero)
            {
                return null;
            }

            X11FrameClock clock = new(platform, xcb, presentOpcode, fallback);
            XPresent.XESetWireToEventCookie(platform.Display, presentOpcode, &OnWireEvent);
            s_current = clock;
            return clock;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            X11Platform.Log($"Present frame clock unavailable: {e.Message}");
            return null;
        }
    }

    /// <summary>The refresh rate of a RandR mode: the dot clock over the total pixels, doubled when interlaced, halved when double-scanned.</summary>
    internal static double ModeRefreshRate(ulong dotClock, uint hTotal, uint vTotal, ulong flags)
    {
        if (dotClock == 0 || hTotal == 0 || vTotal == 0)
        {
            return 0;
        }

        double rate = (double)dotClock / ((double)hTotal * vTotal);
        if ((flags & RR_DoubleScan) != 0)
        {
            rate /= 2;
        }

        if ((flags & RR_Interlace) != 0)
        {
            rate *= 2;
        }

        return rate;
    }

    /// <summary>The fastest refresh rate of the active CRTCs (RandR screen resources), or 0 when RandR cannot tell.</summary>
    internal static double RandrRefreshRate(IntPtr display, IntPtr root)
    {
        try
        {
            XRRScreenResources* resources = XRandR.XRRGetScreenResourcesCurrent(display, root);
            if (resources is null)
            {
                return 0;
            }

            double best = 0;
            try
            {
                for (int c = 0; c < resources->CrtcCount; c++)
                {
                    XRRCrtcInfo* crtc = XRandR.XRRGetCrtcInfo(display, resources, resources->Crtcs[c]);
                    if (crtc is null)
                    {
                        continue;
                    }

                    IntPtr mode = crtc->Mode;
                    XRandR.XRRFreeCrtcInfo(crtc);
                    if (mode == IntPtr.Zero)
                    {
                        continue;
                    }

                    for (int m = 0; m < resources->ModeCount; m++)
                    {
                        XRRModeInfo* info = &resources->Modes[m];
                        if (info->Id == mode)
                        {
                            best = Math.Max(best, ModeRefreshRate((ulong)info->DotClock, info->HTotal, info->VTotal, (ulong)info->ModeFlags));
                            break;
                        }
                    }
                }
            }
            finally
            {
                XRandR.XRRFreeScreenResources(resources);
            }

            return best;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>
    ///  The Present notification in a wire event (the 40 bytes of xPresentCompleteNotify): the event type, the serial
    ///  of the request, the time of the vertical blank (microseconds, CLOCK_MONOTONIC) and the counter.
    /// </summary>
    internal static (int EvType, uint Serial, ulong Ust, ulong Msc) ReadWire(ReadOnlySpan<byte> wire)
        => (BitConverter.ToUInt16(wire[8..]), BitConverter.ToUInt32(wire[20..]), BitConverter.ToUInt64(wire[24..]), BitConverter.ToUInt64(wire[32..]));

    /// <summary>The time of a Present UST (microseconds of CLOCK_MONOTONIC, the clock of <see cref="Stopwatch"/> on Linux).</summary>
    internal static TimeSpan UstToTime(ulong ust) => TimeSpan.FromTicks((long)ust * (TimeSpan.TicksPerMillisecond / 1000));

    [UnmanagedCallersOnly]
    private static int OnWireEvent(IntPtr display, XGenericEventCookie* cookie, byte* wire)
    {
        // Called by Xlib with the display locked: only the cookie is filled and the notification queued.
        (int evType, uint serial, ulong ust, ulong msc) = ReadWire(new ReadOnlySpan<byte>(wire, 40));
        cookie->Type = wire[0] & 0x7F;
        cookie->SendEvent = (wire[0] & 0x80) != 0 ? 1 : 0;
        cookie->Display = display;
        cookie->Extension = wire[1];
        cookie->EvType = evType;
        cookie->Data = null;
        if (evType == PresentCompleteNotify && s_current is { } clock)
        {
            clock._completions.Enqueue((serial, ust, msc));
        }

        return 1;
    }

    /// <summary>The event loop dispatched a Present event: the queued notifications become refreshes.</summary>
    internal void OnPresentEvent()
    {
        while (_completions.TryDequeue(out (uint Serial, ulong Ust, ulong Msc) completion))
        {
            _requested = false;
            Clock.OnVerticalBlank(UstToTime(completion.Ust));
        }

        if (_running && !_requested)
        {
            RequestNotify();
        }
    }

    private bool Start()
    {
        // A request is made even when one is outstanding (a notification the server dropped would block the chain).
        _running = true;
        if (!RequestNotify())
        {
            _running = false;
            return false;
        }

        return true;
    }

    private void Stop() => _running = false;

    /// <summary>Asks for a notification at the next refresh of the monitor of a mapped window; <see langword="false"/> without one.</summary>
    private bool RequestNotify()
    {
        X11Window? window = null;
        foreach (X11Window candidate in _platform.Windows)
        {
            if (candidate.IsMapped)
            {
                window = candidate;
                break;
            }
        }

        if (window is null)
        {
            return false;
        }

        uint xid = (uint)window.XWindow;
        if (!_selected.ContainsKey(window.XWindow))
        {
            uint eid = XPresent.xcb_generate_id(_xcb);
            XPresent.xcb_present_select_input(_xcb, eid, xid, PresentCompleteNotifyMask);
            _selected[window.XWindow] = eid;
        }

        // target 0, divisor 1, remainder 0: the next counter value (the next vertical blank).
        XPresent.xcb_present_notify_msc(_xcb, xid, ++_serial, 0, 1, 0);
        XPresent.xcb_flush(_xcb);
        _requested = true;
        return true;
    }

    /// <summary>A window was destroyed: its Present event selection goes with it.</summary>
    internal void OnWindowDestroyed(IntPtr window)
    {
        if (_selected.Remove(window) && _requested)
        {
            // Its pending notification will not come: the watchdog of the clock covers the frame.
            _requested = false;
        }
    }

    public void Dispose()
    {
        _running = false;
        Clock.Dispose();
        if (s_current == this)
        {
            s_current = null;
        }
    }
}

/// <summary>The Present extension through XCB on the Xlib connection (libX11-xcb, libxcb, libxcb-present).</summary>
internal static unsafe partial class XPresent
{
    [LibraryImport("libX11-xcb.so.1")]
    internal static partial IntPtr XGetXCBConnection(IntPtr display);

    [LibraryImport("libxcb.so.1")]
    internal static partial uint xcb_generate_id(IntPtr connection);

    [LibraryImport("libxcb.so.1")]
    internal static partial int xcb_flush(IntPtr connection);

    /// <summary>Returns an xcb_void_cookie_t (one unsigned int).</summary>
    [LibraryImport("libxcb-present.so.0")]
    internal static partial uint xcb_present_select_input(IntPtr connection, uint eid, uint window, uint eventMask);

    [LibraryImport("libxcb-present.so.0")]
    internal static partial uint xcb_present_notify_msc(IntPtr connection, uint window, uint serial, ulong targetMsc, ulong divisor, ulong remainder);

    /// <summary>Registers the converter of the generic events of an extension (Xlib's XESetWireToEventCookie).</summary>
    [LibraryImport("libX11.so.6")]
    internal static partial IntPtr XESetWireToEventCookie(IntPtr display, int extension, delegate* unmanaged<IntPtr, XGenericEventCookie*, byte*, int> proc);
}
