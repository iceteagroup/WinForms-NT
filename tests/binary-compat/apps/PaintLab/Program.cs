using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PaintLab;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.Run(new LabForm());
    }
}

public sealed class LabForm : Form
{
    private readonly TabControl _tabs = new() { Name = "tabs", Dock = DockStyle.Fill };
    private readonly Canvas _shapes = new(Scenes.Shapes) { Name = "shapesCanvas" };
    private readonly Canvas _text = new(Scenes.Text) { Name = "textCanvas" };
    private readonly Canvas _images = new(Scenes.Images) { Name = "imagesCanvas" };
    private readonly ListBox _colors = new() { Name = "colorList", DrawMode = DrawMode.OwnerDrawVariable, Dock = DockStyle.Left, Width = 220, IntegralHeight = false };
    private readonly ComboBox _fonts = new() { Name = "fontCombo", DrawMode = DrawMode.OwnerDrawFixed, DropDownStyle = ComboBoxStyle.DropDownList, ItemHeight = 22, Width = 220, Location = new Point(240, 14) };
    private readonly Label _hit = new() { Name = "hitLabel", AutoSize = true, Location = new Point(240, 52), Text = "Move over the shapes tab" };
    private readonly RoundButton _round = new() { Name = "roundButton", Text = "Round", Bounds = new Rectangle(240, 84, 96, 96) };
    private readonly PrintPreviewControl _preview = new() { Name = "previewControl", Dock = DockStyle.Fill, Zoom = 0.5 };
    private readonly PrintDocument _document = new() { DocumentName = "PaintLab report" };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusLabel = new("Ready") { Name = "statusLabel" };

    public LabForm()
    {
        Name = "LabForm";
        Text = "PaintLab";
        ClientSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;

        _tabs.TabPages.Add(Page("Shapes", _shapes));
        _tabs.TabPages.Add(Page("Text", _text));
        _tabs.TabPages.Add(Page("Images", _images));

        var ownerDraw = new TabPage("Owner draw") { Name = "ownerDrawPage" };
        foreach (KnownColor known in new[] { KnownColor.Crimson, KnownColor.DarkOrange, KnownColor.Gold, KnownColor.SeaGreen, KnownColor.SteelBlue, KnownColor.SlateBlue, KnownColor.Orchid, KnownColor.Sienna, KnownColor.Teal, KnownColor.DimGray })
        {
            _colors.Items.Add(Color.FromKnownColor(known));
        }

        _colors.MeasureItem += (_, e) => e.ItemHeight = e.Index % 3 == 0 ? 34 : 24;
        _colors.DrawItem += DrawColorItem;
        _colors.SelectedIndexChanged += (_, _) =>
        {
            if (_colors.SelectedItem is Color color)
            {
                _round.BackColor = color;
                _statusLabel.Text = $"Selected {color.Name} #{color.R:X2}{color.G:X2}{color.B:X2}";
            }
        };
        foreach (string family in new[] { "Segoe UI", "Arial", "Times New Roman", "Courier New", "Consolas", "Tahoma" })
        {
            _fonts.Items.Add(family);
        }

        _fonts.DrawItem += DrawFontItem;
        _fonts.SelectedIndex = 0;
        _round.Click += (_, _) => _statusLabel.Text = $"Round button clicked {++_clicks} time(s)";
        ownerDraw.Controls.AddRange(new Control[] { _hit, _round, _fonts, _colors });
        _tabs.TabPages.Add(ownerDraw);

        var printing = new TabPage("Print preview") { Name = "printPage" };
        _document.PrintPage += PrintReport;
        _preview.Document = _document;
        printing.Controls.Add(_preview);
        _tabs.TabPages.Add(printing);

        _status.Items.Add(_statusLabel);
        Controls.Add(_tabs);
        Controls.Add(_status);

        _shapes.MouseMove += (_, e) =>
        {
            string? name = Scenes.HitTest(e.Location);
            _statusLabel.Text = name is null ? $"({e.X}, {e.Y})" : $"Over the {name} at ({e.X}, {e.Y})";
        };
        _shapes.MouseClick += (_, e) => Text = $"PaintLab - clicked {Scenes.HitTest(e.Location) ?? "the background"}";
    }

    private int _clicks;

    private static TabPage Page(string title, Control content)
    {
        var page = new TabPage(title) { Name = title.ToLowerInvariant() + "Page" };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    private void DrawColorItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }

