// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Platform.PlatformAccessibilityMapping;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The relations of the nodes (labelled by / label for, member of, controller for / controlled by) and the AT-SPI2
///  roles of the containers (named panels, unnamed fillers).
/// </summary>
public class AccessibilityRelationTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(500, 400), Text = "Relations" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree);
    }

    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, Control control)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, control.AccessibilityObject));

    [Fact]
    public void Label_BeforeAControl_LabelsIt()
    {
        Label label = new() { Text = "&Name:", Bounds = new Rectangle(10, 10, 60, 20), TabIndex = 0 };
        TextBox box = new() { Bounds = new Rectangle(80, 10, 150, 23), TabIndex = 1 };
        Button button = new() { Text = "OK", Bounds = new Rectangle(240, 10, 80, 25), TabIndex = 2 };
        Label status = new() { Text = "Status", Bounds = new Rectangle(10, 40, 100, 20), TabIndex = 3 };
        (Form form, PlatformAccessibilityTree tree) = Show(label, box, button, status);
        using (form)
        {
            PlatformAccessibleNode boxNode = NodeOf(tree, box);
            PlatformAccessibleNode labelNode = NodeOf(tree, label);
            Assert.Equal([labelNode.Id], boxNode.GetRelated(PlatformAccessibleRelationType.LabelledBy).Select(n => n.Id));
            Assert.Equal([boxNode.Id], labelNode.GetRelated(PlatformAccessibleRelationType.LabelFor).Select(n => n.Id));

            // A button has its own text: no label; a label is not labelled.
            Assert.Empty(NodeOf(tree, button).Relations);
            Assert.Empty(NodeOf(tree, status).GetRelated(PlatformAccessibleRelationType.LabelledBy));
        }
    }

    [Fact]
    public void RadioButtons_AreMembersOfTheirGroup()
    {
        GroupBox size = new() { Text = "Size", Bounds = new Rectangle(10, 10, 200, 100) };
        RadioButton small = new() { Text = "Small", Bounds = new Rectangle(10, 20, 100, 22) };
        RadioButton large = new() { Text = "Large", Bounds = new Rectangle(10, 45, 100, 22) };
        size.Controls.AddRange([small, large]);
        RadioButton other = new() { Text = "Other", Bounds = new Rectangle(250, 10, 100, 22) };
        (Form form, PlatformAccessibilityTree tree) = Show(size, other);
        using (form)
        {
            int[] group = [NodeOf(tree, small).Id, NodeOf(tree, large).Id];
            Assert.Equal(group.Order(), NodeOf(tree, small).GetRelated(PlatformAccessibleRelationType.MemberOf).Select(n => n.Id).Order());
            Assert.Equal(group.Order(), NodeOf(tree, large).GetRelated(PlatformAccessibleRelationType.MemberOf).Select(n => n.Id).Order());
            Assert.Equal([NodeOf(tree, other).Id], NodeOf(tree, other).GetRelated(PlatformAccessibleRelationType.MemberOf).Select(n => n.Id));
        }
    }

    [Fact]
    public void ComboBoxAndTab_ControlTheirListAndPage()
    {
        ComboBox combo = new() { Bounds = new Rectangle(10, 10, 150, 23) };
        combo.Items.AddRange(["One", "Two"]);
        TabControl tabs = new() { Bounds = new Rectangle(10, 50, 300, 200) };
        TabPage first = new("First");
        TabPage second = new("Second");
        tabs.TabPages.AddRange([first, second]);
        (Form form, PlatformAccessibilityTree tree) = Show(combo, tabs);
        using (form)
        {
            PlatformAccessibleNode comboNode = NodeOf(tree, combo);
            PlatformAccessibleNode list = Assert.Single(comboNode.GetRelated(PlatformAccessibleRelationType.ControllerFor));
            Assert.Equal(AccessibleRole.List, list.Role);
            Assert.Equal([comboNode.Id], list.GetRelated(PlatformAccessibleRelationType.ControlledBy).Select(n => n.Id));

            PlatformAccessibleNode tab = tree.Nodes.Single(n => n.Role == AccessibleRole.PageTab && n.Name == "First");
            Assert.Equal([NodeOf(tree, first).Id], tab.GetRelated(PlatformAccessibleRelationType.ControllerFor).Select(n => n.Id));
        }
    }

    [Fact]
    public void FixedTexts_AreLocalized()
    {
        Globalization.CultureInfo ui = Globalization.CultureInfo.CurrentUICulture;
        Globalization.CultureInfo culture = Globalization.CultureInfo.CurrentCulture;
        try
        {
            Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.CurrentCulture = Globalization.CultureInfo.GetCultureInfo("de-DE");
            VScrollBar bar = new() { Bounds = new Rectangle(10, 10, 17, 150) };
            (Form form, PlatformAccessibilityTree tree) = Show(bar);
            using (form)
            {
                string[] names = [.. NodeOf(tree, bar).Children.Select(n => n.Name ?? string.Empty)];
                Assert.Contains("Zeile nach oben", names);
                Assert.Contains("Seite nach unten", names);
                Assert.Contains("Position", names);
                PlatformAccessibleText text = new("ab\ncd", 4, 0, 4, [3], multiline: true);
                Assert.Equal("Einfügemarke in Zeile 2, Zeichen 2", text.DescribeCaret());
            }
        }
        finally
        {
            Globalization.CultureInfo.CurrentUICulture = ui;
            Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void AtSpi_Containers_NamedPanelsAndUnnamedFillers()
    {
        GroupBox group = new() { Text = "Options", Bounds = new Rectangle(10, 10, 200, 100) };
        Panel unnamed = new() { Bounds = new Rectangle(220, 10, 100, 100) };
        unnamed.Controls.Add(new Button { Text = "Inside", Bounds = new Rectangle(5, 5, 80, 25) });
        Panel named = new() { Bounds = new Rectangle(330, 10, 100, 100), AccessibleName = "Toolbox" };
        named.Controls.Add(new Button { Text = "Tool", Bounds = new Rectangle(5, 5, 80, 25) });
        (Form form, PlatformAccessibilityTree tree) = Show(group, unnamed, named);
        using (form)
        {
            Assert.Equal(AtSpiRole.Panel, AtSpiRoleOf(NodeOf(tree, group)));
            Assert.Equal(AtSpiRole.Filler, AtSpiRoleOf(NodeOf(tree, unnamed)));
            Assert.Equal(AtSpiRole.Panel, AtSpiRoleOf(NodeOf(tree, named)));
            Assert.Equal(AtSpiRelation.LabelledBy, AtSpiRelationOf(PlatformAccessibleRelationType.LabelledBy));
            Assert.Equal((uint)5, (uint)AtSpiRelationOf(PlatformAccessibleRelationType.MemberOf));
        }
    }
}
