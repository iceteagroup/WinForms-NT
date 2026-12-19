// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Text;
using System.Windows.Forms.Platform.Sdl;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The X selections WinForms-NT owns and reads: <c>CLIPBOARD</c> and <c>PRIMARY</c>. A thread with its own connection
///  and hidden window serves other applications' requests (<c>TARGETS</c>, <c>TIMESTAMP</c>, the MIME types of
///  <see cref="SdlDataFormats"/>, large data with <c>INCR</c>) and reads theirs, so that the UI thread waiting for data
///  never blocks the replies it may itself be asked for, and the clipboard keeps being served while the UI thread is
///  busy. Content is offered lazily: each type is encoded when an application asks for it. Derived from the X11 backend
///  of WPF-NT.
/// </summary>
internal sealed unsafe class X11Selections : IDisposable
{
    /// <summary>A type only WinForms-NT knows, offered by Clear (data that only this application understands).</summary>
    internal const string PrivateType = "application/x-winforms-nt-private";

    private const int ConvertTimeout = 2000;

    private readonly IntPtr _display;
    private readonly IntPtr _window;
    private readonly X11Atoms _atoms;
    private readonly int _wakeFd;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Dictionary<IntPtr, Offer> _owned = [];
    private readonly List<IncrementalTransfer> _transfers = [];
    private readonly int _maxChunk;
    private volatile bool _disposed;

    private X11Selections(IntPtr display)
    {
        _display = display;
        _atoms = new X11Atoms(display);
        IntPtr root = Xlib.XRootWindow(display, Xlib.XDefaultScreen(display));
        XSetWindowAttributes attributes = new() { EventMask = Xlib.PropertyChangeMask, OverrideRedirect = 1 };
        _window = Xlib.XCreateWindow(display, root, -10, -10, 1, 1, 0, 0, Xlib.InputOnly, IntPtr.Zero, Xlib.CWEventMask | Xlib.CWOverrideRedirect, &attributes);
        _wakeFd = LibC.eventfd(0, LibC.EFD_CLOEXEC | LibC.EFD_NONBLOCK);
        long max = (long)Xlib.XExtendedMaxRequestSize(display);
        if (max == 0)
        {
            max = (long)Xlib.XMaxRequestSize(display);
        }

        // Requests are counted in 4-byte units: data beyond a quarter of the limit (at most 1 MB) goes INCR.
        _maxChunk = (int)Math.Clamp(max, 4096, 1 << 20);
        Xlib.XFlush(display);
        _thread = new Thread(Run) { IsBackground = true, Name = "WinForms-NT X11 selections" };
        _thread.Start();
    }

    /// <summary>Starts the selection thread with its own connection; <see langword="null"/> when the display cannot be opened.</summary>
    internal static X11Selections? Start()
    {
        IntPtr display = Xlib.XOpenDisplay(null);
        return display == IntPtr.Zero ? null : new X11Selections(display);
    }

    private IntPtr Clipboard => _atoms["CLIPBOARD"];

    private IntPtr Primary => _atoms["PRIMARY"];

    // ---------------------------------------------------------------------------------------------------------
    // API (any thread; the work runs on the selection thread)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Publishes <paramref name="content"/> on CLIPBOARD (every format at once).</summary>
    internal void SetContent(PlatformDataContent content)
    {
        List<string> types = SdlDataFormats.MimeTypes(content);
        if (types.Count == 0)
        {
            types.Add(PrivateType);
        }

        Invoke(() => Own(Clipboard, new Offer(content, types)));
    }

    /// <summary>The content this application published on CLIPBOARD, while it owns it.</summary>
    internal PlatformDataContent? OwnContent => Invoke(() => OwnedOffer(Clipboard)?.Content);

    /// <summary>The MIME types (target names) the owner of CLIPBOARD offers.</summary>
    internal List<string> GetTypes() => Invoke(() => ReadTargets(Clipboard)) ?? [];

    /// <summary>The bytes of a type of CLIPBOARD, or <see langword="null"/>.</summary>
    internal byte[]? GetData(string type) => Invoke(() => Convert(Clipboard, type));

    /// <summary>The text of CLIPBOARD or PRIMARY.</summary>
    internal string? GetText(bool primary) => Invoke(() => ReadText(primary ? Primary : Clipboard));

