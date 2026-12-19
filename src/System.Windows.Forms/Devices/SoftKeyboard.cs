// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>The on-screen keyboard layout for a text box on touch platforms (<see cref="TextBoxBase.KeyboardType"/>).</summary>
public enum SoftKeyboardType
{
    /// <summary>Inferred from the control: a password box, a numeric up-down, a digit mask... else text.</summary>
    Default,

    /// <summary>Text.</summary>
    Text,

    /// <summary>Digits.</summary>
    Number,

    /// <summary>Digits with a decimal separator.</summary>
    Decimal,

    /// <summary>A phone dial pad.</summary>
    Phone,

    /// <summary>Text with @ and . keys.</summary>
    Email,

    /// <summary>Text with / and .com keys.</summary>
    Url,

    /// <summary>Hidden text, no suggestions.</summary>
    Password,

    /// <summary>Text for a search box.</summary>
    Search,
}

/// <summary>The action key of the on-screen keyboard (<see cref="TextBoxBase.ReturnKey"/>).</summary>
public enum SoftKeyboardReturnKey
{
    /// <summary>A new line in a multiline text box, else Done.</summary>
    Default,

    /// <summary>Done: presses Enter and closes the keyboard.</summary>
    Done,

    /// <summary>Next: moves the focus to the next control (like Tab).</summary>
    Next,

    /// <summary>Go: presses Enter.</summary>
    Go,

    /// <summary>Search: presses Enter.</summary>
    Search,

    /// <summary>Send: presses Enter.</summary>
    Send,
}

/// <summary>Automatic capitalization of the on-screen keyboard (<see cref="TextBoxBase.AutoCapitalize"/>).</summary>
public enum SoftKeyboardCapitalization
{
    /// <summary>No automatic capitals.</summary>
    None,

    /// <summary>The first letter of each sentence.</summary>
    Sentences,

    /// <summary>The first letter of each word.</summary>
    Words,

    /// <summary>All characters.</summary>
    Characters,
}

/// <summary>
///  What a text box contains, for the autofill services of the system (password managers, SMS codes, addresses):
///  <see cref="TextBoxBase.AutofillHint"/>.
/// </summary>
public enum AutofillHint
{
    None,
    Username,
    Password,
    NewPassword,
    Email,
    Phone,
    OneTimeCode,
    Name,
    GivenName,
    FamilyName,
    PostalAddress,
    PostalCode,
    City,
    Country,
    CreditCardNumber,
    CreditCardExpiration,
    CreditCardSecurityCode,
    Birthday,
}

/// <summary>Computes the on-screen keyboard options of the focused control (<see cref="PlatformTextInputOptions"/>).</summary>
internal static class NTSoftKeyboard
{
    internal static PlatformTextInputOptions For(Control? control)
    {
        if (control is null)
        {
            return PlatformTextInputOptions.Default;
        }

        // The edit of a NumericUpDown: a number pad (decimal with decimal places, signed when negative values are allowed).
        if (control.Parent is NumericUpDown upDown && control is TextBoxBase upDownEdit && upDownEdit.KeyboardType == SoftKeyboardType.Default)
        {
            return new PlatformTextInputOptions
            {
                KeyboardType = upDown.DecimalPlaces > 0 || upDown.Hexadecimal ? SoftKeyboardType.Decimal : SoftKeyboardType.Number,
                Signed = upDown.Minimum < 0,
                ReturnKey = upDownEdit.ReturnKey,
            };
        }

        if (control is not TextBoxBase box)
        {
            return PlatformTextInputOptions.Default;
        }

        bool multiline = box.Multiline;
        SoftKeyboardType type = box.KeyboardType;
        if (type == SoftKeyboardType.Default)
        {
            type = Infer(box);
        }

        return new PlatformTextInputOptions
        {
            KeyboardType = type,
            ReturnKey = box.ReturnKey,
            Multiline = multiline && type is not SoftKeyboardType.Password,
            AutoCorrect = box.AutoCorrect && type is SoftKeyboardType.Text,
            Capitalization = type is SoftKeyboardType.Text ? box.AutoCapitalize : SoftKeyboardCapitalization.None,
            AutofillHint = box.AutofillHint,
        };
    }

    private static SoftKeyboardType Infer(TextBoxBase box)
    {
        switch (box)
        {
            case TextBox { UseSystemPasswordChar: true } or TextBox { PasswordChar: not '\0' }:
                return SoftKeyboardType.Password;
            case MaskedTextBox masked:
                if (masked.UseSystemPasswordChar || masked.PasswordChar != '\0')
                {
                    return SoftKeyboardType.Password;
                }

                if (MaskKeyboard(masked.Mask) is { } maskType)
                {
                    return maskType;
                }

                break;
        }

        return box.AutofillHint switch
        {
            AutofillHint.Email => SoftKeyboardType.Email,
            AutofillHint.Phone => SoftKeyboardType.Phone,
            AutofillHint.OneTimeCode or AutofillHint.CreditCardNumber or AutofillHint.CreditCardSecurityCode or AutofillHint.PostalCode => SoftKeyboardType.Number,
            AutofillHint.Password or AutofillHint.NewPassword => SoftKeyboardType.Password,
            _ => SoftKeyboardType.Text,
        };
    }

    /// <summary>
    ///  The keyboard of a mask whose editable positions are all digits (<c>0</c>, <c>9</c>, <c>#</c>): a phone pad when
    ///  the literals look like a phone number (parentheses or a plus sign), else a number pad. <see langword="null"/>
    ///  when the mask accepts letters.
    /// </summary>
    internal static SoftKeyboardType? MaskKeyboard(string? mask)
    {
        if (string.IsNullOrEmpty(mask))
        {
            return null;
        }

        bool digits = false;
        bool phone = false;
        for (int i = 0; i < mask.Length; i++)
        {
            char c = mask[i];
            if (c == '\\')
            {
                i++;
                if (i < mask.Length && mask[i] is '(' or '+')
                {
                    phone = true;
                }

                continue;
            }

            switch (c)
            {
                case '0' or '9' or '#':
                    digits = true;
                    break;
                case 'L' or '?' or '&' or 'C' or 'A' or 'a':
                    return null;
                case '(' or ')' or '+':
                    phone = true;
                    break;
            }
        }

        return !digits ? null : phone ? SoftKeyboardType.Phone : SoftKeyboardType.Number;
    }
}
