// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;

namespace System.Windows.Forms.Tests.Remote;

/// <summary>
///  A page's key as the display client has it (src/System.Windows.Forms.Remote/client/remote-key.js), for the tests: an
///  ECDSA P-256 key whose public key goes as a JWK, and messages signed as the page signs them. .NET's ECDsa signs as
///  r||s by default, like Web Crypto.
/// </summary>
internal sealed class PageKey : IDisposable
{
    private readonly ECDsa _ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>The epoch of the page (the time it started); a reload starts a higher one.</summary>
    internal long Epoch { get; set; } = 1_790_000_000_000;

    /// <summary>The next sequence.</summary>
    internal long Sequence { get; set; }

    /// <summary>The id of the session the key signs for, made by the page with its key.</summary>
    internal string Sid { get; set; } = Base64Url(RandomNumberGenerator.GetBytes(16));

    /// <summary>The public key, as the hello carries it.</summary>
    internal string Jwk
    {
        get
        {
            ECParameters parameters = _ecdsa.ExportParameters(false);
            return $$"""{"kty":"EC","crv":"P-256","x":"{{Base64Url(parameters.Q.X!)}}","y":"{{Base64Url(parameters.Q.Y!)}}"}""";
        }
    }

    /// <summary>A hello with this key, signed.</summary>
    internal string Hello(string screen = "[800,600,1,0,0,0]") => Sign($$"""{"t":"hello","v":1,"screen":{{screen}},"key":{{Jwk}},"sid":"{{Sid}}"}""");

    /// <summary>
    ///  A message signed with the next sequence: <c>{epoch}.{sequence}.{signature}\n{json}</c>, the signature of
    ///  <c>{sid}.{epoch}.{sequence}</c>.
    /// </summary>
    internal string Sign(string json) => Sign(Epoch, Sequence++, json);

    internal string Sign(long epoch, long sequence, string json)
    {
        string counter = $"{epoch}.{sequence}";
        byte[] signature = _ecdsa.SignData(Encoding.UTF8.GetBytes($"{Sid}.{counter}"), HashAlgorithmName.SHA256);
        return $"{counter}.{Base64Url(signature)}\n{json}";
    }

    internal static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Waits for the page's socket to be closed by the server; returns its status and description.</summary>
    internal static async Task<(int Status, string Reason)> ClosedAsync(WebSocket page)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        byte[] buffer = new byte[64 * 1024];
        while (true)
        {
            WebSocketReceiveResult result = await page.ReceiveAsync(buffer, timeout.Token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await page.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                return ((int)(page.CloseStatus ?? 0), page.CloseStatusDescription ?? "");
            }
        }
    }

    public void Dispose() => _ecdsa.Dispose();
}

/// <summary>Sockets of a page for the tests of the host.</summary>
internal static class PageSockets
{
    /// <summary>Two connected WebSockets over loopback: the host's side and the page's.</summary>
    internal static async Task<(WebSocket Host, WebSocket Page)> PairAsync()
    {
        System.Net.Sockets.TcpListener listener = new(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        System.Net.Sockets.TcpClient page = new();
        Task connect = page.ConnectAsync(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
        System.Net.Sockets.TcpClient host = await listener.AcceptTcpClientAsync();
        await connect;
        listener.Stop();
        return (WebSocket.CreateFromStream(host.GetStream(), new WebSocketCreationOptions { IsServer = true }),
            WebSocket.CreateFromStream(page.GetStream(), new WebSocketCreationOptions { IsServer = false }));
    }

    internal static Task SendAsync(WebSocket socket, string text)
        => socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    /// <summary>Waits for a call of the server to the page (its JSON contains <paramref name="text"/>); false: none came.</summary>
    internal static async Task<bool> ReceivesAsync(WebSocket page, string text)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        byte[] buffer = new byte[1 << 20];
        try
        {
            while (true)
            {
                WebSocketReceiveResult result = await page.ReceiveAsync(buffer, timeout.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return false;
                }

                if (result.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(buffer, 0, result.Count).Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
