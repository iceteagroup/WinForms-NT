// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using ACanvas = Android.Graphics.Canvas;
using AContext = Android.Content.Context;
using AEditorInfo = Android.Views.InputMethods.EditorInfo;
using AImeFlags = Android.Views.InputMethods.ImeFlags;
using AInputConnection = Android.Views.InputMethods.IInputConnection;
using AInputMethodManager = Android.Views.InputMethods.InputMethodManager;
using AImeAction = Android.Views.InputMethods.ImeAction;
using AInputTypes = Android.Text.InputTypes;
using AKeycode = Android.Views.Keycode;
using AKeyEvent = Android.Views.KeyEvent;
using ARect = Android.Graphics.Rect;
using AView = Android.Views.View;
using AViewTreeObserver = Android.Views.ViewTreeObserver;
using MotionEvent = Android.Views.MotionEvent;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  The view that shows the WinForms-NT windows (created by <see cref="WinFormsActivity"/>): it draws their surfaces,
///  forwards touch and key events, is the text editor the soft keyboard talks to while a WinForms text box has the
///  focus, and measures the part of the screen the soft keyboard covers.
/// </summary>
public sealed class WinFormsView : AView
{
    private readonly ARect _visibleFrame = new();
    private readonly int[] _location = new int[2];
    private bool _editing;
    private WinFormsInputConnection? _connection;

    /// <summary>Creates the view.</summary>
    public WinFormsView(AContext context)
        : base(context)
    {
        Focusable = true;
        FocusableInTouchMode = true;
        ViewTreeObserver!.GlobalLayout += OnGlobalLayout;
    }

    internal AndroidPlatform? Platform { get; set; }

    /// <summary>Raised once the view has a size, then on every size change.</summary>
    public event Action? SizeChanged;

