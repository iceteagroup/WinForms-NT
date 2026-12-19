// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a tab control and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class TabControl : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_tab = NTAutomation.Parameter("tab", typeof(object), "The tab: its index or its text.");

    private static readonly NTAutomationActions s_tabControlActions = new(
        NTAutomationActions.Action<TabControl>("select", "Selects a tab.", [s_tab], (t, a) =>
        {
            t.SelectedIndex = t.NTAutomationTab(NTAutomation.Required(a, "tab"));
            return new Dictionary<string, object?> { ["selected"] = t.SelectedIndex, ["text"] = t.SelectedTab?.Text };
        }),
        NTAutomationActions.Action<TabControl>("click_tab", "A real click on a tab's header.", [s_tab],
            (t, a) => NTAutomation.Click(t, t.GetTabRect(t.NTAutomationTab(NTAutomation.Required(a, "tab"))), twice: false)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_tabControlActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_tabControlActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        for (int i = Math.Max(0, offset); i < Math.Min(TabCount, offset + limit); i++)
        {
            rows.Add([NTAutomation.Cell(TabPages[i].Text), TabPages[i].Name, i == SelectedIndex, TabPages[i].Enabled]);
        }

        return new AutomationDataPage(["Text", "Name", "Selected", "Enabled"], rows, TabCount)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "tabs", ["selected_index"] = SelectedIndex },
        };
    }

    private int NTAutomationTab(object tab)
        => NTAutomation.ItemIndex(TabCount, i => NTAutomation.Plain(TabPages[i].Text), tab is string text ? NTAutomation.Plain(text) : tab);
}
