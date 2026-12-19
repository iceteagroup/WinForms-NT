// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Win32;

namespace System.Windows.Forms.Tests;

/// <summary>SystemEvents.UserPreferenceChanged (Locale) reported by the platform.</summary>
public class UserPreferenceTests : HeadlessTest
{
    private static void WithCulture(string name, Action action)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try
        {
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void LocaleChange_RefreshesUpDownDateTimePickerAndMonthCalendar()
    {
        WithCulture("en-US", () =>
        {
            using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(500, 300) };
            NumericUpDown upDown = new() { Location = new Point(10, 10), DecimalPlaces = 2, Maximum = 10000, ThousandsSeparator = true, Value = 1234.5m };
            DateTimePicker picker = new() { Location = new Point(10, 40), Width = 200, Format = DateTimePickerFormat.Short, Value = new DateTime(2026, 3, 14) };
            MonthCalendar calendar = new() { Location = new Point(10, 80) };
            form.Controls.AddRange(upDown, picker, calendar);
            form.Show();
            DoEvents();
            Assert.Equal("1,234.50", upDown.Text);
            Assert.Equal("3/14/2026", picker.NTDisplayText);

            int invalidated = 0;
            calendar.Invalidated += (_, _) => invalidated++;

            // The culture changes: nothing happens until the platform reports it.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("1,234.50", upDown.Text);

            Platform.ChangeUserPreference(UserPreferenceCategory.Locale);
            Assert.Equal("1.234,50", upDown.Text);
            Assert.Equal("14.03.2026", picker.NTDisplayText);
            Assert.True(invalidated > 0);

            // Other categories do not reformat.
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            Platform.ChangeUserPreference(UserPreferenceCategory.Color);
            Assert.Equal("1.234,50", upDown.Text);

            // A custom format keeps its pattern with the new culture's names.
            picker.Format = DateTimePickerFormat.Custom;
            picker.CustomFormat = "MMMM yyyy";
            DoEvents();
            Assert.Equal("March 2026", picker.NTDisplayText);
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Platform.ChangeUserPreference(UserPreferenceCategory.Locale);
            Assert.Equal("mars 2026", picker.NTDisplayText);

            // Destroyed controls no longer listen.
            form.Dispose();
            Platform.ChangeUserPreference(UserPreferenceCategory.Locale);
        });
    }
}
