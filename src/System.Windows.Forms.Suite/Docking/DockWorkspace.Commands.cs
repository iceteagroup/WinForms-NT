// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Suite;

// The menu of a pane, the list of the tabs and the keys.
public partial class DockWorkspace
{
    /// <summary>Opens the menu of a pane at its caption or tab.</summary>
    public void ShowPaneMenu(DockPane pane)
    {
        Check(pane);
        if (pane.Group?.View is { } view)
        {
            Rectangle at = view.CaptionHeight > 0 ? new Rectangle(0, 0, view.Width, view.CaptionHeight) : view.Tabs[pane.Group.Panes.IndexOf(pane)];
            ShowPaneMenu(pane, view, new Point(at.X + 4, at.Bottom));
        }
    }

    internal void ShowPaneMenu(DockPane pane, Control control, Point location)
    {
        ContextMenuStrip menu = NewMenu();
        BuildPaneMenu(menu, pane);
        DockPaneMenuEventArgs args = new(pane, menu);
        OnPaneMenuOpening(args);
        if (!args.Cancel && menu.Items.Count > 0)
        {
            menu.Show(control, location);
        }
    }

    private ContextMenuStrip NewMenu()
    {
        _menu?.Dispose();
        return _menu = new ContextMenuStrip { RightToLeft = RightToLeft };
    }

    private void BuildPaneMenu(ContextMenuStrip menu, DockPane pane)
    {
        void Add(string name, bool enabled, Action run, bool isChecked = false, ToolStripMenuItem? parent = null)
        {
            ToolStripMenuItem item = new(SuiteText.Get("Dock_" + name)) { Name = name, Enabled = enabled, Checked = isChecked };
            item.Click += (_, _) => run();
            (parent?.DropDownItems ?? menu.Items).Add(item);
        }

        void Then(Action change)
        {
            change();
            if (pane.Workspace == this && pane.State is not (DockPaneState.Hidden or DockPaneState.AutoHidden))
            {
                Activate(pane);
            }
        }

        bool tool = pane.Kind == DockPaneKind.Tool;
        bool movable = AllowDragging && pane.AllowedPlaces != DockPlaces.None;
        DockGroupNode? group = pane.Group;
        Add("Float", movable && pane.State != DockPaneState.Floating && pane.Allows(DockPlaces.Floating), () => Then(() => Float(pane)));
        Add("Dock", movable && pane.State != DockPaneState.Docked, () => Then(() => DockBack(pane)));
        if (tool)
        {
            ToolStripMenuItem to = new(SuiteText.Get("Dock_MoveTo")) { Name = "MoveTo", Enabled = movable };
            Add("Left", pane.Allows(DockPlaces.Left), () => Then(() => DockToEdge(pane, DockEdge.Left)), parent: to);
            Add("Top", pane.Allows(DockPlaces.Top), () => Then(() => DockToEdge(pane, DockEdge.Top)), parent: to);
            Add("Right", pane.Allows(DockPlaces.Right), () => Then(() => DockToEdge(pane, DockEdge.Right)), parent: to);
            Add("Bottom", pane.Allows(DockPlaces.Bottom), () => Then(() => DockToEdge(pane, DockEdge.Bottom)), parent: to);
            Add("Documents", pane.Allows(DockPlaces.Documents), () => Then(() => DockAsDocument(pane)), parent: to);
            menu.Items.Add(to);
            Add("AutoHide", movable && pane.State is DockPaneState.Docked or DockPaneState.AutoHidden && group is not { IsDocuments: true } && pane.Allows(DockPlaces.AutoHide),
                () => Then(() =>
                {
                    if (pane.State == DockPaneState.AutoHidden)
                    {
                        PinGroup(pane);
                    }
                    else if (group is not null)
                    {
                        AutoHideGroup(group);
                    }
                }), pane.State == DockPaneState.AutoHidden);
        }

        if (group is { IsDocuments: true } && group.Panes.Count > 1)
        {
            menu.Items.Add(new ToolStripSeparator());
            Add("SplitRight", movable, () => Then(() => MoveBeside([pane], null, group, DockEdge.Right, 0)));
            Add("SplitDown", movable, () => Then(() => MoveBeside([pane], null, group, DockEdge.Bottom, 0)));
        }

        if (pane.State == DockPaneState.Floating && group is not null && WindowOf(group) is { } window)
        {
            Add("Maximize", true, window.ToggleMaximized, window.WindowState == FormWindowState.Maximized);
        }

        menu.Items.Add(new ToolStripSeparator());
        Add("Close", pane.CanClose, () => Close(pane));
        if (group is { IsDocuments: true })
        {
            Add("CloseOthers", Panes.Any(p => p != pane && p.CanClose && p.Group is { IsDocuments: true }), () => CloseDocuments(pane));
            Add("CloseAll", Panes.Any(p => p.CanClose && p.Group is { IsDocuments: true }), () => CloseDocuments());
        }
    }

