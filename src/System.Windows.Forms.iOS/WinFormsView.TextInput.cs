// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

// UITextInput: the keyboard edits the IOSTextInput document (a mirror of the focused WinForms text editor) with marked
// text for input methods (Japanese, Chinese, Korean...), auto-correction, spelling suggestions, dictation, the space bar
// trackpad; the geometry (caret, marked text, selection) places the candidate bar and the loupe. The standard edit
// actions (cut:, copy:, paste:, select:, selectAll:) of the edit menu go to the focused text box.
public sealed partial class WinFormsView
{
    private UITextInputStringTokenizer? _tokenizer;
    private NSDictionary? _markedTextStyle;
    private NSObject? _editMenu;

    private IOSTextInput? Document => Platform?.TextInput;

    private static UITextPosition Position(int index) => new IOSTextPosition(index);

    private static int Index(UITextPosition? position) => IOSTextPosition.Of(position);

    // UIKeyInput

    /// <summary>Text typed on the keyboard, or the end of a composition (a new line is the return key).</summary>
    [Export("insertText:")]
    public void InsertText(string text) => Document?.InsertText(text);

    /// <summary>The delete key.</summary>
    [Export("deleteBackward")]
    public void DeleteBackward() => Document?.DeleteBackward();

    /// <summary>Whether the focused text box has text (an editor without a WinForms text editor always has).</summary>
    public bool HasText
    {
        [Export("hasText")]
        get => Document is not { } document || document.Text.Length > 0 || NTWindowManager.FocusedControl is not (TextBoxBase or ComboBox);
    }

    // UITextInput: text and ranges

    /// <summary>The text in a range of the document.</summary>
    [Export("textInRange:")]
    public string TextInRange(UITextRange range)
    {
        if (Document is not { } document || range is not IOSTextRange r)
        {
            return string.Empty;
        }

        int start = Math.Clamp(r.StartIndex, 0, document.Text.Length);
        int end = Math.Clamp(r.EndIndex, start, document.Text.Length);
        return document.Text[start..end];
    }

    /// <summary>Replaces a range (auto-correction, spelling, dictation).</summary>
    [Export("replaceRange:withText:")]
    public void ReplaceText(UITextRange range, string text)
    {
        if (range is IOSTextRange r)
        {
            Document?.ReplaceText(r.StartIndex, r.EndIndex, text ?? string.Empty);
        }
    }

    /// <summary>The selection, or the caret.</summary>
    public UITextRange? SelectedTextRange
    {
        [Export("selectedTextRange")]
        get => Document is { } d ? new IOSTextRange(d.SelectionStart, d.SelectionStart + d.SelectionLength) : null;
        [Export("setSelectedTextRange:")]
        set
        {
            if (value is IOSTextRange r)
            {
                Document?.SetSelection(r.StartIndex, r.EndIndex - r.StartIndex);
            }
        }
    }

    /// <summary>The marked text (composition) range, or <see langword="null"/>.</summary>
    public UITextRange MarkedTextRange
    {
        [Export("markedTextRange")]
        get => Document is { HasMarkedText: true } d ? new IOSTextRange(d.MarkedStart, d.MarkedStart + d.MarkedLength) : null!;
    }

    /// <summary>The style of the marked text (WinForms draws it underlined).</summary>
    public NSDictionary? MarkedTextStyle
    {
        [Export("markedTextStyle")]
        get => _markedTextStyle;
        [Export("setMarkedTextStyle:")]
        set => _markedTextStyle = value;
    }

    /// <summary>The composition of an input method.</summary>
    [Export("setMarkedText:selectedRange:")]
    public void SetMarkedText(string? markedText, NSRange selectedRange) => Document?.SetMarkedText(markedText, selectedRange);

    /// <summary>Commits the marked text.</summary>
    [Export("unmarkText")]
    public void UnmarkText() => Document?.UnmarkText();

    /// <summary>The start of the document.</summary>
    public UITextPosition BeginningOfDocument
    {
        [Export("beginningOfDocument")]
        get => Position(0);
    }

    /// <summary>The end of the document.</summary>
    public UITextPosition EndOfDocument
    {
        [Export("endOfDocument")]
        get => Position(Document?.Text.Length ?? 0);
    }

    /// <summary>A range between two positions.</summary>
    [Export("textRangeFromPosition:toPosition:")]
    public UITextRange GetTextRange(UITextPosition fromPosition, UITextPosition toPosition) => new IOSTextRange(Index(fromPosition), Index(toPosition));

    /// <summary>A position at an offset, or <see langword="null"/> outside of the document.</summary>
    [Export("positionFromPosition:offset:")]
    public UITextPosition GetPosition(UITextPosition fromPosition, nint offset)
    {
        long index = Index(fromPosition) + (long)offset;
        return index < 0 || index > (Document?.Text.Length ?? 0) ? null! : Position((int)index);
    }

