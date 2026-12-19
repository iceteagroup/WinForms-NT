// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a tree view and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class TreeView : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_treePath = NTAutomation.Parameter("path", typeof(string), "The node: the path of child indexes from the roots (2/0/1), or a node's text (or a path of texts).");
    private static readonly AutomationActionParameter s_treeOptionalPath = NTAutomation.Parameter("path", typeof(string), "The node (none: every node).", required: false);

    private static readonly NTAutomationActions s_treeViewActions = new(
        NTAutomationActions.Action<TreeView>("select", "Selects a node (its parents expanded, scrolled into view).", [s_treePath], (t, a) =>
        {
            TreeNode node = NTAutomation.FindNode(t, NTAutomation.RequiredText(a, "path"), expand: true);
            t.SelectedNode = node;
            node.EnsureVisible();
            return new Dictionary<string, object?> { ["selected"] = node.FullPath };
        }),
        NTAutomationActions.Action<TreeView>("expand", "Expands a node (none: every node).", [s_treeOptionalPath], (t, a) => t.NTAutomationExpand(NTAutomation.Text(a, "path"), expand: true)),
        NTAutomationActions.Action<TreeView>("collapse", "Collapses a node (none: every node).", [s_treeOptionalPath], (t, a) => t.NTAutomationExpand(NTAutomation.Text(a, "path"), expand: false)),
        NTAutomationActions.Action<TreeView>("check", "Checks or unchecks a node (with CheckBoxes).",
            [s_treePath, NTAutomation.Parameter("state", typeof(string), "checked (default) or unchecked.", required: false)], (t, a) =>
        {
            TreeNode node = NTAutomation.FindNode(t, NTAutomation.RequiredText(a, "path"), expand: true);
            node.Checked = NTAutomation.State(NTAutomation.Text(a, "state")) != CheckState.Unchecked;
            return new Dictionary<string, object?> { ["node"] = node.FullPath, ["checked"] = node.Checked };
        }),
        NTAutomationActions.Action<TreeView>("click_node", "A real click on a node's text (its parents expanded, scrolled into view).",
            [s_treePath, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (t, a) =>
        {
            TreeNode node = NTAutomation.FindNode(t, NTAutomation.RequiredText(a, "path"), expand: true);
            node.EnsureVisible();
            t.PerformLayout();
            return NTAutomation.Click(t, node.Bounds, NTAutomation.Bool(a, "double", false));
        }),
        NTAutomationActions.Action<TreeView>("ensure_visible", "Expands a node's parents and scrolls it into view.", [s_treePath], (t, a) =>
        {
            NTAutomation.FindNode(t, NTAutomation.RequiredText(a, "path"), expand: true).EnsureVisible();
            return null;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_treeViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_treeViewActions.Invoke(this, action, arguments);

    /// <summary>
    ///  Every node, depth first, one row each: its path of indexes (what the actions take), its text and level, whether it is
    ///  expanded, checked and selected, and how many children it has.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<IReadOnlyList<object?>>();
        int index = 0;
        Walk(Nodes, "", 0);
        return new AutomationDataPage(["Path", "Text", "Level", "Children", "Expanded", "Checked", "Selected"], rows, index)
        {
            Details = new Dictionary<string, object?> { ["kind"] = "tree", ["check_boxes"] = CheckBoxes, ["selected_path"] = SelectedNode?.FullPath },
        };

        void Walk(TreeNodeCollection nodes, string prefix, int level)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                TreeNode node = nodes[i];
                string path = prefix.Length == 0 ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : prefix + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (index >= offset && index < offset + limit)
                {
                    rows.Add([path, NTAutomation.Cell(node.Text), level, node.Nodes.Count, node.IsExpanded, CheckBoxes ? node.Checked : null, node.IsSelected]);
                }

                index++;
                Walk(node.Nodes, path, level + 1);
            }
        }
    }

    private Dictionary<string, object?>? NTAutomationExpand(string? path, bool expand)
    {
        if (path is null)
        {
            if (expand)
            {
                ExpandAll();
            }
            else
            {
                CollapseAll();
            }

            return null;
        }

        TreeNode node = NTAutomation.FindNode(this, path, expand: true);
        if (expand)
        {
            node.Expand();
        }
        else
        {
            node.Collapse();
        }

        return new Dictionary<string, object?> { ["node"] = node.FullPath, ["expanded"] = node.IsExpanded };
    }
}
