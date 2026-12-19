// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The text of a text element for VoiceOver (the element's <c>accessibilityTextInputResponder</c>): a
///  <see cref="IUITextInput"/> over the accessibility snapshot of the node (<see cref="PlatformAccessibleText"/>), so
///  that VoiceOver's rotor moves the insertion point by character, word and line and selects text, as in a
///  UITextField: the selection goes to the control through <see cref="PlatformAccessibilityTree.SetTextSelection"/>,
///  the geometry comes from <see cref="PlatformAccessibilityTree.GetTextBounds"/> in the coordinates of the
///  <see cref="WinFormsView"/>. Typing still goes through the view's own <see cref="IUITextInput"/> (the keyboard of
///  the focused editor); the edits VoiceOver makes here (dictation, the rotor's edit actions) replace the value.
/// </summary>
internal sealed class WinFormsAccessibleTextInput : UIResponder, IUITextInput
{
    private readonly IOSAccessibility _owner;
    private readonly int _id;
    private readonly UIView _view;
    private UITextInputStringTokenizer? _tokenizer;
    private NSDictionary? _markedTextStyle;
    private NSObject? _inputDelegate;

    internal WinFormsAccessibleTextInput(IOSAccessibility owner, int id, UIView view)
    {
        _owner = owner;
        _id = id;
        _view = view;
    }

    private PlatformAccessibleNode? Node => _owner.Tree?.Find(_id);

    private PlatformAccessibleText? Text => Node?.Text;

    private int Length => Text?.Length ?? 0;

    private static UITextPosition Position(int index) => new IOSTextPosition(index);

    private static int Index(UITextPosition? position) => IOSTextPosition.Of(position);

    /// <summary>Tells the input delegate (VoiceOver) that the selection or the text changed in the control.</summary>
    internal void NotifyChanged(bool textChanged)
    {
        if (_inputDelegate is not { } inputDelegate || ObjCRuntime.Runtime.GetINativeObject<IUITextInputDelegate>(inputDelegate.Handle, false) is not { } d)
        {
            return;
        }

        if (textChanged)
        {
            d.TextWillChange(this);
            d.TextDidChange(this);
        }
        else
        {
            d.SelectionWillChange(this);
            d.SelectionDidChange(this);
        }
    }

    // UIKeyInput

    public bool HasText
    {
        [Export("hasText")]
        get => Length > 0;
    }

    /// <summary>Inserts text at the selection (dictation, the rotor's edit actions).</summary>
    [Export("insertText:")]
    public void InsertText(string text)
    {
        if (Text is { } t)
        {
            Replace(t.SelectionStart, t.SelectionEnd, text ?? string.Empty);
        }
    }

    [Export("deleteBackward")]
    public void DeleteBackward()
    {
        if (Text is not { } t)
        {
            return;
        }

        if (t.SelectionLength > 0)
        {
            Replace(t.SelectionStart, t.SelectionEnd, string.Empty);
        }
        else if (t.Caret > 0)
        {
            Replace(t.PreviousBoundary(t.Caret, PlatformTextUnit.Character), t.Caret, string.Empty);
        }
    }

    private void Replace(int start, int end, string text)
    {
        if (Node is not { Text: { } t } node || _owner.Tree is not { } tree || t.IsReadOnly || t.IsPassword
            || (node.Actions & PlatformAccessibleActions.SetValue) == 0)
        {
            return;
        }

        start = Math.Clamp(start, 0, t.Length);
        end = Math.Clamp(end, start, t.Length);
        string value = string.Concat(t.Text.AsSpan(0, start), text, t.Text.AsSpan(end));
        if (tree.Perform(node.Id, PlatformAccessibleAction.SetValue, value))
        {
            tree.SetTextSelection(node.Id, start + text.Length, 0);
        }
    }

    // Text and ranges

    [Export("textInRange:")]
    public string TextInRange(UITextRange range)
        => Text is { } t && range is IOSTextRange r ? t.GetText(r.StartIndex, r.EndIndex - r.StartIndex) : string.Empty;