    /// <summary>A position at an offset in a direction (up and down move by lines).</summary>
    [Export("positionFromPosition:inDirection:offset:")]
    public UITextPosition GetPosition(UITextPosition fromPosition, UITextLayoutDirection inDirection, nint offset)
    {
        int index = Index(fromPosition);
        int length = Document?.Text.Length ?? 0;
        bool rightToLeft = Document?.RightToLeft == true;
        switch (inDirection)
        {
            case UITextLayoutDirection.Right:
            case UITextLayoutDirection.Left:
                long delta = (inDirection == UITextLayoutDirection.Right) != rightToLeft ? offset : -offset;
                long target = index + delta;
                return target < 0 || target > length ? null! : Position((int)target);
            default:
                if (Document is not { } document)
                {
                    return null!;
                }

                int lines = (int)(inDirection == UITextLayoutDirection.Down ? offset : -offset);
                return Position(document.IndexOnLine(index, lines));
        }
    }

    /// <summary>Compares two positions.</summary>
    [Export("comparePosition:toPosition:")]
    public NSComparisonResult ComparePosition(UITextPosition first, UITextPosition second)
    {
        int a = Index(first);
        int b = Index(second);
        return a < b ? NSComparisonResult.Ascending : a > b ? NSComparisonResult.Descending : NSComparisonResult.Same;
    }

    /// <summary>The distance between two positions.</summary>
    [Export("offsetFromPosition:toPosition:")]
    public nint GetOffsetFromPosition(UITextPosition fromPosition, UITextPosition toPosition) => Index(toPosition) - Index(fromPosition);

    /// <summary>The farthest position of a range in a direction.</summary>
    [Export("positionWithinRange:farthestInDirection:")]
    public UITextPosition GetPositionWithinRange(UITextRange range, UITextLayoutDirection direction)
        => direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up ? range.Start : range.End;

    /// <summary>The character range next to a position in a direction.</summary>
    [Export("characterRangeByExtendingPosition:inDirection:")]
    public UITextRange GetCharacterRange(UITextPosition byExtendingPosition, UITextLayoutDirection direction)
    {
        int index = Index(byExtendingPosition);
        int length = Document?.Text.Length ?? 0;
        return direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up
            ? new IOSTextRange(Math.Max(0, index - 1), index)
            : new IOSTextRange(index, Math.Min(length, index + 1));
    }

    /// <summary>The writing direction (the focused editor's).</summary>
    [Export("baseWritingDirectionForPosition:inDirection:")]
    public NSWritingDirection GetBaseWritingDirection(UITextPosition forPosition, UITextStorageDirection direction)
        => Document?.RightToLeft == true ? NSWritingDirection.RightToLeft : NSWritingDirection.LeftToRight;

    /// <summary>The writing direction is the control's (<see cref="Control.RightToLeft"/>).</summary>
    [Export("setBaseWritingDirection:forRange:")]
    public void SetBaseWritingDirectionforRange(NSWritingDirection writingDirection, UITextRange range)
    {
    }

    // UITextInput: geometry

    /// <summary>The first rectangle of a range (the candidate bar of an input method is placed under it).</summary>
    [Export("firstRectForRange:")]
    public CGRect GetFirstRectForRange(UITextRange range)
    {
        if (Document is not { } document || range is not IOSTextRange r)
        {
            return CGRect.Null;
        }

        CGRect[] rects = document.RangeRects(r.StartIndex, r.EndIndex);
        return rects.Length > 0 ? rects[0] : CGRect.Null;
    }

    /// <summary>The caret rectangle at a position.</summary>
    [Export("caretRectForPosition:")]
    public CGRect GetCaretRectForPosition(UITextPosition? position) => Document?.CaretRect(Index(position)) ?? CGRect.Empty;

    /// <summary>The position nearest to a point.</summary>
    [Export("closestPositionToPoint:")]
    public UITextPosition GetClosestPositionToPoint(CGPoint point) => Position(Document?.IndexAt(point) ?? 0);

    /// <summary>The position nearest to a point, within a range.</summary>
    [Export("closestPositionToPoint:withinRange:")]
    public UITextPosition GetClosestPositionToPoint(CGPoint point, UITextRange withinRange)
    {
        int index = Document?.IndexAt(point) ?? 0;
        if (withinRange is IOSTextRange r)
        {
            index = Math.Clamp(index, r.StartIndex, r.EndIndex);
        }

        return Position(index);
    }

    /// <summary>The character under a point.</summary>
    [Export("characterRangeAtPoint:")]
    public UITextRange GetCharacterRangeAtPoint(CGPoint point)
    {
        int index = Document?.IndexAt(point) ?? 0;
        return new IOSTextRange(index, Math.Min(Document?.Text.Length ?? 0, index + 1));
    }

    /// <summary>The selection rectangles of a range, one per line.</summary>
    [Export("selectionRectsForRange:")]
    public UITextSelectionRect[] GetSelectionRects(UITextRange range)
    {
        if (Document is not { } document || range is not IOSTextRange r)
        {
            return [];
        }

        CGRect[] rects = document.RangeRects(r.StartIndex, r.EndIndex);
        UITextSelectionRect[] result = new UITextSelectionRect[rects.Length];
        for (int i = 0; i < rects.Length; i++)
        {
            result[i] = new IOSSelectionRect(rects[i], i == 0, i == rects.Length - 1, document.RightToLeft);
        }

        return result;
    }

