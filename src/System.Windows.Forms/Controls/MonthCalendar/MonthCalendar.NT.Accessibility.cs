// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The accessible objects of a month calendar, as the native MONTHCAL control gave them through UI Automation and the
// upstream providers (MonthCalendarAccessibleObject, CalendarAccessibleObject, CalendarBodyAccessibleObject,
// CalendarRowAccessibleObject, CalendarCellAccessibleObject, CalendarDayOfWeekCellAccessibleObject): the previous and
// next buttons, one table per calendar shown (a month: the day names as column headers and six weeks of days; a year,
// decade or century: twelve cells), and the today link.
public partial class MonthCalendar
{
    /// <summary>The accessible object of a <see cref="MonthCalendar"/>.</summary>
    internal sealed class NTMonthCalendarAccessibleObject : ControlAccessibleObject
    {
        private readonly MonthCalendar _owner;
        private readonly List<NTCalendarAccessibleObject> _calendars = [];
        private NTCalendarButtonAccessibleObject? _previous;
        private NTCalendarButtonAccessibleObject? _next;
        private NTCalendarButtonAccessibleObject? _today;

        public NTMonthCalendarAccessibleObject(MonthCalendar owner) : base(owner) => _owner = owner;

        public override AccessibleRole Role
            => _owner.AccessibleRole != AccessibleRole.Default ? _owner.AccessibleRole : AccessibleRole.Table;

        private int CalendarCount => _owner.IsHandleCreated ? _owner.NTCalendarCount : 0;

        public override int GetChildCount() => CalendarCount + (_owner.ShowToday ? 3 : 2);

        public override AccessibleObject? GetChild(int index)
        {
            int count = CalendarCount;
            if (index == 0)
            {
                return _previous ??= new NTCalendarButtonAccessibleObject(_owner, -1);
            }

            if (index == 1)
            {
                return _next ??= new NTCalendarButtonAccessibleObject(_owner, 1);
            }

            index -= 2;
            if (index >= 0 && index < count)
            {
                while (_calendars.Count <= index)
                {
                    _calendars.Add(new NTCalendarAccessibleObject(_owner, _calendars.Count));
                }

                return _calendars[index];
            }

            return index == count && _owner.ShowToday ? _today ??= new NTCalendarButtonAccessibleObject(_owner, 0) : null;
        }

        public override AccessibleObject? GetFocused()
        {
            if (!_owner.Focused || !_owner.IsHandleCreated)
            {
                return base.GetFocused();
            }

            // The day (or month, year...) under the keyboard.
            for (int calendar = 0; calendar < CalendarCount; calendar++)
            {
                if (GetChild(calendar + 2) is NTCalendarAccessibleObject table && table.FindCell(_owner._ntCursor) is { } cell)
                {
                    return cell;
                }
            }

            return base.GetFocused();
        }
    }

    /// <summary>The previous (-1) and next (1) buttons and the today link (0).</summary>
    internal sealed class NTCalendarButtonAccessibleObject : AccessibleObject
    {
        private readonly MonthCalendar _owner;
        private readonly int _kind;

        internal NTCalendarButtonAccessibleObject(MonthCalendar owner, int kind)
        {
            _owner = owner;
            _kind = kind;
        }

        public override AccessibleObject? Parent => _owner.AccessibilityObject;

        public override AccessibleRole Role => _kind == 0 ? AccessibleRole.Link : AccessibleRole.PushButton;

        public override string? Name
        {
            get => _kind switch
            {
                < 0 => SR.MonthCalendarPreviousButtonAccessibleName,
                > 0 => SR.MonthCalendarNextButtonAccessibleName,
                _ => $"{NTTodayLabel(CultureInfo.CurrentCulture)} {_owner.NTToday.ToShortDateString()}",
            };
            set { }
        }

        public override string DefaultAction => SR.AccessibleActionClick;

