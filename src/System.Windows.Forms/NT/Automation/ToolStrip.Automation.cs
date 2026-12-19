// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a tool strip (and its derived MenuStrip, StatusStrip, ToolStripDropDown,
// ContextMenuStrip) and read from it (docs/MCP.md, "Actions", "Reading data"). Items are named by a path of their
// texts or names through the drop-downs ("File > Export > PDF"), as the data lists them.
public partial class ToolStrip : IAutomationActions, IAutomationData
{
    private const string NTAutomationPathSeparator = " > ";

    private static readonly AutomationActionParameter s_automationItemPath = NTAutomation.Parameter("item", typeof(string),
        "The item: the path of the texts (or names, or indexes) of the items through the drop-downs, File > Export > PDF.");

    private static readonly NTAutomationActions s_toolStripActions = new(
        NTAutomationActions.Action<ToolStrip>("click_item", "Clicks an item, opening the drop-downs on the way: a real click when the item is shown, else PerformClick (Click, ItemClicked run).",
            [s_automationItemPath], (t, a) => t.NTAutomationClickItem(NTAutomation.RequiredText(a, "item"))),
        NTAutomationActions.Action<ToolStrip>("check", "Checks or unchecks a menu item or a button (Checked, CheckedChanged run).",
            [s_automationItemPath, NTAutomation.s_stateParameter], (t, a) =>
        {
            ToolStripItem item = t.NTAutomationFind(NTAutomation.RequiredText(a, "item"), open: false);
            CheckState state = NTAutomation.State(NTAutomation.Text(a, "state"));
            switch (item)
            {
                case ToolStripMenuItem menuItem:
                    menuItem.CheckState = state;
                    return new Dictionary<string, object?> { ["item"] = NTAutomationPath(item), ["checked"] = menuItem.Checked, ["state"] = menuItem.CheckState.ToString() };
                case ToolStripButton button:
                    button.CheckState = state;
                    return new Dictionary<string, object?> { ["item"] = NTAutomationPath(item), ["checked"] = button.Checked, ["state"] = button.CheckState.ToString() };
                default:
                    throw new NTAutomationException($"the item '{NTAutomationPath(item)}' ({item.GetType().Name}) cannot be checked: only menu items and buttons can");
            }
        }),
        NTAutomationActions.Action<ToolStrip>("expand", "Opens an item's drop-down (and those on the way).", [s_automationItemPath], (t, a) =>
        {
            ToolStripItem item = t.NTAutomationFind(NTAutomation.RequiredText(a, "item"), open: true);
            if (item is not ToolStripDropDownItem { HasDropDownItems: true } dropDown)
            {
                throw new NTAutomationException($"the item '{NTAutomationPath(item)}' has no drop-down");
            }

            dropDown.ShowDropDown();
            return new Dictionary<string, object?> { ["item"] = NTAutomationPath(item), ["expanded"] = dropDown.DropDown.Visible };
        }),
        NTAutomationActions.Action<ToolStrip>("collapse", "Closes an item's drop-down (none: every drop-down open from this strip, or the drop-down itself).",
            [NTAutomation.Parameter("item", typeof(string), "The item (none: all).", required: false)], (t, a) =>
        {
            if (NTAutomation.Text(a, "item") is { } path)
            {
                ToolStripItem item = t.NTAutomationFind(path, open: false);
                if (item is not ToolStripDropDownItem dropDown)
                {
                    throw new NTAutomationException($"the item '{NTAutomationPath(item)}' has no drop-down");
                }

                dropDown.HideDropDown();
                return new Dictionary<string, object?> { ["item"] = NTAutomationPath(item), ["expanded"] = false };
            }

            foreach (ToolStripDropDownItem dropDown in t.Items.OfType<ToolStripDropDownItem>())
            {
                if (dropDown.Pressed || dropDown.DropDown.Visible)
                {
                    dropDown.HideDropDown();
                }
            }

            if (t is ToolStripDropDown { Visible: true } self)
            {
                self.Close(ToolStripDropDownCloseReason.CloseCalled);
            }

            return null;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_toolStripActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_toolStripActions.Invoke(this, action, arguments);

    /// <summary>Every item, depth first through the drop-downs (open or not), one row each with its path (what the actions take).</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<object?[]>();
        var open = new List<string>();
        Walk(Items, "");
        return NTAutomation.RowsPage(["Path", "Text", "Name", "Type", "Enabled", "Visible", "Checked", "ShortcutKeys", "HasDropDown"], rows, offset, limit,
            new Dictionary<string, object?> { ["kind"] = GetType().Name, ["open"] = open.ToArray() });

        void Walk(ToolStripItemCollection items, string prefix)
        {
            for (int i = 0; i < items.Count; i++)
            {
                ToolStripItem item = items[i];
                string path = prefix + NTAutomationSegment(item, i);
                bool hasDropDown = item is ToolStripDropDownItem { HasDropDownItems: true };
                rows.Add(
                [
                    path, item.Text, item.Name, item.GetType().Name, item.Enabled, item.Available,
                    item switch
                    {
                        ToolStripMenuItem menuItem => menuItem.Checked,
                        ToolStripButton button => button.CheckOnClick || button.Checked ? button.Checked : null,
                        _ => null,
                    },
                    item is ToolStripMenuItem { ShortcutKeys: not Keys.None } shortcut
                        ? shortcut.ShortcutKeyDisplayString ?? TypeDescriptor.GetConverter(typeof(Keys)).ConvertToString(null, CultureInfo.InvariantCulture, shortcut.ShortcutKeys)
                        : null,
                    hasDropDown,
                ]);
                if (hasDropDown)
                {
                    var dropDown = (ToolStripDropDownItem)item;
                    if (dropDown.DropDown.Visible)
                    {
                        open.Add(path);
                    }

                    Walk(dropDown.DropDownItems, path + NTAutomationPathSeparator);
                }
            }
        }
    }

    /// <summary>How a path names an item: its text as displayed, else its name, else its index.</summary>
    private static string NTAutomationSegment(ToolStripItem item, int index)
        => NTAutomation.Plain(item.Text) is { Length: > 0 } text ? text : !string.IsNullOrEmpty(item.Name) ? item.Name : index.ToString(CultureInfo.InvariantCulture);

    /// <summary>The path of an item from its strip, for the answers.</summary>
    private static string NTAutomationPath(ToolStripItem item)
    {
        var parts = new List<string>();
        for (ToolStripItem? at = item; at is not null; at = (at.Owner as ToolStripDropDown)?.OwnerItem)
        {
            ToolStripItemCollection? siblings = at.Owner?.Items;
            parts.Insert(0, NTAutomationSegment(at, siblings?.IndexOf(at) ?? 0));
        }

        return string.Join(NTAutomationPathSeparator, parts);
    }

    /// <summary>
    ///  An item by its path; each part is matched by text as displayed (without the mnemonic and a trailing "..."), then
    ///  name, then index. With <paramref name="open"/>, the drop-downs on the way are opened, as the user goes through them.
    /// </summary>
    private ToolStripItem NTAutomationFind(string path, bool open)
    {
        string[] parts = [.. path.Split('>').Select(p => p.Trim()).Where(p => p.Length > 0)];
        if (parts.Length == 0)
        {
            throw new NTAutomationException("no item was named");
        }

        ToolStripItemCollection items = Items;
        ToolStripItem? item = null;
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            item = items.Cast<ToolStripItem>().FirstOrDefault(c => c.Text == part)
                ?? items.Cast<ToolStripItem>().FirstOrDefault(c => NTAutomation.Names(part, c.Text, c.Name))
                ?? (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < items.Count ? items[index] : null)
                ?? throw new NTAutomationException($"no item '{part}'{(i > 0 ? $" in '{string.Join(NTAutomationPathSeparator, parts[..i])}'" : "")} (items: {string.Join(", ", items.Cast<ToolStripItem>().Select((c, n) => NTAutomationSegment(c, n)))})");
            if (i == parts.Length - 1)
            {
                break;
            }

            if (item is not ToolStripDropDownItem { HasDropDownItems: true } dropDown)
            {
                throw new NTAutomationException($"the item '{string.Join(NTAutomationPathSeparator, parts[..(i + 1)])}' has no drop-down");
            }

            if (open)
            {
                if (!item.Enabled)
                {
                    throw new NTAutomationException($"the item '{string.Join(NTAutomationPathSeparator, parts[..(i + 1)])}' is disabled");
                }

                dropDown.ShowDropDown();
            }

            items = dropDown.DropDownItems;
        }

        return item!;
    }

    /// <summary>
    ///  Clicks an item: real input on its bounds when it is shown (on an open drop-down, a strip on a window that is
    ///  shown), so that the events run as for the user; else PerformClick (an item of a menu that is not open).
    /// </summary>
    private Dictionary<string, object?> NTAutomationClickItem(string path)
    {
        ToolStripItem item = NTAutomationFind(path, open: true);
        if (!item.Enabled)
        {
            throw new NTAutomationException($"the item '{NTAutomationPath(item)}' is disabled");
        }

        if (!item.Available)
        {
            throw new NTAutomationException($"the item '{NTAutomationPath(item)}' is hidden (Available is false)");
        }

        string done = NTAutomationPath(item);
        bool shown = item.Visible && item.Placement == ToolStripItemPlacement.Main && item.Bounds.Width > 0 && item.Bounds.Height > 0
            && item.GetCurrentParent() is { Visible: true, NTTopLevel: { IsDisposed: false } window } && window.Window.Visible;
        if (shown)
        {
            NTAutomationInput.Click(NTAutomationInput.At(item));
        }
        else
        {
            item.PerformClick();
        }

        return new Dictionary<string, object?> { ["clicked"] = done, ["input"] = shown ? "click" : "perform_click" };
    }
}
