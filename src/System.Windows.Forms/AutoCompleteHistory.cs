// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  The lists behind <see cref="AutoCompleteSource.HistoryList"/>, <see cref="AutoCompleteSource.RecentlyUsedList"/>,
///  <see cref="AutoCompleteSource.AllUrl"/> and <see cref="AutoCompleteSource.AllSystemSources"/> (a WinForms-NT
///  extension). On Windows those sources read the shell's URL history and most recently used list; WinForms-NT keeps
///  its own lists, per application:
///  <list type="bullet">
///   <item><see cref="Urls"/> (the history list): the web addresses typed and accepted (Enter) in a text box or combo
///    box whose source is <see cref="AutoCompleteSource.HistoryList"/>, <see cref="AutoCompleteSource.AllUrl"/> or
///    <see cref="AutoCompleteSource.AllSystemSources"/>, and the pages a <see cref="WebBrowser"/> navigated to;</item>
///   <item><see cref="RecentlyUsed"/> (the most recently used list): the files chosen in the open and save file dialogs
///    and the other text accepted in a box whose source is <see cref="AutoCompleteSource.RecentlyUsedList"/>,
///    <see cref="AutoCompleteSource.AllUrl"/> or <see cref="AutoCompleteSource.AllSystemSources"/>.</item>
///  </list>
///  The most recent entry comes first; each list keeps at most <see cref="MaximumCount"/> entries. The lists are saved
///  in <see cref="FilePath"/>, in the user's local application data folder.
/// </summary>
public static class AutoCompleteHistory
{
    private const string FileName = "AutoCompleteHistory.json";

    private static readonly object s_lock = new();
    private static List<string>? s_urls;
    private static List<string>? s_recentlyUsed;
    private static string? s_filePath;
    private static int s_maximumCount = 100;

