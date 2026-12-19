// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

/// <summary>
///  Provides information that accessibility applications use to adjust an application's user interface.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT keeps the accessibility object model (roles, states, names, navigation). The platform backends
///   publish it to the screen readers of the operating system (UI Automation, NSAccessibility, TalkBack, VoiceOver)
///   through snapshots built by <see cref="Platform.PlatformAccessibilityTree"/>: see docs/ARCHITECTURE.md, Accessibility.
///  </para>
/// </remarks>
[ComVisible(true)]
public partial class AccessibleObject : StandardOleMarshalObject
{
    private string? _name;
    private string? _value;

    public AccessibleObject()
    {
    }

    /// <summary>The bounds of the object, in screen coordinates.</summary>
    public virtual Rectangle Bounds => Rectangle.Empty;

    /// <summary>A string that describes the default action of the object.</summary>
    public virtual string? DefaultAction => null;

    /// <summary>A string that describes the visual appearance of the object.</summary>
    public virtual string? Description => null;

    /// <summary>A description of what the object does or how it is used.</summary>
    public virtual string? Help => null;

    /// <summary>The shortcut key or access key of the object.</summary>
    public virtual string? KeyboardShortcut => null;

    /// <summary>The object name.</summary>
    public virtual string? Name
    {
        get => _name;
        set => _name = value;
    }

    /// <summary>The parent of the object.</summary>
    public virtual AccessibleObject? Parent => null;

    /// <summary>The role of the object.</summary>
    public virtual AccessibleRole Role => AccessibleRole.None;

    /// <summary>The state of the object.</summary>
    public virtual AccessibleStates State => AccessibleStates.None;

    /// <summary>The value of the object.</summary>
    public virtual string? Value
    {
        get => _value;
        set => _value = value;
    }

    /// <summary>Performs the default action associated with this object.</summary>
    public virtual void DoDefaultAction()
    {
    }

    /// <summary>Retrieves the child at <paramref name="index"/>.</summary>
    public virtual AccessibleObject? GetChild(int index) => null;

    /// <summary>The number of children; -1 when the object has no accessible children.</summary>
    public virtual int GetChildCount() => -1;

    /// <summary>The object that has the keyboard focus.</summary>
    public virtual AccessibleObject? GetFocused()
    {
        int count = GetChildCount();
        for (int i = 0; i < count; i++)
        {
            AccessibleObject? child = GetChild(i);
            if (child is not null && (child.State & AccessibleStates.Focused) != 0)
            {
                return child;
            }
        }

        return (State & AccessibleStates.Focused) != 0 ? this : null;
    }

    /// <summary>An identifier for a help topic and the path to the help file.</summary>
    public virtual int GetHelpTopic(out string? fileName)
    {
        fileName = null;
        return -1;
    }

    /// <summary>The currently selected child.</summary>
    public virtual AccessibleObject? GetSelected()
    {
        int count = GetChildCount();
        for (int i = 0; i < count; i++)
        {
            AccessibleObject? child = GetChild(i);
            if (child is not null && (child.State & AccessibleStates.Selected) != 0)
            {
                return child;
            }
        }

        return (State & AccessibleStates.Selected) != 0 ? this : null;
    }

    /// <summary>Retrieves the child object at the specified screen coordinates.</summary>
    public virtual AccessibleObject? HitTest(int x, int y)
    {
        int count = GetChildCount();
        for (int i = 0; i < count; i++)
        {
            AccessibleObject? child = GetChild(i);
            if (child is not null && child.Bounds.Contains(x, y))
            {
                return child;
            }
        }

        return Bounds.Contains(x, y) ? this : null;
    }

    /// <summary>Navigates to another accessible object.</summary>
    public virtual AccessibleObject? Navigate(AccessibleNavigation navdir)
    {
        int count = GetChildCount();
        if (count > 0)
        {
            switch (navdir)
            {
                case AccessibleNavigation.FirstChild:
                    return GetChild(0);
                case AccessibleNavigation.LastChild:
                    return GetChild(count - 1);
            }
        }

        AccessibleObject? parent = Parent;
        if (parent is null || navdir is not (AccessibleNavigation.Next or AccessibleNavigation.Previous
            or AccessibleNavigation.Down or AccessibleNavigation.Up or AccessibleNavigation.Left or AccessibleNavigation.Right))
        {
            return null;
        }

        int siblings = parent.GetChildCount();
        for (int i = 0; i < siblings; i++)
        {
            if (ReferenceEquals(parent.GetChild(i), this) || Equals(parent.GetChild(i), this))
            {
                int next = navdir is AccessibleNavigation.Next or AccessibleNavigation.Down or AccessibleNavigation.Right ? i + 1 : i - 1;
                return next >= 0 && next < siblings ? parent.GetChild(next) : null;
            }
        }

        return null;
    }

    /// <summary>Modifies the selection or moves the keyboard focus of the accessible object.</summary>
    public virtual void Select(AccessibleSelection flags)
    {
    }

    /// <summary>Not supported: there are no native windows to wrap.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected void UseStdAccessibleObjects(IntPtr handle)
    {
    }

    /// <summary>Not supported: there are no native windows to wrap.</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected void UseStdAccessibleObjects(IntPtr handle, int objid)
    {
    }

    /// <summary>Raised when an accessibility event is notified for this object (see <see cref="NotifyClients"/>).</summary>
    internal static event Action<AccessibleObject, AccessibleEvents, int>? Notified;

    internal void NotifyClients(AccessibleEvents accEvent, int childID) => Notified?.Invoke(this, accEvent, childID);

    /// <summary>Raises a live region changed event. Returns <see langword="true"/> when a listener received it.</summary>
    public virtual bool RaiseLiveRegionChanged()
    {
        NotifyClients((AccessibleEvents)0x8019 /* EVENT_OBJECT_LIVEREGIONCHANGED */, 0);
        return Notified is not null;
    }

    /// <summary>Raises an automation notification. Returns <see langword="true"/> when a listener received it.</summary>
    public bool RaiseAutomationNotification(AutomationNotificationKind notificationKind, AutomationNotificationProcessing notificationProcessing, string? notificationText)
    {
        AutomationNotification?.Invoke(this, notificationKind, notificationProcessing, notificationText);
        return AutomationNotification is not null;
    }

    internal static event Action<AccessibleObject, AutomationNotificationKind, AutomationNotificationProcessing, string?>? AutomationNotification;
}
