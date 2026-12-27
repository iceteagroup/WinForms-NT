using System.Buffers.Binary;
// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Forms.Platform.Remote;
using Xunit;

namespace System.Windows.Forms.Tests.Remote;

/// <summary>
///  The remote backend (docs/REMOTE.md): the frames (what the client applies must be what the application drew, with
///  at most a few frames in flight), and the protocol of <see cref="RemoteHost"/> (calls, input, the state a client
///  that connects again gets back). The page itself is tested end to end by tests/remote/run.sh.
/// </summary>
public class RemoteBackendTests
{
    // ---------------------------------------------------------------------------------------------------------------------
    // Frames
    // ---------------------------------------------------------------------------------------------------------------------

    private sealed class Client
    {
        public readonly BlockingCollection<byte[]> Frames = [];
        public byte[] Image = [];
        public int Width;
        public int Height;

        public void Resize(int width, int height)
        {
            Width = width;
            Height = height;
            Image = new byte[width * height * 4];
        }

        /// <summary>Applies the next frame like the page does (dropping one for another size), and returns it.</summary>
        public (uint Sequence, int Window, int Width, int Height) ApplyNext(RemoteFrames frames)
        {
            Assert.True(Frames.TryTake(out byte[]? message, 5000), "no frame came");
            byte[] copy = (byte[])Image.Clone();
            (uint Sequence, int Window, int Width, int Height) frame = RemoteFrames.Apply(message, copy);
            if (frame.Width == Width && frame.Height == Height)
            {
                Image = copy;
            }

            frames.OnAcknowledged();
            return frame;
        }

        /// <summary>Applies frames until none comes for a moment.</summary>
        public int Settle(RemoteFrames frames)
        {
            int count = 0;
            while (Frames.TryTake(out byte[]? message, 400))
            {
                byte[] copy = (byte[])Image.Clone();
                (_, _, int width, int height) = RemoteFrames.Apply(message, copy);
                if (width == Width && height == Height)
                {
                    Image = copy;
                }

                frames.OnAcknowledged();
                count++;
            }

            return count;
        }
    }

