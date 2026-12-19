using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.VisualBasic.MyServices;

namespace Microsoft.VisualBasic.Devices;

public delegate void NetworkAvailableEventHandler(object sender, NetworkAvailableEventArgs e);

public class NetworkAvailableEventArgs : EventArgs
{
    public NetworkAvailableEventArgs(bool networkAvailable) => IsNetworkAvailable = networkAvailable;

    public bool IsNetworkAvailable { get; }
}

/// <summary>My.Computer.Audio. System.Media plays sounds on Windows only: elsewhere a sound is skipped.</summary>
public class Audio
{
    private SoundPlayer? _player;

    public Audio()
    {
    }

    public void Play(string location) => Play(location, AudioPlayMode.Background);

    public void Play(string location, AudioPlayMode playMode)
    {
        ArgumentNullException.ThrowIfNull(location);
        Play(() => new SoundPlayer(location), playMode);
    }

    public void Play(byte[] data, AudioPlayMode playMode)
    {
        ArgumentNullException.ThrowIfNull(data);
        Play(() => new SoundPlayer(new MemoryStream(data)), playMode);
    }

    public void Play(Stream stream, AudioPlayMode playMode)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Play(() => new SoundPlayer(stream), playMode);
    }

    public void PlaySystemSound(SystemSound systemSound)
    {
        ArgumentNullException.ThrowIfNull(systemSound);
        try
        {
            systemSound.Play();
        }
        catch (PlatformNotSupportedException)
        {
        }
    }

    public void Stop()
    {
        try
        {
            _player?.Stop();
        }
        catch (PlatformNotSupportedException)
        {
        }
    }

    private void Play(Func<SoundPlayer> create, AudioPlayMode playMode)
    {
        if (!Enum.IsDefined(playMode))
        {
            throw new InvalidEnumArgumentException(nameof(playMode), (int)playMode, typeof(AudioPlayMode));
        }

        try
        {
            SoundPlayer player = create();
            _player?.Stop();
            _player = player;
            switch (playMode)
            {
                case AudioPlayMode.WaitToComplete:
                    player.PlaySync();
                    break;
                case AudioPlayMode.Background:
                    player.Play();
                    break;
                case AudioPlayMode.BackgroundLoop:
                    player.PlayLooping();
                    break;
            }
        }
        catch (PlatformNotSupportedException)
        {
        }
    }
}

/// <summary>My.Computer.Clock.</summary>
public class Clock
{
    public Clock()
    {
    }

    public DateTime LocalTime => DateTime.Now;

    public DateTime GmtTime => DateTime.UtcNow;

    public int TickCount => Environment.TickCount;
}

/// <summary>My.Computer.Info.</summary>
public class ComputerInfo
{
    public ComputerInfo()
    {
    }

