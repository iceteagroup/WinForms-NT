// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation reads from a meter bar (docs/MCP.md, "Reading data"). The user cannot change its value:
// it has no actions.
public partial class MeterBar : IAutomationData
{
    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>One row: the label, the value and its range, the text shown, the tone; the thresholds and segments in the details.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        object?[] row = [Label, Value, 0d, Maximum, ValueText, CurrentTone.ToString()];
        var details = new Dictionary<string, object?>
        {
            ["thresholds"] = Thresholds.OrderBy(t => t.From).Select(t => new Dictionary<string, object?> { ["from"] = t.From, ["tone"] = t.Tone.ToString() }).ToArray(),
            ["segments"] = Segments.Select(s => new Dictionary<string, object?> { ["label"] = s.Label, ["value"] = s.Value, ["tone"] = s.Tone.ToString() }).ToArray(),
            ["format"] = Format,
        };
        return NTAutomation.ValuesPage("meter", ["Label", "Value", "Minimum", "Maximum", "Text", "Tone"], [row], null, offset, limit, options, details);
    }
}