        public override Rectangle Bounds
        {
            get
            {
                if (!_owner.IsHandleCreated || !_owner.Visible)
                {
                    return Rectangle.Empty;
                }

                Rectangle r = _kind == 0 ? _owner.NTTodayBounds : _owner.NTButtonBounds(_kind);
                return r.IsEmpty ? Rectangle.Empty : _owner.RectangleToScreen(r);
            }
        }

        public override AccessibleStates State
            => !_owner.Enabled || _kind != 0 && !_owner.NTCanScroll(_kind) ? AccessibleStates.Unavailable : AccessibleStates.None;

        public override void DoDefaultAction()
        {
            if (!_owner.Enabled)
            {
                return;
            }

            if (_kind == 0)
            {
                _owner.NTGoToToday();
            }
            else if (_owner.NTCanScroll(_kind))
            {
                _owner.NTScroll(_kind);
            }

            _owner.Invalidate();
        }
    }

    /// <summary>A calendar of a <see cref="MonthCalendar"/> (a month, a year, a decade or a century): a table of cells.</summary>
    internal sealed class NTCalendarAccessibleObject : AccessibleObject
    {
        private readonly List<NTCalendarRowAccessibleObject> _rows = [];
        private NTCalendarRowAccessibleObject? _header;

        internal NTCalendarAccessibleObject(MonthCalendar owner, int calendar)
        {
            Owner = owner;
            Calendar = calendar;
        }

        internal MonthCalendar Owner { get; }

        internal int Calendar { get; }

        internal bool IsMonth => Owner._ntView == NTCalendarView.Month;

        internal int Rows => IsMonth ? 6 : 3;

        internal int Columns => IsMonth ? 7 : 4;

        internal DateTime Unit => Owner.NTCalendarUnit(Calendar);

        public override AccessibleObject? Parent => Owner.AccessibilityObject;

        public override AccessibleRole Role => AccessibleRole.Table;

        public override string? Name
        {
            get => Owner.IsHandleCreated ? Owner.NTTitleText(Unit) : null;
            set { }
        }

        public override Rectangle Bounds
            => Owner.IsHandleCreated && Owner.Visible ? Owner.RectangleToScreen(Owner.NTCalendarBounds(Calendar)) : Rectangle.Empty;

        public override AccessibleStates State => Owner.Enabled ? AccessibleStates.None : AccessibleStates.Unavailable;

        public override int GetChildCount() => Rows + (IsMonth ? 1 : 0);

        public override AccessibleObject? GetChild(int index)
        {
            if (IsMonth)
            {
                if (index == 0)
                {
                    return _header ??= new NTCalendarRowAccessibleObject(this, -1);
                }

                index--;
            }

            if (index < 0 || index >= Rows)
            {
                return null;
            }

            while (_rows.Count <= index)
            {
                _rows.Add(new NTCalendarRowAccessibleObject(this, _rows.Count));
            }

            return _rows[index];
        }

        internal override (int Rows, int Columns) NTTableSize => (Rows, Columns);

        /// <summary>The date of a cell (0 to 41 in a month, 0 to 11 in the other views).</summary>
        internal DateTime CellDate(int cell)
            => IsMonth ? Owner.NTFirstCell(Unit).AddDays(cell) : Owner.NTViewCellDate(Unit, cell);

        internal bool CellShown(int cell) => !IsMonth || Owner.NTDayCellShown(Calendar, CellDate(cell), Unit);

        internal NTCalendarCellAccessibleObject? FindCell(DateTime date)
        {
            int cells = Rows * Columns;
            for (int cell = 0; cell < cells; cell++)
            {
                if (CellShown(cell) && SameUnit(CellDate(cell), date))
                {
                    return ((NTCalendarRowAccessibleObject)GetChild(cell / Columns + (IsMonth ? 1 : 0))!).Cell(cell % Columns) as NTCalendarCellAccessibleObject;
                }
            }

            return null;
        }

