// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

// WinForms-NT extension properties: the on-screen keyboard of touch platforms (Android InputType, imeOptions and
// autofill hints; iOS UITextInputTraits). Desktop platforms ignore them.
public abstract partial class TextBoxBase
{
    private SoftKeyboardType _keyboardType;
    private SoftKeyboardReturnKey _returnKey;
    private bool _autoCorrect;
    private SoftKeyboardCapitalization _autoCapitalize;
    private AutofillHint _autofillHint;

    /// <summary>
    ///  WinForms-NT: the on-screen keyboard of touch platforms. <see cref="SoftKeyboardType.Default"/> infers it: a
    ///  password box (<see cref="TextBox.PasswordChar"/>, <see cref="TextBox.UseSystemPasswordChar"/>) gets a password
    ///  keyboard, a <see cref="MaskedTextBox"/> with a digit mask a number or phone pad, the edit of a
    ///  <see cref="NumericUpDown"/> a number pad, an <see cref="AutofillHint"/> of e-mail or phone its keyboard.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(SoftKeyboardType.Default)]
    [Description("WinForms-NT: the on-screen keyboard of touch platforms (number pad, e-mail, URL, password...).")]
    public SoftKeyboardType KeyboardType
    {
        get => _keyboardType;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SoftKeyboardType));
            }

            if (_keyboardType != value)
            {
                _keyboardType = value;
                NTOnKeyboardOptionsChanged();
            }
        }
    }

    /// <summary>
    ///  WinForms-NT: the action key of the on-screen keyboard. <see cref="SoftKeyboardReturnKey.Next"/> moves the focus
    ///  to the next control; the others press Enter (<see cref="SoftKeyboardReturnKey.Done"/> also closes the keyboard).
    ///  <see cref="SoftKeyboardReturnKey.Default"/>: a new line in a multiline text box, else Done.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(SoftKeyboardReturnKey.Default)]
    [Description("WinForms-NT: the action key of the on-screen keyboard (Done, Next, Go, Search, Send).")]
    public SoftKeyboardReturnKey ReturnKey
    {
        get => _returnKey;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SoftKeyboardReturnKey));
            }

            if (_returnKey != value)
            {
                _returnKey = value;
                NTOnKeyboardOptionsChanged();
            }
        }
    }

    /// <summary>
    ///  WinForms-NT: whether the on-screen keyboard suggests and corrects words (text keyboards only). Off by default:
    ///  the corrections of some keyboards replace text they cannot see.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [Description("WinForms-NT: whether the on-screen keyboard suggests and corrects words.")]
    public bool AutoCorrect
    {
        get => _autoCorrect;
        set
        {
            if (_autoCorrect != value)
            {
                _autoCorrect = value;
                NTOnKeyboardOptionsChanged();
            }
        }
    }

    /// <summary>WinForms-NT: the automatic capitalization of the on-screen keyboard (text keyboards only).</summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(SoftKeyboardCapitalization.None)]
    [Description("WinForms-NT: the automatic capitalization of the on-screen keyboard.")]
    public SoftKeyboardCapitalization AutoCapitalize
    {
        get => _autoCapitalize;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(SoftKeyboardCapitalization));
            }

            if (_autoCapitalize != value)
            {
                _autoCapitalize = value;
                NTOnKeyboardOptionsChanged();
            }
        }
    }

    /// <summary>
    ///  WinForms-NT: what the text box contains, for the autofill services of the system (password managers,
    ///  one-time codes from SMS, addresses).
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(AutofillHint.None)]
    [Description("WinForms-NT: what the text box contains, for the autofill services of the system.")]
    public AutofillHint AutofillHint
    {
        get => _autofillHint;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(AutofillHint));
            }

            if (_autofillHint != value)
            {
                _autofillHint = value;
                NTOnKeyboardOptionsChanged();
            }
        }
    }

    /// <summary>The keyboard options changed: a focused text box tells the platform again.</summary>
    private void NTOnKeyboardOptionsChanged()
    {
        if (Focused)
        {
            NTUpdateTextInputArea();
        }
    }
}
