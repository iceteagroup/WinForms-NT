// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A platform with a PRIMARY selection (X11, and SDL3 on X11 or Wayland): the text selected last, which other
///  applications paste with the middle mouse button.
/// </summary>
internal interface IPlatformPrimarySelection
{
    /// <summary>Whether the desktop has a PRIMARY selection (SDL3: only on Linux, with the x11 or wayland driver).</summary>
    bool HasPrimarySelection { get; }

    /// <summary>The text of the PRIMARY selection, or <see langword="null"/>.</summary>
    string? GetPrimarySelectionText();

    /// <summary>Makes <paramref name="text"/> the PRIMARY selection (<see langword="null"/> gives it up).</summary>
    void SetPrimarySelectionText(string? text);
}

/// <summary>
///  The PRIMARY selection of the text boxes (<see cref="TextBoxBase"/>, the edit field of <see cref="ComboBox"/>), as GTK
///  entries do it: a focused text box owns PRIMARY with its selected text whenever the selection changes (once at the end
///  of a mouse selection; never for a password), and a middle click pastes PRIMARY at the click point (the text box
///  takes the focus; a click inside the selection replaces it; read-only text boxes beep and keep their text).
/// </summary>
internal static class NTPrimarySelection
{
    /// <summary>The platform's PRIMARY selection, or <see langword="null"/> where there is none (Windows, macOS, mobile).</summary>
    internal static IPlatformPrimarySelection? Platform
        => NTPlatform.IsInitialized && NTPlatform.Current is IPlatformPrimarySelection { HasPrimarySelection: true } primary ? primary : null;

    /// <summary>The selection of a text engine changed: owns PRIMARY with the selected text (deferred while the mouse selects).</summary>
    internal static void OnSelectionChanged(NTTextEngine engine, bool focused)
    {
        if (!focused || Platform is null)
        {
            return;
        }

        if (engine.IsMouseSelecting)
        {
            engine.PrimarySelectionPending = true;
            return;
        }

        Publish(engine);
    }

    /// <summary>The mouse selection ended: owns PRIMARY with the text it selected.</summary>
    internal static void OnMouseSelectionEnded(NTTextEngine engine)
    {
        if (engine.PrimarySelectionPending)
        {
            engine.PrimarySelectionPending = false;
            Publish(engine);
        }
    }

    private static void Publish(NTTextEngine engine)
    {
        engine.PrimarySelectionPending = false;
        if (engine.PrimarySelectionText is { Length: > 0 } text && Platform is { } primary)
        {
            try
            {
                primary.SetPrimarySelectionText(text);
            }
            catch (Exception e) when (!e.IsCriticalException())
            {
                // The selection is a convenience: a failing X connection must not break typing.
            }
        }
    }

    /// <summary>
    ///  A middle click at <paramref name="location"/>: pastes PRIMARY there with <paramref name="paste"/>. Returns whether
    ///  the platform has a PRIMARY selection (the click was a paste request). <paramref name="wasFocused"/>: whether the
    ///  text box had the focus before the click (otherwise its old selection is not replaced).
    /// </summary>
    internal static bool HandleMiddleClick(NTTextEngine engine, Point location, bool readOnly, bool wasFocused, Action<string> paste)
    {
        if (Platform is not { } primary)
        {
            return false;
        }

        if (readOnly)
        {
            // GTK rings the error bell and leaves the caret.
            NTPlatform.Current.Beep();
            return true;
        }

        string? text;
        try
        {
            // Read before the caret moves: the text may be this text box's own selection.
            text = primary.GetPrimarySelectionText();
        }
        catch (Exception e) when (!e.IsCriticalException())
        {
            text = null;
        }

        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        engine.EndComposition();
        int index = engine.GetIndexFromPosition(location);
        if (!wasFocused || engine.SelectionLength == 0 || index < engine.SelectionStart || index > engine.SelectionEnd)
        {
            // A click outside the selection inserts at the click point (GTK); inside, the pasted text replaces it.
            engine.Select(index, index);
        }

        engine.BreakUndoMerge();
        paste(text);
        engine.BreakUndoMerge();
        engine.EnsureCaretVisible();
        return true;
    }
}