        internal bool SameUnit(DateTime a, DateTime b) => Owner._ntView switch
        {
            NTCalendarView.Month => a.Date == b.Date,
            NTCalendarView.Year => a.Year == b.Year && a.Month == b.Month,
            NTCalendarView.Decade => a.Year == b.Year,
            _ => a.Year / 10 == b.Year / 10,
        };
    }

    /// <summary>A row of a calendar: the day names (row -1) or a week (a row of months, years or decades).</summary>
    internal sealed class NTCalendarRowAccessibleObject : AccessibleObject
    {
        private readonly NTCalendarAccessibleObject _calendar;
        private readonly int _row;
        private readonly List<AccessibleObject> _cells = [];

        internal NTCalendarRowAccessibleObject(NTCalendarAccessibleObject calendar, int row)
        {
            _calendar = calendar;
            _row = row;
        }

        public override AccessibleObject? Parent => _calendar;

        public override AccessibleRole Role => AccessibleRole.Row;

        public override string? Name
        {
            get
            {
                if (_row < 0)
                {
                    return null;
                }

                // A week: its number, as the native calendar names it.
                return _calendar.IsMonth
                    ? string.Format(CultureInfo.CurrentCulture, SR.MonthCalendarWeekNumberDescription,
                        CultureInfo.CurrentCulture.Calendar.GetWeekOfYear(_calendar.CellDate(_row * 7), CalendarWeekRule.FirstDay, _calendar.Owner.NTFirstDayOfWeek))
                    : null;
            }

            set { }
        }

        public override Rectangle Bounds
        {
            get
            {
                MonthCalendar owner = _calendar.Owner;
                if (!owner.IsHandleCreated || !owner.Visible)
                {
                    return Rectangle.Empty;
                }

                Rectangle first = Cell(0).Bounds;
                Rectangle last = Cell(_calendar.Columns - 1).Bounds;
                return first.IsEmpty ? last : last.IsEmpty ? first : Rectangle.Union(first, last);
            }
        }

        public override AccessibleStates State => _calendar.Owner.Enabled ? AccessibleStates.None : AccessibleStates.Unavailable;

        public override int GetChildCount() => _calendar.Columns;

        public override AccessibleObject? GetChild(int index) => index >= 0 && index < _calendar.Columns ? Cell(index) : null;

        internal AccessibleObject Cell(int column)
        {
            while (_cells.Count <= column)
            {
                _cells.Add(_row < 0
                    ? new NTCalendarDayOfWeekAccessibleObject(_calendar, this, _cells.Count)
                    : new NTCalendarCellAccessibleObject(_calendar, this, _row * _calendar.Columns + _cells.Count));
            }

            return _cells[column];
        }
    }

    /// <summary>A day name of a month (a column header).</summary>
    internal sealed class NTCalendarDayOfWeekAccessibleObject : AccessibleObject
    {
        private readonly NTCalendarAccessibleObject _calendar;
        private readonly AccessibleObject _row;
        private readonly int _column;

        internal NTCalendarDayOfWeekAccessibleObject(NTCalendarAccessibleObject calendar, AccessibleObject row, int column)
        {
            _calendar = calendar;
            _row = row;
            _column = column;
        }

        public override AccessibleObject? Parent => _row;

        public override AccessibleRole Role => AccessibleRole.ColumnHeader;

        private DayOfWeek Day => (DayOfWeek)(((int)_calendar.Owner.NTFirstDayOfWeek + _column) % 7);

        public override string? Name
        {
            get => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(Day);
            set { }
        }

        public override Rectangle Bounds
        {
            get
            {
                MonthCalendar owner = _calendar.Owner;
                if (!owner.IsHandleCreated || !owner.Visible)
                {
                    return Rectangle.Empty;
                }

                Rectangle cell = owner.NTCellBounds(_calendar.Calendar, _column);
                int height = owner.NTMetrics.DayOfWeekHeight;
                return owner.RectangleToScreen(new Rectangle(cell.X, cell.Y - height, cell.Width, height));
            }
        }

