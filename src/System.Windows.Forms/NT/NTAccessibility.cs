// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Connects the windows to their platform accessibility bridge (<see cref="IPlatformWindow.Accessibility"/>): creates
///  the <see cref="PlatformAccessibilityTree"/> of each window, marks it out of date when the window paints, the focus
///  moves or a control notifies its clients (<see cref="Control.AccessibilityNotifyClients(AccessibleEvents, int)"/>),
///  and holds the default accessibility answers of the controls whose native window gave them in Windows Forms
///  (role, value, states of a text box, a combo box, a slider...).
/// </summary>
internal static class NTAccessibility
{
    private static bool s_subscribed;

    internal static void OnWindowCreated(NTTopLevelWindow window)
    {
        if (window.Window.Accessibility is { } bridge)
        {
            PlatformAccessibilityTree tree = new(window, bridge);
            window.Accessibility = tree;
            bridge.Attach(tree);
        }
    }

    internal static void OnWindowDisposed(NTTopLevelWindow window)
    {
        if (window.Accessibility is { } tree)
        {
            tree.Deactivate();
            tree.Bridge.Detach();
        }
    }

    internal static void OnTreeActivated()
    {
        if (s_subscribed)
        {
            return;
        }

        s_subscribed = true;
        AccessibleObject.Notified += OnNotified;
        AccessibleObject.AutomationNotification += OnAutomationNotification;
    }

    /// <summary>The window painted: what it shows may have changed.</summary>
    internal static void OnPainted(NTTopLevelWindow window) => window.Accessibility?.MarkDirty();

    internal static void OnFocusChanged(Control? previous, Control? current)
    {
        previous?.NTTopLevel?.Accessibility?.MarkDirty(focus: true);
        current?.NTTopLevel?.Accessibility?.MarkDirty(focus: true);
    }

    internal static void OnActivationChanged(NTTopLevelWindow window) => window.Accessibility?.MarkDirty(focus: true);

    /// <summary>The tree of the window that shows <paramref name="obj"/>, when it is active.</summary>
    internal static PlatformAccessibilityTree? TreeOf(AccessibleObject obj)
    {
        AccessibleObject? o = obj;
        for (int depth = 0; depth < 64 && o is not null; depth++)
        {
            if (o is Control.ControlAccessibleObject { Owner: { } owner })
            {
                return owner.NTTopLevel?.Accessibility is { IsActive: true } tree ? tree : null;
            }

            try
            {
                o = o.Parent;
            }
            catch (Exception)
            {
                return null;
            }
        }

        return null;
    }

    private static void OnNotified(AccessibleObject obj, AccessibleEvents accEvent, int childID)
    {
        if (TreeOf(obj) is not { } tree)
        {
            return;
        }

        AccessibleObject source = obj;
        if (childID > 0)
        {
            // MSAA child ids are 1-based indexes of the children (CHILDID_SELF is 0).
            try
            {
                source = obj.GetChild(childID - 1) ?? obj;
            }
            catch (Exception)
            {
                source = obj;
            }
        }

        switch (accEvent)
        {
            case AccessibleEvents.SystemAlert:
                tree.Enqueue(source, PlatformAccessibilityEventKind.Alert, null, important: true);
                break;
            case (AccessibleEvents)0x8019: // EVENT_OBJECT_LIVEREGIONCHANGED
                tree.Enqueue(source, PlatformAccessibilityEventKind.Announcement, null, important: false);
                break;
            case AccessibleEvents.Focus:
            case AccessibleEvents.Selection:
                tree.MarkDirty(focus: true);
                break;
            default:
                tree.MarkDirty();
                break;
        }
    }

    private static void OnAutomationNotification(AccessibleObject obj, AutomationNotificationKind kind, AutomationNotificationProcessing processing, string? text)
    {
        if (TreeOf(obj) is { } tree && !string.IsNullOrEmpty(text))
        {
            tree.Enqueue(obj, PlatformAccessibilityEventKind.Announcement, text,
                important: processing is AutomationNotificationProcessing.ImportantAll or AutomationNotificationProcessing.ImportantMostRecent);
        }
    }

    /// <summary>Called at the end of each pass of the UI loop (after painting).</summary>
    internal static void OnIdle()
    {
        IReadOnlyList<NTTopLevelWindow> windows = NTWindowManager.Windows;
        for (int i = 0; i < windows.Count; i++)
        {
            windows[i].Accessibility?.OnIdle();
        }
    }

