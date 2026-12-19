// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

internal static class ChartData
{

    internal static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
    }

    internal static object Read(object item, string path)
    {
        if (string.IsNullOrEmpty(path)) return item;
        foreach (string part in path.Split('.'))
        {
            if (item == null) return null;
            item = item is IDictionary map ? map[part] : TypeDescriptor.GetProperties(item)[part]?.GetValue(item);
        }
        return item;
    }

    internal static double? Number(object value)
    {
        if (value == null || value == DBNull.Value) return null;
        if (value is DateTime date) return new DateTimeOffset(date.ToUniversalTime()).ToUnixTimeMilliseconds();
        if (!double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) || !double.IsFinite(result))
            throw new ArgumentException("Chart samples must be finite numbers.");
        return result;
    }

    internal static ChartPoint[] Points(ChartSeries series, object sharedSource)
    {
        object source = series.DataSource ?? sharedSource;
        if (source == null) return series.Points.ToArray();
        if (source is IListSource listSource) source = listSource.GetList();
        if (source is not IEnumerable items || source is string) throw new ArgumentException("Chart DataSource must implement IEnumerable or IListSource.");
        var rows = items.Cast<object>().ToArray();
        if (series.AxisMembers.Length > 0 && rows.Length > 0)
            return series.AxisMembers.Select(member => new ChartPoint { Category = member, Value = Number(Read(rows[0], member)) ?? 0, Tag = rows[0] }).ToArray();
        return rows.Select((row, index) => new ChartPoint
        {
            Category = string.IsNullOrEmpty(series.CategoryMember) ? index.ToString(CultureInfo.CurrentCulture) : Convert.ToString(Read(row, series.CategoryMember), CultureInfo.CurrentCulture),
            Value = SampleValue(row, series),
            X = series.XMember.Length > 0 ? Number(Read(row, series.XMember)) : null,
            Y = series.YMember.Length > 0 ? Number(Read(row, series.YMember)) : null,
            Size = series.SizeMember.Length > 0 ? Math.Max(0, Number(Read(row, series.SizeMember)) ?? 0) : 1,
            Low = series.LowMember.Length > 0 ? Number(Read(row, series.LowMember)) : null,
            High = series.HighMember.Length > 0 ? Number(Read(row, series.HighMember)) : null,
            Open = series.OpenMember.Length > 0 ? Number(Read(row, series.OpenMember)) : null,
            Close = series.CloseMember.Length > 0 ? Number(Read(row, series.CloseMember)) : null,
            ColorValue = series.ColorMember.Length > 0 ? Number(Read(row, series.ColorMember)) : null,
            IsTotal = series.TotalMember.Length > 0 && Convert.ToBoolean(Read(row, series.TotalMember), CultureInfo.InvariantCulture),
            Tag = row
        }).ToArray();
    }

    private static double SampleValue(object row, ChartSeries series)
    {
        string member = series.ValueMember.Length > 0 ? series.ValueMember : series.YMember.Length > 0 ? series.YMember : series.CloseMember;
        if (member.Length > 0) return Number(Read(row, member)) ?? 0;
        return row is IConvertible ? Number(row) ?? 0 : 0;
    }

    internal static object Axis(ChartAxis axis) => new
    {
        title = axis.Title, min = axis.Min, max = axis.Max, format = axis.Format,
        gridlines = axis.Gridlines, labelRotation = axis.LabelRotation,
        currency = CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol,
        locale = CultureInfo.CurrentCulture.Name
    };

    internal static object Series(ChartSeries series, ChartPoint[] points) => new
    {
        name = series.Name, chartType = series.ChartType,
        tone = series.Tone, color = series.Color.IsEmpty ? null : ColorTranslator.ToHtml(series.Color),
        smooth = series.Smooth, fill = series.Fill, lineStyle = series.LineStyle, fillOpacity = series.FillOpacity, secondaryAxis = series.SecondaryAxis, visible = series.Visible,
        showLabels = series.ShowLabels, markers = series.Markers,
        innerRadius = series.InnerRadius, centerText = series.CenterText, explodeOnClick = series.ExplodeOnClick,
        gridShape = series.GridShape, runningTotal = series.RunningTotal,
        connectors = series.Connectors, upTone = series.UpTone, downTone = series.DownTone,
        neck = series.Neck, showConversion = series.ShowConversion, levels = series.Levels,
        points = points.Select(point => new
        {
            category = point.Category, value = point.Value, x = point.X, y = point.Y, size = point.Size,
            low = point.Low, high = point.High, open = point.Open, close = point.Close, colorValue = point.ColorValue, isTotal = point.IsTotal,
            label = string.Format(CultureInfo.CurrentCulture, series.LabelFormat, point.Value, point.Category),
            tileLabel = string.Format(CultureInfo.CurrentCulture, series.LabelTemplate, point.Value, point.Category, point.ColorValue)
        }).ToArray()
    };

}