        public override AccessibleStates State => AccessibleStates.ReadOnly;

        internal override (int Row, int Column) NTCellPosition => (-1, _column);
    }

    /// <summary>A day (or a month, a year, a decade) of a calendar.</summary>
    internal sealed class NTCalendarCellAccessibleObject : AccessibleObject
    {
        private readonly NTCalendarAccessibleObject _calendar;
        private readonly AccessibleObject _row;
        private readonly int _cell;

        internal NTCalendarCellAccessibleObject(NTCalendarAccessibleObject calendar, AccessibleObject row, int cell)
        {
            _calendar = calendar;
            _row = row;
            _cell = cell;
        }

        private MonthCalendar Owner => _calendar.Owner;

        internal DateTime Date => _calendar.CellDate(_cell);

        public override AccessibleObject? Parent => _row;

        public override AccessibleRole Role => AccessibleRole.Cell;

        public override string? Name
        {
            get
            {
                DateTime date = Date;
                return Owner._ntView switch
                {
                    NTCalendarView.Month => date.ToString(CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern, CultureInfo.CurrentCulture),
                    NTCalendarView.Year => date.ToString(CultureInfo.CurrentCulture.DateTimeFormat.YearMonthPattern, CultureInfo.CurrentCulture),
                    NTCalendarView.Decade => date.Year.ToString(CultureInfo.CurrentCulture),
                    _ => $"{date.Year}-{date.Year + 9}",
                };
            }

            set { }
        }

        public override string DefaultAction => SR.AccessibleActionClick;

        public override Rectangle Bounds
            => Owner.IsHandleCreated && Owner.Visible ? Owner.RectangleToScreen(Owner.NTCellBounds(_calendar.Calendar, _cell)) : Rectangle.Empty;

        public override AccessibleStates State
        {
            get
            {
                if (!_calendar.CellShown(_cell))
                {
                    return AccessibleStates.Invisible;
                }

                DateTime date = Date;
                AccessibleStates states = AccessibleStates.Selectable | AccessibleStates.Focusable | AccessibleStates.ReadOnly;
                if (!Owner.Enabled || !Owner.NTInRange(date) && Owner._ntView == NTCalendarView.Month)
                {
                    states |= AccessibleStates.Unavailable;
                }

                if (Owner._ntView == NTCalendarView.Month && date.Date >= Owner._selectionStart.Date && date.Date <= Owner._selectionEnd.Date)
                {
                    states |= AccessibleStates.Selected;
                }

                if (Owner.Focused && _calendar.SameUnit(date, Owner._ntCursor))
                {
                    states |= AccessibleStates.Focused;
                }

                return states;
            }
        }

        public override void DoDefaultAction() => Select(AccessibleSelection.TakeSelection);

        public override void Select(AccessibleSelection flags)
        {
            MonthCalendar owner = Owner;
            if (!owner.Enabled)
            {
                return;
            }

            if ((flags & AccessibleSelection.TakeFocus) != 0 && owner.CanFocus)
            {
                owner.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) == 0)
            {
                return;
            }

            DateTime date = Date;
            if (owner._ntView != NTCalendarView.Month)
            {
                // A month, a year or a decade: shows it, as a click does.
                owner.NTZoomIn(date);
            }
            else if (owner.NTInRange(date))
            {
                owner._ntCursor = date.Date;
                owner.SetSelectionRange(date.Date, date.Date);
            }

            owner.Invalidate();
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
            => (states & AccessibleStates.Unavailable) != 0 ? PlatformAccessibleActions.None : PlatformAccessibleActions.Select | PlatformAccessibleActions.Invoke;

        internal override (int Row, int Column) NTCellPosition => (_cell / _calendar.Columns, _cell % _calendar.Columns);
    }
}
