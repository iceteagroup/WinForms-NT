// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;

// Usage: FontProbe [family-filter]
string? filter = args.Length > 0 ? args[0] : null;
using InstalledFontCollection installed = new();
FontFamily[] families = installed.Families;
Console.WriteLine($"{families.Length} families");
using Bitmap bitmap = new(400, 60);
using Graphics g = Graphics.FromImage(bitmap);
int failures = 0;
foreach (FontFamily family in families)
{
    if (filter is not null && !family.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
    {
        continue;
    }

    foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
    {
        // Printed and flushed before touching the font: the last line names the culprit of a crash.
        Console.Out.Write($"{family.Name} [{style}] ... ");
        Console.Out.Flush();
        try
        {
            bool available = family.IsStyleAvailable(style);
            using Font font = new(family, 10f, available ? style : FontStyle.Regular);
            SizeF size = g.MeasureString("AaBbYy 123", font);
            g.Clear(Color.White);
            g.DrawString("AaBbYy 123", font, Brushes.Black, 2, 2);
            Console.WriteLine($"ok ({(available ? "" : "simulated, ")}{size.Width:0}x{size.Height:0})");
        }
        catch (Exception e)
        {
            failures++;
            Console.WriteLine($"FAILED: {e.GetType().Name}: {e.Message}");
        }
    }
}

Console.WriteLine(failures == 0 ? "all fonts loaded" : $"{failures} failures");
return failures == 0 ? 0 : 1;
