// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WinFormsNT.Mcp;

/// <summary>
///  The per-user directory where every application with MCP enabled registers itself (docs/MCP.md, "Transport and
///  discovery"): one JSON file per running application, &lt;id&gt;.json, written by the application and read by
///  <c>winforms-nt mcp</c>. Shared source: compiled into System.Windows.Forms and into the winforms-nt tool.
/// </summary>
internal static class McpRegistry
{
    /// <summary>The version of the protocol between winforms-nt mcp and the applications.</summary>
    public const int ProtocolVersion = 1;

    /// <summary>Overrides the directory (tests, several isolated sessions).</summary>
    public const string DirectoryVariable = "WINFORMS_NT_MCP_DIR";

    /// <summary>
    ///  Windows: %LOCALAPPDATA%\WinForms-NT\mcp. Unix: $XDG_RUNTIME_DIR/winforms-nt/mcp, else
    ///  ~/.local/state/winforms-nt/mcp.
    /// </summary>
    public static string DirectoryPath
    {
        get
        {
            string? overridden = Environment.GetEnvironmentVariable(DirectoryVariable);
            if (!string.IsNullOrEmpty(overridden))
            {
                return Path.GetFullPath(overridden);
            }

            if (OperatingSystem.IsWindows())
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinForms-NT", "mcp");
            }

            string? runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrEmpty(runtime) && Directory.Exists(runtime))
            {
                return Path.Combine(runtime, "winforms-nt", "mcp");
            }

            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state", "winforms-nt", "mcp");
        }
    }

    /// <summary>Creates the directory, readable by the current user only (0700 on Unix).</summary>
    public static string EnsureDirectory()
    {
        string path = DirectoryPath;
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        else
        {
            // %LOCALAPPDATA% is private to the user already.
            Directory.CreateDirectory(path);
        }

        return path;
    }

    /// <summary>Whether the directory (and so its entries) can be trusted: on Unix, nobody but its owner can write it.</summary>
    public static bool IsTrusted(string path)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(path))
        {
            return Directory.Exists(path);
        }

        UnixFileMode mode = File.GetUnixFileMode(path);
        return (mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) == 0;
    }

    /// <summary>Writes the entry of an application atomically (a temporary file renamed), readable by its owner only.</summary>
    public static void Write(string id, JsonObject entry, string suffix = ".json")
    {
        string directory = EnsureDirectory();
        string path = Path.Combine(directory, id + suffix);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, entry.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public static void Delete(string id, string suffix = ".json")
    {
        try
        {
            File.Delete(Path.Combine(DirectoryPath, id + suffix));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The entries of the directory (not checked for life; see <see cref="IsAlive"/>).</summary>
    public static List<JsonObject> ReadAll(string suffix = ".json")
    {
        var entries = new List<JsonObject>();
        string directory = DirectoryPath;
        if (!IsTrusted(directory))
        {
            return entries;
        }

        foreach (string file in Directory.GetFiles(directory, "*" + suffix))
        {
            if (file.EndsWith(".crash.json", StringComparison.Ordinal) && suffix == ".json")
            {
                continue;
            }

            try
            {
                if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject entry && entry["id"] is not null)
                {
                    entries.Add(entry);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // Being written or removed: the next scan reads it.
            }
        }

        return entries;
    }

    /// <summary>The start time of a process as written in the entries: against a process id that was reused.</summary>
    public static string? StartTime(Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Whether the process of an entry still runs (the same process: its start time matches).</summary>
    public static bool IsAlive(JsonObject entry)
    {
        if (entry["pid"]?.GetValue<int>() is not int pid)
        {
            return false;
        }

        try
        {
            using Process process = Process.GetProcessById(pid);
            if (process.HasExited)
            {
                return false;
            }

            string? expected = entry["started"]?.GetValue<string>();
            string? actual = StartTime(process);
            if (expected is null || actual is null)
            {
                return true;
            }

            // Times read back may differ by rounding: the same second is the same process.
            return DateTime.TryParse(expected, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime a)
                && DateTime.TryParse(actual, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime b)
                && Math.Abs((a - b).TotalSeconds) < 2;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
