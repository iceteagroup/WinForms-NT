// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Windows.Forms.Platform.Remote;
using Xunit;

namespace System.Windows.Forms.Tests.Remote;

/// <summary>
///  The key of a page (src/System.Windows.Forms.Remote/Transport/RemoteClientKey.cs, docs/REMOTE.md "Security"): the
///  anti-replay window, the signatures as the page makes them, the JWKs, and the policies of
///  <see cref="RemoteClientKeys"/>. The host with keys is tested in RemoteHostKeyTests.
/// </summary>
public class RemoteClientKeyTests
{
    private static RemoteClientKey Key(PageKey page)
    {
        using JsonDocument jwk = JsonDocument.Parse(page.Jwk);
        return RemoteClientKey.FromJwk(jwk.RootElement, page.Sid) ?? throw new InvalidOperationException("no key");
    }

    private static bool Verify(RemoteClientKey key, string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        return RemoteClientKey.TrySplit(data, out ReadOnlyMemory<byte> line, out ReadOnlyMemory<byte> json) && !line.IsEmpty && key.Verify(line.Span);
    }

    [Fact]
    public void Window_AcceptsEachCounterOnce()
    {
        using PageKey page = new();
        using RemoteClientKey key = Key(page);
        const long epoch = 1000;

        // In order.
        Assert.True(key.Accept(epoch, 0));
        Assert.True(key.Accept(epoch, 1));
        Assert.True(key.Accept(epoch, 2));

        // Duplicates, the highest and one below it.
        Assert.False(key.Accept(epoch, 2));
        Assert.False(key.Accept(epoch, 1));

        // Out of order within the window: each once.
        Assert.True(key.Accept(epoch, 10));
        Assert.True(key.Accept(epoch, 5));
        Assert.True(key.Accept(epoch, 7));
        Assert.False(key.Accept(epoch, 5));
        Assert.True(key.Accept(epoch, 9));

        // 64 below the highest is the last one accepted; below the window is refused.
        Assert.True(key.Accept(epoch, 100));
        Assert.True(key.Accept(epoch, 100 - RemoteClientKey.Window));
        Assert.False(key.Accept(epoch, 100 - RemoteClientKey.Window));
        Assert.False(key.Accept(epoch, 100 - RemoteClientKey.Window - 1));
        Assert.True(key.Accept(epoch, 99));

        // A large jump forgets what was below: the old ones are below the window anyway.
        Assert.True(key.Accept(epoch, 1000));
        Assert.False(key.Accept(epoch, 99));
        Assert.True(key.Accept(epoch, 999));
    }

    [Fact]
    public void Window_AHigherEpochStartsAgain_ALowerIsRefused()
    {
        using PageKey page = new();
        using RemoteClientKey key = Key(page);
        Assert.True(key.Accept(1000, 50));

        // A reload: a higher epoch, from its own first sequence.
        Assert.True(key.Accept(1001, 0));
        Assert.True(key.Accept(1001, 1));
        Assert.False(key.Accept(1001, 0));

        // Anything of the previous page is refused now.
        Assert.False(key.Accept(1000, 51));
        Assert.False(key.Accept(1000, 50));

        // No epoch 0, no negative sequence.
        using RemoteClientKey fresh = Key(page);
        Assert.False(fresh.Accept(0, 1));
        Assert.False(fresh.Accept(5, -1));
    }

    [Fact]
    public void Window_TheLeaveIsTheLastOfItsEpoch()
    {
        using PageKey page = new();
        using RemoteClientKey key = Key(page);
        Assert.True(key.Accept(1000, 0));
        Assert.True(key.Accept(1000, 1));
        Assert.True(key.Accept(1000, RemoteClientKey.LeaveSequence));
        Assert.False(key.Accept(1000, RemoteClientKey.LeaveSequence));
        Assert.False(key.Accept(1000, 2));
        Assert.True(key.Accept(1001, 0));
    }

