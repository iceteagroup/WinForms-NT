// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;

namespace WinFormsDropProbe;

/// <summary>
/// A form with a drop target (tests/remote/drop.js): prints where the target is on the page ("AT DropTarget x y", CSS
/// pixels of the page) and what each drop holds ("DROP text=... plain=... files=... sizes=..."). It accepts files and
/// text, as a typical DragEnter handler does: by the formats present.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        Application.EnableVisualStyles();
        var form = new Form { Text = "Drop probe", ClientSize = new Size(800, 500) };
        var target = new Label
        {
            Name = "DropTarget",
            Text = "Drop files here",
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Gainsboro,
            Bounds = new Rectangle(200, 60, 240, 120),
            AllowDrop = true,
        };
        // While dragging from the browser the data is pending: the formats are there, the paths and the text come with the drop.
        static DragDropEffects Accept(DragEventArgs e) =>
            e.Data?.GetDataPresent(DataFormats.FileDrop) == true || e.Data?.GetDataPresent(DataFormats.UnicodeText) == true ? DragDropEffects.Copy : DragDropEffects.None;
        target.DragEnter += (_, e) => e.Effect = Accept(e);
        target.DragOver += (_, e) => e.Effect = Accept(e);
        target.DragDrop += (_, e) =>
        {
            string[] files = e.Data?.GetData(DataFormats.FileDrop) as string[] ?? [];
            string text = e.Data?.GetData(DataFormats.UnicodeText) as string ?? "";
            bool plain = text.Length == 0 || e.Data?.GetData(DataFormats.Text) as string == text;
            string sizes = string.Join("|", files.Select(f => File.Exists(f) ? new FileInfo(f).Length : -1));
            Console.WriteLine($"DROP text={text} plain={(plain ? 1 : 0)} files={string.Join("|", files)} sizes={sizes}");
            target.Text = text.Length > 0 ? "Dropped text" : $"Dropped {files.Length} file(s)";
        };
        form.Controls.Add(target);
        form.Shown += (_, _) =>
        {
            Point center = target.PointToScreen(new Point(target.Width / 2, target.Height / 2));
            Console.WriteLine($"AT DropTarget {center.X} {center.Y}");
        };
        Application.Run(form);
    }
}
