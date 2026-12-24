// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Text;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  The managed ChooseFont dialog: font, style and size (each a text box over a list), the effects (strikeout,
///  underline, color), the sample and the script; and the weight, letter spacing and line height of the font, which the
///  dialog of Windows does not have ("Default" leaves one to the font itself).
/// </summary>
internal sealed class NTFontDialogForm : Form
{
    private static readonly int[] s_sizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    // The color and style names come from the resources (the current UI culture).
    private static (string Name, Color Color)[] StandardColors =>
    [
        (SR.NTFontDialog_ColorBlack, Color.FromArgb(0, 0, 0)), (SR.NTFontDialog_ColorMaroon, Color.FromArgb(128, 0, 0)), (SR.NTFontDialog_ColorGreen, Color.FromArgb(0, 128, 0)),
        (SR.NTFontDialog_ColorOlive, Color.FromArgb(128, 128, 0)), (SR.NTFontDialog_ColorNavy, Color.FromArgb(0, 0, 128)), (SR.NTFontDialog_ColorPurple, Color.FromArgb(128, 0, 128)),
        (SR.NTFontDialog_ColorTeal, Color.FromArgb(0, 128, 128)), (SR.NTFontDialog_ColorGray, Color.FromArgb(128, 128, 128)), (SR.NTFontDialog_ColorSilver, Color.FromArgb(192, 192, 192)),
        (SR.NTFontDialog_ColorRed, Color.FromArgb(255, 0, 0)), (SR.NTFontDialog_ColorLime, Color.FromArgb(0, 255, 0)), (SR.NTFontDialog_ColorYellow, Color.FromArgb(255, 255, 0)),
        (SR.NTFontDialog_ColorBlue, Color.FromArgb(0, 0, 255)), (SR.NTFontDialog_ColorFuchsia, Color.FromArgb(255, 0, 255)), (SR.NTFontDialog_ColorAqua, Color.FromArgb(0, 255, 255)),
        (SR.NTFontDialog_ColorWhite, Color.FromArgb(255, 255, 255)),
    ];

    private static (string Name, FontStyle Style)[] StandardStyles =>
    [
        (SR.NTFontDialog_StyleRegular, FontStyle.Regular), (SR.NTFontDialog_StyleItalic, FontStyle.Italic), (SR.NTFontDialog_StyleBold, FontStyle.Bold), (SR.NTFontDialog_StyleBoldItalic, FontStyle.Bold | FontStyle.Italic),
    ];

    private readonly FontDialog _dialog;
    private readonly Font _initialFont;
    private readonly string _initialSize;
    private readonly List<FontFamily> _families = [];
    private readonly TextBox _familyBox = new();
    private readonly ListBox _familyList = new() { IntegralHeight = false };
    private readonly TextBox _styleBox = new();
    private readonly ListBox _styleList = new() { IntegralHeight = false };
    private readonly TextBox _sizeBox = new();
    private readonly ListBox _sizeList = new() { IntegralHeight = false };
    private readonly Button _ok = new() { Text = SR.NTDialog_OK };
    private readonly Button _cancel = new() { Text = SR.NTDialog_Cancel, DialogResult = DialogResult.Cancel };
    private readonly Button? _apply;
    private readonly Button? _help;
    private readonly GroupBox? _effects;
    private readonly CheckBox? _strikeout;
    private readonly CheckBox? _underline;
    private readonly ComboBox? _colorBox;
    private readonly GroupBox _sampleGroup = new NTDialogGroup() { Text = SR.NTFontDialog_Sample };
    private readonly Panel _sample = new();
    private readonly ComboBox _script = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Panel _settings = new();
    private readonly ComboBox _weightBox;
    private readonly ComboBox _spacingBox;
    private readonly ComboBox _lineHeightBox;
    private readonly string _initialSpacing;
    private readonly string _initialLineHeight;
    private bool _bold;
    private readonly Label _familyLabel;
    private readonly Label _styleLabel;
    private readonly Label _sizeLabel;
    private readonly Label _scriptLabel;
    private readonly Dictionary<Control, Rectangle> _placed = [];
    private Size _baseClient;
    private bool _compact;
    private bool _arranging;
    private Color _color;
    private bool _syncing;

