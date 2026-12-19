// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The view that shows the WinForms-NT windows (the view of <see cref="WinFormsViewController"/>): its layer holds one
///  sublayer per window; it forwards touches and hardware keys, and is the text input client of the keyboard
///  (<c>UITextInput</c> with the text input traits of the focused text box, see WinFormsView.TextInput.cs) while a
///  WinForms text box has the focus.
/// </summary>
[Register("WinFormsView")]
public sealed partial class WinFormsView : UIView, IUITextInput
{
    private readonly List<UITouch> _touches = [];
    private bool _editing;

    /// <summary>Creates the view.</summary>
    public WinFormsView(CGRect frame)
        : base(frame)
    {
        MultipleTouchEnabled = true;
        AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
        ContentMode = UIViewContentMode.TopLeft;
        BackgroundColor = UIColor.White;
    }

    internal IOSPlatform? Platform { get; set; }

    /// <summary>Raised on every layout (size or safe area change).</summary>
    public event Action? LayoutChanged;

    /// <inheritdoc/>
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Platform?.OnLayoutChanged();
        LayoutChanged?.Invoke();
    }

    /// <inheritdoc/>
    public override void SafeAreaInsetsDidChange()
    {
        base.SafeAreaInsetsDidChange();
        Platform?.OnLayoutChanged();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Accessibility: the view is the container of the elements of the visible windows (IOSAccessibility.cs).
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The accessibility elements of the visible windows (the topmost full-screen window and those above it), in
    ///  reading order: VoiceOver, Voice Control, Switch Control and UI tests read the WinForms controls through them.
    /// </summary>
    [Export("accessibilityElements")]
    public NSArray AccessibilityElementsArray()
    {
        List<NSObject> elements = [];
        if (Platform is { } platform)
        {
            IOSAccessibility.Engaged = true;
            IReadOnlyList<IOSWindow> windows = platform.VisibleWindows;
            int first = 0;
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                if (windows[i].IsFullScreen)
                {
                    first = i;
                    break;
                }
            }

            for (int i = first; i < windows.Count; i++)
            {
                windows[i].AccessibilityBridge.Collect(this, elements);
            }
        }

        return NSArray.FromNSObjects([.. elements]);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Touch: the first finger is the pointer, a second one pinches.
    // ---------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        foreach (UITouch touch in touches.ToArray<UITouch>())
        {
            if (_touches.Count >= 2)
            {
                continue;
            }

            _touches.Add(touch);
            Send(_touches.Count == 1 ? IOSTouchAction.Down : IOSTouchAction.PointerDown, touch.Timestamp);
        }
    }

    /// <inheritdoc/>
    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        if (_touches.Count > 0)
        {
            Send(IOSTouchAction.Move, touches.AnyObject is UITouch any ? any.Timestamp : NSProcessInfo.ProcessInfo.SystemUptime);
        }
    }

    /// <inheritdoc/>
    public override void TouchesEnded(NSSet touches, UIEvent? evt) => End(touches, IOSTouchAction.Up);

    /// <inheritdoc/>
    public override void TouchesCancelled(NSSet touches, UIEvent? evt) => End(touches, IOSTouchAction.Cancel);

    private void End(NSSet touches, IOSTouchAction last)
    {
        foreach (UITouch touch in touches.ToArray<UITouch>())
        {
            int index = _touches.IndexOf(touch);
            if (index < 0)
            {
                continue;
            }

            if (_touches.Count == 1)
            {
                Send(last, touch.Timestamp);
                _touches.Clear();
            }
            else
            {
                Send(IOSTouchAction.PointerUp, touch.Timestamp);
                _touches.RemoveAt(index);
            }
        }
    }

    private void Send(IOSTouchAction action, double timestamp)
    {
        if (Platform is null || _touches.Count == 0)
        {
            return;
        }

        CGPoint first = _touches[0].LocationInView(this);
        CGPoint second = _touches.Count > 1 ? _touches[1].LocationInView(this) : first;
        // A pencil is a pen; a pointer (an iPad's trackpad or mouse, when touches are sent for it) a mouse.
        PointerSource source = _touches[0].Type switch
        {
            UITouchType.Stylus => PointerSource.Pen,
            UITouchType.IndirectPointer => PointerSource.Mouse,
            _ => PointerSource.Touch,
        };
        Platform.OnTouch(new IOSTouchSample(action, (float)first.X, (float)first.Y, _touches.Count, (float)second.X, (float)second.Y, (long)(timestamp * 1000), source));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Hardware keys
    // ---------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Platform?.OnPresses(presses, down: true, _editing) != true)
        {
            base.PressesBegan(presses, evt);
        }
    }

    /// <inheritdoc/>
    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (Platform?.OnPresses(presses, down: false, _editing) != true)
        {
            base.PressesEnded(presses, evt);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Keyboard: the text input traits. UITextInput is in WinFormsView.TextInput.cs.
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The view takes the keyboard while a WinForms control that edits text has the focus.</summary>
    public override bool CanBecomeFirstResponder => _editing;

    /// <summary>The keyboard type of the focused text box.</summary>
    public UIKeyboardType KeyboardType
    {
        [Export("keyboardType")]
        get;
        [Export("setKeyboardType:")]
        set;
    }

    /// <summary>The return key of the focused text box.</summary>
    public UIReturnKeyType ReturnKeyType
    {
        [Export("returnKeyType")]
        get;
        [Export("setReturnKeyType:")]
        set;
    }

    /// <summary>Auto-correction of the focused text box.</summary>
    public UITextAutocorrectionType AutocorrectionType
    {
        [Export("autocorrectionType")]
        get;
        [Export("setAutocorrectionType:")]
        set;
    } = UITextAutocorrectionType.No;

    /// <summary>Spell checking of the focused text box.</summary>
    public UITextSpellCheckingType SpellCheckingType
    {
        [Export("spellCheckingType")]
        get;
        [Export("setSpellCheckingType:")]
        set;
    } = UITextSpellCheckingType.No;

    /// <summary>Auto-capitalization of the focused text box.</summary>
    public UITextAutocapitalizationType AutocapitalizationType
    {
        [Export("autocapitalizationType")]
        get;
        [Export("setAutocapitalizationType:")]
        set;
    } = UITextAutocapitalizationType.None;

    /// <summary>Whether the focused text box hides its text (password).</summary>
    public bool SecureTextEntry
    {
        [Export("isSecureTextEntry")]
        get;
        [Export("setSecureTextEntry:")]
        set;
    }

    /// <summary>The keyboard appearance (dark in dark mode).</summary>
    public UIKeyboardAppearance KeyboardAppearance
    {
        [Export("keyboardAppearance")]
        get;
        [Export("setKeyboardAppearance:")]
        set;
    }

    /// <summary>The autofill content type of the focused text box (<c>UITextContentType</c>).</summary>
    public NSString? TextContentType
    {
        [Export("textContentType")]
        get;
        [Export("setTextContentType:")]
        set;
    }

    /// <summary>Applies the options of the focused text box to the traits the keyboard reads.</summary>
    internal void ApplyTextInputOptions(PlatformTextInputOptions options, bool dark)
    {
        (KeyboardType, ReturnKeyType, SecureTextEntry) = MapInputOptions(options);
        AutocorrectionType = options.AutoCorrect ? UITextAutocorrectionType.Yes : UITextAutocorrectionType.No;
        SpellCheckingType = options.AutoCorrect ? UITextSpellCheckingType.Yes : UITextSpellCheckingType.No;
        AutocapitalizationType = options.KeyboardType is SoftKeyboardType.Default or SoftKeyboardType.Text
            ? options.Capitalization switch
            {
                SoftKeyboardCapitalization.Sentences => UITextAutocapitalizationType.Sentences,
                SoftKeyboardCapitalization.Words => UITextAutocapitalizationType.Words,
                SoftKeyboardCapitalization.Characters => UITextAutocapitalizationType.AllCharacters,
                _ => UITextAutocapitalizationType.None,
            }
            : UITextAutocapitalizationType.None;
        KeyboardAppearance = dark ? UIKeyboardAppearance.Dark : UIKeyboardAppearance.Default;
        TextContentType = ContentType(options.AutofillHint);
    }

    /// <summary>The UIKit keyboard type, return key and secure entry of a text editor.</summary>
    internal static (UIKeyboardType Keyboard, UIReturnKeyType Return, bool Secure) MapInputOptions(PlatformTextInputOptions options)
    {
        UIKeyboardType keyboard = options.KeyboardType switch
        {
            // The number pad has no minus sign: signed numbers use the numbers and punctuation keyboard.
            SoftKeyboardType.Number => options.Signed ? UIKeyboardType.NumbersAndPunctuation : UIKeyboardType.NumberPad,
            SoftKeyboardType.Decimal => options.Signed ? UIKeyboardType.NumbersAndPunctuation : UIKeyboardType.DecimalPad,
            SoftKeyboardType.Phone => UIKeyboardType.PhonePad,
            SoftKeyboardType.Email => UIKeyboardType.EmailAddress,
            SoftKeyboardType.Url => UIKeyboardType.Url,
            SoftKeyboardType.Search => UIKeyboardType.WebSearch,
            _ => UIKeyboardType.Default,
        };
        UIReturnKeyType returnKey = options.ReturnKey switch
        {
            SoftKeyboardReturnKey.Next => UIReturnKeyType.Next,
            SoftKeyboardReturnKey.Go => UIReturnKeyType.Go,
            SoftKeyboardReturnKey.Search => UIReturnKeyType.Search,
            SoftKeyboardReturnKey.Send => UIReturnKeyType.Send,
            SoftKeyboardReturnKey.Done => UIReturnKeyType.Done,
            _ => options.KeyboardType == SoftKeyboardType.Search ? UIReturnKeyType.Search : UIReturnKeyType.Default,
        };
        return (keyboard, returnKey, options.KeyboardType == SoftKeyboardType.Password);
    }

    /// <summary>The <c>UITextContentType</c> of an autofill hint.</summary>
    internal static NSString? ContentType(AutofillHint hint) => hint switch
    {
        AutofillHint.Username => UITextContentType.Username,
        AutofillHint.Password => UITextContentType.Password,
        AutofillHint.NewPassword => UITextContentType.NewPassword,
        AutofillHint.Email => UITextContentType.EmailAddress,
        AutofillHint.Phone => UITextContentType.TelephoneNumber,
        AutofillHint.OneTimeCode => UITextContentType.OneTimeCode,
        AutofillHint.Name => UITextContentType.Name,
        AutofillHint.GivenName => UITextContentType.GivenName,
        AutofillHint.FamilyName => UITextContentType.FamilyName,
        AutofillHint.PostalAddress => UITextContentType.FullStreetAddress,
        AutofillHint.PostalCode => UITextContentType.PostalCode,
        AutofillHint.City => UITextContentType.AddressCity,
        AutofillHint.Country => UITextContentType.CountryName,
        AutofillHint.CreditCardNumber => UITextContentType.CreditCardNumber,
        _ => null,
    };

    /// <summary>Shows or hides the keyboard.</summary>
    /// <param name="show">Whether the keyboard is shown.</param>
    /// <param name="reload">Whether the keyboard reads the traits again (another text box got the focus).</param>
    internal void SetSoftKeyboard(bool show, bool reload)
    {
        _editing = show;
        if (show)
        {
            if (IsFirstResponder)
            {
                if (reload)
                {
                    ReloadInputViews();
                }
            }
            else
            {
                BecomeFirstResponder();
            }
        }
        else if (IsFirstResponder)
        {
            ResignFirstResponder();
        }
    }
}

/// <summary>A touch phase of the first finger (or a second finger going down or up).</summary>
internal enum IOSTouchAction
{
    Down,
    PointerDown,
    Move,
    PointerUp,
    Up,
    Cancel,
}

/// <summary>A touch event in view points (logical units): the first finger, and the second one while pinching.</summary>
internal readonly record struct IOSTouchSample(IOSTouchAction Action, float X, float Y, int Pointers, float X2, float Y2, long Time, PointerSource Source = PointerSource.Touch);
