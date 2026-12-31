// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms.Platform.Browser;

namespace GalleryBrowser;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        long start = Stopwatch.GetTimestamp();
        // No system fonts in a page: DejaVu Sans for symbols and other scripts (Selawik and Liberation Sans are built in).
        await BrowserApplication.LoadFontsAsync("fonts/DejaVuSans.ttf", "fonts/DejaVuSans-Bold.ttf");
        Console.WriteLine($"WFNT-START blocking={BrowserPlatform.BlockingMode} simd={System.Runtime.Intrinsics.Vector128.IsHardwareAccelerated}");
        // Only asynchronous calls (RunAsync, ShowDialogAsync, MessageBox.ShowAsync): the Gallery runs in every browser,
        // with or without JavaScript Promise Integration (docs/WASM.md, "Two modes").
        // The main form is the page (BrowserMainFormMode.Page, the default): it fills the viewport without caption and
        // borders whatever its FormBorderStyle and WindowState, and closing it by code closes the tab. ?window: the
        // page is a desktop and the main form a window on it (docs/WASM.md, "The main form is the page").
        if (args.Contains("--window"))
        {
            BrowserApplication.MainFormMode = BrowserMainFormMode.Window;
        }

        // ?exiturl=page: where the page goes when the application has ended and the tab could not be closed.
        BrowserApplication.ExitUrl = Option(args, "--exiturl");
        if (Option(args, "--exitmessage") is { } exitMessage)
        {
            BrowserApplication.ExitMessage = exitMessage;
        }

        BrowserApplication.Exited += (s, e) => Console.WriteLine("WFNT-EXITED");
        BrowserApplication.RunAsync(async () =>
        {
            if (Option(args, "--theme") is { } theme)
            {
                Application.SetTheme(theme);
            }

            if (args.Contains("--dark"))
            {
                Application.SetColorMode(SystemColorMode.Dark);
            }

            // ?scrolltest: nested scrollable controls and dialogs (ScrollTest.cs, scenarios/gallery-scroll.js).
            // ?a11ytest: ordinary controls for assistive technologies (AccessibilityTest.cs, scenarios/gallery-accessibility.js).
            Form form = args.Contains("--scrolltest") ? new ScrollTestForm(args)
                : args.Contains("--a11ytest") ? new AccessibilityTestForm()
                : new Gallery.MainForm();
            if (args.Contains("--icon"))
            {
                // ?icon: an icon of its own, which becomes the icon of the tab in page mode.
                using Bitmap bitmap = new(32, 32);
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.FromArgb(0, 120, 215));
                    g.FillEllipse(Brushes.White, 8, 8, 16, 16);
                }

                // An .ico with the PNG as its one image (icon handles only exist on Windows).
                using MemoryStream png = new();
                bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                byte[] data = png.ToArray();
                MemoryStream ico = new();
                using (BinaryWriter writer = new(ico, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    writer.Write((short)0);
                    writer.Write((short)1);
                    writer.Write((short)1);
                    writer.Write((byte)32);
                    writer.Write((byte)32);
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((short)1);
                    writer.Write((short)32);
                    writer.Write(data.Length);
                    writer.Write(22);
                    writer.Write(data);
                }

                ico.Position = 0;
                form.Icon = new Icon(ico);
            }

            // What the page mode scenario checks (tools/browser/scenarios/gallery-page.js): the form's own properties
            // and its bounds, at startup and when the page is resized.
            void PrintPage() => Console.WriteLine($"WFNT-PAGE mode={BrowserApplication.MainFormMode} bounds={form.Left},{form.Top},{form.Width}x{form.Height} client={form.ClientSize.Width}x{form.ClientSize.Height} state={form.WindowState} visible={form.Visible} border={form.FormBorderStyle} controlBox={form.ControlBox} text={form.Text}");
            form.Resize += (s, e) => PrintPage();

            // ?guard: FormClosing cancels a close by the user (the tab being closed: the browser asks); F6 closes the
            // form by code, F7 calls Application.Exit, F11 tries to restore, minimize, hide, move and resize the form
            // (ignored in page mode; in window mode the form is hidden and comes back after a second).
            bool closingByCode = false;
            form.FormClosing += (s, e) =>
            {
                if (args.Contains("--guard") && !closingByCode && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                }

                Console.WriteLine($"WFNT-CLOSING {e.CloseReason} cancel={e.Cancel}");
            };
            form.FormClosed += (s, e) => Console.WriteLine($"WFNT-CLOSED {e.CloseReason}");

            // Files dropped from the desktop (HTML5 drag and drop) and the browser's file chooser (F9: OpenFileDialog,
            // F10: SaveFileDialog): the smoke test checks the paths and sizes printed here.
            form.AllowDrop = true;
            form.DragEnter += (s, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
            form.DragDrop += (s, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                {
                    foreach (string file in files)
                    {
                        Console.WriteLine($"WFNT-DROP {file} {new FileInfo(file).Length} bytes");
                    }
                }
            };
            form.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.F6)
                {
                    closingByCode = true;
                    form.Close();
                }
                else if (e.KeyCode == Keys.F7)
                {
                    closingByCode = true;
                    Application.Exit();
                }
                else if (e.KeyCode == Keys.F11)
                {
                    form.WindowState = FormWindowState.Normal;
                    form.WindowState = FormWindowState.Minimized;
                    form.Hide();
                    form.Visible = false;
                    form.Bounds = new Rectangle(40, 40, 500, 300);
                    form.Text = "Gallery (page)";
                    await Application.DoEventsAsync();
                    PrintPage();
                    if (!form.Visible)
                    {
                        await Task.Delay(1000);
                        form.WindowState = FormWindowState.Normal;
                        form.Show();
                        PrintPage();
                    }
                }
                else if (e.KeyCode == Keys.F9)
                {
                    using OpenFileDialog open = new() { Multiselect = true };
                    DialogResult result = await open.ShowDialogAsync(form);
                    Console.WriteLine($"WFNT-OPEN {result} {string.Join(";", open.FileNames.Select(f => $"{f} {new FileInfo(f).Length}"))}");
                }
                else if (e.KeyCode == Keys.F10)
                {
                    using SaveFileDialog save = new() { FileName = "hello.txt" };
                    if (await save.ShowDialogAsync(form) == DialogResult.OK)
                    {
                        File.WriteAllText(save.FileName, "Saved from WinForms-NT in the browser.");
                        Console.WriteLine($"WFNT-SAVE {save.FileName}");
                    }
                }
            };

            form.Shown += (s, e) => form.BeginInvoke(() =>
            {
                PrintPage();
                Console.WriteLine($"WFNT-READY {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms after Main");
                if (args.Contains("--bench"))
                {
                    _ = Bench.RunAsync(form);
                }
            });
            await Application.RunAsync(form);
        });
    }

    internal static string? Option(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
