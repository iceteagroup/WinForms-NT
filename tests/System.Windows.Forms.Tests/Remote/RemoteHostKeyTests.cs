// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Net.WebSockets;
using System.Windows.Forms.Platform.Remote;
using Xunit;
using static System.Windows.Forms.Tests.Remote.PageSockets;

namespace System.Windows.Forms.Tests.Remote;

/// <summary>
///  The remote backend's host with the key of its page (docs/REMOTE.md, "Security"): the first signed hello binds the
///  key; unsigned, replayed or foreign messages close their connection (4401) unprocessed; a page refused for its key
///  leaves the connection there is alone; a reload signs a higher epoch.
/// </summary>
public class RemoteHostKeyTests
{
    private const string Input = """{"t":"input","e":[3,1,2,0,0,0,0,0]}""";

    private static async Task<(WebSocket Page, Task Serving)> ConnectAsync(RemoteHost host, string hello)
    {
        (WebSocket hostSide, WebSocket page) = await PairAsync();
        Task serving = host.ServeAsync(hostSide, CancellationToken.None);
        await SendAsync(page, hello);
        return (page, serving);
    }

    /// <summary>Whether the host has the page's event (and takes it).</summary>
    private static async Task<bool> HasInputAsync(RemoteHost host)
    {
        await Task.Delay(200);
        return host.TakeEvents() is [3, 1, 2, ..];
    }

    [Fact]
    public async Task Host_BindsTheKeyOfTheFirstHello_UnsignedInputClosesTheConnection()
    {
        using RemoteHost host = new() { Keep = TimeSpan.FromMinutes(1) };
        using PageKey key = new();
        (WebSocket page, Task serving) = await ConnectAsync(host, key.Hello());
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        Assert.True(host.ClientKeys.IsBound);

        await SendAsync(page, key.Sign(Input));
        Assert.True(await HasInputAsync(host));

        // Unsigned: not processed, and the connection ends with 4401.
        await SendAsync(page, Input);
        Assert.Equal((RemoteClientKeys.RefusedStatus, RemoteClientKeys.NotVerified), await PageKey.ClosedAsync(page));
        await serving;
        Assert.False(await HasInputAsync(host));
        Assert.False(host.Connected);
    }

    [Fact]
    public async Task Host_RefusesAReplayedMessage()
    {
        using RemoteHost host = new() { Keep = TimeSpan.FromMinutes(1) };
        using PageKey key = new();
        string hello = key.Hello();
        (WebSocket page, Task serving) = await ConnectAsync(host, hello);
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        string input = key.Sign(Input);
        await SendAsync(page, input);
        Assert.True(await HasInputAsync(host));

        await SendAsync(page, input);
        Assert.Equal(RemoteClientKeys.RefusedStatus, (await PageKey.ClosedAsync(page)).Status);
        await serving;
        Assert.False(await HasInputAsync(host));

        // A captured hello cannot open a connection again either.
        (WebSocket replayed, Task serving2) = await ConnectAsync(host, hello);
        Assert.Equal(RemoteClientKeys.RefusedStatus, (await PageKey.ClosedAsync(replayed)).Status);
        await serving2;
    }

