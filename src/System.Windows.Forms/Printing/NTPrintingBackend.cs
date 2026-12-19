// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.IO;

namespace System.Windows.Forms;

/// <summary>
///  The printing backend of Windows Forms: the printers of the native backend of System.Drawing.Managed (the Windows
///  spooler, CUPS on Linux and macOS, none on Android and iOS) plus two virtual printers that work everywhere,
///  "Print to PDF" and "Save as Images", like the "Microsoft Print to PDF" printer of Windows.
/// </summary>
/// <remarks>
///  Registered with <see cref="PrintingBackend.Register(PrintingBackend?)"/> when Windows Forms loads (an application
///  can register its own backend afterwards). The virtual printers ask for the output file with a
///  <see cref="SaveFileDialog"/> unless the document prints to a file (<see cref="PrinterSettings.PrintToFile"/> with
///  a <see cref="PrinterSettings.PrintFileName"/>).
/// </remarks>
internal sealed class NTPrintingBackend : PrintingBackend
{
    internal const string PdfPrinterName = "Print to PDF";
    internal const string ImagePrinterName = "Save as Images";

    private readonly Func<PrintingBackend?> _innerFactory;
    private PrintingBackend? _inner;
    private bool _innerResolved;

    /// <param name="inner">
    ///  The backend of the real printers; <see langword="null"/> for the native backend of the platform (none when the
    ///  AppContext switch <see cref="PrintingBackend.NativeBackendSwitch"/> is <see langword="false"/>).
    /// </param>
    internal NTPrintingBackend(PrintingBackend? inner = null)
    {
        _innerFactory = inner is not null
            ? () => inner
            : () => !AppContext.TryGetSwitch(NativeBackendSwitch, out bool enabled) || enabled ? CreateNative() : null;
    }

    /// <summary>Creates a backend with the virtual printers only.</summary>
    internal static NTPrintingBackend VirtualOnly() => new(new NoPrinters());

    /// <summary>Asked for the file of a virtual printer (the default shows a save dialog); <see langword="null"/> cancels.</summary>
    internal static Func<OutputFileRequest, string?> OutputFileRequested { get; set; } = NTPrinting.RequestOutputFile;

    /// <summary>The backend of the real printers, or <see langword="null"/>.</summary>
    internal PrintingBackend? Inner
    {
        get
        {
            if (!_innerResolved)
            {
                lock (_innerFactory)
                {
                    if (!_innerResolved)
                    {
                        _inner = _innerFactory();
                        _innerResolved = true;
                    }
                }
            }

            return _inner;
        }
    }

    internal static bool IsVirtual(string? printerName)
        => string.Equals(printerName, PdfPrinterName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(printerName, ImagePrinterName, StringComparison.OrdinalIgnoreCase);

    public override IEnumerable<string> GetInstalledPrinters()
    {
        List<string> printers = [];
        if (Inner is { } inner)
        {
            foreach (string name in Safe(inner.GetInstalledPrinters, []))
            {
                if (!IsVirtual(name))
                {
                    printers.Add(name);
                }
            }
        }

        printers.Add(PdfPrinterName);
        printers.Add(ImagePrinterName);
        return printers;
    }

    public override string? GetDefaultPrinterName()
        => (Inner is { } inner ? Safe(inner.GetDefaultPrinterName, null) : null) ?? PdfPrinterName;

    public override PrinterCapabilities? GetPrinterCapabilities(string printerName)
    {
        if (IsVirtual(printerName))
        {
            return CreateVirtualCapabilities();
        }

        return Inner is { } inner ? Safe(() => inner.GetPrinterCapabilities(printerName), null) : null;
    }

    public override RectangleF? GetPrintableArea(PageSettings pageSettings)
        => IsVirtual(pageSettings.PrinterSettings.PrinterName) ? null : Inner?.GetPrintableArea(pageSettings);

    public override Graphics? CreateMeasurementGraphics(PageSettings pageSettings, bool honorOriginAtMargins)
        => IsVirtual(pageSettings.PrinterSettings.PrinterName) ? null : Inner?.CreateMeasurementGraphics(pageSettings, honorOriginAtMargins);

    public override bool IsDirectPrintingSupported(PrinterSettings printerSettings, ImageFormat imageFormat)
        => !IsVirtual(printerSettings.PrinterName) && Inner is { } inner && inner.IsDirectPrintingSupported(printerSettings, imageFormat);

    public override IntPtr GetHdevmode(PrinterSettings printerSettings, PageSettings? pageSettings)
        => RealPrinter(printerSettings).GetHdevmode(printerSettings, pageSettings);

    public override IntPtr GetHdevnames(PrinterSettings printerSettings)
        => RealPrinter(printerSettings).GetHdevnames(printerSettings);

    public override void SetHdevmode(PrinterSettings printerSettings, IntPtr hdevmode)
    {
        if (Inner is { } inner)
        {
            inner.SetHdevmode(printerSettings, hdevmode);
        }
        else
        {
            base.SetHdevmode(printerSettings, hdevmode);
        }
    }

    public override void SetHdevnames(PrinterSettings printerSettings, IntPtr hdevnames)
    {
        if (Inner is { } inner)
        {
            inner.SetHdevnames(printerSettings, hdevnames);
        }
        else
        {
            base.SetHdevnames(printerSettings, hdevnames);
        }
    }

    public override void CopyToHdevmode(PageSettings pageSettings, IntPtr hdevmode)
        => RealPrinter(pageSettings.PrinterSettings).CopyToHdevmode(pageSettings, hdevmode);

    public override void SetHdevmode(PageSettings pageSettings, IntPtr hdevmode)
    {
        if (Inner is { } inner)
        {
            inner.SetHdevmode(pageSettings, hdevmode);
        }
        else
        {
            base.SetHdevmode(pageSettings, hdevmode);
        }
    }

    public override PrintJob StartJob(PrintDocument document, PrintEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        PrinterSettings settings = document.PrinterSettings;
        if (!IsVirtual(settings.PrinterName))
        {
            return Inner is { } inner ? inner.StartJob(document, e) : throw new InvalidPrinterException(settings);
        }

        bool pdf = string.Equals(settings.PrinterName, PdfPrinterName, StringComparison.OrdinalIgnoreCase);
        string extension = pdf ? ".pdf" : ".png";
        string? file = settings.PrintToFile && !string.IsNullOrEmpty(settings.PrintFileName)
            ? settings.PrintFileName
            : OutputFileRequested(new OutputFileRequest(
                pdf ? PdfPrinterName : ImagePrinterName,
                document.DocumentName,
                GetDefaultOutputFile(document.DocumentName, extension),
                pdf ? SR.NTPrint_FilterPdf : SR.NTPrint_FilterPng));

        if (file is null)
        {
            // Canceled in the save dialog: PrintDocument ends the print without pages.
            e.Cancel = true;
            return new CanceledJob();
        }

        float dpi = ResolutionOf(document.DefaultPageSettings);
        return pdf ? new PdfJob(document, e, file, dpi) : new ImageJob(file, dpi);
    }

    /// <summary>A file in the Documents folder named after the document, that does not exist yet.</summary>
    internal static string GetDefaultOutputFile(string documentName, string extension)
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            folder = Environment.CurrentDirectory;
        }

