// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using AAccessibilityAction = Android.Views.Accessibility.AccessibilityNodeInfo.AccessibilityAction;
using AAccessibilityEvent = Android.Views.Accessibility.AccessibilityEvent;
using AAccessibilityManager = Android.Views.Accessibility.AccessibilityManager;
using AAccessibilityNodeInfo = Android.Views.Accessibility.AccessibilityNodeInfo;
using AAccessibilityNodeProvider = Android.Views.Accessibility.AccessibilityNodeProvider;
using AAction = Android.Views.Accessibility.Action;
using ABundle = Android.OS.Bundle;
using AContentChangeTypes = Android.Views.Accessibility.ContentChangeTypes;
using AContext = Android.Content.Context;
using AEventTypes = Android.Views.Accessibility.EventTypes;
using AMotionEvent = Android.Views.MotionEvent;
using AMotionEventActions = Android.Views.MotionEventActions;
using ANodeFocus = Android.Views.Accessibility.NodeFocus;
using ARect = Android.Graphics.Rect;
using ABuild = Android.OS.Build;
using ABuildVersionCodes = Android.OS.BuildVersionCodes;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  The accessibility bridge of an <see cref="AndroidWindow"/>: it keeps the tree of the window and hands its events to
///  the <see cref="WinFormsAccessibilityProvider"/> of the view, which shows the trees of the visible windows to
///  TalkBack (and Switch Access, Select to Speak, UI Automator) as a virtual view hierarchy.
/// </summary>
internal sealed class AndroidAccessibility : IPlatformAccessibility
{
    private readonly AndroidWindow _window;

    internal AndroidAccessibility(AndroidWindow window, AndroidPlatform platform)
    {
        _window = window;
        Platform = platform;
    }

    internal AndroidPlatform Platform { get; }

    internal AndroidWindow Window => _window;

    internal PlatformAccessibilityTree? Tree { get; private set; }

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree)
    {
        Tree = tree;

        // A screen reader is already reading the view: the new window (a dialog, a menu) is read too.
        if (Platform.AccessibilityProvider.Engaged)
        {
            tree.Activate();
        }
    }

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e) => Platform.AccessibilityProvider.OnTreeEvent(this, e);

    void IPlatformAccessibility.Detach()
    {
        Tree?.Deactivate();
        Platform.AccessibilityProvider.OnWindowsChanged();
    }
}

/// <summary>
///  The AccessibilityNodeProvider of the <see cref="WinFormsView"/>: every node of the accessibility trees of the
///  visible windows (from the topmost full-screen window up) is a virtual view whose id is the node id. Runs on the
///  Android main thread; the snapshots it reads are immutable and the actions run on the WinForms UI thread
///  (<see cref="PlatformAccessibilityTree.Perform"/>).
/// </summary>
internal sealed class WinFormsAccessibilityProvider : AAccessibilityNodeProvider
{
    private const int HostId = -1;

    // The action ids of AccessibilityAction (android.R.id) the Action enumeration does not name.
    private const int ActionShowOnScreen = 0x01020036;
    private const int ActionSetProgress = 0x0102003d;
    private const string ArgumentProgressValue = "android.view.accessibility.action.ARGUMENT_PROGRESS_VALUE";
    private const string ArgumentSetText = "ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE";
    private const string ArgumentMovementGranularity = "ACTION_ARGUMENT_MOVEMENT_GRANULARITY_INT";
    private const string ArgumentExtendSelection = "ACTION_ARGUMENT_EXTEND_SELECTION_BOOLEAN";
    private const string ArgumentSelectionStart = "ACTION_ARGUMENT_SELECTION_START_INT";
    private const string ArgumentSelectionEnd = "ACTION_ARGUMENT_SELECTION_END_INT";

    // The movement granularities of AccessibilityNodeInfo (character, word, line, paragraph, page).
    private const int GranularityCharacter = 1;
    private const int GranularityWord = 2;
    private const int GranularityLine = 4;
    private const int GranularityParagraph = 8;
    private const int GranularityPage = 16;

    private readonly AndroidPlatform _platform;
    private readonly int[] _location = new int[2];
    private int _accessibilityFocused = int.MinValue;
    private int _hovered = int.MinValue;
    private volatile bool _engaged;

    internal WinFormsAccessibilityProvider(AndroidPlatform platform) => _platform = platform;

    private WinFormsView View => _platform.View;

    /// <summary>Whether an accessibility service asked for the content of the view (the trees are active).</summary>
    internal bool Engaged => _engaged;

    private bool ServicesEnabled
        => View.Context?.GetSystemService(AContext.AccessibilityService) is AAccessibilityManager { IsEnabled: true };

