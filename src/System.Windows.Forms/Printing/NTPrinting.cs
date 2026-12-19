// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms;

/// <summary>
///  Connects the printing of System.Drawing.Managed to Windows Forms: registers <see cref="NTPrintingBackend"/> (the
///  native printers plus the "Print to PDF" and "Save as Images" virtual printers), whose virtual printers ask for the
///  output file with a <see cref="SaveFileDialog"/>, like the "Microsoft Print to PDF" printer.
/// </summary>
internal static class NTPrinting
{
#pragma warning disable CA2255 // The ModuleInitializer attribute should not be used in libraries: the backend must exist before any document prints.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize() => PrintingBackend.Register(new NTPrintingBackend());

    /// <summary>Shows a save dialog for the output file of a print job; the proposed file without a user interface.</summary>
    internal static string? RequestOutputFile(NTPrintingBackend.OutputFileRequest request)
    {
        if (!NTDispatcher.IsUIThread
            || !SystemInformation.UserInteractive
            || !NTPlatform.IsInitialized
            || NTPlatform.Current is HeadlessPlatform
            || !Application.CanBlock)
        {
            // Also where the platform cannot block (the printing backend needs the name before it goes on): the
            // default file name, without the dialog.
            return request.DefaultFileName;
        }

        using SaveFileDialog dialog = new()
        {
            Title = string.Format(CultureInfo.CurrentCulture, SR.NTPrint_SaveOutputTitle, request.PrinterName),
            Filter = request.Filter,
            FileName = Path.GetFileName(request.DefaultFileName),
            InitialDirectory = Path.GetDirectoryName(request.DefaultFileName) ?? "",
            OverwritePrompt = true,
        };

        return dialog.ShowDialog(Form.ActiveForm) == DialogResult.OK ? dialog.FileName : null;
    }
}

/// <summary>
///  What the print dialogs show of a printer: its capabilities from the current <see cref="PrintingBackend"/>.
/// </summary>
internal sealed class NTPrinterInfo
{
    private NTPrinterInfo(string name, PrinterCapabilities capabilities)
    {
        Name = name;
        Capabilities = capabilities;
        IsVirtual = NTPrintingBackend.IsVirtual(name);
    }

    public string Name { get; }

    public PrinterCapabilities Capabilities { get; }

    public bool IsVirtual { get; }

    public string Status => SR.NTPrint_StatusReady;

    public string Type => IsVirtual ? SR.NTPrint_TypeVirtual : SR.NTPrint_TypePrinter;

    public string Location => IsVirtual ? "" : Capabilities.OutputPort;

    public string Comment => !IsVirtual ? ""
        : string.Equals(Name, NTPrintingBackend.PdfPrinterName, StringComparison.OrdinalIgnoreCase)
            ? SR.NTPrint_CommentPdf
            : SR.NTPrint_CommentImages;

    public IList<PaperSize> PaperSizes => Capabilities.PaperSizes;

    public IList<PaperSource> PaperSources => Capabilities.PaperSources;

    public bool CanDuplex => Capabilities.CanDuplex;

    public bool SupportsColor => Capabilities.SupportsColor;

    public int MaximumCopies => Math.Max(1, Capabilities.MaximumCopies);

    /// <summary>The resolutions in dots per inch (the custom resolutions of the printer).</summary>
    public IList<int> Resolutions
    {
        get
        {
            List<int> resolutions = [];
            foreach (PrinterResolution resolution in Capabilities.PrinterResolutions)
            {
                if (resolution.Kind == PrinterResolutionKind.Custom && resolution.X > 0 && !resolutions.Contains(resolution.X))
                {
                    resolutions.Add(resolution.X);
                }
            }

            resolutions.Sort();
            return resolutions;
        }
    }

    public int DefaultResolution
        => Capabilities.DefaultPrinterResolution is { Kind: PrinterResolutionKind.Custom, X: > 0 } resolution ? resolution.X
            : Resolutions is { Count: > 0 } all ? all[^1] : 300;

    public PaperSize GetDefaultPaperSize()
        => Capabilities.DefaultPaperSize
            ?? (PaperSizes.Count > 0 ? PaperSizes[0] : new PaperSize("Letter", 850, 1100) { RawKind = (int)PaperKind.Letter });

    public PaperSource GetDefaultPaperSource()
        => Capabilities.DefaultPaperSource ?? (PaperSources.Count > 0 ? PaperSources[0] : new PaperSource());

    /// <summary>The installed printers (<see cref="PrinterSettings.InstalledPrinters"/>).</summary>
    public static string[] GetPrinterNames()
    {
        List<string> names = [];
        foreach (string name in PrinterSettings.InstalledPrinters)
        {
            names.Add(name);
        }

        return [.. names];
    }

    /// <summary>The printer named <paramref name="name"/> (ignoring case), or <see langword="null"/>.</summary>
    public static NTPrinterInfo? Find(string? name)
    {
        if (string.IsNullOrEmpty(name) || PrintingBackend.Current is not { } backend)
        {
            return null;
        }

        foreach (string installed in GetPrinterNames())
        {
            if (string.Equals(installed, name, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return backend.GetPrinterCapabilities(installed) is { } capabilities ? new NTPrinterInfo(installed, capabilities) : null;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Debug.WriteLine($"Printer {installed}: {e.Message}");
                    return null;
                }
            }
        }

        return null;
    }
}