    private static byte[] Picture(int width, int height, int seed)
    {
        byte[] image = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = ((y * width) + x) * 4;
                bool solid = x < 70 && y < 70; // a solid area: tiles of one color
                image[i] = (byte)(solid ? 30 : (x * 3) + seed);
                image[i + 1] = (byte)(solid ? 140 : (y * 5) + seed);
                image[i + 2] = (byte)(solid ? 200 : (x ^ y) + seed);
                image[i + 3] = 255;
            }
        }

        return image;
    }

    private static unsafe void Present(RemoteFrames frames, int id, byte[] image, int width, int height, Rectangle dirty)
    {
        dirty = RemoteFrames.Tiles(dirty, width, height);
        fixed (byte* p = image)
        {
            frames.Present(id, width, height, dirty, (nint)(p + (((dirty.Y * width) + dirty.X) * 4)), width * 4, bgra: false);
        }
    }

    [Fact]
    public void Frames_TheClientEndsWithWhatTheApplicationDrew()
    {
        Client client = new();
        using RemoteFrames frames = new((connection, message) => client.Frames.TryAdd(message));
        client.Resize(150, 100);
        frames.SetClientSize(1, 150, 100);
        frames.OnConnected(1);

        byte[] image = Picture(150, 100, 0);
        Present(frames, 1, image, 150, 100, new Rectangle(0, 0, 150, 100));
        client.Settle(frames);
        Assert.Equal(image, client.Image);

        // A small change: only the tiles it touches, and much less than the window.
        long before = frames.BytesSent;
        for (int y = 80; y < 84; y++)
        {
            for (int x = 120; x < 140; x++)
            {
                image[(((y * 150) + x) * 4) + 1] = 7;
            }
        }

        Present(frames, 1, image, 150, 100, new Rectangle(120, 80, 20, 4));
        Assert.Equal(1, client.Settle(frames));
        Assert.Equal(image, client.Image);
        Assert.InRange(frames.BytesSent - before, 1, 2000);

        // Drawing what the client already has sends nothing.
        Present(frames, 1, image, 150, 100, new Rectangle(0, 0, 150, 100));
        Assert.Equal(0, client.Settle(frames));
    }

    // A page of a document: every row different (text), as a list or a grid shows it, from row `first` on.
    private static void Document(byte[] image, int width, int height, int first, int pageWidth)
    {
        for (int y = 0; y < height; y++)
        {
            uint state = (uint)(y + first) * 2654435761u;
            for (int x = 0; x < pageWidth; x++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                int i = ((y * width) + x) * 4;
                image[i] = (byte)state;
                image[i + 1] = (byte)(state >> 8);
                image[i + 2] = (byte)(state >> 16);
                image[i + 3] = 255;
            }
        }
    }

    [Theory]
    [InlineData(37)]
    [InlineData(-90)]
    public void Frames_AScrollIsACopyOfWhatTheClientHas(int scroll)
    {
        const int width = 300;
        const int height = 400;
        const int page = 280; // a scroll bar on the right, which does not move with the rows
        Client client = new();
        using RemoteFrames frames = new((connection, message) => client.Frames.TryAdd(message));
        client.Resize(width, height);
        frames.SetClientSize(1, width, height);
        frames.OnConnected(1);

        byte[] image = new byte[width * height * 4];
        Document(image, width, height, 1000, page);
        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        long full = frames.BytesSent;

        Document(image, width, height, 1000 + scroll, page);
        for (int y = 0; y < height; y++)
        {
            for (int x = page; x < width; x++)
            {
                image[(((y * width) + x) * 4) + 2] = (byte)(y > 100 + scroll && y < 200 + scroll ? 90 : 200);
            }
        }

        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        Assert.Equal(image, client.Image);

        // Only the rows that came in, not the window again.
        long sent = frames.BytesSent - full;
        Assert.True(sent < full * (Math.Abs(scroll) + 40) / height, $"{sent} bytes for a scroll of {scroll} rows; the window was {full}");
    }

    // Text-like lines on a background, in a few colors (what a user interface draws), from line `first` on.
    private static void Lines(byte[] image, int width, int height, int first)
    {
        uint[] colors = [0xFFFFFFFF, 0xFF202020, 0xFF808080, 0xFFC0C0C0, 0xFFE5463F];
        for (int y = 0; y < height; y++)
        {
            int line = (y / 20) + first;
            for (int x = 0; x < width; x++)
            {
                bool ink = y % 20 is > 4 and < 15 && ((x * 7) + (line * 13)) % 11 < 4;
                uint color = ink ? colors[1 + ((x + line) % 4)] : colors[0];
                BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(((y * width) + x) * 4), color);
            }
        }
    }

    [Fact]
    public void Frames_TilesOfFewColorsAreSentIndexed()
    {
        const int width = 200;
        const int height = 150;
        Client client = new();
        List<byte> kinds = [];
        using RemoteFrames frames = new((connection, message) =>
        {
            lock (kinds)
            {
                kinds.AddRange(RemoteFrames.Kinds(RemoteFrames.Operations(message)));
            }

            return client.Frames.TryAdd(message);
        });
        client.Resize(width, height);
        frames.SetClientSize(1, width, height);
        frames.OnConnected(1);

        byte[] image = new byte[width * height * 4];
        Lines(image, width, height, 0);
        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        Assert.Equal(image, client.Image);

        // New lines everywhere (raw and XOR tiles), still a few colors: the client ends with the same pixels.
        Lines(image, width, height, 3);
        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        Assert.Equal(image, client.Image);
        lock (kinds)
        {
            Assert.Contains(kinds, k => k == (RemoteFrames.OpRaw | RemoteFrames.OpIndexed) || k == (RemoteFrames.OpXor | RemoteFrames.OpIndexed));
            Assert.DoesNotContain(kinds, k => k is RemoteFrames.OpRaw or RemoteFrames.OpXor);
            kinds.Clear();
        }

        // A tile of more than 256 colors is sent as it is.
        byte[] colorful = Picture(width, height, 5);
        Present(frames, 1, colorful, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        Assert.Equal(colorful, client.Image);
        lock (kinds)
        {
            Assert.Contains(kinds, k => k is RemoteFrames.OpRaw or RemoteFrames.OpXor);
        }
    }

    [Fact]
    public void Frames_ScrollRegionsGoWithTheFrame_OnlyWhenTheyChange()
    {
        const int width = 128;
        const int height = 96;
        Client client = new();
        List<RemoteFrames.ScrollRegion[]?> sent = [];
        List<long> applied = [];
        using RemoteFrames frames = new((connection, message) =>
        {
            lock (sent)
            {
                sent.Add(RemoteFrames.Regions(RemoteFrames.Operations(message), out long input));
                applied.Add(input);
            }

            return client.Frames.TryAdd(message);
        });
        client.Resize(width, height);
        frames.SetClientSize(1, width, height);
        frames.OnConnected(1);

        RemoteFrames.ScrollRegion page = new(7, new Rectangle(0, 10, 128, 80), new Point(0, 24), new Point(0, 90), RemoteFrames.RegionFlags.Vertical | RemoteFrames.RegionFlags.Lines)
        {
            Wheel = 3,
            WheelX = 1.5f,
            WheelRule = RemoteFrames.WheelRule.KeepsRest,
            Line = 16.5f,
            FingerLine = 17,
            Before = [16, 40],
            After = [20, 36, 52],
            Parts = [new RemoteFrames.ScrollPart(new Rectangle(20, 30, 108, 60), true, true), new RemoteFrames.ScrollPart(new Rectangle(20, 10, 108, 20), true, false)],
            Opaque = [new Rectangle(10, 20, 30, 40)],
            Fixed = [new Rectangle(120, 30, 6, 20)],
            Bars = [new RemoteFrames.ScrollBarPart(true, new Rectangle(128, 20, 17, 60), new Rectangle(128, 30, 17, 12))],
            Keys = new RemoteFrames.ScrollKeys(3, 5, 1, 8, 2),
        };
        byte[] image = Picture(width, height, 1);
        frames.SetScrollRegions(1, [page]);
        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        Assert.Equal(image, client.Image);
        lock (sent)
        {
            RemoteFrames.ScrollRegion region = Assert.Single(Assert.Single(sent)!);
            Assert.Equal(page, region);
            sent.Clear();
        }

        // The same regions with new pixels: not sent again.
        image = Picture(width, height, 2);
        frames.SetScrollRegions(1, [page with { Opaque = [new Rectangle(10, 20, 30, 40)] }]);
        Present(frames, 1, image, width, height, new Rectangle(0, 0, width, height));
        client.Settle(frames);
        lock (sent)
        {
            Assert.All(sent, Assert.Null);
            sent.Clear();
        }

        // Scrolled: the new position goes, even without new pixels.
        frames.SetScrollRegions(1, [page with { Position = new Point(0, 420) }]);
        client.Settle(frames);
        lock (sent)
        {
            Assert.Equal(new Point(0, 420), Assert.Single(Assert.Single(sent)!).Position);
            sent.Clear();
        }

        // More input applied (the page's moves, wheel and frame events): it goes with the regions, which the page
        // reconciles its local scrolls with.
        frames.SetScrollRegions(1, [page with { Position = new Point(0, 420) }], applied: 42);
        client.Settle(frames);
        lock (sent)
        {
            Assert.Single(sent);
            Assert.Equal(42, applied[^1]);
            sent.Clear();
        }

        // A client that connects again gets them again, with the window.
        frames.OnDisconnected();
        client.Resize(width, height);
        frames.OnConnected(2);
        client.Settle(frames);
        Assert.Equal(image, client.Image);
        lock (sent)
        {
            Assert.Contains(sent, regions => regions is { Length: 1 });
        }
    }

    [Fact]
    public void Frames_AtMostAFewWaitForTheClient_AndTheLatestPixelsWin()
    {
        Client client = new();
        using RemoteFrames frames = new((connection, message) => client.Frames.TryAdd(message));
        client.Resize(64, 64);
        frames.SetClientSize(7, 64, 64);
        frames.OnConnected(1);

        byte[] image = Picture(64, 64, 0);
        for (int i = 0; i < 20; i++)
        {
            image = Picture(64, 64, i * 11);
            Present(frames, 7, image, 64, 64, new Rectangle(0, 0, 64, 64));
            Thread.Sleep(5);
        }

        Thread.Sleep(300);
        Assert.InRange(client.Frames.Count, 1, RemoteFrames.MaxInFlight);

        // Acknowledged, the rest comes merged: the client ends with the last picture, not with all twenty.
        client.Settle(frames);
        Assert.Equal(image, client.Image);
        Assert.True(frames.FramesSent < 20, $"{frames.FramesSent} frames for 20 pictures");
    }

    [Fact]
    public void Frames_AResizedWindowIsSentAgainAtItsNewSize()
    {
        Client client = new();
        using RemoteFrames frames = new((connection, message) => client.Frames.TryAdd(message));
        client.Resize(100, 80);
        frames.SetClientSize(2, 100, 80);
        frames.OnConnected(1);
        Present(frames, 2, Picture(100, 80, 1), 100, 80, new Rectangle(0, 0, 100, 80));
        client.Settle(frames);

        // The application draws at the new size first, then sets the bounds (the canvas clears): only then it is sent.
        byte[] bigger = Picture(130, 90, 2);
        Present(frames, 2, bigger, 130, 90, new Rectangle(0, 0, 130, 90));
        client.Resize(130, 90);
        frames.SetClientSize(2, 130, 90);
        client.Settle(frames);
        Assert.Equal(bigger, client.Image);
    }

    [Fact]
    public void Frames_AClientThatConnectsAgainGetsEveryWindowInFull()
    {
        Client client = new();
        using RemoteFrames frames = new((connection, message) => client.Frames.TryAdd(message));
        client.Resize(70, 70);
        frames.SetClientSize(3, 70, 70);
        frames.OnConnected(1);
        byte[] image = Picture(70, 70, 3);
        Present(frames, 3, image, 70, 70, new Rectangle(0, 0, 70, 70));
        client.Settle(frames);

        // Sent, nothing waits: the shadow is the only copy of the window kept.
        Assert.Equal(0, frames.WaitingTiles(3));

        // Drawn while no client is there: the new page gets the tiles that waited and the rest from the shadow.
        frames.OnDisconnected();
        for (int x = 0; x < 70; x++)
        {
            image[(((66 * 70) + x) * 4) + 1] = 9;
        }

        Present(frames, 3, image, 70, 70, new Rectangle(0, 66, 70, 1));
        Assert.Equal(2, frames.WaitingTiles(3));
        client.Resize(70, 70); // the new page has nothing
        frames.OnConnected(2);
        client.Settle(frames);
        Assert.Equal(image, client.Image);
        Assert.Equal(0, frames.WaitingTiles(3));
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // The protocol of RemoteHost
    // ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Calls_AreJsonOfTheFunctionAndItsArguments()
    {
        string json = Encoding.UTF8.GetString(RemoteHost.Message("setBounds", [3, 10, 20, 640, 480, 640, 480]));
        Assert.Equal("""{"c":"setBounds","a":[3,10,20,640,480,640,480]}""", json);
        json = Encoding.UTF8.GetString(RemoteHost.Message("download", ["a.txt", new byte[] { 1, 2, 3 }, "text/plain"]));
        Assert.Equal("""{"c":"download","a":["a.txt","AQID","text/plain"]}""", json);
        json = Encoding.UTF8.GetString(RemoteHost.Message("setZOrder", [new[] { 1, 4, 2 }]));
        Assert.Equal("""{"c":"setZOrder","a":[[1,4,2]]}""", json);
    }

    /// <summary>Two connected WebSockets over loopback: the host's side and the page's.</summary>
    private static async Task<(WebSocket Host, WebSocket Page)> PairAsync()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        TcpClient page = new();
        Task connect = page.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        TcpClient host = await listener.AcceptTcpClientAsync();
        await connect;
        listener.Stop();
        return (WebSocket.CreateFromStream(host.GetStream(), new WebSocketCreationOptions { IsServer = true }),
            WebSocket.CreateFromStream(page.GetStream(), new WebSocketCreationOptions { IsServer = false }));
    }

    private static Task SendAsync(WebSocket socket, string json)
        => socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task<List<string>> ReceiveCallsAsync(WebSocket page, int count)
    {
        List<string> calls = [];
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        while (calls.Count < count)
        {
            (WebSocketMessageType type, byte[]? data) = await RemoteConnection.ReceiveAsync(page, timeout.Token);
            Assert.NotNull(data);
            if (type == WebSocketMessageType.Text)
            {
                using JsonDocument json = JsonDocument.Parse(data);
                calls.Add(json.RootElement.GetProperty("c").GetString()!);
            }
        }

        return calls;
    }

    [Fact]
    public async Task Host_GivesAClientThatConnectsAgainThePageItHad()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.Zero };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[1280,800,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        Assert.Equal([1280, 800, 1, 0, 0, 0], host.ScreenInfo());

        host.Call("createWindow", 1, 0, false);
        host.Call("setBounds", 1, 0, 0, 320, 200, 320, 200);
        host.Call("setVisible", 1, true);
        host.Call("createWindow", 2, 2, false);
        host.Call("setVisible", 2, true);
        host.Call("setTitle", "Orders");
        host.Call("destroyWindow", 2);
        host.Call("beep");
        Assert.Equal(["createWindow", "setBounds", "setVisible", "createWindow", "setVisible", "setTitle", "destroyWindow", "beep"], await ReceiveCallsAsync(page, 8));

        // The page reloads: the new one gets the windows that are left, in order, and no beep.
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
        Assert.False(host.Connected);
        (WebSocket hostSide2, WebSocket page2) = await PairAsync();
        Task serving2 = host.ServeAsync(hostSide2, CancellationToken.None);
        await SendAsync(page2, """{"t":"hello","v":1,"screen":[1024,700,2,0,0,0]}""");
        Assert.Equal(["createWindow", "setBounds", "setVisible", "setTitle"], await ReceiveCallsAsync(page2, 4));

        // Its page is another size and scale: the application sees a resize and a scale change.
        await Task.Delay(100);
        double[] events = host.TakeEvents();
        Assert.Equal([11, 1024, 700, 0, 0, 0, 0, 0, 12, 2, 0, 0, 0, 0, 0, 0], events);
        await page2.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving2;
    }

    [Fact]
    public async Task Host_ReplaysTheZOrderAfterTheWindowsItNames()
    {
        // A form, then a dialog opened over it: the order given first (the form alone) must not come back before the
        // dialog exists, or the reloaded page shows the dialog under the form until a click restacks the windows.
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.Zero };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[1280,800,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        host.Call("createWindow", 1, 0, false);
        host.Call("setZOrder", new[] { 1 });
        host.Call("setVisible", 1, true);
        host.Call("createWindow", 2, 1, false);
        host.Call("setZOrder", new[] { 1, 2 });
        host.Call("setVisible", 2, true);
        await ReceiveCallsAsync(page, 6);
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;

        (WebSocket hostSide2, WebSocket page2) = await PairAsync();
        Task serving2 = host.ServeAsync(hostSide2, CancellationToken.None);
        await SendAsync(page2, """{"t":"hello","v":1,"screen":[1280,800,1,0,0,0]}""");
        List<string> replay = await ReceiveCallsAsync(page2, 5);
        Assert.True(replay.LastIndexOf("createWindow") < replay.IndexOf("setZOrder"), string.Join(", ", replay));
        await page2.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving2;
    }

    [Fact]
    public async Task Host_TextsOfSeveralBatchesKeepTheirEvents()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.Zero };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        host.WaitForClient(TimeSpan.FromSeconds(5));

        // Two batches before the platform takes them: each refers to its own text 0.
        await SendAsync(page, """{"t":"input","e":[8,0,0,0,0,0,0,0],"x":["Hello"]}""");
        await SendAsync(page, """{"t":"input","e":[6,65,0,0,0,0,0,0,8,0,0,0,0,0,0,0],"x":["World"]}""");
        await Task.Delay(200);
        Assert.Equal(0, host.Wait(1000));
        double[] events = host.TakeEvents();
        string[] texts = host.TakeTexts();
        Assert.Equal(24, events.Length);
        Assert.Equal("Hello", texts[(int)events[1]]);
        Assert.Equal(65, events[9]);
        Assert.Equal("World", texts[(int)events[17]]);
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
    }

    [Fact]
    public async Task Host_APageThatLeftEndsTheApplicationSoon_UnlessItComesBack()
    {
        // A closed tab: the page says it leaves, and nothing comes back within the leave time.
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(5), LeaveGrace = TimeSpan.FromMilliseconds(300) };
        TaskCompletionSource abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Abandoned = () => abandoned.TrySetResult();
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        host.WaitForClient(TimeSpan.FromSeconds(5));
        await SendAsync(page, """{"t":"leave"}""");
        await page.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "", CancellationToken.None);
        await serving;
        Assert.Same(abandoned.Task, await Task.WhenAny(abandoned.Task, Task.Delay(5000)));

        // A reload: the page leaves and comes back at once; the application goes on.
        using RemoteHost reloaded = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(5), LeaveGrace = TimeSpan.FromMilliseconds(300) };
        bool ended = false;
        reloaded.Abandoned = () => ended = true;
        (WebSocket hostSide2, WebSocket page2) = await PairAsync();
        Task serving2 = reloaded.ServeAsync(hostSide2, CancellationToken.None);
        await SendAsync(page2, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        reloaded.WaitForClient(TimeSpan.FromSeconds(5));
        await SendAsync(page2, """{"t":"leave"}""");
        await page2.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "", CancellationToken.None);
        await serving2;
        (WebSocket hostSide3, WebSocket page3) = await PairAsync();
        Task serving3 = reloaded.ServeAsync(hostSide3, CancellationToken.None);
        await SendAsync(page3, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        await Task.Delay(1000);
        Assert.False(ended);
        Assert.True(reloaded.Connected);

        // A lost connection (no leave, no "going away") waits the keep time, not the leave time.
        await page3.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving3;
        await Task.Delay(1000);
        Assert.False(ended);
    }

    [Fact]
    public async Task Host_EndsTheApplicationWhenNoClientComesBack()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMilliseconds(200) };
        TaskCompletionSource abandoned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Abandoned = () => abandoned.TrySetResult();
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        host.WaitForClient(TimeSpan.FromSeconds(5));
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
        Assert.Same(abandoned.Task, await Task.WhenAny(abandoned.Task, Task.Delay(5000)));
    }

    [Fact]
    public async Task Host_ReadsTheBrowsersLocaleFromTheHello()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(1) };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0],"locale":{"languages":["xx-Nowhere","de-AT","de","de-AT",7],"timeZone":"Europe/Vienna","hourCycle":"h12"}}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        RemoteLocale locale = host.Locale!;
        Assert.Equal(["xx-Nowhere", "de-AT", "de"], locale.Languages);
        Assert.Equal("Europe/Vienna", locale.TimeZone);
        Assert.Equal("h12", locale.HourCycle);

        // The first language .NET knows, with the browser's 12 hours (de-AT has 24).
        System.Globalization.CultureInfo culture = locale.CreateCulture()!;
        Assert.Equal("de-AT", culture.Name);
        Assert.Contains("h", culture.DateTimeFormat.ShortTimePattern, StringComparison.Ordinal);
        Assert.Contains("tt", culture.DateTimeFormat.ShortTimePattern, StringComparison.Ordinal);
        Assert.Equal("Europe/Vienna", locale.FindTimeZone()?.Id);
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;

        // A hello without a locale (an older page), a bad hour cycle, an unknown zone.
        Assert.Null(RemoteLocale.FromHello(JsonDocument.Parse("""{"t":"hello","v":1}""").RootElement));
        RemoteLocale odd = RemoteLocale.FromHello(JsonDocument.Parse("""{"locale":{"languages":"en","timeZone":"Mars/Olympus","hourCycle":"h99"}}""").RootElement)!;
        Assert.Empty(odd.Languages);
        Assert.Null(odd.HourCycle);
        Assert.Null(odd.FindTimeZone());
        Assert.Null(odd.CreateCulture());
    }

    [Fact]
    public void Locale_HourCycles_AndWhatTheApplicationKeeps()
    {
        Assert.Equal("h:mm tt", RemoteLocale.WithHourCycle("HH:mm", twelve: true).Replace("hh", "h"));
        Assert.Equal("H:mm", RemoteLocale.WithHourCycle("h:mm tt", twelve: false));
        Assert.Equal("H:mm", RemoteLocale.WithHourCycle("tt h:mm", twelve: false));
        Assert.Equal("HH:mm:ss", RemoteLocale.WithHourCycle("HH:mm:ss", twelve: false));

        RemoteLocale locale = new() { Languages = ["it-IT"] };
        Environment.SetEnvironmentVariable("WINFORMS_NT_REMOTE_CULTURE", "server");
        try
        {
            Assert.Equal((null, null), RemoteLocale.Apply(locale, "WINFORMS_NT_REMOTE_CULTURE"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("WINFORMS_NT_REMOTE_CULTURE", null);
        }

        // An application that set its own culture before the platform started keeps it.
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
        try
        {
            Assert.Null(RemoteLocale.Apply(locale, "WINFORMS_NT_REMOTE_CULTURE").Culture);
            Assert.Equal("fr-FR", System.Globalization.CultureInfo.CurrentCulture.Name);
            Assert.Null(System.Globalization.CultureInfo.DefaultThreadCurrentCulture);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task Uploads_TheLimitIsPartOfThePage_AndLargerFilesAreRefused()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(1) };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        RemoteHost? previous = RemoteInterop.Remote;
        RemoteInterop.Remote = host;
        try
        {
            host.MaxUpload = 4;
            Assert.Equal(["setUploadLimit"], await ReceiveCallsAsync(page, 1));
            await SendAsync(page, """{"t":"input","e":[20,1,0,1,0,0,0,0],"f":[{"i":0,"n":"a.txt","d":"aGVsbG8="}]}""");
            await Task.Delay(200);
            Assert.Equal(5, host.FileSize(0));
            Assert.Equal("The files are too large to upload (at most 0 MB).", RemotePlatform.RefuseUpload(0, 1));
            host.MaxUpload = 5;
            Assert.Null(RemotePlatform.RefuseUpload(0, 1));
        }
        finally
        {
            RemoteInterop.Remote = previous;
        }

        // A page that connects again is told the limit.
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
        (WebSocket hostSide2, WebSocket page2) = await PairAsync();
        Task serving2 = host.ServeAsync(hostSide2, CancellationToken.None);
        await SendAsync(page2, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.Equal(["setUploadLimit"], await ReceiveCallsAsync(page2, 1));
        await page2.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving2;
    }

    [Fact]
    public async Task Options_TheApplicationRefusesUploadsDownloadsLinksAndClipboardWrites()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(1) };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        await SendAsync(page, """{"t":"input","e":[20,1,0,1,0,0,0,0],"f":[{"i":0,"n":"report.pdf","d":"aGVsbG8="}]}""");
        await Task.Delay(200);
        RemoteHost? previous = RemoteInterop.Remote;
        RemoteInterop.Remote = host;
        List<string> seen = [];
        EventHandler<RemoteUploadEventArgs> uploads = (_, e) => { seen.Add($"upload {e.Names[0]} {e.Sizes[0]}"); e.Cancel = true; };
        EventHandler<RemoteDownloadEventArgs> downloads = (_, e) => { seen.Add($"download {e.Name} {e.Size}"); e.Cancel = e.Name == "secret.txt"; };
        EventHandler<RemoteUriEventArgs> links = (_, e) => throw new InvalidOperationException("a handler that fails refuses");
        EventHandler<RemoteClipboardEventArgs> clipboard = (_, e) => { seen.Add($"clipboard {e.Text} {e.IsImage}"); e.Cancel = true; };
        Forms.Remote.Uploading += uploads;
        Forms.Remote.Downloading += downloads;
        Forms.Remote.OpeningUri += links;
        Forms.Remote.WritingClipboard += clipboard;
        try
        {
            Assert.Equal("The application refused the upload.", RemotePlatform.RefuseUpload(0, 1));
            Assert.False(Forms.Remote.SendDownload("secret.txt", [1, 2, 3], "text/plain"));
            Assert.True(Forms.Remote.SendDownload("public.txt", [1], "text/plain"));
            Forms.Remote.OpenUri("https://example.com/");
            RemoteClipboard board = new();
            board.SetText("confidential");
            Assert.Equal("confidential", board.GetText());
            board.SetImage([137, 80, 78, 71]);
        }
        finally
        {
            Forms.Remote.Uploading -= uploads;
            Forms.Remote.Downloading -= downloads;
            Forms.Remote.OpeningUri -= links;
            Forms.Remote.WritingClipboard -= clipboard;
        }

        Assert.Equal(["upload report.pdf 5", "download secret.txt 3", "download public.txt 1", "clipboard confidential False", "clipboard  True"], seen);

        // Without handlers everything is allowed; the page got only what was allowed.
        Assert.Null(RemotePlatform.RefuseUpload(0, 1));
        Forms.Remote.OpenUri("https://example.com/");
        new RemoteClipboard().SetText("public");
        RemoteInterop.Remote = previous;
        Assert.Equal(["download", "openUri", "clipboardWriteText"], await ReceiveCallsAsync(page, 3));
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
    }

    [Fact]
    public async Task Clipboard_APasteWithoutThePasteKeyReadsTheBrowsersClipboard()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.FromMinutes(1) };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        RemoteHost? previous = RemoteInterop.Remote;
        RemoteInterop.Remote = host;
        try
        {
            RemoteClipboard clipboard = new() { ReadSystemText = () => host.ReadClipboard(TimeSpan.FromSeconds(5)) };
            clipboard.SetText("copied in the application");
            Assert.Equal(["clipboardWriteText"], await ReceiveCallsAsync(page, 1));

            // What the application copied is what a paste gets, until the page lost the focus: then the browser's.
            Assert.True(clipboard.IsOwnedByApplication);
            clipboard.MarkStale();
            Task<bool?> owned = Task.Run(() => clipboard.IsOwnedByApplication);
            Assert.Equal(["clipboardRefresh"], await ReceiveCallsAsync(page, 1));
            await SendAsync(page, """{"t":"input","e":[23,0,1,1,0,0,0,0],"x":["from another application"]}""");
            Assert.False(await owned);
            Assert.Equal("from another application", clipboard.GetText());

            // An answer that comes after the reader stopped waiting (a permission prompt) is a clipboard event.
            Assert.Null(host.ReadClipboard(TimeSpan.FromMilliseconds(100)));
            Assert.Equal(["clipboardRefresh"], await ReceiveCallsAsync(page, 1));
            await SendAsync(page, """{"t":"input","e":[23,0,2,1,0,0,0,0],"x":["late"]}""");
            await Task.Delay(200);
            double[] events = host.TakeEvents();
            string[] texts = host.TakeTexts();
            Assert.Equal(8, events.Length);
            Assert.Equal(13, events[0]);
            Assert.Equal("late", texts[(int)events[1]]);
        }
        finally
        {
            RemoteInterop.Remote = previous;
            await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
            await serving;
        }
    }

    [Fact]
    public async Task Host_AClientThatConnectsAgainGetsTheWebViewsAndTheirLastDocument()
    {
        using RemoteHost host = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Optional, Keep = TimeSpan.Zero };
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        int reconnected = 0;
        host.Reconnected = () => Interlocked.Increment(ref reconnected);
        host.Call("createWindow", 1, 0, false);
        host.Call("webviewCreate", 1, 1);
        host.Call("webviewNavigate", 1, "https://example.com/");
        host.Call("webviewHtml", 1, "<p>Hello</p>");
        host.Call("webviewNavigate", 1, "https://example.org/");
        host.Call("webviewEval", 1, 1, "1 + 2");
        Assert.Equal(6, (await ReceiveCallsAsync(page, 6)).Count);
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;

        // The page reloads: the window, its web view and the document it showed last; no script; the platform is told.
        (WebSocket hostSide2, WebSocket page2) = await PairAsync();
        Task serving2 = host.ServeAsync(hostSide2, CancellationToken.None);
        await SendAsync(page2, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.Equal(["createWindow", "webviewCreate", "webviewNavigate"], await ReceiveCallsAsync(page2, 3));
        await Task.Delay(100);
        Assert.Equal(1, reconnected);
        await page2.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving2;
    }

    [Fact]
    public void Options_PageModeServerFilesAndTouch()
    {
        RemoteHost? previous = RemoteInterop.Remote;
        using RemoteHost host = new();
        RemoteInterop.Remote = host;
        bool? touch = Forms.Remote.TouchUserInterface;
        NativeUIRemoteFiles files = NativeUI.RemoteFiles;
        try
        {
            using RemotePlatform platform = new();
            Assert.True(platform.MainFormIsSurface);
            Assert.False(Forms.Remote.IsTouchUserInterface);
            Assert.False(platform.PrefersOverlayScrollBars);
            Forms.Remote.TouchUserInterface = true;
            Assert.True(platform.PrefersOverlayScrollBars);
            Assert.True(Forms.Remote.IsTouchUserInterface);

            // The browser's file chooser, or WinForms-NT's own dialogs over the server's files.
            Assert.NotNull(platform.Device?.FilePicker);
            NativeUI.RemoteFiles = NativeUIRemoteFiles.Server;
            Assert.Null(platform.Device?.FilePicker);
        }
        finally
        {
            Forms.Remote.TouchUserInterface = touch;
            NativeUI.RemoteFiles = files;
            RemoteInterop.Remote = previous;
        }
    }

    [Fact]
    public void Interop_GoesToTheRemoteHost()
    {
        RemoteHost? previous = RemoteInterop.Remote;
        using RemoteHost host = new();
        RemoteInterop.Remote = host;
        try
        {
            RemoteInterop.SetTitle("not sent: no client yet");
            Assert.Empty(RemoteInterop.TakeEvents());
            Assert.Equal(0, RemoteInterop.Wait(10));
        }
        finally
        {
            RemoteInterop.Remote = previous;
        }
    }
}