        e.DrawBackground();
        var color = (Color)_colors.Items[e.Index];
        Rectangle swatch = new(e.Bounds.X + 4, e.Bounds.Y + 3, 40, e.Bounds.Height - 7);
        using (var brush = new LinearGradientBrush(swatch, ControlPaint.Light(color), ControlPaint.Dark(color), LinearGradientMode.ForwardDiagonal))
        {
            e.Graphics.FillRectangle(brush, swatch);
        }

        e.Graphics.DrawRectangle(Pens.Black, swatch);
        using var text = new SolidBrush(e.ForeColor);
        using var format = new StringFormat { LineAlignment = StringAlignment.Center };
        e.Graphics.DrawString(color.Name, e.Font ?? Font, text, new RectangleF(e.Bounds.X + 52, e.Bounds.Y, e.Bounds.Width - 52, e.Bounds.Height), format);
        e.DrawFocusRectangle();
    }

    private void DrawFontItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
        {
            return;
        }

        e.DrawBackground();
        string family = (string)_fonts.Items[e.Index]!;
        using var font = new Font(family, 10f, e.Index % 2 == 0 ? FontStyle.Regular : FontStyle.Italic);
        TextRenderer.DrawText(e.Graphics, family, font, e.Bounds, e.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        e.DrawFocusRectangle();
    }

    private void PrintReport(object? sender, PrintPageEventArgs e)
    {
        Graphics g = e.Graphics!;
        Rectangle area = e.MarginBounds;
        using var title = new Font("Arial", 20f, FontStyle.Bold);
        using var body = new Font("Times New Roman", 11f);
        g.DrawString("PaintLab report", title, Brushes.DarkSlateBlue, area.Left, area.Top);
        g.DrawLine(Pens.DarkSlateBlue, area.Left, area.Top + 40, area.Right, area.Top + 40);
        g.DrawString("This page is drawn by a PrintPage handler: text, lines, a chart and a scaled copy of the shapes scene.", body, Brushes.Black,
            new RectangleF(area.Left, area.Top + 52, area.Width, 60));

        int[] values = { 42, 77, 58, 93, 35, 66 };
        int barWidth = area.Width / (values.Length * 2);
        for (int i = 0; i < values.Length; i++)
        {
            var bar = new Rectangle(area.Left + 20 + i * barWidth * 2, area.Top + 300 - values[i] * 2, barWidth, values[i] * 2);
            using var brush = new HatchBrush((HatchStyle)(i * 7 % 50), Color.SteelBlue, Color.AliceBlue);
            g.FillRectangle(brush, bar);
            g.DrawRectangle(Pens.Black, bar);
            g.DrawString(values[i].ToString(), body, Brushes.Black, bar.X, bar.Y - 20);
        }

        GraphicsState state = g.Save();
        g.TranslateTransform(area.Left, area.Top + 340);
        g.ScaleTransform(0.75f, 0.75f);
        Scenes.Shapes(g, new Size(760, 420));
        g.Restore(state);
        e.HasMorePages = false;
    }
}

/// <summary>A double-buffered control that paints a scene.</summary>
public sealed class Canvas : Control
{
    private readonly Action<Graphics, Size> _scene;

    public Canvas(Action<Graphics, Size> scene)
    {
        _scene = scene;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _scene(e.Graphics, ClientSize);
    }
}

