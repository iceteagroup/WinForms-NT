using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Microsoft.VisualBasic.Logging;

public enum DiskSpaceExhaustedOption
{
    ThrowException = 0,
    DiscardMessages = 1,
}

public enum LogFileCreationScheduleOption
{
    None = 0,
    Daily = 1,
    Weekly = 2,
}

public enum LogFileLocation
{
    TempDirectory = 0,
    LocalUserApplicationDirectory = 1,
    CommonApplicationDirectory = 2,
    ExecutableDirectory = 3,
    Custom = 4,
}

/// <summary>The trace listener of My.Application.Log: a text file in the application's data folder, a line per message.</summary>
public class FileLogTraceListener : TraceListener
{
    private StreamWriter? _stream;
    private string? _fullFileName;
    private DateTime _day;
    private string _baseFileName = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
    private string _customLocation = Application.UserAppDataPath;
    private LogFileLocation _location = LogFileLocation.LocalUserApplicationDirectory;
    private LogFileCreationScheduleOption _schedule;
    private Encoding _encoding = new UTF8Encoding(false);
    private bool _append = true;

    public FileLogTraceListener()
        : this("FileLogTraceListener")
    {
    }

    public FileLogTraceListener(string name)
        : base(name)
    {
    }

    public bool Append
    {
        get => _append;
        set => Change(ref _append, value);
    }

    public bool AutoFlush { get; set; }

    public string BaseFileName
    {
        get => _baseFileName;
        set
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentNullException(nameof(value));
            }

            Change(ref _baseFileName, Path.GetFileName(value));
        }
    }

    public string CustomLocation
    {
        get => _customLocation;
        set
        {
            string full = Path.GetFullPath(value);
            Directory.CreateDirectory(full);
            Location = LogFileLocation.Custom;
            Change(ref _customLocation, full);
        }
    }

    public string Delimiter { get; set; } = "\t";

    public DiskSpaceExhaustedOption DiskSpaceExhaustedBehavior { get; set; } = DiskSpaceExhaustedOption.DiscardMessages;

    public Encoding Encoding
    {
        get => _encoding;
        set => Change(ref _encoding, value ?? throw new ArgumentNullException(nameof(value)));
    }

    public string FullLogFileName
    {
        get
        {
            EnsureStream();
            return _fullFileName!;
        }
    }

    public bool IncludeHostName { get; set; }

    public LogFileLocation Location
    {
        get => _location;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(LogFileLocation));
            }

            Change(ref _location, value);
        }
    }

    public LogFileCreationScheduleOption LogFileCreationSchedule
    {
        get => _schedule;
        set => Change(ref _schedule, value);
    }

    public long MaxFileSize { get; set; } = 5000000;

    public long ReserveDiskSpace { get; set; } = 10000000;

    private void Change<T>(ref T field, T value)
    {
        if (!Equals(field, value))
        {
            CloseStream();
            field = value;
        }
    }

    private string Folder => _location switch
    {
        LogFileLocation.TempDirectory => Path.GetTempPath(),
        LogFileLocation.CommonApplicationDirectory => Application.CommonAppDataPath,
        LogFileLocation.ExecutableDirectory => Path.GetDirectoryName(Application.ExecutablePath) ?? AppContext.BaseDirectory,
        LogFileLocation.Custom => _customLocation,
        _ => Application.UserAppDataPath,
    };

    private void EnsureStream()
    {
        if (_stream is not null && (_schedule == LogFileCreationScheduleOption.None || _day == DateTime.Today))
        {
            return;
        }

        CloseStream();
        _day = DateTime.Today;
        string name = _schedule switch
        {
            LogFileCreationScheduleOption.Daily => $"{_baseFileName}-{DateTime.Now:yyyy-MM-dd}",
            LogFileCreationScheduleOption.Weekly => $"{_baseFileName}-{DateTime.Now.AddDays(-(int)DateTime.Now.DayOfWeek):yyyy-MM-dd}",
            _ => _baseFileName,
        };
        string folder = Folder;
        Directory.CreateDirectory(folder);

        // A file in use by another instance: <name>-1.log, <name>-2.log...
        for (int i = 0; i < 100; i++)
        {
            string path = Path.Combine(folder, (i == 0 ? name : $"{name}-{i}") + ".log");
            try
            {
                _stream = new StreamWriter(new FileStream(path, _append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read), _encoding);
                _fullFileName = path;
                return;
            }
            catch (IOException)
            {
            }
        }

        throw new InvalidOperationException("No log file could be opened.");
    }

    private void CloseStream()
    {
        _stream?.Dispose();
        _stream = null;
    }

    private bool HasRoom(int length)
    {
        if (_stream is null)
        {
            return false;
        }

        if (_stream.BaseStream.Length + length > MaxFileSize)
        {
            return DiskSpaceExhaustedBehavior == DiskSpaceExhaustedOption.ThrowException
                ? throw new InvalidOperationException("The log file reached its maximum size.")
                : false;
        }

        return true;
    }

    public override void Write(string? message)
    {
        EnsureStream();
        if (message is not null && HasRoom(message.Length))
        {
            _stream!.Write(message);
            if (AutoFlush)
            {
                _stream.Flush();
            }
        }
    }

    public override void WriteLine(string? message)
    {
        EnsureStream();
        if (HasRoom((message?.Length ?? 0) + 2))
        {
            _stream!.WriteLine(message);
            if (AutoFlush)
            {
                _stream.Flush();
            }
        }
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        if (Filter is not null && !Filter.ShouldTrace(eventCache, source, eventType, id, message, null, null, null))
        {
            return;
        }

        var line = new StringBuilder();
        line.Append(source).Append(Delimiter).Append(eventType).Append(Delimiter).Append(id.ToString(CultureInfo.InvariantCulture)).Append(Delimiter).Append(message);
        if ((TraceOutputOptions & TraceOptions.DateTime) != 0 && eventCache is not null)
        {
            line.Append(Delimiter).Append(eventCache.DateTime.ToString("u", CultureInfo.InvariantCulture));
        }

        if ((TraceOutputOptions & TraceOptions.ProcessId) != 0 && eventCache is not null)
        {
            line.Append(Delimiter).Append(eventCache.ProcessId.ToString(CultureInfo.InvariantCulture));
        }

        if ((TraceOutputOptions & TraceOptions.ThreadId) != 0 && eventCache is not null)
        {
            line.Append(Delimiter).Append(eventCache.ThreadId);
        }

        if (IncludeHostName)
        {
            line.Append(Delimiter).Append(Environment.MachineName);
        }

        WriteLine(line.ToString());
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args)
        => TraceEvent(eventCache, source, eventType, id, args is null || format is null ? format : string.Format(CultureInfo.InvariantCulture, format, args));

    public override void TraceData(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, object? data)
        => TraceEvent(eventCache, source, eventType, id, data?.ToString() ?? "");

    public override void TraceData(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, params object?[]? data)
        => TraceEvent(eventCache, source, eventType, id, data is null ? "" : string.Join(Delimiter, data));

    public override void Flush() => _stream?.Flush();

    public override void Close()
    {
        Dispose(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseStream();
        }

        base.Dispose(disposing);
    }

    protected override string[] GetSupportedAttributes() =>
    [
        "append", "Append", "autoflush", "AutoFlush", "autoFlush", "basefilename", "BaseFilename", "baseFilename", "BaseFileName", "baseFileName",
        "customlocation", "CustomLocation", "customLocation", "delimiter", "Delimiter", "diskspaceexhaustedbehavior", "DiskSpaceExhaustedBehavior",
        "diskSpaceExhaustedBehavior", "encoding", "Encoding", "includehostname", "IncludeHostName", "includeHostName", "location", "Location",
        "logfilecreationschedule", "LogFileCreationSchedule", "logFileCreationSchedule", "maxfilesize", "MaxFileSize", "maxFileSize",
        "reservediskspace", "ReserveDiskSpace", "reserveDiskSpace",
    ];
}

