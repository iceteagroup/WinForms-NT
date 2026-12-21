// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>Where WinForms NT controls hold their children.</summary>
public static class WinFormsSlots
{
    /// <summary><see cref="Control.Controls"/>, in render order: with docking, the last child docks first (as
    /// <c>Controls.AddRange</c> and the fluent markup's <c>Children</c>).</summary>
    public static readonly ChildSlot Controls = new ControlsSlot();

    /// <summary><see cref="ToolStrip.Items"/> (menu strips, tool strips, status strips, context menus).</summary>
    public static readonly ChildSlot StripItems = new ListSlot<ToolStrip>("Items", s => s.Items);

    /// <summary><see cref="ToolStripDropDownItem.DropDownItems"/> (the items of a menu item).</summary>
    public static readonly ChildSlot DropDownItems = new ListSlot<ToolStripDropDownItem>("DropDownItems", i => i.DropDownItems);

    /// <summary>The first panel of a <see cref="SplitContainer"/>.</summary>
    public static readonly ChildSlot Panel1 = new PanelSlot("Panel1", s => s.Panel1);

    /// <summary>The second panel of a <see cref="SplitContainer"/>.</summary>
    public static readonly ChildSlot Panel2 = new PanelSlot("Panel2", s => s.Panel2);

    /// <summary>The slot a control's children go to when none is named.</summary>
    public static ChildSlot? Default(object native) => native switch
    {
        ToolStrip => StripItems,
        ToolStripDropDownItem => DropDownItems,
        SplitContainer => null, // Panel1 and Panel2: name one
        Control => Controls,
        _ => null,
    };

    private sealed class ControlsSlot() : ChildSlot("Controls")
    {
        public override void Insert(object parent, int index, object child)
        {
            var controls = ((Control)parent).Controls;
            var control = (Control)child;
            controls.Add(control);
            if (controls.GetChildIndex(control) != index)
                controls.SetChildIndex(control, index);
        }

        public override void Remove(object parent, int index, object child) => ((Control)parent).Controls.Remove((Control)child);

        public override void Move(object parent, int from, int to, object child) =>
            ((Control)parent).Controls.SetChildIndex((Control)child, to);
    }

    private sealed class PanelSlot(string name, Func<SplitContainer, SplitterPanel> panel) : ChildSlot(name)
    {
        public override void Insert(object parent, int index, object child) => Controls.Insert(panel((SplitContainer)parent), index, child);

        public override void Remove(object parent, int index, object child) => Controls.Remove(panel((SplitContainer)parent), index, child);

        public override void Move(object parent, int from, int to, object child) => Controls.Move(panel((SplitContainer)parent), from, to, child);
    }
}
