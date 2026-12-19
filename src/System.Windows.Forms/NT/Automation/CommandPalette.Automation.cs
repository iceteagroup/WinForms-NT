// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a command palette and read from it (docs/MCP.md, "Actions", "Reading
// data"). It opens and closes as with its shortcut and Escape, the query is typed into its search box, a command runs
// through the palette's own execution path (Closed, then CommandExecuted, and the command is listed under Recent).
public partial class CommandPalette : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_paletteCommand = NTAutomation.Parameter("command", typeof(object), "The command: its text, or its index among the commands.");

    private static readonly NTAutomationActions s_commandPaletteActions = new(
        NTAutomationActions.Action<CommandPalette>("open", "Opens the palette (as its shortcut does), with a query if one is given.",
            [NTAutomation.Parameter("query", typeof(string), "The search text to open with.", required: false)], (p, a) =>
        {
            p.NTAutomationEnabled();
            if (NTAutomation.Text(a, "query") is { } query)
            {
                p.Show(query);
            }
            else
            {
                p.ProcessOpen();
            }

            return p.NTAutomationState();
        }),
        NTAutomationActions.Action<CommandPalette>("close", "Closes the palette (as Escape does).", [], (p, a) =>
        {
            p.ProcessClose();
            return p.NTAutomationState();
        }),
        NTAutomationActions.Action<CommandPalette>("search", "Types a query into the palette's search box, as keys (opens the palette first).",
            [NTAutomation.Parameter("query", typeof(string), "The search text (replaces the current one).")], (p, a) =>
        {
            p.NTAutomationEnabled();
            string query = NTAutomation.RequiredText(a, "query");
            p.ProcessOpen();
            TextBox box = p.SearchBox is { IsDisposed: false } search && p.PopupControl is not null
                ? search
                : throw new NTAutomationException("the palette is not shown (no form is open)");
            box.SelectAll();
            if (query.Length == 0)
            {
                box.Text = "";
            }
            else
            {
                NTAutomation.Type(box, query);
            }

            return p.NTAutomationState();
        }),
        NTAutomationActions.Action<CommandPalette>("run_command", "Runs a command as choosing it in the palette does (opens it first; CommandExecuted).", [s_paletteCommand],
            (p, a) => p.NTAutomationRun(NTAutomation.Required(a, "command"))));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_commandPaletteActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_commandPaletteActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>The commands (text, group, shortcut, enabled, whether listed now); the query and the listed rows when open.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        HashSet<PaletteCommand> listed = isOpen ? [.. GroupItems(query).SelectMany(g => g.Items)] : [];
        List<object?[]> rows = [.. commands.Select(c => new object?[] { c.Text, c.Category, c.Shortcut, c.Enabled, c.Description, isOpen && listed.Contains(c) })];
        var details = NTAutomationState();
        details["filter_mode"] = filterMode.ToString();
        details["shortcut"] = ShortcutText(shortcut);
        details["enabled"] = enabled;
        if (isOpen)
        {
            details["results"] = GroupItems(query).SelectMany(g => g.Items.Select(c => new Dictionary<string, object?> { ["group"] = g.Name, ["text"] = c.Text, ["enabled"] = c.Enabled })).ToArray();
            if (VisibleRows.FirstOrDefault(r => r.Selected) is { Text: { } selected })
            {
                details["selected"] = selected;
            }
        }

        if (recent.Count > 0)
        {
            details["recent"] = recent.Select(c => c.Text).ToArray();
        }

        return NTAutomation.ValuesPage("command_palette", ["Text", "Group", "Shortcut", "Enabled", "Description", "Listed"], rows, null, offset, limit, options, details);
    }

    private Dictionary<string, object?> NTAutomationState() => new() { ["open"] = isOpen, ["query"] = query };

    private void NTAutomationEnabled()
    {
        if (IsDisposed || !enabled)
        {
            throw new NTAutomationException("the command palette is disabled");
        }
    }

    private Dictionary<string, object?> NTAutomationRun(object wanted)
    {
        NTAutomationEnabled();
        PaletteCommand command = NTAutomationCommand(filterMode == CommandFilterMode.Client ? [.. commands] : [.. commands.Concat(results).Distinct()], wanted);
        if (!command.Enabled)
        {
            throw new NTAutomationException($"the command '{command.Text}' is disabled");
        }

        ProcessOpen();

        // The command must be among those the palette lists for its query: else the query is cleared, or the command's
        // text searched for (a palette with a minimum query length), as a user would.
        foreach (string retry in new[] { "", command.Text })
        {
            if (GroupItems(query).Any(g => g.Items.Contains(command)) || !isOpen)
            {
                break;
            }

            Show(retry);
        }

        if (!GroupItems(query).Any(g => g.Items.Contains(command)))
        {
            throw new NTAutomationException($"the palette does not list the command '{command.Text}' (query '{query}')");
        }

        string text = query;
        ProcessExecute(command, text);
        if (isOpen)
        {
            throw new NTAutomationException($"the command '{command.Text}' did not run");
        }

        return new Dictionary<string, object?> { ["executed"] = command.Text, ["query"] = text, ["open"] = isOpen };
    }

    private static PaletteCommand NTAutomationCommand(List<PaletteCommand> candidates, object wanted)
    {
        string? text = wanted as string;
        if (text is not null)
        {
            PaletteCommand? found = candidates.FirstOrDefault(c => c.Text == text)
                ?? candidates.FirstOrDefault(c => NTAutomation.Plain(c.Text).Equals(NTAutomation.Plain(text), StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                return found;
            }
        }

        try
        {
            return candidates[NTAutomation.ItemIndex(candidates.Count, i => candidates[i].Text, wanted)];
        }
        catch (NTAutomationException)
        {
            throw new NTAutomationException($"no command '{wanted}' (commands: {string.Join(", ", candidates.Select(c => c.Text))})");
        }
    }
}
