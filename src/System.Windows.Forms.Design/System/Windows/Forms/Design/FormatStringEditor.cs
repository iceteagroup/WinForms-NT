// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a format string (<see cref="DataGridViewCellStyle.Format"/>, <see cref="ListControl.FormatString"/>) in the
///  Format String dialog: a format type (no formatting, numeric, currency, date and time, scientific, custom), its
///  options (decimal places, a date and time format, the custom string) and a sample. WinForms-NT: written for this
///  assembly (Microsoft's is in System.Design).
/// </summary>
public sealed class FormatStringEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        using FormatStringDialog dialog = new(value as string ?? "");
        DialogResult result = await NTEditorAsync.ShowDialog(provider.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService, dialog, nonBlocking).ConfigureAwait(true);
        return result == DialogResult.OK ? dialog.Format : value;
    }
}

/// <summary>
///  The Format String dialog of <see cref="FormatStringEditor"/>. A list dialog: 420 by 300 at first, resizable down
///  to that size, with the lists anchored and a one-line label beside its field.
/// </summary>
internal sealed class FormatStringDialog : Form
{
    /// <summary>The format types, in the order the dialog lists them.</summary>
    public static IReadOnlyList<string> FormatTypes { get; } = ["No Formatting", "Numeric", "Currency", "Date Time", "Scientific", "Custom"];

    /// <summary>The date and time formats offered (standard format strings).</summary>
    public static IReadOnlyList<string> DateFormats { get; } = ["d", "D", "f", "F", "g", "G", "t", "T", "M", "Y"];

    private readonly ListBox _types;
    private readonly Label _sample;
    private readonly Label _detail;
    private readonly NumericUpDown _decimals;
    private readonly ListBox _dates;
    private readonly TextBox _custom;
    private bool _showing;
    private int _laidOutType = -1;