    /// <summary>
    ///  Whether new entries are recorded (default <see langword="true"/>). The lists already recorded stay available to
    ///  AutoComplete; <see cref="Clear"/> removes them.
    /// </summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>The maximum number of entries of each list (default 100); older entries are dropped.</summary>
    public static int MaximumCount
    {
        get => s_maximumCount;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            lock (s_lock)
            {
                s_maximumCount = value;
                if (s_urls is not null && (Trim(s_urls) | Trim(s_recentlyUsed!)))
                {
                    Save();
                }
            }
        }
    }

    /// <summary>
    ///  The file of the lists: <c>&lt;local application data&gt;/&lt;company&gt;/&lt;product&gt;/AutoCompleteHistory.json</c>
    ///  (the folder of <see cref="Application.LocalUserAppDataPath"/> without the version).
    /// </summary>
    public static string FilePath
    {
        get
        {
            lock (s_lock)
            {
                return s_filePath ??= GetDefaultFilePath();
            }
        }
    }

    /// <summary>The web addresses of the history list, the most recent first.</summary>
    public static IReadOnlyList<string> Urls
    {
        get
        {
            lock (s_lock)
            {
                EnsureLoaded();
                return [.. s_urls!];
            }
        }
    }

    /// <summary>The entries of the most recently used list (files, commands), the most recent first.</summary>
    public static IReadOnlyList<string> RecentlyUsed
    {
        get
        {
            lock (s_lock)
            {
                EnsureLoaded();
                return [.. s_recentlyUsed!];
            }
        }
    }

    /// <summary>Adds a web address to the history list (moved first when it is already there).</summary>
    public static void AddUrl(string url) => Add(isUrl: true, url);

    /// <summary>Adds an entry (a file path, a command) to the most recently used list.</summary>
    public static void AddRecentlyUsed(string entry) => Add(isUrl: false, entry);

    /// <summary>Removes the entries of the history list.</summary>
    public static void ClearUrls() => ClearCore(urls: true, recentlyUsed: false);

    /// <summary>Removes the entries of the most recently used list.</summary>
    public static void ClearRecentlyUsed() => ClearCore(urls: false, recentlyUsed: true);

    /// <summary>Removes the entries of both lists (and their file).</summary>
    public static void Clear() => ClearCore(urls: true, recentlyUsed: true);

    // ------------------------------------------------------------------------------------------------------------
    // WinForms-NT
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The file used instead of <see cref="FilePath"/> (tests); setting it forgets the loaded lists.</summary>
    internal static string? NTFilePathOverride
    {
        get => s_filePath;
        set
        {
            lock (s_lock)
            {
                s_filePath = value;
                s_urls = null;
                s_recentlyUsed = null;
            }
        }
    }

    /// <summary>The strings an AutoComplete source reads from the lists.</summary>
    internal static IEnumerable<string> NTGetStrings(AutoCompleteSource source) => source switch
    {
        AutoCompleteSource.HistoryList => Urls,
        AutoCompleteSource.RecentlyUsedList => RecentlyUsed,
        AutoCompleteSource.AllUrl or AutoCompleteSource.AllSystemSources => [.. Urls, .. RecentlyUsed],
        _ => [],
    };

    /// <summary>Whether a source reads the lists.</summary>
    internal static bool NTUsesLists(AutoCompleteSource source)
        => source is AutoCompleteSource.HistoryList or AutoCompleteSource.RecentlyUsedList or AutoCompleteSource.AllUrl
            or AutoCompleteSource.AllSystemSources;

    /// <summary>
    ///  Text accepted (Enter) in a box whose AutoComplete source reads the lists: a web address goes to the history list
    ///  (sources that read it), other text to the most recently used list (sources that read it).
    /// </summary>
    internal static void NTRecordAccepted(string? text, AutoCompleteSource source)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || !NTUsesLists(source))
        {
            return;
        }

        if (source != AutoCompleteSource.RecentlyUsedList && NTIsUrl(text))
        {
            AddUrl(text);
        }
        else if (source != AutoCompleteSource.HistoryList)
        {
            AddRecentlyUsed(text);
        }
    }

    /// <summary>A <see cref="WebBrowser"/> navigated to a page: web pages go to the history list.</summary>
    internal static void NTAddNavigatedUrl(Uri? uri)
    {
        if (uri is { IsAbsoluteUri: true } && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            AddUrl(uri.AbsoluteUri);
        }
    }

    /// <summary>Files chosen in a file dialog go to the most recently used list.</summary>
    internal static void NTAddRecentFiles(IEnumerable<string>? fileNames)
    {
        foreach (string fileName in fileNames ?? [])
        {
            AddRecentlyUsed(fileName);
        }
    }

    /// <summary>Whether text is a web address: an absolute URI with a scheme other than a drive letter, or "www.".</summary>
    internal static bool NTIsUrl(string text)
        => text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            || (Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) && uri.Scheme.Length > 1 && !uri.IsFile && !uri.IsUnc);

    /// <summary>
    ///  The part of a web address an AutoComplete prefix may match besides its start: the text after the scheme and
    ///  after "www." (typing "exa" suggests "https://www.example.com/").
    /// </summary>
    internal static bool NTMatchesUrl(string url, string prefix)
    {
        int scheme = url.IndexOf("://", StringComparison.Ordinal);
        if (scheme < 0 || prefix.Contains("://", StringComparison.Ordinal))
        {
            return false;
        }

        ReadOnlySpan<char> rest = url.AsSpan(scheme + 3);
        if (rest.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
        {
            return true;
        }

        return rest.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            && rest[4..].StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Storage
    // ------------------------------------------------------------------------------------------------------------

    private static void Add(bool isUrl, string entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        entry = entry.Trim();
        if (entry.Length == 0 || !Enabled)
        {
            return;
        }

        lock (s_lock)
        {
            EnsureLoaded();
            List<string> list = isUrl ? s_urls! : s_recentlyUsed!;
            StringComparison comparison = isUrl || !OperatingSystem.IsLinux() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            int existing = list.FindIndex(e => string.Equals(e, entry, comparison));
            if (existing == 0 && list[0] == entry)
            {
                return;
            }

            if (existing >= 0)
            {
                list.RemoveAt(existing);
            }

            list.Insert(0, entry);
            Trim(list);
            Save();
        }
    }

    private static void ClearCore(bool urls, bool recentlyUsed)
    {
        lock (s_lock)
        {
            EnsureLoaded();
            if (urls)
            {
                s_urls!.Clear();
            }

            if (recentlyUsed)
            {
                s_recentlyUsed!.Clear();
            }

            if (s_urls!.Count == 0 && s_recentlyUsed!.Count == 0)
            {
                try
                {
                    File.Delete(FilePath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
            else
            {
                Save();
            }
        }
    }

    private static bool Trim(List<string> list)
    {
        if (list.Count <= s_maximumCount)
        {
            return false;
        }

        list.RemoveRange(s_maximumCount, list.Count - s_maximumCount);
        return true;
    }

    private sealed class Document
    {
        public List<string>? Urls { get; set; }

        public List<string>? RecentlyUsed { get; set; }
    }

    private static void EnsureLoaded()
    {
        if (s_urls is not null)
        {
            return;
        }

        s_urls = [];
        s_recentlyUsed = [];
        try
        {
            string path = FilePath;
            if (File.Exists(path))
            {
                Document? document = JsonSerializer.Deserialize<Document>(File.ReadAllText(path));
                s_urls = document?.Urls?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? [];
                s_recentlyUsed = document?.RecentlyUsed?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? [];
                Trim(s_urls);
                Trim(s_recentlyUsed);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // A missing or damaged file: start empty.
        }
    }

    private static void Save()
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Document { Urls = s_urls, RecentlyUsed = s_recentlyUsed }));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The lists stay in memory for this session.
        }
    }

    private static string GetDefaultFilePath()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(root))
        {
            root = Path.GetTempPath();
        }

        return Path.Combine(root, Sanitize(Application.CompanyName), Sanitize(Application.ProductName), FileName);
    }

    private static string Sanitize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "WinForms";
        }

        char[] invalid = Path.GetInvalidFileNameChars();
        return new string([.. name.Trim().Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c)]);
    }
}
