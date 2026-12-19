// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation reads from a progress bar (docs/MCP.md, "Reading data"). It has no actions: the user
// does not change a progress bar.
public partial class ProgressBar : IAutomationData
{
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.SingleRow(offset, limit, "ProgressBar", [("Value", Value), ("Minimum", Minimum), ("Maximum", Maximum)], new()
        {
            ["style"] = Style.ToString(),
            ["percent"] = Maximum > Minimum && Style != ProgressBarStyle.Marquee ? Math.Round(100.0 * (Value - Minimum) / (Maximum - Minimum), 1) : null,
        });
}