    internal NTFontDialogForm(FontDialog dialog, Font font, Color color)
    {
        _dialog = dialog;
        _initialFont = font;
        _initialSize = Math.Round(font.SizeInPoints, 1).ToString(CultureInfo.CurrentCulture);
        _color = color;

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = SR.NTFontDialog_Title;
        AutoScaleMode = AutoScaleMode.None;
        // A list dialog: sizable down to this first size. The lists grow; the buttons stay at the bottom right, as in
        // the Font dialog of Windows.
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(L(444), L(341 + SettingsHeight));

        _familyLabel = AddColumn(SR.NTFontDialog_FontLabel, _familyBox, _familyList, L(12), L(212));
        _styleLabel = AddColumn(SR.NTFontDialog_StyleLabel, _styleBox, _styleList, L(234), L(128));
        _sizeLabel = AddColumn(SR.NTFontDialog_SizeLabel, _sizeBox, _sizeList, L(372), L(60));

        // The buttons in a row at the bottom right, left to right OK, Cancel, Apply and Help.
        int buttonX = L(432);
        int buttonY = L(306 + SettingsHeight);
        void PlaceButton(Button button)
        {
            buttonX -= L(75);
            button.SetBounds(buttonX, buttonY, L(75), L(23));
            buttonX -= L(6);
        }

        _ok.Click += (s, e) => Accept();
        Controls.Add(_ok);
        Controls.Add(_cancel);
        if (dialog.ShowApply)
        {
            _apply = new Button { Text = SR.NTDialog_Apply };
            _apply.Click += (s, e) =>
            {
                if (TryGetFont(out Font? chosen))
                {
                    _dialog.NTApply(chosen, _color);
                }
            };
            Controls.Add(_apply);
        }

        if (dialog.ShowHelp)
        {
            _help = new Button { Text = SR.NTDialog_Help };
            _help.Click += (s, e) => _dialog.NTRaiseHelpRequest();
            Controls.Add(_help);
        }

        foreach (Button? button in new[] { _help, _apply, _cancel, _ok })
        {
            if (button is not null)
            {
                PlaceButton(button);
            }
        }

        if (dialog.ShowEffects)
        {
            _effects = new NTDialogGroup { Text = SR.NTFontDialog_Effects };
            _effects.SetBounds(L(12), L(172), L(212), dialog.ShowColor ? L(122) : L(74));
            _strikeout = new CheckBox { Text = SR.NTFontDialog_Strikeout, AutoSize = true, Location = new Point(L(10), L(22)), Checked = font.Strikeout };
            _underline = new CheckBox { Text = SR.NTFontDialog_Underline, AutoSize = true, Location = new Point(L(10), L(46)), Checked = font.Underline };
            _strikeout.CheckedChanged += (s, e) => _sample.Invalidate();
            _underline.CheckedChanged += (s, e) => _sample.Invalidate();
            _effects.Controls.Add(_strikeout);
            _effects.Controls.Add(_underline);
            if (dialog.ShowColor)
            {
                Label colorLabel = new() { Text = SR.NTFontDialog_ColorLabel, AutoSize = true, Location = new Point(L(10), L(70)) };
                _colorBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed };
                _colorBox.SetBounds(L(10), L(88), L(192), L(23));
                foreach ((string name, _) in StandardColors)
                {
                    _colorBox.Items.Add(name);
                }

                int index = Array.FindIndex(StandardColors, c => c.Color.ToArgb() == Color.FromArgb(color.R, color.G, color.B).ToArgb());
                if (index < 0)
                {
                    _colorBox.Items.Add(SR.NTFontDialog_ColorCustom);
                    index = _colorBox.Items.Count - 1;
                }

                _colorBox.SelectedIndex = index;
                _colorBox.DrawItem += DrawColorItem;
                _colorBox.SelectedIndexChanged += (s, e) =>
                {
                    if (_colorBox.SelectedIndex >= 0 && _colorBox.SelectedIndex < StandardColors.Length)
                    {
                        _color = StandardColors[_colorBox.SelectedIndex].Color;
                        _sample.Invalidate();
                    }
                };
                _effects.Controls.Add(colorLabel);
                _effects.Controls.Add(_colorBox);
            }

            Controls.Add(_effects);
        }