    public ulong TotalPhysicalMemory => (ulong)Math.Max(0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    public ulong AvailablePhysicalMemory
    {
        get
        {
            // Linux: MemAvailable of /proc/meminfo; elsewhere what the garbage collector sees as free.
            try
            {
                if (OperatingSystem.IsLinux())
                {
                    foreach (string line in File.ReadLines("/proc/meminfo"))
                    {
                        if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                        {
                            string digits = new(line.AsSpan(13).Trim().ToString().TakeWhileDigits());
                            return ulong.Parse(digits, CultureInfo.InvariantCulture) * 1024;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or FormatException or UnauthorizedAccessException)
            {
            }

            GCMemoryInfo info = GC.GetGCMemoryInfo();
            return (ulong)Math.Max(0, info.TotalAvailableMemoryBytes - info.MemoryLoadBytes);
        }
    }

    public ulong TotalVirtualMemory => TotalPhysicalMemory;

    public ulong AvailableVirtualMemory => AvailablePhysicalMemory;

    public CultureInfo InstalledUICulture => CultureInfo.InstalledUICulture;

    public string OSFullName => RuntimeInformation.OSDescription;

    public string OSPlatform => Environment.OSVersion.Platform.ToString();

    public string OSVersion => Environment.OSVersion.Version.ToString();
}

internal static class StringExtensions
{
    public static char[] TakeWhileDigits(this string text)
    {
        int length = 0;
        while (length < text.Length && char.IsAsciiDigit(text[length]))
        {
            length++;
        }

        return text.AsSpan(0, length).ToArray();
    }
}

/// <summary>My.Computer.Keyboard.</summary>
public class Keyboard
{
    public Keyboard()
    {
    }

    public bool AltKeyDown => (Control.ModifierKeys & Keys.Alt) != 0;

    public bool CtrlKeyDown => (Control.ModifierKeys & Keys.Control) != 0;

    public bool ShiftKeyDown => (Control.ModifierKeys & Keys.Shift) != 0;

    public bool CapsLock => Control.IsKeyLocked(Keys.CapsLock);

    public bool NumLock => Control.IsKeyLocked(Keys.NumLock);

    public bool ScrollLock => Control.IsKeyLocked(Keys.Scroll);

    public void SendKeys(string keys) => SendKeys(keys, false);

    public void SendKeys(string keys, bool wait)
    {
        if (wait)
        {
            System.Windows.Forms.SendKeys.SendWait(keys);
        }
        else
        {
            System.Windows.Forms.SendKeys.Send(keys);
        }
    }
}

/// <summary>My.Computer.Mouse.</summary>
public class Mouse
{
    public Mouse()
    {
    }

    public bool ButtonsSwapped => SystemInformation.MousePresent
        ? SystemInformation.MouseButtonsSwapped
        : throw new InvalidOperationException("No mouse is present.");

    public bool WheelExists => SystemInformation.MousePresent
        ? SystemInformation.MouseWheelPresent
        : throw new InvalidOperationException("No mouse is present.");

    public int WheelScrollLines => WheelExists
        ? SystemInformation.MouseWheelScrollLines
        : throw new InvalidOperationException("The mouse has no wheel.");
}

/// <summary>
///  My.Computer.Network. Downloads and uploads go through HttpClient; the progress dialog of Microsoft's
///  implementation (showUI) is not shown.
/// </summary>
public class Network
{
    private const int DefaultTimeout = 100000;
    private const int DefaultPingTimeout = 1000;
    private NetworkAvailableEventHandler? _handlers;
    private SynchronizationContext? _context;

    public Network()
    {
    }

    public bool IsAvailable => NetworkInterface.GetIsNetworkAvailable();

    public event NetworkAvailableEventHandler? NetworkAvailabilityChanged
    {
        add
        {
            if (_handlers is null)
            {
                _context = SynchronizationContext.Current;
                NetworkChange.NetworkAvailabilityChanged += OnAvailabilityChanged;
            }

            _handlers += value;
        }

        remove
        {
            _handlers -= value;
            if (_handlers is null)
            {
                NetworkChange.NetworkAvailabilityChanged -= OnAvailabilityChanged;
            }
        }
    }

    private void OnAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
    {
        NetworkAvailableEventHandler? handlers = _handlers;
        if (handlers is null)
        {
            return;
        }

        var args = new NetworkAvailableEventArgs(e.IsAvailable);
        if (_context is not null)
        {
            _context.Post(_ => handlers(this, args), null);
        }
        else
        {
            handlers(this, args);
        }
    }

    public bool Ping(string hostNameOrAddress) => Ping(hostNameOrAddress, DefaultPingTimeout);

    public bool Ping(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Ping(address.Host, DefaultPingTimeout);
    }

    public bool Ping(Uri address, int timeout)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Ping(address.Host, timeout);
    }

    public bool Ping(string hostNameOrAddress, int timeout)
    {
        if (!IsAvailable)
        {
            throw new InvalidOperationException("The network is not available.");
        }

        using var ping = new Ping();
        return ping.Send(hostNameOrAddress, timeout).Status == IPStatus.Success;
    }

    public void DownloadFile(string address, string destinationFileName)
        => DownloadFile(address, destinationFileName, "", "", false, DefaultTimeout, false);

    public void DownloadFile(Uri address, string destinationFileName)
        => DownloadFile(address, destinationFileName, "", "", false, DefaultTimeout, false);

    public void DownloadFile(string address, string destinationFileName, string userName, string password)
        => DownloadFile(address, destinationFileName, userName, password, false, DefaultTimeout, false);

    public void DownloadFile(Uri address, string destinationFileName, string userName, string password)
        => DownloadFile(address, destinationFileName, userName, password, false, DefaultTimeout, false);

    public void DownloadFile(string address, string destinationFileName, string userName, string password, bool showUI, int connectionTimeout, bool overwrite)
        => DownloadFile(address, destinationFileName, userName, password, showUI, connectionTimeout, overwrite, UICancelOption.ThrowException);

    public void DownloadFile(string address, string destinationFileName, string userName, string password, bool showUI, int connectionTimeout, bool overwrite, UICancelOption onUserCancel)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentNullException(nameof(address));
        }

        DownloadFile(new Uri(address.Trim()), destinationFileName, userName, password, showUI, connectionTimeout, overwrite, onUserCancel);
    }

    public void DownloadFile(Uri address, string destinationFileName, string userName, string password, bool showUI, int connectionTimeout, bool overwrite)
        => DownloadFile(address, destinationFileName, userName, password, showUI, connectionTimeout, overwrite, UICancelOption.ThrowException);

    public void DownloadFile(Uri address, string destinationFileName, string userName, string password, bool showUI, int connectionTimeout, bool overwrite, UICancelOption onUserCancel)
        => DownloadFile(address, destinationFileName, Credentials(userName, password), showUI, connectionTimeout, overwrite, onUserCancel);

    public void DownloadFile(Uri address, string destinationFileName, ICredentials networkCredentials, bool showUI, int connectionTimeout, bool overwrite)
        => DownloadFile(address, destinationFileName, networkCredentials, showUI, connectionTimeout, overwrite, UICancelOption.ThrowException);

    public void DownloadFile(Uri address, string destinationFileName, ICredentials? networkCredentials, bool showUI, int connectionTimeout, bool overwrite, UICancelOption onUserCancel)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (connectionTimeout <= 0)
        {
            throw new ArgumentException("The timeout must be greater than 0.", nameof(connectionTimeout));
        }

        if (string.IsNullOrEmpty(destinationFileName))
        {
            throw new ArgumentNullException(nameof(destinationFileName));
        }

        string path = Path.GetFullPath(destinationFileName);
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException("The destination is a folder: a file name is needed.");
        }

