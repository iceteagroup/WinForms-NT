// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Printing;

namespace System.Windows.Forms.Tests;

/// <summary>The Windows Forms printing types: preview control and dialog, print and page setup dialogs, status dialog.</summary>
public partial class PrintingTests
{
    public static TheoryData<string> Themes => new() { "windows11-light", "windows11-dark" };

    /// <summary>A printer with copies, duplex and trays (System.Drawing.Managed backend API), for the dialogs.</summary>
    private sealed class FakeBackend : PrintingBackend
    {
        public const string Name = "Office Laser";

        public List<(short Copies, int Pages)> Jobs { get; } = [];

        public override IEnumerable<string> GetInstalledPrinters() => [Name];

        public override PrinterCapabilities? GetPrinterCapabilities(string printerName)
        {
            if (!string.Equals(printerName, Name, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            PrinterCapabilities capabilities = new()
            {
                CanDuplex = true,
                SupportsColor = false,
                DefaultColor = false,
                MaximumCopies = 99,
                OutputPort = "2nd floor",
            };

            foreach (PaperKind kind in new[] { PaperKind.A4, PaperKind.Letter, PaperKind.Legal, PaperKind.A5 })
            {
                (PaperKind _, string name, int width, int height) = NTPrintingBackend.StandardPapers.First(p => p.Kind == kind);
                capabilities.PaperSizes.Add(new PaperSize(name, width, height) { RawKind = (int)kind });
            }

            capabilities.DefaultPaperSize = capabilities.PaperSizes[0];
            capabilities.PaperSources.Add(new PaperSource { SourceName = "Automatically Select", RawKind = (int)PaperSourceKind.AutomaticFeed });
            capabilities.PaperSources.Add(new PaperSource { SourceName = "Tray 1", RawKind = 257 });
            foreach (int dpi in new[] { 300, 600 })
            {
                capabilities.PrinterResolutions.Add(new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = dpi, Y = dpi });
            }

            capabilities.DefaultPrinterResolution = capabilities.PrinterResolutions[1];
            return capabilities;
        }

        public override PrintJob StartJob(PrintDocument document, PrintEventArgs e) => new Job(this, document.PrinterSettings.Copies);

        private sealed class Job(FakeBackend backend, short copies) : PrintJob
        {
            private int _pages;
            private Bitmap? _page;

            public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e)
            {
                _page = new Bitmap(85, 110);
                return Graphics.FromImage(_page);
            }

            public override void EndPage(PrintDocument document, PrintPageEventArgs e)
            {
                _pages++;
                _page?.Dispose();
                _page = null;
            }

            public override void EndJob(PrintDocument document, PrintEventArgs e) => backend.Jobs.Add((copies, _pages));
        }

        /// <summary>Registers this printer (and the virtual printers) as the printing backend.</summary>
        public FakeBackend Register()
        {
            PrintingBackend.Register(new NTPrintingBackend(this));
            return this;
        }
    }