    internal static bool Perform(AccessibleObject obj, PlatformAccessibleAction action, string? text, double value)
        => obj.NTPerform(action, text, value);

    // ------------------------------------------------------------------------------------------------------------
    // The answers of the native controls (OLEACC's proxies of the Windows controls)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The role of a control whose <see cref="Control.AccessibleRole"/> is <see cref="AccessibleRole.Default"/>.</summary>
    internal static AccessibleRole DefaultRole(Control control) => control switch
    {
        LinkLabel => AccessibleRole.Link,
        Label => AccessibleRole.StaticText,
        TextBoxBase => AccessibleRole.Text,
        ComboBox => AccessibleRole.ComboBox,
        ListBox or ListView => AccessibleRole.List,
        TreeView => AccessibleRole.Outline,
        TrackBar => AccessibleRole.Slider,
        ProgressBar => AccessibleRole.ProgressBar,
        ScrollBar => AccessibleRole.ScrollBar,
        GroupBox => AccessibleRole.Grouping,
        PictureBox => AccessibleRole.Graphic,
        UpDownBase => AccessibleRole.SpinButton,
        Splitter => AccessibleRole.Separator,
        _ => AccessibleRole.Client,
    };

    /// <summary>The value of a control (the text of an edit, the position of a slider), or <see langword="null"/>.</summary>
    internal static string? DefaultValue(Control control) => control switch
    {
        TextBoxBase textBox => textBox.NTPasswordProtect ? null : textBox.Text,
        ComboBox comboBox => comboBox.Text,
        UpDownBase upDown => upDown.Text,
        TrackBar trackBar => trackBar.Value.ToString(Globalization.CultureInfo.CurrentCulture),
        ScrollBar scrollBar => scrollBar.Value.ToString(Globalization.CultureInfo.CurrentCulture),
        _ => null,
    };

    /// <summary>Sets the value of a control. Returns <see langword="false"/> when the control has no editable value.</summary>
    internal static bool TrySetValue(Control control, string? value)
    {
        switch (control)
        {
            case TextBoxBase { ReadOnly: false } textBox:
                textBox.Text = value;
                return true;
            case ComboBox comboBox when comboBox.DropDownStyle != ComboBoxStyle.DropDownList:
                comboBox.Text = value;
                return true;
            case ComboBox comboBox:
                int index = comboBox.FindStringExact(value);
                if (index >= 0)
                {
                    comboBox.SelectedIndex = index;
                }

                return index >= 0;
            case UpDownBase { ReadOnly: false } upDown:
                upDown.Text = value;
                upDown.NTValidateEditText();

                return true;
            case TrackBar or ScrollBar when double.TryParse(value, Globalization.NumberStyles.Float, Globalization.CultureInfo.CurrentCulture, out double number):
                return TrySetRangeValue(control, number);
            default:
                return false;
        }
    }

    internal static bool CanSetValue(Control control) => control switch
    {
        TextBoxBase textBox => !textBox.ReadOnly,
        ComboBox => true,
        UpDownBase upDown => !upDown.ReadOnly,
        TrackBar or ScrollBar => true,
        _ => false,
    };

