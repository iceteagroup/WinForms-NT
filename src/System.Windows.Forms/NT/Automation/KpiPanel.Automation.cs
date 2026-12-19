// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a KPI card and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class KpiPanel : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_kpiPanelActions = new(
        NTAutomationActions.Action<KpiPanel>("click", "A real click on the card (a clickable card raises Click).", [], (k, a) =>
        {
            if (!k.Clickable)
            {
                throw new NTAutomationException($"the card '{k.Title}' is not clickable (Clickable is false)");
            }

            return NTAutomation.Click(k, NTAutomation.ValuesWithout(k.ClientRectangle, k.NTAutomationIconBounds, k.RightToLeft == RightToLeft.Yes), twice: false);
        }),
        NTAutomationActions.Action<KpiPanel>("click_icon", "A real click on the card's icon button (raises IconClick).", [], (k, a) =>
            k.Icon.Length == 0
                ? throw new NTAutomationException($"the card '{k.Title}' has no icon")
                : NTAutomation.Click(k, k.NTAutomationIconBounds, twice: false)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions()
        => s_kpiPanelActions.Infos.Where(i => i.Name == "click" ? Clickable : Icon.Length > 0);

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_kpiPanelActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>One row: what the card shows (the trend as displayed; with the values, the numbers), the samples of its visual in the details.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        object?[] shown = [Title, Value, Caption, TrendText, Tone.ToString(), ProgressValue, Maximum];
        object?[] values = [Title, Value, Caption, Trend, Tone.ToString(), ProgressValue, Maximum];
        var details = new Dictionary<string, object?>
        {
            ["visual"] = Visual.ToString(),
            ["clickable"] = Clickable,
            ["enabled"] = Enabled,
        };
        if (Icon.Length > 0)
        {
            details["icon"] = Icon;
        }

        double[] samples = VisualSamples;
        if (samples.Length > 0)
        {
            details["samples"] = samples;
        }

        if (ChartSeries is { } series)
        {
            details["series"] = series.Name;
        }

        return NTAutomation.ValuesPage("kpi", ["Title", "Value", "Caption", "Trend", "Tone", "Progress", "Maximum"], [shown], [values], offset, limit, options, details);
    }

    /// <summary>The icon button as the card lays it out (painting sets it; before the first paint it is computed the same way).</summary>
    private Rectangle NTAutomationIconBounds
    {
        get
        {
            if (Icon.Length == 0)
            {
                return Rectangle.Empty;
            }

            if (!_iconBounds.IsEmpty)
            {
                return _iconBounds;
            }

            bool rtl = RightToLeft == RightToLeft.Yes;
            int top = BodyPadding + (AccentPosition == KpiAccentPosition.Top ? 2 : 0);
            int left = BodyPadding + (AccentPosition == KpiAccentPosition.Left && !rtl ? 2 : 0);
            int right = Width - BodyPadding - (AccentPosition == KpiAccentPosition.Left && rtl ? 2 : 0);
            return new Rectangle(rtl ? left : right - IconSize, top, IconSize, IconSize);
        }
    }
}
