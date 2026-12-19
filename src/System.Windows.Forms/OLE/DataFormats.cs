// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Provides static, predefined clipboard format names. WinForms-NT keeps the Windows format names and identifiers
///  so that data is exchanged with the same names; registered formats get identifiers from 0xC000.
/// </summary>
public static partial class DataFormats
{
    public static readonly string Text = "Text";
    public static readonly string UnicodeText = "UnicodeText";
    public static readonly string Dib = "DeviceIndependentBitmap";
    public static readonly string Bitmap = "Bitmap";
    public static readonly string EnhancedMetafile = "EnhancedMetafile";
    public static readonly string MetafilePict = "MetaFilePict";
    public static readonly string SymbolicLink = "SymbolicLink";
    public static readonly string Dif = "DataInterchangeFormat";
    public static readonly string Tiff = "TaggedImageFileFormat";
    public static readonly string OemText = "OEMText";
    public static readonly string Palette = "Palette";
    public static readonly string PenData = "PenData";
    public static readonly string Riff = "RiffAudio";
    public static readonly string WaveAudio = "WaveAudio";
    public static readonly string FileDrop = "FileDrop";
    public static readonly string Locale = "Locale";
    public static readonly string Html = "HTML Format";
    public static readonly string Rtf = "Rich Text Format";
    public static readonly string CommaSeparatedValue = "Csv";
    public static readonly string StringFormat = typeof(string).FullName!;
    public static readonly string Serializable = "WindowsForms10PersistentObject";

    private static readonly object s_lock = new();
    private static readonly List<Format> s_formats =
    [
        new(UnicodeText, 13), new(Text, 1), new(Bitmap, 2), new(MetafilePict, 3), new(EnhancedMetafile, 14),
        new(Dif, 5), new(Tiff, 6), new(OemText, 7), new(Dib, 8), new(Palette, 9), new(PenData, 10), new(Riff, 11),
        new(WaveAudio, 12), new(FileDrop, 15), new(Locale, 16), new(SymbolicLink, 4),
    ];

    private static int s_nextId = 0xC000;

    public static Format GetFormat(string format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        lock (s_lock)
        {
            foreach (Format f in s_formats)
            {
                if (string.Equals(f.Name, format, StringComparison.OrdinalIgnoreCase))
                {
                    return f;
                }
            }

            Format registered = new(format, s_nextId++);
            s_formats.Add(registered);
            return registered;
        }
    }

    public static Format GetFormat(int id)
    {
        int clipId = id & 0xFFFF;
        lock (s_lock)
        {
            foreach (Format f in s_formats)
            {
                if (f.Id == clipId)
                {
                    return f;
                }
            }

            Format unknown = new($"Format{clipId}", clipId);
            s_formats.Add(unknown);
            return unknown;
        }
    }

    /// <summary>Represents a clipboard format type.</summary>
    public class Format
    {
        public Format(string name, int id)
        {
            Name = name;
            Id = id;
        }

        public string Name { get; }

        public int Id { get; }
    }
}
