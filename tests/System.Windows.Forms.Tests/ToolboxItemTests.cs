// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Reflection;

namespace System.Windows.Forms.Tests;

/// <summary>
///  What the designers' toolboxes offer is each control's [ToolboxItem]: the base and helper types say false, every
///  control that is an item says true itself. The toolboxes read the attribute inherited (the nearest declaration up
///  the base chain), and a false declared here does not hide a type of another assembly: a user's or a vendor's
///  control derived from Control is still an item (the designers' shared toolbox rules).
/// </summary>
public class ToolboxItemTests
{
    // Read as Visual Studio reads it: through TypeDescriptor, inherited.
    private static bool IsToolboxItem(Type type)
        => TypeDescriptor.GetAttributes(type)[typeof(ToolboxItemAttribute)] is not ToolboxItemAttribute { ToolboxItemTypeName.Length: 0 };

    // The creatable, current controls of System.Windows.Forms: what a toolbox could offer.
    private static IEnumerable<Type> CreatableControls()
        => typeof(Control).Assembly.GetExportedTypes().Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition && !t.IsNested
            && typeof(Control).IsAssignableFrom(t)
            && (t.GetConstructor(Type.EmptyTypes) is not null || t.GetConstructor([typeof(IContainer)]) is not null)
            && t.GetCustomAttribute<ObsoleteAttribute>() is null
            && t.GetCustomAttribute<BrowsableAttribute>() is not { Browsable: false }
            && t.GetCustomAttribute<DesignTimeVisibleAttribute>() is not { Visible: false });

    [Theory]
    [InlineData(typeof(Control))]
    [InlineData(typeof(ScrollableControl))]
    [InlineData(typeof(ContainerControl))]
    [InlineData(typeof(UserControl))]
    [InlineData(typeof(ToolStripDropDown))]
    [InlineData(typeof(ToolStripDropDownMenu))]
    [InlineData(typeof(ToolStripPanel))]
    [InlineData(typeof(DataGridViewTextBoxEditingControl))]
    [InlineData(typeof(DataGridViewComboBoxEditingControl))]
    public void TheBaseOrHelperType_IsNoToolboxItem(Type type) => Assert.False(IsToolboxItem(type));

    [Theory]
    [InlineData(typeof(ContextMenuStrip))]
    [InlineData(typeof(ToolStrip))]
    [InlineData(typeof(MenuStrip))]
    [InlineData(typeof(ComboBox))]
    [InlineData(typeof(TextBox))]
    [InlineData(typeof(Panel))]
    [InlineData(typeof(ToolStripContainer))]
    [InlineData(typeof(KpiPanel))]
    [InlineData(typeof(GanttView))]
    public void TheControl_IsAToolboxItem(Type type) => Assert.True(IsToolboxItem(type));

    /// <summary>
    ///  Every creatable control says itself (or a base below Control's own bases says) whether it is an item: none is
    ///  hidden only because Control, ScrollableControl or ContainerControl say false, and none is an item by default.
    /// </summary>
    [Fact]
    public void EveryControl_SaysWhetherItIsAToolboxItem()
    {
        Type[] bases = [typeof(Control), typeof(ScrollableControl), typeof(ContainerControl)];
        List<string> silent = [];
        foreach (Type type in CreatableControls())
        {
            Type? declarer = null;
            for (Type? t = type; t is not null && declarer is null; t = t.BaseType)
            {
                if (t.GetCustomAttribute<ToolboxItemAttribute>(inherit: false) is not null)
                {
                    declarer = t;
                }
            }

            if (declarer is null || (bases.Contains(declarer) && !bases.Contains(type)))
            {
                silent.Add(type.Name);
            }
        }

        Assert.Empty(silent);
    }
}