        // With the effects, the sample and the script sit under the style and size columns.
        int sampleX = dialog.ShowEffects ? L(234) : L(12);
        int sampleWidth = dialog.ShowEffects ? L(198) : L(172);
        _sampleGroup.SetBounds(sampleX, L(172), sampleWidth, L(74));
        _sample.SetBounds(L(8), L(20), sampleWidth - L(16), L(46));
        _sample.Paint += PaintSample;
        _sampleGroup.Controls.Add(_sample);
        Controls.Add(_sampleGroup);

        Label scriptLabel = new() { Text = SR.NTFontDialog_ScriptLabel, AutoSize = true, Location = new Point(sampleX, L(252)) };
        _scriptLabel = scriptLabel;
        _script.SetBounds(sampleX, L(270), sampleWidth, L(23));
        _script.Items.Add(SR.NTFontDialog_ScriptWestern);
        _script.SelectedIndex = 0;
        _script.Enabled = dialog.AllowScriptChange;
        Controls.Add(scriptLabel);
        Controls.Add(_script);

        // The settings in a row of their own under all that, in three equal columns.
        _weightBox = AddSetting(SR.NTFontDialog_WeightLabel, "100", "200", "300", "400", "500", "600", "700", "800", "900");
        _spacingBox = AddSetting(SR.NTFontDialog_LetterSpacingLabel, [.. new[] { -1f, -0.5f, 0.5f, 1f, 1.5f, 2f, 3f }.Select(NumberText)]);
        _lineHeightBox = AddSetting(SR.NTFontDialog_LineHeightLabel, [.. new[] { 1f, 1.15f, 1.5f, 2f, 2.5f, 3f }.Select(NumberText)]);
        _weightBox.Text = font.ShouldSerializeWeight() ? font.Weight.ToString(CultureInfo.CurrentCulture) : SR.NTFontDialog_Default;
        _initialSpacing = _spacingBox.Text = font.ShouldSerializeLetterSpacing() ? NumberText(SpacingInPoints(font)) : SR.NTFontDialog_Default;
        _initialLineHeight = _lineHeightBox.Text = font.ShouldSerializeLineHeight() ? NumberText(font.LineHeight) : SR.NTFontDialog_Default;
        _settings.SetBounds(L(12), L(300), L(420), L(SettingsHeight - 7));
        ArrangeSettings();
        Controls.Add(_settings);

        AcceptButton = _ok;
        CancelButton = _cancel;
        ResumeLayout(false);

        FillFamilies();
        foreach (int size in s_sizes)
        {
            if ((dialog.MinSize <= 0 || size >= dialog.MinSize) && (dialog.MaxSize <= 0 || size <= dialog.MaxSize))
            {
                _sizeList.Items.Add(size.ToString(CultureInfo.CurrentCulture));
            }
        }

        _familyList.SelectedIndexChanged += (s, e) =>
        {
            if (!_syncing && _familyList.SelectedIndex >= 0)
            {
                Sync(_familyBox, _familyList);
                FillStyles();
            }
        };
        _styleList.SelectedIndexChanged += (s, e) => Sync(_styleBox, _styleList);
        _sizeList.SelectedIndexChanged += (s, e) => Sync(_sizeBox, _sizeList);
        _familyBox.TextChanged += (s, e) => FindInList(_familyBox, _familyList);
        _styleBox.TextChanged += (s, e) => FindInList(_styleBox, _styleList);
        _sizeBox.TextChanged += (s, e) => FindInList(_sizeBox, _sizeList);

