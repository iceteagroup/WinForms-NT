// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class ButtonBase
{
    public class ButtonBaseAccessibleObject : ControlAccessibleObject
    {
        public ButtonBaseAccessibleObject(Control owner)
            : base(owner is ButtonBase
                ? owner
                : throw new ArgumentException(string.Format(SR.ConstructorArgumentInvalidValueType, nameof(owner), typeof(ButtonBase))))
        {
        }

        public override AccessibleStates State =>
            Owner is ButtonBase { IsHandleCreated: true } owner && owner.OwnerDraw && owner.MouseIsDown
                ? base.State | AccessibleStates.Pressed
                : base.State;

        public override void DoDefaultAction()
        {
            if (Owner is ButtonBase { IsHandleCreated: true } owner)
            {
                owner.OnClick(EventArgs.Empty);
            }
        }

        // WinForms-NT: upstream falls back to the mnemonic of a preceding Label (PreviousLabel); here the fallback
        // is the shortcut computed by ControlAccessibleObject (which looks at the preceding static text).
        internal static string? GetKeyboardShortcut(Control control, bool useMnemonic, string? fallback)
        {
            char mnemonic = useMnemonic ? WindowsFormsUtils.GetMnemonic(control.Text, convertToUpperCase: false) : '\0';
            return mnemonic == '\0' ? fallback : $"Alt+{mnemonic}";
        }

        public override string? KeyboardShortcut => Owner is ButtonBase owner
            ? GetKeyboardShortcut(owner, owner.UseMnemonic, owner.UseMnemonic && WindowsFormsUtils.ContainsMnemonic(owner.Text) ? null : base.KeyboardShortcut)
            : null;

        public override string? Name
        {
            get
            {
                if (Owner is not ButtonBase owner)
                {
                    return null;
                }

                if (owner.AccessibleName is { } name)
                {
                    return name;
                }

                return owner.UseMnemonic ? WindowsFormsUtils.TextWithoutMnemonics(owner.Text) : owner.Text;
            }
            set => base.Name = value;
        }
    }
}
