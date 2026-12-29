// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace System.Windows.Forms;

// The native DATETIMEPICK_CLASS control (SysDateTimePick32): the time (DTM_GETSYSTEMTIME/DTM_SETSYSTEMTIME, GDT_NONE
// with the check box), the format (DTS_LONGDATEFORMAT, DTS_SHORTDATEFORMAT, DTS_TIMEFORMAT, DTM_SETFORMAT) parsed in
// fields edited one at a time (arrows, digits, month and AM/PM names, separators, Home/End), the check box
// (DTS_SHOWNONE), the up-down buttons (DTS_UPDOWN) or the dropdown button that opens a MonthCalendar in a popup
// (DTN_DROPDOWN, DTN_CLOSEUP; a click on a date or Enter closes it), the range (DTM_SETRANGE) and the themed border
// (the COMBOBOX parts). Changes are reported like DTN_DATETIMECHANGE (WmDateTimeChange).
public partial class DateTimePicker
{
    private const uint DTS_UPDOWN = 0x0001;
    private const uint DTS_SHOWNONE = 0x0002;
    private const uint DTS_LONGDATEFORMAT = 0x0004;
    private const uint DTS_TIMEFORMAT = 0x0009;
    private const uint DTS_RIGHTALIGN = 0x0020;
    private const int CheckBoxSize = 13;
    private const int SpinRepeatDelay = 400;
    private const int SpinRepeatInterval = 80;
    private const int TypingTimeout = 1500;

    // Native state.
    private DateTime _ntTime = DateTime.Now;
    private bool _ntValid = true;
    private DateTime _ntMin = MinimumDateTime;
    private DateTime _ntMax = MaximumDateTime;
    private bool _ntShowUpDown;
    private bool _ntShowNone;
    private bool _ntRightAlign;
    private bool _ntCulturePattern = true;
    private List<NTField> _ntFields = [];
    private int _ntField = -1;
    private bool _ntCheckFocus;

    // Typing.
    private int _ntTypedValue;
    private int _ntTypedDigits;
    private string _ntTypedText = string.Empty;
    private long _ntTypedTicks;
    private bool _ntJustAdvanced;

    // Mouse.
    private bool _ntButtonHot;
    private bool _ntButtonPressed;
    private int _ntSpinPressed; // 1 up, -1 down
    private int _ntSpinHot;
    private NTTimer? _ntSpinTimer;
    private bool _ntMouseLeaveHooked;

    // Dropdown.
    private NTDropDownCalendar? _ntCalendar;
    private bool _ntDroppedDown;
    private bool _ntConfiguringCalendar;

    internal enum NTFieldKind
    {
        Literal,
        Era,
        Year,
        Month,
        Day,
        DayOfWeek,
        Hour12,
        Hour24,
        Minute,
        Second,
        AmPm,
    }

    internal sealed record NTField(NTFieldKind Kind, string Pattern)
    {
        public bool Editable => Kind is not (NTFieldKind.Literal or NTFieldKind.Era);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Public members that wrapped window messages
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the date time picker is managed, see <c>DateTimePicker.NT.cs</c>).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams
    {
        get
        {
            // RightToLeftLayout: WS_EX_LAYOUTRTL (mirrored, see Control.IsMirrored).
            CreateParams cp = base.CreateParams;
            cp.ExStyle = NTApplyRightToLeftLayout(cp.ExStyle, RightToLeftLayout);
            return cp;
        }
    }

    /// <summary>Not used: kept for source compatibility (the date time picker is managed, see <c>DateTimePicker.NT.cs</c>).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    protected override AccessibleObject CreateAccessibilityInstance() => new DateTimePickerAccessibleObject(this);

    // ------------------------------------------------------------------------------------------------------------
    // Native state (DTM_*)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The fields of the format (for tests).</summary>
    internal IReadOnlyList<NTField> NTFields => _ntFields;

    /// <summary>The selected field (index in <see cref="NTFields"/>), or -1.</summary>
    internal int NTSelectedField => _ntCheckFocus ? -1 : _ntField;

    /// <summary>Whether the check box has the keyboard focus.</summary>
    internal bool NTCheckBoxFocused => _ntCheckFocus;

    /// <summary>Whether the dropdown calendar is shown.</summary>
    internal bool NTDroppedDown => _ntDroppedDown;

    /// <summary>The dropdown calendar (DTM_GETMONTHCAL), while it is shown.</summary>
    internal MonthCalendar? NTMonthCalendar => _ntDroppedDown ? _ntCalendar : null;

