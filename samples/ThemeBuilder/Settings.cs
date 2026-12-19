// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;

namespace ThemeBuilder;

/// <summary>The builder's settings (the recent files), in the user's application data folder. Errors are ignored.</summary>
internal sealed class Settings
{
    private const int MaxRecent = 8;

    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinForms-NT", "ThemeBuilder", "settings.json");

    public List<string> Recent { get; set; } = [];

    internal static Settings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings() : new Settings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Settings();
        }
    }

    internal void AddRecent(string path)
    {
        path = Path.GetFullPath(path);
        Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, path);
        if (Recent.Count > MaxRecent)
        {
            Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
        }

        Save();
    }

    internal void RemoveRecent(string path)
    {
        Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The recent files are a convenience.
        }
    }
}
