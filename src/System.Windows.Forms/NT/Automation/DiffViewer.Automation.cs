// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a diff viewer and read from it (docs/MCP.md, "Actions", "Reading data").
// The viewer compares the fields of two records: a row is a field, its old and its new value.
public partial class DiffViewer : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_diffField = NTAutomation.Parameter("field", typeof(object), "The field: its index (as data lists them), its name or its label.");

    private static readonly NTAutomationActions s_diffViewerActions = new(
        NTAutomationActions.Action<DiffViewer>("click_field", "A real click on a field's label, scrolled into view first (FieldClick).", [s_diffField], (d, a) =>
        {
            RowView row = d.NTAutomationRow(d.NTAutomationField(NTAutomation.Required(a, "field")));
            d._parts.SetFocus(new PartKey("field", row.Index));
            NTAutomation.Click(d, d.ToClient(row.FieldBounds), twice: false);
            return d.NTAutomationDescribe(row.Index);
        }),
        NTAutomationActions.Action<DiffViewer>("revert", "A real click on a changed field's revert button, scrolled into view first (RevertClick; with AllowRevert).", [s_diffField], (d, a) =>
        {
            RowView row = d.NTAutomationRow(d.NTAutomationField(NTAutomation.Required(a, "field")));
            if (row.Revert.IsEmpty)
            {
                throw new NTAutomationException($"the field '{row.Label}' has no revert button ({(d.AllowRevert ? "it is unchanged, or its field does not allow it" : "AllowRevert is off")})");
            }

            d._parts.SetFocus(new PartKey("revert", row.Index));
            NTAutomation.Click(d, d.ToClient(row.Revert), twice: false);
            return d.NTAutomationDescribe(row.Index);
        }),
        NTAutomationActions.Action<DiffViewer>("next_change", "Moves the focus to the next changed field (from the focused one; scrolled into view).", [], (d, a) => d.NTAutomationChange(1)),
        NTAutomationActions.Action<DiffViewer>("previous_change", "Moves the focus to the previous changed field (scrolled into view).", [], (d, a) => d.NTAutomationChange(-1)),
        NTAutomationActions.Action<DiffViewer>("scroll_to", "Focuses a field and scrolls it into view.", [s_diffField], (d, a) =>
        {
            RowView row = d.NTAutomationRow(d.NTAutomationField(NTAutomation.Required(a, "field")));
            d._parts.SetFocus(new PartKey("field", row.Index));
            return d.NTAutomationDescribe(row.Index);
        }),
        NTAutomationActions.Action<DiffViewer>("show_unchanged", "Shows or hides the unchanged fields, as the footer's toggle does.",
            [NTAutomation.Parameter("show", typeof(bool), "Shown (true, default) or hidden (false).", required: false)], (d, a) =>
        {
            d.ShowUnchanged = NTAutomation.Bool(a, "show", true);
            return new Dictionary<string, object?> { ["show_unchanged"] = d.ShowUnchanged };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_diffViewerActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_diffViewerActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row per compared field (the unchanged ones too): its index, its kind (added, removed, changed, same), its name
    ///  and label, the old and the new value as displayed (the values themselves on request), whether it is shown.
    ///  Details: how many fields of each kind, the mode, whether unchanged fields are shown, the caption, the focused field.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        EnsureLayout();
        DiffFieldEventArgs[] fields = snapshot;
        var details = new Dictionary<string, object?>
        {
            ["counts"] = new Dictionary<string, object?>
            {
                ["added"] = fields.Count(f => Kind(f) == "added"),
                ["removed"] = fields.Count(f => Kind(f) == "removed"),
                ["changed"] = fields.Count(f => Kind(f) == "changed"),
                ["same"] = fields.Count(f => Kind(f) == "same"),
            },
            ["changes"] = fields.Count(f => f.IsChanged),
            ["mode"] = Mode.ToString(),
            ["show_unchanged"] = ShowUnchanged,
            ["allow_revert"] = AllowRevert,
            ["caption"] = Caption,
            ["focused"] = _parts.FocusKey is PartKey { Index: >= 0 } key ? key.Index : null,
        };

        return NTAutomation.Table(
            [
                new("Index", "The field's index (what the actions take, as its name)."), new("Kind", "added, removed, changed or same."),
                new("Name", "The field's name."), new("Field", "Its label, as displayed."), new("Old", "The old value, as displayed."), new("New", "The new value, as displayed."),
                new("Shown", "Whether its row is shown (unchanged fields are hidden without ShowUnchanged)."),
            ],
            fields.Length, offset, limit, options, "diff", i =>
            {
                DiffFieldEventArgs field = fields[i];
                string label = string.IsNullOrEmpty(field.Field.Text) ? field.Field.Name : field.Field.Text;
                object?[] shown =
                [
                    i, Kind(field), field.Field.Name, label, FormatValue(field.OldValue, field.HasOldValue, field.Field.Format),
                    FormatValue(field.NewValue, field.HasNewValue, field.Field.Format), ShowUnchanged || field.IsChanged,
                ];
                object?[] raw = (object?[])shown.Clone();
                raw[4] = field.HasOldValue ? field.OldValue : null;
                raw[5] = field.HasNewValue ? field.NewValue : null;
                return (shown, raw);
            },
            details);

        static string Kind(DiffFieldEventArgs field)
            => !field.IsChanged ? "same" : !field.HasOldValue ? "added" : !field.HasNewValue ? "removed" : "changed";
    }

    private int NTAutomationField(object field)
    {
        EnsureLayout();
        DiffFieldEventArgs[] fields = snapshot;
        return NTAutomation.Pick(fields.Length, field, "field", i => fields[i].Field.Name, i => string.IsNullOrEmpty(fields[i].Field.Text) ? null : fields[i].Field.Text);
    }

    private RowView NTAutomationRow(int index)
    {
        EnsureLayout();
        return _rows.FirstOrDefault(r => r.Index == index)
            ?? throw new NTAutomationException($"the field '{snapshot[index].Field.Name}' is unchanged and not shown (show_unchanged shows it)");
    }

    private Dictionary<string, object?> NTAutomationChange(int direction)
    {
        EnsureLayout();
        int current = _parts.FocusKey is PartKey { Index: >= 0 } key ? key.Index : direction > 0 ? -1 : snapshot.Length;
        for (int i = current + direction; i >= 0 && i < snapshot.Length; i += direction)
        {
            if (snapshot[i].IsChanged && _rows.Any(r => r.Index == i))
            {
                _parts.SetFocus(new PartKey("field", i));
                return NTAutomationDescribe(i);
            }
        }

        throw new NTAutomationException(direction > 0 ? "no change after the focused field" : "no change before the focused field");
    }

    private Dictionary<string, object?> NTAutomationDescribe(int index)
    {
        DiffFieldEventArgs field = snapshot[index];
        return new() { ["field"] = field.Field.Name, ["index"] = index, ["changed"] = field.IsChanged };
    }
}
