// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an approval trail and read from it (docs/MCP.md, "Actions", "Reading
// data"): real clicks on a step's portrait, its comment, the approve and reject buttons of the pending step.
public partial class ApprovalTrail : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationStep = NTAutomation.Parameter("item", typeof(object), "The step: its index, or its text (the person).");

    private static readonly NTAutomationActions s_approvalTrailActions = new(
        NTAutomationActions.Action<ApprovalTrail>("click_item", "A real click on a step's portrait (scrolled into view first): raises StepClick.", [s_automationStep], (t, a) =>
        {
            ApprovalStep step = t.Steps[t.NTAutomationStep(NTAutomation.Required(a, "item"))];
            return t.NTAutomationClick(new PartKey("step", step), $"the step '{step.Text}'", step);
        }),
        NTAutomationActions.Action<ApprovalTrail>("click_comment", "A real click on a step's comment: raises CommentClick (ShowComments must be true).", [s_automationStep], (t, a) =>
        {
            ApprovalStep step = t.Steps[t.NTAutomationStep(NTAutomation.Required(a, "item"))];
            if (!t.ShowComments || string.IsNullOrWhiteSpace(step.Comment))
            {
                throw new NTAutomationException($"the step '{step.Text}' shows no comment");
            }

            return t.NTAutomationClick(new PartKey("comment", step), $"the comment of '{step.Text}'", step);
        }),
        NTAutomationActions.Action<ApprovalTrail>("approve", "A real click on the Approve button of the pending step: raises Approved.", [], (t, a) => t.NTAutomationDecide("approve")),
        NTAutomationActions.Action<ApprovalTrail>("reject", "A real click on the Reject button of the pending step: raises Rejected.", [], (t, a) => t.NTAutomationDecide("reject")));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_approvalTrailActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_approvalTrailActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        ApprovalStep? pending = Steps.FirstOrDefault(s => s.State == ApprovalState.Pending);
        return NTAutomation.ListRows(["Text", "SubText", "State", "Date", "Comment", "Status"], Steps.Count, i =>
        [
            Steps[i].Text, Steps[i].SubText, Steps[i].State.ToString(), Steps[i].Date, Steps[i].Comment, StatusText(Steps[i]),
        ], offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "approvals",
            ["pending_index"] = pending is null ? -1 : Steps.IndexOf(pending),
            ["show_actions"] = ShowActions,
            ["show_comments"] = ShowComments,
        });
    }

    private int NTAutomationStep(object step) => NTAutomation.ListItem(Steps.Count, i => Steps[i].Text, step, "step");

    private IReadOnlyDictionary<string, object?> NTAutomationClick(PartKey key, string what, ApprovalStep step)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the approval trail '{Name}' is disabled");
        }

        EnsureLayout();
        return new Dictionary<string, object?>(NTAutomation.ClickListPart(this, _parts, _scrollBar, key, what)) { ["step"] = Steps.IndexOf(step), ["text"] = step.Text };
    }

    private IReadOnlyDictionary<string, object?> NTAutomationDecide(string kind)
    {
        ApprovalStep pending = Steps.FirstOrDefault(s => s.State == ApprovalState.Pending)
            ?? throw new NTAutomationException("no step is pending: there is nothing to approve or reject");
        if (!ShowActions)
        {
            throw new NTAutomationException($"the approval trail '{Name}' shows no approve and reject buttons (ShowActions is false)");
        }

        return NTAutomationClick(new PartKey(kind, pending), $"the {kind} button", pending);
    }
}
