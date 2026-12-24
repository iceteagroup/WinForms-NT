// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Printing;

namespace System.Windows.Forms;

/// <summary>
///  The managed print dialog (the PrintDlg layout): the printer (name, properties, status, type, location, comment,
///  print to file), the print range (all, pages from/to, selection, current page) and the copies (number, collate).
///  In the setup mode (the "Printer..." button of the page setup dialog) only the printer part is shown.
/// </summary>
internal sealed class NTPrintDialogForm : Form
{
    private readonly CommonDialog _dialog;
    private readonly bool _setupOnly;
    private readonly string[] _printers;
    private readonly ComboBox _printer = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _properties = new() { Text = SR.NTPrint_PropertiesButton };
    private readonly Label _status = new() { AutoEllipsis = true };
    private readonly Label _type = new() { AutoEllipsis = true };
    private readonly Label _where = new() { AutoEllipsis = true };
    private readonly Label _comment = new() { AutoEllipsis = true };
    private readonly CheckBox _printToFile = new() { Text = SR.NTPrint_PrintToFile, AutoSize = true };
    private readonly RadioButton _all = new() { Text = SR.NTPrint_RangeAll, AutoSize = true };
    private readonly RadioButton _pages = new() { Text = SR.NTPrint_RangePages, AutoSize = true };
    private readonly RadioButton _selection = new() { Text = SR.NTPrint_RangeSelection, AutoSize = true };
    private readonly RadioButton _currentPage = new() { Text = SR.NTPrint_RangeCurrentPage, AutoSize = true };
    private readonly NumericUpDown _from = new();
    private readonly NumericUpDown _to = new();
    private readonly NumericUpDown _copies = new() { Minimum = 1 };
    private readonly CheckBox _collate = new() { Text = SR.NTPrint_Collate, AutoSize = true };
    private readonly Panel _collateImage = new();
    private readonly Button _ok = new();
    private readonly Button _cancel = new() { Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
    private readonly PageSettings _pageSettings;
    private Duplex _duplex;

    internal NTPrintDialogForm(CommonDialog dialog, PrinterSettings printerSettings, PageSettings pageSettings, bool setupOnly)
    {
        _dialog = dialog;
        _setupOnly = setupOnly;
        _pageSettings = (PageSettings)pageSettings.Clone();
        _duplex = printerSettings.Duplex;
        PrintDialog? printDialog = dialog as PrintDialog;

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = setupOnly ? SR.NTPrint_PrintSetupTitle : SR.NTPrint_PrintTitle;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        // Printer.
        NTDialogGroup printerGroup = new() { Text = SR.NTPrint_Printer };
        printerGroup.SetBounds(L(8), L(8), L(420), L(130));
        printerGroup.Controls.Add(new Label { Text = SR.NTPrint_NameLabel, AutoSize = true, Location = new Point(L(10), L(25)) });
        _printer.SetBounds(L(80), L(21), L(226), L(23));
        _properties.SetBounds(L(316), L(20), L(94), L(25));
        printerGroup.Controls.Add(_printer);
        printerGroup.Controls.Add(_properties);
        AddInfo(printerGroup, SR.NTPrint_StatusLabel, _status, L(52));
        AddInfo(printerGroup, SR.NTPrint_TypeLabel, _type, L(70));
        AddInfo(printerGroup, SR.NTPrint_WhereLabel, _where, L(88));
        AddInfo(printerGroup, SR.NTPrint_CommentLabel, _comment, L(106));
        // The values start after the longest (translated) caption.
        int valueX = Math.Max(L(80), printerGroup.Controls.OfType<Label>().Where(l => l.AutoSize).Max(l => l.Left + l.PreferredSize.Width) + L(6));
        foreach (Label value in new[] { _status, _type, _where, _comment })
        {
            value.SetBounds(valueX, value.Top, L(306) - valueX, value.Height);
        }

        // Right-aligned in the group: its (translated) text can be longer than the English one; the comment ends before it.
        int printToFileX = Math.Min(L(316), L(412) - _printToFile.PreferredSize.Width);
        _printToFile.Location = new Point(printToFileX, L(104));
        _comment.Width = Math.Max(L(40), printToFileX - L(8) - _comment.Left);
        printerGroup.Controls.Add(_printToFile);
        Controls.Add(printerGroup);

        _printers = [.. PrinterSettings.InstalledPrinters.Cast<string>()];
        foreach (string name in _printers)
        {
            _printer.Items.Add(name);
        }

        string current = NTPrinterInfo.Find(printerSettings.PrinterName)?.Name ?? printerSettings.PrinterName;
        _printer.SelectedIndex = Array.FindIndex(_printers, p => string.Equals(p, current, StringComparison.OrdinalIgnoreCase));
        if (_printer.SelectedIndex < 0 && _printers.Length > 0)
        {
            _printer.SelectedIndex = 0;
        }

        _printer.SelectedIndexChanged += (s, e) => UpdatePrinter();
        _properties.Click += (s, e) => ShowProperties();
        _printToFile.Checked = printerSettings.PrintToFile;
        _printToFile.Visible = printDialog?.AllowPrintToFile ?? false;

        int bottom = L(146);
        if (!setupOnly && printDialog is not null)
        {
            // Print range.
            NTDialogGroup range = new() { Text = SR.NTPrint_PrintRange };
            range.SetBounds(L(8), L(146), L(230), L(110));
            _all.Location = new Point(L(12), L(22));
            _pages.Location = new Point(L(12), L(48));
            Label fromLabel = new() { Text = SR.NTPrint_From, AutoSize = true, Location = new Point(L(74), L(50)) };
            _from.SetBounds(L(108), L(46), L(48), L(23));
            Label toLabel = new() { Text = SR.NTPrint_To, AutoSize = true, Location = new Point(L(162), L(50)) };
            _to.SetBounds(L(180), L(46), L(48), L(23));
            _selection.Location = new Point(L(12), L(76));
            _currentPage.Location = new Point(L(110), L(76));
            range.Controls.AddRange(_all, _pages, fromLabel, _from, toLabel, _to, _selection, _currentPage);
            Controls.Add(range);

            int min = Math.Max(0, printerSettings.MinimumPage);
            int max = Math.Max(min, printerSettings.MaximumPage);
            _from.Minimum = _to.Minimum = min;
            _from.Maximum = _to.Maximum = max;
            _from.Value = Math.Clamp(Math.Max(1, printerSettings.FromPage), min, max);
            _to.Value = Math.Clamp(Math.Max(1, printerSettings.ToPage), min, max);
            _pages.Enabled = _from.Enabled = _to.Enabled = fromLabel.Enabled = toLabel.Enabled = printDialog.AllowSomePages;
            _selection.Enabled = printDialog.AllowSelection;
            _currentPage.Enabled = printDialog.AllowCurrentPage;
            RadioButton checkedRange = printerSettings.PrintRange switch
            {
                PrintRange.SomePages when printDialog.AllowSomePages => _pages,
                PrintRange.Selection when printDialog.AllowSelection => _selection,
                PrintRange.CurrentPage when printDialog.AllowCurrentPage => _currentPage,
                _ => _all,
            };
            checkedRange.Checked = true;
            _from.ValueChanged += (s, e) => _pages.Checked = true;
            _to.ValueChanged += (s, e) => _pages.Checked = true;

            // Copies.
            NTDialogGroup copies = new() { Text = SR.NTPrint_Copies };
            copies.SetBounds(L(246), L(146), L(182), L(110));
            copies.Controls.Add(new Label { Text = SR.NTPrint_NumberOfCopies, AutoSize = true, Location = new Point(L(10), L(26)) });
            _copies.SetBounds(L(120), L(22), L(52), L(23));
            _collateImage.SetBounds(L(8), L(52), L(86), L(46));
            _collateImage.Paint += PaintCollate;
            _collate.Location = new Point(L(104), L(66));
            _collate.Checked = printerSettings.Collate;
            _collate.CheckedChanged += (s, e) => _collateImage.Invalidate();
            _copies.ValueChanged += (s, e) => UpdateCollate();
            copies.Controls.AddRange(_copies, _collateImage, _collate);
            Controls.Add(copies);
            _copies.Tag = (int)Math.Max((short)1, printerSettings.Copies);
            bottom = L(264);
        }

        // Buttons.
        _ok.Text = setupOnly || printDialog is { UseEXDialog: false } ? SR.NTDialog_OK : SR.NTPrint_PrintButton;
        _ok.Click += (s, e) => DialogResult = DialogResult.OK;
        int x = L(428);
        if (printDialog is { ShowHelp: true })
        {
            Button help = new() { Text = SR.NTDialog_Help };
            help.SetBounds(x - L(75), bottom, L(75), L(25));
            help.Click += (s, e) => _dialog.NTRaiseHelpRequest();
            Controls.Add(help);
            x -= L(81);
        }

        _cancel.SetBounds(x - L(75), bottom, L(75), L(25));
        _ok.SetBounds(x - L(156), bottom, L(75), L(25));
        Controls.Add(_ok);
        Controls.Add(_cancel);
        AcceptButton = _ok;
        CancelButton = _cancel;
        ClientSize = new Size(L(436), bottom + L(33));
        ResumeLayout(false);

        UpdatePrinter();
        if (_copies.Tag is int initialCopies)
        {
            _copies.Value = Math.Clamp(initialCopies, _copies.Minimum, _copies.Maximum);
        }

        UpdateCollate();
        ActiveControl = _printer;
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    // Test accessors.
    internal ComboBox NTPrinter => _printer;

    internal Button NTPropertiesButton => _properties;

    internal Label NTStatus => _status;

    internal Label NTComment => _comment;

    internal CheckBox NTPrintToFile => _printToFile;

    internal RadioButton NTAllPages => _all;

    internal RadioButton NTSomePages => _pages;

    internal RadioButton NTSelection => _selection;

    internal RadioButton NTCurrentPage => _currentPage;

    internal NumericUpDown NTFromPage => _from;

    internal NumericUpDown NTToPage => _to;

    internal NumericUpDown NTCopies => _copies;

    internal CheckBox NTCollate => _collate;

    internal Button NTOkButton => _ok;

    internal Button NTCancelButton => _cancel;

    internal PageSettings NTPageSettings => _pageSettings;

    /// <summary>The selected printer name.</summary>
    internal string? NTSelectedPrinter => _printer.SelectedItem as string;

    /// <summary>Copies the choices into the settings (after OK).</summary>
    internal void NTApply(PrinterSettings printerSettings, PageSettings? pageSettings)
    {
        if (NTSelectedPrinter is { } printer)
        {
            printerSettings.PrinterName = printer;
        }

        printerSettings.PrintToFile = _printToFile.Visible && _printToFile.Checked;
        printerSettings.Duplex = _duplex;
        if (pageSettings is not null)
        {
            pageSettings.PrinterSettings = printerSettings;
            pageSettings.PaperSize = _pageSettings.PaperSize;
            pageSettings.PaperSource = _pageSettings.PaperSource;
            pageSettings.Landscape = _pageSettings.Landscape;
            pageSettings.Color = _pageSettings.Color;
            pageSettings.PrinterResolution = _pageSettings.PrinterResolution;
        }

        if (_setupOnly || _dialog is not PrintDialog printDialog)
        {
            return;
        }

        printerSettings.Copies = (short)_copies.Value;
        printerSettings.Collate = _collate.Checked;
        printerSettings.PrintRange = _pages.Checked ? PrintRange.SomePages
            : _selection.Checked ? PrintRange.Selection
            : _currentPage.Checked ? PrintRange.CurrentPage
            : PrintRange.AllPages;
        if (printDialog.AllowSomePages)
        {
            printerSettings.FromPage = (int)_from.Value;
            printerSettings.ToPage = (int)_to.Value;
        }
    }

    private static void AddInfo(GroupBox group, string caption, Label value, int y)
    {
        group.Controls.Add(new Label { Text = caption, AutoSize = true, Location = new Point(10 * group.DeviceDpi / 96, y) });
        value.SetBounds(80 * group.DeviceDpi / 96, y, 226 * group.DeviceDpi / 96, 16 * group.DeviceDpi / 96);
        group.Controls.Add(value);
    }

    private NTPrinterInfo? SelectedDescription => NTPrinterInfo.Find(NTSelectedPrinter);

    private void UpdatePrinter()
    {
        NTPrinterInfo? printer = SelectedDescription;
        _status.Text = printer?.Status ?? "";
        _type.Text = printer is null ? "" : printer.Type;
        _where.Text = printer?.Location ?? "";
        _comment.Text = printer?.Comment ?? "";
        _properties.Enabled = printer is not null;

        // The paper of the page settings must exist on the new printer.
        if (printer is not null)
        {
            _pageSettings.PrinterSettings = new PrinterSettings { PrinterName = printer.Name };
            if (!printer.PaperSizes.Any(p => p.PaperName == _pageSettings.PaperSize.PaperName))
            {
                _pageSettings.PaperSize = printer.GetDefaultPaperSize();
            }

            if (!printer.CanDuplex)
            {
                _duplex = Duplex.Simplex;
            }
        }

        int maxCopies = Math.Max(1, printer?.MaximumCopies ?? 1);
        _copies.Maximum = maxCopies;
        _copies.Enabled = maxCopies > 1;
        UpdateCollate();
    }

    private void UpdateCollate()
    {
        _collate.Enabled = _copies.Value > 1;
        _collateImage.Invalidate();
    }

    private void ShowProperties()
    {
        if (SelectedDescription is not { } printer)
        {
            return;
        }

        NTPrinterPropertiesForm form = new(printer, _pageSettings, _duplex);
        _dialog.NTShowSecondaryForm(form, this, result =>
        {
            using (form)
            {
                if (result == DialogResult.OK)
                {
                    _duplex = form.NTApply(_pageSettings);
                }
            }
        });
    }

    /// <summary>
    ///  The collate picture: two copies of pages 1-2-3 (collated: two stacks 1-2-3; not collated: three stacks of
    ///  two equal pages), each stack fanned to the right with the page numbers in the visible strips.
    /// </summary>
    private void PaintCollate(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color paper = NTTheme.Get(KnownColor.Window);
        Color ink = NTTheme.Get(_collate.Enabled ? KnownColor.WindowText : KnownColor.GrayText);
        using SolidBrush paperBrush = new(paper);
        using Pen pen = new(ink);
        using Font font = new(Font.FontFamily, 6.5f);
        int w = L(13);
        int h = L(18);
        int step = L(9);
        int[][] stacks = _collate.Checked ? [[1, 2, 3], [1, 2, 3]] : [[1, 1], [2, 2], [3, 3]];
        int x = L(2);
        foreach (int[] stack in stacks)
        {
            for (int i = 0; i < stack.Length; i++)
            {
                Rectangle r = new(x + i * step, L(6) + i * L(3), w, h);
                g.FillRectangle(paperBrush, r);
                g.DrawRectangle(pen, r);
                Rectangle number = new(r.X + 1, r.Y + 1, step - 1, h - 2);
                TextRenderer.DrawText(g, stack[i].ToString(Globalization.CultureInfo.CurrentCulture), font, number, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            x += (stack.Length - 1) * step + w + L(6);
        }
    }
}
