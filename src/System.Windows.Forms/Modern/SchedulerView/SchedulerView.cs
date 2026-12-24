// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Drawing;

namespace System.Windows.Forms;
/// <summary>
/// Displays appointments in day, week, work-week, month, agenda or resource timeline layouts.
/// </summary>
/// <remarks>
/// Dates are application-local wall-clock values, without browser time-zone conversion.
/// End dates are exclusive. Recurrences expand only within the visible range. Moving or
/// resizing a recurrence detaches that occurrence; all other occurrences retain the rule.
/// Pointer motion stays client-side. Creation, movement and resizing commit after server
/// validation and their cancellable pre-events. Tag objects never leave the server.
/// </remarks>
/// <example>
/// <code>
/// <![CDATA[
///	var scheduler = new SchedulerView { Dock = DockStyle.Fill, View = SchedulerViewMode.Week };
///	scheduler.Appointments.Add(new SchedulerAppointment {
///		Text = "Planning", Start = DateTime.Today.AddHours(9), End = DateTime.Today.AddHours(10)
///	});
///	scheduler.AppointmentCreating += (s, e) => e.Appointment.Text = "New meeting";
///	Controls.Add(scheduler);
/// ]]>
/// </code>
/// </example>
[DefaultProperty(nameof(Appointments)), DefaultEvent(nameof(AppointmentClick))]
[Description("Displays appointments in calendar and resource timeline layouts.")]
[Category("Modern")]
[ToolboxItem(true)]
public partial class SchedulerView : Control
{

    #region Constructors

    /// <summary>
    /// Initializes an editable weekly scheduler with thirty-minute slots.
    /// </summary>
    public SchedulerView()
    {
        appointments.Changed += DataChanged;
        resources.Changed += DataChanged;
        InitializeNT();
    }

    #endregion

    #region Events

    private static readonly object s_appointmentClickEvent = new();
    private static readonly object s_appointmentCreatingEvent = new();
    private static readonly object s_appointmentDoubleClickEvent = new();
    private static readonly object s_appointmentMovedEvent = new();
    private static readonly object s_appointmentMovingEvent = new();
    private static readonly object s_appointmentResizedEvent = new();
    private static readonly object s_appointmentResizingEvent = new();
    private static readonly object s_rangeChangedEvent = new();
    private static readonly object s_slotDoubleClickEvent = new();
    private static readonly object s_viewChangedEvent = new();