    /// <inheritdoc/>
    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        Platform?.OnViewSizeChanged(w, h);
        SizeChanged?.Invoke();
    }

    /// <inheritdoc/>
    protected override void OnDraw(ACanvas canvas) => Platform?.Draw(canvas);

    /// <inheritdoc/>
    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || Platform is null)
        {
            return false;
        }

        Platform.OnTouch(e);
        return true;
    }

    /// <summary>The virtual views of the WinForms elements, for TalkBack and the other accessibility services.</summary>
    public override global::Android.Views.Accessibility.AccessibilityNodeProvider? AccessibilityNodeProvider
        => Platform?.AccessibilityProvider ?? base.AccessibilityNodeProvider;

    /// <summary>Touch exploration (TalkBack): the element under the finger is announced.</summary>
    protected override bool DispatchHoverEvent(MotionEvent? e)
        => (e is not null && Platform?.AccessibilityProvider.OnHover(e) == true) || base.DispatchHoverEvent(e);

    /// <inheritdoc/>
    public override bool OnKeyDown(AKeycode keyCode, AKeyEvent? e)
        => (e is not null && Platform?.OnKey(e, down: true) == true) || base.OnKeyDown(keyCode, e);

    /// <inheritdoc/>
    public override bool OnKeyUp(AKeycode keyCode, AKeyEvent? e)
        => (e is not null && Platform?.OnKey(e, down: false) == true) || base.OnKeyUp(keyCode, e);

    /// <inheritdoc/>
    public override bool OnKeyMultiple(AKeycode keyCode, int repeatCount, AKeyEvent? e)
        => (e is not null && Platform?.OnKey(e, down: true) == true) || base.OnKeyMultiple(keyCode, repeatCount, e);

    // ---------------------------------------------------------------------------------------------------------
    // Soft keyboard
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The view is a text editor while a WinForms control that edits text has the focus.</summary>
    public override bool OnCheckIsTextEditor() => _editing;

    /// <inheritdoc/>
    public override AInputConnection? OnCreateInputConnection(AEditorInfo? outAttrs)
    {
        if (outAttrs is null || Platform is null)
        {
            return null;
        }

        // The keyboard the focused control wants (TextBoxBase.KeyboardType, ReturnKey...). The view does not
        // mirror the WinForms text (the IME edits a scratch buffer that is emptied as text is committed): no
        // suggestions/auto-correction unless the control asks for them.
        PlatformTextInputOptions options = Platform.TextInputOptions;
        Platform.AppliedTextInputOptions = options;
        (outAttrs.InputType, outAttrs.ImeOptions) = MapInputOptions(options);
        ApplyAutofillHint(options.AutofillHint);
        _connection = new WinFormsInputConnection(this, Platform);
        return _connection;
    }

    /// <summary>
    ///  Commits the text the keyboard is composing (ImmNotifyIME CPS_COMPLETE) and starts a new input session, so that
    ///  the keyboard forgets its composition. Main thread.
    /// </summary>
    internal void CompleteComposition()
    {
        if (_connection is not { HasComposingText: true } connection)
        {
            return;
        }

        connection.FinishComposingText();
        if (Context?.GetSystemService(AContext.InputMethodService) is AInputMethodManager imm)
        {
            imm.RestartInput(this);
        }
    }

    /// <summary>The Android input type and IME options of a text editor.</summary>
    internal static (AInputTypes InputType, AImeFlags ImeOptions) MapInputOptions(PlatformTextInputOptions options)
    {
        AInputTypes type;
        AImeAction action;
        switch (options.KeyboardType)
        {
            case SoftKeyboardType.Number:
            case SoftKeyboardType.Decimal:
                type = AInputTypes.ClassNumber;
                if (options.KeyboardType == SoftKeyboardType.Decimal)
                {
                    type |= AInputTypes.NumberFlagDecimal;
                }

                if (options.Signed)
                {
                    type |= AInputTypes.NumberFlagSigned;
                }

                break;
            case SoftKeyboardType.Phone:
                type = AInputTypes.ClassPhone;
                break;
            case SoftKeyboardType.Email:
                type = AInputTypes.ClassText | AInputTypes.TextVariationEmailAddress | AInputTypes.TextFlagNoSuggestions;
                break;
            case SoftKeyboardType.Url:
                type = AInputTypes.ClassText | AInputTypes.TextVariationUri | AInputTypes.TextFlagNoSuggestions;
                break;
            case SoftKeyboardType.Password:
                type = AInputTypes.ClassText | AInputTypes.TextVariationPassword | AInputTypes.TextFlagNoSuggestions;
                break;
            default:
                type = AInputTypes.ClassText | (options.AutoCorrect ? AInputTypes.TextFlagAutoCorrect : AInputTypes.TextFlagNoSuggestions);
                type |= options.Capitalization switch
                {
                    SoftKeyboardCapitalization.Sentences => AInputTypes.TextFlagCapSentences,
                    SoftKeyboardCapitalization.Words => AInputTypes.TextFlagCapWords,
                    SoftKeyboardCapitalization.Characters => AInputTypes.TextFlagCapCharacters,
                    _ => 0,
                };
                break;
        }

        AImeFlags flags = AImeFlags.NoExtractUi | AImeFlags.NoFullscreen;
        if (options.Multiline && options.ReturnKey == SoftKeyboardReturnKey.Default)
        {
            // The Enter key inserts a new line.
            type |= AInputTypes.TextFlagMultiLine;
            return (type, flags | AImeFlags.NoEnterAction | (AImeFlags)AImeAction.None);
        }

        action = options.ReturnKey switch
        {
            SoftKeyboardReturnKey.Next => AImeAction.Next,
            SoftKeyboardReturnKey.Go => AImeAction.Go,
            SoftKeyboardReturnKey.Search => AImeAction.Search,
            SoftKeyboardReturnKey.Send => AImeAction.Send,
            SoftKeyboardReturnKey.Done => AImeAction.Done,
            _ => options.KeyboardType == SoftKeyboardType.Search ? AImeAction.Search : AImeAction.Done,
        };
        return (type, flags | (AImeFlags)action);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Autofill (Android 8+): the view takes the hint of the focused text box; filled values replace its text.
    // ---------------------------------------------------------------------------------------------------------

    private void ApplyAutofillHint(AutofillHint hint)
    {
        if (global::Android.OS.Build.VERSION.SdkInt < global::Android.OS.BuildVersionCodes.O)
        {
            return;
        }

        string? value = AutofillHintValue(hint);
        if (value is null)
        {
            ImportantForAutofill = global::Android.Views.ImportantForAutofill.No;
            return;
        }

        ImportantForAutofill = global::Android.Views.ImportantForAutofill.Yes;
        SetAutofillHints(value);
        if (Context?.GetSystemService(Java.Lang.Class.FromType(typeof(global::Android.Views.Autofill.AutofillManager))) is global::Android.Views.Autofill.AutofillManager manager)
        {
            manager.NotifyViewEntered(this);
        }
    }

    /// <summary>The Android autofill hint (<c>View.AUTOFILL_HINT_*</c>, AndroidX <c>HintConstants</c>) of a hint.</summary>
    internal static string? AutofillHintValue(AutofillHint hint) => hint switch
    {
        AutofillHint.Username => "username",
        AutofillHint.Password => "password",
        AutofillHint.NewPassword => "newPassword",
        AutofillHint.Email => "emailAddress",
        AutofillHint.Phone => "phone",
        AutofillHint.OneTimeCode => "smsOTPCode",
        AutofillHint.Name => "personName",
        AutofillHint.GivenName => "personGivenName",
        AutofillHint.FamilyName => "personFamilyName",
        AutofillHint.PostalAddress => "postalAddress",
        AutofillHint.PostalCode => "postalCode",
        AutofillHint.City => "addressLocality",
        AutofillHint.Country => "addressCountry",
        AutofillHint.CreditCardNumber => "creditCardNumber",
        AutofillHint.CreditCardExpiration => "creditCardExpirationDate",
        AutofillHint.CreditCardSecurityCode => "creditCardSecurityCode",
        AutofillHint.Birthday => "birthDateFull",
        _ => null,
    };

    /// <inheritdoc/>
    public override global::Android.Views.AutofillType AutofillType
        => ImportantForAutofill == global::Android.Views.ImportantForAutofill.Yes ? global::Android.Views.AutofillType.Text : global::Android.Views.AutofillType.None;

    /// <inheritdoc/>
    public override global::Android.Views.Autofill.AutofillValue? AutofillValue
        => AutofillType == global::Android.Views.AutofillType.Text ? global::Android.Views.Autofill.AutofillValue.ForText(string.Empty) : null;

    /// <summary>An autofill service filled the view: the value replaces the text of the focused text box.</summary>
    public override void Autofill(global::Android.Views.Autofill.AutofillValue? value)
    {
        if (value is null || !value.IsText || Platform is null)
        {
            return;
        }

        string text = value.TextValue?.ToString() ?? string.Empty;
        Platform.Post(() =>
        {
            if (NTWindowManager.FocusedControl is TextBoxBase box)
            {
                box.Text = text;
                box.SelectionStart = box.TextLength;
            }
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Edge to edge: the system bars and cutouts around the safe area.
    // ---------------------------------------------------------------------------------------------------------

    /// <inheritdoc/>
    public override global::Android.Views.WindowInsets? OnApplyWindowInsets(global::Android.Views.WindowInsets? insets)
    {
        if (insets is not null && Platform is not null)
        {
#pragma warning disable CS0618 // SystemWindowInset*: deprecated on API 30 (getInsets(Type)), the only API before.
            int left = insets.SystemWindowInsetLeft;
            int top = insets.SystemWindowInsetTop;
            int right = insets.SystemWindowInsetRight;
            int bottom = insets.SystemWindowInsetBottom;
#pragma warning restore CS0618
            if (global::Android.OS.Build.VERSION.SdkInt >= global::Android.OS.BuildVersionCodes.P && insets.DisplayCutout is { } cutout)
            {
                left = Math.Max(left, cutout.SafeInsetLeft);
                top = Math.Max(top, cutout.SafeInsetTop);
                right = Math.Max(right, cutout.SafeInsetRight);
                bottom = Math.Max(bottom, cutout.SafeInsetBottom);
            }

            // The bottom inset includes the keyboard (adjustResize): it is measured separately.
            Platform.OnInsetsChanged(left, top, right, bottom > Height / 6 ? 0 : bottom);
        }

        return base.OnApplyWindowInsets(insets);
    }

    /// <summary>Shows or hides the soft keyboard.</summary>
    /// <param name="show">Whether the keyboard is shown.</param>
    /// <param name="restart">Whether the IME starts a new input session (a new editor got the focus).</param>
    internal void SetSoftKeyboard(bool show, bool restart)
    {
        _editing = show;
        if (Context?.GetSystemService(AContext.InputMethodService) is not AInputMethodManager imm)
        {
            return;
        }

        if (show)
        {
            RequestFocus();
            if (restart)
            {
                imm.RestartInput(this);
            }

            imm.ShowSoftInput(this, global::Android.Views.InputMethods.ShowFlags.Implicit);
        }
        else
        {
            imm.RestartInput(this);

            // A native view (a web view) took the focus and maybe the keyboard: leave it to it.
            if (RootView?.FindFocus() is { } focused && focused != this)
            {
                return;
            }

            imm.HideSoftInputFromWindow(WindowToken, global::Android.Views.InputMethods.HideSoftInputFlags.None);
        }
    }

    /// <summary>
    ///  Measures the part of the view that the soft keyboard covers. With adjustResize the view itself shrinks (and
    ///  nothing is covered); full-screen activities are not resized by Android, so the platform shrinks the windows.
    /// </summary>
    private void OnGlobalLayout(object? sender, EventArgs e)
    {
        if (Platform is null || Height == 0)
        {
            return;
        }

        GetWindowVisibleDisplayFrame(_visibleFrame);
        GetLocationOnScreen(_location);
        int viewBottom = _location[1] + Height;
        int covered = Math.Max(0, viewBottom - _visibleFrame.Bottom);

        // The navigation bar or a small inset is not a keyboard.
        if (covered < Height / 6)
        {
            covered = 0;
        }

        Platform.OnKeyboardHeightChanged(covered);
    }
}