        // The initial font.
        string family = font.FontFamily.Name;
        int familyIndex = _families.FindIndex(f => string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase));
        if (familyIndex < 0 && NTFonts.Substitute(font) is { } substitute && !ReferenceEquals(substitute, font))
        {
            familyIndex = _families.FindIndex(f => string.Equals(f.Name, substitute.FontFamily.Name, StringComparison.OrdinalIgnoreCase));
        }

        if (familyIndex >= 0)
        {
            _familyList.SelectedIndex = familyIndex;
        }
        else
        {
            _familyBox.Text = family;
            FillStyles();
        }

        FontStyle style = font.Style & (FontStyle.Bold | FontStyle.Italic);
        _bold = font.Bold;
        _styleBox.Text = StandardStyles.First(s => s.Style == style).Name;
        _styleBox.TextChanged += (s, e) =>
        {
            // A weight wins over the style: choosing bold, or not bold, leaves the weight to the style again.
            if (SelectedStyle is { } chosen && chosen.HasFlag(FontStyle.Bold) != _bold)
            {
                _bold = !_bold;
                _weightBox.Text = SR.NTFontDialog_Default;
            }
        };
        _sizeBox.Text = _initialSize;

        ActiveControl = _familyBox;
        Rectangle workingArea = NTDialogs.GetWorkingArea(_dialog.NTOwnerControl);
        if (Width > workingArea.Width)
        {
            // The phone stack is not the column layout Arrange grows, so the dialog stays fixed.
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ApplyCompactLayout(workingArea);
        }

        PlaceDialog();
        _baseClient = ClientSize;
        RememberBounds();
        MinimumSize = Size;
        if (_compact)
        {
            SizeGripStyle = SizeGripStyle.Hide;
        }
        else
        {
            SizeGripStyle = NTDialogs.SizeGrip;
            Resize += (_, _) => Arrange();
        }
    }

    /// <summary>Where each control sits at the dialog's first size, so a later resize can add to those places.</summary>
    private void RememberBounds()
    {
        foreach (Control? control in new Control?[]
        {
            _familyLabel, _familyBox, _familyList, _styleLabel, _styleBox, _styleList, _sizeLabel, _sizeBox, _sizeList,
            _ok, _cancel, _apply, _help, _effects, _colorBox, _sampleGroup, _scriptLabel, _script, _settings,
        })
        {
            if (control is not null)
            {
                _placed[control] = control.Bounds;
            }
        }
    }

    /// <summary>
    ///  Extra width goes to the font column (and the effects under it). Extra height goes to the three lists, and
    ///  everything below them moves down. The first size is unchanged.
    /// </summary>
    private void Arrange()
    {
        if (_arranging || _compact || _baseClient.IsEmpty)
        {
            return;
        }

        int extraW = ClientSize.Width - _baseClient.Width;
        int extraH = ClientSize.Height - _baseClient.Height;
        _arranging = true;
        try
        {
            Shift(_familyBox, 0, 0, extraW, 0);
            Shift(_familyList, 0, 0, extraW, extraH);
            Shift(_styleLabel, extraW, 0, 0, 0);
            Shift(_styleBox, extraW, 0, 0, 0);
            Shift(_styleList, extraW, 0, 0, extraH);
            Shift(_sizeLabel, extraW, 0, 0, 0);
            Shift(_sizeBox, extraW, 0, 0, 0);
            Shift(_sizeList, extraW, 0, 0, extraH);
            Shift(_ok, extraW, extraH, 0, 0);
            Shift(_cancel, extraW, extraH, 0, 0);
            Shift(_apply, extraW, extraH, 0, 0);
            Shift(_help, extraW, extraH, 0, 0);
            Shift(_effects, 0, extraH, extraW, 0);
            Shift(_colorBox, 0, 0, extraW, 0);
            // Effects on: the sample and the script sit to the right of the effects, so they move with that edge.
            // Effects off: they sit under the font column, so they grow with it instead of leaving a gap.
            int sampleDx = _effects is null ? 0 : extraW;
            int sampleDw = _effects is null ? extraW : 0;
            Shift(_sampleGroup, sampleDx, extraH, sampleDw, 0);
            Shift(_scriptLabel, sampleDx, extraH, 0, 0);
            Shift(_script, sampleDx, extraH, sampleDw, 0);
            Shift(_settings, 0, extraH, extraW, 0);
            ArrangeSettings();
            if (_effects is null)
            {
                _sample.Width = Math.Max(L(20), _sampleGroup.ClientSize.Width - _sample.Left - L(8));
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    private void Shift(Control? control, int dx, int dy, int dw, int dh)
    {
        if (control is not null && _placed.TryGetValue(control, out Rectangle bounds))
        {
            control.SetBounds(bounds.X + dx, bounds.Y + dy, bounds.Width + dw, bounds.Height + dh);
        }
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    /// <summary>The height of the row of the weight, the letter spacing and the line height, with the gap under it.</summary>
    private const int SettingsHeight = 55;

    /// <summary>A number of the settings as its box shows it: to three decimals.</summary>
    private static string NumberText(float value) => Math.Round(value, 3).ToString(CultureInfo.CurrentCulture);

    private static float SpacingInPoints(Font font) => font.LetterSpacing * (font.SizeInPoints / font.Size);

    /// <summary>Adds a setting: its label over a box that offers "Default" and the usual values, and takes any.</summary>
    private ComboBox AddSetting(string text, params string[] values)
    {
        ComboBox box = new() { DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = text.Replace("&", string.Empty).TrimEnd(':', ' ') };
        box.Items.Add(SR.NTFontDialog_Default);
        box.Items.AddRange(values);
        box.TextChanged += (s, e) => _sample.Invalidate();
        _settings.Controls.Add(new Label { Text = text, AutoSize = true });
        _settings.Controls.Add(box);
        return box;
    }

    /// <summary>The settings side by side, over the width of their row.</summary>
    private void ArrangeSettings()
    {
        int gap = L(10);
        int width = (_settings.Width - (2 * gap)) / 3;
        for (int i = 0; i < 3; i++)
        {
            int x = i * (width + gap);
            _settings.Controls[2 * i].Location = new Point(x, 0);
            _settings.Controls[(2 * i) + 1].SetBounds(x, L(18), width, L(23));
        }
    }

    /// <summary>The number of a setting's box, 0 for "Default" (or nothing); false when it is not one.</summary>
    private static bool TryParseSetting(ComboBox box, Func<float, bool> valid, out float value)
    {
        string text = box.Text.Trim();
        value = 0;
        return text.Length == 0 || string.Equals(text, SR.NTFontDialog_Default, StringComparison.CurrentCultureIgnoreCase)
            || (float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && float.IsFinite(value) && valid(value));
    }

    private bool TryParseWeight(out float weight) => TryParseSetting(_weightBox, v => v is >= 1 and <= 1000 && v == MathF.Truncate(v), out weight);

    private bool TryParseSpacing(out float spacing) => TryParseSetting(_spacingBox, _ => true, out spacing);

    private bool TryParseLineHeight(out float lineHeight) => TryParseSetting(_lineHeightBox, v => v > 0, out lineHeight);

    // Test accessors.
    internal Font NTSelectedFont { get; private set; } = Control.DefaultFont;

    /// <summary>The font of the boxes as they are, or <see langword="null"/> while one is not valid.</summary>
    internal Font? NTCurrentFont => CurrentFont();

    internal Color NTSelectedColor => _color;

    internal TextBox NTFamilyBox => _familyBox;

    internal ListBox NTFamilyList => _familyList;

    internal TextBox NTStyleBox => _styleBox;

    internal ListBox NTStyleList => _styleList;

    internal TextBox NTSizeBox => _sizeBox;

    internal ListBox NTSizeList => _sizeList;

    internal ComboBox NTWeightBox => _weightBox;

    internal ComboBox NTSpacingBox => _spacingBox;

    internal ComboBox NTLineHeightBox => _lineHeightBox;

    internal CheckBox? NTUnderline => _underline;

    internal CheckBox? NTStrikeout => _strikeout;

    internal ComboBox? NTColorBox => _colorBox;

    internal Button? NTApplyButton => _apply;

    internal Button? NTHelpButton => _help;

    internal GroupBox? NTEffects => _effects;

    internal GroupBox NTSampleGroup => _sampleGroup;

    internal Button NTOkButton => _ok;

    internal Button NTCancelButton => _cancel;

    private Label AddColumn(string text, TextBox box, ListBox list, int x, int width)
    {
        Label label = new() { Text = text, AutoSize = true, Location = new Point(x, L(10)) };
        Controls.Add(label);
        box.SetBounds(x, L(28), width, L(23));
        list.SetBounds(x, L(50), width, L(116));
        Controls.Add(box);
        Controls.Add(list);
        return label;
    }

    /// <summary>Phone: one column (font; style and size; effects and sample; script; settings) and the buttons at the bottom.</summary>
    private void ApplyCompactLayout(Rectangle workingArea)
    {
        _compact = true;
        ClientSize = new Size(L(100), L(100));
        int width = workingArea.Width - 2 * L(NTDialogs.CompactMargin) - (Width - ClientSize.Width);
        int m = L(12);
        int full = width - 2 * m;
        int half = (full - L(8)) / 2;
        _familyLabel.Location = new Point(m, L(10));
        _familyBox.SetBounds(m, L(28), full, L(23));
        _familyList.SetBounds(m, L(52), full, L(110));
        int y = L(170);
        _styleLabel.Location = new Point(m, y);
        _sizeLabel.Location = new Point(m + half + L(8), y);
        _styleBox.SetBounds(m, y + L(18), half, L(23));
        _sizeBox.SetBounds(m + half + L(8), y + L(18), half, L(23));
        _styleList.SetBounds(m, y + L(42), half, L(84));
        _sizeList.SetBounds(m + half + L(8), y + L(42), half, L(84));
        y += L(134);
        if (_effects is not null)
        {
            _effects.SetBounds(m, y, half, _effects.Height);
            _sampleGroup.SetBounds(m + half + L(8), y, half, L(74));
            y += Math.Max(_effects.Height, L(74)) + L(8);
        }
        else
        {
            _sampleGroup.SetBounds(m, y, full, L(74));
            y += L(82);
        }

        _sample.Width = _sampleGroup.Width - L(16);
        _scriptLabel.Location = new Point(m, y);
        _script.SetBounds(m, y + L(18), full, L(23));
        y += L(52);
        _settings.SetBounds(m, y, full, L(SettingsHeight - 7));
        ArrangeSettings();
        y += L(SettingsHeight);
        int x = width - m;
        foreach (Button? button in new[] { _help, _apply, _cancel, _ok })
        {
            if (button is null)
            {
                continue;
            }

            x -= L(75);
            button.SetBounds(x, y, L(75), L(23));
            x -= L(6);
        }

        ClientSize = new Size(width, y + L(23) + m);
    }

    private void PlaceDialog()
    {
        Rectangle workingArea = NTDialogs.GetWorkingArea(_dialog.NTOwnerControl);
        Control? owner = _dialog.NTOwnerControl;
        Rectangle area = owner is { Visible: true } ? owner.Bounds : workingArea;
        Size size = Size;
        int x = area.X + (area.Width - size.Width) / 2;
        int y = area.Y + (area.Height - size.Height) / 3;
        Location = new Point(
            Math.Max(workingArea.X, Math.Min(x, workingArea.Right - size.Width)),
            Math.Max(workingArea.Y, Math.Min(y, workingArea.Bottom - size.Height)));
    }

    /// <summary>The installed families and the WinForms-NT ones (Selawik), sorted; fixed pitch ones only if asked.</summary>
    private void FillFamilies()
    {
        Dictionary<string, FontFamily> families = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using InstalledFontCollection installed = new();
            foreach (FontFamily family in installed.Families)
            {
                families.TryAdd(family.Name, family);
            }
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
        }

        if (NTFonts.UIFamily is { } ui)
        {
            families.TryAdd(ui.Name, ui);
        }

        // The bundled Selawik is listed everywhere (also on Windows, where Segoe UI is installed and nothing is
        // substituted): applications can use it on every platform.
        if (NTFonts.BundledFamily is { } bundled)
        {
            families.TryAdd(bundled.Name, bundled);
        }

        foreach (FontFamily family in families.Values.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (_dialog.FixedPitchOnly && !IsFixedPitch(family))
            {
                continue;
            }

            _families.Add(family);
            _familyList.Items.Add(family.Name);
        }
    }

    private static bool IsFixedPitch(FontFamily family)
    {
        try
        {
            using Font font = new(family, 10f, family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold);
            int narrow = TextRenderer.MeasureText("iiiiiiiiii", font, Size.Empty, TextFormatFlags.NoPadding).Width;
            int wide = TextRenderer.MeasureText("WWWWWWWWWW", font, Size.Empty, TextFormatFlags.NoPadding).Width;
            return Math.Abs(narrow - wide) <= 2;
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            return false;
        }
    }

    private FontFamily? SelectedFamily
    {
        get
        {
            int index = _families.FindIndex(f => string.Equals(f.Name, _familyBox.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? _families[index] : null;
        }
    }

    /// <summary>The bold and italic of the style box; null when it names no style.</summary>
    private FontStyle? SelectedStyle
    {
        get
        {
            int index = Array.FindIndex(StandardStyles, s => string.Equals(s.Name, _styleBox.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
            return index >= 0 ? StandardStyles[index].Style : null;
        }
    }

    private void FillStyles()
    {
        string current = _styleBox.Text;
        _styleList.BeginUpdate();
        _styleList.Items.Clear();
        FontFamily? family = SelectedFamily;
        foreach ((string name, FontStyle style) in StandardStyles)
        {
            if (family is null || _dialog.AllowSimulations || family.IsStyleAvailable(style))
            {
                _styleList.Items.Add(name);
            }
        }

        _styleList.EndUpdate();
        if (current.Length > 0)
        {
            FindInList(_styleBox, _styleList);
        }
    }

    private void Sync(TextBox box, ListBox list)
    {
        if (_syncing || list.SelectedIndex < 0)
        {
            return;
        }

        _syncing = true;
        try
        {
            box.Text = list.Items[list.SelectedIndex]!.ToString();
        }
        finally
        {
            _syncing = false;
        }

        _sample.Invalidate();
    }

    /// <summary>Typing in a box selects the matching list item (exact match, else the first that starts with it).</summary>
    private void FindInList(TextBox box, ListBox list)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            string text = box.Text.Trim();
            int index = -1;
            for (int i = 0; i < list.Items.Count; i++)
            {
                string item = list.Items[i]!.ToString()!;
                if (string.Equals(item, text, StringComparison.CurrentCultureIgnoreCase))
                {
                    index = i;
                    break;
                }

                if (index < 0 && text.Length > 0 && item.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                {
                    index = i;
                }
            }

            if (index >= 0)
            {
                list.SelectedIndex = index;
            }
            else
            {
                list.ClearSelected();
            }
        }
        finally
        {
            _syncing = false;
        }

        if (list == _familyList)
        {
            FillStyles();
        }

        _sample.Invalidate();
    }

    private bool TryParseSize(out float size)
        => float.TryParse(_sizeBox.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out size) && size > 0 && size < 1638;

    /// <summary>The font of the current choice, or null when it is not valid (no message).</summary>
    private Font? CurrentFont()
    {
        FontFamily? family = SelectedFamily;
        if (family is null || !TryParseSize(out float size) || !TryParseWeight(out float weight) || !TryParseSpacing(out float spacing) || !TryParseLineHeight(out float lineHeight))
        {
            return null;
        }

        if (_sizeBox.Text == _initialSize)
        {
            // Left as it was: the size itself, not its one decimal (14.25 shows as 14.2).
            size = _initialFont.SizeInPoints;
        }

        // The same for the settings, which are shown to three decimals.
        if (spacing != 0 && _spacingBox.Text == _initialSpacing)
        {
            spacing = SpacingInPoints(_initialFont);
        }

        if (lineHeight != 0 && _lineHeightBox.Text == _initialLineHeight)
        {
            lineHeight = _initialFont.LineHeight;
        }

        FontStyle style = SelectedStyle ?? FontStyle.Regular;
        if (_underline?.Checked == true)
        {
            style |= FontStyle.Underline;
        }

        if (_strikeout?.Checked == true)
        {
            style |= FontStyle.Strikeout;
        }

        try
        {
            Font font = Font.Create(family, size, style, GraphicsUnit.Point, (int)weight, spacing, lineHeight);
            if (family.Equals(_initialFont.FontFamily))
            {
                // The name that was asked for, when the family stands in for one not installed (Selawik for Segoe UI).
                font.OriginalFontName = _initialFont.OriginalFontName;
            }

            return font;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The checks of ChooseFont, with its messages.</summary>
    private bool TryGetFont([NotNullWhen(true)] out Font? font)
    {
        font = null;
        if (SelectedFamily is null)
        {
            MessageBox.NTShowOrBegin(this, SR.NTFontDialog_NoSuchFont, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            _familyBox.Focus();
            return false;
        }

        if (!TryParseSize(out float size))
        {
            MessageBox.NTShowOrBegin(this, SR.NTFontDialog_SizeNotNumber, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            _sizeBox.Focus();
            return false;
        }

        int min = _dialog.MinSize;
        int max = _dialog.MaxSize;
        if ((min > 0 && size < min) || (max > 0 && size > max))
        {
            MessageBox.NTShowOrBegin(this, string.Format(CultureInfo.CurrentCulture, SR.NTFontDialog_SizeRange, Math.Max(1, min), max > 0 ? max : 1638), Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            _sizeBox.Focus();
            return false;
        }

        if (_dialog.FontMustExist && _styleList.SelectedIndex < 0)
        {
            MessageBox.NTShowOrBegin(this, SR.NTFontDialog_NoSuchStyle, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            _styleBox.Focus();
            return false;
        }

        foreach ((ComboBox box, bool valid, string message) in new[]
        {
            (_weightBox, TryParseWeight(out _), SR.NTFontDialog_WeightNotValid),
            (_spacingBox, TryParseSpacing(out _), SR.NTFontDialog_LetterSpacingNotValid),
            (_lineHeightBox, TryParseLineHeight(out _), SR.NTFontDialog_LineHeightNotValid),
        })
        {
            if (!valid)
            {
                MessageBox.NTShowOrBegin(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                box.Focus();
                return false;
            }
        }

        font = CurrentFont();
        return font is not null;
    }

    private void Accept()
    {
        if (TryGetFont(out Font? font))
        {
            NTSelectedFont = font;
            DialogResult = DialogResult.OK;
        }
    }

    private void PaintSample(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle r = _sample.ClientRectangle;
        g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Control)), r);
        if (NTDialogs.IsFlat)
        {
            NTDialogs.DrawRounded(g, r, L(4), null, NTDialogs.SoftLine);
        }
        else
        {
            ControlPaint.DrawBorder3D(g, r, Border3DStyle.Sunken);
        }

        using Font? font = CurrentFont();
        if (font is null)
        {
            return;
        }

        Color color = _dialog.ShowColor ? _color : NTTheme.Get(KnownColor.ControlText);
        g.SetClip(Rectangle.Inflate(r, -2, -2));
        if (font.ShouldSerializeLineHeight())
        {
            // A line height shows between two lines: in the middle, as far as they fit.
            int height = 2 * font.Height;
            Rectangle lines = new(r.X, r.Y + ((r.Height - height) / 2), r.Width, height);
            TextRenderer.DrawText(g, $"{SR.NTFontDialog_SampleText}\n{SR.NTFontDialog_SampleText}", font, lines, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
        }
        else
        {
            TextRenderer.DrawText(g, SR.NTFontDialog_SampleText, font, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        g.ResetClip();
    }

    private void DrawColorItem(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0)
        {
            return;
        }

        Color color = e.Index < StandardColors.Length ? StandardColors[e.Index].Color : _color;
        Rectangle swatch = new(e.Bounds.X + 2, e.Bounds.Y + 2, L(24), e.Bounds.Height - 4);
        if (NTDialogs.IsFlat)
        {
            NTDialogs.DrawSwatch(e.Graphics, swatch, color, L(3));
        }
        else
        {
            using SolidBrush brush = new(color);
            e.Graphics.FillRectangle(brush, swatch);
            e.Graphics.DrawRectangle(NTThemeBrushes.Pen(NTTheme.Get(KnownColor.ControlText)), swatch.X, swatch.Y, swatch.Width - 1, swatch.Height - 1);
        }

        Rectangle text = new(swatch.Right + L(4), e.Bounds.Y, e.Bounds.Right - swatch.Right - L(4), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, _colorBox!.Items[e.Index]!.ToString(), e.Font ?? Font, text, (e.State & DrawItemState.Selected) != 0 ? NTTheme.Get(KnownColor.HighlightText) : NTTheme.Get(KnownColor.WindowText), TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}