/// <summary>A button with an elliptical Region, painted by hand.</summary>
public sealed class RoundButton : Button
{
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        using var path = new GraphicsPath();
        path.AddEllipse(ClientRectangle);
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        Graphics g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        Rectangle bounds = Rectangle.Inflate(ClientRectangle, -2, -2);
        using var path = new GraphicsPath();
        path.AddEllipse(bounds);
        using var brush = new PathGradientBrush(path) { CenterColor = Color.White, SurroundColors = new[] { BackColor }, CenterPoint = new PointF(bounds.Width * 0.35f, bounds.Height * 0.3f) };
        g.FillPath(brush, path);
        using var pen = new Pen(ControlPaint.Dark(BackColor), Focused ? 3f : 1.5f);
        g.DrawPath(pen, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

internal static class Scenes
{
    private static readonly List<(string Name, GraphicsPath Path)> s_hitAreas = new();

    public static string? HitTest(Point point)
    {
        for (int i = s_hitAreas.Count - 1; i >= 0; i--)
        {
            if (s_hitAreas[i].Path.IsVisible(point))
            {
                return s_hitAreas[i].Name;
            }
        }

        return null;
    }

    /// <summary>Paths, gradient/hatch/texture brushes, dashed pens with caps, transforms, clipping, alpha.</summary>
    public static void Shapes(Graphics g, Size size)
    {
        s_hitAreas.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new LinearGradientBrush(new Rectangle(Point.Empty, size), Color.WhiteSmoke, Color.LightSteelBlue, 90f))
        {
            g.FillRectangle(background, new Rectangle(Point.Empty, size));
        }

        // A rounded rectangle with a blend of three colors.
        var rounded = RoundedRectangle(new Rectangle(20, 20, 200, 110), 22);
        using (var brush = new LinearGradientBrush(new Rectangle(20, 20, 200, 110), Color.Black, Color.Black, 0f))
        {
            brush.InterpolationColors = new ColorBlend { Colors = new[] { Color.OrangeRed, Color.Gold, Color.MediumSeaGreen }, Positions = new[] { 0f, 0.5f, 1f } };
            g.FillPath(brush, rounded);
        }

        using (var pen = new Pen(Color.DarkSlateGray, 3f) { LineJoin = LineJoin.Round })
        {
            g.DrawPath(pen, rounded);
        }

        s_hitAreas.Add(("rounded rectangle", rounded));

        // A star with a path gradient.
        var star = Star(new PointF(340, 78), 62, 26, 5);
        using (var brush = new PathGradientBrush(star) { CenterColor = Color.White, SurroundColors = new[] { Color.MediumVioletRed } })
        {
            g.FillPath(brush, star);
        }

        g.DrawPath(Pens.Purple, star);
        s_hitAreas.Add(("star", star));

        // A pie and an arc, hatch brushes.
        using (var hatch = new HatchBrush(HatchStyle.DiagonalCross, Color.Navy, Color.LightCyan))
        {
            g.FillPie(hatch, 440, 20, 120, 120, 30, 250);
        }

        using (var pen = new Pen(Color.Navy, 4f) { DashStyle = DashStyle.DashDot, StartCap = LineCap.RoundAnchor, EndCap = LineCap.ArrowAnchor })
        {
            g.DrawArc(pen, 440, 20, 120, 120, 280, 110);
            g.DrawBezier(pen, 590, 30, 640, 150, 690, -30, 740, 120);
        }

        using (var arrow = new Pen(Color.Firebrick, 5f) { CustomEndCap = new AdjustableArrowCap(4f, 5f, true), DashStyle = DashStyle.Dash })
        {
            g.DrawLine(arrow, 590, 140, 740, 140);
        }

        // A texture brush made from a small bitmap, in a rotated ellipse.
        using (var tile = new Bitmap(16, 16))
        {
            using (Graphics t = Graphics.FromImage(tile))
            {
                t.Clear(Color.Khaki);
                t.FillRectangle(Brushes.SaddleBrown, 0, 0, 8, 8);
                t.FillRectangle(Brushes.SaddleBrown, 8, 8, 8, 8);
            }

            using var texture = new TextureBrush(tile, WrapMode.Tile);
            GraphicsState state = g.Save();
            g.TranslateTransform(120, 250);
            g.RotateTransform(-20f);
            g.FillEllipse(texture, -90, -55, 180, 110);
            g.DrawEllipse(Pens.SaddleBrown, -90, -55, 180, 110);
            g.Restore(state);
        }

        // Overlapping translucent circles.
        Color[] colors = { Color.FromArgb(140, Color.Red), Color.FromArgb(140, Color.Lime), Color.FromArgb(140, Color.Blue) };
        for (int i = 0; i < 3; i++)
        {
            using var brush = new SolidBrush(colors[i]);
            double angle = i * 2 * Math.PI / 3 - Math.PI / 2;
            g.FillEllipse(brush, 330 + (float)Math.Cos(angle) * 32 - 50, 255 + (float)Math.Sin(angle) * 32 - 50, 100, 100);
        }

        // Clipping: stripes clipped to a ring (a region made of two paths).
        using (var ring = new GraphicsPath())
        {
            ring.AddEllipse(470, 180, 150, 150);
            using var region = new Region(ring);
            using var hole = new GraphicsPath();
            hole.AddEllipse(510, 220, 70, 70);
            region.Exclude(hole);
            Region? previous = g.Clip;
            g.SetClip(region, CombineMode.Intersect);
            for (int x = 460; x < 640; x += 14)
            {
                using var stripe = new SolidBrush(x / 14 % 2 == 0 ? Color.Teal : Color.PaleTurquoise);
                g.FillRectangle(stripe, x, 170, 14, 170);
            }

            g.Clip = previous!;
            g.DrawEllipse(Pens.DarkSlateGray, 470, 180, 150, 150);
            g.DrawEllipse(Pens.DarkSlateGray, 510, 220, 70, 70);
        }

        // A closed curve and a polygon with a matrix transform.
        using (var matrix = new Matrix())
        {
            matrix.Translate(690, 255);
            matrix.Shear(0.3f, 0f);
            matrix.Scale(1f, 0.8f);
            using var polygon = new GraphicsPath();
            polygon.AddPolygon(new[] { new Point(-50, -50), new Point(50, -50), new Point(70, 40), new Point(0, 70), new Point(-70, 40) });
            polygon.Transform(matrix);
            using var brush = new SolidBrush(Color.FromArgb(200, Color.MediumPurple));
            g.FillPath(brush, polygon);
            g.DrawPath(Pens.Indigo, polygon);
            s_hitAreas.Add(("polygon", (GraphicsPath)polygon.Clone()));
        }

        g.DrawClosedCurve(new Pen(Color.DarkGreen, 2f), new[] { new PointF(40, 350), new PointF(120, 330), new PointF(200, 380), new PointF(140, 410), new PointF(60, 400) }, 0.6f, FillMode.Alternate);
    }

    /// <summary>DrawString with StringFormat, measuring, character ranges, text paths, TextRenderer, rotated text.</summary>
    public static void Text(Graphics g, Size size)
    {
        g.Clear(Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var heading = new Font("Segoe UI", 20f, FontStyle.Bold);
        using var body = new Font("Segoe UI", 10f);
        using var serif = new Font("Times New Roman", 13f, FontStyle.Italic);
        using var mono = new Font("Courier New", 10f);

        g.DrawString("Text rendering", heading, Brushes.DarkSlateBlue, 16, 10);
        SizeF measured = g.MeasureString("Text rendering", heading);
        g.DrawLine(Pens.DarkSlateBlue, 16, 10 + measured.Height, 16 + measured.Width, 10 + measured.Height);

        const string paragraph = "DrawString wraps this paragraph inside its layout rectangle, aligns it and trims what does not fit with an ellipsis. The quick brown fox jumps over the lazy dog, again and again and again.";
        StringAlignment[] alignments = { StringAlignment.Near, StringAlignment.Center, StringAlignment.Far };
        for (int i = 0; i < 3; i++)
        {
            var box = new RectangleF(16 + i * 270, 70, 250, 84);
            g.FillRectangle(Brushes.AliceBlue, box);
            g.DrawRectangle(Pens.SteelBlue, box.X, box.Y, box.Width, box.Height);
            using var format = new StringFormat { Alignment = alignments[i], LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisWord };
            g.DrawString(paragraph, body, Brushes.Black, box, format);
        }

        // Character ranges: the word "ranges" is highlighted where MeasureCharacterRanges says it is.
        const string sentence = "MeasureCharacterRanges finds ranges of text.";
        var layout = new RectangleF(16, 170, 500, 30);
        using (var format = new StringFormat())
        {
            format.SetMeasurableCharacterRanges(new[] { new CharacterRange(sentence.IndexOf("ranges", StringComparison.Ordinal), 6) });
            foreach (Region region in g.MeasureCharacterRanges(sentence, serif, layout, format))
            {
                g.FillRegion(Brushes.Yellow, region);
                region.Dispose();
            }

            g.DrawString(sentence, serif, Brushes.Black, layout, format);
        }

        // Tabs and a monospaced table.
        using (var format = new StringFormat())
        {
            format.SetTabStops(0f, new[] { 120f, 90f });
            g.DrawString("Name\tQty\tPrice\nWidget\t12\t4.50\nGadget\t3\t19.99", mono, Brushes.Black, new RectangleF(16, 210, 400, 60), format);
        }

        // Text as a path: outlined and filled with a gradient.
        using (var path = new GraphicsPath())
        {
            path.AddString("Outline", new FontFamily("Arial"), (int)FontStyle.Bold, 64f, new Point(16, 270), StringFormat.GenericTypographic);
            using var brush = new LinearGradientBrush(path.GetBounds(), Color.Orange, Color.Crimson, LinearGradientMode.Vertical);
            g.FillPath(brush, path);
            using var pen = new Pen(Color.Maroon, 2f);
            g.DrawPath(pen, path);
        }

        // Rotated and vertical text.
        GraphicsState state = g.Save();
        g.TranslateTransform(560, 330);
        for (int angle = 0; angle < 360; angle += 45)
        {
            g.RotateTransform(45f);
            g.DrawString("rotated", body, Brushes.Teal, 18, -8);
        }

        g.Restore(state);
        using (var vertical = new StringFormat(StringFormatFlags.DirectionVertical))
        {
            g.DrawString("Vertical text", body, Brushes.Black, 700, 170, vertical);
        }

        // GDI text (TextRenderer) with flags.
        var gdi = new Rectangle(430, 210, 250, 44);
        g.DrawRectangle(Pens.Gray, gdi);
        TextRenderer.DrawText(g, "TextRenderer: end ellipsis for a string that is too long to fit", body, gdi, Color.Black, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    /// <summary>Bitmaps: generated with LockBits, scaled, rotated, recolored with a ColorMatrix, drawn with transparency.</summary>
    public static void Images(Graphics g, Size size)
    {
        g.Clear(Color.White);
        using Bitmap plasma = Plasma(128, 128);
        using var caption = new Font("Segoe UI", 9f);

        g.DrawImage(plasma, 16, 16);
        g.DrawString("LockBits (32bpp ARGB)", caption, Brushes.Black, 16, 148);

        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(plasma, new Rectangle(170, 16, 192, 128), new Rectangle(32, 32, 48, 32), GraphicsUnit.Pixel);
        g.DrawString("Nearest neighbor, 4x", caption, Brushes.Black, 170, 148);

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(plasma, new Rectangle(380, 16, 192, 128), new Rectangle(32, 32, 48, 32), GraphicsUnit.Pixel);
        g.DrawString("High quality bicubic, 4x", caption, Brushes.Black, 380, 148);

        // Grayscale through a color matrix; 50% opacity through another.
        using (var attributes = new ImageAttributes())
        {
            attributes.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { 0.299f, 0.299f, 0.299f, 0f, 0f },
                new[] { 0.587f, 0.587f, 0.587f, 0f, 0f },
                new[] { 0.114f, 0.114f, 0.114f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f },
            }));
            g.DrawImage(plasma, new Rectangle(16, 190, 128, 128), 0, 0, 128, 128, GraphicsUnit.Pixel, attributes);
            g.DrawString("ColorMatrix: grayscale", caption, Brushes.Black, 16, 322);
        }

        using (var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.LightGray, Color.White))
        {
            g.FillRectangle(checker, 170, 190, 128, 128);
        }

        using (var attributes = new ImageAttributes())
        {
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f });
            g.DrawImage(plasma, new Rectangle(170, 190, 128, 128), 0, 0, 128, 128, GraphicsUnit.Pixel, attributes);
            g.DrawString("ColorMatrix: 50% alpha", caption, Brushes.Black, 170, 322);
        }

        // Rotated and flipped copies.
        using (var flipped = (Bitmap)plasma.Clone())
        {
            flipped.RotateFlip(RotateFlipType.Rotate90FlipX);
            g.DrawImage(flipped, 324, 190, 128, 128);
            g.DrawString("RotateFlip", caption, Brushes.Black, 324, 322);
        }

        GraphicsState state = g.Save();
        g.TranslateTransform(560, 254);
        g.RotateTransform(30f);
        g.DrawImage(plasma, -64, -64, 128, 128);
        g.Restore(state);
        g.DrawString("RotateTransform", caption, Brushes.Black, 500, 340);

        // Pixels read back, and a copy saved to PNG in memory and loaded again.
        Color center = plasma.GetPixel(64, 64);
        using var stream = new MemoryStream();
        plasma.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        using var loaded = Image.FromStream(stream);
        g.DrawImage(loaded, 680, 16, 96, 96);
        g.DrawString($"PNG round trip {loaded.Width}x{loaded.Height}, {stream.Length} bytes\ncenter pixel #{center.R:X2}{center.G:X2}{center.B:X2}, format {loaded.PixelFormat}", caption, Brushes.Black, 600, 118);
    }

    private static Bitmap Plasma(int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            int[] row = new int[width];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    double v = Math.Sin(x / 9.0) + Math.Sin(y / 7.0) + Math.Sin((x + y) / 11.0);
                    int r = (int)(127 + 127 * Math.Sin(v * Math.PI));
                    int gr = (int)(127 + 127 * Math.Sin(v * Math.PI + 2));
                    int b = (int)(127 + 127 * Math.Sin(v * Math.PI + 4));
                    row[x] = unchecked((int)0xFF000000) | (r << 16) | (gr << 8) | b;
                }

                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, width);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static GraphicsPath Star(PointF center, float outer, float inner, int points)
    {
        var vertices = new PointF[points * 2];
        for (int i = 0; i < vertices.Length; i++)
        {
            double angle = i * Math.PI / points - Math.PI / 2;
            float radius = i % 2 == 0 ? outer : inner;
            vertices[i] = new PointF(center.X + (float)Math.Cos(angle) * radius, center.Y + (float)Math.Sin(angle) * radius);
        }

        var path = new GraphicsPath();
        path.AddPolygon(vertices);
        return path;
    }
}
