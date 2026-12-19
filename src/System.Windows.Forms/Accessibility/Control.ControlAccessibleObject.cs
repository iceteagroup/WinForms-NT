// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

public partial class Control
{
    /// <summary>The accessible object of a <see cref="Control"/>.</summary>
    [ComVisible(true)]
    public partial class ControlAccessibleObject : AccessibleObject
    {
        private readonly WeakReference<Control> _ownerControl;

        public ControlAccessibleObject(Control ownerControl)
        {
            ArgumentNullException.ThrowIfNull(ownerControl);
            _ownerControl = new(ownerControl);
        }

        /// <summary>The control that owns the accessible object.</summary>
        public Control? Owner => _ownerControl.TryGetTarget(out Control? owner) ? owner : null;

        internal Control OwnerInternal => Owner ?? throw new InvalidOperationException();

        /// <summary>The identifier of the owner control (see <see cref="Control.Handle"/>).</summary>
        [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
        public IntPtr Handle
        {
            get => Owner?.HandleInternal ?? 0;
            set { }
        }

        public override Rectangle Bounds
        {
            get
            {
                Control? owner = Owner;
                return owner is null || !owner.Visible ? Rectangle.Empty : owner.RectangleToScreen(owner.ClientRectangle) is var client
                    ? owner.ParentInternal is { } parent ? parent.RectangleToScreen(owner.Bounds) : new Rectangle(owner.Location, owner.Size)
                    : Rectangle.Empty;
            }
        }

        public override string? DefaultAction
            => Owner is { } owner ? owner.AccessibleDefaultActionDescription ?? NTAccessibility.DefaultAction(owner) : base.DefaultAction;

        public override string? Description => Owner?.AccessibleDescription ?? base.Description;

        public override string? Help
        {
            get
            {
                Control? owner = Owner;
                if (owner?.Events[s_queryAccessibilityHelpEvent] is QueryAccessibilityHelpEventHandler handler)
                {
                    QueryAccessibilityHelpEventArgs args = new();
                    handler(owner, args);
                    return args.HelpString;
                }

                return base.Help;
            }
        }

        public override string? KeyboardShortcut
        {
            get
            {
                char mnemonic = WindowsFormsUtils.GetMnemonic(TextLabel, convertToUpperCase: false);
                return mnemonic == '\0' ? null : $"Alt+{mnemonic}";
            }
        }

        public override string? Name
        {
            get => Owner?.AccessibleName ?? TextLabel?.Replace("&&", "\0").Replace("&", string.Empty).Replace("\0", "&");
            set
            {
                if (Owner is { } owner)
                {
                    owner.AccessibleName = value;
                }
            }
        }

        private string? TextLabel
        {
            get
            {
                Control? owner = Owner;
                if (owner is null)
                {
                    return null;
                }

                if (owner.GetStyle(ControlStyles.UseTextForAccessibility))
                {
                    return owner.Text;
                }

                // Use the text of the previous label in the tab order, like Windows Forms does.
                Control? previous = owner.ParentInternal?.GetNextControl(owner, forward: false);
                return previous?.AccessibilityObject.Role == AccessibleRole.StaticText ? previous.Text : null;
            }
        }

        public override AccessibleObject? Parent => Owner?.ParentInternal?.AccessibilityObject;

        internal override IEnumerable<(Platform.PlatformAccessibleRelationType Type, AccessibleObject Target)>? NTRelations
            => Owner is { } owner ? NTAccessibilityRelations.Of(owner, this, owner.GetStyle(ControlStyles.UseTextForAccessibility)) : null;

        public override AccessibleRole Role
        {
            get
            {
                Control? owner = Owner;
                AccessibleRole role = owner?.AccessibleRole ?? AccessibleRole.Default;
                return role != AccessibleRole.Default ? role : owner is null ? AccessibleRole.Client : NTAccessibility.DefaultRole(owner);
            }
        }

        public override AccessibleStates State
        {
            get
            {
                Control? owner = Owner;
                if (owner is null)
                {
                    return AccessibleStates.Unavailable;
                }

                AccessibleStates state = AccessibleStates.None;
                if (!owner.Visible)
                {
                    state |= AccessibleStates.Invisible;
                }

                if (!owner.Enabled)
                {
                    state |= AccessibleStates.Unavailable;
                }

                if (owner.CanFocus)
                {
                    state |= AccessibleStates.Focusable;
                }

                if (owner.Focused)
                {
                    state |= AccessibleStates.Focused;
                }

                return state | NTAccessibility.ExtraStates(owner);
            }
        }

        // WinForms-NT: the caption buttons a WindowChrome draws over the content follow the controls of the form.
        public override int GetChildCount() => (Owner?.Controls.Count ?? 0) + (Owner is Form form ? form.NTCaptionButtonAccessibleObjects().Count : 0);

        public override AccessibleObject? GetChild(int index)
        {
            if (Owner is not { } owner || index < 0)
            {
                return null;
            }

            if (index < owner.Controls.Count)
            {
                return owner.Controls[index].AccessibilityObject;
            }

            return owner is Form form && form.NTCaptionButtonAccessibleObjects() is { } buttons && index - owner.Controls.Count < buttons.Count
                ? buttons[index - owner.Controls.Count]
                : null;
        }

        public override int GetHelpTopic(out string? fileName)
        {
            Control? owner = Owner;
            if (owner?.Events[s_queryAccessibilityHelpEvent] is QueryAccessibilityHelpEventHandler handler)
            {
                QueryAccessibilityHelpEventArgs args = new();
                handler(owner, args);
                fileName = args.HelpNamespace;
                return int.TryParse(args.HelpKeyword, out int topic) ? topic : -1;
            }

            return base.GetHelpTopic(out fileName);
        }

        public void NotifyClients(AccessibleEvents accEvent) => NotifyClients(accEvent, 0);

        public new void NotifyClients(AccessibleEvents accEvent, int childID) => base.NotifyClients(accEvent, childID);

        public void NotifyClients(AccessibleEvents accEvent, int objectID, int childID) => base.NotifyClients(accEvent, childID);

        public override bool RaiseLiveRegionChanged() => base.RaiseLiveRegionChanged();

        public override string ToString() => $"ControlAccessibleObject: Owner = {Owner?.ToString() ?? "null"}";
    }
}