    /// <summary>The states a native control added to those of the window (read-only, password, expanded...).</summary>
    internal static AccessibleStates ExtraStates(Control control)
    {
        switch (control)
        {
            case TextBoxBase textBox:
                AccessibleStates states = AccessibleStates.None;
                if (textBox.ReadOnly)
                {
                    states |= AccessibleStates.ReadOnly;
                }

                if (textBox.NTPasswordProtect)
                {
                    states |= AccessibleStates.Protected;
                }

                return states;
            case ComboBox comboBox when comboBox.DropDownStyle != ComboBoxStyle.Simple:
                return AccessibleStates.HasPopup | (comboBox.DroppedDown ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
            case LinkLabel:
                return AccessibleStates.Linked;
            case ProgressBar:
                return AccessibleStates.ReadOnly;
            case UpDownBase { ReadOnly: true }:
                return AccessibleStates.ReadOnly;
            default:
                return AccessibleStates.None;
        }
    }

    /// <summary>The default action of a native control (BM_CLICK of a push button...).</summary>
    internal static string? DefaultAction(Control control) => control switch
    {
        CheckBox or RadioButton => null,
        ButtonBase => SR.AccessibleActionPress,
        LinkLabel => SR.AccessibleActionClick,
        _ => null,
    };

    internal static PlatformAccessibleRange? Range(Control control) => control switch
    {
        TrackBar t => new PlatformAccessibleRange(t.Minimum, t.Maximum, t.Value, t.SmallChange, t.LargeChange),
        ProgressBar p => new PlatformAccessibleRange(p.Minimum, p.Maximum, p.Value, p.Step, p.Step),
        NumericUpDown n => new PlatformAccessibleRange((double)n.Minimum, (double)n.Maximum, (double)n.Value, (double)n.Increment, (double)n.Increment),
        ScrollBar s => new PlatformAccessibleRange(s.Minimum, Math.Max(s.Minimum, s.Maximum - s.LargeChange + 1), s.Value, s.SmallChange, s.LargeChange),
        _ => null,
    };

    internal static bool TrySetRangeValue(Control control, double value)
    {
        switch (control)
        {
            case TrackBar t:
                t.Value = (int)Math.Clamp(Math.Round(value), t.Minimum, t.Maximum);
                return true;
            case NumericUpDown { ReadOnly: false } n:
                n.Value = Math.Clamp((decimal)value, n.Minimum, n.Maximum);
                return true;
            case ScrollBar s:
                int max = Math.Max(s.Minimum, s.Maximum - s.LargeChange + 1);
                s.NTScrollTo((int)Math.Clamp(Math.Round(value), s.Minimum, max));
                return true;
            default:
                return false;
        }
    }

    /// <summary>The scroll state of a control from its scroll bars.</summary>
    internal static PlatformAccessibleScroll? Scroll(Control control)
    {
        NTScrollBar? h = control.NTAccessibleScrollBar(vertical: false);
        NTScrollBar? v = control.NTAccessibleScrollBar(vertical: true);
        bool hActive = h is { IsActive: true };
        bool vActive = v is { IsActive: true };
        if (!hActive && !vActive)
        {
            return null;
        }

        (double hPercent, double hView) = hActive ? Percent(h!) : (-1, 100);
        (double vPercent, double vView) = vActive ? Percent(v!) : (-1, 100);
        return new PlatformAccessibleScroll(hPercent, vPercent, hView, vView);

        static (double Percent, double View) Percent(NTScrollBar bar)
        {
            double positions = bar.MaxPosition - bar.Minimum;
            double percent = positions <= 0 ? 0 : Math.Round(100.0 * (Math.Clamp(bar.Value, bar.Minimum, bar.MaxPosition) - bar.Minimum) / positions, 2);
            double range = bar.Maximum - bar.Minimum + 1;
            double view = bar.PageSize <= 0 || range <= 0 ? 100 : Math.Round(Math.Min(100, 100.0 * bar.PageSize / range), 2);
            return (percent, view);
        }
    }

    /// <summary>Scrolls a control as its scroll bars would (a page or a line).</summary>
    internal static bool TryScroll(Control control, PlatformAccessibleAction action)
    {
        NTScrollBar? v = control.NTAccessibleScrollBar(vertical: true);
        NTScrollBar? h = control.NTAccessibleScrollBar(vertical: false);
        bool vertical = action is not (PlatformAccessibleAction.ScrollLeft or PlatformAccessibleAction.ScrollRight) && v is { IsActive: true };
        NTScrollBar? bar = vertical ? v : h;
        if (bar is not { IsActive: true })
        {
            return false;
        }

        ScrollEventType type = action switch
        {
            PlatformAccessibleAction.ScrollForward or PlatformAccessibleAction.ScrollRight => ScrollEventType.LargeIncrement,
            PlatformAccessibleAction.ScrollBackward or PlatformAccessibleAction.ScrollLeft => ScrollEventType.LargeDecrement,
            PlatformAccessibleAction.ScrollLineForward => ScrollEventType.SmallIncrement,
            _ => ScrollEventType.SmallDecrement,
        };

        bar.NTRequest(type);
        return true;
    }

    /// <summary>Scrolls the auto-scrolling containers of <paramref name="control"/> so that it is visible.</summary>
    internal static bool ScrollIntoView(Control control)
    {
        bool scrolled = false;
        Control current = control;
        for (Control? parent = control.ParentInternal; parent is not null; current = parent, parent = parent.ParentInternal)
        {
            if (parent is ScrollableControl { AutoScroll: true } scrollable)
            {
                scrollable.ScrollControlIntoView(current);
                scrolled = true;
            }
        }

        return scrolled;
    }

    internal static bool HasScrollingContainer(Control control)
    {
        for (Control? parent = control.ParentInternal; parent is not null; parent = parent.ParentInternal)
        {
            if (parent is ScrollableControl { AutoScroll: true })
            {
                return true;
            }
        }

        return false;
    }
}
