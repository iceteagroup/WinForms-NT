using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFormsNT.Compat;

/// <summary>
///  The fonts a Windows application takes for granted. On Windows "Segoe UI", "Microsoft Sans Serif", "Tahoma" or
///  "Arial" always exist, so compiled applications name them without a fallback: <c>new FontFamily("Segoe UI")</c>
///  (what the generated ApplicationConfiguration.Initialize does for ApplicationDefaultFont) throws where the family
///  is missing. Where they are missing, they become aliases (System.Drawing.Text.FontRegistry of SDM) of what is
///  there: Selawik, which WinForms-NT bundles with the metrics of Segoe UI, and the metric-compatible families
///  that Linux distributions install (Liberation, Carlito, Caladea, DejaVu).
/// </summary>
internal static class WindowsFonts
{
    public static void Register(bool verbose)
    {
        var families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var installed = new InstalledFontCollection())
        {
            foreach (FontFamily family in installed.Families)
            {
                families.Add(family.Name);
            }
        }

        // Selawik, from the resources of System.Windows.Forms, as a family every System.Drawing call can name.
        if (!families.Contains("Segoe UI"))
        {
            foreach (string file in new[] { "selawk.ttf", "selawkb.ttf" })
            {
                using Stream? stream = typeof(Form).Assembly.GetManifestResourceStream("System.Windows.Forms.Fonts." + file);
                if (stream is null)
                {
                    continue;
                }

                byte[] data = new byte[stream.Length];
                stream.ReadExactly(data);
                foreach (FontFamily family in FontRegistry.AddMemoryFont(data))
                {
                    families.Add(family.Name);
                }
            }
        }

        // Windows family -> the first of these that exists.
        (string Windows, string[] Substitutes)[] aliases =
        [
            ("Segoe UI", ["Selawik"]),
            ("Segoe UI Semibold", ["Selawik Semibold", "Selawik"]),
            ("Segoe UI Light", ["Selawik Light", "Selawik"]),
            ("Segoe UI Semilight", ["Selawik Semilight", "Selawik"]),
            ("Segoe UI Variable", ["Selawik"]),
            ("Segoe UI Variable Text", ["Selawik"]),
            ("Segoe UI Variable Display", ["Selawik"]),
            ("Microsoft Sans Serif", ["Liberation Sans", "Arimo", "DejaVu Sans", "Selawik"]),
            ("MS Sans Serif", ["Liberation Sans", "Arimo", "DejaVu Sans", "Selawik"]),
            ("Tahoma", ["DejaVu Sans", "Liberation Sans", "Selawik"]),
            ("Verdana", ["DejaVu Sans", "Liberation Sans", "Selawik"]),
            ("Arial", ["Liberation Sans", "Arimo", "DejaVu Sans", "Selawik"]),
            ("Helvetica", ["Liberation Sans", "Arimo", "DejaVu Sans"]),
            ("Calibri", ["Carlito", "Liberation Sans", "DejaVu Sans", "Selawik"]),
            ("Cambria", ["Caladea", "Liberation Serif", "DejaVu Serif"]),
            ("Times New Roman", ["Liberation Serif", "Tinos", "DejaVu Serif"]),
            ("Georgia", ["DejaVu Serif", "Liberation Serif"]),
            ("Courier New", ["Liberation Mono", "Cousine", "DejaVu Sans Mono"]),
            ("Consolas", ["DejaVu Sans Mono", "Liberation Mono", "Cousine"]),
            ("Lucida Console", ["DejaVu Sans Mono", "Liberation Mono"]),
            ("Cascadia Mono", ["DejaVu Sans Mono", "Liberation Mono"]),
            ("Cascadia Code", ["DejaVu Sans Mono", "Liberation Mono"]),
        ];

        foreach ((string windows, string[] substitutes) in aliases)
        {
            if (families.Contains(windows))
            {
                continue;
            }

            string? substitute = substitutes.FirstOrDefault(families.Contains);
            if (substitute is null)
            {
                continue;
            }

            try
            {
                FontRegistry.AddAlias(windows, substitute, FontAliasMode.WhenMissing);
                if (verbose)
                {
                    Console.Error.WriteLine($"winforms-nt: font \"{windows}\" -> \"{substitute}\"");
                }
            }
            catch (ArgumentException)
            {
            }
        }
    }
}