    public FormatStringDialog(string format)
    {
        const int M = NTEditorUI.Margin;
        const int Gap = NTEditorUI.Gap;
        const int TypeListWidth = 140;
        NTEditorUI.Dialog(this, "Format String Dialog", new Size(420, 300), sizable: true);

        int right = M + TypeListWidth + Gap;
        int rightWidth = ClientSize.Width - M - right;
        int listTop = M + NTEditorUI.LabelHeight + 2;
        int listBottom = ClientSize.Height - M - NTEditorUI.ButtonHeight - Gap;
        Label typeLabel = NTEditorUI.Label("Format type:", M, M, TypeListWidth);
        typeLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _types = new ListBox
        {
            Name = "formatType",
            Bounds = new Rectangle(M, listTop, TypeListWidth, listBottom - listTop),
            IntegralHeight = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
        };
        Label sampleLabel = NTEditorUI.Label("Sample:", right, M, rightWidth);
        sampleLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _sample = new Label
        {
            Name = "sample",
            Bounds = new Rectangle(right, listTop, rightWidth, NTEditorUI.FieldHeight),
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = ContentAlignment.MiddleLeft,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        // Beside a one-line field, or above the date list. ShowDetails places it.
        _detail = new Label { Name = "detail", AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        _decimals = new NumericUpDown { Name = "decimals", Minimum = 0, Maximum = 15, Value = 2 };
        _dates = new ListBox { Name = "dateFormats", IntegralHeight = false };
        _custom = new TextBox { Name = "custom" };
        Controls.AddRange([typeLabel, _types, sampleLabel, _sample, _detail, _decimals, _dates, _custom]);
        NTEditorUI.OkCancel(this);

        foreach (string type in FormatTypes)
        {
            _types.Items.Add(type);
        }

        foreach (string date in DateFormats)
        {
            _dates.Items.Add(date);
        }

        Format = format;
        _showing = true;
        try
        {
            int type = FormatTypeOf(format);
            _types.SelectedIndex = type;
            if (type is 1 or 2 or 4 && int.TryParse(format.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int places))
            {
                _decimals.Value = Math.Min(15, places);
            }

            _dates.SelectedItem = type == 3 ? format : "d";
            _custom.Text = type == 5 ? format : "";
        }
        finally
        {
            _showing = false;
        }

        _types.SelectedIndexChanged += (_, _) => Changed();
        _decimals.ValueChanged += (_, _) => Changed();
        _dates.SelectedIndexChanged += (_, _) => Changed();
        _custom.TextChanged += (_, _) => Changed();
        ShowDetails();
    }

    /// <summary>The format string chosen (read after OK).</summary>
    public string Format { get; private set; }

    /// <summary>The format type of a format string: its index in <see cref="FormatTypes"/>.</summary>
    public static int FormatTypeOf(string format) => format switch
    {
        "" => 0,
        ['N' or 'n', .. var d] when IsDigits(d) => 1,
        ['C' or 'c', .. var d] when IsDigits(d) => 2,
        ['E' or 'e', .. var d] when IsDigits(d) => 4,
        _ when DateFormats.Contains(format) => 3,
        _ => 5,
    };

    /// <summary>A sample of a format string: a number, or a date and time; "(not a valid format)" when it cannot format.</summary>
    public static string Sample(string format)
    {
        try
        {
            return FormatTypeOf(format) switch
            {
                0 => "-1234.5",
                3 => new DateTime(2026, 11, 17, 13, 45, 30).ToString(format, CultureInfo.CurrentCulture),
                5 => string.Format(CultureInfo.CurrentCulture, $"{{0:{format}}}", -1234.5678),
                _ => (-1234.5678).ToString(format, CultureInfo.CurrentCulture),
            };
        }
        catch (FormatException)
        {
            return "(not a valid format)";
        }
    }

    private static bool IsDigits(string text) => text.All(char.IsAsciiDigit);

    private void Changed()
    {
        if (_showing)
        {
            return;
        }

        Format = _types.SelectedIndex switch
        {
            1 => $"N{_decimals.Value}",
            2 => $"C{_decimals.Value}",
            3 => _dates.SelectedItem as string ?? "d",
            4 => $"E{_decimals.Value}",
            5 => _custom.Text,
            _ => "",
        };
        ShowDetails();
    }

    /// <summary>The options of the format type (decimal places, date formats, custom) and the sample.</summary>
    private void ShowDetails()
    {
        int type = _types.SelectedIndex;
        _decimals.Visible = type is 1 or 2 or 4;
        _dates.Visible = type == 3;
        _custom.Visible = type == 5;
        _detail.Text = type switch
        {
            1 or 2 or 4 => "Decimal places:",
            3 => "Type:",
            5 => "Format:",
            _ => "",
        };
        _detail.Visible = _detail.Text.Length > 0;
        _sample.Text = Sample(Format);
        // Typing in the field calls this too; moving the field on every keystroke would disturb the caret.
        if (_laidOutType != type)
        {
            _laidOutType = type;
            LayoutOptions();
        }
    }

    /// <summary>
    ///  Places the option of the format type. A one-line field (decimal places, the custom format) has its label on
    ///  the left, as high as the field; the date list has its label above it and grows with the dialog.
    /// </summary>
    private void LayoutOptions()
    {
        const int M = NTEditorUI.Margin;
        const int Gap = NTEditorUI.Gap;
        int right = _types.Right + Gap;
        int rightEdge = ClientSize.Width - M;
        int row = _sample.Bottom + Gap;
        int width = Math.Max(40, rightEdge - right);

        // Drop a previous anchor before assigning bounds, so a right or bottom anchor does not fight the new place.
        _detail.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _decimals.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _custom.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _dates.Anchor = AnchorStyles.Top | AnchorStyles.Left;

        if (_types.SelectedIndex == 3)
        {
            _detail.Bounds = new Rectangle(right, row, width, NTEditorUI.LabelHeight);
            _detail.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            int top = _detail.Bottom + 2;
            int bottom = ClientSize.Height - M - NTEditorUI.ButtonHeight - Gap;
            _dates.Bounds = new Rectangle(right, top, width, Math.Max(NTEditorUI.FieldHeight, bottom - top));
            _dates.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            return;
        }

        if (_types.SelectedIndex is 1 or 2 or 4 or 5)
        {
            int labelWidth = NTEditorUI.LabelWidthFor(0, _detail.Text);
            _detail.Bounds = new Rectangle(right, row, labelWidth, NTEditorUI.FieldHeight);
            int fieldLeft = _detail.Right + 4;
            int fieldWidth = _types.SelectedIndex == 5 ? Math.Max(40, rightEdge - fieldLeft) : 80;
            Control field = _types.SelectedIndex == 5 ? _custom : _decimals;
            field.Bounds = new Rectangle(fieldLeft, row, fieldWidth, NTEditorUI.FieldHeight);
            if (_types.SelectedIndex == 5)
            {
                field.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            }
        }
    }
}
