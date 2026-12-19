// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation reads from a radial gauge (docs/MCP.md, "Reading data"). The user cannot change its
// value: it has no actions.
public partial class RadialGauge : IAutomationData
{
    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>One row: the label, the value and its range, the text shown (none when ShowValue is off), the tone; the thresholds in the details.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        object?[] row = [Label, Value, Minimum, Maximum, ShowValue ? ValueText : null, CurrentTone.ToString()];
        var details = new Dictionary<string, object?>
        {
            ["thresholds"] = Thresholds.OrderBy(t => t.From).Select(t => new Dictionary<string, object?> { ["from"] = t.From, ["tone"] = t.Tone.ToString() }).ToArray(),
            ["fraction"] = Fraction,
            ["shape"] = Shape.ToString(),
            ["value_text"] = ValueText,
        };
        return NTAutomation.ValuesPage("gauge", ["Label", "Value", "Minimum", "Maximum", "Text", "Tone"], [row], null, offset, limit, options, details);
    }
}