        string name = SanitizeFileName(documentName);
        string path = Path.Combine(folder, name + extension);
        for (int i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(folder, $"{name} ({i}){extension}");
        }

        return path;
    }

    internal static string SanitizeFileName(string? name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        char[] chars = (name ?? "").Trim().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                chars[i] = '_';
            }
        }

        string result = new string(chars).Trim('.', ' ');
        return result.Length == 0 ? SR.NTPrint_DefaultDocumentName : result;
    }

    /// <summary>The paper sizes of the virtual printers.</summary>
    internal static readonly (PaperKind Kind, string Name, int Width, int Height)[] StandardPapers =
    [
        (PaperKind.Letter, "Letter", 850, 1100),
        (PaperKind.Legal, "Legal", 850, 1400),
        (PaperKind.Executive, "Executive", 725, 1050),
        (PaperKind.Statement, "Statement", 550, 850),
        (PaperKind.Tabloid, "Tabloid", 1100, 1700),
        (PaperKind.Ledger, "Ledger", 1700, 1100),
        (PaperKind.Folio, "Folio", 850, 1300),
        (PaperKind.A3, "A3", 1169, 1654),
        (PaperKind.A4, "A4", 827, 1169),
        (PaperKind.A5, "A5", 583, 827),
        (PaperKind.A6, "A6", 413, 583),
        (PaperKind.B4, "B4 (JIS)", 1012, 1433),
        (PaperKind.B5, "B5 (JIS)", 717, 1012),
        (PaperKind.Number10Envelope, "Envelope #10", 412, 950),
        (PaperKind.DLEnvelope, "Envelope DL", 433, 866),
        (PaperKind.C5Envelope, "Envelope C5", 638, 902),
        (PaperKind.MonarchEnvelope, "Envelope Monarch", 387, 750),
    ];

    private static PrinterCapabilities CreateVirtualCapabilities()
    {
        PrinterCapabilities capabilities = new()
        {
            SupportsColor = true,
            DefaultColor = true,
            CanDuplex = false,
            MaximumCopies = 1,
            OutputPort = "FILE:",
        };

        PaperKind regionDefault = RegionDefaultPaper();
        foreach ((PaperKind kind, string name, int width, int height) in StandardPapers)
        {
            PaperSize size = new(name, width, height) { RawKind = (int)kind };
            capabilities.PaperSizes.Add(size);
            if (kind == regionDefault)
            {
                capabilities.DefaultPaperSize = size;
            }
        }

        PaperSource source = new() { SourceName = "Automatically Select", RawKind = (int)PaperSourceKind.AutomaticFeed };
        capabilities.PaperSources.Add(source);
        capabilities.DefaultPaperSource = source;
        foreach (int dpi in (int[])[150, 300, 600])
        {
            PrinterResolution resolution = new() { Kind = PrinterResolutionKind.Custom, X = dpi, Y = dpi };
            capabilities.PrinterResolutions.Add(resolution);
            if (dpi == 300)
            {
                capabilities.DefaultPrinterResolution = resolution;
            }
        }

        return capabilities;
    }

    private static PaperKind RegionDefaultPaper()
    {
        try
        {
            string region = Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName;
            return region is "US" or "CA" or "MX" or "PH" or "CL" or "CO" or "VE" or "IV" ? PaperKind.Letter : PaperKind.A4;
        }
        catch (ArgumentException)
        {
            return PaperKind.Letter;
        }
    }

    private static float ResolutionOf(PageSettings page)
    {
        PrinterResolution resolution = page.PrinterResolution;
        return resolution.Kind == PrinterResolutionKind.Custom && resolution.X >= 72 ? resolution.X : 300F;
    }

    private PrintingBackend RealPrinter(PrinterSettings settings)
        => !IsVirtual(settings.PrinterName) && Inner is { } inner ? inner : throw new InvalidPrinterException(settings);

    private static T Safe<T>(Func<T> query, T fallback)
    {
        try
        {
            return query();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Debug.WriteLine($"Printing backend: {e.Message}");
            return fallback;
        }
    }

    /// <summary>A request for the file a virtual printer writes.</summary>
    internal sealed record OutputFileRequest(string PrinterName, string DocumentName, string DefaultFileName, string Filter);

    /// <summary>No printers (the virtual printers only).</summary>
    private sealed class NoPrinters : PrintingBackend
    {
    }

    /// <summary>The job of a print canceled before it started.</summary>
    private sealed class CanceledJob : PrintJob
    {
        public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e) => throw new InvalidOperationException("The print was canceled.");

        public override void EndPage(PrintDocument document, PrintPageEventArgs e)
        {
        }

        public override void EndJob(PrintDocument document, PrintEventArgs e)
        {
        }
    }

    /// <summary>
    ///  Writes the pages to a PDF document (the <see cref="PdfPrintController"/> of System.Drawing.Managed), at the
    ///  resolution of the page settings (300 dpi by default).
    /// </summary>
    private sealed class PdfJob : PrintJob
    {
        private readonly PdfPrintController _pdf;
        private readonly string _file;
        private bool _ended;

        public PdfJob(PrintDocument document, PrintEventArgs e, string file, float dpi)
        {
            _file = file;
            _pdf = new PdfPrintController(file) { UseAntiAlias = true, Dpi = dpi };
            _pdf.OnStartPrint(document, e);
        }

        public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e) => _pdf.OnStartPage(document, e);

        public override void EndPage(PrintDocument document, PrintPageEventArgs e) => _pdf.OnEndPage(document, e);

        public override void EndJob(PrintDocument document, PrintEventArgs e)
        {
            _ended = true;
            _pdf.OnEndPrint(document, e);
            if (e.Cancel)
            {
                TryDelete(_file);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_ended)
            {
                TryDelete(_file);
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>
    ///  Writes each page to an image named after the file: "name-1.png", "name-2.png"... (the format follows the
    ///  extension: PNG by default, JPEG, BMP, GIF or TIFF).
    /// </summary>
    private sealed class ImageJob : PrintJob
    {
        private readonly string _folder;
        private readonly string _baseName;
        private readonly string _extension;
        private readonly float _dpi;
        private readonly List<string> _written = [];
        private Bitmap? _page;
        private Graphics? _graphics;

        public ImageJob(string file, float dpi)
        {
            string full = Path.GetFullPath(file);
            _folder = Path.GetDirectoryName(full) ?? Environment.CurrentDirectory;
            _baseName = Path.GetFileNameWithoutExtension(full);
            _extension = Path.GetExtension(full);
            if (string.IsNullOrEmpty(_extension))
            {
                _extension = ".png";
            }

            _dpi = dpi;
            Directory.CreateDirectory(_folder);
        }

        public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e)
        {
            _page = PrintPageGraphics.CreatePageBitmap(e.PageSettings, _dpi);
            using (Graphics background = Graphics.FromImage(_page))
            {
                background.Clear(Color.White);
            }

            _graphics = PrintPageGraphics.FromImage(_page, document, e, antiAlias: true);
            return _graphics;
        }

        public override void EndPage(PrintDocument document, PrintPageEventArgs e)
        {
            _graphics?.Dispose();
            _graphics = null;
            if (_page is not { } page)
            {
                return;
            }

            _page = null;
            using (page)
            {
                string path = Path.Combine(_folder, $"{_baseName}-{_written.Count + 1}{_extension}");
                ImageFormat format = _extension.ToLowerInvariant() switch
                {
                    ".jpg" or ".jpeg" => ImageFormat.Jpeg,
                    ".bmp" => ImageFormat.Bmp,
                    ".gif" => ImageFormat.Gif,
                    ".tif" or ".tiff" => ImageFormat.Tiff,
                    _ => ImageFormat.Png,
                };
                page.Save(path, format);
                _written.Add(path);
            }
        }

        public override void EndJob(PrintDocument document, PrintEventArgs e)
        {
            if (e.Cancel)
            {
                _written.ForEach(TryDelete);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _graphics?.Dispose();
                _page?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
