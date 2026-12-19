// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an org chart and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class OrgChart : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_orgNode = NTAutomation.Parameter("node", typeof(object), "The node: its id, its text (name), or its row index (as data lists them).");
    private static readonly AutomationActionParameter s_orgOptionalNode = NTAutomation.Parameter("node", typeof(object), "The node (none: every node).", required: false);

    private static readonly NTAutomationActions s_orgChartActions = new(
        NTAutomationActions.Action<OrgChart>("select_node", "Selects a node (its parents expanded, scrolled into view), as a click ends up, without NodeClick.", [s_orgNode], (o, a) =>
        {
            OrgNode node = o.NTAutomationShow(NTAutomation.Required(a, "node"));
            o._selected = node;
            o.FocusNode(o._boxByNode[node]);
            return o.NTAutomationDescribe(node);
        }),
        NTAutomationActions.Action<OrgChart>("click_node", "A real click on a node's card, its parents expanded and scrolled into view first (NodeClick; NodeDoubleClick with double).",
            [s_orgNode, NTAutomation.Parameter("double", typeof(bool), "A double click.", required: false)], (o, a) =>
        {
            OrgNode node = o.NTAutomationShow(NTAutomation.Required(a, "node"));
            o.FocusNode(o._boxByNode[node]);
            Rectangle area = o.GetNodeBounds(node);
            area.Intersect(new Rectangle(Point.Empty, o.ClientSize));
            NTAutomation.Click(o, area, NTAutomation.Bool(a, "double", false));
            return o.NTAutomationDescribe(node);
        }),
        NTAutomationActions.Action<OrgChart>("expand", "Expands a node's branch (none: every node), raising ExpandChanged.", [s_orgOptionalNode], (o, a) => o.NTAutomationExpand(a, expand: true)),
        NTAutomationActions.Action<OrgChart>("collapse", "Collapses a node's branch (none: every node), raising ExpandChanged.", [s_orgOptionalNode], (o, a) => o.NTAutomationExpand(a, expand: false)),
        NTAutomationActions.Action<OrgChart>("ensure_visible", "Expands a node's parents and scrolls it into view.", [s_orgNode], (o, a) =>
        {
            OrgNode node = o.NTAutomationShow(NTAutomation.Required(a, "node"));
            o.FocusNode(o._boxByNode[node]);
            return null;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_orgChartActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_orgChartActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  Every node, depth first (those of collapsed branches too): its id, name, title, parent and level, how many reports
    ///  it has, whether it is expanded, shown and selected. Details: the layout, the selected node.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        EnsureLayout();
        List<(OrgNode Node, int Level, int Children)> nodes = NTAutomationNodes();
        var details = new Dictionary<string, object?>
        {
            ["layout"] = ChartLayout.ToString(),
            ["selected"] = _selected?.Id,
            ["shown"] = _boxes.Count,
            ["zoom"] = _zoom,
        };

        return NTAutomation.Table(
            [
                new("Id", "The node's id (what the actions take, as its name or row index)."), new("Text", "Its name."), new("SubText", "Its title."),
                new("Parent", "The id of its parent (none: a root)."), new("Level", "Its depth (0: a root)."), new("Children", "How many direct reports it has."),
                new("Expanded", "Whether its reports are shown when it is."), new("Shown", "Whether its card is shown (its parents expanded)."), new("Selected", "Whether it is the selected node."),
            ],
            nodes.Count, offset, limit, options, "org-chart", i =>
            {
                (OrgNode node, int level, int children) = nodes[i];
                return ([node.Id, node.Text, node.SubText, node.ParentId.Length > 0 ? node.ParentId : null, level, children, IsExpanded(node), _boxByNode.ContainsKey(node), node == _selected], null);
            },
            details);
    }

    /// <summary>Every node depth first (the order of the chart), with its level and how many children it has.</summary>
    private List<(OrgNode Node, int Level, int Children)> NTAutomationNodes()
    {
        HashSet<string> ids = new(Nodes.Select(n => n.Id), StringComparer.Ordinal);
        ILookup<string, OrgNode> children = Nodes.Where(n => n.ParentId.Length > 0 && ids.Contains(n.ParentId)).ToLookup(n => n.ParentId, StringComparer.Ordinal);
        var result = new List<(OrgNode, int, int)>();
        HashSet<OrgNode> seen = [];
        foreach (OrgNode root in Nodes.Where(n => n.ParentId.Length == 0 || !ids.Contains(n.ParentId)))
        {
            Add(root, 0);
        }

        return result;

        void Add(OrgNode node, int level)
        {
            if (!seen.Add(node))
            {
                return;
            }

            result.Add((node, level, children[node.Id].Count()));
            foreach (OrgNode child in children[node.Id])
            {
                Add(child, level + 1);
            }
        }
    }

    private OrgNode NTAutomationNode(object node)
    {
        List<(OrgNode Node, int Level, int Children)> nodes = NTAutomationNodes();
        return nodes[NTAutomation.Pick(nodes.Count, node, "node", i => nodes[i].Node.Id, i => nodes[i].Node.Text)].Node;
    }

    /// <summary>A node with its parents expanded, laid out.</summary>
    private OrgNode NTAutomationShow(object item)
    {
        OrgNode node = NTAutomationNode(item);
        var parents = new List<OrgNode>();
        for (OrgNode? parent = ParentOf(node); parent is not null && !parents.Contains(parent) && parent != node; parent = ParentOf(parent))
        {
            parents.Add(parent);
        }

        foreach (OrgNode parent in Enumerable.Reverse(parents))
        {
            SetExpanded(parent, true);
        }

        EnsureLayout();
        return _boxByNode.ContainsKey(node) ? node : throw new NTAutomationException($"the node '{node.Text}' is not shown");
    }

    private Dictionary<string, object?>? NTAutomationExpand(IReadOnlyDictionary<string, object?> arguments, bool expand)
    {
        if (NTAutomation.Text(arguments, "node") is null)
        {
            foreach ((OrgNode node, _, int children) in NTAutomationNodes())
            {
                if (children > 0)
                {
                    SetExpanded(node, expand);
                }
            }

            return null;
        }

        OrgNode target = NTAutomationNode(NTAutomation.Required(arguments, "node"));
        if (!Nodes.Any(n => n.ParentId == target.Id))
        {
            throw new NTAutomationException($"the node '{target.Text}' has no reports");
        }

        SetExpanded(target, expand);
        return new Dictionary<string, object?> { ["node"] = target.Id, ["expanded"] = IsExpanded(target) };
    }

    private Dictionary<string, object?> NTAutomationDescribe(OrgNode node)
        => new() { ["node"] = node.Id, ["text"] = node.Text, ["selected"] = node == _selected };
}
