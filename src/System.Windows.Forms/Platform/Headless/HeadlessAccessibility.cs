// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  The accessibility bridge of a <see cref="HeadlessWindow"/>: a recording fake of a screen reader connection. It
///  keeps the tree of the window and records the events (<see cref="Events"/>); <see cref="Activate"/> plays the part
///  of an assistive technology asking for the window.
/// </summary>
public sealed class HeadlessAccessibility : IPlatformAccessibility
{
    private readonly List<PlatformAccessibilityEvent> _events = [];

    /// <summary>The tree of the window (set by WinForms-NT when the window is created).</summary>
    public PlatformAccessibilityTree? Tree { get; private set; }

    /// <summary>Whether WinForms-NT detached the bridge (the window was destroyed).</summary>
    public bool Detached { get; private set; }

    /// <summary>The events raised since the tree was activated or <see cref="ClearEvents"/> was called.</summary>
    public IReadOnlyList<PlatformAccessibilityEvent> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    /// <summary>Activates the tree, as a screen reader asking for the window would, and returns it.</summary>
    public PlatformAccessibilityTree Activate()
    {
        PlatformAccessibilityTree tree = Tree ?? throw new InvalidOperationException("The window has no accessibility tree.");
        tree.Activate();
        tree.WaitForSnapshot(TimeSpan.FromSeconds(5));
        return tree;
    }

    public void ClearEvents()
    {
        lock (_events)
        {
            _events.Clear();
        }
    }

    /// <summary>
    ///  Whether the bridges activate their tree as soon as the window is created (as the Android and iOS bridges do while
    ///  a screen reader runs).
    /// </summary>
    public static bool ActivateOnAttach { get; set; }

    void IPlatformAccessibility.Attach(PlatformAccessibilityTree tree)
    {
        Tree = tree;
        if (ActivateOnAttach)
        {
            tree.Activate();
        }
    }

    void IPlatformAccessibility.RaiseEvent(PlatformAccessibilityEvent e)
    {
        lock (_events)
        {
            _events.Add(e);
        }
    }

    void IPlatformAccessibility.Detach() => Detached = true;
}
