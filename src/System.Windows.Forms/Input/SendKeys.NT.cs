// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Provides methods for sending keystrokes to an application.
/// </summary>
/// <remarks>
///  <para>
///   The Windows Forms syntax is supported: <c>+</c> (Shift), <c>^</c> (Ctrl) and <c>%</c> (Alt) apply to the next key
///   or to a parenthesized group, <c>~</c> is Enter, <c>{KEY}</c> and <c>{KEY n}</c> name special keys (ENTER, TAB, F1,
///   ...) or escape the special characters, <c>{x n}</c> repeats a character.
///  </para>
///  <para>
///   WinForms-NT has no system input queue: the keys are delivered to the active window of this application, through
///   the same path as the platform's keyboard input (key down, character, key up), so filters, ProcessCmdKey,
///   mnemonics, KeyDown/KeyPress/KeyUp and the controls' editing all see them. Keys cannot be sent to other
///   applications.
///  </para>
/// </remarks>
public partial class SendKeys
{
    private static readonly (string Keyword, Keys Key)[] s_keywords =
    [
        ("ENTER", Keys.Return), ("TAB", Keys.Tab), ("ESC", Keys.Escape), ("ESCAPE", Keys.Escape), ("HOME", Keys.Home),
        ("END", Keys.End), ("LEFT", Keys.Left), ("RIGHT", Keys.Right), ("UP", Keys.Up), ("DOWN", Keys.Down),
        ("PGUP", Keys.Prior), ("PGDN", Keys.Next), ("NUMLOCK", Keys.NumLock), ("SCROLLLOCK", Keys.Scroll),
        ("PRTSC", Keys.PrintScreen), ("BREAK", Keys.Cancel), ("BACKSPACE", Keys.Back), ("BKSP", Keys.Back),
        ("BS", Keys.Back), ("CLEAR", Keys.Clear), ("CAPSLOCK", Keys.Capital), ("INS", Keys.Insert),
        ("INSERT", Keys.Insert), ("DEL", Keys.Delete), ("DELETE", Keys.Delete), ("HELP", Keys.Help),
        ("F1", Keys.F1), ("F2", Keys.F2), ("F3", Keys.F3), ("F4", Keys.F4), ("F5", Keys.F5), ("F6", Keys.F6),
        ("F7", Keys.F7), ("F8", Keys.F8), ("F9", Keys.F9), ("F10", Keys.F10), ("F11", Keys.F11), ("F12", Keys.F12),
        ("F13", Keys.F13), ("F14", Keys.F14), ("F15", Keys.F15), ("F16", Keys.F16), ("MULTIPLY", Keys.Multiply),
        ("ADD", Keys.Add), ("SUBTRACT", Keys.Subtract), ("DIVIDE", Keys.Divide),
    ];

    // A parsed keystroke: a key (with modifiers) and the character it types, if any.
    private readonly record struct Stroke(Keys KeyData, string? Text);

    private static readonly Queue<Stroke> s_pending = new();

    /// <summary>The modifier keys held down by the keystroke being delivered (they are part of <see cref="Control.ModifierKeys"/>).</summary>
    internal static Keys PressedModifiers { get; private set; }

    private SendKeys()
    {
    }

    /// <summary>Sends keystrokes to the active application, asynchronously (they are processed by the message loop).</summary>
    public static void Send(string keys)
    {
        List<Stroke> strokes = Parse(keys);
        lock (s_pending)
        {
            foreach (Stroke stroke in strokes)
            {
                s_pending.Enqueue(stroke);
            }
        }

        NTDispatcher.Post(DeliverPending);
    }

    /// <summary>Sends keystrokes to the active application and waits for them to be processed.</summary>
    public static void SendWait(string keys)
    {
        List<Stroke> strokes = Parse(keys);
        lock (s_pending)
        {
            foreach (Stroke stroke in strokes)
            {
                s_pending.Enqueue(stroke);
            }
        }

        DeliverPending();
        Flush();
    }

    /// <summary>Processes all the pending messages, including the keystrokes sent with <see cref="Send"/>.</summary>
    public static void Flush()
    {
        DeliverPending();
        Application.NTDoEvents();
    }

    private static void DeliverPending()
    {
        while (true)
        {
            Stroke stroke;
            lock (s_pending)
            {
                if (!s_pending.TryDequeue(out stroke))
                {
                    return;
                }
            }

            IPlatformWindowSink? sink = NTWindowManager.KeyboardPopup ?? NTWindowManager.ActiveWindow;
            if (sink is null)
            {
                continue;
            }

            PressedModifiers = stroke.KeyData & Keys.Modifiers;
            try
            {
                sink.OnKeyDown(stroke.KeyData, repeat: false);
                if (stroke.Text is not null)
                {
                    sink.OnTextInput(stroke.Text);
                }

                sink.OnKeyUp(stroke.KeyData);
            }
            finally
            {
                PressedModifiers = Keys.None;
            }
        }
    }

