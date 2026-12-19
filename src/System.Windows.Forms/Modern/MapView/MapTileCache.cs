// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Net.Http;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Downloads raster map tiles with <see cref="HttpClient"/> and keeps the decoded bitmaps in a bounded in-memory
///  cache shared by all <see cref="MapView"/> controls (least recently used tiles are evicted). Downloads run in the
///  background; <see cref="TileLoaded"/> is raised on the thread pool when a tile becomes available.
/// </summary>
internal sealed class MapTileCache
{
    private const int Capacity = 512;
    private const int MaxConcurrent = 6;

    private static HttpClient? s_client;
    private readonly object _lock = new();
    private readonly Dictionary<string, LinkedListNode<(string Url, Bitmap? Image)>> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Url, Bitmap? Image)> _order = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _throttle = new(MaxConcurrent);

    internal static MapTileCache Shared { get; } = new();

    /// <summary>Downloads a tile (replaceable by tests). The default uses a shared <see cref="HttpClient"/>.</summary>
    internal Func<string, CancellationToken, Task<byte[]>> Fetch { get; set; } = DefaultFetch;

    /// <summary>Raised (on a worker thread) with the URL of a tile that finished loading.</summary>
    internal event Action<string>? TileLoaded;

    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    ///  The tile bitmap when it is cached; otherwise starts its download (once) and returns null. A tile that failed
    ///  to load is cached as missing (null) and not requested again.
    /// </summary>
    internal Bitmap? Get(string url, out bool cached)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(url, out LinkedListNode<(string Url, Bitmap? Image)>? node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                cached = true;
                return node.Value.Image;
            }

            cached = false;
            if (!_pending.Add(url))
            {
                return null;
            }
        }

        _ = LoadAsync(url);
        return null;
    }

    internal void Clear()
    {
        lock (_lock)
        {
            foreach ((_, Bitmap? image) in _order)
            {
                image?.Dispose();
            }

            _entries.Clear();
            _order.Clear();
            _pending.Clear();
        }
    }

    private async Task LoadAsync(string url)
    {
        Bitmap? image = null;
        await _throttle.WaitAsync().ConfigureAwait(false);
        try
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
            byte[] data = await Fetch(url, timeout.Token).ConfigureAwait(false);
            using MemoryStream stream = new(data);
            using Bitmap decoded = new(stream);
            image = new Bitmap(decoded);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or ArgumentException or IOException or InvalidOperationException or NotSupportedException)
        {
            image = null;
        }
        finally
        {
            _throttle.Release();
        }

        lock (_lock)
        {
            _pending.Remove(url);
            if (_entries.ContainsKey(url))
            {
                image?.Dispose();
                return;
            }

            _entries[url] = _order.AddFirst((url, image));
            while (_entries.Count > Capacity && _order.Last is { } last)
            {
                _order.RemoveLast();
                _entries.Remove(last.Value.Url);
                last.Value.Image?.Dispose();
            }
        }

        TileLoaded?.Invoke(url);
    }

    private static async Task<byte[]> DefaultFetch(string url, CancellationToken cancellationToken)
    {
        HttpClient client = s_client ??= CreateClient();
        return await client.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
    }

    private static HttpClient CreateClient()
    {
        HttpClient client = new();

        // The OpenStreetMap tile usage policy requires an identifying User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WinForms-NT-MapView/1.0");
        return client;
    }
}
