// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  The printer properties of the print dialog (the driver's document properties on Windows): paper size and source,
///  orientation, print quality, two-sided printing and color, from the capabilities of the printing backend.
/// </summary>
internal sealed class NTPrinterPropertiesForm : Form
{
    private readonly NTPrinterInfo _printer;
    private readonly ComboBox _size = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly RadioButton _portrait = new() { Text = SR.NTPrint_Portrait, AutoSize = true };
    private readonly RadioButton _landscape = new() { Text = SR.NTPrint_Landscape, AutoSize = true };
    private readonly ComboBox _quality = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _duplex = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _color = new() { Text = SR.NTPrint_Color, AutoSize = true };
    private readonly IList<PaperSize> _sizes;
    private readonly IList<PaperSource> _sources;
    private readonly IList<int> _resolutions;

    internal NTPrinterPropertiesForm(NTPrinterInfo printer, PageSettings pageSettings, Duplex duplex)
    {
        _printer = printer;
        _sizes = printer.PaperSizes;
        _sources = printer.PaperSources;
        _resolutions = printer.Resolutions;

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = string.Format(CultureInfo.CurrentCulture, SR.NTPrint_PropertiesTitle, printer.Name);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        NTDialogGroup paper = new() { Text = SR.NTPrint_Paper };
        paper.SetBounds(L(8), L(8), L(340), L(80));
        AddRow(paper, SR.NTPrint_SizeLabel, _size, L(22));
        AddRow(paper, SR.NTPrint_SourceLabel, _source, L(50));
        Controls.Add(paper);

        NTDialogGroup orientation = new() { Text = SR.NTPrint_Orientation };
        orientation.SetBounds(L(8), L(94), L(120), L(76));
        _portrait.Location = new Point(L(12), L(22));
        _landscape.Location = new Point(L(12), L(46));
        orientation.Controls.Add(_portrait);
        orientation.Controls.Add(_landscape);
        Controls.Add(orientation);

        NTDialogGroup output = new() { Text = SR.NTPrint_Output };
        output.SetBounds(L(136), L(94), L(212), L(104));
        AddRow(output, SR.NTPrint_QualityLabel, _quality, L(22), L(84), L(118));
        AddRow(output, SR.NTPrint_TwoSidedLabel, _duplex, L(50), L(84), L(118));
        _color.Location = new Point(L(10), L(78));
        output.Controls.Add(_color);
        Controls.Add(output);

        foreach (PaperSize size in _sizes)
        {
            _size.Items.Add(size.PaperName);
        }

        int sizeIndex = IndexOf(_sizes, s => s.PaperName == pageSettings.PaperSize.PaperName);
        _size.SelectedIndex = sizeIndex >= 0 ? sizeIndex : Math.Min(0, _sizes.Count - 1);
        foreach (PaperSource source in _sources)
        {
            _source.Items.Add(source.SourceName);
        }

        int sourceIndex = IndexOf(_sources, s => s.SourceName == pageSettings.PaperSource.SourceName);
        _source.SelectedIndex = sourceIndex >= 0 ? sourceIndex : Math.Min(0, _sources.Count - 1);
        (pageSettings.Landscape ? _landscape : _portrait).Checked = true;

        foreach (int dpi in _resolutions)
        {
            _quality.Items.Add(string.Create(CultureInfo.CurrentCulture, $"{dpi} {SR.NTPrint_Dpi}"));
        }

        PrinterResolution resolution = pageSettings.PrinterResolution;
        int qualityIndex = _resolutions.IndexOf(resolution.Kind == PrinterResolutionKind.Custom ? resolution.X : printer.DefaultResolution);
        _quality.SelectedIndex = qualityIndex >= 0 ? qualityIndex : Math.Min(0, _resolutions.Count - 1);

        _duplex.Items.AddRange(SR.NTPrint_DuplexNone, SR.NTPrint_DuplexLongEdge, SR.NTPrint_DuplexShortEdge);
        _duplex.SelectedIndex = duplex switch { Duplex.Vertical => 1, Duplex.Horizontal => 2, _ => 0 };
        _duplex.Enabled = printer.CanDuplex;
        _color.Checked = pageSettings.Color && printer.SupportsColor;
        _color.Enabled = printer.SupportsColor;

        Button ok = new() { Text = SR.NTDialog_OK, DialogResult = DialogResult.OK };
        Button cancel = new() { Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
        ok.SetBounds(L(192), L(206), L(75), L(25));
        cancel.SetBounds(L(273), L(206), L(75), L(25));
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        ClientSize = new Size(L(356), L(239));
        ResumeLayout(false);
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    internal ComboBox NTPaperSize => _size;

    internal RadioButton NTLandscape => _landscape;

    /// <summary>Copies the choices into <paramref name="pageSettings"/> and returns the duplex choice.</summary>
    internal Duplex NTApply(PageSettings pageSettings)
    {
        if (_size.SelectedIndex >= 0)
        {
            pageSettings.PaperSize = _sizes[_size.SelectedIndex];
        }

        if (_source.SelectedIndex >= 0)
        {
            pageSettings.PaperSource = _sources[_source.SelectedIndex];
        }

        pageSettings.Landscape = _landscape.Checked;
        if (_quality.SelectedIndex >= 0)
        {
            int dpi = _resolutions[_quality.SelectedIndex];
            pageSettings.PrinterResolution = new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = dpi, Y = dpi };
        }

        pageSettings.Color = _color.Checked;
        return !_printer.CanDuplex ? Duplex.Simplex : _duplex.SelectedIndex switch
        {
            1 => Duplex.Vertical,
            2 => Duplex.Horizontal,
            _ => Duplex.Simplex,
        };
    }

    private static int IndexOf<T>(IList<T> list, Func<T, bool> match)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (match(list[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private void AddRow(GroupBox group, string caption, ComboBox box, int y, int x = -1, int width = -1)
    {
        group.Controls.Add(new Label { Text = caption, AutoSize = true, Location = new Point(L(10), y + L(4)) });
        box.SetBounds(x < 0 ? L(70) : x, y, width < 0 ? L(260) : width, L(23));
        group.Controls.Add(box);
    }
}
