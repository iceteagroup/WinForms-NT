// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Printing: the print cycle and page units of System.Drawing.Managed, the PDF and image virtual printers of
///  <see cref="NTPrintingBackend"/>, and the Windows Forms printing types (PrintPreviewControl,
///  PrintPreviewDialog, PrintDialog, PageSetupDialog, PrintControllerWithStatusDialog).
/// </summary>
public partial class PrintingTests : HeadlessTest, IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wfnt-printing-" + Guid.NewGuid().ToString("N"));

    public PrintingTests()
    {
        Directory.CreateDirectory(_folder);

        // Only the virtual printers: the results must not depend on the printers of the machine.
        PrintingBackend.Register(NTPrintingBackend.VirtualOnly());
        NTPrintingBackend.OutputFileRequested = request => Path.Combine(_folder, Path.GetFileName(request.DefaultFileName));
    }

    public new void Dispose()
    {
        NTPrinting.Initialize();
        NTPrintingBackend.OutputFileRequested = NTPrinting.RequestOutputFile;
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }

        base.Dispose();
    }

    private static readonly PaperSize s_letter = new("Letter", 850, 1100) { RawKind = (int)PaperKind.Letter };

    /// <summary>A document of <paramref name="pages"/> Letter pages: a frame on the margins and the page number.</summary>
    private static PrintDocument CreateDocument(int pages, List<string>? log = null)
    {
        PrintDocument document = new() { DocumentName = "Test document" };
        document.DefaultPageSettings.PaperSize = s_letter;
        int page = 0;
        document.BeginPrint += (s, e) =>
        {
            page = 0;
            log?.Add($"BeginPrint {e.PrintAction}");
        };
        document.QueryPageSettings += (s, e) => log?.Add("QueryPageSettings");
        document.PrintPage += (s, e) =>
        {
            page++;
            log?.Add($"PrintPage {page}");
            Graphics g = e.Graphics!;
            using Pen pen = new(Color.Black, 2);
            g.DrawRectangle(pen, e.MarginBounds);
            using Font font = new("Arial", 24);
            g.DrawString($"Page {page}", font, Brushes.Black, e.MarginBounds.Left + 10, e.MarginBounds.Top + 10);
            g.FillRectangle(Brushes.Red, e.MarginBounds.Left + 100, e.MarginBounds.Top + 100, 100, 100);
            e.HasMorePages = page < pages;
        };
        document.EndPrint += (s, e) => log?.Add($"EndPrint {e.PrintAction} cancel={e.Cancel}");
        return document;
    }

    /// <summary>
    ///  A preview page drawn at 100 dpi (one pixel per hundredth of an inch): System.Drawing.Managed records the
    ///  preview pages at the resolution of the printer.
    /// </summary>
    private static Bitmap PageImage(PreviewPageInfo page)
    {
        Bitmap bitmap = new(page.PhysicalSize.Width, page.PhysicalSize.Height);
        bitmap.SetResolution(100, 100);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        g.DrawImage(page.Image, 0, 0, bitmap.Width, bitmap.Height);
        return bitmap;
    }

    private static PreviewPageInfo[] Preview(PrintDocument document)
    {
        PreviewPrintController controller = new();
        document.PrintController = controller;
        document.Print();
        return controller.GetPreviewPageInfo();
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The print cycle
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Print_RaisesTheEventCycle_OnePrintPagePerPage()
    {
        List<string> log = [];
        using PrintDocument document = CreateDocument(3, log);
        PreviewPageInfo[] pages = Preview(document);

        Assert.Equal(
            [
                "BeginPrint PrintToPreview",
                "QueryPageSettings", "PrintPage 1",
                "QueryPageSettings", "PrintPage 2",
                "QueryPageSettings", "PrintPage 3",
                "EndPrint PrintToPreview cancel=False",
            ],
            log);
        Assert.Equal(3, pages.Length);
        Assert.All(pages, p => Assert.Equal(new Size(850, 1100), p.PhysicalSize));
    }

    [Fact]
    public void Print_CancelInBeginPrint_PrintsNothing()
    {
        List<string> log = [];
        using PrintDocument document = CreateDocument(3, log);
        document.BeginPrint += (s, e) => e.Cancel = true;
        Assert.Empty(Preview(document));
        Assert.Equal(["BeginPrint PrintToPreview", "EndPrint PrintToPreview cancel=True"], log);
    }

    [Fact]
    public void Print_CancelInPrintPage_StopsAndReportsCancel()
    {
        List<string> log = [];
        using PrintDocument document = CreateDocument(5, log);
        int pages = 0;
        document.PrintPage += (s, e) => e.Cancel = ++pages == 2;
        Assert.Equal(2, Preview(document).Length);
        Assert.Equal("EndPrint PrintToPreview cancel=False", log[^1]); // EndPrint is raised before the cancel is reported
    }

    [Fact]
    public void QueryPageSettings_ChangesThePage()
    {
        using PrintDocument document = CreateDocument(3);
        int query = 0;
        List<(Rectangle Page, Rectangle Margins)> bounds = [];
        document.QueryPageSettings += (s, e) =>
        {
            query++;
            e.PageSettings.Landscape = query == 2;
            e.PageSettings.Margins = query == 3 ? new Margins(50, 50, 50, 50) : new Margins(100, 100, 100, 100);
        };
        document.PrintPage += (s, e) => bounds.Add((e.PageBounds, e.MarginBounds));

        PreviewPageInfo[] pages = Preview(document);
        Assert.Equal([new Size(850, 1100), new Size(1100, 850), new Size(850, 1100)], pages.Select(p => p.PhysicalSize));
        Assert.Equal(new Rectangle(0, 0, 850, 1100), bounds[0].Page);
        Assert.Equal(new Rectangle(100, 100, 650, 900), bounds[0].Margins);
        Assert.Equal(new Rectangle(0, 0, 1100, 850), bounds[1].Page);
        Assert.Equal(new Rectangle(100, 100, 900, 650), bounds[1].Margins);
        Assert.Equal(new Rectangle(50, 50, 750, 1000), bounds[2].Margins);

        // The preview image of the landscape page is landscape.
        Assert.True(pages[1].Image.Width > pages[1].Image.Height);

        // The document's settings are not changed by QueryPageSettings (it gets a copy).
        Assert.False(document.DefaultPageSettings.Landscape);
    }

    [Fact]
    public void Graphics_UsesHundredthsOfAnInch()
    {
        using PrintDocument document = new();
        document.DefaultPageSettings.PaperSize = s_letter;
        GraphicsUnit unit = GraphicsUnit.Pixel;
        RectangleF clip = default;
        SizeF text = default;
        document.PrintPage += (s, e) =>
        {
            Graphics g = e.Graphics!;
            unit = g.PageUnit;
            clip = g.VisibleClipBounds;
            using Font font = new("Arial", 72);
            text = g.MeasureString("X", font);

            // One inch square at (1 in, 2 in), and a 0.5 inch square with the Inch unit at (3 in, 2 in).
            g.FillRectangle(Brushes.Black, 100, 200, 100, 100);
            g.PageUnit = GraphicsUnit.Inch;
            g.FillRectangle(Brushes.Blue, 3f, 2f, 0.5f, 0.5f);
        };

        PreviewPageInfo[] pages = Preview(document);
        Assert.Equal(GraphicsUnit.Display, unit);
        Assert.Equal(new RectangleF(0, 0, 850, 1100), clip);

        // A 72 pt font is one inch high: its line spacing is a bit more than 100 hundredths.
        Assert.InRange(text.Height, 100, 130);

        using Bitmap image = PageImage(pages[0]);
        Assert.Equal(Color.Black.ToArgb(), image.GetPixel(150, 250).ToArgb());
        Assert.Equal(Color.White.ToArgb(), image.GetPixel(205, 250).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), image.GetPixel(325, 225).ToArgb());
        Assert.Equal(Color.White.ToArgb(), image.GetPixel(355, 225).ToArgb());
    }

    [Fact]
    public void OriginAtMargins_MovesTheOrigin()
    {
        using PrintDocument document = new() { OriginAtMargins = true };
        document.DefaultPageSettings.PaperSize = s_letter;
        document.DefaultPageSettings.Margins = new Margins(200, 100, 300, 100);
        document.PrintPage += (s, e) => e.Graphics!.FillRectangle(Brushes.Black, 0, 0, 10, 10);
        using Bitmap image = PageImage(Preview(document)[0]);
        Assert.Equal(Color.Black.ToArgb(), image.GetPixel(205, 305).ToArgb());
        Assert.Equal(Color.White.ToArgb(), image.GetPixel(5, 5).ToArgb());
    }

    [Fact]
    public void PageSettings_Defaults()
    {
        PrinterSettings settings = new() { PrinterName = NTPrintingBackend.PdfPrinterName };
        PageSettings page = new(settings) { PaperSize = s_letter };
        Assert.Equal(new Rectangle(0, 0, 850, 1100), page.Bounds);
        Assert.Equal(new Margins(100, 100, 100, 100), page.Margins);
        Assert.Equal(new RectangleF(0, 0, 850, 1100), page.PrintableArea);
        Assert.Equal(0f, page.HardMarginX);
        page.Landscape = true;
        Assert.Equal(new Rectangle(0, 0, 1100, 850), page.Bounds);
        Assert.Equal(PrinterResolutionKind.Custom, page.PrinterResolution.Kind);
        Assert.Equal(300, page.PrinterResolution.X);

        using Graphics measure = settings.CreateMeasurementGraphics();
        Assert.Equal(GraphicsUnit.Display, measure.PageUnit);
        using Font font = new("Arial", 72);
        Assert.InRange(measure.MeasureString("X", font).Height, 100, 130);
    }

    [Fact]
    public void PrinterSettings_VirtualPrinters()
    {
        string[] installed = [.. PrinterSettings.InstalledPrinters.Cast<string>()];
        Assert.Equal([NTPrintingBackend.PdfPrinterName, NTPrintingBackend.ImagePrinterName], installed);

        PrinterSettings settings = new();
        Assert.Equal(NTPrintingBackend.PdfPrinterName, settings.PrinterName);
        Assert.True(settings.IsDefaultPrinter);
        Assert.True(settings.IsValid);
        Assert.True(settings.SupportsColor);
        Assert.False(settings.CanDuplex);
        Assert.Equal(1, settings.MaximumCopies);
        Assert.Equal(90, settings.LandscapeAngle);
        Assert.Contains(settings.PaperSizes.Cast<PaperSize>(), p => p.Kind == PaperKind.A4 && p.Width == 827 && p.Height == 1169);
        Assert.Contains(settings.PaperSizes.Cast<PaperSize>(), p => p.Kind == PaperKind.Letter);
        Assert.Equal([150, 300, 600], settings.PrinterResolutions.Cast<PrinterResolution>().Where(r => r.Kind == PrinterResolutionKind.Custom).Select(r => r.X));

        settings.PrinterName = NTPrintingBackend.ImagePrinterName;
        Assert.True(settings.IsValid);
        Assert.False(settings.IsDefaultPrinter);

        settings.PrinterName = "No such printer";
        Assert.False(settings.IsValid);
        Assert.Empty(settings.PaperSizes.Cast<PaperSize>());
        using PrintDocument document = new() { PrinterSettings = settings };
        document.PrintController = new StandardPrintController();
        Assert.Throws<InvalidPrinterException>(document.Print);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Virtual printers
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PdfPrinter_WritesAValidPdf()
    {
        string file = Path.Combine(_folder, "out.pdf");
        using PrintDocument document = CreateDocument(3);
        document.PrinterSettings.PrinterName = NTPrintingBackend.PdfPrinterName;
        document.PrinterSettings.PrintToFile = true;
        document.PrinterSettings.PrintFileName = file;
        document.DefaultPageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = 150, Y = 150 };
        int query = 0;
        document.QueryPageSettings += (s, e) => e.PageSettings.Landscape = ++query == 3;
        List<string> actions = [];
        document.BeginPrint += (s, e) => actions.Add(e.PrintAction.ToString());
        document.Print();

        Assert.Equal(["PrintToFile"], actions);
        byte[] bytes = File.ReadAllBytes(file);
        string text = Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF-1.4\n", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
        Assert.Contains("/Type /Pages /Kids [", text, StringComparison.Ordinal);
        Assert.Contains("/Count 3 >>", text, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Matches(text, @"/Type /Page /Parent").Count);
        Assert.Equal(2, Regex.Matches(text, @"/MediaBox \[0 0 612 792\]").Count);
        Assert.Single(Regex.Matches(text, @"/MediaBox \[0 0 792 612\]"));
        Assert.Contains("/Width 1275 /Height 1650", text, StringComparison.Ordinal);
        Assert.Contains("/Title (Test document)", text, StringComparison.Ordinal);
        Assert.False(File.Exists(file + ".part"));

        // The writer itself (cross-reference table, image streams) is tested by System.Drawing.Managed.
        Assert.Contains("startxref", text, StringComparison.Ordinal);
    }

    [Fact]
    public void PdfPrinter_WithoutFileName_AsksForTheFile()
    {
        NTPrintingBackend.OutputFileRequest? request = null;
        string chosen = Path.Combine(_folder, "chosen.pdf");
        NTPrintingBackend.OutputFileRequested = r =>
        {
            request = r;
            return chosen;
        };

        using PrintDocument document = CreateDocument(1);
        document.DefaultPageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = 72, Y = 72 };
        document.Print();
        Assert.NotNull(request);
        Assert.Equal("Test document.pdf", Path.GetFileName(request.DefaultFileName));
        Assert.Equal(NTPrintingBackend.PdfPrinterName, request.PrinterName);
        Assert.True(File.Exists(chosen));

        // Canceling the file choice cancels the job.
        NTPrintingBackend.OutputFileRequested = r => null;
        List<string> log = [];
        using PrintDocument canceled = CreateDocument(2, log);
        canceled.Print();
        Assert.Equal(["BeginPrint PrintToPrinter", "EndPrint PrintToPrinter cancel=True"], log);
    }

    [Fact]
    public void ImagePrinter_WritesOnePngPerPage()
    {
        using PrintDocument document = CreateDocument(2);
        document.PrinterSettings.PrinterName = NTPrintingBackend.ImagePrinterName;
        document.PrinterSettings.PrintToFile = true;
        document.PrinterSettings.PrintFileName = Path.Combine(_folder, "page.png");
        document.DefaultPageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = 200, Y = 200 };
        StandardPrintController controller = new();
        document.PrintController = controller;
        document.Print();

        Assert.Equal(["page-1.png", "page-2.png"], Directory.GetFiles(_folder, "page*.png").Select(Path.GetFileName).Order());
        using Bitmap page = new(Path.Combine(_folder, "page-2.png"));
        Assert.Equal(new Size(1700, 2200), page.Size);
        Assert.Equal(200, (int)Math.Round(page.HorizontalResolution));

        // The red square: margins (1 in) + 1 in, 1 inch wide; the margin frame is black.
        Assert.Equal(Color.Red.ToArgb(), page.GetPixel(500, 500).ToArgb());
        Assert.Equal(Color.Red.ToArgb(), page.GetPixel(595, 595).ToArgb());
        Assert.Equal(Color.White.ToArgb(), page.GetPixel(605, 605).ToArgb());
        Assert.Equal(Color.Black.ToArgb(), page.GetPixel(200, 1000).ToArgb());
        Assert.Equal(Color.White.ToArgb(), page.GetPixel(100, 1000).ToArgb());
        File.Copy(Path.Combine(_folder, "page-1.png"), SnapshotPath("printing-image-printer-page1"), overwrite: true);
    }

    private static string SnapshotPath(string name)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, name + ".png");
    }
}
