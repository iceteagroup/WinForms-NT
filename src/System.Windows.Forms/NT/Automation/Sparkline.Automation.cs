// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a sparkline and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class Sparkline : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_sparklineActions = new(
        NTAutomationActions.Action<Sparkline>("hover_point", "Moves the pointer over a sample (PointHover, as the user's mouse does).",
            [NTAutomation.Parameter("index", typeof(int), "The sample's index (0: the oldest).")], (s, a) =>
        {
            int index = NTAutomation.Int(a, "index");
            if (index < 0 || index >= s.values.Length)
            {
                throw new NTAutomationException($"index {index} is out of range ({s.values.Length} samples)");
            }

            Geometry geometry = LayoutSamples(s.values, s.ClientRectangle, s.ChartType, s.Minimum, s.Maximum, s.LineWidth, s.RightToLeft == RightToLeft.Yes);
            PointF point = index < geometry.Points.Length ? geometry.Points[index] : new PointF(s.ClientSize.Width / 2f, s.ClientSize.Height / 2f);
            NTAutomationInput.Move(NTAutomationInput.At(s, (int)Math.Round(point.X), (int)Math.Round(point.Y)));
            return new Dictionary<string, object?> { ["index"] = index, ["value"] = s.values[index], ["hovered"] = s.hoverIndex };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_sparklineActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_sparklineActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>One row per sample, oldest first: its index and value. Details: min, max, last, the scale and the threshold.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        double[] samples = values;
        var details = new Dictionary<string, object?>
        {
            ["chart_type"] = ChartType.ToString(),
            ["min"] = samples.Length > 0 ? samples.Min() : null,
            ["max"] = samples.Length > 0 ? samples.Max() : null,
            ["last"] = samples.Length > 0 ? samples[^1] : null,
            ["average"] = samples.Length > 0 ? samples.Average() : null,
            ["minimum"] = Minimum,
            ["maximum"] = Maximum,
            ["threshold"] = Threshold,
            ["max_points"] = MaxPoints,
            ["hovered"] = hoverIndex >= 0 ? hoverIndex : null,
        };

        return NTAutomation.Table(
            [new("Index", "The sample's index (0: the oldest)."), new("Value", "The sample.")],
            samples.Length, offset, limit, options, "sparkline", i => ([i, samples[i]], null), details);
    }
}
