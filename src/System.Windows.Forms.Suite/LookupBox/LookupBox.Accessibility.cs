// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms.Suite;

// What a screen reader and an agent see: a combo box with its tokens and buttons, and the items of its list.
public partial class LookupBox : IAutomationActions, IAutomationData
{
    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new BoxObject(this);

    private sealed class BoxObject(LookupBox box) : ControlAccessibleObject(box)
    {
        private readonly Dictionary<(Part, int), PartObject> _parts = [];

        public override AccessibleRole Role => box.AccessibleRole != AccessibleRole.Default ? box.AccessibleRole : AccessibleRole.ComboBox;

        public override string? Value { get => box.Text; set => box.Text = value; }

        public override AccessibleStates State => base.State | (box.DroppedDown ? AccessibleStates.Expanded : AccessibleStates.Collapsed) | (box.ReadOnly ? AccessibleStates.ReadOnly : 0);

        public override string? DefaultAction => SuiteText.Get(box.DroppedDown ? "Lookup_Close" : "Lookup_Open");

        public override void DoDefaultAction() => box.ToggleList();

        private List<(Part, int)> Parts()
        {
            List<(Part, int)> parts = [.. Enumerable.Range(0, box._tokens.Count).Select(i => (Part.Token, i))];
            if (box._more is not { IsEmpty: true })
            {
                parts.Add((Part.More, -1));
            }

            if (box._clear is not { IsEmpty: true })
            {
                parts.Add((Part.Clear, -1));
            }

            parts.Add((Part.Button, -1));
            return parts;
        }

        public override int GetChildCount() => Parts().Count + 1;

        public override AccessibleObject? GetChild(int index)
        {
            if (index == 0)
            {
                return box._box.AccessibilityObject;
            }

            List<(Part, int)> parts = Parts();
            if (index < 0 || index > parts.Count)
            {
                return null;
            }

            (Part, int) part = parts[index - 1];
            return _parts.TryGetValue(part, out PartObject? found) ? found : _parts[part] = new PartObject(box, part.Item1, part.Item2);
        }

        public override AccessibleObject? GetFocused() => box.Focused ? box._box.AccessibilityObject : null;
    }

    /// <summary>The text box has the name of the field, which has the label.</summary>
    private sealed class EditObject(LookupBox box, TextBox edit) : ControlAccessibleObject(edit)
    {
        public override AccessibleRole Role => AccessibleRole.Text;

        public override string? Name { get => box.AccessibilityObject.Name; set { } }

        public override string? Value { get => edit.Text; set => edit.Text = value; }
    }

    private sealed class PartObject(LookupBox box, Part part, int token) : NTItemAccessibleObject(box)
    {
        private bool Exists => part != Part.Token || token < box._tokens.Count;

        protected override Rectangle ClientBounds => part switch
        {
            Part.Token => Exists ? box._tokens[token].Bounds : Rectangle.Empty,
            Part.More => box._more,
            Part.Clear => box._clear,
            _ => box._button,
        };

        public override AccessibleRole Role => part == Part.Token ? AccessibleRole.ListItem : AccessibleRole.PushButton;

        public override string? Name
        {
            get => part switch
            {
                Part.Token => Exists ? box._tokens[token].Text : null,
                Part.More => SuiteText.Format("Lookup_Selected", box._entries.Count),
                Part.Clear => SuiteText.Get("Lookup_Clear"),
                _ => SuiteText.Get(box.DroppedDown ? "Lookup_Close" : "Lookup_Open"),
            };
            set { }
        }

        public override AccessibleStates State => part == Part.Token ? BaseStates(selected: true, token == box._currentToken) : AccessibleStates.None;

        public override string? DefaultAction => part == Part.Token ? box._readOnly ? null : SuiteText.Get("Lookup_Remove") : SR.AccessibleActionPress;

        public override void DoDefaultAction()
        {
            switch (part)
            {
                case Part.Token when Exists:
                    box.RemoveAt(token);
                    break;
                case Part.More:
                    box.ShowSelectedOnly();
                    break;
                case Part.Clear:
                    box.ClearByUser();
                    break;
                case Part.Button:
                    box.ToggleList();
                    break;
            }
        }
    }

