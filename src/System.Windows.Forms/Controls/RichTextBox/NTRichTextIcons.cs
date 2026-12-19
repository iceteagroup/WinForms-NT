// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Svg;
using System.Text;

namespace System.Windows.Forms;

/// <summary>
///  The icons of the RichTextBox toolbar: the SVG icons of the Wisej.NET theme (RichTextBox.mixin.theme), drawn as
///  vectors by System.Drawing.Managed in the color of the button's state.
/// </summary>
internal static class NTRichTextIcons
{
    private static readonly Dictionary<string, string> s_paths = new(StringComparer.Ordinal)
    {
        ["undo"] = "<path fill='none' d='M9 14 4 9l5-5'/><path fill='none' d='M4 9h10.5a5.5 5.5 0 0 1 0 11H11'/>",
        ["redo"] = "<path fill='none' d='m15 14 5-5-5-5'/><path fill='none' d='M20 9H9.5a5.5 5.5 0 0 0 0 11H13'/>",
        ["bold"] = "<path fill='none' d='M6 12h9a4 4 0 0 1 0 8H7a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1h7a4 4 0 0 1 0 8'/>",
        ["italic"] = "<path fill='none' d='M19 4h-9'/><path fill='none' d='M14 20H5'/><path fill='none' d='M15 4 9 20'/>",
        ["underline"] = "<path fill='none' d='M6 4v6a6 6 0 0 0 12 0V4'/><path fill='none' d='M4 20h16'/>",
        ["strikethrough"] = "<path fill='none' d='M16 4H9a3 3 0 0 0-2.83 4'/><path fill='none' d='M14 12a4 4 0 0 1 0 8H6'/><path fill='none' d='M4 12h16'/>",
        ["forecolor"] = "<path fill='none' d='M6 16 12 4l6 12'/><path fill='none' d='M8.5 11h7'/><path fill='none' d='M4 20.5h16'/>",
        ["backcolor"] = "<path fill='none' d='m9 11-6 6v3h9l3-3'/><path fill='none' d='m22 12-4.6 4.6a2 2 0 0 1-2.8 0l-5.2-5.2a2 2 0 0 1 0-2.8L14 4'/>",
        ["bulletedlist"] = "<path fill='none' d='M8 6h13'/><path fill='none' d='M8 12h13'/><path fill='none' d='M8 18h13'/><path fill='none' d='M3 6h.01'/><path fill='none' d='M3 12h.01'/><path fill='none' d='M3 18h.01'/>",
        ["numberedlist"] = "<path fill='none' d='M10 6h11'/><path fill='none' d='M10 12h11'/><path fill='none' d='M10 18h11'/><path fill='none' d='M4 6h1v4'/><path fill='none' d='M4 10h2'/><path fill='none' d='M6 18H4c0-1 2-2 2-3s-1-1.5-2-1'/>",
        ["outdent"] = "<path fill='none' d='M21 5H11'/><path fill='none' d='M21 12H11'/><path fill='none' d='M21 19H11'/><path fill='none' d='M7 8l-4 4 4 4'/>",
        ["indent"] = "<path fill='none' d='M21 5H11'/><path fill='none' d='M21 12H11'/><path fill='none' d='M21 19H11'/><path fill='none' d='M3 8l4 4-4 4'/>",
        ["alignleft"] = "<path fill='none' d='M21 6H3'/><path fill='none' d='M15 12H3'/><path fill='none' d='M17 18H3'/>",
        ["aligncenter"] = "<path fill='none' d='M21 6H3'/><path fill='none' d='M17 12H7'/><path fill='none' d='M19 18H5'/>",
        ["alignright"] = "<path fill='none' d='M21 6H3'/><path fill='none' d='M21 12H9'/><path fill='none' d='M21 18H7'/>",
        ["justify"] = "<path fill='none' d='M3 6h18'/><path fill='none' d='M3 12h18'/><path fill='none' d='M3 18h18'/>",
        ["link"] = "<path fill='none' d='M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71'/><path fill='none' d='M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71'/>",
        ["unlink"] = "<path fill='none' d='m18.84 12.25 1.72-1.71a5 5 0 0 0-7.07-7.07l-1.72 1.71'/><path fill='none' d='m5.17 11.75-1.71 1.71a5 5 0 0 0 7.07 7.07l1.71-1.71'/><path fill='none' d='M8 2v3'/><path fill='none' d='M2 8h3'/><path fill='none' d='M16 19v3'/><path fill='none' d='M19 16h3'/>",
        ["clearformatting"] = "<path fill='none' d='M4 7V4h16v3'/><path fill='none' d='M5 20h6'/><path fill='none' d='M13 4 8 20'/><path fill='none' d='m15 15 5 5'/><path fill='none' d='m20 15-5 5'/>",
        ["superscript"] = "<path fill='none' d='m4 19 8-8'/><path fill='none' d='m12 19-8-8'/><path fill='none' d='M20 12h-4c0-1.5.44-2 1.5-2.5S20 8.33 20 7c0-.47-.17-.93-.48-1.29a2.11 2.11 0 0 0-2.62-.44c-.42.24-.74.62-.9 1.07'/>",
        ["subscript"] = "<path fill='none' d='m4 5 8 8'/><path fill='none' d='m12 5-8 8'/><path fill='none' d='M20 19h-4c0-1.5.44-2 1.5-2.5S20 15.33 20 14c0-.47-.17-.93-.48-1.29a2.11 2.11 0 0 0-2.62-.44c-.42.24-.74.62-.9 1.07'/>",
        ["table"] = "<rect fill='none' width='18' height='18' x='3' y='3' rx='2'/><path fill='none' d='M3 9h18'/><path fill='none' d='M3 15h18'/><path fill='none' d='M9 3v18'/><path fill='none' d='M15 3v18'/>",
        ["picture"] = "<rect fill='none' width='18' height='18' x='3' y='3' rx='2'/><circle fill='none' cx='9' cy='9' r='2'/><path fill='none' d='m21 15-3.09-3.09a2 2 0 0 0-2.82 0L6 21'/>",
    };

    private static readonly Dictionary<(string, int), Image> s_cache = [];

    internal static bool Contains(string name) => s_paths.ContainsKey(name);

    /// <summary>The icon <paramref name="name"/> stroked in <paramref name="color"/> (24 by 24 units).</summary>
    internal static Image? Get(string name, Color color)
    {
        if (!s_paths.TryGetValue(name, out string? paths))
        {
            return null;
        }

        int argb = color.ToArgb();
        lock (s_cache)
        {
            if (!s_cache.TryGetValue((name, argb), out Image? image))
            {
                string stroke = "#" + (argb & 0xFFFFFF).ToString("x6", Globalization.CultureInfo.InvariantCulture);
                string opacity = (color.A / 255f).ToString("0.###", Globalization.CultureInfo.InvariantCulture);
                string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24' stroke='" + stroke
                    + "' stroke-opacity='" + opacity + "' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'>" + paths + "</svg>";
                image = new SvgImage(new MemoryStream(Encoding.UTF8.GetBytes(svg)));
                s_cache[(name, argb)] = image;
            }

            return image;
        }
    }
}
