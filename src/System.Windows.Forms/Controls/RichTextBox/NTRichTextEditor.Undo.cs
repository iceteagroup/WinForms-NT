// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Multi-level undo and redo. A step keeps copies of the paragraphs a change replaced and the number of paragraphs it
// left in their place; undoing swaps them back. Consecutive typing, backspaces and deletes in a paragraph are merged.
internal sealed partial class NTRichTextEditor
{
    private enum UndoKind
    {
        None,
        Typing,
        Backspace,
        Delete,
        Other,
    }

    private sealed class UndoRecord
    {
        public int First;
        public List<NTRichParagraph> Before = [];
        public int AfterCount;
        public int AnchorBefore;
        public int CaretBefore;
        public int AnchorAfter;
        public int CaretAfter;
        public UndoKind Kind;
        public string Name = NTUndoNames.Unknown;

        // A formatting change: undo and redo restore the selection.
        public bool RestoreSelection;

        // For merging typing: where the last change ended.
        public int End;
    }

    private const int UndoLimit = 200;

    private readonly List<UndoRecord> _undo = [];
    private readonly List<UndoRecord> _redo = [];
    private bool _undoMergeBroken = true;

    internal override bool CanUndo => _undo.Count > 0;

    internal override bool CanRedo => _redo.Count > 0;

    /// <summary>The name of the step <see cref="Undo"/> undoes (EM_GETUNDONAME), or an empty string.</summary>
    internal string UndoName => _undo.Count > 0 ? _undo[^1].Name : string.Empty;

    internal string RedoName => _redo.Count > 0 ? _redo[^1].Name : string.Empty;

    internal override void ClearUndo()
    {
        _undo.Clear();
        _redo.Clear();
        _undoMergeBroken = true;
    }

    internal override void BreakUndoMerge() => _undoMergeBroken = true;

    /// <summary>Stops merging typing into the last step (EM_STOPGROUPTYPING).</summary>
    internal void StopGroupTyping() => _undoMergeBroken = true;

    private List<NTRichParagraph> Snapshot(int first, int last)
    {
        List<NTRichParagraph> copy = new(last - first + 1);
        for (int p = first; p <= last; p++)
        {
            copy.Add(_document.Paragraphs[p].Clone());
        }

        return copy;
    }

    private void RecordUndo(int first, List<NTRichParagraph> before, int afterCount, int anchorBefore, int caretBefore, int caretAfter, UndoKind kind, string name, int start, int end, NTRichDocument? fragment)
    {
        _redo.Clear();
        UndoRecord? last = _undo.Count > 0 ? _undo[^1] : null;
        if (!_undoMergeBroken && last is not null && last.Kind == kind && kind is UndoKind.Typing or UndoKind.Backspace or UndoKind.Delete
            && last.First == first && before.Count == last.AfterCount)
        {
            bool contiguous = kind switch
            {
                UndoKind.Typing => start == last.End,
                UndoKind.Backspace => end == last.End,
                _ => start == last.End,
            };

            if (contiguous)
            {
                last.AfterCount = afterCount;
                last.CaretAfter = caretAfter;
                last.AnchorAfter = caretAfter;
                last.End = kind == UndoKind.Backspace ? start : caretAfter;
                return;
            }
        }

        _undo.Add(new UndoRecord
        {
            First = first,
            Before = before,
            AfterCount = afterCount,
            AnchorBefore = anchorBefore,
            CaretBefore = caretBefore,
            AnchorAfter = caretAfter,
            CaretAfter = caretAfter,
            Kind = kind,
            Name = name,
            End = kind == UndoKind.Backspace ? start : caretAfter,
        });

        if (_undo.Count > UndoLimit)
        {
            _undo.RemoveAt(0);
        }

        _undoMergeBroken = kind is UndoKind.Other;
    }

    internal override bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        UndoRecord record = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(Swap(record));
        SetSelectionAfterSwap(record.AnchorBefore, record.CaretBefore);
        return true;
    }

    internal override bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        UndoRecord record = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(Swap(record));
        SetSelectionAfterSwap(record.AnchorBefore, record.CaretBefore);
        return true;
    }

    /// <summary>Puts the paragraphs of a step back and returns the step that reverses it.</summary>
    private UndoRecord Swap(UndoRecord record)
    {
        List<NTRichParagraph> current = Snapshot(record.First, record.First + record.AfterCount - 1);
        _document.Paragraphs.RemoveRange(record.First, record.AfterCount);
        List<NTRichParagraph> restored = [];
        foreach (NTRichParagraph paragraph in record.Before)
        {
            NTRichParagraph copy = paragraph.Clone();
            copy.Changed();
            restored.Add(copy);
        }

        _document.Paragraphs.InsertRange(record.First, restored);
        _document.Changed();
        _undoMergeBroken = true;
        return new UndoRecord
        {
            First = record.First,
            Before = current,
            AfterCount = restored.Count,
            AnchorBefore = record.AnchorAfter,
            CaretBefore = record.CaretAfter,
            AnchorAfter = record.AnchorBefore,
            CaretAfter = record.CaretBefore,
            Kind = UndoKind.Other,
            Name = record.Name,
            RestoreSelection = record.RestoreSelection,
        };
    }

    private void SetSelectionAfterSwap(int anchor, int caret)
    {
        int length = _document.Length;
        _anchor = -1;
        _insertionFormat = null;
        Modified = true;
        InvalidateLayout();
        SetSelectionCore(Math.Clamp(anchor, 0, length), Math.Clamp(caret, 0, length), keepDesiredX: false);
        EnsureCaretVisible();
        Invalidate();
        RaiseTextChanged();
    }
}
