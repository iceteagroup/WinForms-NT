// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform;

namespace X11Interop;

/// <summary>
///  The WinForms-NT side of tests/X11Interop/run.sh. Every mode prints lines that the script checks:
///  <c>clip-set</c> publishes text, HTML, RTF, an image and a file list and waits; <c>clip-get</c> prints what the
///  clipboard holds; <c>drop</c> shows a drop target at (0, 0) and prints the drag events; <c>drag</c> starts a drag
///  with text, HTML and a file when the mouse is pressed and moved in its window and prints the effect; <c>primary</c>
///  shows text boxes for the PRIMARY selection (middle-click paste) and prints their texts.
/// </summary>
internal static class Program
{
    private static Point s_location;
    private static DataObject? s_dragData;

    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        string mode = args.Length > 0 ? args[0] : "drop";
        int seconds = args.Length > 1 && int.TryParse(args[1], out int s) ? s : 20;
        s_location = new Point(args.Length > 2 && int.TryParse(args[2], out int x) ? x : 10, args.Length > 3 && int.TryParse(args[3], out int y) ? y : 20);
        Console.WriteLine($"PLATFORM {Application.Platform.Name}");
        return mode switch
        {
            "clip-set" => ClipSet(seconds),
            "clip-get" => ClipGet(),
            "drag" => Drag(seconds),
            "tray" => Tray(seconds),
            "frames" => Frames(),
            "primary" => Primary(seconds),
            _ => Drop(seconds),
        };
    }

    private static Form CreateForm(string title, int seconds)
    {
        Form form = new()
        {
            Text = title,
            StartPosition = FormStartPosition.Manual,
            Location = s_location,
            ClientSize = new Size(400, 300),
        };
        System.Windows.Forms.Timer timeout = new() { Interval = seconds * 1000 };
        timeout.Tick += (_, _) =>
        {
            Console.WriteLine("TIMEOUT");
            form.Close();
        };
        form.Shown += (_, _) =>
        {
            timeout.Start();
            Console.WriteLine($"WINDOW {form.GetNativeWindowHandle()} {form.Bounds}");
        };
        return form;
    }

    // Text boxes for the PRIMARY selection: prints the screen points of character indexes and every text change.
    private static int Primary(int seconds)
    {
        Form form = CreateForm("primary", seconds);
        TextBox box = new() { Location = new Point(20, 20), Width = 300, Text = "alpha gamma" };
        TextBox readOnly = new() { Location = new Point(20, 60), Width = 300, Text = "read only", ReadOnly = true };
        RichTextBox rich = new() { Location = new Point(20, 100), Size = new Size(300, 60), Text = "rich text" };
        ComboBox combo = new() { Location = new Point(20, 180), Width = 300, Text = "combo" };
        form.Controls.AddRange([box, readOnly, rich, combo]);
        box.TextChanged += (_, _) => Console.WriteLine($"TEXT box [{box.Text}]");
        readOnly.TextChanged += (_, _) => Console.WriteLine($"TEXT readonly [{readOnly.Text}]");
        rich.TextChanged += (_, _) => Console.WriteLine($"TEXT rich [{rich.Text}]");
        combo.TextChanged += (_, _) => Console.WriteLine($"TEXT combo [{combo.Text}]");
        form.Shown += (_, _) =>
        {
            Point At(TextBoxBase b, int index)
            {
                Point p = b.GetPositionFromCharIndex(index);
                return b.PointToScreen(new Point(p.X + 1, p.Y + 5));
            }

            Point combo0 = combo.PointToScreen(new Point(4, combo.Height / 2));
            Console.WriteLine($"POINT box6 {At(box, 6).X} {At(box, 6).Y}");
            Console.WriteLine($"POINT box1 {At(box, 1).X} {At(box, 1).Y}");
            Console.WriteLine($"POINT readonly2 {At(readOnly, 2).X} {At(readOnly, 2).Y}");
            Console.WriteLine($"POINT rich0 {At(rich, 0).X} {At(rich, 0).Y}");
            Console.WriteLine($"POINT combo0 {combo0.X} {combo0.Y}");
            Console.Out.Flush();
        };
        form.FormClosed += (_, _) => Console.WriteLine($"FINAL [{box.Text}] [{readOnly.Text}] [{rich.Text}] [{combo.Text}]");
        Application.Run(form);
        return 0;
    }

    private static byte[] SamplePng()
    {
        using Bitmap bitmap = new(3, 2);
        bitmap.SetPixel(0, 0, Color.Red);
        bitmap.SetPixel(2, 1, Color.Blue);
        using MemoryStream stream = new();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static int ClipSet(int seconds)
    {
        Form form = CreateForm("clip-set", seconds);
        form.Shown += (_, _) =>
        {
            DataObject data = new();
            data.SetData(DataFormats.UnicodeText, "Hello clipboard é");
            data.SetData(DataFormats.Html, "Version:0.9\r\nStartHTML:-1\r\nEndHTML:-1\r\n<b>bold é</b>");
            data.SetData(DataFormats.Rtf, @"{\rtf1\ansi bold}");
            data.SetData(DataFormats.FileDrop, new[] { "/tmp/a file.txt", "/tmp/b.txt" });
            using (MemoryStream png = new(SamplePng()))
            {
                data.SetData(DataFormats.Bitmap, new Bitmap(png));
            }

            Clipboard.SetDataObject(data);
            Console.WriteLine("READY");
        };

        // Print whether the clipboard is still ours when another application took it.
        System.Windows.Forms.Timer poll = new() { Interval = 200 };
        bool? last = null;
        poll.Tick += (_, _) =>
        {
            bool? owned = Application.Platform.Clipboard.IsOwnedByApplication;
            if (owned != last)
            {
                last = owned;
                Console.WriteLine($"OWNED {owned}");
            }
        };
        form.Shown += (_, _) => poll.Start();
        Application.Run(form);
        return 0;
    }

    /// <summary>
    ///  Runs a one-second transition and prints the frames it got (one per refresh), the frame clock of the platform
    ///  and, for a display link clock (Present on X11), the vertical blanks it delivered.
    /// </summary>
    private static int Frames()
    {
        System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = false;
        Form form = CreateForm("Frames", 10);
        Panel panel = new() { Bounds = new Rectangle(20, 20, 100, 100), BackColor = Color.SteelBlue };
        form.Controls.Add(panel);
        int frames = 0;
        double value = 0;
        form.Shown += (_, _) =>
        {
            System.Windows.Forms.Animation.AnimationHandle handle = panel.AnimateTo(
                () => value,
                v =>
                {
                    value = v;
                    frames++;
                },
                1.0,
                TimeSpan.FromSeconds(1),
                (a, b, t) => a + ((b - a) * t),
                System.Windows.Forms.Animation.Easing.Linear);
            handle.Completed += (_, _) =>
            {
                IPlatformFrameClock? clock = Application.Platform.FrameClock;
                Console.WriteLine($"CLOCK {clock?.GetType().Name ?? "timer"}");
                if (clock is DisplayLinkFrameClock link)
                {
                    Console.WriteLine($"VBLANKS {link.VerticalBlankCount} disabled={link.IsDisabled} rate={link.Fallback.RefreshRate:0.##}");
                }
                else if (clock is PacedFrameClock paced)
                {
                    Console.WriteLine($"PACED rate={paced.RefreshRate:0.##}");
                }

                Console.WriteLine($"FRAMES {frames}");
                Console.WriteLine(frames is >= 20 and <= 260 ? "FRAMES ok" : "FRAMES wrong");
                form.Close();
            };
        };
        Application.Run(form);
        return 0;
    }

    private static int Tray(int seconds)
    {
        Form form = CreateForm("tray", seconds);
        ContextMenuStrip menu = new();
        menu.Items.Add("&Open", null, (_, _) => Console.WriteLine("MENU Open"));
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem check = new("Check") { CheckOnClick = true };
        check.Click += (_, _) => Console.WriteLine($"MENU Check {check.Checked}");
        menu.Items.Add(check);
        ToolStripMenuItem sub = new("More");
        sub.DropDownItems.Add("Child", null, (_, _) => Console.WriteLine("MENU Child"));
        menu.Items.Add(sub);
        NotifyIcon icon = new() { Icon = SystemIcons.Information, Text = "Tray tooltip", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, e) => Console.WriteLine($"CLICK {e.Button}");
        form.FormClosed += (_, _) => icon.Dispose();
        form.Shown += (_, _) => Console.WriteLine("READY");
        Application.Run(form);
        return 0;
    }

    private static int ClipGet()
    {
        Form form = CreateForm("clip-get", 10);
        form.Shown += (_, _) =>
        {
            IDataObject? data = Clipboard.GetDataObject();
            Console.WriteLine($"FORMATS {string.Join(",", data?.GetFormats() ?? [])}");
            Console.WriteLine($"TEXT {data?.GetData(DataFormats.UnicodeText) as string}");
            string? html = data?.GetData(DataFormats.Html) as string;
            Console.WriteLine($"HTMLHEADER {html?.StartsWith("Version:", StringComparison.Ordinal)}");
            Console.WriteLine($"HTML {Fragment(html)}");
            Console.WriteLine($"RTF {data?.GetData(DataFormats.Rtf) as string}");
            Console.WriteLine($"FILES {string.Join("|", data?.GetData(DataFormats.FileDrop) as string[] ?? [])}");
            Image? image = Clipboard.GetImage();
            Console.WriteLine($"IMAGE {image?.Width}x{image?.Height}");
            form.Close();
        };
        Application.Run(form);
        return 0;
    }

    private static string? Fragment(string? html)
    {
        if (html is null)
        {
            return null;
        }

        int start = html.IndexOf("<!--StartFragment-->", StringComparison.Ordinal);
        int end = html.IndexOf("<!--EndFragment-->", StringComparison.Ordinal);
        return start >= 0 && end > start ? html[(start + 20)..end] : html;
    }

    private static string Describe(IDataObject data)
    {
        string text = (data.GetData(DataFormats.UnicodeText) as string ?? string.Empty).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        string files = string.Join("|", data.GetData(DataFormats.FileDrop) as string[] ?? []);
        string html = Fragment(data.GetData(DataFormats.Html) as string) ?? string.Empty;
        string image = data.GetData(DataFormats.Bitmap) is Image bitmap ? $"{bitmap.Width}x{bitmap.Height}" : string.Empty;
        return $"text=[{text}] files=[{files}] html=[{html}] image=[{image}]";
    }

    private static int Drop(int seconds)
    {
        Form form = CreateForm("drop", seconds);
        Panel accept = new() { Bounds = new Rectangle(0, 0, 200, 300), AllowDrop = true, BackColor = Color.LightGreen };
        Panel refuse = new() { Bounds = new Rectangle(200, 0, 200, 300), AllowDrop = true, BackColor = Color.LightPink };
        form.Controls.Add(accept);
        form.Controls.Add(refuse);
        int overs = 0;
        accept.DragEnter += (_, e) =>
        {
            e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : e.AllowedEffect;
            Console.WriteLine($"ENTER accept allowed={e.AllowedEffect} {Describe(e.Data!)}");
        };
        accept.DragOver += (_, e) =>
        {
            e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : e.AllowedEffect;
            if (overs++ == 0)
            {
                Console.WriteLine($"OVER accept at {accept.PointToClient(new Point(e.X, e.Y))}");
            }
        };
        accept.DragLeave += (_, _) => Console.WriteLine("LEAVE accept");
        accept.DragDrop += (_, e) =>
        {
            Console.WriteLine($"DROP accept effect={e.Effect} {Describe(e.Data!)}");
            form.BeginInvoke(form.Close);
        };
        refuse.DragEnter += (_, e) =>
        {
            e.Effect = DragDropEffects.None;
            Console.WriteLine("ENTER refuse");
        };
        refuse.DragLeave += (_, _) => Console.WriteLine("LEAVE refuse");
        refuse.DragDrop += (_, _) => Console.WriteLine("DROP refuse");
        Application.Run(form);
        return 0;
    }

    private static int Drag(int seconds)
    {
        Form form = CreateForm("drag", seconds);
        Panel source = new() { Bounds = new Rectangle(0, 0, 200, 300), BackColor = Color.LightBlue };
        Panel self = new() { Bounds = new Rectangle(200, 0, 200, 300), BackColor = Color.LightGreen, AllowDrop = true };
        form.Controls.Add(source);
        form.Controls.Add(self);
        self.DragEnter += (_, e) => e.Effect = DragDropEffects.Move;
        self.DragOver += (_, e) => e.Effect = DragDropEffects.Move;
        self.DragDrop += (_, e) => Console.WriteLine($"SELFDROP effect={e.Effect} same={ReferenceEquals(e.Data, s_dragData)} {Describe(e.Data!)}");
        bool started = false;
        source.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || started)
            {
                return;
            }

            started = true;
            DataObject data = new();
            s_dragData = data;
            data.SetData(DataFormats.UnicodeText, "dragged text é");
            data.SetData(DataFormats.Html, "<i>dragged html</i>");
            data.SetData(DataFormats.FileDrop, new[] { "/tmp/dragged file.txt" });
            Console.WriteLine("DRAGSTART");
            source.GiveFeedback += (_, f) => Console.WriteLine($"FEEDBACK {f.Effect}");
            DragDropEffects effect = source.DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
            Console.WriteLine($"RESULT {effect}");
            form.BeginInvoke(form.Close);
        };
        Application.Run(form);
        return 0;
    }
}