    [Fact]
    public async Task Host_AHelloWithAnotherKeyIsRefused_AndTheConnectionThereIsStays()
    {
        using RemoteHost host = new() { Keep = TimeSpan.FromMinutes(1) };
        using PageKey key = new();
        using PageKey other = new();
        (WebSocket page, Task serving) = await ConnectAsync(host, key.Hello());
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));

        // Another browser with the session's address but not its key; then one without a key at all.
        (WebSocket intruder, Task intruding) = await ConnectAsync(host, other.Hello());
        Assert.Equal((RemoteClientKeys.RefusedStatus, RemoteClientKeys.OpenElsewhere), await PageKey.ClosedAsync(intruder));
        await intruding;
        (WebSocket keyless, Task keylessServing) = await ConnectAsync(host, """{"t":"hello","v":1,"screen":[640,480,1,0,0,0]}""");
        Assert.Equal(RemoteClientKeys.RefusedStatus, (await PageKey.ClosedAsync(keyless)).Status);
        await keylessServing;

        // The page there is still has the session: its input arrives, the calls reach it, the screen is its own.
        Assert.True(host.Connected);
        await SendAsync(page, key.Sign(Input));
        Assert.True(await HasInputAsync(host));
        host.Call("setTitle", "Still here");
        Assert.True(await ReceivesAsync(page, "Still here"));
        Assert.Equal(800, host.ScreenInfo()[0]);
        await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving;
    }

    [Fact]
    public async Task Host_AReloadSignsAHigherEpoch_TheOldOneIsRefused()
    {
        using RemoteHost host = new() { Keep = TimeSpan.FromMinutes(1), LeaveGrace = TimeSpan.FromMinutes(1) };
        using PageKey key = new();
        (WebSocket page, Task serving) = await ConnectAsync(host, key.Hello());
        Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
        await SendAsync(page, key.Sign(Input));
        string old = key.Sign(Input);

        // The page unloads: its leave was signed ahead with the highest sequence.
        long epoch = key.Epoch;
        await SendAsync(page, key.Sign(epoch, RemoteClientKey.LeaveSequence, """{"t":"leave"}"""));
        await page.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "", CancellationToken.None);
        await serving;
        host.TakeEvents();

        // The reloaded page: the same key, a higher epoch.
        key.Epoch = epoch + 1;
        key.Sequence = 0;
        (WebSocket reloaded, Task serving2) = await ConnectAsync(host, key.Hello());
        host.Call("setTitle", "Reloaded");
        Assert.True(await ReceivesAsync(reloaded, "Reloaded"));
        await SendAsync(reloaded, key.Sign(Input));
        Assert.True(await HasInputAsync(host));

        // A message of the previous page (its epoch) is refused.
        await SendAsync(reloaded, old);
        Assert.Equal(RemoteClientKeys.RefusedStatus, (await PageKey.ClosedAsync(reloaded)).Status);
        await serving2;
        Assert.False(await HasInputAsync(host));

        // A duplicated tab has the key: it takes the session over, and the page there is is told (4403).
        key.Epoch = epoch + 2;
        key.Sequence = 0;
        (WebSocket first, Task serving3) = await ConnectAsync(host, key.Hello());
        host.Call("setTitle", "First");
        Assert.True(await ReceivesAsync(first, "First"));
        key.Epoch = epoch + 3;
        key.Sequence = 0;
        (WebSocket second, Task serving4) = await ConnectAsync(host, key.Hello());
        Assert.Equal(RemoteHost.ReplacedStatus, (await PageKey.ClosedAsync(first)).Status);
        await serving3;
        Assert.True(host.Connected);
        await second.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await serving4;
    }

    [Fact]
    public async Task Host_Required_RefusesAPageWithoutAKey()
    {
        using RemoteHost host = new() { Keep = TimeSpan.FromMinutes(1) };
        (WebSocket page, Task serving) = await ConnectAsync(host, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
        Assert.Equal((RemoteClientKeys.RefusedStatus, RemoteClientKeys.NeedsSecureConnection), await PageKey.ClosedAsync(page));
        await serving;
        Assert.False(host.WaitForClient(TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task Host_OptionalAndOff_APageWithoutAKeyWorksAsBefore()
    {
        foreach (RemoteClientKeyPolicy policy in new[] { RemoteClientKeyPolicy.Optional, RemoteClientKeyPolicy.Off })
        {
            using RemoteHost host = new() { ClientKeyPolicy = policy, Keep = TimeSpan.FromMinutes(1) };
            (WebSocket page, Task serving) = await ConnectAsync(host, """{"t":"hello","v":1,"screen":[800,600,1,0,0,0]}""");
            Assert.True(host.WaitForClient(TimeSpan.FromSeconds(5)));
            await SendAsync(page, Input);
            Assert.True(await HasInputAsync(host));
            Assert.False(host.ClientKeys.IsBound);
            await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
            await serving;
        }

        // Off: a signed page is not bound, its signatures are ignored (a replay is not refused).
        using RemoteHost off = new() { ClientKeyPolicy = RemoteClientKeyPolicy.Off, Keep = TimeSpan.FromMinutes(1) };
        using PageKey key = new();
        (WebSocket signed, Task signedServing) = await ConnectAsync(off, key.Hello());
        Assert.True(off.WaitForClient(TimeSpan.FromSeconds(5)));
        string input = key.Sign(Input);
        await SendAsync(signed, input);
        Assert.True(await HasInputAsync(off));
        await SendAsync(signed, input);
        Assert.True(await HasInputAsync(off));
        Assert.False(off.ClientKeys.IsBound);
        await signed.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await signedServing;
    }
}
