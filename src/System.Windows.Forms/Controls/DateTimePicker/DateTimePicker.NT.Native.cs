// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The native drop-down of mobile platforms: the system date picker (and time picker for the time fields) instead of
// the month calendar popup (IPlatformDevice.DateTimePicker).
public partial class DateTimePicker
{
    private bool _nativePicker = true;

    /// <summary>
    ///  WinForms-NT: whether the drop-down opens the system date and time pickers on platforms that have them
    ///  (Android: DatePickerDialog, and TimePickerDialog when the format shows the time; a time-only format opens the
    ///  time picker; iOS: UIDatePicker; a phone or tablet browser, WebAssembly or remote: the browser's own picker).
    ///  <see langword="true"/> by default; <see langword="false"/> keeps the month calendar drop-down.
    ///  Desktop platforms and desktop browsers always show the month calendar; <see cref="NativeUI.DateTimePicker"/> set to
    ///  <see cref="NativeUIMode.Nt"/> keeps it for every picker.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [Description("WinForms-NT: whether the drop-down opens the system date and time pickers on mobile platforms.")]
    public bool NativePicker
    {
        get => _nativePicker;
        set => _nativePicker = value;
    }

    /// <summary>The native pickers, when the platform has them, <see cref="NativePicker"/> is set and <see cref="NativeUI.DateTimePicker"/> is native.</summary>
    private IPlatformDateTimePicker? NTNativeDateTimePicker
        => _nativePicker && NativeUI.DateTimePicker == NativeUIMode.Native && NTPlatform.IsInitialized ? NTPlatform.Current.Device?.DateTimePicker : null;

    /// <summary>
    ///  Shows the native pickers (after DTN_DROPDOWN): the date, then the time when the format has time fields; a
    ///  time-only format shows the time picker. The value changes like a selection in the calendar (ValueChanged), then
    ///  the drop-down closes (CloseUp). A cancelled picker leaves the value unchanged.
    /// </summary>
    private async void NTDropDownNative(IPlatformDateTimePicker picker)
    {
        bool hasDate = _ntFields.Any(f => f.Kind is NTFieldKind.Year or NTFieldKind.Month or NTFieldKind.Day or NTFieldKind.DayOfWeek);
        bool hasTime = _ntFields.Any(f => f.Kind is NTFieldKind.Hour12 or NTFieldKind.Hour24 or NTFieldKind.Minute or NTFieldKind.Second);
        if (!hasDate && !hasTime)
        {
            hasDate = true;
        }

        Invalidate();
        bool calendar = false;
        try
        {
            DateTime value = NTClamp(_ntTime);
            DateTime date = value.Date;
            if (hasDate)
            {
                DateTime? picked = await NTDeviceTasks.OnUIThread(picker.PickDateAsync(date, _ntMin.Date, _ntMax.Date), null);
                if (picked is null || IsDisposed || !_ntDroppedDown)
                {
                    return;
                }

                date = picked.Value.Date;
                if (!hasTime)
                {
                    NTUserChange(date + value.TimeOfDay, valid: true);
                    return;
                }
            }

            bool is24Hour = !_ntFields.Any(f => f.Kind is NTFieldKind.Hour12 or NTFieldKind.AmPm);
            TimeSpan? time = await NTDeviceTasks.OnUIThread(picker.PickTimeAsync(value.TimeOfDay, is24Hour), null);
            if (IsDisposed || !_ntDroppedDown)
            {
                return;
            }

            if (time is null)
            {
                // The date chosen before a cancelled time picker is kept.
                if (hasDate && date != value.Date)
                {
                    NTUserChange(date + value.TimeOfDay, valid: true);
                }

                return;
            }

            NTUserChange(date + new TimeSpan(time.Value.Hours, time.Value.Minutes, hasDateSeconds() ? value.Second : 0), valid: true);
        }
        catch (NotSupportedException) when (!IsDisposed && _ntDroppedDown)
        {
            // The browser did not open its picker: the month calendar instead.
            calendar = true;
        }
        finally
        {
            if (calendar)
            {
                NTShowCalendar();
            }
            else if (!IsDisposed)
            {
                NTCloseUp();
            }
        }

        bool hasDateSeconds() => _ntFields.Any(f => f.Kind is NTFieldKind.Second);
    }
}
