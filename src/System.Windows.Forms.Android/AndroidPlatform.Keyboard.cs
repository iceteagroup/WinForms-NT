// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using AKeycode = Android.Views.Keycode;
using AKeyEvent = Android.Views.KeyEvent;
using AMetaStates = Android.Views.MetaKeyStates;

namespace System.Windows.Forms.Platform.Android;

// Keys and text: hardware keys (and the keys the soft keyboard sends as key events: Delete, Enter) go to
// IPlatformWindowSink.OnKeyDown/OnKeyUp; text from the soft keyboard (committed text and composition, through
// WinFormsInputConnection) and the characters of hardware keys go to OnTextInput/OnTextComposition, like the SDL backend.
// The soft keyboard is shown while the focused control edits text (IPlatformWindow.SetTextEditing).
public sealed partial class AndroidPlatform
{
    private bool _keyboardRequested;
    private bool _textInputUpdatePosted;

    /// <summary>The window that receives the keyboard: the top full-screen window (popups get keys through it).</summary>
    private AndroidWindow? KeyboardWindow => TopFullScreenWindow;

    /// <summary>
    ///  Whether the soft keyboard should be visible: the focused control of the top window, or of a popup above it
    ///  (a search box in a dropdown), edits text.
    /// </summary>
    internal bool WantsSoftKeyboard
    {
        get
        {
            IReadOnlyList<AndroidWindow> windows = VisibleWindows;
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                AndroidWindow window = windows[i];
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

    /// <summary>
    ///  How long after a tap a text box that gets the focus opens the keyboard (the tap may open a dialog or a popup
    ///  whose text box gets the focus); later focus changes made by the program do not.
    /// </summary>
    private const int UserFocusDelayMs = 3000;

    /// <summary>
    ///  Shows or hides the soft keyboard to match <see cref="WantsSoftKeyboard"/>. Coalesced: when the focus moves from
    ///  a text box to another one, the keyboard is hidden and shown again in the same turn, which is not applied.
    ///  Like Android text fields, a text box that gets the focus without a user action (the first control of a form
    ///  that opens) does not open the keyboard: tapping it does (<see cref="OnUserTap"/>).
    /// </summary>
    internal void UpdateTextInput()
    {
        if (_textInputUpdatePosted)
        {
            return;
        }

        _textInputUpdatePosted = true;
        View.Post(() =>
        {
            _textInputUpdatePosted = false;
            bool wanted = WantsSoftKeyboard;
            if (wanted == _keyboardRequested)
            {
                // Another text box with other keyboard options got the focus: the IME starts a new input session.
                if (wanted && AppliedTextInputOptions is { } applied && applied != TextInputOptions)
                {
                    View.SetSoftKeyboard(true, restart: true);
                }

                return;
            }

            if (wanted && Environment.TickCount64 - _lastUserInput > UserFocusDelayMs)
            {
                return;
            }

            _keyboardRequested = wanted;
            View.SetSoftKeyboard(wanted, restart: true);
        });
    }

    /// <summary>
    ///  The user tapped at <paramref name="screen"/>: if the tap is on the text editor that has (or just got) the focus,
    ///  the keyboard opens, again if the user had closed it. Taps elsewhere (a menu item, a button) leave it alone.
    /// </summary>
    private void OnUserTap(AndroidWindow window, Point screen)
    {
        _lastUserInput = Environment.TickCount64;
        View.Post(() => Post(() =>
        {
            Control? focused = NTWindowManager.FocusedControl;
            if (!WantsSoftKeyboard || focused is null || window.TopLevel is not { } top
                || top.HitTest(Local(window, screen), out _) is not { } hit
                || (hit != focused && !focused.Contains(hit)))
            {
                return;
            }

            View.Post(() =>
            {
                bool restart = !_keyboardRequested;
                _keyboardRequested = true;
                View.SetSoftKeyboard(true, restart);
            });
        }));
    }

    private long _lastUserInput;

    /// <summary>A key from the view (hardware keyboard, or a key event sent by the soft keyboard).</summary>
    internal bool OnKey(AKeyEvent e, bool down)
    {
        if (e.KeyCode is AKeycode.Back or AKeycode.Home or AKeycode.AppSwitch or AKeycode.VolumeUp or AKeycode.VolumeDown or AKeycode.VolumeMute or AKeycode.Power)
        {
            return false;
        }

        Keys key = MapKey(e.KeyCode);
        Keys modifiers = MapModifiers(e.MetaState);
        string? text = null;
        if (down)
        {
            // ACTION_MULTIPLE with KEYCODE_UNKNOWN carries a string (input text from some keyboards).
            if (e.Action == global::Android.Views.KeyEventActions.Multiple && e.KeyCode == AKeycode.Unknown)
            {
                text = e.Characters;
            }
            else if ((modifiers & (Keys.Control | Keys.Alt)) == 0)
            {
                int unicode = e.GetUnicodeChar(e.MetaState);
                if (unicode > 0 && (unicode & global::Android.Views.KeyCharacterMap.CombiningAccent) == 0 && !char.IsControl((char)unicode))
                {
                    text = char.ConvertFromUtf32(unicode);
                }
            }
        }

        if (key == Keys.None && text is null)
        {
            return false;
        }

        bool repeat = e.RepeatCount > 0;
        _lastUserInput = Environment.TickCount64;
        Post(() =>
        {
            AndroidWindow? window = KeyboardWindow;
            if (window is null)
            {
                return;
            }

            _modifiers = modifiers & ~(Keys.KeyCode);
            try
            {
                if (key != Keys.None)
                {
                    if (down)
                    {
                        window.Sink.OnKeyDown(key | modifiers, repeat);
                    }
                    else
                    {
                        window.Sink.OnKeyUp(key | modifiers);
                    }
                }

                if (text is not null)
                {
                    window.Sink.OnTextInput(text);
                }
            }
            finally
            {
                _modifiers = Keys.None;
            }
        });
        return true;
    }

    /// <summary>Text committed by the soft keyboard (or the end of a composition).</summary>
    internal void OnCommitText(string text)
    {
        Post(() =>
        {
            if (KeyboardWindow is not { } window)
            {
                return;
            }

            window.Sink.OnTextComposition(string.Empty, 0, 0);
            if (text.Length > 0)
            {
                // A new line from the soft keyboard is the Enter key (it confirms dialogs, inserts a line in multiline boxes).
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
            }
        });
    }

    /// <summary>The composition (text being composed by the soft keyboard: a word with suggestions, CJK input...).</summary>
    internal void OnComposingText(string text)
    {
        Post(() => KeyboardWindow?.Sink.OnTextComposition(text, text.Length, 0));
    }

    /// <summary>Sends <paramref name="key"/> <paramref name="count"/> times (backspaces of the soft keyboard).</summary>
    internal void SendKey(Keys key, int count = 1)
    {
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
    ///  The editor action of the soft keyboard (<see cref="TextBoxBase.ReturnKey"/>): Next moves to the next control
    ///  (Tab), the others press Enter; Done also hides the keyboard.
    /// </summary>
    internal void OnEditorAction(global::Android.Views.InputMethods.ImeAction action)
    {
        // A user action: the text box that gets the focus (Next) keeps the keyboard open.
        _lastUserInput = Environment.TickCount64;
        if (action == global::Android.Views.InputMethods.ImeAction.Next)
        {
            SendKey(Keys.Tab);
            return;
        }

        SendKey(Keys.Return);
        if (action == global::Android.Views.InputMethods.ImeAction.Done)
        {
            View.Post(() =>
            {
                _keyboardRequested = false;
                View.SetSoftKeyboard(false, restart: false);
            });
        }
    }

    private static Keys MapModifiers(AMetaStates meta)
    {
        Keys keys = Keys.None;
        if ((meta & AMetaStates.ShiftOn) != 0)
        {
            keys |= Keys.Shift;
        }

        if ((meta & AMetaStates.CtrlOn) != 0)
        {
            keys |= Keys.Control;
        }

        if ((meta & AMetaStates.AltOn) != 0)
        {
            keys |= Keys.Alt;
        }

        return keys;
    }

    /// <summary>Android key codes to Windows virtual keys.</summary>
    internal static Keys MapKey(AKeycode code)
    {
        if (code is >= AKeycode.A and <= AKeycode.Z)
        {
            return Keys.A + (code - AKeycode.A);
        }

        if (code is >= AKeycode.Num0 and <= AKeycode.Num9)
        {
            return Keys.D0 + (code - AKeycode.Num0);
        }

        if (code is >= AKeycode.Numpad0 and <= AKeycode.Numpad9)
        {
            return Keys.NumPad0 + (code - AKeycode.Numpad0);
        }

        if (code is >= AKeycode.F1 and <= AKeycode.F12)
        {
            return Keys.F1 + (code - AKeycode.F1);
        }

        return code switch
        {
            AKeycode.Del => Keys.Back,
            AKeycode.ForwardDel => Keys.Delete,
            AKeycode.Enter or AKeycode.NumpadEnter or AKeycode.DpadCenter => Keys.Return,
            AKeycode.Tab => Keys.Tab,
            AKeycode.Escape => Keys.Escape,
            AKeycode.Space => Keys.Space,
            AKeycode.DpadLeft => Keys.Left,
            AKeycode.DpadRight => Keys.Right,
            AKeycode.DpadUp => Keys.Up,
            AKeycode.DpadDown => Keys.Down,
            AKeycode.MoveHome => Keys.Home,
            AKeycode.MoveEnd => Keys.End,
            AKeycode.PageUp => Keys.PageUp,
            AKeycode.PageDown => Keys.PageDown,
            AKeycode.Insert => Keys.Insert,
            AKeycode.ShiftLeft => Keys.ShiftKey,
            AKeycode.ShiftRight => Keys.ShiftKey,
            AKeycode.CtrlLeft or AKeycode.CtrlRight => Keys.ControlKey,
            AKeycode.AltLeft or AKeycode.AltRight => Keys.Menu,
            AKeycode.Menu => Keys.Apps,
            AKeycode.Comma => Keys.Oemcomma,
            AKeycode.Period => Keys.OemPeriod,
            AKeycode.Minus => Keys.OemMinus,
            AKeycode.Plus or AKeycode.Equals => Keys.Oemplus,
            AKeycode.Semicolon => Keys.OemSemicolon,
            AKeycode.Slash => Keys.OemQuestion,
            AKeycode.Grave => Keys.Oemtilde,
            AKeycode.LeftBracket => Keys.OemOpenBrackets,
            AKeycode.RightBracket => Keys.OemCloseBrackets,
            AKeycode.Backslash => Keys.OemPipe,
            AKeycode.Apostrophe => Keys.OemQuotes,
            AKeycode.NumpadAdd => Keys.Add,
            AKeycode.NumpadSubtract => Keys.Subtract,
            AKeycode.NumpadMultiply => Keys.Multiply,
            AKeycode.NumpadDivide => Keys.Divide,
            AKeycode.NumpadDot => Keys.Decimal,
            _ => Keys.None,
        };
    }
}
