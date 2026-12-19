// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Controls the IME (input method editor) context of a window.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT has no Windows IME contexts: text composition comes from the platform (SDL text input with its
///   candidate window). This class keeps the open status and the mode requested for each control identifier, so that
///   code which sets and reads them round-trips; the platform input method is not switched.
///  </para>
/// </remarks>
public static class ImeContext
{
    private sealed class State
    {
        public bool Enabled = true;
        public bool Open;
        public ImeMode Mode = ImeMode.NoControl;
    }

    private static readonly Dictionary<nint, State> s_states = [];

    private static State Get(nint handle)
    {
        lock (s_states)
        {
            if (!s_states.TryGetValue(handle, out State? state))
            {
                s_states[handle] = state = new State();
            }

            return state;
        }
    }

    /// <summary>Disables the IME of the given control.</summary>
    public static void Disable(IntPtr handle)
    {
        State state = Get(handle);
        state.Enabled = false;
        state.Open = false;
    }

    /// <summary>Enables the IME of the given control.</summary>
    public static void Enable(IntPtr handle) => Get(handle).Enabled = true;

    /// <summary>Gets the IME mode of the given control: the last mode set, or <see cref="ImeMode.Inherit"/>.</summary>
    public static ImeMode GetImeMode(IntPtr handle)
    {
        State state = Get(handle);
        if (!state.Enabled)
        {
            return ImeMode.Disable;
        }

        return state.Mode == ImeMode.NoControl ? ImeMode.Inherit : state.Mode;
    }

    /// <summary>Whether the IME of the given control is open.</summary>
    public static bool IsOpen(IntPtr handle) => Get(handle).Open;

    /// <summary>Sets the IME mode of the given control.</summary>
    public static void SetImeStatus(ImeMode imeMode, IntPtr handle)
    {
        if (imeMode is ImeMode.Inherit or ImeMode.NoControl)
        {
            return;
        }

        State state = Get(handle);
        switch (imeMode)
        {
            case ImeMode.Disable:
                Disable(handle);
                return;
            case ImeMode.Off or ImeMode.Close:
                state.Open = false;
                break;
            default:
                state.Enabled = true;
                state.Open = true;
                break;
        }

        state.Mode = imeMode;
    }

    /// <summary>Opens or closes the IME of the given control.</summary>
    public static void SetOpenStatus(bool open, IntPtr handle) => Get(handle).Open = open;
}

/// <summary>
///  Provides information about the IME conversion modes (how the IME interprets input) of the IME modes.
/// </summary>
public readonly struct ImeModeConversion
{
    // IME_CONVERSION_MODE values.
    private const int Native = 0x0001;
    private const int Katakana = 0x0002;
    private const int FullShape = 0x0008;

    private static volatile Dictionary<ImeMode, ImeModeConversion>? s_imeModeConversionBits;

    internal int SetBits { get; init; }

    internal int ClearBits { get; init; }

    /// <summary>The IME modes and the conversion flags they set and clear.</summary>
    public static Dictionary<ImeMode, ImeModeConversion> ImeModeConversionBits => s_imeModeConversionBits ??= new(7)
    {
        { ImeMode.Hiragana, new() { SetBits = FullShape | Native, ClearBits = Katakana } },
        { ImeMode.Katakana, new() { SetBits = FullShape | Katakana | Native, ClearBits = 0 } },
        { ImeMode.KatakanaHalf, new() { SetBits = Katakana | Native, ClearBits = FullShape } },
        { ImeMode.AlphaFull, new() { SetBits = FullShape, ClearBits = Katakana | Native } },
        { ImeMode.Alpha, new() { SetBits = 0, ClearBits = FullShape | Katakana | Native } },
        { ImeMode.HangulFull, new() { SetBits = FullShape | Native, ClearBits = 0 } },
        { ImeMode.Hangul, new() { SetBits = Native, ClearBits = FullShape } },
        { ImeMode.OnHalf, new() { SetBits = Native, ClearBits = Katakana | FullShape } },
    };

    /// <summary>Whether the current input language has an IME mode table (Chinese, Japanese, Korean).</summary>
    public static bool IsCurrentConversionTableSupported
    {
        get
        {
            int lcid = (int)(InputLanguage.CurrentInputLanguage.Handle & 0xFFFF);
            return lcid is 0x0404 or 0x0804 or 0x0c04 or 0x1004 or 0x1404 or 0x0412 or 0x0812 or 0x0411;
        }
    }
}
