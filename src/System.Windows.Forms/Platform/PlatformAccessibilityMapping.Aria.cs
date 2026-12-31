// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

public static partial class PlatformAccessibilityMapping
{
    // ---------------------------------------------------------------------------------------------------------
    // Web (ARIA)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The ARIA role of a node in a web page; <see langword="null"/> for static text (its text is the content of the
    ///  element), and an empty string for a node that has no element of its own (a layout panel, a scroll bar).
    /// </summary>
    public static string? AriaRoleOf(PlatformAccessibleNode node)
    {
        switch (node.Role)
        {
            case AccessibleRole.StaticText or AccessibleRole.TitleBar:
                return null;
            case AccessibleRole.PushButton or AccessibleRole.ButtonDropDownGrid or AccessibleRole.OutlineButton or AccessibleRole.ButtonMenu
                or AccessibleRole.ButtonDropDown or AccessibleRole.SplitButton:
                return "button";
            case AccessibleRole.CheckButton:
                return "checkbox";
            case AccessibleRole.RadioButton:
                return "radio";
            case AccessibleRole.Link:
                return "link";
            case AccessibleRole.Text:
                return "textbox";
            case AccessibleRole.ComboBox or AccessibleRole.DropList:
                return "combobox";
            case AccessibleRole.List or AccessibleRole.Table:
                return node.IsTable || node.Role == AccessibleRole.Table ? "grid" : "listbox";
            case AccessibleRole.ListItem:
                return PlatformAccessibilityTable.IsRow(node) ? "row" : "option";
            case AccessibleRole.Row:
                return node.IsCell ? "gridcell" : "row";
            case AccessibleRole.Cell:
                return node.IsColumnHeader ? "columnheader" : node.IsRowHeader ? "rowheader" : "gridcell";
            case AccessibleRole.ColumnHeader:
                return "columnheader";
            case AccessibleRole.RowHeader:
                return "rowheader";
            case AccessibleRole.Outline:
                return "tree";
            case AccessibleRole.OutlineItem:
                return "treeitem";
            case AccessibleRole.PageTabList:
                return "tablist";
            case AccessibleRole.PageTab:
                return "tab";
            case AccessibleRole.PropertyPage:
                return "tabpanel";
            case AccessibleRole.MenuBar:
                return "menubar";
            case AccessibleRole.MenuPopup:
                return "menu";
            case AccessibleRole.MenuItem:
                return node.IsChecked ? "menuitemcheckbox" : "menuitem";
            case AccessibleRole.ToolBar:
                return "toolbar";
            case AccessibleRole.StatusBar:
                return "status";
            case AccessibleRole.Slider or AccessibleRole.Dial:
                return "slider";
            case AccessibleRole.ProgressBar:
                return "progressbar";
            case AccessibleRole.SpinButton:
                return "spinbutton";
            case AccessibleRole.Graphic or AccessibleRole.Animation or AccessibleRole.Chart or AccessibleRole.Diagram:
                return string.IsNullOrEmpty(node.Name) ? "" : "img";
            case AccessibleRole.ToolTip or AccessibleRole.HelpBalloon:
                return "tooltip";
            case AccessibleRole.Document:
                return "document";
            case AccessibleRole.ScrollBar or AccessibleRole.Grip or AccessibleRole.Separator or AccessibleRole.Border or AccessibleRole.Cursor
                or AccessibleRole.Caret or AccessibleRole.WhiteSpace or AccessibleRole.Sound:
                return "";
            default:
                return string.IsNullOrEmpty(node.Name) ? "" : "group";
        }
    }

    /// <summary>
    ///  Builds the elements of a window for a web page. <paramref name="elements"/> gets, for each node of the tree, the
    ///  id of its element, or of the nearest container that has one.
    /// </summary>
    internal static AriaNode BuildAria(PlatformAccessibleNode root, string title, bool modal, Dictionary<int, int> elements)
    {
        AriaNode result = new(root.Id)
        {
            Role = modal ? "dialog" : AriaRoleOf(root) is "menu" ? "menu" : root.Role is AccessibleRole.ToolTip ? "tooltip" : "group",
            Bounds = BoundsOf(root),
        };
        if (root.Object is Control.ControlAccessibleObject { Owner: Form } && !modal)
        {
            result.Role = "region";
        }

        result.Set("aria-label", string.IsNullOrEmpty(root.Name) ? title : root.Name);
        result.Set("aria-description", DescriptionOf(root));
        if (modal)
        {
            result.Set("aria-modal", true);
        }

        elements[root.Id] = root.Id;
        AddAriaChildren(root, result, elements);
        return result;
    }