    /// <summary>The windows a screen reader sees: the topmost full-screen window and the windows above it.</summary>
    private List<AndroidAccessibility> ExposedWindows()
    {
        IReadOnlyList<AndroidWindow> windows = _platform.VisibleWindows;
        int first = 0;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i].IsFullScreen)
            {
                first = i;
                break;
            }
        }

        List<AndroidAccessibility> exposed = [];
        for (int i = first; i < windows.Count; i++)
        {
            if (windows[i].AccessibilityBridge is { Tree: not null } bridge)
            {
                exposed.Add(bridge);
            }
        }

        return exposed;
    }

    /// <summary>Activates the trees of the visible windows (an accessibility service is reading the view).</summary>
    private void Engage(List<AndroidAccessibility> windows)
    {
        _engaged = true;
        foreach (AndroidAccessibility window in windows)
        {
            PlatformAccessibilityTree tree = window.Tree!;
            if (!tree.IsActive || tree.Root is null)
            {
                tree.Activate();

                // The main thread waits a little for the first snapshot (built on the WinForms UI thread).
                tree.WaitForSnapshot(TimeSpan.FromMilliseconds(500));
            }
        }
    }

    private (AndroidAccessibility Window, PlatformAccessibleNode Node)? Find(int id, List<AndroidAccessibility> windows)
    {
        foreach (AndroidAccessibility window in windows)
        {
            if (window.Tree?.Find(id) is { } node)
            {
                return (window, node);
            }
        }

        return null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Nodes
    // ---------------------------------------------------------------------------------------------------------

    public override AAccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId)
    {
        WinFormsView view = View;
        List<AndroidAccessibility> windows = ExposedWindows();
        Engage(windows);
        if (virtualViewId == HostId)
        {
            AAccessibilityNodeInfo host = AAccessibilityNodeInfo.Obtain(view);
            view.OnInitializeAccessibilityNodeInfo(host);
            foreach (AndroidAccessibility window in windows)
            {
                if (window.Tree?.Root is { } root)
                {
                    host.AddChild(view, root.Id);
                }
            }

            return host;
        }

        if (Find(virtualViewId, windows) is not { } found)
        {
            return null;
        }

        return CreateInfo(view, found.Window, found.Node);
    }

    private AAccessibilityNodeInfo CreateInfo(WinFormsView view, AndroidAccessibility window, PlatformAccessibleNode node)
    {
        AAccessibilityNodeInfo info = AAccessibilityNodeInfo.Obtain(view, node.Id);
        info.PackageName = view.Context?.PackageName;
        info.ClassName = PlatformAccessibilityMapping.AndroidClassName(node);
        if (node.Parent is { } parent)
        {
            info.SetParent(view, parent.Id);
        }
        else
        {
            info.SetParent(view);
        }

        // The label of a control (TalkBack reads it with the control), and the control a label names.
        if (node.GetRelated(PlatformAccessibleRelationType.LabelledBy).FirstOrDefault() is { } label)
        {
            info.SetLabeledBy(view, label.Id);
        }

        if (node.GetRelated(PlatformAccessibleRelationType.LabelFor).FirstOrDefault() is { } labelled)
        {
            info.SetLabelFor(view, labelled.Id);
        }

        foreach (PlatformAccessibleNode child in node.Children)
        {
            info.AddChild(view, child.Id);
        }

        // Bounds: window logical units to the pixels of the screen and of the view.
        Rectangle bounds = node.IsOffscreen ? node.Bounds : node.VisibleBounds;
        Rectangle windowBounds = window.Window.Bounds;
        float density = _platform.Density;
        bounds.Offset(windowBounds.Location);
        Rectangle device = PlatformAccessibilityTree.ToDevice(bounds, density);
        info.SetBoundsInParent(new ARect(device.Left, device.Top, device.Right, device.Bottom));
        view.GetLocationOnScreen(_location);
        device.Offset(_location[0], _location[1]);
        info.SetBoundsInScreen(new ARect(device.Left, device.Top, device.Right, device.Bottom));
        info.VisibleToUser = !node.IsOffscreen && device.Width > 0 && device.Height > 0;

        // Text: an editable text box reads its text (its label as the hint); the others their name, and their value.
        bool editable = PlatformAccessibilityMapping.IsEditableText(node);
        string? value = PlatformAccessibilityMapping.SpokenValue(node);
        if (node.Parent is null)
        {
            if (ABuild.VERSION.SdkInt >= ABuildVersionCodes.P && !string.IsNullOrEmpty(node.Name))
            {
                info.PaneTitle = node.Name;
            }
        }
        else if (editable || node.Role is AccessibleRole.Text)
        {
            info.Text = node.IsPassword ? value : node.Value;
            if (node.Text is { IsPassword: false, HasFormatting: true } formatted && formatted.Text == node.Value)
            {
                // A rich text box: its formatting as spans (bold, italic, underline, strikethrough, colors, font, links).
                info.TextFormatted = FormattedText(formatted);
            }

            if (ABuild.VERSION.SdkInt >= ABuildVersionCodes.O)
            {
                info.HintText = node.Name;
            }
            else if (string.IsNullOrEmpty(node.Value))
            {
                info.Text = node.Name;
            }
        }
        else
        {
            info.Text = string.IsNullOrEmpty(node.Name) ? node.Value : node.Name;
            bool checkState = node.Role is AccessibleRole.CheckButton or AccessibleRole.RadioButton;
            if (!checkState && node.Range is null && value is not null && value != info.Text && !node.IsExpanded && !node.IsCollapsed)
            {
                if (ABuild.VERSION.SdkInt >= ABuildVersionCodes.R)
                {
                    info.StateDescription = value;
                }
                else
                {
                    info.ContentDescription = $"{info.Text}, {value}";
                }
            }
        }

        if (!string.IsNullOrEmpty(node.Description) || !string.IsNullOrEmpty(node.Help))
        {
            if (ABuild.VERSION.SdkInt >= ABuildVersionCodes.P)
            {
                info.TooltipText = node.Description ?? node.Help;
            }
        }

        if (node.IsControl && node.AutomationId is { } automationId)
        {
            info.ViewIdResourceName = automationId;
        }

        // States.
        info.Enabled = node.IsEnabled;
        info.Focusable = node.IsFocusable && node.Parent is not null;
        info.Focused = node.IsFocused && window.Tree?.IsWindowActive == true;
        info.AccessibilityFocused = node.Id == _accessibilityFocused;
        info.Selected = node.IsSelected;
        bool checkable = node.IsCheckable && node.Role is not (AccessibleRole.PushButton or AccessibleRole.MenuItem) || node.Role is AccessibleRole.RadioButton;
        info.Checkable = checkable;
        info.Checked = checkable && node.IsChecked;
        info.Editable = editable;
        info.Password = node.IsPassword;
        info.ImportantForAccessibility = PlatformAccessibilityMapping.IsImportant(node);
        if (ABuild.VERSION.SdkInt >= ABuildVersionCodes.P && node.Role is AccessibleRole.ColumnHeader or AccessibleRole.RowHeader)
        {
            info.Heading = true;
        }

        if (node.Text is { } text)
        {
            (int selectionStart, int selectionEnd) = CursorOf(node, text);
            info.SetTextSelection(selectionStart, selectionEnd);
            if (text.Length > 0)
            {
                info.MovementGranularities = (global::Android.Views.Accessibility.MovementGranularity)(GranularityCharacter | GranularityWord
                    | GranularityLine | GranularityParagraph | GranularityPage);
                info.AddAction(AAccessibilityAction.ActionNextAtMovementGranularity);
                info.AddAction(AAccessibilityAction.ActionPreviousAtMovementGranularity);
            }

            if ((node.Actions & PlatformAccessibleActions.SetTextSelection) != 0)
            {
                info.AddAction(AAccessibilityAction.ActionSetSelection);
            }

            if (text.IsMultiline)
            {
                info.MultiLine = true;
            }
        }
        else if (node.TextSelection is { } selection && editable)
        {
            info.SetTextSelection(selection.Start, selection.Start + selection.Length);
        }

        if (node.Range is { } range)
        {
            info.SetRangeInfo(AAccessibilityNodeInfo.RangeInfo.Obtain(
                global::Android.Views.Accessibility.RangeType.Float, (float)range.Minimum, (float)range.Maximum, (float)range.Current));
        }

        if (node.IsTable)
        {
            // All the rows of a large grid (the nodes are those around the view; scrolling brings the others).
            int selectionMode = (node.TableSelectionModes & PlatformTableSelectionModes.Multiple) != 0 ? 2 /* SELECTION_MODE_MULTIPLE */
                : node.TableSelectionModes != PlatformTableSelectionModes.None ? 1 /* SELECTION_MODE_SINGLE */ : 0;
            info.SetCollectionInfo(AAccessibilityNodeInfo.CollectionInfo.Obtain(node.TableSize.Rows, node.TableSize.Columns, false, (global::Android.Views.Accessibility.SelectionMode)selectionMode));
        }
        else if (node.Role is AccessibleRole.List or AccessibleRole.Outline or AccessibleRole.Table or AccessibleRole.PageTabList)
        {
            int items = 0;
            foreach (PlatformAccessibleNode child in node.Children)
            {
                if (child.ItemPosition.Index >= 0 || child.Role is AccessibleRole.ListItem or AccessibleRole.OutlineItem or AccessibleRole.PageTab)
                {
                    items++;
                }
            }

            bool horizontal = node.Role is AccessibleRole.PageTabList;
            info.SetCollectionInfo(AAccessibilityNodeInfo.CollectionInfo.Obtain(horizontal ? 1 : items, horizontal ? items : 1, node.Role is AccessibleRole.Outline));
        }

        if (node.IsColumnHeader || node.IsRowHeader)
        {
            // A header: its column (or row) in the table, as a heading item.
            (int row, int column) = node.IsColumnHeader ? (0, node.CellPosition.Column) : (node.CellPosition.Row, 0);
            info.SetCollectionItemInfo(AAccessibilityNodeInfo.CollectionItemInfo.Obtain(row, 1, column, 1, true, node.IsSelected));
        }
        else if (node.ItemPosition.Index >= 0 || node.IsCell)
        {
            (int row, int column) = node.IsCell ? node.CellPosition : (node.ItemPosition.Index, 0);
            if (node.Parent?.Role is AccessibleRole.PageTabList)
            {
                (row, column) = (0, row);
            }

            (int rowSpan, int columnSpan) = node.IsCell ? node.CellSpan : (1, 1);
            info.SetCollectionItemInfo(AAccessibilityNodeInfo.CollectionItemInfo.Obtain(row, rowSpan, column, columnSpan, false, node.IsSelected));
        }

        // Actions.
        PlatformAccessibleActions actions = node.Actions;
        info.AddAction(node.Id == _accessibilityFocused ? AAccessibilityAction.ActionClearAccessibilityFocus : AAccessibilityAction.ActionAccessibilityFocus);
        if (PlatformAccessibilityMapping.ClickAction(node) is { } click && click != PlatformAccessibleAction.Focus)
        {
            info.Clickable = true;
            info.AddAction(AAccessibilityAction.ActionClick);
        }

        if ((actions & PlatformAccessibleActions.Focus) != 0 && node.Parent is not null)
        {
            info.AddAction(info.Focused ? AAccessibilityAction.ActionClearFocus : AAccessibilityAction.ActionFocus);
        }

        if ((actions & PlatformAccessibleActions.Select) != 0 && !node.IsSelected)
        {
            info.AddAction(AAccessibilityAction.ActionSelect);
        }

        if ((actions & PlatformAccessibleActions.RemoveFromSelection) != 0 && node.IsSelected)
        {
            info.AddAction(AAccessibilityAction.ActionClearSelection);
        }

        if ((actions & PlatformAccessibleActions.ScrollForward) != 0)
        {
            info.Scrollable = true;
            info.AddAction(AAccessibilityAction.ActionScrollForward);
        }

        if ((actions & PlatformAccessibleActions.ScrollBackward) != 0)
        {
            info.Scrollable = true;
            info.AddAction(AAccessibilityAction.ActionScrollBackward);
        }

        if (node.Scroll is { } scroll && (scroll.VerticallyScrollable || scroll.HorizontallyScrollable))
        {
            info.Scrollable = true;
        }

        if ((actions & PlatformAccessibleActions.SetValue) != 0)
        {
            info.AddAction(AAccessibilityAction.ActionSetText);
        }

        if ((actions & PlatformAccessibleActions.Expand) != 0 && !node.IsExpanded)
        {
            info.AddAction(AAccessibilityAction.ActionExpand);
        }

        if ((actions & PlatformAccessibleActions.Collapse) != 0 && node.IsExpanded)
        {
            info.AddAction(AAccessibilityAction.ActionCollapse);
        }

        if ((actions & PlatformAccessibleActions.SetRangeValue) != 0 && AAccessibilityAction.ActionSetProgress is { } setProgress)
        {
            info.AddAction(setProgress);
        }

        if ((actions & PlatformAccessibleActions.ScrollIntoView) != 0 && AAccessibilityAction.ActionShowOnScreen is { } showOnScreen)
        {
            info.AddAction(showOnScreen);
        }

        return info;
    }

    public override AAccessibilityNodeInfo? FindFocus(ANodeFocus focus)
    {
        List<AndroidAccessibility> windows = ExposedWindows();
        if (focus == ANodeFocus.Accessibility)
        {
            return Find(_accessibilityFocused, windows) is { } found ? CreateInfo(View, found.Window, found.Node) : null;
        }

        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (windows[i].Tree is { IsWindowActive: true, Focused: { } focused })
            {
                return CreateInfo(View, windows[i], focused);
            }
        }

        return null;
    }

    public override IList<AAccessibilityNodeInfo>? FindAccessibilityNodeInfosByText(string? text, int virtualViewId)
    {
        List<AAccessibilityNodeInfo> result = [];
        if (string.IsNullOrEmpty(text))
        {
            return result;
        }

        foreach (AndroidAccessibility window in ExposedWindows())
        {
            foreach (PlatformAccessibleNode node in window.Tree!.Nodes)
            {
                if ((node.Name?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true
                    || node.Value?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true) && !node.IsPassword)
                {
                    result.Add(CreateInfo(View, window, node));
                }
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Actions
    // ---------------------------------------------------------------------------------------------------------

    public override bool PerformAction(int virtualViewId, AAction action, ABundle? arguments)
    {
        WinFormsView view = View;
        if (virtualViewId == HostId)
        {
            return view.PerformAccessibilityAction(action, arguments);
        }

        List<AndroidAccessibility> windows = ExposedWindows();
        if (Find(virtualViewId, windows) is not { } found)
        {
            return false;
        }

        PlatformAccessibilityTree tree = found.Window.Tree!;
        PlatformAccessibleNode node = found.Node;
        switch ((int)action)
        {
            case (int)AAction.AccessibilityFocus:
                if (_accessibilityFocused == node.Id)
                {
                    return false;
                }

                if (_accessibilityFocused != int.MinValue)
                {
                    Send(_accessibilityFocused, AEventTypes.ViewAccessibilityFocusCleared);
                }

                _accessibilityFocused = node.Id;
                if (node.IsOffscreen)
                {
                    tree.Perform(node.Id, PlatformAccessibleAction.ScrollIntoView);
                }

                view.Invalidate();
                Send(node.Id, AEventTypes.ViewAccessibilityFocused);
                return true;
            case (int)AAction.ClearAccessibilityFocus:
                if (_accessibilityFocused != node.Id)
                {
                    return false;
                }

                _accessibilityFocused = int.MinValue;
                Send(node.Id, AEventTypes.ViewAccessibilityFocusCleared);
                return true;
            case (int)AAction.Click:
                if (PlatformAccessibilityMapping.ClickAction(node) is not { } click || !tree.Perform(node.Id, click))
                {
                    return false;
                }

                Send(node.Id, AEventTypes.ViewClicked);
                return true;
            case (int)AAction.Focus:
                return tree.Perform(node.Id, PlatformAccessibleAction.Focus);
            case (int)AAction.ClearFocus:
                return false;
            case (int)AAction.Select:
                return tree.Perform(node.Id, PlatformAccessibleAction.Select);
            case (int)AAction.ClearSelection:
                return tree.Perform(node.Id, PlatformAccessibleAction.RemoveFromSelection);
            case (int)AAction.ScrollForward:
                return tree.Perform(node.Id, PlatformAccessibleAction.ScrollForward);
            case (int)AAction.ScrollBackward:
                return tree.Perform(node.Id, PlatformAccessibleAction.ScrollBackward);
            case (int)AAction.Expand:
                return tree.Perform(node.Id, PlatformAccessibleAction.Expand);
            case (int)AAction.Collapse:
                return tree.Perform(node.Id, PlatformAccessibleAction.Collapse);
            case (int)AAction.SetText:
                return tree.Perform(node.Id, PlatformAccessibleAction.SetValue, arguments?.GetCharSequence(ArgumentSetText) ?? string.Empty);
            case ActionSetProgress:
                return arguments is not null && arguments.ContainsKey(ArgumentProgressValue)
                    && tree.Perform(node.Id, PlatformAccessibleAction.SetRangeValue, value: arguments.GetFloat(ArgumentProgressValue));
            case ActionShowOnScreen:
                return tree.Perform(node.Id, PlatformAccessibleAction.ScrollIntoView);
            case (int)AAction.NextAtMovementGranularity:
            case (int)AAction.PreviousAtMovementGranularity:
                return Traverse(tree, node, (int)action, arguments);
            case (int)AAction.SetSelection:
                if (node.Text is not { } selectionText)
                {
                    return false;
                }

                int start = arguments?.GetInt(ArgumentSelectionStart, -1) ?? -1;
                int end = arguments?.GetInt(ArgumentSelectionEnd, -1) ?? -1;
                if (start < 0 || end < 0)
                {
                    // No arguments: the caret at the end, as TextView does.
                    start = end = selectionText.Length;
                }

                start = Math.Clamp(start, 0, selectionText.Length);
                end = Math.Clamp(end, 0, selectionText.Length);
                SetCursor(node, start, end);
                return tree.SetTextSelection(node.Id, Math.Min(start, end), Math.Abs(end - start));
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Touch exploration
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  A hover event of touch exploration (TalkBack): the element under the finger gets hover enter/exit events, which
    ///  TalkBack turns into accessibility focus. Returns whether the event was handled. Main thread.
    /// </summary>
    internal bool OnHover(AMotionEvent e)
    {
        if (View.Context?.GetSystemService(AContext.AccessibilityService) is not AAccessibilityManager { IsEnabled: true, IsTouchExplorationEnabled: true })
        {
            return false;
        }

        switch (e.ActionMasked)
        {
            case AMotionEventActions.HoverEnter:
            case AMotionEventActions.HoverMove:
                int id = NodeAt(e.GetX(), e.GetY())?.Id ?? int.MinValue;
                SetHovered(id);
                return id != int.MinValue;
            case AMotionEventActions.HoverExit:
                SetHovered(int.MinValue);
                return true;
            default:
                return false;
        }
    }

    private void SetHovered(int id)
    {
        if (id == _hovered)
        {
            return;
        }

        int previous = _hovered;
        _hovered = id;
        if (id != int.MinValue)
        {
            Send(id, AEventTypes.ViewHoverEnter);
        }

        if (previous != int.MinValue)
        {
            Send(previous, AEventTypes.ViewHoverExit);
        }
    }

    /// <summary>The element a screen reader reads at a point of the view (pixels), or <see langword="null"/>.</summary>
    private PlatformAccessibleNode? NodeAt(float x, float y)
    {
        List<AndroidAccessibility> windows = ExposedWindows();
        Engage(windows);
        float density = _platform.Density;
        Point logical = new((int)Math.Floor(x / density), (int)Math.Floor(y / density));
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            Rectangle bounds = windows[i].Window.Bounds;
            if (!bounds.Contains(logical) || windows[i].Tree is not { } tree)
            {
                continue;
            }

            PlatformAccessibleNode? node = tree.HitTest(new Point(logical.X - bounds.X, logical.Y - bounds.Y));
            while (node is not null && !PlatformAccessibilityMapping.IsImportant(node))
            {
                node = node.Parent;
            }

            return node;
        }

        return null;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>A window was shown, hidden or closed: the screen reader reads the content again. Any thread.</summary>
    internal void OnWindowsChanged()
    {
        if (!_engaged)
        {
            return;
        }

        _platform.RunOnMainThread(() =>
        {
            List<AndroidAccessibility> windows = ExposedWindows();
            foreach (AndroidAccessibility window in windows)
            {
                window.Tree!.Activate();
            }

            Send(HostId, AEventTypes.WindowContentChanged, AContentChangeTypes.Subtree);
        });
    }

    /// <summary>An event of a tree (UI thread): sent to the accessibility services on the main thread.</summary>
    internal void OnTreeEvent(AndroidAccessibility window, PlatformAccessibilityEvent e)
    {
        PlatformAccessibleNode node = e.Node;
        _platform.RunOnMainThread(() =>
        {
            if (!ServicesEnabled)
            {
                return;
            }

            switch (e.Kind)
            {
                case PlatformAccessibilityEventKind.FocusChanged:
                    Send(node.Id, AEventTypes.ViewFocused);
                    break;
                case PlatformAccessibilityEventKind.NameChanged:
                case PlatformAccessibilityEventKind.ValueChanged:
                    Send(node.Id, AEventTypes.WindowContentChanged, node.Range is null ? AContentChangeTypes.Text : AContentChangeTypes.Undefined);
                    if (e.Kind == PlatformAccessibilityEventKind.ValueChanged && node.Text is { } changed)
                    {
                        SendTextChanged(node, changed, e.OldValue);
                    }

                    break;
                case PlatformAccessibilityEventKind.TextSelectionChanged:
                    if (node.Text is { } selected)
                    {
                        SendTextEvent(node, selected, AEventTypes.ViewTextSelectionChanged, selected.SelectionStart, selected.SelectionEnd);
                    }

                    break;
                // (Bounds changes are not reported: the services read the bounds again after the scroll and content
                // change events, and a scrolled container would send one event per element.)
                case PlatformAccessibilityEventKind.StateChanged:
                    Send(node.Id, AEventTypes.WindowContentChanged, AContentChangeTypes.Undefined);
                    break;
                case PlatformAccessibilityEventKind.SelectionChanged:
                    Send(node.Id, AEventTypes.ViewSelected);
                    break;
                case PlatformAccessibilityEventKind.StructureChanged:
                    if (_accessibilityFocused != int.MinValue && window.Tree?.Find(_accessibilityFocused) is null && Find(_accessibilityFocused, ExposedWindows()) is null)
                    {
                        _accessibilityFocused = int.MinValue;
                    }

                    Send(node.Id, AEventTypes.WindowContentChanged, AContentChangeTypes.Subtree);
                    break;
                case PlatformAccessibilityEventKind.Scrolled:
                    Send(node.Id, AEventTypes.ViewScrolled);
                    break;
                case PlatformAccessibilityEventKind.Alert:
                case PlatformAccessibilityEventKind.Announcement:
                    if ((e.Text ?? node.Label) is { Length: > 0 } text)
                    {
                        View.AnnounceForAccessibility(text);
                    }

                    break;
            }
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Text traversal (TalkBack's reading by character, word, line, paragraph)
    // ---------------------------------------------------------------------------------------------------------

    // The cursor a traversal left in a text element: the selection is set on the UI thread after the action returns,
    // so the next traversal (TalkBack sends them as fast as it reads) starts from here until the snapshot shows it.
    private (int Id, int Start, int End, long Time) _cursor = (int.MinValue, 0, 0, 0);

    private (int Start, int End) CursorOf(PlatformAccessibleNode node, PlatformAccessibleText text)
    {
        if (_cursor.Id == node.Id && Environment.TickCount64 - _cursor.Time < 2000)
        {
            return (Math.Clamp(_cursor.Start, 0, text.Length), Math.Clamp(_cursor.End, 0, text.Length));
        }

        return (text.SelectionStart, text.SelectionEnd);
    }

    private void SetCursor(PlatformAccessibleNode node, int start, int end) => _cursor = (node.Id, start, end, Environment.TickCount64);

    /// <summary>
    ///  The text of a rich text box with its formatting runs as parcelable spans (StyleSpan, UnderlineSpan,
    ///  StrikethroughSpan, ForegroundColorSpan, BackgroundColorSpan, TypefaceSpan, RelativeSizeSpan, URLSpan): they
    ///  travel with the node to the accessibility service (TalkBack lists the links; the spans give the formatting).
    /// </summary>
    private static Java.Lang.ICharSequence FormattedText(PlatformAccessibleText text)
    {
        global::Android.Text.SpannableString spannable = new(text.Text);
        PlatformTextAttributes defaults = text.DefaultAttributes;
        const global::Android.Text.SpanTypes flags = global::Android.Text.SpanTypes.ExclusiveExclusive;
        foreach (PlatformTextRun run in text.Runs)
        {
            PlatformTextAttributes a = run.Attributes;
            int start = run.Start;
            int end = run.End;
            global::Android.Graphics.TypefaceStyle style = (a.IsBold ? global::Android.Graphics.TypefaceStyle.Bold : 0) | (a.IsItalic ? global::Android.Graphics.TypefaceStyle.Italic : 0);
            if (style != global::Android.Graphics.TypefaceStyle.Normal)
            {
                spannable.SetSpan(new global::Android.Text.Style.StyleSpan(style), start, end, flags);
            }

            if (a.IsUnderline && a.Link is null)
            {
                spannable.SetSpan(new global::Android.Text.Style.UnderlineSpan(), start, end, flags);
            }

            if (a.IsStrikethrough)
            {
                spannable.SetSpan(new global::Android.Text.Style.StrikethroughSpan(), start, end, flags);
            }

            if (a.ForeColor != defaults.ForeColor)
            {
                spannable.SetSpan(new global::Android.Text.Style.ForegroundColorSpan(new global::Android.Graphics.Color(a.ForeColor.ToArgb())), start, end, flags);
            }

            if (a.BackColor != defaults.BackColor)
            {
                spannable.SetSpan(new global::Android.Text.Style.BackgroundColorSpan(new global::Android.Graphics.Color(a.BackColor.ToArgb())), start, end, flags);
            }

            if (a.FontName != defaults.FontName && a.FontName.Length > 0)
            {
                spannable.SetSpan(new global::Android.Text.Style.TypefaceSpan(a.FontName), start, end, flags);
            }

            if (a.FontSize != defaults.FontSize && defaults.FontSize > 0)
            {
                spannable.SetSpan(new global::Android.Text.Style.RelativeSizeSpan(a.FontSize / defaults.FontSize), start, end, flags);
            }

            if (a.Link is { Length: > 0 } link)
            {
                spannable.SetSpan(new global::Android.Text.Style.URLSpan(link), start, end, flags);
            }
        }

        return spannable;
    }

    private static PlatformTextUnit UnitOf(int granularity) => granularity switch
    {
        GranularityCharacter => PlatformTextUnit.Character,
        GranularityWord => PlatformTextUnit.Word,
        GranularityLine => PlatformTextUnit.Line,
        GranularityParagraph => PlatformTextUnit.Paragraph,
        _ => PlatformTextUnit.Document,
    };

    /// <summary>
    ///  ACTION_NEXT/PREVIOUS_AT_MOVEMENT_GRANULARITY: the segment after (before) the cursor is read; the cursor moves to
    ///  its end (start), extending the selection when asked, and TYPE_VIEW_TEXT_TRAVERSED_AT_MOVEMENT_GRANULARITY tells
    ///  the screen reader what to speak.
    /// </summary>
    private bool Traverse(PlatformAccessibilityTree tree, PlatformAccessibleNode node, int action, ABundle? arguments)
    {
        if (node.Text is not { Length: > 0 } text || arguments is null)
        {
            return false;
        }

        int granularity = arguments.GetInt(ArgumentMovementGranularity, 0);
        bool extend = arguments.GetBoolean(ArgumentExtendSelection, false);
        bool forward = action == (int)AAction.NextAtMovementGranularity;
        (int start, int end) = CursorOf(node, text);
        PlatformTextUnit unit = UnitOf(granularity);
        (int Start, int End)? segment = forward ? text.NextSegment(end, unit) : text.PreviousSegment(start, unit);
        if (segment is not { } s)
        {
            return false;
        }

        int caret = forward ? s.End : s.Start;
        int anchor = extend ? (forward ? start : end) : caret;
        SetCursor(node, Math.Min(anchor, caret), Math.Max(anchor, caret));
        if ((node.Actions & PlatformAccessibleActions.SetTextSelection) != 0)
        {
            tree.SetTextSelection(node.Id, Math.Min(anchor, caret), Math.Abs(caret - anchor));
        }

        SendTextEvent(node, text, AEventTypes.ViewTextTraversedAtMovementGranularity, s.Start, s.End, action, granularity);
        return true;
    }

    private AAccessibilityEvent? TextEvent(PlatformAccessibleNode node, PlatformAccessibleText text, AEventTypes type)
    {
        WinFormsView view = View;
        if (view.Parent is null || !ServicesEnabled)
        {
            return null;
        }

        AAccessibilityEvent e = AAccessibilityEvent.Obtain(type)!;
        e.PackageName = view.Context?.PackageName;
        e.SetSource(view, node.Id);
        e.ClassName = PlatformAccessibilityMapping.AndroidClassName(node);
        e.Password = text.IsPassword;
        e.Text.Add(new Java.Lang.String(text.Text));
        e.ItemCount = text.Length;
        return e;
    }

    private void SendTextEvent(PlatformAccessibleNode node, PlatformAccessibleText text, AEventTypes type, int from, int to, int action = 0, int granularity = 0)
    {
        if (TextEvent(node, text, type) is not { } e)
        {
            return;
        }

        e.FromIndex = from;
        e.ToIndex = to;
        if (type == AEventTypes.ViewTextTraversedAtMovementGranularity)
        {
            e.Action = (global::Android.AccessibilityServices.GlobalAction)action;
            e.MovementGranularity = (global::Android.Views.Accessibility.MovementGranularity)granularity;
        }

        View.Parent!.RequestSendAccessibilityEvent(View, e);
    }

    /// <summary>TYPE_VIEW_TEXT_CHANGED: where the text changed, how many characters were removed and added, and the text before.</summary>
    private void SendTextChanged(PlatformAccessibleNode node, PlatformAccessibleText text, string? before)
    {
        if (before is null || before == text.Text || TextEvent(node, text, AEventTypes.ViewTextChanged) is not { } e)
        {
            return;
        }

        string after = text.Text;
        int prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[^(suffix + 1)] == after[^(suffix + 1)])
        {
            suffix++;
        }

        e.FromIndex = prefix;
        e.RemovedCount = before.Length - prefix - suffix;
        e.AddedCount = after.Length - prefix - suffix;
        e.BeforeText = text.IsPassword ? new string('•', before.Length) : before;
        View.Parent!.RequestSendAccessibilityEvent(View, e);
    }

    private void Send(int id, AEventTypes type, AContentChangeTypes changes = AContentChangeTypes.Undefined)
    {
        WinFormsView view = View;
        if (view.Parent is not { } parent || !ServicesEnabled)
        {
            return;
        }

        AAccessibilityEvent e = AAccessibilityEvent.Obtain(type)!;
        e.PackageName = view.Context?.PackageName;
        if (id == HostId)
        {
            e.SetSource(view);
            e.ClassName = view.Class.Name;
        }
        else
        {
            e.SetSource(view, id);
            if (Find(id, ExposedWindows()) is { } found)
            {
                e.ClassName = PlatformAccessibilityMapping.AndroidClassName(found.Node);
                string text = found.Node.Label;
                if (!string.IsNullOrEmpty(text) && !found.Node.IsPassword)
                {
                    e.Text.Add(new Java.Lang.String(text));
                }

                if (found.Node.IsPassword)
                {
                    e.Password = true;
                }

                if (found.Node.Range is { } range && type == AEventTypes.WindowContentChanged)
                {
                    e.ItemCount = (int)Math.Round(range.Maximum - range.Minimum);
                    e.CurrentItemIndex = (int)Math.Round(range.Current - range.Minimum);
                }
            }
        }

        if (type == AEventTypes.WindowContentChanged)
        {
            e.ContentChangeTypes = changes;
        }

        parent.RequestSendAccessibilityEvent(view, e);
    }
}
