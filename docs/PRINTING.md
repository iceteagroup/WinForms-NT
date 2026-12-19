# Printing

`System.Drawing.Printing` comes from **System.Drawing.Managed (SDM)**, the same package as the rest of System.Drawing
(IceTeaGroup.SystemDrawing-NT). WinForms-NT used to ship it as its own assembly
(System.Drawing.Managed.Printing). That assembly moved into SDM, which then extended it with native printing, and was
removed from this repository. The Windows Forms printing types (`PrintDialog`, `PageSetupDialog`, `PrintPreviewDialog`,
`PrintPreviewControl`, `PrintControllerWithStatusDialog`) are in `src/System.Windows.Forms/Printing`.

## What SDM provides

- The public API of the `System.Drawing.Printing` namespace of System.Drawing.Common: `PrintDocument` and its print cycle,
  `PrinterSettings`, `PageSettings`, the controllers, page units in hundredths of an inch, and `OriginAtMargins`.
- `PreviewPrintController`: the pages recorded at the printer resolution (`PreviewPageInfo.Image`).
- `PdfPrintController`: writes a PDF anywhere, with no printer.
- `PrintingBackend` (an SDM extension): the installed printers, their capabilities (`PrinterCapabilities`), the hard
  margins, DEVMODE/DEVNAMES and the print jobs of `StandardPrintController`. The native backend is chosen at first use:
  - the Windows spooler on Windows (vector pages through GDI);
  - CUPS on Linux and macOS, when libcups loads;
  - none on Android and iOS.

  The AppContext switch `System.Drawing.Managed.Printing.NativeBackend=false` turns the native backend off.
  `PrintingBackend.Register` replaces it.

## What Windows Forms adds

`NTPrintingBackend` (`Printing/NTPrintingBackend.cs`, internal) is registered when System.Windows.Forms loads
(`NTPrinting.Initialize`). It wraps the native backend of SDM and adds two **virtual printers** that work on every
platform, mobile included:

- **Print to PDF**: writes the document with SDM's `PdfPrintController`, at the page resolution (300 dpi by default).
- **Save as Images**: writes `name-1.png`, `name-2.png`… at the page resolution. The format follows the extension: PNG,
  JPEG, BMP, GIF or TIFF.

"Print to PDF" is the default printer when the native backend has none. A virtual printer writes to
`PrinterSettings.PrintFileName` when `PrintToFile` is set; otherwise it asks for the file with a `SaveFileDialog`
(`NTPrinting.RequestOutputFile`). Without a UI (headless, or off the UI thread) it writes a new file named after the
document in the Documents folder. Canceling the dialog cancels the print. Virtual printers have no DEVMODE.

An application that registers its own `PrintingBackend` replaces `NTPrintingBackend`. To keep the virtual printers,
register a backend that wraps it.

## The dialogs

- `PrintPreviewControl`: the upstream control drawing the pages of `PreviewPrintController`. It supports zoom,
  AutoZoom, Rows/Columns, StartPage, keyboard paging and scrolling in `NTDefaultKeyDown`, and UseAntiAlias.
- `PrintPreviewDialog`: the upstream form and ToolStrip: print, the zoom menu, 1/2/3/4/6 pages, close, the page counter
  and Ctrl+1…5. The values of its resx are set in code.
- `PrintDialog` (`NTPrintDialogForm`):
  - Printer: name, Properties, status, type, where (the output port), print to file.
  - Print range: all, pages from/to, selection, current page.
  - Copies and collate.

  Properties (`NTPrinterPropertiesForm`) sets the paper size and source, orientation, quality, two-sided printing and
  color. The printer information comes from `PrintingBackend.Current.GetPrinterCapabilities` (`NTPrinterInfo`).
- `PageSetupDialog` (`NTPageSetupDialogForm`):
  - the page diagram, paper size and source, and orientation;
  - margins in inches, or in millimeters with `EnableMetric` in a metric region, never below `MinMargins`;
  - Printer…, which opens the print dialog in setup mode.
- `PrintControllerWithStatusDialog`: WinForms-NT has one UI thread, so the status dialog is shown on it. The other
  windows are blocked, as during a modal dialog, and the dispatcher runs once per page so that Cancel works.

## Tests

`tests/System.Windows.Forms.Tests/PrintingTests*.cs` cover:

- the print cycle, page units and `OriginAtMargins` on SDM;
- the virtual printers;
- the dialogs, using a fake `PrintingBackend` with duplex, trays and copies, wrapped by `NTPrintingBackend`.

The PDF writer and the native backends are tested in SDM.