    /// <summary>Owns PRIMARY with <paramref name="text"/> (<see langword="null"/> gives it up).</summary>
    internal void SetPrimaryText(string? text)
        => Invoke(() => Own(Primary, string.IsNullOrEmpty(text) ? null : new Offer(new PlatformDataContent { Text = text }, [.. SdlDataFormats.TextTypes])));

    // Runs a call on the selection thread and waits for it (at most 5 s).
    private T? Invoke<T>(Func<T?> function)
    {
        if (_disposed)
        {
            return default;
        }

        if (Thread.CurrentThread == _thread)
        {
            return function();
        }

        T? result = default;
        Exception? error = null;
        using ManualResetEventSlim done = new();
        _work.Enqueue(() =>
        {
            try
            {
                result = function();
            }
            catch (Exception e)
            {
                error = e;
            }
            finally
            {
                done.Set();
            }
        });
        Wake();
        if (!done.Wait(TimeSpan.FromSeconds(5)))
        {
            return default;
        }

        if (error is not null)
        {
            throw new InvalidOperationException("WinForms-NT (X11): selection call failed.", error);
        }

        return result;
    }

    private void Invoke(Action action) => Invoke(() =>
    {
        action();
        return true;
    });

    private void Wake()
    {
        ulong one = 1;
        LibC.write(_wakeFd, &one, 8);
    }

    // ---------------------------------------------------------------------------------------------------------
    // The selection thread
    // ---------------------------------------------------------------------------------------------------------

    private void Run()
    {
        PollFd* fds = stackalloc PollFd[2];
        int fd = Xlib.XConnectionNumber(_display);
        while (!_disposed)
        {
            while (_work.TryDequeue(out Action? action))
            {
                action();
            }

            ProcessEvents(null);
            Xlib.XFlush(_display);
            if (!_work.IsEmpty || Xlib.XEventsQueued(_display, 0) > 0)
            {
                continue;
            }

            fds[0] = new PollFd { Fd = fd, Events = LibC.POLLIN };
            fds[1] = new PollFd { Fd = _wakeFd, Events = LibC.POLLIN };
            LibC.poll(fds, 2, 1000);
            if ((fds[1].Revents & LibC.POLLIN) != 0)
            {
                ulong value;
                LibC.read(_wakeFd, &value, 8);
            }
        }

        Xlib.XDestroyWindow(_display, _window);
        Xlib.XCloseDisplay(_display);
        LibC.close(_wakeFd);
    }

    // Handles the waiting events; returns the first event matching the filter (not handled), if one is given.
    private bool ProcessEvents(Func<IntPtr, bool>? filter, XEvent* match = null)
    {
        XEvent e;
        while (Xlib.XPending(_display) > 0)
        {
            Xlib.XNextEvent(_display, &e);
            if (filter is not null && match is not null && filter((IntPtr)(&e)))
            {
                *match = e;
                return true;
            }

            Handle(&e);
        }

        return false;
    }

    private void Handle(XEvent* e)
    {
        switch (e->Type)
        {
            case Xlib.SelectionRequest:
                Serve(&e->SelectionRequest);
                break;
            case Xlib.SelectionClear:
                _owned.Remove(e->SelectionClear.Selection);
                break;
            case Xlib.PropertyNotify when e->Property.State == Xlib.PropertyDelete:
                ContinueTransfer(e->Property.Window, e->Property.Atom);
                break;
        }
    }

    private Offer? OwnedOffer(IntPtr selection)
    {
        // Another application may have taken the selection while its SelectionClear is still on its way.
        if (_owned.ContainsKey(selection) && Xlib.XGetSelectionOwner(_display, selection) != _window)
        {
            _owned.Remove(selection);
        }

        return _owned.TryGetValue(selection, out Offer? offer) ? offer : null;
    }

    private void Own(IntPtr selection, Offer? offer)
    {
        if (offer is null)
        {
            if (_owned.Remove(selection))
            {
                Xlib.XSetSelectionOwner(_display, selection, IntPtr.Zero, ServerTime());
            }

            return;
        }

        IntPtr time = ServerTime();
        offer.Time = time;
        _owned[selection] = offer;
        Xlib.XSetSelectionOwner(_display, selection, _window, time);
        Xlib.XFlush(_display);
    }

