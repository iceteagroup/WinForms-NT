// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;

namespace GalleryBrowser;

/// <summary>
///  Frame times in the page (?bench): a full repaint of the main form (layout, paint, conversion, putImageData), a
///  small repaint (one tile) and a modal dialog opened and closed, each through the real loop
///  (<see cref="Application.DoEventsAsync"/>, <see cref="Form.ShowDialogAsync()"/>: they work with and without JSPI). Prints WFNT-BENCH lines that tools/browser/run.js collects.
/// </summary>
internal static class Bench
{
    internal static async Task RunAsync(Form form)
    {
        static double Median(List<double> values)
        {
            values.Sort();
            return values[values.Count / 2];
        }

        await Application.DoEventsAsync();
        List<double> full = [];
        for (int i = 0; i < 20; i++)
        {
            long t = Stopwatch.GetTimestamp();
            form.Invalidate(true);
            await Application.DoEventsAsync();
            full.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }

        Control? tile = FindTile(form);
        List<double> small = [];
        for (int i = 0; i < 40 && tile is not null; i++)
        {
            long t = Stopwatch.GetTimestamp();
            tile.Invalidate();
            await Application.DoEventsAsync();
            small.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }

        // A modal dialog through the loop: shown, painted, closed by a timer while ShowDialogAsync is awaited.
        long d = Stopwatch.GetTimestamp();
        using (Form dialog = new() { Text = "Modal", ClientSize = new Size(300, 120), StartPosition = FormStartPosition.CenterParent })
        {
            System.Windows.Forms.Timer close = new() { Interval = 50 };
            close.Tick += (s, e) =>
            {
                close.Stop();
                dialog.DialogResult = DialogResult.OK;
            };
            dialog.Shown += (s, e) => close.Start();
            DialogResult result = await dialog.ShowDialogAsync(form);
            Console.WriteLine($"WFNT-BENCH modal result={result} {Stopwatch.GetElapsedTime(d).TotalMilliseconds:F1} ms (includes a 50 ms timer)");
        }

        Console.WriteLine($"WFNT-BENCH full-repaint {Median(full):F1} ms median ({form.ClientSize.Width}x{form.ClientSize.Height}, min {full.Min():F1})");
        if (small.Count > 0)
        {
            Console.WriteLine($"WFNT-BENCH small-repaint {Median(small):F2} ms median (min {small.Min():F2})");
        }

        Console.WriteLine("WFNT-BENCH-DONE");
    }

    private static Control? FindTile(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is Panel { Tag: string tag } && tag.StartsWith("panel", StringComparison.Ordinal))
            {
                return child;
            }

            if (FindTile(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
