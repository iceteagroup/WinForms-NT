// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using ABaseInputConnection = Android.Views.InputMethods.BaseInputConnection;
using AImeAction = Android.Views.InputMethods.ImeAction;
using AKeyEvent = Android.Views.KeyEvent;
using ICharSequence = Java.Lang.ICharSequence;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  The connection between the soft keyboard (IME) and WinForms-NT. The IME edits a scratch buffer: committed text is
///  sent to the focused control as text input and the buffer is emptied, the composing text is sent as an IME
///  composition (shown underlined by the WinForms text editor), deletions become Backspace/Delete keys. The same
///  approach as the SDL backend on Android.
/// </summary>
internal sealed class WinFormsInputConnection : ABaseInputConnection
{
    private readonly AndroidPlatform _platform;

    internal WinFormsInputConnection(WinFormsView view, AndroidPlatform platform)
        : base(view, fullEditor: true)
    {
        _platform = platform;
    }

    public override bool CommitText(ICharSequence? text, int newCursorPosition)
    {
        string value = text?.ToString() ?? string.Empty;
        _platform.OnCommitText(value);
        ClearBuffer();
        return true;
    }

    public override bool SetComposingText(ICharSequence? text, int newCursorPosition)
    {
        bool result = base.SetComposingText(text, newCursorPosition);
        _platform.OnComposingText(text?.ToString() ?? string.Empty);
        return result;
    }

    public override bool FinishComposingText()
    {
        // The composing text becomes committed text.
        string composing = Editable?.ToString() ?? string.Empty;
        base.FinishComposingText();
        if (composing.Length > 0)
        {
            _platform.OnCommitText(composing);
        }
        else
        {
            _platform.OnComposingText(string.Empty);
        }

        ClearBuffer();
        return true;
    }

    /// <summary>Whether the keyboard is composing text (the scratch buffer holds it).</summary>
    internal bool HasComposingText => Editable is { } editable && editable.Length() > 0;

    public override bool DeleteSurroundingText(int beforeLength, int afterLength)
    {
        // The scratch buffer is empty outside of a composition: what the IME deletes is in the WinForms control.
        if (beforeLength > 0)
        {
            _platform.SendKey(Keys.Back, beforeLength);
        }

        if (afterLength > 0)
        {
            _platform.SendKey(Keys.Delete, afterLength);
        }

        return true;
    }

    public override bool SendKeyEvent(AKeyEvent? e)
    {
        // Delete and Enter of the soft keyboard (and of `adb shell input keyevent`): handled by the view's key events.
        return e is not null && (_platform.OnKey(e, e.Action != global::Android.Views.KeyEventActions.Up) || base.SendKeyEvent(e));
    }

    public override bool PerformEditorAction(AImeAction editorAction)
    {
        _platform.OnEditorAction(editorAction);
        return true;
    }

    private void ClearBuffer()
    {
        var editable = Editable;
        if (editable is not null && editable.Length() > 0)
        {
            editable.Clear();
        }
    }
}