    /// <summary>WM_CREATE: the styles and the format of CreateParams, the current time.</summary>
    private void NTCreate()
    {
        _ntShowUpDown = (_style & DTS_UPDOWN) != 0;
        _ntShowNone = (_style & DTS_SHOWNONE) != 0;
        _ntRightAlign = (_style & DTS_RIGHTALIGN) != 0;
        _ntTime = DateTime.Now;
        _ntValid = true;
        _ntField = -1;
        _ntCheckFocus = false;
        DateTimeFormatInfo info = CultureInfo.CurrentCulture.DateTimeFormat;
        _ntCulturePattern = true;
        NTParseFormat(_format switch
        {
            DateTimePickerFormat.Long => info.LongDatePattern,
            DateTimePickerFormat.Time => info.LongTimePattern,
            _ => info.ShortDatePattern,
        });
    }

    /// <summary>DTM_SETSYSTEMTIME (null: GDT_NONE).</summary>
    private void NTSetSystemTime(DateTime? time)
    {
        if (time is { } t)
        {
            _ntTime = NTClamp(t);
            _ntValid = true;
        }
        else
        {
            _ntValid = false;
        }

        NTResetTyping();
        Invalidate();
    }

    /// <summary>
    ///  SystemEvents.UserPreferenceChanged (Locale): upstream recreates the handle, which formats the fields with the
    ///  new culture patterns.
    /// </summary>
    private void NTUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory category)
    {
        if (category == Microsoft.Win32.UserPreferenceCategory.Locale && IsHandleCreated)
        {
            NTSetFormat(_format == DateTimePickerFormat.Custom ? _customFormat : null);
        }
    }

    /// <summary>DTM_SETFORMAT (null: the format of the style).</summary>
    private void NTSetFormat(string? format)
    {
        if (string.IsNullOrEmpty(format))
        {
            DateTimeFormatInfo info = CultureInfo.CurrentCulture.DateTimeFormat;
            _ntCulturePattern = true;
            NTParseFormat(_format == DateTimePickerFormat.Long ? info.LongDatePattern
                : _format == DateTimePickerFormat.Time ? info.LongTimePattern
                : info.ShortDatePattern);
        }
        else
        {
            _ntCulturePattern = false;
            NTParseFormat(format);
        }

        Invalidate();
    }

    /// <summary>DTM_SETRANGE.</summary>
    private void NTSetRange(DateTime min, DateTime max)
    {
        _ntMin = min;
        _ntMax = max;
        _ntTime = NTClamp(_ntTime);
        Invalidate();
    }

    private DateTime NTClamp(DateTime t) => t < _ntMin ? _ntMin : t > _ntMax ? _ntMax : t;

    /// <summary>The text of the control (WM_GETTEXT): the formatted time.</summary>
    internal override string WindowText
    {
        get => IsHandleCreated ? NTDisplayText : base.WindowText;
        set => base.WindowText = value;
    }

    /// <summary>The displayed text.</summary>
    internal string NTDisplayText
    {
        get
        {
            StringBuilder text = new();
            for (int i = 0; i < _ntFields.Count; i++)
            {
                text.Append(NTFieldText(i));
            }

            return text.ToString();
        }
    }

    /// <summary>The user changed the time or the check box: DTN_DATETIMECHANGE.</summary>
    private void NTUserChange(DateTime time, bool valid)
    {
        time = NTClamp(time);
        if (time == _ntTime && valid == _ntValid)
        {
            return;
        }

        _ntTime = time;
        _ntValid = valid;
        Invalidate();
        WmDateTimeChange(valid ? time : null);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Format and fields
    // ------------------------------------------------------------------------------------------------------------

    private void NTParseFormat(string format)
    {
        List<NTField> fields = [];
        StringBuilder literal = new();
        DateTimeFormatInfo info = CultureInfo.CurrentCulture.DateTimeFormat;

        void FlushLiteral()
        {
            if (literal.Length > 0)
            {
                fields.Add(new NTField(NTFieldKind.Literal, literal.ToString()));
                literal.Clear();
            }
        }

        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            if (c == '\'')
            {
                int end = format.IndexOf('\'', i + 1);
                if (end < 0)
                {
                    end = format.Length;
                }

                literal.Append(format, i + 1, end - i - 1);
                i = end;
                continue;
            }

            if (c == '\\' && i + 1 < format.Length && _ntCulturePattern)
            {
                literal.Append(format[++i]);
                continue;
            }

            NTFieldKind? kind = c switch
            {
                'y' => NTFieldKind.Year,
                'M' => NTFieldKind.Month,
                'd' => NTFieldKind.Day,
                'h' => NTFieldKind.Hour12,
                'H' => NTFieldKind.Hour24,
                'm' => NTFieldKind.Minute,
                's' => NTFieldKind.Second,
                't' => NTFieldKind.AmPm,
                'g' => NTFieldKind.Era,
                _ => null,
            };

            if (kind is not { } k)
            {
                // The .NET culture patterns use '/' and ':' for the culture separators.
                literal.Append(_ntCulturePattern && c == '/' ? info.DateSeparator
                    : _ntCulturePattern && c == ':' ? info.TimeSeparator
                    : c.ToString());
                continue;
            }

            int count = 1;
            while (i + count < format.Length && format[i + count] == c)
            {
                count++;
            }

            if (k == NTFieldKind.Day && count >= 3)
            {
                k = NTFieldKind.DayOfWeek;
            }

            FlushLiteral();
            fields.Add(new NTField(k, new string(c, count)));
            i += count - 1;
        }

        FlushLiteral();
        _ntFields = fields;
        _ntField = Math.Min(_ntField, fields.Count - 1);
        if (_ntField >= 0 && !fields[_ntField].Editable)
        {
            _ntField = NTNextField(_ntField, 1);
        }
    }

    /// <summary>The text of a field for the current time (or the digits being typed).</summary>
    private string NTFieldText(int index)
    {
        NTField field = _ntFields[index];
        if (field.Kind == NTFieldKind.Literal)
        {
            return field.Pattern;
        }

        if (index == _ntField && _ntTypedDigits > 0 && field.Kind == NTFieldKind.Year && field.Pattern.Length > 2)
        {
            return _ntTypedValue.ToString(CultureInfo.CurrentCulture);
        }

        CultureInfo culture = CultureInfo.CurrentCulture;
        DateTimeFormatInfo info = culture.DateTimeFormat;
        DateTime t = _ntTime;
        int n = field.Pattern.Length;
        return field.Kind switch
        {
            NTFieldKind.Year => n <= 2 ? (t.Year % 100).ToString(n == 2 ? "00" : "0", culture) : t.Year.ToString(new string('0', n), culture),
            NTFieldKind.Month => n switch
            {
                1 => t.Month.ToString(culture),
                2 => t.Month.ToString("00", culture),
                3 => info.GetAbbreviatedMonthName(t.Month),
                _ => info.GetMonthName(t.Month),
            },
            NTFieldKind.Day => n == 1 ? t.Day.ToString(culture) : t.Day.ToString("00", culture),
            NTFieldKind.DayOfWeek => n == 3 ? info.GetAbbreviatedDayName(t.DayOfWeek) : info.GetDayName(t.DayOfWeek),
            NTFieldKind.Hour12 => (t.Hour % 12 == 0 ? 12 : t.Hour % 12).ToString(n == 1 ? "0" : "00", culture),
            NTFieldKind.Hour24 => t.Hour.ToString(n == 1 ? "0" : "00", culture),
            NTFieldKind.Minute => t.Minute.ToString(n == 1 ? "0" : "00", culture),
            NTFieldKind.Second => t.Second.ToString(n == 1 ? "0" : "00", culture),
            NTFieldKind.AmPm => NTAmPm(t.Hour < 12, n),
            NTFieldKind.Era => info.GetEraName(info.Calendar.GetEra(t)),
            _ => string.Empty,
        };
    }

    private static string NTAmPm(bool am, int length)
    {
        DateTimeFormatInfo info = CultureInfo.CurrentCulture.DateTimeFormat;
        string text = am ? info.AMDesignator : info.PMDesignator;
        return length == 1 && text.Length > 0 ? text[..1] : text;
    }

    /// <summary>The next editable field in a direction, or -1.</summary>
    private int NTNextField(int from, int direction)
    {
        for (int i = from + direction; i >= 0 && i < _ntFields.Count; i += direction)
        {
            if (_ntFields[i].Editable)
            {
                return i;
            }
        }

        return -1;
    }

    private int NTFirstField => NTNextField(-1, 1);

    private int NTLastField => NTNextField(_ntFields.Count, -1);

    private void NTSelectField(int index)
    {
        NTResetTyping();
        _ntCheckFocus = false;
        _ntField = index;
        Invalidate();
    }

    private void NTResetTyping()
    {
        _ntTypedDigits = 0;
        _ntTypedValue = 0;
        _ntTypedText = string.Empty;
    }

    /// <summary>The time after a field is moved by <paramref name="delta"/> (wrapping inside the field).</summary>
    private DateTime NTStep(NTField field, DateTime t, int delta)
    {
        static int Wrap(int value, int min, int max) => min + (((value - min) % (max - min + 1)) + (max - min + 1)) % (max - min + 1);

        switch (field.Kind)
        {
            case NTFieldKind.Year:
                int year = Math.Clamp(t.Year + delta, 1, 9999);
                return new DateTime(year, t.Month, Math.Min(t.Day, DateTime.DaysInMonth(year, t.Month)), t.Hour, t.Minute, t.Second);
            case NTFieldKind.Month:
                int month = Wrap(t.Month + delta, 1, 12);
                return new DateTime(t.Year, month, Math.Min(t.Day, DateTime.DaysInMonth(t.Year, month)), t.Hour, t.Minute, t.Second);
            case NTFieldKind.Day:
                return new DateTime(t.Year, t.Month, Wrap(t.Day + delta, 1, DateTime.DaysInMonth(t.Year, t.Month)), t.Hour, t.Minute, t.Second);
            case NTFieldKind.DayOfWeek:
                return t.AddDays(delta);
            case NTFieldKind.Hour12:
            case NTFieldKind.Hour24:
                return t.Date.AddHours(Wrap(t.Hour + delta, 0, 23)).AddMinutes(t.Minute).AddSeconds(t.Second);
            case NTFieldKind.Minute:
                return t.Date.AddHours(t.Hour).AddMinutes(Wrap(t.Minute + delta, 0, 59)).AddSeconds(t.Second);
            case NTFieldKind.Second:
                return t.Date.AddHours(t.Hour).AddMinutes(t.Minute).AddSeconds(Wrap(t.Second + delta, 0, 59));
            case NTFieldKind.AmPm:
                return t.AddHours(t.Hour < 12 ? 12 : -12);
            default:
                return t;
        }
    }

    /// <summary>Up/Down (or the up-down buttons) on the selected field.</summary>
    internal void NTStepField(int delta)
    {
        if (_ntField < 0)
        {
            _ntField = NTFirstField;
        }

        if (_ntField < 0)
        {
            return;
        }

        NTResetTyping();
        NTUserChange(NTStep(_ntFields[_ntField], _ntTime, delta), valid: true);
    }

    /// <summary>The time with a field set to a typed number, or null when the number does not fit the field.</summary>
    private DateTime? NTWithNumber(NTField field, DateTime t, int value)
    {
        try
        {
            switch (field.Kind)
            {
                case NTFieldKind.Year:
                    int year = field.Pattern.Length <= 2 ? CultureInfo.CurrentCulture.Calendar.ToFourDigitYear(value) : value;
                    return year is < 1 or > 9999 ? null
                        : new DateTime(year, t.Month, Math.Min(t.Day, DateTime.DaysInMonth(year, t.Month)), t.Hour, t.Minute, t.Second);
                case NTFieldKind.Month:
                    return value is < 1 or > 12 ? null
                        : new DateTime(t.Year, value, Math.Min(t.Day, DateTime.DaysInMonth(t.Year, value)), t.Hour, t.Minute, t.Second);
                case NTFieldKind.Day:
                    return value < 1 || value > DateTime.DaysInMonth(t.Year, t.Month) ? null
                        : new DateTime(t.Year, t.Month, value, t.Hour, t.Minute, t.Second);
                case NTFieldKind.Hour12:
                    return value is < 1 or > 12 ? null
                        : t.Date.AddHours(value % 12 + (t.Hour >= 12 ? 12 : 0)).AddMinutes(t.Minute).AddSeconds(t.Second);
                case NTFieldKind.Hour24:
                    return value > 23 ? null : t.Date.AddHours(value).AddMinutes(t.Minute).AddSeconds(t.Second);
                case NTFieldKind.Minute:
                    return value > 59 ? null : t.Date.AddHours(t.Hour).AddMinutes(value).AddSeconds(t.Second);
                case NTFieldKind.Second:
                    return value > 59 ? null : t.Date.AddHours(t.Hour).AddMinutes(t.Minute).AddSeconds(value);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        return null;
    }

    private static int NTMaxDigits(NTField field) => field.Kind == NTFieldKind.Year ? (field.Pattern.Length <= 2 ? 2 : 4) : 2;

    private static int NTFieldMax(NTField field) => field.Kind switch
    {
        NTFieldKind.Month => 12,
        NTFieldKind.Day => 31,
        NTFieldKind.Hour12 => 12,
        NTFieldKind.Hour24 => 23,
        NTFieldKind.Minute or NTFieldKind.Second => 59,
        _ => 9999,
    };

    /// <summary>A typed character (WM_CHAR): digits, names, the separator that follows the field.</summary>
    internal bool NTTypeChar(char c)
    {
        if (_ntCheckFocus)
        {
            if (c == ' ')
            {
                NTToggleCheck();
                return true;
            }

            return false;
        }

        if (_ntField < 0)
        {
            _ntField = NTFirstField;
            if (_ntField < 0)
            {
                return false;
            }
        }

        long now = Environment.TickCount64;
        if (now - _ntTypedTicks > TypingTimeout)
        {
            NTResetTyping();
        }

        _ntTypedTicks = now;
        NTField field = _ntFields[_ntField];
        bool justAdvanced = _ntJustAdvanced;
        _ntJustAdvanced = false;

        if (char.IsDigit(c) && field.Kind is not (NTFieldKind.AmPm or NTFieldKind.DayOfWeek))
        {
            _ntTypedValue = _ntTypedValue * 10 + (c - '0');
            _ntTypedDigits++;
            int maxDigits = NTMaxDigits(field);
            bool complete = _ntTypedDigits >= maxDigits || _ntTypedValue * 10 > NTFieldMax(field);
            if (field.Kind == NTFieldKind.Year && field.Pattern.Length > 2 && !complete)
            {
                // The year is applied when its digits are all typed.
                Invalidate();
                return true;
            }

            if (NTWithNumber(field, _ntTime, _ntTypedValue) is { } t)
            {
                NTUserChange(t, valid: true);
            }
            else if (complete)
            {
                // Out of the field: the digit starts a new number.
                NTResetTyping();
                Invalidate();
                return true;
            }

            if (complete)
            {
                NTResetTyping();
                int next = NTNextField(_ntField, 1);
                if (next >= 0)
                {
                    _ntField = next;
                    _ntJustAdvanced = true;
                }

                Invalidate();
            }

            return true;
        }

        if (char.IsLetter(c))
        {
            DateTimeFormatInfo info = CultureInfo.CurrentCulture.DateTimeFormat;
            if (field.Kind == NTFieldKind.AmPm)
            {
                bool am = info.AMDesignator.StartsWith(c.ToString(), StringComparison.CurrentCultureIgnoreCase);
                bool pm = info.PMDesignator.StartsWith(c.ToString(), StringComparison.CurrentCultureIgnoreCase);
                if (am || pm)
                {
                    bool isAm = _ntTime.Hour < 12;
                    if (am != isAm || (am && pm))
                    {
                        NTUserChange(_ntTime.AddHours(isAm ? 12 : -12), valid: true);
                    }
                }

                return true;
            }

            if (field.Kind == NTFieldKind.Month && field.Pattern.Length >= 3)
            {
                string prefix = _ntTypedText + c;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int m = 1; m <= 12; m++)
                    {
                        string name = field.Pattern.Length == 3 ? info.GetAbbreviatedMonthName(m) : info.GetMonthName(m);
                        if (name.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
                        {
                            _ntTypedText = prefix;
                            if (NTWithNumber(field, _ntTime, m) is { } t)
                            {
                                NTUserChange(t, valid: true);
                            }

                            return true;
                        }
                    }

                    prefix = c.ToString();
                }

                return true;
            }

            return false;
        }

        // A separator moves to the next field (and is ignored right after a field completed by typing).
        if (justAdvanced && _ntField > 0 && _ntFields[_ntField - 1].Pattern.Contains(c))
        {
            return true;
        }

        if (!char.IsWhiteSpace(c) || c == ' ')
        {
            int next = NTNextField(_ntField, 1);
            if (next >= 0)
            {
                string between = string.Concat(_ntFields.Skip(_ntField + 1).Take(next - _ntField - 1).Select(f => f.Pattern));
                if (between.Contains(c))
                {
                    NTSelectField(next);
                    return true;
                }
            }
        }

        return false;
    }

    private void NTToggleCheck()
    {
        NTUserChange(_ntTime, !_ntValid);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    private int NTButtonWidth => SystemInformation.NTClassicScrollBarSize;

    /// <summary>The dropdown button, or the up-down buttons with DTS_UPDOWN.</summary>
    internal Rectangle NTButtonRectangle
    {
        get
        {
            Rectangle client = ClientRectangle;
            int width = Math.Min(_ntShowUpDown ? NTButtonWidth - 2 : NTButtonWidth, Math.Max(0, client.Width - 2));
            return new Rectangle(client.Width - 1 - width, 1, width, Math.Max(0, client.Height - 2));
        }
    }

    internal Rectangle NTCheckBoxRectangle
        => _ntShowNone ? new Rectangle(4, (ClientSize.Height - CheckBoxSize) / 2, CheckBoxSize, CheckBoxSize) : Rectangle.Empty;

    private int NTTextLeft => _ntShowNone ? 4 + CheckBoxSize + 3 : 4;

    private static TextFormatFlags NTTextFlags => TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    /// <summary>The bounds of each field (client coordinates).</summary>
    internal Rectangle[] NTFieldBounds()
    {
        Rectangle[] bounds = new Rectangle[_ntFields.Count];
        int x = NTTextLeft;
        int height = ListBox.NTGetTextMetricHeight(Font);
        int y = (ClientSize.Height - height) / 2;
        for (int i = 0; i < _ntFields.Count; i++)
        {
            string text = NTFieldText(i);
            int width = text.Length == 0 ? 0 : TextRenderer.MeasureText(text, Font, new Size(int.MaxValue, int.MaxValue), NTTextFlags).Width;
            bounds[i] = new Rectangle(x, y, width, height);
            x += width;
        }

        return bounds;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    private bool NTMouseIsOver => IsHandleCreated && ClientRectangle.Contains(PointToClient(MousePosition));

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        int state = !Enabled ? 4 : Focused || _ntDroppedDown ? 3 : NTMouseIsOver ? 2 : 1;
        NTVisualStyles.DrawBackground(g, "COMBOBOX", 4, state, client);
        if (Enabled && ShouldSerializeBackColor())
        {
            g.FillRectangle(NTThemeBrushes.Brush(BackColor), Rectangle.Inflate(client, -1, -1));
        }

        // The check box (DTS_SHOWNONE).
        if (_ntShowNone)
        {
            int checkState = (_ntValid ? 4 : 0) + (!Enabled ? 4 : 1);
            NTVisualStyles.DrawBackground(g, "BUTTON", 3, checkState, NTCheckBoxRectangle);
            if (_ntCheckFocus && Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(NTCheckBoxRectangle, 2, 2));
            }
        }

        // The fields.
        Rectangle button = NTButtonRectangle;
        Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.SetClip(new Rectangle(2, 2, Math.Max(0, button.X - 3), Math.Max(0, client.Height - 4)), Drawing.Drawing2D.CombineMode.Intersect);
        bool grayed = !Enabled || (_ntShowNone && !_ntValid);
        Color text = grayed ? NTTheme.Get(KnownColor.GrayText) : ShouldSerializeForeColor() ? ForeColor : NTTheme.Get(KnownColor.WindowText);
        Rectangle[] bounds = NTFieldBounds();
        for (int i = 0; i < _ntFields.Count; i++)
        {
            string fieldText = NTFieldText(i);
            if (fieldText.Length == 0)
            {
                continue;
            }

            Color color = text;
            if (i == _ntField && !_ntCheckFocus && Focused && !grayed)
            {
                g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Highlight)), bounds[i]);
                color = NTTheme.Get(KnownColor.HighlightText);
            }

            TextRenderer.DrawText(g, fieldText, Font, bounds[i], color, NTTextFlags);
        }

        g.Restore(saved);

        // The dropdown button or the up-down buttons.
        if (_ntShowUpDown)
        {
            Rectangle up = new(button.X, button.Y, button.Width, button.Height / 2);
            Rectangle down = new(button.X, up.Bottom, button.Width, button.Height - up.Height);
            NTVisualStyles.DrawBackground(g, "SPIN", 1, NTSpinState(1), up);
            NTVisualStyles.DrawBackground(g, "SPIN", 2, NTSpinState(-1), down);
        }
        else
        {
            int buttonState = !Enabled ? 4 : _ntDroppedDown || _ntButtonPressed ? 3 : _ntButtonHot ? 2 : 1;
            NTVisualStyles.DrawBackground(g, "COMBOBOX", 6, buttonState, button);
        }

        return true;
    }

    private int NTSpinState(int direction)
        => !Enabled ? 4 : _ntSpinPressed == direction ? 3 : _ntSpinHot == direction ? 2 : 1;

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantArrows | NTDialogCodes.WantChars;

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (_ntField < 0 && !_ntCheckFocus)
        {
            _ntField = NTFirstField;
        }

        NTResetTyping();
        Invalidate();
    }

    internal override void NTOnKillFocus()
    {
        base.NTOnKillFocus();
        NTResetTyping();
        Invalidate();
    }

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (!Enabled)
        {
            base.NTDefaultKeyDown(e);
            return;
        }

        bool handled = true;
        switch (e.KeyCode)
        {
            case Keys.F4 when !e.Alt && !e.Control:
            case Keys.Down when e.Alt:
            case Keys.Up when e.Alt:
                if (_ntDroppedDown)
                {
                    NTCloseUp();
                }
                else
                {
                    NTDropDown();
                }

                break;

            case Keys.Left when !e.Alt:
                if (_ntCheckFocus)
                {
                    break;
                }

                int previous = NTNextField(_ntField, -1);
                if (previous >= 0)
                {
                    NTSelectField(previous);
                }
                else if (_ntShowNone)
                {
                    NTResetTyping();
                    _ntCheckFocus = true;
                    Invalidate();
                }

                break;

            case Keys.Right when !e.Alt:
                int next = _ntCheckFocus ? NTFirstField : NTNextField(_ntField, 1);
                if (next >= 0)
                {
                    NTSelectField(next);
                }

                break;

            case Keys.Up when !e.Alt:
            case Keys.Down when !e.Alt:
                if (!_ntCheckFocus)
                {
                    NTStepField(e.KeyCode == Keys.Up ? 1 : -1);
                }

                break;

            case Keys.Home:
            case Keys.End:
                if (!_ntCheckFocus && _ntField >= 0)
                {
                    // The minimum or maximum of the field.
                    NTField field = _ntFields[_ntField];
                    DateTime t = _ntTime;
                    int target = e.KeyCode == Keys.Home ? (field.Kind is NTFieldKind.Hour24 or NTFieldKind.Minute or NTFieldKind.Second ? 0 : 1) : NTFieldMax(field);
                    if (field.Kind == NTFieldKind.Day && e.KeyCode == Keys.End)
                    {
                        target = DateTime.DaysInMonth(t.Year, t.Month);
                    }

                    if (field.Kind == NTFieldKind.Year)
                    {
                        NTUserChange(e.KeyCode == Keys.Home ? _ntMin : _ntMax, valid: true);
                    }
                    else if (NTWithNumber(field, t, target) is { } value)
                    {
                        NTUserChange(value, valid: true);
                    }
                }

                break;

            default:
                handled = false;
                break;
        }

        if (handled)
        {
            e.Handled = true;
            return;
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        if (Enabled && !char.IsControl(e.KeyChar) && NTTypeChar(e.KeyChar))
        {
            e.Handled = true;
            return;
        }

        base.NTDefaultKeyPress(e);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        NTHookMouseLeave();

        // WM_LBUTTONDOWN (DateTimePicker.WndProc): the focus first; nothing when the validation was cancelled.
        if (button == MouseButtons.Left)
        {
            if (CanFocus && !Focused)
            {
                Focus();
            }

            if (!ValidationCancelled && Enabled)
            {
                NTMouseDown(location);
            }
        }

        if (!IsDisposed)
        {
            base.NTOnMouseDown(location, button, clicks);
        }
    }

    private void NTMouseDown(Point location)
    {
        Rectangle button = NTButtonRectangle;
        if (button.Contains(location))
        {
            if (_ntShowUpDown)
            {
                _ntSpinPressed = location.Y < button.Y + button.Height / 2 ? 1 : -1;
                NTStepField(_ntSpinPressed);
                _ntSpinTimer ??= new NTTimer(NTOnSpinTimer);
                _ntSpinTimer.Interval = SpinRepeatDelay;
                _ntSpinTimer.Start();
                Invalidate();
            }
            else if (_ntDroppedDown)
            {
                NTCloseUp();
            }
            else
            {
                _ntButtonPressed = true;
                NTDropDown();
            }

            return;
        }

        if (_ntShowNone && Rectangle.Inflate(NTCheckBoxRectangle, 2, 2).Contains(location))
        {
            NTResetTyping();
            _ntCheckFocus = true;
            NTToggleCheck();
            Invalidate();
            return;
        }

        // Native pickers (mobile): a tap anywhere opens them, like a date field of the platform.
        if (!_ntShowUpDown && !_ntDroppedDown && NTNativeDateTimePicker is not null)
        {
            NTDropDown();
            return;
        }

        // A field: selects it.
        Rectangle[] bounds = NTFieldBounds();
        int best = -1;
        for (int i = 0; i < bounds.Length; i++)
        {
            if (_ntFields[i].Editable && location.X >= bounds[i].X && location.X < bounds[i].Right)
            {
                best = i;
                break;
            }
        }

        if (best < 0)
        {
            // The closest field on the left of the point.
            for (int i = 0; i < bounds.Length; i++)
            {
                if (_ntFields[i].Editable && bounds[i].X <= location.X)
                {
                    best = i;
                }
            }
        }

        if (best >= 0)
        {
            NTSelectField(best);
        }
    }

    private void NTOnSpinTimer()
    {
        if (_ntSpinPressed == 0 || IsDisposed)
        {
            _ntSpinTimer?.Stop();
            return;
        }

        NTStepField(_ntSpinPressed);
        _ntSpinTimer!.Interval = SpinRepeatInterval;
    }

    internal override void NTOnMouseMove(Point location)
    {
        NTHookMouseLeave();
        Rectangle button = NTButtonRectangle;
        bool hot = button.Contains(location);
        int spinHot = _ntShowUpDown && hot ? (location.Y < button.Y + button.Height / 2 ? 1 : -1) : 0;
        if (hot != _ntButtonHot || spinHot != _ntSpinHot)
        {
            _ntButtonHot = hot;
            _ntSpinHot = spinHot;
            Invalidate();
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (_ntSpinPressed != 0 || _ntButtonPressed)
        {
            _ntSpinPressed = 0;
            _ntButtonPressed = false;
            _ntSpinTimer?.Stop();
            Invalidate();
        }

        base.NTOnMouseUp(location, button);
    }

    private void NTHookMouseLeave()
    {
        if (_ntMouseLeaveHooked)
        {
            return;
        }

        _ntMouseLeaveHooked = true;
        MouseEnter += (sender, e) => Invalidate();
        MouseLeave += (sender, e) =>
        {
            _ntButtonHot = false;
            _ntSpinHot = 0;
            Invalidate();
        };
    }

    // ------------------------------------------------------------------------------------------------------------
    // Dropdown calendar (DTN_DROPDOWN, DTN_CLOSEUP)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Shows the calendar below the control (DTN_DROPDOWN first).</summary>
    internal void NTDropDown()
    {
        if (_ntDroppedDown || _ntShowUpDown || !IsHandleCreated || !Enabled)
        {
            return;
        }

        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntDroppedDown = true;
        WmDropDown();
        if (!_ntDroppedDown || IsDisposed)
        {
            return;
        }

        if (NTNativeDateTimePicker is { } nativePicker)
        {
            NTDropDownNative(nativePicker);
            return;
        }

        NTShowCalendar();
    }

    /// <summary>Shows the month calendar under the control (the drop-down is open).</summary>
    private void NTShowCalendar()
    {
        NTDropDownCalendar calendar = _ntCalendar ??= NTCreateCalendar();
        NTApplyCalendarSettings();

        // The size of a month calendar is final once it is realized (MCM_GETMINREQRECT): needed to align it right.
        if (!calendar.IsHandleCreated)
        {
            calendar.CreateControl();
        }

        Size size = calendar.Size;
        Rectangle anchor = RectangleToScreen(ClientRectangle);
        // Right to left, the calendar opens from the right edge of the control (DTS_RIGHTALIGN aligns it to the other edge).
        Rectangle placed = NTPopupManager.PlaceNear(anchor, size, alignRight: _ntRightAlign != (RightToLeft == RightToLeft.Yes));

        calendar.NTShowPopup(this, placed, new NTPopupOptions
        {
            AutoClose = true,
            TakesKeyboard = true,
            ConsumeOutsideClick = true,
            ExcludedScreenArea = RectangleToScreen(NTButtonRectangle),
        });

        Invalidate();
    }

    /// <summary>Hides the calendar (DTN_CLOSEUP).</summary>
    internal void NTCloseUp()
    {
        if (!_ntDroppedDown)
        {
            return;
        }

        _ntDroppedDown = false;
        _ntButtonPressed = false;
        if (_ntCalendar is { } calendar && calendar.NTIsPopupOpen)
        {
            calendar.NTHidePopup();
        }

        Invalidate();
        OnCloseUp(EventArgs.Empty);
    }

    private NTDropDownCalendar NTCreateCalendar()
    {
        NTDropDownCalendar calendar = new(this);
        calendar.DateChanged += (sender, e) =>
        {
            // MCN_SELCHANGE: the date part of the time follows the calendar.
            if (_ntConfiguringCalendar || !_ntDroppedDown)
            {
                return;
            }

            DateTime date = e.Start.Date;
            NTUserChange(date + _ntTime.TimeOfDay, valid: true);
        };

        calendar.DateSelected += (sender, e) =>
        {
            // MCN_SELECT: a date was clicked.
            if (!_ntConfiguringCalendar && _ntDroppedDown)
            {
                NTUserChange(e.Start.Date + _ntTime.TimeOfDay, valid: true);
                NTCloseUp();
            }
        };

        return calendar;
    }

    /// <summary>DTM_SETMCCOLOR, DTM_SETMCFONT and the range and date of the calendar.</summary>
    private void NTApplyCalendarSettings()
    {
        if (_ntCalendar is not { } calendar)
        {
            return;
        }

        _ntConfiguringCalendar = true;
        try
        {
            calendar.Font = CalendarFont;

            // The month calendar of a mirrored date time picker is mirrored too (WS_EX_LAYOUTRTL).
            calendar.RightToLeft = RightToLeft == RightToLeft.Yes ? RightToLeft.Yes : RightToLeft.No;
            calendar.RightToLeftLayout = RightToLeftLayout;
            if (ShouldSerializeCalendarForeColor())
            {
                calendar.ForeColor = _calendarForeColor;
            }

            if (ShouldSerializeCalendarMonthBackground())
            {
                calendar.BackColor = _calendarMonthBackground;
            }

            if (ShouldSerializeCalendarTitleBackColor())
            {
                calendar.TitleBackColor = _calendarTitleBackColor;
            }

            if (ShouldSerializeCalendarTitleForeColor())
            {
                calendar.TitleForeColor = _calendarTitleForeColor;
            }

            if (ShouldSerializeCalendarTrailingForeColor())
            {
                calendar.TrailingForeColor = _calendarTrailingText;
            }

            calendar.MinDate = MinimumDateTime;
            calendar.MaxDate = _ntMax;
            calendar.MinDate = _ntMin;
            calendar.MaxSelectionCount = 1;
            DateTime date = NTClamp(_ntTime).Date;
            if (date < calendar.MinDate)
            {
                date = calendar.MinDate.Date;
            }

            calendar.SetDate(date);
            calendar.NTResetView();
            calendar.Size = calendar.PreferredCalendarSize;
        }
        finally
        {
            _ntConfiguringCalendar = false;
        }
    }

    /// <summary>The calendar is a window of its own, not a child: it would keep the control and its form in memory.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _ntDroppedDown = false;
            _ntCalendar?.Dispose();
            _ntCalendar = null;
            _ntSpinTimer?.Stop();
        }

        base.Dispose(disposing);
    }

    /// <summary>The calendar of the dropdown: a popup that does not take the focus and closes the dropdown.</summary>
    internal sealed class NTDropDownCalendar : MonthCalendar
    {
        private readonly DateTimePicker _owner;

        public NTDropDownCalendar(DateTimePicker owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason) => _owner.NTCloseUp();

        internal override void NTDefaultKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.F4 || (e.Alt && e.KeyCode is Keys.Up or Keys.Down))
            {
                if (e.KeyCode == Keys.Enter && NTView != NTCalendarView.Month)
                {
                    base.NTDefaultKeyDown(e);
                    return;
                }

                e.Handled = true;
                _owner.NTCloseUp();
                return;
            }

            base.NTDefaultKeyDown(e);
        }
    }
}
