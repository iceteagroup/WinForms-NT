// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>The relations between the nodes of a snapshot (AT-SPI2 relation types, UI Automation's LabeledBy and ControllerFor).</summary>
public enum PlatformAccessibleRelationType
{
    /// <summary>The node is labelled by the targets (a text box by the label before it in the tab order).</summary>
    LabelledBy,

    /// <summary>The node is the label of the targets (the reverse of <see cref="LabelledBy"/>).</summary>
    LabelFor,

    /// <summary>The node controls the targets (a combo box its list, a tab its page).</summary>
    ControllerFor,

    /// <summary>The node is controlled by the targets (the reverse of <see cref="ControllerFor"/>).</summary>
    ControlledBy,

    /// <summary>The node is a member of a group made of the targets (the radio buttons of a container, the node included).</summary>
    MemberOf,
}

/// <summary>A relation of a node: its type and the ids of the related nodes in the same snapshot.</summary>
public sealed record PlatformAccessibleRelation(PlatformAccessibleRelationType Type, IReadOnlyList<int> Targets);

public sealed partial class PlatformAccessibleNode
{
    /// <summary>The relations of the node (labelled by, label for, controller for, controlled by, member of).</summary>
    public IReadOnlyList<PlatformAccessibleRelation> Relations { get; internal set; } = [];

    /// <summary>The related nodes of a type, in the snapshot of the node.</summary>
    public IEnumerable<PlatformAccessibleNode> GetRelated(PlatformAccessibleRelationType type)
    {
        foreach (PlatformAccessibleRelation relation in Relations)
        {
            if (relation.Type != type)
            {
                continue;
            }

            foreach (int id in relation.Targets)
            {
                if (Tree.Find(id) is { } target)
                {
                    yield return target;
                }
            }
        }
    }
}

public sealed partial class PlatformAccessibilityTree
{
    // Called by Build when all the nodes exist: the relations of the accessible objects (AccessibleObject.NTRelations)
    // resolved to node ids, and their reverse relations.
    private static void FillRelations(Dictionary<AccessibleObject, int> ids, Dictionary<int, PlatformAccessibleNode> byId)
    {
        Dictionary<(int Node, PlatformAccessibleRelationType Type), List<int>>? relations = null;
        foreach (PlatformAccessibleNode node in byId.Values)
        {
            IEnumerable<(PlatformAccessibleRelationType Type, AccessibleObject Target)>? related;
            try
            {
                related = node.Object.NTRelations;
            }
            catch (Exception)
            {
                related = null;
            }

            if (related is null)
            {
                continue;
            }

            foreach ((PlatformAccessibleRelationType type, AccessibleObject target) in related)
            {
                if (!ids.TryGetValue(target, out int targetId))
                {
                    continue;
                }

                relations ??= [];
                Add(node.Id, type, targetId);
                PlatformAccessibleRelationType? reverse = type switch
                {
                    PlatformAccessibleRelationType.LabelledBy => PlatformAccessibleRelationType.LabelFor,
                    PlatformAccessibleRelationType.LabelFor => PlatformAccessibleRelationType.LabelledBy,
                    PlatformAccessibleRelationType.ControllerFor => PlatformAccessibleRelationType.ControlledBy,
                    PlatformAccessibleRelationType.ControlledBy => PlatformAccessibleRelationType.ControllerFor,
                    _ => null,
                };
                if (reverse is { } r)
                {
                    Add(targetId, r, node.Id);
                }
            }
        }

        if (relations is null)
        {
            return;
        }

        foreach (IGrouping<int, KeyValuePair<(int Node, PlatformAccessibleRelationType Type), List<int>>> group in relations.GroupBy(p => p.Key.Node))
        {
            byId[group.Key].Relations = [.. group.OrderBy(p => p.Key.Type).Select(p => new PlatformAccessibleRelation(p.Key.Type, p.Value.ToArray()))];
        }

        void Add(int node, PlatformAccessibleRelationType type, int target)
        {
            if (!relations!.TryGetValue((node, type), out List<int>? targets))
            {
                relations[(node, type)] = targets = [];
            }

            if (!targets.Contains(target))
            {
                targets.Add(target);
            }
        }
    }
}
