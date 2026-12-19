// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using Foundation;
using UIKit;
using Hid = UIKit.UIKeyboardHidUsage;

namespace System.Windows.Forms.Platform.iOS;

// Keys and text: the keyboard edits IOSTextInput (UITextInput, see WinFormsView.TextInput.cs): its committed text goes to
// IPlatformWindowSink.OnTextInput, its marked text to OnTextComposition, its delete key is Backspace and its return key
// is Enter (or Tab for Next). Hardware keys (UIPress) go to OnKeyDown/OnKeyUp; while
// the view is the text input client, the keys that also produce text or deletions through UIKeyInput only send their
// key events. The keyboard is shown while the focused control edits text (IPlatformWindow.SetTextEditing), with the
// traits of PlatformTextInputOptions.
public sealed partial class IOSPlatform
{
    private bool _keyboardRequested;
    private bool _textInputUpdatePosted;
    private long _lastUserInput;
    private PlatformTextInputOptions _textInputOptions = PlatformTextInputOptions.Default;
    private PlatformTextInputOptions? _appliedTextInputOptions;

    /// <summary>
    ///  How long after a tap a text box that gets the focus opens the keyboard (the tap may open a dialog or a popup
    ///  whose text box gets the focus); later focus changes made by the program do not.
    /// </summary>
    private const int UserFocusDelayMs = 3000;

    /// <summary>The window that receives the keyboard: the top full-screen window (popups get keys through it).</summary>
    private IOSWindow? KeyboardWindow => TopFullScreenWindow;

    /// <summary>The window that receives the edits of the keyboard (<see cref="IOSTextInput"/>).</summary>
    internal IOSWindow? TextInputWindow => KeyboardWindow;

    /// <summary>The keyboard options of the focused text editor (<see cref="IPlatformWindow.SetTextInputOptions"/>).</summary>
    internal PlatformTextInputOptions TextInputOptions => _textInputOptions;

