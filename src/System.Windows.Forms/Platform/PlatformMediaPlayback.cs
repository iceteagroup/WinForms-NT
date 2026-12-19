// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Selects the media backend of <see cref="MediaPlayer"/> (docs/MEDIA.md): the one set with <see cref="Use"/>; the one
///  named by the <c>WINFORMS_NT_MEDIA</c> environment variable (<c>MediaFoundation</c>, <c>GStreamer</c>,
///  <c>AVFoundation</c>, <c>Headless</c>, <c>None</c>); the platform's (<see cref="IPlatform.MediaPlayback"/>); the
///  operating system's default (<see cref="SystemDefault"/>).
/// </summary>
/// <remarks>
///  The native backends live in the backend assemblies (the controls assembly has no native code): Media Foundation in
///  System.Windows.Forms.Win32, GStreamer in System.Windows.Forms.X11 and System.Windows.Forms.Sdl (shared sources),
///  AVFoundation in System.Windows.Forms.Mac and System.Windows.Forms.iOS, Android's in System.Windows.Forms.Android.
///  A backend named here is found in the assemblies deployed with the application.
/// </remarks>
public static class PlatformMediaPlayback
{
    private static readonly object s_lock = new();
    private static readonly Dictionary<string, IPlatformMediaPlayback?> s_named = new(StringComparer.OrdinalIgnoreCase);
    private static IPlatformMediaPlayback? s_override;
    private static IPlatformMediaPlayback? s_systemDefault;

    /// <summary>Gets the media backend for new players.</summary>
    public static IPlatformMediaPlayback Current
    {
        get
        {
            if (Volatile.Read(ref s_override) is { } media)
            {
                return media;
            }

            string? requested = Environment.GetEnvironmentVariable("WINFORMS_NT_MEDIA");
            if (!string.IsNullOrWhiteSpace(requested) && Named(requested.Trim()) is { } named)
            {
                return named;
            }

            return NTPlatform.Current.MediaPlayback ?? SystemDefault;
        }
    }

    /// <summary>Sets the media backend for new players (null restores the default selection).</summary>
    public static void Use(IPlatformMediaPlayback? media) => Volatile.Write(ref s_override, media);

    /// <summary>
    ///  Creates the backend <paramref name="name"/>: <c>MediaFoundation</c> (or <c>mf</c>), <c>GStreamer</c> (or
    ///  <c>gst</c>), <c>AVFoundation</c>, <c>Headless</c>, <c>None</c> or <c>System</c>; <see langword="null"/> when the
    ///  name is unknown or the assembly of that backend is not deployed with the application.
    /// </summary>
    public static IPlatformMediaPlayback? Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant() switch
        {
            "mediafoundation" or "mf" => Load(MediaFoundationType, Win32Assembly),
            "gstreamer" or "gst" => Load(GStreamerType, X11Assembly, SdlAssembly),
            "avfoundation" => Load(AVFoundationType, MacAssembly, IOSAssembly),
            "headless" or "fake" => new HeadlessMediaPlayback(),
            "none" => new UnavailableMediaPlayback("None", "WinForms-NT: media playback is turned off (WINFORMS_NT_MEDIA=None)."),
            "system" => SystemDefault,
            _ => null,
        };
    }

    /// <summary>
    ///  Gets the operating system's backend: Media Foundation on Windows, AVFoundation on macOS and iOS, GStreamer
    ///  elsewhere (Linux, FreeBSD), when the backend assembly is deployed; otherwise a backend whose players fail with
    ///  a message saying what is missing.
    /// </summary>
    public static IPlatformMediaPlayback SystemDefault
    {
        get
        {
            IPlatformMediaPlayback? media = Volatile.Read(ref s_systemDefault);
            if (media is null)
            {
                IPlatformMediaPlayback created =
                    (OperatingSystem.IsWindows() ? Create("MediaFoundation")
                    : OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() ? Create("AVFoundation")
                    : OperatingSystem.IsAndroid() || OperatingSystem.IsBrowser() || OperatingSystem.IsWasi() ? null
                    : Create("GStreamer"))
                    ?? new UnavailableMediaPlayback("None", OperatingSystem.IsAndroid()
                        ? "WinForms-NT: media on Android needs the Android platform backend (System.Windows.Forms.Android)."
                        : "WinForms-NT: no media backend is deployed with the application (System.Windows.Forms.Win32 on Windows, System.Windows.Forms.Mac on macOS, System.Windows.Forms.X11 or System.Windows.Forms.Sdl on Linux).");
                media = Interlocked.CompareExchange(ref s_systemDefault, created, null) ?? created;
            }

            return media;
        }
    }

    /// <summary>The backend named by the environment variable, created once.</summary>
    private static IPlatformMediaPlayback? Named(string name)
    {
        lock (s_lock)
        {
            if (!s_named.TryGetValue(name, out IPlatformMediaPlayback? media))
            {
                media = Create(name);
                if (media is null)
                {
                    Debug.WriteLine($"WinForms-NT: the media backend '{name}' (WINFORMS_NT_MEDIA) is not available; using the default.");
                }

                s_named[name] = media;
            }

            return media;
        }
    }

    private const string Win32Assembly = "System.Windows.Forms.Win32";
    private const string X11Assembly = "System.Windows.Forms.X11";
    private const string SdlAssembly = "System.Windows.Forms.Sdl";
    private const string MacAssembly = "System.Windows.Forms.Mac";
    private const string IOSAssembly = "System.Windows.Forms.iOS";
    private const string MediaFoundationType = "System.Windows.Forms.Platform.Win32.MediaFoundationMediaPlayback";
    private const string GStreamerType = "System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback";
    private const string AVFoundationType = "System.Windows.Forms.Platform.Apple.AVFoundationMediaPlayback";

    [UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "The backends are rooted by their platforms (IPlatform.MediaPlayback); a trimmed application that names another one sets it with Use.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The backends are rooted by their platforms (IPlatform.MediaPlayback).")]
    private static IPlatformMediaPlayback? Load(string typeName, params string[] assemblies)
    {
        foreach (string assemblyName in assemblies)
        {
            try
            {
                Assembly assembly = Assembly.Load(new AssemblyName(assemblyName));
                if (assembly.GetType(typeName) is { } type
                    && Activator.CreateInstance(type, nonPublic: true) is IPlatformMediaPlayback media)
                {
                    return media;
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException or TargetInvocationException or MissingMethodException)
            {
                Debug.WriteLine($"WinForms-NT: media backend {typeName} from {assemblyName}: {ex.Message}");
            }
        }

        return null;
    }
}