        if (File.Exists(path) && !overwrite)
        {
            throw new IOException($"The file '{destinationFileName}' already exists.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using HttpClient client = Client(networkCredentials, connectionTimeout);
        using HttpResponseMessage response = client.Send(new HttpRequestMessage(HttpMethod.Get, address), HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using Stream source = response.Content.ReadAsStream();
        using FileStream target = File.Create(path);
        source.CopyTo(target);
    }

    public void UploadFile(string sourceFileName, string address)
        => UploadFile(sourceFileName, address, "", "", false, DefaultTimeout);

    public void UploadFile(string sourceFileName, Uri address)
        => UploadFile(sourceFileName, address, "", "", false, DefaultTimeout);

    public void UploadFile(string sourceFileName, string address, string userName, string password)
        => UploadFile(sourceFileName, address, userName, password, false, DefaultTimeout);

    public void UploadFile(string sourceFileName, Uri address, string userName, string password)
        => UploadFile(sourceFileName, address, userName, password, false, DefaultTimeout);

    public void UploadFile(string sourceFileName, string address, string userName, string password, bool showUI, int connectionTimeout)
        => UploadFile(sourceFileName, address, userName, password, showUI, connectionTimeout, UICancelOption.ThrowException);

    public void UploadFile(string sourceFileName, string address, string userName, string password, bool showUI, int connectionTimeout, UICancelOption onUserCancel)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentNullException(nameof(address));
        }

        UploadFile(sourceFileName, new Uri(address.Trim()), userName, password, showUI, connectionTimeout, onUserCancel);
    }

    public void UploadFile(string sourceFileName, Uri address, string userName, string password, bool showUI, int connectionTimeout)
        => UploadFile(sourceFileName, address, userName, password, showUI, connectionTimeout, UICancelOption.ThrowException);

    public void UploadFile(string sourceFileName, Uri address, string userName, string password, bool showUI, int connectionTimeout, UICancelOption onUserCancel)
        => UploadFile(sourceFileName, address, Credentials(userName, password), showUI, connectionTimeout, onUserCancel);

    public void UploadFile(string sourceFileName, Uri address, ICredentials networkCredentials, bool showUI, int connectionTimeout)
        => UploadFile(sourceFileName, address, networkCredentials, showUI, connectionTimeout, UICancelOption.ThrowException);

    public void UploadFile(string sourceFileName, Uri address, ICredentials? networkCredentials, bool showUI, int connectionTimeout, UICancelOption onUserCancel)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = Path.GetFullPath(sourceFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"The file '{sourceFileName}' was not found.", sourceFileName);
        }

        if (connectionTimeout <= 0)
        {
            throw new ArgumentException("The timeout must be greater than 0.", nameof(connectionTimeout));
        }

        using HttpClient client = Client(networkCredentials, connectionTimeout);
        using FileStream source = File.OpenRead(path);
        using var content = new MultipartFormDataContent { { new StreamContent(source), "file", Path.GetFileName(path) } };
        using HttpResponseMessage response = client.Send(new HttpRequestMessage(HttpMethod.Post, address) { Content = content });
        response.EnsureSuccessStatusCode();
    }

    private static ICredentials? Credentials(string? userName, string? password)
        => string.IsNullOrEmpty(userName) ? null : new NetworkCredential(userName, password ?? "");

    private static HttpClient Client(ICredentials? credentials, int timeout)
    {
        var handler = new HttpClientHandler();
        if (credentials is not null)
        {
            handler.Credentials = credentials;
        }

        return new HttpClient(handler, disposeHandler: true) { Timeout = TimeSpan.FromMilliseconds(timeout) };
    }
}

/// <summary>My.Computer of a server or console application.</summary>
public class ServerComputer
{
    private Clock? _clock;
    private ComputerInfo? _info;
    private FileSystemProxy? _fileSystem;
    private Network? _network;
    private RegistryProxy? _registry;

    public ServerComputer()
    {
    }

    public Clock Clock => _clock ??= new Clock();

    public FileSystemProxy FileSystem => _fileSystem ??= new FileSystemProxy();

    public ComputerInfo Info => _info ??= new ComputerInfo();

    public string Name => Environment.MachineName;

    public Network Network => _network ??= new Network();

    public RegistryProxy Registry => _registry ??= new RegistryProxy();
}

/// <summary>My.Computer.</summary>
public class Computer : ServerComputer
{
    private Audio? _audio;
    private ClipboardProxy? _clipboard;
    private Keyboard? _keyboard;
    private Mouse? _mouse;

    public Computer()
    {
    }

    public Audio Audio => _audio ??= new Audio();

    public ClipboardProxy Clipboard => _clipboard ??= new ClipboardProxy();

    public Keyboard Keyboard => _keyboard ??= new Keyboard();

    public Mouse Mouse => _mouse ??= new Mouse();

    public Screen Screen => Screen.PrimaryScreen!;
}