    [Export("replaceRange:withText:")]
    public void ReplaceText(UITextRange range, string text)
    {
        if (range is IOSTextRange r)
        {
            Replace(r.StartIndex, r.EndIndex, text ?? string.Empty);
        }
    }

    /// <summary>The selection of the control; setting it moves the caret (VoiceOver's rotor by character, word, line).</summary>
    public UITextRange? SelectedTextRange
    {
        [Export("selectedTextRange")]
        get => Text is { } t ? new IOSTextRange(t.SelectionStart, t.SelectionEnd) : null;
        [Export("setSelectedTextRange:")]
        set
        {
            if (value is IOSTextRange r && _owner.Tree is { } tree)
            {
                tree.SetTextSelection(_id, r.StartIndex, r.EndIndex - r.StartIndex);
            }
        }
    }

    public UITextRange MarkedTextRange
    {
        [Export("markedTextRange")]
        get => null!;
    }

    public NSDictionary? MarkedTextStyle
    {
        [Export("markedTextStyle")]
        get => _markedTextStyle;
        [Export("setMarkedTextStyle:")]
        set => _markedTextStyle = value;
    }

    /// <summary>Compositions go through the keyboard of the view (<see cref="WinFormsView"/>), not through VoiceOver.</summary>
    [Export("setMarkedText:selectedRange:")]
    public void SetMarkedText(string? markedText, NSRange selectedRange)
    {
    }

    [Export("unmarkText")]
    public void UnmarkText()
    {
    }

    public UITextPosition BeginningOfDocument
    {
        [Export("beginningOfDocument")]
        get => Position(0);
    }

    public UITextPosition EndOfDocument
    {
        [Export("endOfDocument")]
        get => Position(Length);
    }

    [Export("textRangeFromPosition:toPosition:")]
    public UITextRange GetTextRange(UITextPosition fromPosition, UITextPosition toPosition) => new IOSTextRange(Index(fromPosition), Index(toPosition));

    [Export("positionFromPosition:offset:")]
    public UITextPosition GetPosition(UITextPosition fromPosition, nint offset)
    {
        long index = Index(fromPosition) + (long)offset;
        return index < 0 || index > Length ? null! : Position((int)index);
    }

    /// <summary>A position at an offset in a direction: left and right by characters, up and down by visual lines.</summary>
    [Export("positionFromPosition:inDirection:offset:")]
    public UITextPosition GetPosition(UITextPosition fromPosition, UITextLayoutDirection inDirection, nint offset)
    {
        if (Text is not { } t)
        {
            return null!;
        }

        int index = Index(fromPosition);
        switch (inDirection)
        {
            case UITextLayoutDirection.Right:
            case UITextLayoutDirection.Left:
                long target = index + (inDirection == UITextLayoutDirection.Right ? offset : -offset);
                return target < 0 || target > t.Length ? null! : Position((int)target);
            default:
                int line = t.GetLineOfIndex(index);
                int column = index - t.GetLineRange(line).Start;
                int targetLine = line + (int)(inDirection == UITextLayoutDirection.Down ? offset : -offset);
                if (targetLine < 0 || targetLine >= t.LineCount)
                {
                    return null!;
                }

                (int start, _) = t.GetLineRange(targetLine);
                return Position(Math.Min(start + column, t.GetLineContentEnd(targetLine)));
        }
    }

    [Export("comparePosition:toPosition:")]
    public NSComparisonResult ComparePosition(UITextPosition first, UITextPosition second)
    {
        int a = Index(first);
        int b = Index(second);
        return a < b ? NSComparisonResult.Ascending : a > b ? NSComparisonResult.Descending : NSComparisonResult.Same;
    }

    [Export("offsetFromPosition:toPosition:")]
    public nint GetOffsetFromPosition(UITextPosition fromPosition, UITextPosition toPosition) => Index(toPosition) - Index(fromPosition);