/// <summary>A media backend that cannot play anything: every open fails with its message.</summary>
public sealed class UnavailableMediaPlayback : IPlatformMediaPlayback
{
    private readonly string _message;

    /// <summary>Initializes a new instance of the <see cref="UnavailableMediaPlayback"/> class.</summary>
    public UnavailableMediaPlayback(string name, string message)
    {
        Name = name;
        _message = message;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) => new UnavailableMediaPlayer(client, PlatformMediaFailure.NoBackend, _message);
}

/// <summary>A player that reports a failure when it opens media (backends use it when their framework is missing).</summary>
public sealed class UnavailableMediaPlayer : IPlatformMediaPlayer
{
    private readonly IPlatformMediaPlayerClient _client;
    private readonly PlatformMediaFailure _failure;
    private readonly string _message;

    /// <summary>Initializes a new instance of the <see cref="UnavailableMediaPlayer"/> class.</summary>
    public UnavailableMediaPlayer(IPlatformMediaPlayerClient client, PlatformMediaFailure failure, string message)
    {
        _client = client;
        _failure = failure;
        _message = message;
    }

    /// <inheritdoc/>
    public double Rate { get; set; }

    /// <inheritdoc/>
    public TimeSpan Position { get; set; }

    /// <inheritdoc/>
    public TimeSpan? Duration => null;

    /// <inheritdoc/>
    public double Volume { get; set; }

    /// <inheritdoc/>
    public double Balance { get; set; }

    /// <inheritdoc/>
    public bool IsScrubbingEnabled { get; set; }

    /// <inheritdoc/>
    public bool HasAudio => false;

    /// <inheritdoc/>
    public bool HasVideo => false;

    /// <inheritdoc/>
    public int NaturalWidth => 0;

    /// <inheritdoc/>
    public int NaturalHeight => 0;

    /// <inheritdoc/>
    public bool IsBuffering => false;

    /// <inheritdoc/>
    public double BufferingProgress => 0;

    /// <inheritdoc/>
    public double DownloadProgress => 0;

    /// <inheritdoc/>
    public bool CanPause => false;

    /// <inheritdoc/>
    public PlatformVideoFrame? CurrentFrame => null;

    /// <inheritdoc/>
    public void Open(Uri source) => ThreadPool.QueueUserWorkItem(_ => _client.OnFailed(_failure, _message));

    /// <inheritdoc/>
    public void Close()
    {
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