    private static (double, double, double, double) BoundsOf(PlatformAccessibleNode node)
    {
        Rectangle bounds = node.Bounds;
        return (bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    private static string? DescriptionOf(PlatformAccessibleNode node)
        => (string.IsNullOrEmpty(node.Description) ? node.Help : node.Description) is { Length: > 0 } text && text != node.Name ? text : null;

    private static void AddAriaChildren(PlatformAccessibleNode container, AriaNode parent, Dictionary<int, int> elements)
    {
        foreach (PlatformAccessibleNode child in container.Children)
        {
            AddAria(child, parent, elements);
        }
    }

    private static void AddAria(PlatformAccessibleNode node, AriaNode parent, Dictionary<int, int> elements)
    {
        string? role = AriaRoleOf(node);
        if (role is { Length: 0 } || (role is null && string.IsNullOrEmpty(node.Label)))
        {
            elements[node.Id] = parent.Id;
            if (node.Role is not AccessibleRole.ScrollBar)
            {
                AddAriaChildren(node, parent, elements);
            }

            return;
        }

        // The edit field of a combo box or an up-down is the element of both.
        PlatformAccessibleNode owner = node;
        if (node.Role is AccessibleRole.ComboBox or AccessibleRole.SpinButton && EditOf(node) is { } edit)
        {
            foreach (PlatformAccessibleNode child in node.Children)
            {
                elements[child.Id] = edit.Id;
            }

            elements[node.Id] = edit.Id;
            node = edit;
        }

        AriaNode result = new(node.Id) { Role = role, Bounds = BoundsOf(owner) };
        elements[node.Id] = node.Id;
        parent.Children.Add(result);
        if (role is null)
        {
            result.Text = node.Label;
            result.Set("aria-description", DescriptionOf(node));
            return;
        }

        string? name = !string.IsNullOrEmpty(owner.Name) ? owner.Name : node.Name;
        if (string.IsNullOrEmpty(name))
        {
            name = role is "option" or "treeitem" or "menuitem" or "button" ? node.Value : null;
        }

        result.Set("aria-label", name);
        result.Set("aria-description", DescriptionOf(owner));
        result.Set("aria-keyshortcuts", ShortcutOf(owner.KeyboardShortcut));
        if (!owner.IsEnabled)
        {
            result.Set("aria-disabled", true);
        }

        if (node.IsFocusable && node.IsEnabled)
        {
            result.Flags |= AriaNodeFlags.Focusable;
        }

        if (ClickAction(owner) is not null)
        {
            result.Flags |= AriaNodeFlags.Clickable;
        }

        AddState(owner, node, role, result);
        switch (role)
        {
            // Their content is their name or value (the items of a menu item are in the window of its menu).
            case "button" or "checkbox" or "radio" or "link" or "textbox" or "spinbutton" or "slider" or "progressbar" or "img" or "option" or "tab"
                or "menuitem" or "menuitemcheckbox":
                Leaf(node, node.Id, elements);
                break;
            case "combobox":
                Leaf(owner, node.Id, elements);
                break;
            case "treeitem":
                // The items of an item follow it, with their level.
                elements[node.Id] = node.Id;
                AddAriaChildren(node, parent, elements);
                break;
            case "tablist":
                // Pages are not among the tabs of a tab list: they follow it.
                foreach (PlatformAccessibleNode child in node.Children)
                {
                    AddAria(child, child.Role is AccessibleRole.PageTab ? result : parent, elements);
                }

                break;
            default:
                AddAriaChildren(node, result, elements);
                break;
        }
    }

    private static void Leaf(PlatformAccessibleNode node, int element, Dictionary<int, int> elements)
    {
        foreach (PlatformAccessibleNode child in node.Children)
        {
            elements[child.Id] = element;
            Leaf(child, element, elements);
        }
    }

    private static PlatformAccessibleNode? EditOf(PlatformAccessibleNode node)
    {
        foreach (PlatformAccessibleNode child in node.Children)
        {
            if (child.Role is AccessibleRole.Text)
            {
                return child;
            }
        }

        return null;
    }

    private static void AddState(PlatformAccessibleNode owner, PlatformAccessibleNode node, string role, AriaNode result)
    {
        bool mixed = (owner.States & AccessibleStates.Mixed) != 0;
        switch (role)
        {
            case "checkbox":
                result.Set("aria-checked", mixed ? "mixed" : owner.IsChecked ? "true" : "false");
                break;
            case "radio" or "menuitemcheckbox":
                result.Set("aria-checked", owner.IsChecked);
                break;
            case "option" or "treeitem" when (owner.Actions & PlatformAccessibleActions.Toggle) != 0:
                result.Set("aria-checked", mixed ? "mixed" : owner.IsChecked ? "true" : "false");
                break;
            case "button" when owner.IsCheckable:
                result.Set("aria-pressed", mixed ? "mixed" : owner.IsChecked || (owner.States & AccessibleStates.Pressed) != 0 ? "true" : "false");
                break;
            case "grid":
                if (owner.IsTable)
                {
                    result.Set("aria-rowcount", owner.TableSize.Rows + (HasColumnHeaders(owner) ? 1 : 0));
                    result.Set("aria-colcount", owner.TableSize.Columns);
                }

                break;
            case "tree" or "listbox" when (owner.States & (AccessibleStates.MultiSelectable | AccessibleStates.ExtSelectable)) != 0:
                result.Set("aria-multiselectable", true);
                break;
            case "status":
                // What changes in a status bar (a clock, a progress) is not spoken unless the application announces it.
                result.Set("aria-live", "off");
                break;
        }

        if (role is "option" or "treeitem" or "tab" or "row" or "gridcell" && (owner.IsSelectable || owner.IsSelected || role is "tab"))
        {
            result.Set("aria-selected", owner.IsSelected);
        }

        if (owner.IsExpanded || owner.IsCollapsed)
        {
            result.Set("aria-expanded", owner.IsExpanded);
        }

        if (role is "combobox")
        {
            result.Set("aria-haspopup", "listbox");
        }
        else if (role is "button" or "menuitem" && (owner.States & AccessibleStates.HasPopup) != 0
            || owner.Role is AccessibleRole.ButtonMenu or AccessibleRole.ButtonDropDown or AccessibleRole.SplitButton)
        {
            result.Set("aria-haspopup", "menu");
        }

        if (role is "treeitem")
        {
            result.Set("aria-level", Level(owner));
        }

        if (role is "option" or "treeitem" or "tab" or "menuitem" && owner.ItemPosition is { Index: >= 0, Count: > 0 } position)
        {
            result.Set("aria-posinset", position.Index + 1);
            result.Set("aria-setsize", position.Count);
        }

        if (role is "gridcell" or "columnheader" or "rowheader")
        {
            int headers = PlatformAccessibilityTable.ContainingTable(owner) is { } table && HasColumnHeaders(table) ? 1 : 0;
            if (owner.CellPosition.Row >= 0)
            {
                result.Set("aria-rowindex", owner.CellPosition.Row + 1 + headers);
            }

            if (owner.CellPosition.Column >= 0)
            {
                result.Set("aria-colindex", owner.CellPosition.Column + 1);
            }

            if (owner.CellSpan.RowSpan > 1)
            {
                result.Set("aria-rowspan", owner.CellSpan.RowSpan);
            }

            if (owner.CellSpan.ColumnSpan > 1)
            {
                result.Set("aria-colspan", owner.CellSpan.ColumnSpan);
            }

            if (role is "gridcell" && !string.IsNullOrEmpty(owner.Value))
            {
                // The name of a cell in WinForms is its column and row ("Name Row 0"): a page reads its headers itself.
                result.Attributes.RemoveAll(a => a.Key == "aria-label");
                result.Set("aria-label", owner.Value);
            }
        }

        if (role is "textbox" or "combobox" or "spinbutton")
        {
            bool password = node.IsPassword;
            if (!password)
            {
                result.Text = (node.Value ?? owner.Value)?.Replace("\r\n", "\n", StringComparison.Ordinal);
            }

            if (node.Role is AccessibleRole.Text)
            {
                result.Flags |= AriaNodeFlags.TextField | (password ? AriaNodeFlags.Password : 0);
                if (node.IsReadOnly)
                {
                    result.Set("aria-readonly", true);
                }

                if (node.Text is { IsMultiline: true })
                {
                    result.Set("aria-multiline", true);
                }
            }
        }

        if (role is "slider" or "progressbar" or "spinbutton" && (owner.Range ?? node.Range) is { } range)
        {
            result.Set("aria-valuemin", range.Minimum);
            result.Set("aria-valuemax", range.Maximum);
            result.Set("aria-valuenow", range.Current);
        }
    }

    private static bool HasColumnHeaders(PlatformAccessibleNode table)
        => table.Children.Any(static child => child.IsColumnHeader || child.Children.Any(static inner => inner.IsColumnHeader));

    /// <summary>"Ctrl+S" as aria-keyshortcuts wants it ("Control+S"); <see langword="null"/> for what is not a shortcut.</summary>
    private static string? ShortcutOf(string? shortcut)
    {
        if (string.IsNullOrEmpty(shortcut) || shortcut.Contains(' '))
        {
            return null;
        }

        return shortcut.Replace("Ctrl+", "Control+", StringComparison.OrdinalIgnoreCase);
    }
}