    [Export("positionWithinRange:farthestInDirection:")]
    public UITextPosition GetPositionWithinRange(UITextRange range, UITextLayoutDirection direction)
        => direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up ? range.Start : range.End;

    [Export("characterRangeByExtendingPosition:inDirection:")]
    public UITextRange GetCharacterRange(UITextPosition byExtendingPosition, UITextLayoutDirection direction)
    {
        int index = Index(byExtendingPosition);
        if (Text is not { } t)
        {
            return new IOSTextRange(index, index);
        }

        return direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up
            ? new IOSTextRange(t.PreviousBoundary(index, PlatformTextUnit.Character), index)
            : new IOSTextRange(index, t.NextBoundary(index, PlatformTextUnit.Character));
    }

    [Export("baseWritingDirectionForPosition:inDirection:")]
    public NSWritingDirection GetBaseWritingDirection(UITextPosition forPosition, UITextStorageDirection direction)
        => NSWritingDirection.Natural;

    [Export("setBaseWritingDirection:forRange:")]
    public void SetBaseWritingDirectionforRange(NSWritingDirection writingDirection, UITextRange range)
    {
    }

    // Geometry, in the coordinates of the view.

    private CGRect[] RangeRects(int start, int end)
    {
        if (_owner.Tree is not { } tree)
        {
            return [];
        }

        Rectangle[] rects = tree.GetTextBounds(_id, start, Math.Max(0, end - start));
        Rectangle window = _owner.Window.Bounds;
        CGRect[] result = new CGRect[rects.Length];
        for (int i = 0; i < rects.Length; i++)
        {
            result[i] = new CGRect(rects[i].X + window.X, rects[i].Y + window.Y, rects[i].Width, rects[i].Height);
        }

        return result;
    }

    private int IndexAt(CGPoint point)
    {
        if (_owner.Tree is not { } tree)
        {
            return 0;
        }

        Rectangle window = _owner.Window.Bounds;
        int index = tree.GetTextIndexAt(_id, new Point((int)Math.Floor(point.X) - window.X, (int)Math.Floor(point.Y) - window.Y));
        return index < 0 ? 0 : index;
    }

    [Export("firstRectForRange:")]
    public CGRect GetFirstRectForRange(UITextRange range)
        => range is IOSTextRange r && RangeRects(r.StartIndex, Math.Max(r.EndIndex, r.StartIndex + 1)) is { Length: > 0 } rects ? rects[0] : CGRect.Null;

    [Export("caretRectForPosition:")]
    public CGRect GetCaretRectForPosition(UITextPosition? position)
    {
        int index = Index(position);
        return RangeRects(index, index) is { Length: > 0 } rects ? rects[0] : CGRect.Empty;
    }

    [Export("closestPositionToPoint:")]
    public UITextPosition GetClosestPositionToPoint(CGPoint point) => Position(IndexAt(point));

    [Export("closestPositionToPoint:withinRange:")]
    public UITextPosition GetClosestPositionToPoint(CGPoint point, UITextRange withinRange)
    {
        int index = IndexAt(point);
        if (withinRange is IOSTextRange r)
        {
            index = Math.Clamp(index, r.StartIndex, r.EndIndex);
        }

        return Position(index);
    }

    [Export("characterRangeAtPoint:")]
    public UITextRange GetCharacterRangeAtPoint(CGPoint point)
    {
        int index = IndexAt(point);
        return new IOSTextRange(index, Text is { } t ? t.NextBoundary(index, PlatformTextUnit.Character) : index);
    }

    [Export("selectionRectsForRange:")]
    public UITextSelectionRect[] GetSelectionRects(UITextRange range)
    {
        if (range is not IOSTextRange r)
        {
            return [];
        }

        CGRect[] rects = RangeRects(r.StartIndex, r.EndIndex);
        UITextSelectionRect[] result = new UITextSelectionRect[rects.Length];
        for (int i = 0; i < rects.Length; i++)
        {
            result[i] = new IOSSelectionRect(rects[i], i == 0, i == rects.Length - 1, false);
        }

        return result;
    }

