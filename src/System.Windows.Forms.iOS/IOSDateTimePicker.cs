// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The system date and time pickers (<c>UIDatePicker</c>: the inline calendar for dates, wheels for times) in a sheet
///  with Cancel and Done, for the drop-down of <see cref="DateTimePicker"/>.
/// </summary>
internal sealed class IOSDateTimePicker : IPlatformDateTimePicker
{
    private readonly IOSDevice _device;

    internal IOSDateTimePicker(IOSDevice device) => _device = device;

    private static NSDate ToNSDate(DateTime value)
    {
        DateTime utc = value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime();
        return NSDate.FromTimeIntervalSinceReferenceDate((utc - new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
    }

    private static DateTime FromNSDate(NSDate date)
        => new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(date.SecondsSinceReferenceDate).ToLocalTime();

    public Task<DateTime?> PickDateAsync(DateTime value, DateTime minimum, DateTime maximum)
    {
        TaskCompletionSource<DateTime?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UIDatePicker picker = new()
        {
            Mode = UIDatePickerMode.Date,
            PreferredDatePickerStyle = UIDatePickerStyle.Inline,
            MinimumDate = ToNSDate(minimum.Date),
            MaximumDate = ToNSDate(maximum.Date),
            Date = ToNSDate(value < minimum ? minimum : value > maximum ? maximum : value),
        };
        Show(picker, () => completion.TrySetResult(FromNSDate(picker.Date).Date), () => completion.TrySetResult(null));
        return completion.Task;
    }

    public Task<TimeSpan?> PickTimeAsync(TimeSpan value, bool is24Hour)
    {
        TaskCompletionSource<TimeSpan?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UIDatePicker picker = new()
        {
            Mode = UIDatePickerMode.Time,
            PreferredDatePickerStyle = UIDatePickerStyle.Wheels,
            Date = ToNSDate(DateTime.Today + value),
            // en_GB shows 24 hours, en_US 12 hours with AM/PM (the format of the DateTimePicker decides).
            Locale = is24Hour ? new NSLocale("en_GB") : new NSLocale("en_US"),
        };
        Show(picker, () =>
        {
            DateTime time = FromNSDate(picker.Date);
            completion.TrySetResult(new TimeSpan(time.Hour, time.Minute, 0));
        }, () => completion.TrySetResult(null));
        return completion.Task;
    }

    /// <summary>Presents <paramref name="picker"/> in a half-height sheet with Cancel and Done.</summary>
    private void Show(UIDatePicker picker, Action done, Action cancel)
    {
        UIViewController sheet = new();
        UIView root = sheet.View!;
        root.BackgroundColor = UIColor.SystemBackground;

        UINavigationBar bar = new() { TranslatesAutoresizingMaskIntoConstraints = false };
        UINavigationItem item = new(picker.Mode == UIDatePickerMode.Time ? SR.NTPicker_Time : SR.NTPicker_Date)
        {
            LeftBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Cancel, (s, e) =>
            {
                _device.OnPresentedFinished();
                sheet.DismissViewController(true, null);
                cancel();
            }),
            RightBarButtonItem = new UIBarButtonItem(UIBarButtonSystemItem.Done, (s, e) =>
            {
                _device.OnPresentedFinished();
                sheet.DismissViewController(true, null);
                done();
            }),
        };
        bar.SetItems([item], false);
        picker.TranslatesAutoresizingMaskIntoConstraints = false;
        root.AddSubview(bar);
        root.AddSubview(picker);
        NSLayoutConstraint.ActivateConstraints(
        [
            bar.TopAnchor.ConstraintEqualTo(root.SafeAreaLayoutGuide.TopAnchor),
            bar.LeadingAnchor.ConstraintEqualTo(root.LeadingAnchor),
            bar.TrailingAnchor.ConstraintEqualTo(root.TrailingAnchor),
            picker.TopAnchor.ConstraintEqualTo(bar.BottomAnchor, 8),
            picker.CenterXAnchor.ConstraintEqualTo(root.CenterXAnchor),
            picker.LeadingAnchor.ConstraintGreaterThanOrEqualTo(root.LeadingAnchor, 8),
            picker.TrailingAnchor.ConstraintLessThanOrEqualTo(root.TrailingAnchor, -8),
        ]);

        sheet.ModalPresentationStyle = UIModalPresentationStyle.PageSheet;
        if (sheet.SheetPresentationController is { } presentation)
        {
            presentation.Detents = picker.Mode == UIDatePickerMode.Time
                ? [UISheetPresentationControllerDetent.CreateMediumDetent()]
                : [UISheetPresentationControllerDetent.CreateMediumDetent(), UISheetPresentationControllerDetent.CreateLargeDetent()];
            presentation.PrefersGrabberVisible = true;
        }

        sheet.PreferredContentSize = new CGSize(360, picker.Mode == UIDatePickerMode.Time ? 300 : 460);
        _device.Present(sheet, cancel);
    }
}
