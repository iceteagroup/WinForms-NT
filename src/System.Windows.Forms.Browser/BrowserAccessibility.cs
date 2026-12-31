// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Browser;

/// <summary>When assistive technologies (screen readers) are served in the page (<see cref="BrowserApplication.Accessibility"/>).</summary>
public enum BrowserAccessibilityMode
{
    /// <summary>
    ///  When the user asks for it: a page cannot know whether a screen reader runs, so the first element of the page is a
    ///  button, "Turn on accessibility", that only assistive technologies find. The browser remembers the choice.
    /// </summary>
    OnRequest,

    /// <summary>From the start.</summary>
    Always,

    /// <summary>Never: assistive technologies find nothing in the page.</summary>
    Never,
}

/// <summary>
///  The accessibility bridge of a <see cref="BrowserWindow"/>: it keeps the tree of the window as ARIA elements over its
///  canvas (winforms-nt.js, "Accessibility"). After each snapshot the elements that changed are sent to the page
///  (<see cref="AriaDocument"/>), then the focus; what an assistive technology does with an element comes back as an event
///  of the page (<see cref="OnEvent"/>).
/// </summary>
internal sealed class BrowserAccessibility(BrowserPlatform platform, BrowserWindow owner) : IPlatformAccessibility
{
    private static (int Window, int Node) s_focus;

    private readonly BrowserWindow _window = owner;

    private readonly AriaDocument _document = new();
    private Dictionary<int, int> _elements = [];
    private PlatformAccessibilityTree? _tree;
    private bool _blocked;

    /// <summary>Whether the page has the elements: the user, or the application, turned accessibility on.</summary>
    internal static bool Enabled { get; private set; }

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree)
    {
        _tree = tree;
        if (Enabled)
        {
            tree.Activate();
        }
    }

    void IPlatformAccessibility.Detach() => _tree = null;

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        if (Enabled && e.Kind is PlatformAccessibilityEventKind.Announcement or PlatformAccessibilityEventKind.Alert
            && (e.Text ?? e.Node.Label) is { Length: > 0 } text)
        {
            BrowserInterop.AccessibilityAnnounce(text, e.Important);
        }
    }

    void IPlatformAccessibility.Refreshed()
    {
        if (!Enabled || _tree?.Root is not { } root || _window.TopLevel is not { } topLevel)
        {
            return;
        }

        bool modal = topLevel.Root is Form { Modal: true };
        _elements = new Dictionary<int, int>(_elements.Count);
        if (_document.Update(PlatformAccessibilityMapping.BuildAria(root, _window.Title, modal, _elements)) is { } changes)
        {
            BrowserInterop.AccessibilityUpdate(_window.Id, changes);
        }

        SendState(platform);
    }

    /// <summary>The focus, and which windows a modal dialog blocks: after a snapshot of any window.</summary>
    private static void SendState(BrowserPlatform platform)
    {
        foreach (BrowserWindow w in platform.ZOrder)
        {
            if (w.Bridge is { _tree.Root: not null } bridge && bridge._blocked != (w.TopLevel?.ModalBlocked ?? false))
            {
                bridge._blocked = !bridge._blocked;
                BrowserInterop.AccessibilityBlocked(w.Id, bridge._blocked);
            }
        }

        (int Window, int Node) focus = FindFocus(platform);
        if (focus.Window != 0 && focus != s_focus)
        {
            s_focus = focus;
            BrowserInterop.AccessibilityFocus(focus.Window, focus.Node);
        }
    }

    private static (int Window, int Node) FindFocus(BrowserPlatform platform)
    {
        if (ToolStripManager.ModalMenuFilter.InMenuMode)
        {
            // An open menu has the keys while the focus stays where it was: the selected item of the topmost menu.
            for (int i = platform.ZOrder.Count - 1; i >= 0; i--)
            {
                BrowserWindow w = platform.ZOrder[i];
                if (w is { Visible: true, Bridge: { _tree: { } tree } bridge }
                    && tree.Nodes.LastOrDefault(n => n.IsFocused && n.Object is ToolStripItem.ToolStripItemAccessibleObject && bridge._elements.ContainsKey(n.Id)) is { } item)
                {
                    return (w.Id, bridge._elements[item.Id]);
                }
            }
        }

        if (platform.Active is not { Bridge: { _tree.Root: not null } active } window)
        {
            return default;
        }

        return (window.Id, active._tree.Focused is { } focused && active._elements.TryGetValue(focused.Id, out int element) ? element : 0);
    }

    /// <summary>An A11Y event of the page: kind (0 turned on or off, 1 activate, 2 focus), then on or the window, the node.</summary>
    internal static void OnEvent(BrowserPlatform platform, int kind, int target, int node)
    {
        if (kind == 0)
        {
            SetEnabled(platform, target != 0);
            return;
        }

        if (platform.ZOrder.FirstOrDefault(w => w.Id == target)?.Bridge is not { _tree: { } tree } bridge || tree.Find(node) is not { } found)
        {
            return;
        }

        // The page has moved its focus already: it is told where the focus is whatever the action does.
        s_focus = default;
        if (kind == 1 && !(bridge._window.TopLevel?.ModalBlocked ?? true) && found.IsEnabled)
        {
            switch (found.Object)
            {
                case ToolStripItem.ToolStripItemAccessibleObject { Owner: ToolStripDropDownItem { HasDropDownItems: true, DropDown.Visible: false } item }:
                    // As its access key opens it: with the first item selected, so that the keys work in the menu.
                    NTDispatcher.Post(() => item.ProcessMnemonic('\0'));
                    return;
                case Control.ControlAccessibleObject { Owner: LinkLabel }:
                    // The keys of the link: the default action of a label raises Click, not LinkClicked.
                    tree.Perform(node, PlatformAccessibleAction.Focus);
                    bridge._window.Sink.OnKeyDown(Keys.Enter, false);
                    bridge._window.Sink.OnKeyUp(Keys.Enter);
                    return;
            }
        }

        PlatformAccessibleAction? action = kind == 1 ? PlatformAccessibilityMapping.ClickAction(found) : PlatformAccessibleAction.Focus;
        if (kind == 1 && action is not null and not PlatformAccessibleAction.Focus && found.IsControl && !found.IsFocused)
        {
            // As a press of the mouse does.
            tree.PerformLater(node, PlatformAccessibleAction.Focus);
        }

        if (action is { } perform)
        {
            tree.PerformLater(node, perform);
        }
    }

    private static void SetEnabled(BrowserPlatform platform, bool enabled)
    {
        if (Enabled == enabled)
        {
            return;
        }

        Enabled = enabled;
        s_focus = default;
        foreach (BrowserWindow w in platform.ZOrder)
        {
            if (w.Bridge is not { _tree: { } tree } bridge)
            {
                continue;
            }

            bridge._document.Clear();
            bridge._blocked = false;
            if (enabled)
            {
                tree.Activate();
            }
            else
            {
                tree.Deactivate();
            }
        }

        // The text field of the page over the focused text box: there while accessibility is on.
        (NTWindowManager.FocusedControl as TextBoxBase)?.NTUpdateTextMirror();
    }
}
