// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Printing;

namespace System.Windows.Forms;

/// <summary>
///  The managed page setup dialog (the PageSetupDlg layout): a diagram of the page with its margins, the paper size
///  and source, the orientation and the margins (inches, or millimeters with <see cref="PageSetupDialog.EnableMetric"/>
///  in a metric region), and the "Printer..." button that chooses the printer.
/// </summary>
internal sealed class NTPageSetupDialogForm : Form
{
    private readonly PageSetupDialog _dialog;
    private readonly bool _metric;
    private readonly NTPageDiagram _diagram;
    private readonly ComboBox _size = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly RadioButton _portrait = new() { Text = SR.NTPrint_Portrait, AutoSize = true };
    private readonly RadioButton _landscape = new() { Text = SR.NTPrint_Landscape, AutoSize = true };
    private readonly NumericUpDown _left = new();
    private readonly NumericUpDown _right = new();
    private readonly NumericUpDown _top = new();
    private readonly NumericUpDown _bottom = new();
    private readonly Button _ok = new() { Text = SR.NTDialog_OK };
    private readonly Button _cancel = new() { Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
    private readonly Button _printerButton = new() { Text = SR.NTPrint_PrinterButton };
    private readonly Margins _minMargins;
    private PrinterSettings _printerSettings;
    private List<PaperSize> _sizes = [];
    private List<PaperSource> _sources = [];
    private bool _updating;

    internal NTPageSetupDialogForm(PageSetupDialog dialog, PageSettings pageSettings, PrinterSettings? printerSettings, bool metric)
    {
        _dialog = dialog;
        _metric = metric;
        _minMargins = dialog.MinMargins ?? new Margins(0, 0, 0, 0);
        _printerSettings = (PrinterSettings)(printerSettings ?? pageSettings.PrinterSettings).Clone();

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = SR.NTPrint_PageSetupTitle;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        _diagram = new NTPageDiagram { Bounds = new Rectangle(L(8), L(8), L(420), L(160)) };
        Controls.Add(_diagram);

        NTDialogGroup paper = new() { Text = SR.NTPrint_Paper };
        paper.SetBounds(L(8), L(174), L(420), L(80));
        paper.Controls.Add(new Label { Text = SR.NTPrint_SizeLabel, AutoSize = true, Location = new Point(L(10), L(26)) });
        _size.SetBounds(L(70), L(22), L(338), L(23));
        paper.Controls.Add(new Label { Text = SR.NTPrint_SourceLabel, AutoSize = true, Location = new Point(L(10), L(54)) });
        _source.SetBounds(L(70), L(50), L(338), L(23));
        paper.Controls.Add(_size);
        paper.Controls.Add(_source);
        paper.Enabled = dialog.AllowPaper;
        Controls.Add(paper);

        NTDialogGroup orientation = new() { Text = SR.NTPrint_Orientation };
        orientation.SetBounds(L(8), L(260), L(110), L(80));
        _portrait.Location = new Point(L(12), L(24));
        _landscape.Location = new Point(L(12), L(50));
        orientation.Controls.Add(_portrait);
        orientation.Controls.Add(_landscape);
        orientation.Enabled = dialog.AllowOrientation;
        Controls.Add(orientation);

        NTDialogGroup margins = new() { Text = metric ? SR.NTPrint_MarginsMillimeters : SR.NTPrint_MarginsInches };
        margins.SetBounds(L(126), L(260), L(302), L(80));
        AddMargin(margins, SR.NTPrint_MarginLeft, _left, L(10), L(22));
        AddMargin(margins, SR.NTPrint_MarginRight, _right, L(156), L(22));
        AddMargin(margins, SR.NTPrint_MarginTop, _top, L(10), L(50));
        AddMargin(margins, SR.NTPrint_MarginBottom, _bottom, L(156), L(50));
        margins.Enabled = dialog.AllowMargins;
        Controls.Add(margins);

        int y = L(350);
        int x = L(428);
        if (dialog.ShowHelp)
        {
            Button help = new() { Text = SR.NTDialog_Help };
            help.SetBounds(x - L(75), y, L(75), L(25));
            help.Click += (s, e) => _dialog.NTRaiseHelpRequest();
            Controls.Add(help);
            x -= L(81);
        }

        if (dialog.AllowPrinter && printerSettings is not null)
        {
            _printerButton.SetBounds(x - L(75), y, L(75), L(25));
            _printerButton.Click += (s, e) => ChoosePrinter();
            Controls.Add(_printerButton);
            x -= L(81);
        }

        _cancel.SetBounds(x - L(75), y, L(75), L(25));
        _ok.SetBounds(x - L(156), y, L(75), L(25));
        _ok.Click += (s, e) => DialogResult = DialogResult.OK;
        Controls.Add(_ok);
        Controls.Add(_cancel);
        AcceptButton = _ok;
        CancelButton = _cancel;
        ClientSize = new Size(L(436), y + L(33));
        ResumeLayout(false);

        LoadPrinter(pageSettings.PaperSize, pageSettings.PaperSource);
        (pageSettings.Landscape ? _landscape : _portrait).Checked = true;
        Margins initial = pageSettings.Margins ?? new Margins();
        SetMargin(_left, Math.Max(initial.Left, _minMargins.Left));
        SetMargin(_right, Math.Max(initial.Right, _minMargins.Right));
        SetMargin(_top, Math.Max(initial.Top, _minMargins.Top));
        SetMargin(_bottom, Math.Max(initial.Bottom, _minMargins.Bottom));

        // The margins cannot be smaller than MinMargins.
        _left.Minimum = ToBoxValue(_minMargins.Left);
        _right.Minimum = ToBoxValue(_minMargins.Right);
        _top.Minimum = ToBoxValue(_minMargins.Top);
        _bottom.Minimum = ToBoxValue(_minMargins.Bottom);

        _size.SelectedIndexChanged += (s, e) => UpdateDiagram();
        _portrait.CheckedChanged += (s, e) => UpdateDiagram();
        foreach (NumericUpDown box in new[] { _left, _right, _top, _bottom })
        {
            box.ValueChanged += (s, e) => UpdateDiagram();
        }

        UpdateDiagram();
        ActiveControl = _size;
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    // Test accessors.
    internal ComboBox NTPaperSize => _size;

    internal ComboBox NTPaperSource => _source;

    internal RadioButton NTPortrait => _portrait;

    internal RadioButton NTLandscape => _landscape;

    internal NumericUpDown NTLeft => _left;

    internal NumericUpDown NTRight => _right;

    internal NumericUpDown NTTop => _top;

    internal NumericUpDown NTBottom => _bottom;

    internal Button NTOkButton => _ok;

    internal Button NTPrinterButton => _printerButton;

    internal NTPageDiagram NTDiagram => _diagram;

    internal string NTPrinterName => _printerSettings.PrinterName;

    /// <summary>Copies the choices into the settings (after OK).</summary>
    internal void NTApply(PageSettings pageSettings, PrinterSettings? printerSettings)
    {
        if (printerSettings is not null)
        {
            printerSettings.PrinterName = _printerSettings.PrinterName;
            pageSettings.PrinterSettings = printerSettings;
        }

        if (_size.SelectedIndex >= 0)
        {
            pageSettings.PaperSize = _sizes[_size.SelectedIndex];
        }

        if (_source.SelectedIndex >= 0)
        {
            pageSettings.PaperSource = _sources[_source.SelectedIndex];
        }

        pageSettings.Landscape = _landscape.Checked;
        pageSettings.Margins = CurrentMargins;
    }

    /// <summary>The margins in hundredths of an inch.</summary>
    private Margins CurrentMargins => new(GetMargin(_left), GetMargin(_right), GetMargin(_top), GetMargin(_bottom));

    private void AddMargin(GroupBox group, string caption, NumericUpDown box, int x, int y)
    {
        group.Controls.Add(new Label { Text = caption, AutoSize = true, Location = new Point(x, y + L(4)) });
        box.SetBounds(x + L(64), y, L(64), L(23));
        box.DecimalPlaces = _metric ? 1 : 2;
        box.Increment = _metric ? 1m : 0.1m;
        box.Maximum = _metric ? 1000m : 40m;
        group.Controls.Add(box);
    }

    /// <summary>Sets a margin box from hundredths of an inch.</summary>
    private void SetMargin(NumericUpDown box, int hundredths) => box.Value = Math.Clamp(ToBoxValue(hundredths), box.Minimum, box.Maximum);

    /// <summary>Hundredths of an inch in the unit of the margin boxes (inches or millimeters).</summary>
    private decimal ToBoxValue(int hundredths) => _metric ? Math.Round(hundredths * 0.254m, 1) : hundredths / 100m;

    /// <summary>A margin box in hundredths of an inch.</summary>
    private int GetMargin(NumericUpDown box)
        => (int)Math.Round(_metric ? box.Value / 0.254m : box.Value * 100m, MidpointRounding.AwayFromZero);

    private void LoadPrinter(PaperSize? selectedSize, PaperSource? selectedSource)
    {
        _updating = true;
        try
        {
            NTPrinterInfo? printer = NTPrinterInfo.Find(_printerSettings.PrinterName);
            _sizes = printer is null ? [selectedSize ?? new PaperSize("Letter", 850, 1100)] : [.. printer.PaperSizes];
            _sources = printer is null ? [selectedSource ?? new PaperSource()] : [.. printer.PaperSources];
            _size.Items.Clear();
            foreach (PaperSize size in _sizes)
            {
                _size.Items.Add(size.PaperName);
            }

            _source.Items.Clear();
            foreach (PaperSource source in _sources)
            {
                _source.Items.Add(source.SourceName);
            }

            int sizeIndex = selectedSize is null ? -1 : _sizes.FindIndex(s => s.PaperName == selectedSize.PaperName);
            if (sizeIndex < 0 && printer is not null)
            {
                sizeIndex = _sizes.IndexOf(printer.GetDefaultPaperSize());
            }

            _size.SelectedIndex = _sizes.Count == 0 ? -1 : Math.Max(0, sizeIndex);
            int sourceIndex = selectedSource is null ? -1 : _sources.FindIndex(s => s.SourceName == selectedSource.SourceName);
            _source.SelectedIndex = _sources.Count == 0 ? -1 : Math.Max(0, sourceIndex);
        }
        finally
        {
            _updating = false;
        }
    }

    private void ChoosePrinter()
    {
        PaperSize? size = _size.SelectedIndex >= 0 ? _sizes[_size.SelectedIndex] : null;
        PageSettings page = new(_printerSettings) { Landscape = _landscape.Checked };
        if (size is not null)
        {
            page.PaperSize = size;
        }

        NTPrintDialogForm form = new(_dialog, _printerSettings, page, setupOnly: true);
        _dialog.NTShowSecondaryForm(form, this, result =>
        {
            using (form)
            {
                if (result != DialogResult.OK || IsDisposed)
                {
                    return;
                }

                PrinterSettings chosen = (PrinterSettings)_printerSettings.Clone();
                form.NTApply(chosen, page);
                _printerSettings = chosen;
                LoadPrinter(page.PaperSize, page.PaperSource);
                (page.Landscape ? _landscape : _portrait).Checked = true;
                UpdateDiagram();
            }
        });
    }

    private void UpdateDiagram()
    {
        if (_updating || _size.SelectedIndex < 0)
        {
            return;
        }

        PaperSize size = _sizes[_size.SelectedIndex];
        _diagram.SetPage(
            _landscape.Checked ? new Size(size.Height, size.Width) : new Size(size.Width, size.Height),
            CurrentMargins);
    }

    /// <summary>The page diagram: the page with its shadow, the margins (dotted) and lines of "text".</summary>
    internal sealed class NTPageDiagram : Control
    {
        private Size _page = new(850, 1100);
        private Margins _margins = new();

        public NTPageDiagram()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        internal Size PageSize => _page;

        internal Margins PageMargins => _margins;

        internal void SetPage(Size page, Margins margins)
        {
            _page = page;
            _margins = margins;
            Invalidate();
        }

        /// <summary>The rectangle of the page in the control.</summary>
        internal Rectangle PageRectangle
        {
            get
            {
                Rectangle area = ClientRectangle;
                area.Inflate(-8, -8);
                double scale = Math.Min(area.Width / (double)Math.Max(1, _page.Width), area.Height / (double)Math.Max(1, _page.Height));
                int w = Math.Max(1, (int)(_page.Width * scale));
                int h = Math.Max(1, (int)(_page.Height * scale));
                return new Rectangle(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(NTTheme.Get(KnownColor.Control));
            Rectangle page = PageRectangle;
            double scale = page.Width / (double)Math.Max(1, _page.Width);
            using (SolidBrush shadow = new(NTTheme.Get(KnownColor.ControlDark)))
            {
                g.FillRectangle(shadow, page.X + 3, page.Y + 3, page.Width, page.Height);
            }

            // The page is paper: white in both themes.
            g.FillRectangle(Brushes.White, page);
            g.DrawRectangle(Pens.Black, page.X, page.Y, page.Width - 1, page.Height - 1);

            Rectangle content = Rectangle.FromLTRB(
                page.X + (int)(_margins.Left * scale),
                page.Y + (int)(_margins.Top * scale),
                page.Right - (int)(_margins.Right * scale),
                page.Bottom - (int)(_margins.Bottom * scale));
            if (content.Width > 2 && content.Height > 2)
            {
                // Lines of text in the margin rectangle.
                using SolidBrush text = new(Color.FromArgb(160, 160, 160));
                int lineHeight = Math.Max(5, (int)(36 * scale));
                for (int y = content.Y + 2; y + 2 <= content.Bottom - 1; y += lineHeight)
                {
                    int width = content.Width - 4;
                    if ((y - content.Y) / lineHeight % 5 == 4)
                    {
                        width = width * 2 / 3;
                    }

                    g.FillRectangle(text, content.X + 2, y, Math.Max(1, width), Math.Max(2, lineHeight / 2));
                }

                using Pen dotted = new(Color.FromArgb(128, 128, 128)) { DashStyle = Drawing.Drawing2D.DashStyle.Dot };
                g.DrawRectangle(dotted, content.X, content.Y, content.Width - 1, content.Height - 1);
            }
        }
    }
}