    /// <summary>
    ///  Whether the keyboard should be visible: the focused control of the top window, or of a popup above it (a search
    ///  box in a dropdown), edits text.
    /// </summary>
    internal bool WantsSoftKeyboard
    {
        get
        {
            IReadOnlyList<IOSWindow> windows = VisibleWindows;
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                IOSWindow window = windows[i];
                if (window.TextEditing)
                {
                    return true;
                }

                if (window.IsFullScreen)
                {
                    return false;
                }
            }

            return false;
        }
    }

    internal void SetTextInputOptions(PlatformTextInputOptions options)
    {
        _textInputOptions = options;
        UpdateTextInput();
    }

    /// <summary>
    ///  Shows or hides the keyboard to match <see cref="WantsSoftKeyboard"/>. Coalesced: when the focus moves from a text
    ///  box to another one, the keyboard is hidden and shown again in the same turn, which is not applied. Like UIKit
    ///  text fields, a text box that gets the focus without a user action (the first control of a form that opens)
    ///  does not open the keyboard: tapping it does (<see cref="OnUserTap"/>).
    /// </summary>
    internal void UpdateTextInput()
    {
        if (_textInputUpdatePosted)
        {
            return;
        }

        _textInputUpdatePosted = true;
        Post(() =>
        {
            _textInputUpdatePosted = false;
            bool wanted = WantsSoftKeyboard;
            if (_keyboardRequested)
            {
                // The caret moved or the focus went to another editor: the keyboard's document follows.
                TextInput.Synchronize();
            }

            if (wanted == _keyboardRequested)
            {
                // Another text box with other keyboard options got the focus: the keyboard reads the traits again.
                if (wanted && _appliedTextInputOptions != _textInputOptions)
                {
                    ShowKeyboard(reload: true);
                }

                return;
            }

            if (wanted && Environment.TickCount64 - _lastUserInput > UserFocusDelayMs)
            {
                return;
            }

            if (wanted)
            {
                ShowKeyboard(reload: true);
            }
            else
            {
                HideKeyboard();
            }
        });
    }

    private void ShowKeyboard(bool reload)
    {
        _keyboardRequested = true;
        _appliedTextInputOptions = _textInputOptions;
        if (reload)
        {
            TextInput.Synchronize(reset: true);
        }

        View.ApplyTextInputOptions(_textInputOptions, _metrics.PrefersDarkMode);
        View.SetSoftKeyboard(true, reload);
    }

    private void HideKeyboard()
    {
        _keyboardRequested = false;
        View.HideEditMenu();
        View.SetSoftKeyboard(false, reload: false);
    }

    /// <summary>
    ///  The user tapped at <paramref name="screen"/>: if the tap is on the text editor that has (or just got) the focus,
    ///  the keyboard opens, again if the user had closed it. Taps elsewhere (a menu item, a button) leave it alone.
    /// </summary>
    private void OnUserTap(IOSWindow window, Point screen)
    {
        _lastUserInput = Environment.TickCount64;

        // After the click (queued after this tap) moved the focus.
        Post(() => Post(() =>
        {
            Control? focused = NTWindowManager.FocusedControl;
            if (!WantsSoftKeyboard || focused is null || window.TopLevel is not { } top
                || top.HitTest(Local(window, screen), out _) is not { } hit
                || (hit != focused && !focused.Contains(hit)))
            {
                return;
            }

            ShowKeyboard(reload: !_keyboardRequested || !View.IsFirstResponder);
        }));
    }

    /// <summary>
    ///  Text from the keyboard. A new line is the return key: Next moves to the next control (Tab), the others press
    ///  Enter; Done also hides the keyboard. In a multiline text box with the default return key, Enter inserts a line.
    /// </summary>
    internal void OnInsertText(string text)
    {
        _lastUserInput = Environment.TickCount64;
        if (text == "\n" && !(_textInputOptions.Multiline && _textInputOptions.ReturnKey == SoftKeyboardReturnKey.Default))
        {
            SoftKeyboardReturnKey returnKey = _textInputOptions.ReturnKey;
            SendKey(returnKey == SoftKeyboardReturnKey.Next ? Keys.Tab : Keys.Return);
            if (returnKey == SoftKeyboardReturnKey.Done)
            {
                Post(HideKeyboard);
            }

            return;
        }

        Post(() =>
        {
            if (KeyboardWindow is not { } window)
            {
                return;
            }

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    window.Sink.OnKeyDown(Keys.Return, false);
                    window.Sink.OnKeyUp(Keys.Return);
                }

                if (lines[i].Length > 0)
                {
                    window.Sink.OnTextInput(lines[i]);
                }
            }
        });
    }

    /// <summary>Sends <paramref name="key"/> <paramref name="count"/> times (the delete key of the keyboard).</summary>
    internal void SendKey(Keys key, int count = 1)
    {
        _lastUserInput = Environment.TickCount64;
        Post(() =>
        {
            if (KeyboardWindow is not { } window)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                window.Sink.OnKeyDown(key, false);
                window.Sink.OnKeyUp(key);
            }
        });
    }

    /// <summary>
    ///  Hardware key presses (an iPad keyboard, the Mac keyboard in the simulator). Returns whether they were handled.
    /// </summary>
    internal bool OnPresses(NSSet<UIPress> presses, bool down, bool editing)
    {
        bool handled = false;
        foreach (UIPress press in presses)
        {
            if (press.Key is not { } uiKey)
            {
                continue;
            }

            Keys key = MapKey(uiKey.KeyCode);
            Keys modifiers = MapModifiers(uiKey.ModifierFlags);
            bool command = (modifiers & (Keys.Control | Keys.Alt)) != 0;

            // Text, delete and return reach a text input client through UIKeyInput.
            if (editing && !command && (key is Keys.Back or Keys.Return || IsTextKey(uiKey)))
            {
                continue;
            }

            if (key == Keys.None)
            {
                continue;
            }

            string? text = down && !editing && !command && IsTextKey(uiKey) ? uiKey.Characters : null;
            handled = true;
            _lastUserInput = Environment.TickCount64;
            Post(() =>
            {
                if (KeyboardWindow is not { } window)
                {
                    return;
                }

                _modifiers = modifiers;
                try
                {
                    if (down)
                    {
                        window.Sink.OnKeyDown(key | modifiers, false);
                    }
                    else
                    {
                        window.Sink.OnKeyUp(key | modifiers);
                    }

                    if (!string.IsNullOrEmpty(text))
                    {
                        window.Sink.OnTextInput(text);
                    }
                }
                finally
                {
                    _modifiers = Keys.None;
                }
            });
        }

        return handled;
    }

    private static bool IsTextKey(UIKey key)
    {
        string? characters = key.Characters;
        return !string.IsNullOrEmpty(characters) && !char.IsControl(characters[0])
            && !(characters.Length == 1 && characters[0] is >= '' and <= '');
    }

    private static Keys MapModifiers(UIKeyModifierFlags flags)
    {
        Keys keys = Keys.None;
        if ((flags & UIKeyModifierFlags.Shift) != 0)
        {
            keys |= Keys.Shift;
        }

        // Command is Control for the WinForms shortcuts (Cmd+C copies).
        if ((flags & (UIKeyModifierFlags.Control | UIKeyModifierFlags.Command)) != 0)
        {
            keys |= Keys.Control;
        }

        if ((flags & UIKeyModifierFlags.Alternate) != 0)
        {
            keys |= Keys.Alt;
        }

        return keys;
    }

    /// <summary>HID usages to Windows virtual keys.</summary>
    internal static Keys MapKey(Hid code)
    {
        if (code is >= Hid.KeyboardA and <= Hid.KeyboardZ)
        {
            return Keys.A + (int)(code - Hid.KeyboardA);
        }

        if (code is >= Hid.Keyboard1 and <= Hid.Keyboard9)
        {
            return Keys.D1 + (int)(code - Hid.Keyboard1);
        }

        if (code is >= Hid.KeyboardF1 and <= Hid.KeyboardF12)
        {
            return Keys.F1 + (int)(code - Hid.KeyboardF1);
        }

        return code switch
        {
            Hid.Keyboard0 => Keys.D0,
            Hid.KeyboardReturnOrEnter or Hid.KeypadEnter => Keys.Return,
            Hid.KeyboardEscape => Keys.Escape,
            Hid.KeyboardDeleteOrBackspace => Keys.Back,
            Hid.KeyboardDeleteForward => Keys.Delete,
            Hid.KeyboardTab => Keys.Tab,
            Hid.KeyboardSpacebar => Keys.Space,
            Hid.KeyboardLeftArrow => Keys.Left,
            Hid.KeyboardRightArrow => Keys.Right,
            Hid.KeyboardUpArrow => Keys.Up,
            Hid.KeyboardDownArrow => Keys.Down,
            Hid.KeyboardHome => Keys.Home,
            Hid.KeyboardEnd => Keys.End,
            Hid.KeyboardPageUp => Keys.PageUp,
            Hid.KeyboardPageDown => Keys.PageDown,
            Hid.KeyboardInsert => Keys.Insert,
            Hid.KeyboardLeftShift or Hid.KeyboardRightShift => Keys.ShiftKey,
            Hid.KeyboardLeftControl or Hid.KeyboardRightControl or Hid.KeyboardLeftGui or Hid.KeyboardRightGui => Keys.ControlKey,
            Hid.KeyboardLeftAlt or Hid.KeyboardRightAlt => Keys.Menu,
            Hid.KeyboardComma => Keys.Oemcomma,
            Hid.KeyboardPeriod => Keys.OemPeriod,
            Hid.KeyboardHyphen => Keys.OemMinus,
            Hid.KeyboardEqualSign => Keys.Oemplus,
            Hid.KeyboardSemicolon => Keys.OemSemicolon,
            Hid.KeyboardSlash => Keys.OemQuestion,
            Hid.KeyboardGraveAccentAndTilde => Keys.Oemtilde,
            Hid.KeyboardOpenBracket => Keys.OemOpenBrackets,
            Hid.KeyboardCloseBracket => Keys.OemCloseBrackets,
            Hid.KeyboardBackslash => Keys.OemPipe,
            Hid.KeyboardQuote => Keys.OemQuotes,
            Hid.KeypadPlus => Keys.Add,
            Hid.KeypadHyphen => Keys.Subtract,
            Hid.KeypadAsterisk => Keys.Multiply,
            Hid.KeypadSlash => Keys.Divide,
            Hid.KeypadPeriod => Keys.Decimal,
            _ => Keys.None,
        };
    }
}
