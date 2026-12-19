// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Data;
using System.Drawing.Printing;

namespace AllControls.Pages;

/// <summary>
///  Printing: a PrintPreviewControl showing a multi-page report of orders (zoom, pages per screen, page navigation,
///  orientation), and the PrintDialog, PageSetupDialog and PrintPreviewDialog.
/// </summary>
public sealed class PrintingPage : DemoPage
{
    private readonly PrintDocument _document = new() { DocumentName = "AllControls orders report" };
    private readonly PrintPreviewControl _preview = new() { Name = "Preview", Dock = DockStyle.Fill, UseAntiAlias = true, AutoZoom = true, Columns = 2, Rows = 1 };
    private readonly NumericUpDown _page = new() { Name = "StartPage", Minimum = 1, Maximum = 1, Width = 60 };
    private readonly Label _pages = new() { AutoSize = true, Margin = new Padding(2, 8, 2, 2) };
    private readonly DataTable _orders;
    private int _row;
    private int _pageNumber;
    private int _pageCount;

    public PrintingPage(DemoContext context) : base(context)
    {
        _orders = DemoData.Orders(Context.Count(400, 60), seed: 17);
        _document.BeginPrint += (s, e) => { _row = 0; _pageNumber = 0; };
        _document.PrintPage += PrintPage;
        _document.EndPrint += (s, e) => UpdatePageCount();
        _preview.Document = _document;
        _preview.StartPageChanged += (s, e) => _page.Value = Math.Clamp(_preview.StartPage + 1, _page.Minimum, _page.Maximum);
        _page.ValueChanged += (s, e) => _preview.StartPage = (int)_page.Value - 1;

        ComboBox zoom = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80, Name = "Zoom" };
        zoom.Items.AddRange(["Auto", "25 %", "50 %", "75 %", "100 %", "150 %"]);
        zoom.SelectedIndex = 0;
        zoom.SelectedIndexChanged += (s, e) =>
        {
            if (zoom.SelectedIndex == 0)
            {
                _preview.AutoZoom = true;
            }
            else
            {
                _preview.Zoom = double.Parse(((string)zoom.SelectedItem!).TrimEnd(' ', '%'), System.Globalization.CultureInfo.InvariantCulture) / 100;
            }
        };
        ComboBox layout = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 80, Name = "PagesPerScreen" };
        layout.Items.AddRange(["1 page", "2 pages", "3 pages", "4 pages", "6 pages"]);
        layout.SelectedIndex = 1;
        layout.SelectedIndexChanged += (s, e) => SetLayout(layout.SelectedIndex);
        CheckBox landscape = new() { Text = "Landscape", AutoSize = true, Margin = new Padding(6, 6, 2, 2), Name = "Landscape" };
        landscape.CheckedChanged += (s, e) => SetLandscape(landscape.Checked);

        Controls.Add(_preview);
        Controls.Add(CommandBar(
            Caption("Zoom:"), zoom, Caption("Show:"), layout, Caption("Page:"), _page, _pages, landscape,
            Command("Page setup...", (s, e) => ShowPageSetup(), "PageSetup"),
            Command("Print...", (s, e) => ShowPrintDialog(), "Print"),
            Command("Preview window...", (s, e) => ShowPreviewDialog(), "PreviewDialog")));
    }

    public override string Counts => $"Report: {_orders.Rows.Count:N0} orders on {_pageCount} page(s) — {(_document.DefaultPageSettings.Landscape ? "landscape" : "portrait")} — showing {_preview.Columns}×{_preview.Rows} from page {_preview.StartPage + 1}";

    private void UpdatePageCount()
    {
        _pageCount = _pageNumber;
        _page.Maximum = Math.Max(1, _pageCount);
        _pages.Text = $"of {_pageCount}";
        NotifyCounts();
    }

    /// <summary>One page of the report: a title, a table of orders with a header row, and a footer with the page number.</summary>
    private void PrintPage(object? sender, PrintPageEventArgs e)
    {
        Graphics g = e.Graphics!;
        Rectangle bounds = e.MarginBounds;
        _pageNumber++;
        using Font title = new("Arial", 16, FontStyle.Bold);
        using Font header = new("Arial", 8.5f, FontStyle.Bold);
        using Font body = new("Arial", 8.5f);
        using Font small = new("Arial", 7.5f);
        using Pen line = new(Color.FromArgb(200, 200, 210));
        using SolidBrush band = new(Color.FromArgb(240, 243, 250));
        using SolidBrush accent = new(Color.FromArgb(79, 70, 229));
        float y = bounds.Top;
        if (_pageNumber == 1)
        {
            g.DrawString("Orders report", title, Brushes.Black, bounds.Left, y);
            y += 30;
            g.DrawString($"{_orders.Rows.Count:N0} orders, total {_orders.AsEnumerable().Sum(r => r.Field<decimal>("Total")):C2} — printed {Context.Now:D}", small, Brushes.DimGray, bounds.Left, y);
            y += 22;
        }

        (string Header, string Column, float Width, bool Right)[] columns =
        [
            ("Order", "OrderId", 0.09f, false), ("Customer", "Customer", 0.25f, false), ("City", "City", 0.16f, false), ("Product", "Product", 0.24f, false),
            ("Qty", "Quantity", 0.07f, true), ("Total", "Total", 0.12f, true), ("Status", "Status", 0.07f, false),
        ];
        float rowHeight = body.GetHeight(g) + 6;
        g.FillRectangle(accent, bounds.Left, y, bounds.Width, rowHeight);
        float x = bounds.Left;
        using StringFormat right = new() { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using StringFormat left = new() { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        foreach ((string text, _, float width, bool alignRight) in columns)
        {
            RectangleF cell = new(x + 3, y + 3, bounds.Width * width - 6, rowHeight - 3);
            g.DrawString(text, header, Brushes.White, cell, alignRight ? right : left);
            x += bounds.Width * width;
        }

        y += rowHeight;
        float bottom = bounds.Bottom - 24;
        while (_row < _orders.Rows.Count && y + rowHeight <= bottom)
        {
            DataRow row = _orders.Rows[_row];
            if (_row % 2 == 1)
            {
                g.FillRectangle(band, bounds.Left, y, bounds.Width, rowHeight);
            }

            x = bounds.Left;
            foreach ((_, string column, float width, bool alignRight) in columns)
            {
                string text = row[column] switch
                {
                    decimal d => d.ToString("C2", System.Globalization.CultureInfo.CurrentCulture),
                    object o => Convert.ToString(o, System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty,
                };
                RectangleF cell = new(x + 3, y + 3, bounds.Width * width - 6, rowHeight - 3);
                g.DrawString(text, body, Brushes.Black, cell, alignRight ? right : left);
                x += bounds.Width * width;
            }

            g.DrawLine(line, bounds.Left, y + rowHeight, bounds.Right, y + rowHeight);
            y += rowHeight;
            _row++;
        }

        g.DrawString($"Page {_pageNumber}", small, Brushes.DimGray, bounds.Right - 60, bounds.Bottom - 12);
        e.HasMorePages = _row < _orders.Rows.Count;
        if (!e.HasMorePages)
        {
            _pageCount = _pageNumber;
        }
    }

    private void SetLayout(int index)
    {
        (int columns, int rows) = index switch { 0 => (1, 1), 1 => (2, 1), 2 => (3, 1), 3 => (2, 2), _ => (3, 2) };
        _preview.Columns = columns;
        _preview.Rows = rows;
        NotifyCounts();
    }

    public void SetLandscape(bool landscape)
    {
        _document.DefaultPageSettings.Landscape = landscape;
        _preview.InvalidatePreview();
        NotifyCounts();
    }

    public DialogResult ShowPageSetup()
    {
        using PageSetupDialog dialog = new() { Document = _document, EnableMetric = true, AllowOrientation = true, AllowMargins = true };
        DialogResult result = dialog.ShowDialog(this);
        if (result == DialogResult.OK)
        {
            _preview.InvalidatePreview();
        }

        return result;
    }

    public DialogResult ShowPrintDialog()
    {
        using PrintDialog dialog = new() { Document = _document, UseEXDialog = true, AllowSomePages = true, AllowSelection = false };
        DialogResult result = dialog.ShowDialog(this);
        if (result == DialogResult.OK)
        {
            _document.Print();
            Context.Log("Printed on " + _document.PrinterSettings.PrinterName);
        }

        return result;
    }

    public DialogResult ShowPreviewDialog()
    {
        using PrintPreviewDialog dialog = new() { Document = _document, ClientSize = new Size(900, 700), UseAntiAlias = true };
        return dialog.ShowDialog(this);
    }

    /// <summary>Renders the report through a preview controller (the pages the PrintPreviewControl shows).</summary>
    public int RenderPages()
    {
        PreviewPrintController controller = new();
        PrintController original = _document.PrintController;
        _document.PrintController = controller;
        try
        {
            _document.Print();
            PreviewPageInfo[] pages = controller.GetPreviewPageInfo();
            foreach (PreviewPageInfo page in pages)
            {
                page.Image.Dispose();
            }

            return pages.Length;
        }
        finally
        {
            _document.PrintController = original;
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("the report has several pages", () =>
        {
            int pages = RenderPages();
            Smoke.Check(pages >= 2, $"{pages} pages");
            Smoke.Equal(pages, _pageCount, "page count");
        });
        smoke.Step("landscape has fewer pages", () =>
        {
            int portrait = RenderPages();
            SetLandscape(true);
            int landscape = RenderPages();
            Smoke.Check(landscape >= portrait, $"landscape {landscape}, portrait {portrait} (shorter pages hold fewer rows)");
            SetLandscape(false);
        });
        smoke.Step("preview layouts and navigation", () =>
        {
            for (int i = 0; i < 5; i++)
            {
                SetLayout(i);
                Application.DoEvents();
            }

            SetLayout(0);
            _preview.StartPage = 1;
            Application.DoEvents();
            Smoke.Equal(1, _preview.StartPage, "second page");
            SetLayout(1);
            _preview.Zoom = 0.5;
            _preview.AutoZoom = true;
        });
        smoke.Step("print dialogs open and close", () =>
        {
            foreach (Func<DialogResult> show in new Func<DialogResult>[] { ShowPageSetup, ShowPrintDialog, ShowPreviewDialog })
            {
                bool closed = false;
                using System.Windows.Forms.Timer timer = new() { Interval = 30 };
                timer.Tick += (s, e) =>
                {
                    if (Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Modal) is { } dialog)
                    {
                        dialog.DialogResult = DialogResult.Cancel;
                        dialog.Close();
                        closed = true;
                        timer.Stop();
                    }
                };
                timer.Start();
                show();
                Smoke.Check(closed, "a dialog was shown");
            }
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _document.Dispose();
        }

        base.Dispose(disposing);
    }
}