    // ---- Automation (an agent through MCP, scripts, UI tests) ----

    private static readonly AutomationActionParameter s_item = NTAutomation.Parameter("item", typeof(string), "The item: its text, or its value.");

    private static readonly NTAutomationActions s_actions = new(
        NTAutomationActions.Action<LookupBox>("select", "Selects an item, and with several those that are selected stay.", [s_item], (b, a) =>
        {
            object item = b.FindForAgent(a);
            if (!b.IsSelected(item))
            {
                if (b._mode == LookupSelectionMode.Multiple && b._maxSelection > 0 && b._entries.Count >= b._maxSelection)
                {
                    throw new NTAutomationException($"no more than {b._maxSelection} items can be selected");
                }

                b.Take(item);
            }

            return b.Describe();
        }),
        NTAutomationActions.Action<LookupBox>("unselect", "Takes an item away.", [s_item], (b, a) =>
        {
            object key = b.KeyOfItem(b.FindForAgent(a));
            b.RemoveAt(b._entries.FindIndex(e => b.KeyOf(e).Equals(key)));
            return b.Describe();
        }),
        NTAutomationActions.Action<LookupBox>("clear", "Selects nothing.", [], (b, _) =>
        {
            b.CheckWritable();
            b.ClearByUser();
            return b.Describe();
        }),
        NTAutomationActions.Action<LookupBox>("search", "Writes a text and opens the list with what was found; read the data for the items.",
            [NTAutomation.Parameter("text", typeof(string), "The text.")], (b, a) =>
        {
            b.CheckWritable();
            if (!b.CanWrite)
            {
                throw new NTAutomationException("nobody can write in this field (SearchMode): use select");
            }

            b._box.Focus();
            b._box.Text = NTAutomation.RequiredText(a, "text");
            return new Dictionary<string, object?> { ["found"] = b._grid.Source.Rows.Count };
        }),
        NTAutomationActions.Action<LookupBox>("expand", "Opens the list.", [], (b, _) =>
        {
            b.CheckWritable();
            b.DroppedDown = true;
            return null;
        }),
        NTAutomationActions.Action<LookupBox>("collapse", "Closes the list.", [], (b, _) =>
        {
            b.DroppedDown = false;
            return null;
        }));

    private void CheckWritable()
    {
        if (_readOnly || !Enabled)
        {
            throw new NTAutomationException("the field can't be changed (ReadOnly, Enabled)");
        }
    }

    private object FindForAgent(IReadOnlyDictionary<string, object?> arguments)
    {
        CheckWritable();
        string text = NTAutomation.RequiredText(arguments, "item");
        return FindByText(text) ?? throw new NTAutomationException($"no item '{text}' that can be taken");
    }

    private Dictionary<string, object?> Describe() => new() { ["text"] = Text, ["selected"] = _entries.Count };

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_actions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_actions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        List<TreeDataGridColumn> columns = Columns.Count == 0 ? [] : _grid.VisibleColumns.FindAll(c => c.Definition.Kind is TreeDataGridColumnKind.Text or TreeDataGridColumnKind.CheckBox);
        List<IReadOnlyList<object?>> rows = [];
        IReadOnlyList<TreeDataGridRow> shown = _grid.Source.Rows;
        for (int i = Math.Max(0, offset); i < shown.Count && rows.Count < limit; i++)
        {
            object item = shown[i].Item;
            rows.Add([TextOf(item), NTAutomation.Cell(_value?.GetValue(item)), IsSelected(item), .. columns.Select(c => (object?)c.Definition.GetItemText(item))]);
        }

        return new AutomationDataPage(["Text", "Value", "Selected", .. columns.Select(c => c.Definition.HeaderText)], rows, shown.Count)
        {
            Details = new Dictionary<string, object?>
            {
                ["kind"] = "LookupBox",
                ["mode"] = _mode.ToString(),
                ["text"] = Text,
                ["selected"] = _entries.Count,
                ["open"] = _open,
            },
        };
    }
}
