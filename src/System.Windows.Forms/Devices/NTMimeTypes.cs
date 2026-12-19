// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  File extensions and MIME types: the content types of picked files and the MIME filters of the native file
///  pickers (a <see cref="FileDialog.Filter"/> such as <c>Images|*.png;*.jpg</c> becomes <c>image/png</c>,
///  <c>image/jpeg</c>).
/// </summary>
internal static class NTMimeTypes
{
    internal const string Any = "*/*";
    internal const string Binary = "application/octet-stream";

    private static readonly Dictionary<string, string> s_types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["txt"] = "text/plain",
        ["log"] = "text/plain",
        ["ini"] = "text/plain",
        ["md"] = "text/markdown",
        ["csv"] = "text/csv",
        ["tsv"] = "text/tab-separated-values",
        ["htm"] = "text/html",
        ["html"] = "text/html",
        ["css"] = "text/css",
        ["xml"] = "text/xml",
        ["rtf"] = "application/rtf",
        ["json"] = "application/json",
        ["js"] = "text/javascript",
        ["cs"] = "text/plain",
        ["pdf"] = "application/pdf",
        ["zip"] = "application/zip",
        ["gz"] = "application/gzip",
        ["7z"] = "application/x-7z-compressed",
        ["doc"] = "application/msword",
        ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["xls"] = "application/vnd.ms-excel",
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["ppt"] = "application/vnd.ms-powerpoint",
        ["pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ["odt"] = "application/vnd.oasis.opendocument.text",
        ["ods"] = "application/vnd.oasis.opendocument.spreadsheet",
        ["png"] = "image/png",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["gif"] = "image/gif",
        ["bmp"] = "image/bmp",
        ["webp"] = "image/webp",
        ["heic"] = "image/heic",
        ["tif"] = "image/tiff",
        ["tiff"] = "image/tiff",
        ["ico"] = "image/x-icon",
        ["svg"] = "image/svg+xml",
        ["mp3"] = "audio/mpeg",
        ["wav"] = "audio/wav",
        ["ogg"] = "audio/ogg",
        ["m4a"] = "audio/mp4",
        ["mp4"] = "video/mp4",
        ["m4v"] = "video/mp4",
        ["3gp"] = "video/3gpp",
        ["webm"] = "video/webm",
        ["mov"] = "video/quicktime",
        ["mkv"] = "video/x-matroska",
        ["apk"] = "application/vnd.android.package-archive",
    };

    /// <summary>The MIME type of a file extension (with or without the dot), or <c>application/octet-stream</c>.</summary>
    internal static string FromExtension(string? extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return Binary;
        }

        return s_types.TryGetValue(extension.TrimStart('.'), out string? type) ? type : Binary;
    }

    /// <summary>The MIME type of a file name.</summary>
    internal static string FromFileName(string? fileName) => FromExtension(Path.GetExtension(fileName));

    /// <summary>The preferred extension (without the dot) of a MIME type, or <see langword="null"/>.</summary>
    internal static string? ToExtension(string? mimeType)
    {
        if (string.IsNullOrEmpty(mimeType))
        {
            return null;
        }

        if (mimeType.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return "jpg";
        }

        foreach (KeyValuePair<string, string> pair in s_types)
        {
            if (pair.Value.Equals(mimeType, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Key;
            }
        }

        return null;
    }

    /// <summary>
    ///  The MIME types for file name patterns (<c>*.png</c>, <c>*.jp*g</c>, <c>*.*</c>): <c>*/*</c> when a pattern
    ///  accepts every file or has an unknown extension (the picker cannot filter it), else the distinct types.
    /// </summary>
    internal static IReadOnlyList<string> FromPatterns(IEnumerable<string> patterns)
    {
        List<string> types = [];
        foreach (string raw in patterns)
        {
            string pattern = raw.Trim();
            if (pattern.Length == 0)
            {
                continue;
            }

            string extension = Path.GetExtension(pattern);
            if (pattern is "*" or "*.*" || extension.Length <= 1 || extension.Contains('*') || extension.Contains('?'))
            {
                return [Any];
            }

            string type = FromExtension(extension);
            if (type == Binary)
            {
                return [Any];
            }

            if (!types.Contains(type, StringComparer.OrdinalIgnoreCase))
            {
                types.Add(type);
            }
        }

        return types.Count == 0 ? [Any] : types;
    }

    /// <summary>
    ///  The MIME types for the filter of a file dialog (<see cref="FileDialog.Filter"/>): those of the filter selected
    ///  by <paramref name="filterIndex"/> (one-based, like <see cref="FileDialog.FilterIndex"/>); <c>*/*</c> without a filter.
    /// </summary>
    internal static IReadOnlyList<string> FromFilter(string? filter, int filterIndex)
    {
        if (string.IsNullOrEmpty(filter))
        {
            return [Any];
        }

        string[] tokens = filter.Split('|');
        int pairs = tokens.Length / 2;
        if (pairs == 0)
        {
            return [Any];
        }

        int index = Math.Clamp(filterIndex, 1, pairs) - 1;
        return FromPatterns(tokens[index * 2 + 1].Split(';'));
    }
}