    // A server timestamp: append nothing to a property of the window and read the time of its PropertyNotify.
    private IntPtr ServerTime()
    {
        IntPtr property = _atoms["_WINFORMS_NT_TIMESTAMP"];
        byte dummy = 0;
        Xlib.XChangeProperty(_display, _window, property, Xlib.XA_STRING, 8, Xlib.PropModeAppend, &dummy, 0);
        XEvent match;
        return WaitFor(e => ((XEvent*)e)->Type == Xlib.PropertyNotify && ((XEvent*)e)->Property.Window == _window && ((XEvent*)e)->Property.Atom == property, &match, 1000)
            ? match.Property.Time
            : IntPtr.Zero;
    }

    // Waits for an event matching the filter, handling the others (requests keep being served meanwhile).
    private bool WaitFor(Func<IntPtr, bool> filter, XEvent* match, int timeoutMs)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        int fd = Xlib.XConnectionNumber(_display);
        while (true)
        {
            Xlib.XFlush(_display);
            if (ProcessEvents(filter, match))
            {
                return true;
            }

            long left = deadline - Environment.TickCount64;
            if (left <= 0)
            {
                return false;
            }

            PollFd pollFd = new() { Fd = fd, Events = LibC.POLLIN };
            LibC.poll(&pollFd, 1, (int)Math.Min(left, 100));
        }
    }

    private void Serve(XSelectionRequestEvent* request)
    {
        IntPtr property = request->Property == IntPtr.Zero ? request->Target : request->Property;
        bool ok = false;
        if (_owned.TryGetValue(request->Selection, out Offer? offer))
        {
            string? target = _atoms.Name(request->Target);
            if (target == "TARGETS")
            {
                List<long> atoms = [(long)_atoms["TARGETS"], (long)_atoms["TIMESTAMP"]];
                foreach (string type in offer.Types)
                {
                    atoms.Add((long)_atoms[type]);
                }

                long[] values = [.. atoms];
                fixed (long* data = values)
                {
                    Xlib.XChangeProperty(_display, request->Requestor, property, Xlib.XA_ATOM, 32, Xlib.PropModeReplace, data, values.Length);
                }

                ok = true;
            }
            else if (target == "TIMESTAMP")
            {
                long time = (long)offer.Time;
                Xlib.XChangeProperty(_display, request->Requestor, property, Xlib.XA_CARDINAL, 32, Xlib.PropModeReplace, &time, 1);
                ok = true;
            }
            else if (target is not null && offer.Get(target) is { } bytes)
            {
                if (bytes.Length > _maxChunk)
                {
                    // INCR: the size first; the data follows in chunks as the requestor deletes the property.
                    Xlib.XSelectInput(_display, request->Requestor, Xlib.PropertyChangeMask);
                    long size = bytes.Length;
                    Xlib.XChangeProperty(_display, request->Requestor, property, _atoms["INCR"], 32, Xlib.PropModeReplace, &size, 1);
                    _transfers.Add(new IncrementalTransfer(request->Requestor, property, request->Target, bytes));
                }
                else
                {
                    fixed (byte* data = bytes)
                    {
                        Xlib.XChangeProperty(_display, request->Requestor, property, request->Target, 8, Xlib.PropModeReplace, data, bytes.Length);
                    }
                }

                ok = true;
            }
        }

        XEvent notify = default;
        notify.Selection.Type = Xlib.SelectionNotify;
        notify.Selection.Requestor = request->Requestor;
        notify.Selection.Selection = request->Selection;
        notify.Selection.Target = request->Target;
        notify.Selection.Property = ok ? property : IntPtr.Zero;
        notify.Selection.Time = request->Time;
        Xlib.XSendEvent(_display, request->Requestor, 0, 0, &notify);
        Xlib.XFlush(_display);
    }

    private void ContinueTransfer(IntPtr requestor, IntPtr property)
    {
        for (int i = 0; i < _transfers.Count; i++)
        {
            IncrementalTransfer transfer = _transfers[i];
            if (transfer.Requestor != requestor || transfer.Property != property)
            {
                continue;
            }

            int length = Math.Min(_maxChunk, transfer.Data.Length - transfer.Offset);
            fixed (byte* data = transfer.Data)
            {
                Xlib.XChangeProperty(_display, requestor, property, transfer.Type, 8, Xlib.PropModeReplace, data + transfer.Offset, length);
            }

            transfer.Offset += length;
            if (length == 0)
            {
                // The empty chunk ends the transfer.
                _transfers.RemoveAt(i);
            }

            Xlib.XFlush(_display);
            return;
        }
    }

    private List<string>? ReadTargets(IntPtr selection)
    {
        if (OwnedOffer(selection) is { } offer)
        {
            return [.. offer.Types];
        }

        if (Convert(selection, "TARGETS") is not { Length: >= 8 } targets)
        {
            return null;
        }

        List<string> types = [];
        for (int i = 0; i + 8 <= targets.Length; i += 8)
        {
            if (_atoms.Name((IntPtr)BitConverter.ToInt64(targets, i)) is { } name && name is not ("TARGETS" or "TIMESTAMP" or "MULTIPLE" or "SAVE_TARGETS"))
            {
                types.Add(name);
            }
        }

        return types;
    }

    private string? ReadText(IntPtr selection)
    {
        if (OwnedOffer(selection) is { } offer)
        {
            return offer.Content.Text;
        }

        List<string>? types = ReadTargets(selection);
        IEnumerable<string> candidates = types is null ? SdlDataFormats.TextTypes : SdlDataFormats.TextTypes.Where(type => types.Contains(type, StringComparer.OrdinalIgnoreCase));
        foreach (string target in candidates)
        {
            if (Convert(selection, target) is { } bytes)
            {
                return SdlDataFormats.DecodeText(bytes, target);
            }
        }

        return null;
    }

    // Converts a selection to a target; null when the owner refuses or does not answer.
    private byte[]? Convert(IntPtr selection, string target)
    {
        if (OwnedOffer(selection) is { } offer)
        {
            // This application's own selection: no round trip.
            return offer.Get(target);
        }

        if (Xlib.XGetSelectionOwner(_display, selection) == IntPtr.Zero)
        {
            return null;
        }

        IntPtr property = _atoms["_WINFORMS_NT_SELECTION"];
        Xlib.XDeleteProperty(_display, _window, property);
        Xlib.XConvertSelection(_display, selection, _atoms[target], property, _window, IntPtr.Zero);
        XEvent notify;
        if (!WaitFor(e => ((XEvent*)e)->Type == Xlib.SelectionNotify && ((XEvent*)e)->Selection.Requestor == _window && ((XEvent*)e)->Selection.Selection == selection, &notify, ConvertTimeout))
        {
            return null;
        }

        if (notify.Selection.Property == IntPtr.Zero)
        {
            return null;
        }

        byte[]? value = ReadProperty(property, out IntPtr type, out int format);
        if (type == _atoms["INCR"])
        {
            return ReadIncremental(property);
        }

        // 32-bit items (TARGETS) come as longs: kept as 8 bytes each.
        return value is not null && format is 8 or 32 ? value : null;
    }

    private byte[]? ReadProperty(IntPtr property, out IntPtr type, out int format)
    {
        if (Xlib.XGetWindowProperty(_display, _window, property, 0, 1 << 28, 1, Xlib.AnyPropertyType, out type, out format, out ulong items, out _, out byte* data) != 0)
        {
            return null;
        }

        try
        {
            if (data == null || type == IntPtr.Zero)
            {
                return null;
            }

            int unit = format switch
            {
                32 => sizeof(long),
                16 => sizeof(short),
                _ => 1,
            };
            return new ReadOnlySpan<byte>(data, (int)items * unit).ToArray();
        }
        finally
        {
            if (data != null)
            {
                Xlib.XFree(data);
            }
        }
    }

    private byte[]? ReadIncremental(IntPtr property)
    {
        using MemoryStream result = new();
        while (true)
        {
            XEvent e;
            if (!WaitFor(ev => ((XEvent*)ev)->Type == Xlib.PropertyNotify && ((XEvent*)ev)->Property.Window == _window && ((XEvent*)ev)->Property.Atom == property && ((XEvent*)ev)->Property.State == Xlib.PropertyNewValue, &e, ConvertTimeout))
            {
                return null;
            }

            byte[]? chunk = ReadProperty(property, out _, out _);
            if (chunk is null || chunk.Length == 0)
            {
                return result.ToArray();
            }

            result.Write(chunk);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Wake();
    }

    /// <summary>Published content: its types and the bytes of those asked for (encoded once).</summary>
    private sealed class Offer(PlatformDataContent content, List<string> types)
    {
        private readonly Dictionary<string, byte[]?> _encoded = [];

        internal PlatformDataContent Content { get; } = content;

        internal List<string> Types { get; } = types;

        internal IntPtr Time { get; set; }

        internal byte[]? Get(string type)
        {
            if (!Types.Contains(type))
            {
                return null;
            }

            if (!_encoded.TryGetValue(type, out byte[]? bytes))
            {
                bytes = type == PrivateType ? [] : SdlDataFormats.Encode(Content, type);
                _encoded[type] = bytes;
            }

            return bytes;
        }
    }

    private sealed class IncrementalTransfer(IntPtr requestor, IntPtr property, IntPtr type, byte[] data)
    {
        internal IntPtr Requestor { get; } = requestor;

        internal IntPtr Property { get; } = property;

        internal IntPtr Type { get; } = type;

        internal byte[] Data { get; } = data;

        internal int Offset { get; set; }
    }
}

