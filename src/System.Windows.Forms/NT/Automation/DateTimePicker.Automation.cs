// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a date and time picker and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class DateTimePicker : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_dateTimePickerActions = new(
        NTAutomationActions.Action<DateTimePicker>("select_date", "Sets the date (and the time, when given), as the user's choice would (ValueChanged runs; the check box is checked).",
            [NTAutomation.Parameter("date", typeof(string), "yyyy-MM-dd, yyyy-MM-ddTHH:mm[:ss] (the time where the format shows it), or HH:mm[:ss] for the time alone.")], (d, a) =>
        {
            (DateTime given, bool hasDate, bool hasTime) = NTAutomation.DateAndTime(a, "date");
            DateTime current = d.Value;
            DateTime value = (hasDate ? given.Date : current.Date) + (hasTime ? given.TimeOfDay : current.TimeOfDay);
            return d.NTAutomationSet(NTAutomation.DateInRange(value, d.MinDate, d.MaxDate));
        }),
        NTAutomationActions.Action<DateTimePicker>("check", "Checks or unchecks its check box (ShowCheckBox): unchecked, it has no value.",
            [NTAutomation.Parameter("state", typeof(string), "checked (default) or unchecked.", required: false)], (d, a) =>
        {
            if (!d.ShowCheckBox)
            {
                throw new NTAutomationException("the date picker has no check box (ShowCheckBox is false)");
            }

            d.NTAutomationEnabled();
            d.Checked = NTAutomation.State(NTAutomation.Text(a, "state")) != CheckState.Unchecked;
            return new Dictionary<string, object?> { ["checked"] = d.Checked, ["text"] = d.Text };
        }),
        NTAutomationActions.Action<DateTimePicker>("expand", "Opens the drop-down calendar.", [], (d, a) =>
        {
            d.NTAutomationEnabled();
            d.NTDropDown();
            return new Dictionary<string, object?> { ["dropped_down"] = d.NTDroppedDown };
        }),
        NTAutomationActions.Action<DateTimePicker>("collapse", "Closes the drop-down calendar.", [], (d, a) =>
        {
            d.NTCloseUp();
            return new Dictionary<string, object?> { ["dropped_down"] = d.NTDroppedDown };
        }),
        NTAutomationActions.Action<DateTimePicker>("click_date", "Opens the drop-down calendar and clicks a day's cell, as the user would (the calendar closes, ValueChanged runs).",
            [NTAutomation.Parameter("date", typeof(string), "The date, yyyy-MM-dd.")], (d, a) =>
        {
            (DateTime date, bool hasDate, _) = NTAutomation.DateAndTime(a, "date");
            if (!hasDate)
            {
                throw new NTAutomationException("the argument 'date' must be a date yyyy-MM-dd");
            }

            NTAutomation.DateInRange(date.Date, d.MinDate.Date, d.MaxDate.Date);
            d.NTAutomationEnabled();
            if (d.ShowUpDown)
            {
                throw new NTAutomationException("the date picker has no drop-down calendar (ShowUpDown): use select_date");
            }

            d.NTDropDown();
            MonthCalendar calendar = d.NTMonthCalendar
                ?? throw new NTAutomationException("the date picker's calendar is not one WinForms-NT draws (a system picker): use select_date");
            Dictionary<string, object?> clicked = calendar.NTAutomationClickDate(date);
            clicked["value"] = NTAutomation.Iso(d.Value);
            clicked["text"] = d.Text;
            return clicked;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_dateTimePickerActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_dateTimePickerActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "DateTimePicker",
            [
                ("Text", Text), ("Value", NTAutomation.Iso(Value, NTAutomationShowsTime)), ("MinDate", NTAutomation.Iso(MinDate, time: false)),
                ("MaxDate", NTAutomation.Iso(MaxDate, time: false)), ("Checked", ShowCheckBox ? Checked : null),
            ],
            new()
            {
                ["format"] = Format.ToString(),
                ["custom_format"] = Format == DateTimePickerFormat.Custom ? CustomFormat : null,
                ["shows_time"] = NTAutomationShowsTime,
                ["show_up_down"] = ShowUpDown,
                ["dropped_down"] = NTDroppedDown,
            });

    /// <summary>Whether the format shows a time (hours, minutes or seconds), so that the value read is given with its time.</summary>
    private bool NTAutomationShowsTime
        => NTFields.Any(f => f.Kind is NTFieldKind.Hour12 or NTFieldKind.Hour24 or NTFieldKind.Minute or NTFieldKind.Second);

    private void NTAutomationEnabled()
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the date picker '{Name}' is disabled");
        }
    }

    /// <summary>Sets the value through the user's path when the control is realized (DTN_DATETIMECHANGE: checks it, ValueChanged).</summary>
    private Dictionary<string, object?> NTAutomationSet(DateTime value)
    {
        NTAutomationEnabled();
        if (IsHandleCreated)
        {
            NTUserChange(value, valid: true);
        }
        else
        {
            Value = value;
            if (ShowCheckBox)
            {
                Checked = true;
            }
        }

        return new Dictionary<string, object?> { ["value"] = NTAutomation.Iso(Value), ["text"] = Text };
    }
}