    /// <summary>All tabs of a group, in the order of their titles.</summary>
    internal void ShowTabList(DockGroupView view, Point location)
    {
        ContextMenuStrip menu = NewMenu();
        foreach (DockPane pane in view.Node.Panes.OrderBy(p => p.Text, StringComparer.CurrentCultureIgnoreCase))
        {
            ToolStripMenuItem item = new(pane.Text.Replace("&", "&&", StringComparison.Ordinal), pane.Image) { Checked = pane == view.Node.Selected };
            item.Click += (_, _) => Activate(pane);
            menu.Items.Add(item);
        }

        menu.Show(view, location);
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => ProcessKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    /// <inheritdoc/>
    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Here and not above: a control in the pane has Escape first, to close its list for example.
        if (keyData == Keys.Escape && _flyout.ContainsFocus)
        {
            LeaveFlyout();
            return true;
        }

        return base.ProcessDialogKey(keyData);
    }

    /// <summary>The keys of the workspace, from it and from its floating windows.</summary>
    internal bool ProcessKey(Keys keyData)
    {
        if (keyData == Keys.Escape || keyData == (Keys.Escape | Keys.Control))
        {
            if (Drag is { } drag)
            {
                drag.Cancel();
                return true;
            }

            if (_surface.CancelDrag() || _windows.Exists(w => w.Surface.CancelDrag()))
            {
                return true;
            }
        }

        if (!ShortcutsEnabled)
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Control | Keys.Tab:
                return Navigate(forward: true);
            case Keys.Control | Keys.Shift | Keys.Tab:
                return Navigate(forward: false);
            case Keys.Control | Keys.F4 when ActiveDocument is { CanClose: true } document:
                Close(document);
                return true;
            case Keys.Shift | Keys.Escape when ActivePane is { Kind: DockPaneKind.Tool, CanClose: true } tool:
                Close(tool);
                return true;
            case Keys.Alt | Keys.OemMinus or Keys.Alt | Keys.Subtract when ActivePane is { IsShown: true } pane:
                ShowPaneMenu(pane);
                return true;
            case Keys.Alt | Keys.Shift | Keys.Left:
                return Resize(DockEdge.Left);
            case Keys.Alt | Keys.Shift | Keys.Right:
                return Resize(DockEdge.Right);
            case Keys.Alt | Keys.Shift | Keys.Up:
                return Resize(DockEdge.Top);
            case Keys.Alt | Keys.Shift | Keys.Down:
                return Resize(DockEdge.Bottom);
            default:
                return false;
        }
    }

    private bool Resize(DockEdge direction) => ActivePane?.Group is { View.Surface: { } surface } group && surface.ResizeGroup(group, direction);

    private bool Navigate(bool forward)
    {
        if (_navigator is null)
        {
            if (RecentPanes.Count < 2)
            {
                return false;
            }

            _navigator = new DockNavigator(this);
            Controls.Add(_navigator);
            _navigator.BringToFront();
            _navigator.Focus();
        }

        _navigator?.Step(forward);
        return true;
    }

    internal void CloseNavigator()
    {
        if (_navigator is { } navigator)
        {
            _navigator = null;
            Controls.Remove(navigator);
            navigator.Dispose();
        }
    }
}