/// <summary>The system clipboard (the CLIPBOARD selection) as <see cref="IPlatformClipboard"/>.</summary>
internal sealed class X11Clipboard(X11Selections? selections) : IPlatformClipboard
{
    // Without a second connection: an in-process clipboard.
    private PlatformDataContent? _local;

    public bool? IsOwnedByApplication => selections is null ? _local is not null : selections.OwnContent is not null;

    public void SetContent(PlatformDataContent content)
    {
        if (selections is null)
        {
            _local = content;
            return;
        }

        selections.SetContent(content);
    }

    private PlatformDataContent? Own => selections is null ? _local : selections.OwnContent;

    public string? GetText() => Own is { } own ? own.Text : selections?.GetText(primary: false);

    public void SetText(string text) => SetContent(new PlatformDataContent { Text = text });

    public bool ContainsText()
    {
        if (Own is { } own)
        {
            return own.Text is not null;
        }

        return selections is not null && SdlDataFormats.Pick(selections.GetTypes(), SdlDataFormats.TextTypes) is not null;
    }

    public byte[]? GetImage()
    {
        if (Own is { } own)
        {
            return own.Png;
        }

        if (selections is null || SdlDataFormats.Pick(selections.GetTypes(), SdlDataFormats.ImageTypes) is not { } type || selections.GetData(type) is not { Length: > 0 } data)
        {
            return null;
        }

        return type == SdlDataFormats.Png ? data : SdlDataFormats.ToPng(data);
    }