    private static List<Stroke> Parse(string keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        List<Stroke> result = [];
        Keys modifiers = Keys.None;
        Stack<Keys> groups = new();
        int i = 0;
        while (i < keys.Length)
        {
            char c = keys[i];
            switch (c)
            {
                case '+':
                    modifiers |= Keys.Shift;
                    i++;
                    continue;
                case '^':
                    modifiers |= Keys.Control;
                    i++;
                    continue;
                case '%':
                    modifiers |= Keys.Alt;
                    i++;
                    continue;
                case '(':
                    groups.Push(modifiers);
                    modifiers = Keys.None;
                    i++;
                    continue;
                case ')':
                    if (groups.Count == 0)
                    {
                        throw new ArgumentException(string.Format(SR.InvalidSendKeysString, keys));
                    }

                    groups.Pop();
                    modifiers = Keys.None;
                    i++;
                    continue;
                case '~':
                    AddKey(result, Keys.Return, GroupModifiers(groups) | modifiers, 1);
                    modifiers = Keys.None;
                    i++;
                    continue;
                case '{':
                    int end = keys.IndexOf('}', i + 2);
                    if (end < 0)
                    {
                        throw new ArgumentException(string.Format(SR.InvalidSendKeysString, keys));
                    }

                    // "{}}" is a literal brace.
                    if (end == i + 1 && keys.Length > i + 2 && keys[i + 2] == '}')
                    {
                        end = i + 2;
                    }

                    string token = keys[(i + 1)..end];
                    int repeat = 1;
                    int space = token.LastIndexOf(' ');
                    if (space > 0 && int.TryParse(token[(space + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    {
                        repeat = n;
                        token = token[..space];
                    }

                    Keys all = GroupModifiers(groups) | modifiers;
                    if (token.Length == 1)
                    {
                        AddChar(result, token[0], all, repeat);
                    }
                    else if (Array.FindIndex(s_keywords, k => string.Equals(k.Keyword, token, StringComparison.OrdinalIgnoreCase)) is int k and >= 0)
                    {
                        AddKey(result, s_keywords[k].Key, all, repeat);
                    }
                    else
                    {
                        throw new ArgumentException(string.Format(SR.InvalidSendKeysKeyword, token));
                    }

                    modifiers = Keys.None;
                    i = end + 1;
                    continue;
                case '}':
                    throw new ArgumentException(string.Format(SR.InvalidSendKeysString, keys));
                default:
                    AddChar(result, c, GroupModifiers(groups) | modifiers, 1);
                    modifiers = Keys.None;
                    i++;
                    continue;
            }
        }

        if (groups.Count != 0)
        {
            throw new ArgumentException(string.Format(SR.InvalidSendKeysString, keys));
        }

        return result;
    }

    private static Keys GroupModifiers(Stack<Keys> groups)
    {
        Keys all = Keys.None;
        foreach (Keys g in groups)
        {
            all |= g;
        }

        return all;
    }

    private static void AddKey(List<Stroke> result, Keys key, Keys modifiers, int repeat)
    {
        // Like the platform input, keys without a printable character (Enter, Tab, Backspace, Escape...) produce no text
        // input: the keyboard pipeline derives their KeyPress from the key itself.
        string? text = null;

        for (int r = 0; r < repeat; r++)
        {
            result.Add(new Stroke(key | modifiers, text));
        }
    }

    private static void AddChar(List<Stroke> result, char c, Keys modifiers, int repeat)
    {
        Keys key = KeyOf(c, out bool shifted);
        if (shifted)
        {
            modifiers |= Keys.Shift;
        }

        string? text = (modifiers & (Keys.Control | Keys.Alt)) != 0 || char.IsControl(c) ? null : TextOf(c, modifiers);
        for (int r = 0; r < repeat; r++)
        {
            result.Add(new Stroke(key | modifiers, text));
        }
    }

    private static string TextOf(char c, Keys modifiers)
        => char.IsLetter(c) && (modifiers & Keys.Shift) != 0 ? char.ToUpperInvariant(c).ToString() : c.ToString();

    // The virtual key of a character on a US keyboard layout (VkKeyScan).
    private static Keys KeyOf(char c, out bool shifted)
    {
        shifted = false;
        if (c is >= 'a' and <= 'z')
        {
            return Keys.A + (c - 'a');
        }

        if (c is >= 'A' and <= 'Z')
        {
            shifted = true;
            return Keys.A + (c - 'A');
        }

        if (c is >= '0' and <= '9')
        {
            return Keys.D0 + (c - '0');
        }

        const string ShiftedDigits = ")!@#$%^&*(";
        int digit = ShiftedDigits.IndexOf(c);
        if (digit >= 0)
        {
            shifted = true;
            return Keys.D0 + digit;
        }

        switch (c)
        {
            case ' ': return Keys.Space;
            case '\r' or '\n': return Keys.Return;
            case '\t': return Keys.Tab;
            case '-': return Keys.OemMinus;
            case '_': shifted = true; return Keys.OemMinus;
            case '=': return Keys.Oemplus;
            case '+': shifted = true; return Keys.Oemplus;
            case '[': return Keys.OemOpenBrackets;
            case '{': shifted = true; return Keys.OemOpenBrackets;
            case ']': return Keys.OemCloseBrackets;
            case '}': shifted = true; return Keys.OemCloseBrackets;
            case '\\': return Keys.OemPipe;
            case '|': shifted = true; return Keys.OemPipe;
            case ';': return Keys.OemSemicolon;
            case ':': shifted = true; return Keys.OemSemicolon;
            case '\'': return Keys.OemQuotes;
            case '"': shifted = true; return Keys.OemQuotes;
            case ',': return Keys.Oemcomma;
            case '<': shifted = true; return Keys.Oemcomma;
            case '.': return Keys.OemPeriod;
            case '>': shifted = true; return Keys.OemPeriod;
            case '/': return Keys.OemQuestion;
            case '?': shifted = true; return Keys.OemQuestion;
            case '`': return Keys.Oemtilde;
            case '~': shifted = true; return Keys.Oemtilde;
            default: return Keys.None; // Other characters: typed as text only.
        }
    }
}