    /// <summary>Runs <paramref name="drive"/> when the next common dialog form of type <typeparamref name="T"/> is shown.</summary>
    private static IDisposable OnDialog<T>(Action<T> drive)
        where T : Form
    {
        void Handler(object? sender, Form form)
        {
            if (form is not T typed)
            {
                return;
            }

            Timer watchdog = new() { Interval = 8000 };
            watchdog.Tick += (s, e) =>
            {
                watchdog.Dispose();
                if (!form.IsDisposed && form.Visible)
                {
                    form.DialogResult = DialogResult.Abort;
                }
            };
            watchdog.Start();
            form.Shown += (s, e) => form.BeginInvoke(() => drive(typed));
        }

        CommonDialog.NTShowing += Handler;
        return new Unsubscribe(() => CommonDialog.NTShowing -= Handler);
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static void Click(Control control)
    {
        Form form = control.FindForm()!;
        Point p = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        WindowOf(form).Click(p.X - form.Left, p.Y - form.Top);
    }

    private static Form CreateOwner()
    {
        Form form = new() { Text = "Owner", ClientSize = new Size(700, 500), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        form.Show();
        DoEvents();
        return form;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // PrintPreviewControl / PrintPreviewDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Themes))]
    public void PrintPreviewControl_RendersThePages(string theme)
    {
        Application.SetTheme(theme);
        using PrintDocument document = CreateDocument(3);
        using Form form = new() { ClientSize = new Size(640, 420), StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        PrintPreviewControl preview = new() { Dock = DockStyle.Fill, Columns = 2, UseAntiAlias = true, Document = document };
        int startPageChanged = 0;
        preview.StartPageChanged += (s, e) => startPageChanged++;
        form.Controls.Add(preview);
        form.Show();
        DoEvents();
        DoEvents();

        Bitmap shot = Snapshot(form, $"printing-preview-control-{theme}");
        Point origin = preview.PointToScreen(Point.Empty);
        origin.Offset(-form.Left, -form.Top);

        // Two pages side by side on the workspace color: white pages with the red square of each page.
        Color back = shot.GetPixel(origin.X + 3, origin.Y + preview.Height / 2);
        Assert.NotEqual(Color.White.ToArgb(), back.ToArgb());
        int redColumns = 0;
        int y = -1;
        for (int py = origin.Y; py < origin.Y + preview.Height && y < 0; py++)
        {
            for (int px = origin.X; px < origin.X + preview.Width; px++)
            {
                if (IsRed(shot.GetPixel(px, py)))
                {
                    y = py + 2;
                    break;
                }
            }
        }

        Assert.True(y > 0, "no red square");
        bool inRed = false;
        for (int px = origin.X; px < origin.X + preview.Width; px++)
        {
            bool red = IsRed(shot.GetPixel(px, y));
            if (red && !inRed)
            {
                redColumns++;
            }

            inRed = red;
        }

        Assert.Equal(2, redColumns);

        // Paging: StartPage, and the keyboard (Page Down).
        preview.StartPage = 1;
        DoEvents();
        Assert.Equal(1, preview.StartPage);
        Assert.Equal(1, startPageChanged);
        preview.Focus();
        WindowOf(form).KeyPress(Keys.PageUp);
        DoEvents();
        Assert.Equal(0, preview.StartPage);

        // AutoZoom fits the pages; setting Zoom turns it off.
        Assert.True(preview.AutoZoom);
        preview.Zoom = 1.0;
        Assert.False(preview.AutoZoom);
        DoEvents();
        Snapshot(form, $"printing-preview-control-zoom100-{theme}");
    }

    private static bool IsRed(Color c) => c.R > 200 && c.G < 60 && c.B < 60;

    [Theory]
    [MemberData(nameof(Themes))]
    public void PrintPreviewDialog_ToolStrip(string theme)
    {
        Application.SetTheme(theme);
        using PrintDocument document = CreateDocument(6);
        using PrintPreviewDialog dialog = new()
        {
            Document = document,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(30, 30),
            ClientSize = new Size(820, 560),
        };
        dialog.Show();
        DoEvents();
        DoEvents();
        PrintPreviewControl preview = dialog.PrintPreviewControl;
        ToolStrip strip = dialog.Controls.OfType<ToolStrip>().Single();
        Assert.Equal(
            ["printToolStripButton", "zoomToolStripSplitButton", "separatorToolStripSeparator", "onepageToolStripButton", "twopagesToolStripButton", "threepagesToolStripButton", "fourpagesToolStripButton", "sixpagesToolStripButton", "separatorToolStripSeparator1", "closeToolStripButton", "", "pageToolStripLabel"],
            strip.Items.Cast<ToolStripItem>().Select(i => i.Name));
        Assert.All(strip.Items.OfType<ToolStripButton>().Where(b => b.Name.Contains("pages", StringComparison.Ordinal) || b.Name.Contains("page", StringComparison.Ordinal)), b => Assert.NotNull(b.Image));
        Snapshot(dialog, $"printing-preview-dialog-{theme}");

        // Pages layouts: one real click, the others with PerformClick.
        ToolStripItem four = strip.Items["fourpagesToolStripButton"]!;
        Point p = strip.PointToScreen(new Point(four.Bounds.X + four.Bounds.Width / 2, four.Bounds.Y + four.Bounds.Height / 2));
        WindowOf(dialog).Click(p.X - dialog.Left, p.Y - dialog.Top);
        DoEvents();
        Assert.Equal((2, 2), (preview.Rows, preview.Columns));
        Snapshot(dialog, $"printing-preview-dialog-4pages-{theme}");
        strip.Items["twopagesToolStripButton"]!.PerformClick();
        Assert.Equal((1, 2), (preview.Rows, preview.Columns));
        strip.Items["threepagesToolStripButton"]!.PerformClick();
        Assert.Equal((1, 3), (preview.Rows, preview.Columns));
        strip.Items["sixpagesToolStripButton"]!.PerformClick();
        Assert.Equal((2, 3), (preview.Rows, preview.Columns));
        DoEvents();
        Snapshot(dialog, $"printing-preview-dialog-6pages-{theme}");
        strip.Items["onepageToolStripButton"]!.PerformClick();
        Assert.Equal((1, 1), (preview.Rows, preview.Columns));

        // Zoom menu: 100% then Auto.
        ToolStripSplitButton zoom = (ToolStripSplitButton)strip.Items["zoomToolStripSplitButton"]!;
        Assert.Equal(["Auto", "500%", "200%", "150%", "100%", "75%", "50%", "25%", "10%"], zoom.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text));
        zoom.DropDownItems[4].PerformClick();
        Assert.Equal(1.0, preview.Zoom);
        Assert.False(preview.AutoZoom);
        Assert.True(((ToolStripMenuItem)zoom.DropDownItems[4]).Checked);
        Assert.False(((ToolStripMenuItem)zoom.DropDownItems[0]).Checked);
        DoEvents();
        Snapshot(dialog, $"printing-preview-dialog-zoom100-{theme}");
        zoom.DropDownItems[0].PerformClick();
        Assert.True(preview.AutoZoom);

        // The page counter moves the start page; Ctrl+3 shows three pages.
        NumericUpDown counter = strip.Items.OfType<ToolStripControlHost>().Select(h => h.Control).OfType<NumericUpDown>().Single();
        counter.Value = 4;
        Assert.Equal(3, preview.StartPage);
        preview.StartPage = 1;
        Assert.Equal(2, counter.Value);
        preview.Focus();
        WindowOf(dialog).KeyPress(Keys.D3 | Keys.Control);
        DoEvents();
        Assert.Equal((1, 3), (preview.Rows, preview.Columns));

        // Close.
        strip.Items["closeToolStripButton"]!.PerformClick();
        DoEvents();
        Assert.True(dialog.IsDisposed);
    }

    [Fact]
    public void PrintPreviewDialog_PrintButton_PrintsTheDocument()
    {
        FakeBackend backend = new FakeBackend().Register();
        using PrintDocument document = CreateDocument(2);
        document.PrinterSettings.PrinterName = "Office Laser";
        using PrintPreviewDialog dialog = new() { Document = document };
        dialog.Show();
        DoEvents();
        DoEvents();
        ToolStrip strip = dialog.Controls.OfType<ToolStrip>().Single();
        strip.Items["printToolStripButton"]!.PerformClick();
        Assert.Single(backend.Jobs);
        Assert.Equal(2, backend.Jobs[0].Pages);
        dialog.Close();
    }

    // -----------------------------------------------------------------------------------------------------------------
    // PrintDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Themes))]
    public void PrintDialog_ChoosesPrinterRangeAndCopies(string theme)
    {
        Application.SetTheme(theme);
        FakeBackend backend = new FakeBackend().Register();
        using Form owner = CreateOwner();
        using PrintDocument document = CreateDocument(5);
        document.PrinterSettings.MinimumPage = 1;
        document.PrinterSettings.MaximumPage = 5;
        document.PrinterSettings.FromPage = 1;
        document.PrinterSettings.ToPage = 5;
        using PrintDialog dialog = new() { Document = document, AllowSomePages = true, AllowSelection = true, UseEXDialog = true };
        string[] printers = [];
        bool copiesEnabledForPdf = true;
        string status = "";
        using (OnDialog<NTPrintDialogForm>(form =>
        {
            printers = [.. form.NTPrinter.Items.Cast<string>()];
            copiesEnabledForPdf = form.NTCopies.Enabled;
            Snapshot(form, $"printing-printdialog-{theme}");
            form.NTPrinter.SelectedItem = "Office Laser";
            DoEvents();
            status = $"{form.NTStatus.Text}|{form.NTComment.Text}";
            Assert.True(form.NTCopies.Enabled);
            Assert.False(form.NTCurrentPage.Enabled);
            form.NTSomePages.Checked = true;
            form.NTFromPage.Value = 2;
            form.NTToPage.Value = 4;
            form.NTCopies.Value = 3;
            form.NTCollate.Checked = true;
            DoEvents();
            Snapshot(form, $"printing-printdialog-laser-{theme}");
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(["Office Laser", NTPrintingBackend.PdfPrinterName, NTPrintingBackend.ImagePrinterName], printers);
        Assert.False(copiesEnabledForPdf);
        Assert.Equal("Ready|", status);
        PrinterSettings settings = document.PrinterSettings;
        Assert.Equal("Office Laser", settings.PrinterName);
        Assert.Equal(PrintRange.SomePages, settings.PrintRange);
        Assert.Equal((2, 4), (settings.FromPage, settings.ToPage));
        Assert.Equal(3, settings.Copies);
        Assert.True(settings.Collate);
        Assert.False(settings.PrintToFile);

        document.Print();
        Assert.Single(backend.Jobs);
        Assert.Equal(3, backend.Jobs[0].Copies);
        Assert.Equal(5, backend.Jobs[0].Pages); // the application prints the range (PrintRange is information)
    }

    [Fact]
    public void PrintDialog_Cancel_And_Properties()
    {
        FakeBackend backend = new FakeBackend().Register();
        using Form owner = CreateOwner();
        using PrintDocument document = CreateDocument(1);
        document.PrinterSettings.PrinterName = "Office Laser";
        using PrintDialog dialog = new() { Document = document };
        using (OnDialog<NTPrintDialogForm>(form => Click(form.NTCancelButton)))
        {
            Assert.Equal(DialogResult.Cancel, dialog.ShowDialog(owner));
        }

        // The printer properties: paper, orientation (applied to the document's page settings on OK).
        bool propertiesShown = false;
        using (OnDialog<NTPrinterPropertiesForm>(form =>
        {
            propertiesShown = true;
            Snapshot(form, "printing-printer-properties");
            form.NTPaperSize.SelectedItem = "Legal";
            form.NTLandscape.Checked = true;
            form.DialogResult = DialogResult.OK;
        }))
        using (OnDialog<NTPrintDialogForm>(form =>
        {
            Assert.Equal("Office Laser", form.NTSelectedPrinter);
            Click(form.NTPropertiesButton);
            Assert.Equal(PaperKind.Legal, form.NTPageSettings.PaperSize.Kind);
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.True(propertiesShown);
        Assert.Equal(PaperKind.Legal, document.DefaultPageSettings.PaperSize.Kind);
        Assert.True(document.DefaultPageSettings.Landscape);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // PageSetupDialog
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Themes))]
    public void PageSetupDialog_PaperOrientationMargins(string theme)
    {
        Application.SetTheme(theme);
        using Form owner = CreateOwner();
        using PrintDocument document = new();
        document.DefaultPageSettings.PaperSize = s_letter;
        using PageSetupDialog dialog = new() { Document = document, MinMargins = new Margins(25, 25, 25, 25) };
        Size diagramPage = Size.Empty;
        decimal minimum = 0;
        using (OnDialog<NTPageSetupDialogForm>(form =>
        {
            Assert.Equal("Letter", form.NTPaperSize.SelectedItem);
            Assert.Equal(1.00m, form.NTLeft.Value);
            minimum = form.NTLeft.Minimum;
            Snapshot(form, $"printing-pagesetup-{theme}");
            form.NTPaperSize.SelectedItem = "A4";
            form.NTLandscape.Checked = true;
            form.NTLeft.Value = 0.5m;
            form.NTTop.Value = 0.75m;
            DoEvents();
            diagramPage = form.NTDiagram.PageSize;
            Snapshot(form, $"printing-pagesetup-a4-landscape-{theme}");
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal(0.25m, minimum);
        Assert.Equal(new Size(1169, 827), diagramPage);
        PageSettings page = document.DefaultPageSettings;
        Assert.Equal(PaperKind.A4, page.PaperSize.Kind);
        Assert.True(page.Landscape);
        Assert.Equal(new Margins(50, 100, 75, 100), page.Margins);
        Assert.Equal(new Rectangle(0, 0, 1169, 827), page.Bounds);
    }

    [Fact]
    public void PageSetupDialog_PrinterButton_ChoosesThePrinter()
    {
        FakeBackend backend = new FakeBackend().Register();
        using Form owner = CreateOwner();
        using PrintDocument document = new();
        document.DefaultPageSettings.Margins = new Margins(100, 100, 100, 100);
        using PageSetupDialog dialog = new() { PageSettings = document.DefaultPageSettings, PrinterSettings = document.PrinterSettings };
        string printerAfter = "";
        string[] sizesAfter = [];
        using (OnDialog<NTPrintDialogForm>(form =>
        {
            Assert.Equal("Print Setup", form.Text);
            form.NTPrinter.SelectedItem = "Office Laser";
            Click(form.NTOkButton);
        }))
        using (OnDialog<NTPageSetupDialogForm>(form =>
        {
            Click(form.NTPrinterButton);
            printerAfter = form.NTPrinterName;
            sizesAfter = [.. form.NTPaperSize.Items.Cast<string>()];
            Click(form.NTOkButton);
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal("Office Laser", printerAfter);
        Assert.Equal(["A4", "Letter", "Legal", "A5"], sizesAfter);
        Assert.Equal("Office Laser", document.PrinterSettings.PrinterName);
        Assert.Equal(new Margins(100, 100, 100, 100), document.DefaultPageSettings.Margins);

        Assert.Throws<ArgumentException>(() => new PageSetupDialog().ShowDialog(owner));
    }

    // -----------------------------------------------------------------------------------------------------------------
    // PrintControllerWithStatusDialog, DrawToBitmap
    // -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PrintControllerWithStatusDialog_ShowsProgress_AndCancels()
    {
        using Form owner = CreateOwner();
        using PrintDocument document = CreateDocument(5);
        PreviewPrintController preview = new();
        PrintControllerWithStatusDialog controller = new(preview, "Preview");
        Assert.True(controller.IsPreview);
        document.PrintController = controller;
        List<string> labels = [];
        int pages = 0;
        document.PrintPage += (s, e) =>
        {
            Form status = PrintControllerWithStatusDialog.NTStatusDialog!;
            Assert.True(status.Visible);
            Assert.Equal("Preview", status.Text);
            labels.Add(status.Controls[0].Controls.OfType<Label>().Single().Text);
            if (++pages == 3)
            {
                status.Controls[0].Controls.OfType<Button>().Single().PerformClick();
            }
        };

        document.Print();
        Assert.Null(PrintControllerWithStatusDialog.NTStatusDialog);
        Assert.Equal(["Page 1 of Test document", "Page 2 of Test document", "Page 3 of Test document"], labels);
        Assert.Equal(3, preview.GetPreviewPageInfo().Length);
    }

    [Fact]
    public void DrawToBitmap_PrintsAForm()
    {
        using Form form = new() { ClientSize = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), Text = "Printed form" };
        form.Controls.Add(new Button { Text = "Button", Bounds = new Rectangle(20, 20, 100, 30) });
        form.Controls.Add(new Panel { BackColor = Color.Blue, Bounds = new Rectangle(150, 100, 100, 50) });
        form.Show();
        DoEvents();

        using PrintDocument document = new();
        document.DefaultPageSettings.PaperSize = s_letter;
        document.PrintPage += (s, e) =>
        {
            using Bitmap bitmap = new(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
            e.Graphics!.DrawImage(bitmap, e.MarginBounds.Location);
        };

        using Bitmap page = PageImage(Preview(document)[0]);

        // A 96 dpi bitmap keeps its physical size: the blue panel (client 150..250 x 100..150 px) is at
        // margin + (border + 150) * 100 / 96 hundredths.
        Point client = form.PointToScreen(Point.Empty);
        int borderX = client.X - form.Left;
        int borderY = client.Y - form.Top;
        int x = 100 + (int)((borderX + 200) * 100 / 96.0);
        int y = 100 + (int)((borderY + 125) * 100 / 96.0);
        Assert.Equal(Color.Blue.ToArgb(), page.GetPixel(x, y).ToArgb());
        Assert.Equal(Color.White.ToArgb(), page.GetPixel(100 + (int)(form.Width * 100 / 96.0) + 10, y).ToArgb());
        page.Save(SnapshotPath("printing-drawtobitmap-page"));
    }
}