    /// <summary>The view the geometry is relative to.</summary>
    public UIView TextInputView
    {
        [Export("textInputView")]
        get => this;
    }

    // UITextInput: delegate and tokenizer

    /// <summary>The input delegate (the keyboard), told about the changes made by WinForms.</summary>
    public NSObject? WeakInputDelegate
    {
        [Export("inputDelegate")]
        get => Document?.InputDelegate;
        [Export("setInputDelegate:")]
        set
        {
            if (Document is { } document)
            {
                document.InputDelegate = value;
            }
        }
    }

    /// <summary>The tokenizer (words, sentences, lines) of the document.</summary>
    public NSObject WeakTokenizer
    {
        [Export("tokenizer")]
        get => _tokenizer ??= new UITextInputStringTokenizer(this);
    }

    /// <summary>The language of the keyboard to show (a prefix of <c>UITextInputMode.primaryLanguage</c>), or the user's last.</summary>
    internal string? PreferredInputLanguage { get; set; }

    /// <summary>The keyboard of <see cref="PreferredInputLanguage"/> when the user enabled one, else the system's choice.</summary>
    public override UITextInputMode TextInputMode
    {
        get
        {
            if (PreferredInputLanguage is { Length: > 0 } language)
            {
                foreach (UITextInputMode mode in UITextInputMode.ActiveInputModes)
                {
                    if (mode.PrimaryLanguage?.StartsWith(language, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        return mode;
                    }
                }
            }

            return base.TextInputMode;
        }
    }

    // The edit menu: the standard edit actions go to the focused text box.

    /// <inheritdoc/>
    public override bool CanPerform(Selector action, NSObject? withSender)
    {
        string name = action.Name;
        if (name is "cut:" or "copy:" or "paste:" or "select:" or "selectAll:")
        {
            return Document?.CanPerform(name) == true;
        }

        return base.CanPerform(action, withSender);
    }

    /// <inheritdoc/>
    public override void Cut(NSObject? sender) => Document?.Perform("cut:");

    /// <inheritdoc/>
    public override void Copy(NSObject? sender) => Document?.Perform("copy:");

    /// <inheritdoc/>
    public override void Paste(NSObject? sender) => Document?.Perform("paste:");

    /// <inheritdoc/>
    public override void Select(NSObject? sender) => Document?.Perform("select:");

    /// <inheritdoc/>
    public override void SelectAll(NSObject? sender) => Document?.Perform("selectAll:");

    /// <summary>Whether the edit menu is visible.</summary>
    internal bool IsEditMenuVisible { get; private set; }

    /// <summary>
    ///  Shows the system edit menu (cut, copy, paste, select, select all) at <paramref name="point"/> (view points):
    ///  <c>UIEditMenuInteraction</c> on iOS 16 and later, <c>UIMenuController</c> before.
    /// </summary>
    internal void ShowEditMenu(CGPoint point)
    {
        if (!IsFirstResponder)
        {
            return;
        }

        if (OperatingSystem.IsIOSVersionAtLeast(16))
        {
            if (_editMenu is not UIEditMenuInteraction interaction)
            {
                interaction = new UIEditMenuInteraction(new EditMenuDelegate(this));
                AddInteraction(interaction);
                _editMenu = interaction;
            }

            interaction.PresentEditMenu(UIEditMenuConfiguration.Create(null, point));
        }
        else
        {
#pragma warning disable CA1422 // UIMenuController: iOS 15.
            UIMenuController.SharedMenuController.ShowMenu(this, new CGRect(point.X - 1, point.Y - 1, 2, 2));
#pragma warning restore CA1422
            IsEditMenuVisible = true;
        }
    }

    /// <summary>Hides the edit menu.</summary>
    internal void HideEditMenu()
    {
        if (_editMenu is UIEditMenuInteraction interaction)
        {
            interaction.DismissMenu();
        }
        else if (!OperatingSystem.IsIOSVersionAtLeast(16))
        {
#pragma warning disable CA1422
            UIMenuController.SharedMenuController.HideMenu(this);
#pragma warning restore CA1422
        }

        IsEditMenuVisible = false;
    }

    private sealed class EditMenuDelegate(WinFormsView view) : NSObject, IUIEditMenuInteractionDelegate
    {
        [Export("editMenuInteraction:willPresentMenuForConfiguration:animator:")]
        public void WillPresentMenu(UIEditMenuInteraction interaction, UIEditMenuConfiguration configuration, IUIEditMenuInteractionAnimating animator)
            => view.IsEditMenuVisible = true;

        [Export("editMenuInteraction:willDismissMenuForConfiguration:animator:")]
        public void WillDismissMenu(UIEditMenuInteraction interaction, UIEditMenuConfiguration configuration, IUIEditMenuInteractionAnimating animator)
            => view.IsEditMenuVisible = false;
    }
}