    public UIView TextInputView
    {
        [Export("textInputView")]
        get => _view;
    }

    public NSObject? WeakInputDelegate
    {
        [Export("inputDelegate")]
        get => _inputDelegate;
        [Export("setInputDelegate:")]
        set => _inputDelegate = value;
    }

    /// <summary>Words, sentences, lines and paragraphs of the text (UIKit's string tokenizer over <see cref="TextInRange"/>).</summary>
    public NSObject WeakTokenizer
    {
        [Export("tokenizer")]
        get => _tokenizer ??= new UITextInputStringTokenizer(this);
    }
}

// The text, the formatting and the text input responder of the elements.
internal sealed partial class WinFormsAccessibilityElement
{
    private WinFormsAccessibleTextInput? _textInput;

    /// <summary>The text input of a text element (kept here: <c>accessibilityTextInputResponder</c> is a weak reference).</summary>
    internal WinFormsAccessibleTextInput? TextInput => _textInput;

    // Called by Update.
    private void UpdateText(PlatformAccessibleNode node)
    {
        if (node.Text is not { } text)
        {
            return;
        }

        // A multi-line text is read as a document (VoiceOver announces the formatting, reads by line); a table cell as
        // a spreadsheet cell.
        UIAccessibilityTextualContext? context = text.IsMultiline ? UIAccessibilityTextualContext.WordProcessing
            : PlatformAccessibilityTable.ContainingTable(node) is not null ? UIAccessibilityTextualContext.Spreadsheet
            : null;
        AccessibilityTextualContext = context is { } c ? UIAccessibilityTextualContextExtensions.GetConstant(c)?.ToString() : null;

        if (_textInput is null && AccessibilityContainer is UIView view && !text.IsPassword)
        {
            _textInput = new WinFormsAccessibleTextInput(_owner, _id, view);
            this.SetAccessibilityTextInputResponder(_textInput);
        }
    }

    /// <summary>
    ///  The value with the formatting of its runs (font, colors, underline, strikethrough), as VoiceOver reads the text
    ///  attributes of a text view.
    /// </summary>
    [Export("accessibilityAttributedValue")]
    public NSAttributedString? AttributedValue
    {
        get
        {
            if (Node is not { Text: { IsPassword: false } text } node || node.Value != text.Text)
            {
                return AccessibilityValue is { } value ? new NSAttributedString(value) : null;
            }

            NSMutableAttributedString attributed = new(text.Text);
            foreach (PlatformTextRun run in text.GetRuns(0, text.Length))
            {
                if (run.Length == 0)
                {
                    continue;
                }

                PlatformTextAttributes a = run.Attributes;
                UIFontDescriptorSymbolicTraits traits = (a.IsBold ? UIFontDescriptorSymbolicTraits.Bold : 0) | (a.IsItalic ? UIFontDescriptorSymbolicTraits.Italic : 0);
                UIFont font = UIFont.FromName(a.FontName, a.FontSize) ?? UIFont.SystemFontOfSize(a.FontSize);
                if (traits != 0 && font.FontDescriptor.CreateWithTraits(traits) is { } descriptor)
                {
                    font = UIFont.FromDescriptor(descriptor, a.FontSize);
                }

                UIStringAttributes attributes = new()
                {
                    Font = font,
                    ForegroundColor = UIColor.FromRGB(a.ForeColor.R, a.ForeColor.G, a.ForeColor.B),
                    BackgroundColor = UIColor.FromRGB(a.BackColor.R, a.BackColor.G, a.BackColor.B),
                };
                if (a.IsUnderline)
                {
                    attributes.UnderlineStyle = NSUnderlineStyle.Single;
                }

                if (a.IsStrikethrough)
                {
                    attributes.StrikethroughStyle = NSUnderlineStyle.Single;
                }

                attributed.AddAttributes(attributes, new NSRange(run.Start, run.Length));
            }

            return attributed;
        }
    }
}