    public void SetImage(byte[] png) => SetContent(new PlatformDataContent { Png = png });

    public string? GetHtml()
    {
        if (Own is { } own)
        {
            return own.Html;
        }

        return selections is not null && selections.GetTypes().Contains(SdlDataFormats.Html) && selections.GetData(SdlDataFormats.Html) is { } data
            ? SdlDataFormats.HtmlToClipboardFormat(SdlDataFormats.DecodeText(data, SdlDataFormats.Html))
            : null;
    }

    public string? GetRtf()
    {
        if (Own is { } own)
        {
            return own.Rtf;
        }

        return selections is not null
            && SdlDataFormats.Pick(selections.GetTypes(), [SdlDataFormats.Rtf, SdlDataFormats.RtfApplication, SdlDataFormats.RichText]) is { } type
            && selections.GetData(type) is { } data
            ? SdlDataFormats.DecodeText(data, type)
            : null;
    }

    public IReadOnlyList<string>? GetFileDropList()
    {
        if (Own is { } own)
        {
            return own.Files;
        }

        if (selections is null)
        {
            return null;
        }

        List<string> types = selections.GetTypes();
        if (types.Contains(SdlDataFormats.UriList) && selections.GetData(SdlDataFormats.UriList) is { } list)
        {
            List<string> files = SdlDataFormats.ParseUriList(SdlDataFormats.DecodeText(list, SdlDataFormats.UriList)).Files;
            if (files.Count > 0)
            {
                return files;
            }
        }

        return types.Contains(SdlDataFormats.GnomeCopiedFiles) && selections.GetData(SdlDataFormats.GnomeCopiedFiles) is { } gnome
            ? SdlDataFormats.ParseGnomeCopiedFiles(SdlDataFormats.DecodeText(gnome, SdlDataFormats.GnomeCopiedFiles))
            : null;
    }

    public void Clear() => SetContent(new PlatformDataContent());
}
