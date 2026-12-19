// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a stepper and read from it (docs/MCP.md, "Actions", "Reading data"). The
// navigation goes through the stepper's own path: Validating (which can cancel), Linear, the completed states.
public partial class Stepper : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationStep = NTAutomation.Parameter("step", typeof(object), "The step: its index, or its text.");

    private static readonly NTAutomationActions s_stepperActions = new(
        NTAutomationActions.Action<Stepper>("select_step", "Goes to a step, as clicking it does (AllowStepClick must be true): Validating, Linear, the departing step completed when going forward.",
            [s_automationStep], (s, a) =>
        {
            int index = s.NTAutomationStep(NTAutomation.Required(a, "step"));
            if (!s.AllowStepClick)
            {
                throw new NTAutomationException($"the steps of '{s.Name}' cannot be chosen (AllowStepClick is false): use next or previous");
            }

            return s.NTAutomationNavigate(index, () => s.Navigate(index, index > s.ActiveIndex));
        }),
        NTAutomationActions.Action<Stepper>("click_step", "A real click on a step's header (raises StepClick, then goes to it; AllowStepClick must be true).", [s_automationStep], (s, a) =>
        {
            int index = s.NTAutomationStep(NTAutomation.Required(a, "step"));
            if (!s.AllowStepClick)
            {
                throw new NTAutomationException($"the steps of '{s.Name}' cannot be clicked (AllowStepClick is false)");
            }

            s.NTAutomationCheckReachable(index);
            s.EnsureLayout();
            return new Dictionary<string, object?>(NTAutomation.ClickListPart(s, s._parts, s._scrollBar, s.Steps[index], $"the step '{s.Steps[index].Text}'"))
            {
                ["active_index"] = s.ActiveIndex,
            };
        }),
        NTAutomationActions.Action<Stepper>("next", "Goes to the next step and completes the current one (Next(): Validating can cancel).", [],
            (s, a) => s.NTAutomationNavigate(s.ActiveIndex + 1, s.Next)),
        NTAutomationActions.Action<Stepper>("previous", "Goes back to the previous step (Previous(): Validating can cancel).", [],
            (s, a) => s.NTAutomationNavigate(s.ActiveIndex - 1, s.Previous)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_stepperActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_stepperActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(["Text", "Description", "State", "Optional", "Active", "Reachable"], Steps.Count, i =>
        [
            Steps[i].Text, Steps[i].Description, (i == ActiveIndex ? StepState.Active : Steps[i].State).ToString(), Steps[i].Optional, i == ActiveIndex,
            i != ActiveIndex && CanNavigate(i),
        ], offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "steps",
            ["active_index"] = ActiveIndex,
            ["linear"] = Linear,
            ["allow_step_click"] = AllowStepClick,
        });

    private int NTAutomationStep(object step) => NTAutomation.ListItem(Steps.Count, i => Steps[i].Text, step, "step");

    private void NTAutomationCheckReachable(int index)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the stepper '{Name}' is disabled");
        }

        if (index < 0 || index >= Steps.Count)
        {
            throw new NTAutomationException(index < 0 ? "there is no previous step" : "there is no next step");
        }

        if (!CanNavigate(index))
        {
            int blocking = Enumerable.Range(ActiveIndex + 1, Math.Max(0, index - ActiveIndex - 1))
                .FirstOrDefault(i => !Steps[i].Optional && Steps[i].State is not StepState.Completed and not StepState.Skipped, -1);
            throw new NTAutomationException(blocking >= 0
                ? $"the step '{Steps[index].Text}' cannot be reached yet (Linear): the step '{Steps[blocking].Text}' is not completed"
                : $"the step '{Steps[index].Text}' cannot be reached");
        }
    }

    private Dictionary<string, object?> NTAutomationNavigate(int index, Func<bool> navigate)
    {
        if (index == ActiveIndex)
        {
            return new Dictionary<string, object?> { ["active_index"] = ActiveIndex, ["text"] = Steps[index].Text };
        }

        NTAutomationCheckReachable(index);
        if (!navigate())
        {
            throw new NTAutomationException($"the move to the step '{Steps[index].Text}' was cancelled (Validating)");
        }

        return new Dictionary<string, object?> { ["active_index"] = ActiveIndex, ["text"] = ActiveIndex >= 0 ? Steps[ActiveIndex].Text : null };
    }
}