    /// <summary>
    /// Occurs before a dragged range becomes an appointment; set Cancel to reject it.
    /// </summary>
    [Category("Behavior"), Description("Occurs before a dragged range becomes an appointment; set Cancel to reject it.")]
    public event EventHandler<SchedulerAppointmentChangingEventArgs> AppointmentCreating
    {
        add => Events.AddHandler(s_appointmentCreatingEvent, value);
        remove => Events.RemoveHandler(s_appointmentCreatingEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentCreating event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentCreating(SchedulerAppointmentChangingEventArgs e) => ((EventHandler<SchedulerAppointmentChangingEventArgs>)Events[s_appointmentCreatingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs before an occurrence is moved; set Cancel to reject it.
    /// </summary>
    [Category("Behavior"), Description("Occurs before an occurrence is moved; set Cancel to reject it.")]
    public event EventHandler<SchedulerAppointmentChangingEventArgs> AppointmentMoving
    {
        add => Events.AddHandler(s_appointmentMovingEvent, value);
        remove => Events.RemoveHandler(s_appointmentMovingEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentMoving event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentMoving(SchedulerAppointmentChangingEventArgs e) => ((EventHandler<SchedulerAppointmentChangingEventArgs>)Events[s_appointmentMovingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs before an occurrence is resized; set Cancel to reject it.
    /// </summary>
    [Category("Behavior"), Description("Occurs before an occurrence is resized; set Cancel to reject it.")]
    public event EventHandler<SchedulerAppointmentChangingEventArgs> AppointmentResizing
    {
        add => Events.AddHandler(s_appointmentResizingEvent, value);
        remove => Events.RemoveHandler(s_appointmentResizingEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentResizing event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentResizing(SchedulerAppointmentChangingEventArgs e) => ((EventHandler<SchedulerAppointmentChangingEventArgs>)Events[s_appointmentResizingEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after an occurrence is moved.
    /// </summary>
    [Category("Behavior"), Description("Occurs after an occurrence is moved.")]
    public event EventHandler<SchedulerAppointmentEventArgs> AppointmentMoved
    {
        add => Events.AddHandler(s_appointmentMovedEvent, value);
        remove => Events.RemoveHandler(s_appointmentMovedEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentMoved event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentMoved(SchedulerAppointmentEventArgs e) => ((EventHandler<SchedulerAppointmentEventArgs>)Events[s_appointmentMovedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after an occurrence is resized.
    /// </summary>
    [Category("Behavior"), Description("Occurs after an occurrence is resized.")]
    public event EventHandler<SchedulerAppointmentEventArgs> AppointmentResized
    {
        add => Events.AddHandler(s_appointmentResizedEvent, value);
        remove => Events.RemoveHandler(s_appointmentResizedEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentResized event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentResized(SchedulerAppointmentEventArgs e) => ((EventHandler<SchedulerAppointmentEventArgs>)Events[s_appointmentResizedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when an appointment is activated.
    /// </summary>
    [Category("Behavior"), Description("Occurs when an appointment is activated.")]
    public event EventHandler<SchedulerAppointmentEventArgs> AppointmentClick
    {
        add => Events.AddHandler(s_appointmentClickEvent, value);
        remove => Events.RemoveHandler(s_appointmentClickEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentClick event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentClick(SchedulerAppointmentEventArgs e) => ((EventHandler<SchedulerAppointmentEventArgs>)Events[s_appointmentClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when an appointment is double-clicked.
    /// </summary>
    [Category("Behavior"), Description("Occurs when an appointment is double-clicked.")]
    public event EventHandler<SchedulerAppointmentEventArgs> AppointmentDoubleClick
    {
        add => Events.AddHandler(s_appointmentDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_appointmentDoubleClickEvent, value);
    }

    /// <summary>
    /// Raises the AppointmentDoubleClick event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnAppointmentDoubleClick(SchedulerAppointmentEventArgs e) => ((EventHandler<SchedulerAppointmentEventArgs>)Events[s_appointmentDoubleClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs when an empty slot is double-clicked or activated with Enter.
    /// </summary>
    [Category("Behavior"), Description("Occurs when an empty slot is double-clicked or activated with Enter.")]
    public event EventHandler<SchedulerSlotEventArgs> SlotDoubleClick
    {
        add => Events.AddHandler(s_slotDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_slotDoubleClickEvent, value);
    }

    /// <summary>
    /// Raises the SlotDoubleClick event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnSlotDoubleClick(SchedulerSlotEventArgs e) => ((EventHandler<SchedulerSlotEventArgs>)Events[s_slotDoubleClickEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after the calendar layout changes.
    /// </summary>
    [Category("Behavior"), Description("Occurs after the calendar layout changes.")]
    public event EventHandler<EventArgs> ViewChanged
    {
        add => Events.AddHandler(s_viewChangedEvent, value);
        remove => Events.RemoveHandler(s_viewChangedEvent, value);
    }

    /// <summary>
    /// Raises the ViewChanged event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnViewChanged(EventArgs e) => ((EventHandler<EventArgs>)Events[s_viewChangedEvent])?.Invoke(this, e);

    /// <summary>
    /// Occurs after the visible date range changes.
    /// </summary>
    [Category("Behavior"), Description("Occurs after the visible date range changes.")]
    public event EventHandler<EventArgs> RangeChanged
    {
        add => Events.AddHandler(s_rangeChangedEvent, value);
        remove => Events.RemoveHandler(s_rangeChangedEvent, value);
    }

    /// <summary>
    /// Raises the RangeChanged event.
    /// </summary>
    /// <param name="e">The event data.</param>
    protected virtual void OnRangeChanged(EventArgs e) => ((EventHandler<EventArgs>)Events[s_rangeChangedEvent])?.Invoke(this, e);

    #endregion

    #region Properties

    /// <summary>
    /// Calendar layout.
    /// </summary>
    [Category("Behavior"), Description("Calendar layout."), DefaultValue(SchedulerViewMode.Week)]
    public SchedulerViewMode View
    {
        get => view;
        set { if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SchedulerViewMode)); if (view == value) return; view = value; Changed(); OnViewChanged(EventArgs.Empty); OnRangeChanged(EventArgs.Empty); }
    }

    /// <summary>
    /// Anchor date used to determine the visible calendar range.
    /// </summary>
    [Category("Behavior"), Description("Anchor date used to determine the visible calendar range.")]
    public DateTime Date
    {
        get => date;
        set { value = value.Date; if (value.Year < 2 || value.Year > 9998) throw new ArgumentOutOfRangeException(nameof(value)); if (date == value) return; date = value; Changed(); OnRangeChanged(EventArgs.Empty); }
    }

    /// <summary>
    /// First visible hour, inclusive, from 0 through 23.
    /// </summary>
    [Category("Behavior"), Description("First visible hour, inclusive, from 0 through 23."), DefaultValue(8)]
    public int StartHour
    {
        get => startHour;
        set { if (value < 0 || value >= EndHour) throw new ArgumentOutOfRangeException(nameof(value)); if (startHour == value) return; startHour = value; Changed(); }
    }

    /// <summary>
    /// Last visible hour, exclusive, from 1 through 24.
    /// </summary>
    [Category("Behavior"), Description("Last visible hour, exclusive, from 1 through 24."), DefaultValue(18)]
    public int EndHour
    {
        get => endHour;
        set { if (value > 24 || value <= StartHour) throw new ArgumentOutOfRangeException(nameof(value)); if (endHour == value) return; endHour = value; Changed(); }
    }

    /// <summary>
    /// Slot duration in minutes; a positive divisor of 60.
    /// </summary>
    [Category("Behavior"), Description("Slot duration in minutes; a positive divisor of 60."), DefaultValue(30)]
    public int SlotDuration
    {
        get => slotDuration;
        set { if (value < 1 || value > 60 || 60 % value != 0) throw new ArgumentOutOfRangeException(nameof(value)); if (slotDuration == value) return; slotDuration = value; Changed(); }
    }

    /// <summary>
    /// Shows the current time marker using application-local time.
    /// </summary>
    [Category("Behavior"), Description("Shows the current time marker using application-local time."), DefaultValue(true)]
    public bool ShowCurrentTime
    {
        get => showCurrentTime;
        set { if (showCurrentTime == value) return; showCurrentTime = value; Changed(); }
    }

    /// <summary>
    /// Allows pointer range selection to create appointments.
    /// </summary>
    [Category("Behavior"), Description("Allows pointer range selection to create appointments."), DefaultValue(true)]
    public bool AllowCreate
    {
        get => allowCreate;
        set { if (allowCreate == value) return; allowCreate = value; Changed(); }
    }

    /// <summary>
    /// Allows appointments to move between times and resources.
    /// </summary>
    [Category("Behavior"), Description("Allows appointments to move between times and resources."), DefaultValue(true)]
    public bool AllowMove
    {
        get => allowMove;
        set { if (allowMove == value) return; allowMove = value; Changed(); }
    }

    /// <summary>
    /// Allows appointments to be resized from their trailing edge.
    /// </summary>
    [Category("Behavior"), Description("Allows appointments to be resized from their trailing edge."), DefaultValue(true)]
    public bool AllowResize
    {
        get => allowResize;
        set { if (allowResize == value) return; allowResize = value; Changed(); }
    }

    /// <summary>
    /// Owned appointments. Item edits refresh the client automatically.
    /// </summary>
    [Category("Behavior"), Description("Owned appointments. Item edits refresh the client automatically.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Design.DesignerActionList]
    public AppointmentCollection Appointments => appointments;

    /// <summary>
    /// Owned resources displayed as timeline rows.
    /// </summary>
    [Category("Behavior"), Description("Owned resources displayed as timeline rows.")]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    public ResourceCollection Resources => resources;

    /// <summary>
    /// Inclusive first visible date.
    /// </summary>
    [Category("Behavior"), Description("Inclusive first visible date.")]
    [Browsable(false)]
    public DateTime RangeStart => GetRange().Start;

    /// <summary>
    /// Exclusive date after the last visible date.
    /// </summary>
    [Category("Behavior"), Description("Exclusive date after the last visible date.")]
    [Browsable(false)]
    public DateTime RangeEnd => GetRange().End;

    /// <summary>
    /// Gets or sets the initial title of a user-created appointment.
    /// </summary>
    /// <remarks>
    /// The default is null, which uses the built-in text for the current UI culture.
    /// An empty string suppresses the text without disabling the operation.
    /// The title is assigned before <see cref="AppointmentCreating" /> is raised, so the handler
    /// can replace it. Changing this property does not rename existing appointments.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///	var control = new SchedulerView();
    ///	control.NewAppointmentText = "Meeting";
    ///	control.NewAppointmentText = null; // Restore the built-in localized text.
    /// ]]>
    /// </code>
    /// </example>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides NewAppointmentText. Null uses the built-in localized text; an empty string suppresses the text.")]
    public string NewAppointmentText
    {
        get => newAppointmentText;
        set
        {
            if (newAppointmentText == value) return;
            newAppointmentText = value;
            Changed();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Today" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Today”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string TodayText
    {
        get => todayText;
        set
        {
            if (todayText == value) return;
            todayText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Day" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Day”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string DayText
    {
        get => dayText;
        set
        {
            if (dayText == value) return;
            dayText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Week" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Week”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string WeekText
    {
        get => weekText;
        set
        {
            if (weekText == value) return;
            weekText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Work week" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Work week”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string WorkWeekText
    {
        get => workWeekText;
        set
        {
            if (workWeekText == value) return;
            workWeekText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Month" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Month”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string MonthText
    {
        get => monthText;
        set
        {
            if (monthText == value) return;
            monthText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Agenda" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Agenda”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string AgendaText
    {
        get => agendaText;
        set
        {
            if (agendaText == value) return;
            agendaText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Timeline" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Timeline”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string TimelineText
    {
        get => timelineText;
        set
        {
            if (timelineText == value) return;
            timelineText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "All day" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “All day”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string AllDayText
    {
        get => allDayText;
        set
        {
            if (allDayText == value) return;
            allDayText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "No appointments" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “No appointments”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string NoAppointmentsText
    {
        get => noAppointmentsText;
        set
        {
            if (noAppointmentsText == value) return;
            noAppointmentsText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Resource" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Resource”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string ResourceText
    {
        get => resourceText;
        set
        {
            if (resourceText == value) return;
            resourceText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Unassigned" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Unassigned”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string UnassignedText
    {
        get => unassignedText;
        set
        {
            if (unassignedText == value) return;
            unassignedText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Previous period" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Previous period”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string PreviousPeriodText
    {
        get => previousPeriodText;
        set
        {
            if (previousPeriodText == value) return;
            previousPeriodText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Next period" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Next period”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string NextPeriodText
    {
        get => nextPeriodText;
        set
        {
            if (nextPeriodText == value) return;
            nextPeriodText = value;
            InvalidateView();
        }
    }

    /// <summary>
    /// Gets or sets the localized override for the "Current time" text.
    /// </summary>
    /// <remarks>
    /// The default is null, which selects the built-in translation for the current UI culture.
    /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
    /// </remarks>
    [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Current time”. Null selects the current UI culture; an empty string suppresses the caption.")]
    public string CurrentTimeText
    {
        get => currentTimeText;
        set
        {
            if (currentTimeText == value) return;
            currentTimeText = value;
            InvalidateView();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Navigates one visible period forward or backward.
    /// </summary>
    /// <param name="direction">Either -1 for previous or 1 for next.</param>
    public void Navigate(int direction)
    {
        if (direction != -1 && direction != 1) throw new ArgumentOutOfRangeException(nameof(direction));
        Date = View == SchedulerViewMode.Month ? Date.AddMonths(direction) : Date.AddDays(direction * (View == SchedulerViewMode.Day || View == SchedulerViewMode.Timeline ? 1 : 7));
    }

    /// <summary>
    /// Navigates to the current application date.
    /// </summary>
    public void Today() => Date = DateTime.Today;

    /// <summary>
    /// Returns the visible occurrences in chronological order.
    /// </summary>
    /// <remarks>
    /// Results retain the source appointment and expanded dates. Rules use the original
    /// day of month, clamped to the target month, without cumulative end-of-month drift.
    /// Invalid zero or negative appointment durations are ignored until corrected.
    /// </remarks>
    /// <returns>Visible occurrence descriptions.</returns>
    public IReadOnlyList<SchedulerAppointmentEventArgs> GetOccurrences()
    {
        var range = GetRange();
        var result = new List<SchedulerAppointmentEventArgs>();
        foreach (var item in Appointments)
        {
            if (item.End <= item.Start) continue;
            var duration = item.End - item.Start;
            var rule = item.Recurrence;
            int first = 0;
            if (rule != null)
            {
                var earliest = range.Start.Ticks > duration.Ticks ? range.Start - duration : DateTime.MinValue;
                var delta = Math.Max(0, (earliest - item.Start).TotalDays);
                first = rule.Frequency switch {
                    SchedulerRecurrenceFrequency.Daily => (int)(delta / rule.Interval),
                    SchedulerRecurrenceFrequency.Weekly => (int)(delta / (7d * rule.Interval)),
                    SchedulerRecurrenceFrequency.Monthly => Math.Max(0, ((earliest.Year - item.Start.Year) * 12 + earliest.Month - item.Start.Month) / rule.Interval - 1),
                    _ => Math.Max(0, (earliest.Year - item.Start.Year) / rule.Interval - 1)
                };
            }
            for (int i = first; ; i++)
            {
                if (rule == null && i > 0 || rule != null && rule.Count > 0 && i >= rule.Count) break;
                DateTime start;
                try { start = rule == null ? item.Start : rule.Frequency switch {
                    SchedulerRecurrenceFrequency.Daily => item.Start.AddDays((double)i * rule.Interval),
                    SchedulerRecurrenceFrequency.Weekly => item.Start.AddDays((double)i * rule.Interval * 7),
                    SchedulerRecurrenceFrequency.Monthly => item.Start.AddMonths(checked(i * rule.Interval)),
                    _ => item.Start.AddYears(checked(i * rule.Interval))
                }; } catch (ArgumentOutOfRangeException) { break; } catch (OverflowException) { break; }
                if (start >= range.End || rule?.Until != null && start.Date > rule.Until.Value.Date) break;
                if (DateTime.MaxValue - start < duration) break;
                var end = start + duration;
                if (end > range.Start && !item.ExcludedStarts.Contains(start)) result.Add(new SchedulerAppointmentEventArgs(item, start, start, end, item.ResourceId));
                if (result.Count > 10000) throw new InvalidOperationException("The visible range contains more than 10000 occurrences.");
            }
        }
        return result.OrderBy(x => x.Start).ThenBy(x => x.Appointment.Id).ToArray();
    }

    #endregion

    #region Implementation

    private string todayText;
    private string dayText;
    private string weekText;
    private string workWeekText;
    private string monthText;
    private string agendaText;
    private string timelineText;
    private string allDayText;
    private string noAppointmentsText;
    private string resourceText;
    private string unassignedText;
    private string previousPeriodText;
    private string nextPeriodText;
    private string currentTimeText;

    private string newAppointmentText;

    private readonly AppointmentCollection appointments = new AppointmentCollection();
    private readonly ResourceCollection resources = new ResourceCollection();
    private int revision;
    private SchedulerViewMode view = SchedulerViewMode.Week;
    private DateTime date = DateTime.Today;
    private int startHour = 8;
    private int endHour = 18;
    private int slotDuration = 30;
    private bool showCurrentTime = true;
    private bool allowCreate = true;
    private bool allowMove = true;
    private bool allowResize = true;

    private void DataChanged(object sender, EventArgs e) => Changed();

    private bool ShouldSerializeDate() => Date != DateTime.Today;

    private void ResetDate() => Date = DateTime.Today;

    private void Changed() { revision++; InvalidateView(); }

    private (DateTime Start, DateTime End) GetRange()
    {
        var start = Date.Date;
        switch (View)
        {
            case SchedulerViewMode.Week:
            case SchedulerViewMode.WorkWeek: start = start.AddDays(-((int)start.DayOfWeek + 6) % 7); return (start, start.AddDays(View == SchedulerViewMode.WorkWeek ? 5 : 7));
            case SchedulerViewMode.Month: start = new DateTime(start.Year, start.Month, 1); start = start.AddDays(-((int)start.DayOfWeek + 6) % 7); return (start, start.AddDays(42));
            case SchedulerViewMode.Agenda: return (start, start.AddDays(7));
            default: return (start, start.AddDays(1));
        }
    }

    // The web events of the control (appointmentClick, slotDoubleClick, create, move, resize, navigate) are raised
    // by the managed interaction code (SchedulerView.NT.cs) through these methods, with the same validation.

    private bool TrySlot(DateTime start, DateTime end, string resource)
    {
        resource ??= "";
        return end > start && start >= RangeStart && start < RangeEnd && (end - start).TotalDays <= 366 &&
            (resource.Length == 0 || Resources.Select(x => x.Id).Contains(resource)) && start.Second == 0 && end.Second == 0;
    }

    private void ProcessSlotDoubleClick(DateTime start, DateTime end, string resource)
    {
        if (Enabled && TrySlot(start, end, resource)) OnSlotDoubleClick(new SchedulerSlotEventArgs(start, end, resource ?? ""));
    }

    private void ProcessCreate(DateTime start, DateTime end, string resource, bool allDay)
    {
        resource ??= "";
        if (!Enabled || !AllowCreate || !TrySlot(start, end, resource) || start.Minute % SlotDuration != 0 || end.Minute % SlotDuration != 0) { InvalidateView(); return; }
        var item = new SchedulerAppointment { Start = start, End = end, ResourceId = resource, Text = ControlText.Get("SchedulerViewDefaultNewAppointmentText", NewAppointmentText), AllDay = View == SchedulerViewMode.Month || allDay };
        var args = new SchedulerAppointmentChangingEventArgs(item, start, start, end, resource);
        OnAppointmentCreating(args);
        if (!args.Cancel && item.End > item.Start && item.Owner == null) Appointments.Add(item);
        InvalidateView();
    }

    private void ProcessChange(SchedulerAppointmentEventArgs occurrence, DateTime start, DateTime end, string resource, bool resize)
    {
        resource ??= "";
        if (!Enabled || !(resize ? AllowResize : AllowMove) || !TrySlot(start, end, resource)) { InvalidateView(); return; }
        if (occurrence == null || occurrence.Appointment.AllDay && (start.TimeOfDay != TimeSpan.Zero || end.TimeOfDay != TimeSpan.Zero) || resize && (start != occurrence.Start || resource != occurrence.ResourceId) || !resize && end - start != occurrence.End - occurrence.Start) { InvalidateView(); return; }
        var args = new SchedulerAppointmentChangingEventArgs(occurrence.Appointment, occurrence.Start, start, end, resource);
        int before = revision;
        if (resize) OnAppointmentResizing(args); else OnAppointmentMoving(args);
        if (args.Cancel || before != revision) { InvalidateView(); return; }
        var item = occurrence.Appointment;
        if (item.Recurrence != null)
        {
            item.ExcludedStarts.Add(occurrence.Start);
            item = new SchedulerAppointment { Text = item.Text, Tone = item.Tone, AllDay = item.AllDay, Tag = item.Tag, Start = start, End = end, ResourceId = resource };
            Appointments.Add(item);
        }
        else { item.Start = start; item.End = end; item.ResourceId = resource; }
        var committed = new SchedulerAppointmentEventArgs(item, occurrence.Start, start, end, resource);
        if (resize) OnAppointmentResized(committed); else OnAppointmentMoved(committed);
        Changed();
    }

    private void ProcessNavigate(string action)
    {
        if (!Enabled) return;
        try
        {
            if (action == "today") Today();
            else if (action == "next" || action == "previous") Navigate(action == "next" ? 1 : -1);
            else if (Enum.TryParse<SchedulerViewMode>(action, out var mode) && mode.IsDefined()) View = mode;
        }
        catch (ArgumentOutOfRangeException) { InvalidateView(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { appointments.Changed -= DataChanged; resources.Changed -= DataChanged; DisposeNT(); }
        base.Dispose(disposing);
    }

    #endregion


}
