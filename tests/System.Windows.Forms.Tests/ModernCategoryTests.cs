// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Reflection;

namespace System.Windows.Forms.Tests;

/// <summary>The Modern controls say they are Modern: the designers' toolboxes group them by their [Category].</summary>
public class ModernCategoryTests
{
    public static TheoryData<Type> ModernToolboxTypes()
    {
        TheoryData<Type> types = [];
        foreach (Type type in typeof(KpiPanel).Assembly.GetExportedTypes())
        {
            if (!type.IsAbstract && typeof(IComponent).IsAssignableFrom(type) && type.GetCustomAttribute<DescriptionAttribute>(inherit: false) is not null
                && IsModern(type))
            {
                types.Add(type);
            }
        }

        return types;
    }

    // The toolbox items of src/System.Windows.Forms/Modern (not their collections, items and event arguments).
    private static bool IsModern(Type type) => s_modern.Contains(type.Name);

    private static readonly HashSet<string> s_modern =
    [
        "ActionCard", "ActionCardList", "ApprovalTrail", "Avatar", "AvatarGroup", "ChartView", "ChatBox", "ChipGroup", "ChipLabel",
        "CommandPalette", "DiffViewer", "DropZone", "EmptyState", "GanttView", "HeatmapCalendar", "HtmlView", "KanbanBoard", "KpiPanel",
        "MapView", "MarkdownView", "MediaPlayerView", "MeterBar", "OrgChart", "QueryBuilder", "RadialGauge", "SchedulerView", "SegmentedButton",
        "Sparkline", "Stepper", "Timeline",
    ];

    [Fact]
    public void EveryModernControl_IsFound() => Assert.Equal(s_modern.Count, ModernToolboxTypes().Count);

    [Theory]
    [MemberData(nameof(ModernToolboxTypes))]
    public void TheControl_IsInTheModernCategory(Type type)
        => Assert.Equal("Modern", type.GetCustomAttribute<CategoryAttribute>(inherit: false)?.Category);
}