    [Fact]
    public void Verify_TheSignatureOfThePage()
    {
        using PageKey page = new();
        using PageKey other = new();
        using RemoteClientKey key = Key(page);
        string json = """{"t":"input","e":[1,2,3,4,5,6,7,8],"x":["Grüße"]}""";

        Assert.True(Verify(key, page.Sign(json)));

        // The same text again: a replay.
        string signed = page.Sign(json);
        Assert.True(Verify(key, signed));
        Assert.False(Verify(key, signed));

        // The signature is of the session and the counter, not of the JSON (TLS protects the content): another JSON
        // with a new counter is accepted.
        Assert.True(Verify(key, page.Sign(json).Replace("Grüße", "Grüsse", StringComparison.Ordinal)));

        // The counter changed, another key, another session.
        string counter = page.Sign(json);
        int dot = counter.IndexOf('.', StringComparison.Ordinal) + 1;
        Assert.False(Verify(key, counter[..dot] + "999" + counter[counter.IndexOf('.', dot)..]));
        Assert.False(Verify(key, other.Sign(json)));
        string sid = page.Sid;
        page.Sid = other.Sid;
        Assert.False(Verify(key, page.Sign(json)));
        page.Sid = sid;
        Assert.True(Verify(key, page.Sign(json)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("not/base64url+id-0123456789")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123456789")]
    public void FromJwk_RefusesABadSessionId(string? sid)
    {
        using PageKey page = new();
        using JsonDocument jwk = JsonDocument.Parse(page.Jwk);
        Assert.Null(RemoteClientKey.FromJwk(jwk.RootElement, sid));
    }

    [Theory]
    [InlineData("1.2.AAAA")]                        // no line end
    [InlineData("1.2\n{}")]                         // no signature
    [InlineData("1.x.AAAA\n{}")]                    // not a number
    [InlineData("-1.2.AAAA\n{}")]                   // not a counter (does not start with a digit: it is JSON, not signed)
    [InlineData("1.2.A+A/\n{}")]                    // not base64url
    [InlineData("1.2.AAAA\n{}")]                    // not 64 bytes
    [InlineData("1234567890123456789.2.AAAA\n{}")]  // a counter too long
    public void Verify_RefusesMalformedLines(string text)
    {
        using PageKey page = new();
        using RemoteClientKey key = Key(page);
        Assert.False(Verify(key, text));
    }

    [Fact]
    public void Split_TheLineEndMustBeNear()
    {
        byte[] json = Encoding.UTF8.GetBytes("""{"t":"ack","s":1}""");
        Assert.True(RemoteClientKey.TrySplit(json, out ReadOnlyMemory<byte> line, out ReadOnlyMemory<byte> rest));
        Assert.True(line.IsEmpty);
        Assert.Equal(json.Length, rest.Length);
        Assert.False(RemoteClientKey.TrySplit(Encoding.ASCII.GetBytes("1" + new string('2', RemoteClientKey.MaxLineLength) + "\n{}"), out _, out _));
    }

    [Theory]
    [InlineData("""{"kty":"RSA","crv":"P-256","x":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","y":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"kty":"EC","crv":"P-384","x":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","y":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"kty":"EC","crv":"P-256","x":"AAAA","y":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"kty":"EC","crv":"P-256","x":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"kty":"EC","crv":"P-256","x":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","y":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")] // not on the curve
    [InlineData("""{"kty":"EC","crv":"P-256","x":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+","y":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"kty":"EC","crv":"P-256","x":1,"y":2}""")]
    [InlineData("""[]""")]
    public void Jwk_RefusesWhatIsNotAP256PublicKey(string jwk)
    {
        using JsonDocument document = JsonDocument.Parse(jwk);
        Assert.Null(RemoteClientKey.FromJwk(document.RootElement, "0123456789abcdef"));
    }

    [Fact]
    public void Keys_TheFirstSignedHelloBindsItsKey()
    {
        using PageKey page = new();
        using PageKey other = new();
        using RemoteClientKeys keys = new();
        Assert.True(keys.CheckHello(Encoding.UTF8.GetBytes(page.Hello()), out ReadOnlyMemory<byte> json, out string? refusal), refusal);
        Assert.StartsWith("""{"t":"hello""", Encoding.UTF8.GetString(json.Span), StringComparison.Ordinal);
        Assert.True(keys.IsBound);

        // Another key, or no key, cannot take the session.
        Assert.False(keys.CheckHello(Encoding.UTF8.GetBytes(other.Hello()), out _, out refusal));
        Assert.Equal(RemoteClientKeys.OpenElsewhere, refusal);
        Assert.False(keys.CheckHello("""{"t":"hello","v":1}"""u8.ToArray(), out _, out refusal));

        // A hello of the bound key with another key in it is refused too, even signed by the bound key.
        Assert.False(keys.CheckHello(Encoding.UTF8.GetBytes(page.Sign($$"""{"t":"hello","v":1,"key":{{other.Jwk}}}""")), out _, out _));

        // Messages: signed, once.
        string ack = page.Sign("""{"t":"ack","s":1}""");
        Assert.True(keys.CheckMessage(Encoding.UTF8.GetBytes(ack), out json));
        Assert.Equal("""{"t":"ack","s":1}""", Encoding.UTF8.GetString(json.Span));
        Assert.False(keys.CheckMessage(Encoding.UTF8.GetBytes(ack), out _));
        Assert.False(keys.CheckMessage("""{"t":"ack","s":2}"""u8.ToArray(), out _));
        Assert.False(keys.CheckMessage(Encoding.UTF8.GetBytes(other.Sign("""{"t":"ack","s":3}""")), out _));
    }

    [Fact]
    public void Keys_Required_RefusesAPageWithoutAKey()
    {
        using RemoteClientKeys keys = new();
        Assert.False(keys.CheckHello("""{"t":"hello","v":1}"""u8.ToArray(), out _, out string? refusal));
        Assert.Equal(RemoteClientKeys.NeedsSecureConnection, refusal);

        // A key the page did not sign the hello with proves nothing.
        using PageKey page = new();
        Assert.False(keys.CheckHello(Encoding.UTF8.GetBytes($$"""{"t":"hello","v":1,"key":{{page.Jwk}}}"""), out _, out _));
        Assert.False(keys.IsBound);
    }

    [Fact]
    public void Keys_Optional_APageWithoutAKeyIsNotBound()
    {
        using RemoteClientKeys keys = new() { Policy = RemoteClientKeyPolicy.Optional };
        Assert.True(keys.CheckHello("""{"t":"hello","v":1}"""u8.ToArray(), out _, out _));
        Assert.False(keys.IsBound);
        Assert.True(keys.CheckMessage("""{"t":"ack","s":1}"""u8.ToArray(), out _));

        // A page with a key binds the instance; from then on everything is signed.
        using PageKey page = new();
        Assert.True(keys.CheckHello(Encoding.UTF8.GetBytes(page.Hello()), out _, out _));
        Assert.True(keys.IsBound);
        Assert.False(keys.CheckMessage("""{"t":"ack","s":2}"""u8.ToArray(), out _));
        Assert.True(keys.CheckMessage(Encoding.UTF8.GetBytes(page.Sign("""{"t":"ack","s":3}""")), out _));
    }

    [Fact]
    public void Keys_Off_IgnoresKeysAndSignatures()
    {
        using RemoteClientKeys keys = new() { Policy = RemoteClientKeyPolicy.Off };
        using PageKey page = new();
        Assert.True(keys.CheckHello(Encoding.UTF8.GetBytes(page.Hello()), out ReadOnlyMemory<byte> json, out _));
        Assert.StartsWith("""{"t":"hello""", Encoding.UTF8.GetString(json.Span), StringComparison.Ordinal);
        Assert.False(keys.IsBound);
        Assert.True(keys.CheckMessage("""{"t":"ack","s":1}"""u8.ToArray(), out _));
        string ack = page.Sign("""{"t":"ack","s":2}""");
        Assert.True(keys.CheckMessage(Encoding.UTF8.GetBytes(ack), out json));
        Assert.True(keys.CheckMessage(Encoding.UTF8.GetBytes(ack), out _));
        Assert.Equal("""{"t":"ack","s":2}""", Encoding.UTF8.GetString(json.Span));
    }

    [Theory]
    [InlineData(null, "required")]
    [InlineData("required", "required")]
    [InlineData(" Optional ", "optional")]
    [InlineData("off", "off")]
    [InlineData("no", "required")]
    public void Keys_ThePolicyOfTheVariable(string? value, string policy)
        => Assert.Equal(policy, RemoteClientKeys.PolicyName(RemoteClientKeys.ParsePolicy(value)));

    [Fact]
    public void Page_IsToldThePolicy()
    {
        string page = Encoding.UTF8.GetString(RemoteHttp.ClientFile("/", RemoteClientKeyPolicy.Optional)!.Value.Body);
        Assert.Contains("data-client-key=\"optional\"", page, StringComparison.Ordinal);
        Assert.NotNull(RemoteHttp.ClientFile("/remote-key.js"));
    }
}
