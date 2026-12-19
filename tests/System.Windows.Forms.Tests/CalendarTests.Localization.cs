// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Tests;

public partial class CalendarTests
{
    [Theory]
    [InlineData("en-US", "Today:")]
    [InlineData("de-DE", "Heute:")]
    [InlineData("es-ES", "Hoy:")]
    [InlineData("fr-FR", "Aujourd'hui\u00A0:")]
    [InlineData("it-IT", "Data odierna:")]
    [InlineData("pt-BR", "Hoje:")]
    [InlineData("tr-TR", "Bugün:")]
    [InlineData("ja-JP", "今日:")]
    [InlineData("ko-KR", "오늘:")]
    public void TodayLabel_FollowsTheUICulture(string culture, string expected)
        => Assert.Equal(expected, MonthCalendar.NTTodayLabel(CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void TodayButton_IsLocalized()
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            using Form form = CreateForm();
            MonthCalendar calendar = new() { Location = new Point(10, 10), TodayDate = new DateTime(2026, 11, 15) };
            form.Controls.Add(calendar);
            form.Show();
            Snapshot(form, "MonthCalendar_de-DE");
            Assert.Equal("Heute: 15.11.2026", NTTodayText(calendar));
        }
        finally
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static string NTTodayText(MonthCalendar calendar)
        => (string)typeof(MonthCalendar).GetProperty("NTTodayText", Reflection.BindingFlags.NonPublic | Reflection.BindingFlags.Instance)!.GetValue(calendar)!;
}
