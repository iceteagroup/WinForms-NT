// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a scheduler and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class SchedulerView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_schedulerEvent = NTAutomation.Parameter("event", typeof(object),
        "The appointment in view: its row index (as data lists them), its id or its subject.");

    private static readonly NTAutomationActions s_schedulerViewActions = new(
        NTAutomationActions.Action<SchedulerView>("select_event", "Focuses an appointment in view, as Tab does (scrolled into view; Enter would click it).", [s_schedulerEvent], (s, a) =>
        {
            Box box = s.NTAutomationBox(NTAutomation.Required(a, "event"));
            s._focusAppointment = (box.Occurrence.Appointment.Id, box.Occurrence.Start);
            s._focusSlot = null;
            s.EnsureVisible(box.Bounds);
            s.Invalidate();
            return NTAutomationDescribe(box.Occurrence);
        }),
        NTAutomationActions.Action<SchedulerView>("click_event", "A real click on an appointment, scrolled into view first (AppointmentClick; AppointmentDoubleClick with double).",
            [s_schedulerEvent, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (s, a) =>
        {
            Box box = s.NTAutomationBox(NTAutomation.Required(a, "event"));
            s.EnsureVisible(box.Bounds);
            Rectangle area = s.ToClient(box.Bounds);
            area.Intersect(s.Viewport);
            if (!box.Compact && !box.Horizontal && area.Height > 14)
            {
                area.Height -= 8; // above the resize handle at the bottom
            }

            NTAutomation.Click(s, area, NTAutomation.Bool(a, "double", false));
            return NTAutomationDescribe(box.Occurrence);
        }),
        NTAutomationActions.Action<SchedulerView>("go_to_date", "Shows the period of a date (RangeChanged).", [NTAutomation.Parameter("date", typeof(string), "The date (2026-03-01).")], (s, a) =>
        {
            s.Date = NTAutomation.Date(a, "date");
            return s.NTAutomationRange();
        }),
        NTAutomationActions.Action<SchedulerView>("navigate", "Shows the previous or next period, or today's (as the toolbar's buttons do).",
            [NTAutomation.Parameter("direction", typeof(string), "previous, next or today.")], (s, a) =>
        {
            string direction = NTAutomation.RequiredText(a, "direction").ToLowerInvariant();
            if (direction is not ("previous" or "next" or "today"))
            {
                throw new NTAutomationException($"the direction is previous, next or today, not '{direction}'");
            }

            s.ProcessNavigate(direction);
            return s.NTAutomationRange();
        }),
        NTAutomationActions.Action<SchedulerView>("set_view", "Changes the layout (ViewChanged): Day, Week, WorkWeek, Month, Agenda or Timeline.",
            [NTAutomation.Parameter("view", typeof(string), "Day, Week, WorkWeek, Month, Agenda or Timeline.")], (s, a) =>
        {
            string view = NTAutomation.RequiredText(a, "view").Replace("_", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
            s.View = Enum.TryParse(view, ignoreCase: true, out SchedulerViewMode mode) && Enum.IsDefined(mode)
                ? mode
                : throw new NTAutomationException($"no view '{view}' ({string.Join(", ", Enum.GetNames<SchedulerViewMode>())})");
            return s.NTAutomationRange();
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_schedulerViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_schedulerViewActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per appointment in view (each occurrence of a recurring one), in chronological order: its id, subject,
    ///  start, end, resource, all day, recurring, and whether it is focused. Details: the view mode, the date and the
    ///  visible range, the resources.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        IReadOnlyList<SchedulerAppointmentEventArgs> items = NTAutomationOccurrences();
        Dictionary<string, string> resources = Resources.GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Text, StringComparer.Ordinal);
        var details = NTAutomationRange();
        details["resources"] = Resources.Select(r => new Dictionary<string, object?> { ["id"] = r.Id, ["text"] = r.Text }).ToArray();
        details["focused"] = _focusAppointment is (string id, DateTime start) ? new Dictionary<string, object?> { ["id"] = id, ["start"] = start.ToString("s", CultureInfo.InvariantCulture) } : null;

        return NTAutomation.Table(
            [
                new("Id", "The appointment's id."), new("Subject", "Its text."), new("Start", "When it starts."), new("End", "When it ends."),
                new("Resource", "Its resource (as the view shows it)."), new("AllDay", "Whether it is an all-day appointment."),
                new("Recurring", "Whether it is an occurrence of a recurring appointment."), new("Focused", "Whether it is the focused appointment."),
            ],
            items.Count, offset, limit, options, "scheduler", i =>
            {
                SchedulerAppointmentEventArgs item = items[i];
                string resource = string.IsNullOrEmpty(item.ResourceId) ? "" : resources.GetValueOrDefault(item.ResourceId, item.ResourceId);
                bool focused = _focusAppointment is (string id, DateTime start) && id == item.Appointment.Id && start == item.Start;
                bool allDay = item.Appointment.AllDay;
                object?[] shown =
                [
                    item.Appointment.Id, item.Appointment.Text, allDay ? NTAutomation.DateText(item.Start.Date) : item.Start.ToString("g", CultureInfo.CurrentCulture),
                    allDay ? NTAutomation.DateText(item.End.Date) : item.End.ToString("g", CultureInfo.CurrentCulture), resource.Length > 0 ? resource : null,
                    allDay, item.Appointment.Recurrence is not null, focused,
                ];
                object?[] raw = (object?[])shown.Clone();
                raw[2] = item.Start;
                raw[3] = item.End;
                raw[4] = string.IsNullOrEmpty(item.ResourceId) ? null : item.ResourceId;
                return (shown, raw);
            },
            details);
    }

    private IReadOnlyList<SchedulerAppointmentEventArgs> NTAutomationOccurrences()
    {
        try
        {
            return GetOccurrences();
        }
        catch (InvalidOperationException ex)
        {
            throw new NTAutomationException(ex.Message);
        }
    }

    /// <summary>The painted box of an appointment in view (the first one, for one that spans several days).</summary>
    private Box NTAutomationBox(object item)
    {
        IReadOnlyList<SchedulerAppointmentEventArgs> items = NTAutomationOccurrences();
        SchedulerAppointmentEventArgs occurrence = items[NTAutomation.Pick(items.Count, item, "appointment in view", i => items[i].Appointment.Id, i => items[i].Appointment.Text)];
        EnsureLayout();
        return _boxes.FirstOrDefault(b => b.Occurrence.Appointment == occurrence.Appointment && b.Occurrence.Start == occurrence.Start)
            ?? _boxes.FirstOrDefault(b => b.Occurrence.Appointment == occurrence.Appointment)
            ?? throw new NTAutomationException($"the appointment '{occurrence.Appointment.Text}' is not drawn (outside the visible hours?)");
    }

    private Dictionary<string, object?> NTAutomationRange() => new()
    {
        ["view"] = View.ToString(),
        ["date"] = Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["range_start"] = RangeStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["range_end"] = RangeEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["hours"] = $"{StartHour}-{EndHour}",
    };

    private static Dictionary<string, object?> NTAutomationDescribe(SchedulerAppointmentEventArgs occurrence) => new()
    {
        ["id"] = occurrence.Appointment.Id,
        ["subject"] = occurrence.Appointment.Text,
        ["start"] = occurrence.Start.ToString("s", CultureInfo.InvariantCulture),
    };
}
