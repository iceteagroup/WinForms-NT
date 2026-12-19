// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

// Multi-level undo and redo. Consecutive typing, backspaces and deletes are merged into one step, like word
// processors do (the EDIT control only had one level, where undoing twice redid the change).
internal sealed partial class NTTextEditor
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
        public int Start;
        public string Removed = string.Empty;
        public string Inserted = string.Empty;
        public int AnchorBefore;
        public int CaretBefore;
        public UndoKind Kind;
    }

    private const int UndoLimit = 200;

    private readonly List<UndoRecord> _undo = [];
    private readonly List<UndoRecord> _redo = [];
    private bool _undoMergeBroken = true;
    private bool _inUndo;

    /// <summary>Whether there is a change to undo (EM_CANUNDO).</summary>
    internal override bool CanUndo => _undo.Count > 0;

    internal override bool CanRedo => _redo.Count > 0;

    /// <summary>Clears the undo history (EM_EMPTYUNDOBUFFER).</summary>
    internal override void ClearUndo()
    {
        _undo.Clear();
        _redo.Clear();
        _undoMergeBroken = true;
    }

    /// <summary>Starts a new undo step for the next change (the caret moved, the user pasted...).</summary>
    internal override void BreakUndoMerge() => _undoMergeBroken = true;

    private void RecordUndo(int start, string removed, string inserted, UndoKind kind)
    {
        if (_inUndo)
        {
            return;
        }

        _redo.Clear();
        UndoRecord? last = _undo.Count > 0 ? _undo[^1] : null;
        if (!_undoMergeBroken && last is not null && last.Kind == kind)
        {
            switch (kind)
            {
                case UndoKind.Typing when removed.Length == 0 && start == last.Start + last.Inserted.Length
                    && !(inserted.Length > 0 && !char.IsWhiteSpace(inserted[0]) && last.Inserted.Length > 0 && char.IsWhiteSpace(last.Inserted[^1])):
                    last.Inserted += inserted;
                    return;
                case UndoKind.Backspace when inserted.Length == 0 && start + removed.Length == last.Start:
                    last.Start = start;
                    last.Removed = removed + last.Removed;
                    return;
                case UndoKind.Delete when inserted.Length == 0 && start == last.Start:
                    last.Removed += removed;
                    return;
            }
        }

        _undo.Add(new UndoRecord
        {
            Start = start,
            Removed = removed,
            Inserted = inserted,
            AnchorBefore = _anchor,
            CaretBefore = _caret,
            Kind = kind,
        });

        if (_undo.Count > UndoLimit)
        {
            _undo.RemoveAt(0);
        }

        _undoMergeBroken = kind is UndoKind.Other;
    }

    /// <summary>Undoes the last change (EM_UNDO). Returns whether something was undone.</summary>
    internal override bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        UndoRecord record = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Apply(record.Start, record.Inserted.Length, record.Removed);
        _redo.Add(record);
        if (record.Removed.Length > 0 && record.Kind is UndoKind.Other)
        {
            // Restore the selection the change replaced.
            SetSelectionCore(record.AnchorBefore, record.CaretBefore, keepDesiredX: false);
        }

        _undoMergeBroken = true;
        return true;
    }

    /// <summary>Redoes the last undone change. Returns whether something was redone.</summary>
    internal override bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        UndoRecord record = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Apply(record.Start, record.Removed.Length, record.Inserted);
        _undo.Add(record);
        _undoMergeBroken = true;
        return true;
    }

    private void Apply(int start, int length, string text)
    {
        _inUndo = true;
        try
        {
            ReplaceCore(start, length, text, UndoKind.Other, userInput: true);
        }
        finally
        {
            _inUndo = false;
        }
    }
}