/// <summary>My.Application.Log.</summary>
public class Log
{
    private readonly TraceSource _traceSource;
    private FileLogTraceListener? _defaultFileLogWriter;

    public Log()
        : this("DefaultSource")
    {
    }

    public Log(string name)
    {
        _traceSource = new TraceSource(name, SourceLevels.Information);
        if (_traceSource.Listeners.Count <= 1)
        {
            InitializeWithDefaultsSinceNoConfigExists();
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => _traceSource.Close();
    }

    public FileLogTraceListener DefaultFileLogWriter
        => _defaultFileLogWriter ??= (FileLogTraceListener?)_traceSource.Listeners["FileLog"] ?? new FileLogTraceListener("FileLog");

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public TraceSource TraceSource => _traceSource;

    protected internal virtual void InitializeWithDefaultsSinceNoConfigExists()
    {
        _traceSource.Listeners.Add(new FileLogTraceListener("FileLog"));
        _traceSource.Switch.Level = SourceLevels.Information;
    }

    public void WriteEntry(string message) => WriteEntry(message, TraceEventType.Information, 0);

    public void WriteEntry(string message, TraceEventType severity) => WriteEntry(message, severity, DefaultId(severity));

    public void WriteEntry(string message, TraceEventType severity, int id) => _traceSource.TraceEvent(severity, id, message ?? "");

    public void WriteException(Exception ex) => WriteException(ex, TraceEventType.Error, "", DefaultId(TraceEventType.Error));

    public void WriteException(Exception ex, TraceEventType severity, string additionalInfo) => WriteException(ex, severity, additionalInfo, DefaultId(severity));

    public void WriteException(Exception ex, TraceEventType severity, string additionalInfo, int id)
    {
        ArgumentNullException.ThrowIfNull(ex);
        var message = new StringBuilder(ex.Message);
        if (!string.IsNullOrEmpty(additionalInfo))
        {
            message.Append(' ').Append(additionalInfo);
        }

        _traceSource.TraceEvent(severity, id, message.ToString());
    }

    private static int DefaultId(TraceEventType severity) => severity switch
    {
        TraceEventType.Information => 0,
        TraceEventType.Warning => 1,
        TraceEventType.Error => 2,
        TraceEventType.Critical => 3,
        TraceEventType.Start => 4,
        TraceEventType.Stop => 5,
        TraceEventType.Suspend => 6,
        TraceEventType.Resume => 7,
        TraceEventType.Verbose => 8,
        TraceEventType.Transfer => 9,
        _ => (int)severity,
    };
}
