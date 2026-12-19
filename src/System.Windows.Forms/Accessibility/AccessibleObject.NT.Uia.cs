// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;
using Windows.Win32.Foundation;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Accessibility;

namespace System.Windows.Forms;

// The UI Automation event members of the upstream accessible objects (RaiseAutomationEvent,
// RaiseAutomationPropertyChangedEvent, InternalRaiseAutomationNotification), with the identifiers of UIAutomationClient.h.
// Upstream they call UiaRaise*Event on the object's own provider; here every event reaches the platform bridge of the
// object's window (PlatformAccessibilityTree), which compares snapshots and raises the platform events: the call marks
// the tree out of date (and a focus event refreshes the focus), a notification is announced.
public partial class AccessibleObject
{
    /// <summary>Raises a UI Automation event of the object. Returns whether a screen reader's tree is listening.</summary>
    internal virtual bool RaiseAutomationEvent(UIA_EVENT_ID eventId)
    {
        if (NTAccessibility.TreeOf(this) is not { } tree)
        {
            return false;
        }

        tree.MarkDirty(focus: eventId is UIA_EVENT_ID.UIA_AutomationFocusChangedEventId or UIA_EVENT_ID.UIA_SelectionItem_ElementSelectedEventId);
        return true;
    }

    /// <summary>Raises a UI Automation property changed event of the object. Returns whether a screen reader's tree is listening.</summary>
    internal virtual bool RaiseAutomationPropertyChangedEvent(UIA_PROPERTY_ID propertyId, VARIANT oldValue, VARIANT newValue)
    {
        if (NTAccessibility.TreeOf(this) is not { } tree)
        {
            return false;
        }

        tree.MarkDirty(focus: propertyId == UIA_PROPERTY_ID.UIA_HasKeyboardFocusPropertyId);
        return true;
    }

    /// <summary>
    ///  Raises a UI Automation notification (the internal entry point of <see cref="RaiseAutomationNotification(AutomationNotificationKind, AutomationNotificationProcessing, string)"/>,
    ///  which the controls call).
    /// </summary>
    internal virtual bool InternalRaiseAutomationNotification(AutomationNotificationKind notificationKind, AutomationNotificationProcessing notificationProcessing, string notificationText)
        => RaiseAutomationNotification(notificationKind, notificationProcessing, notificationText);
}

public partial class Control
{
    /// <summary>Whether <see cref="AccessibilityObject"/> was created (the controls raise their UI Automation events only then).</summary>
    internal bool IsAccessibilityObjectCreated => Properties.ContainsKey(s_accessibilityProperty);

    /// <summary>Whether the control's accessible object is a UI Automation provider (upstream: the controls with a provider of their own).</summary>
    internal virtual bool SupportsUiaProviders => false;

    /// <summary>
    ///  Releases the UI Automation provider of the control (upstream: UiaDisconnectProvider when the handle is
    ///  destroyed): the accessible object is dropped (a new one is made when it is asked for again). The platform
    ///  bridges release their elements with the window.
    /// </summary>
    internal virtual void ReleaseUiaProvider(HWND handle)
    {
        if (IsAccessibilityObjectCreated)
        {
            Properties.RemoveValue(s_accessibilityProperty);
        }
    }

    /// <summary>The handle of the control, created if needed (upstream's typed handle).</summary>
    internal HWND HWND => (HWND)Handle;

    /// <summary>The handle of the control, or a null handle when it is not created (upstream's InternalHandle).</summary>
    internal HWND InternalHandle => IsHandleCreated ? (HWND)Handle : HWND.Null;

    /// <summary>The name and state of a button changed (Button.OnClick, CheckBox, RadioButton): the UI Automation events of upstream.</summary>
    private protected void NTRaiseNameChangedAutomationEvents()
    {
        if (IsAccessibilityObjectCreated)
        {
            using VARIANT name = (VARIANT)Name;
            AccessibilityObject.RaiseAutomationPropertyChangedEvent(UIA_PROPERTY_ID.UIA_NamePropertyId, name, name);
            AccessibilityObject.RaiseAutomationEvent(UIA_EVENT_ID.UIA_AutomationPropertyChangedEventId);
        }
    }
}
