// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.PropertyGridInternal;

// The accessible objects of the property grid's view, as the upstream providers gave them
// (PropertyGridViewAccessibleObject, GridEntryAccessibleObject, CategoryGridEntryAccessibleObject): the view is a table
// whose rows are the entries shown (the categories and the properties of the expanded entries, in the order of the
// view), each with its label as name, its text as value (editable when the property is), expand/collapse for the
// categories and the expandable properties, selection, and its level in the outline.
internal sealed partial class PropertyGridView
{
    protected override AccessibleObject CreateAccessibilityInstance() => new NTPropertyGridViewAccessibleObject(this);

    /// <summary>The entries shown by the view (expanded entries included), in order; empty before the first layout.</summary>
    internal IReadOnlyList<GridEntry> NTAllGridEntries
    {
        get
        {
            GridEntryCollection? entries = GetAllGridEntries();
            if (entries is null)
            {
                return [];
            }

            List<GridEntry> list = new(entries.Count);
            foreach (GridEntry entry in entries)
            {
                if (entry is not null)
                {
                    list.Add(entry);
                }
            }

            return list;
        }
    }

    /// <summary>Sets the value of an entry from a text, as the edit box does, without a message box on an invalid text.</summary>
    internal bool NTSetEntryText(GridEntry entry, string? text)
    {
        if (!entry.IsTextEditable)
        {
            return false;
        }

        object? value;
        try
        {
            value = entry.ConvertTextToValue(text ?? string.Empty);
        }
        catch (Exception)
        {
            return false;
        }

        return CommitValue(entry, value);
    }

    /// <summary>The accessible object of the view: a table of the entries.</summary>
    internal sealed class NTPropertyGridViewAccessibleObject : ControlAccessibleObject
    {
        private readonly PropertyGridView _view;
        private readonly ConditionalWeakTable<GridEntry, NTGridEntryAccessibleObject> _entries = [];

        public NTPropertyGridViewAccessibleObject(PropertyGridView view) : base(view) => _view = view;

        public override AccessibleRole Role => _view.AccessibleRole != AccessibleRole.Default ? _view.AccessibleRole : AccessibleRole.Table;

        public override string? Name
        {
            get => _view.AccessibleName ?? SR.PropertyGridDefaultAccessibleName;
            set => base.Name = value;
        }

        internal NTGridEntryAccessibleObject Of(GridEntry entry) => _entries.GetValue(entry, e => new NTGridEntryAccessibleObject(this, _view, e));

        public override int GetChildCount() => _view.NTAllGridEntries.Count;

        public override AccessibleObject? GetChild(int index)
        {
            IReadOnlyList<GridEntry> entries = _view.NTAllGridEntries;
            return index >= 0 && index < entries.Count ? Of(entries[index]) : null;
        }

        public override AccessibleObject? GetFocused()
            => _view.FocusInside && _view.SelectedGridEntry is { } entry ? Of(entry) : base.GetFocused();

        public override AccessibleObject? GetSelected() => _view.SelectedGridEntry is { } entry ? Of(entry) : null;

        internal override (int Rows, int Columns) NTTableSize => (_view.NTAllGridEntries.Count, 1);
    }

    /// <summary>An entry of the view (a category or a property).</summary>
    internal sealed class NTGridEntryAccessibleObject : AccessibleObject
    {
        private readonly NTPropertyGridViewAccessibleObject _parent;
        private readonly PropertyGridView _view;
        private readonly GridEntry _entry;

        internal NTGridEntryAccessibleObject(NTPropertyGridViewAccessibleObject parent, PropertyGridView view, GridEntry entry)
        {
            _parent = parent;
            _view = view;
            _entry = entry;
        }

        private bool IsCategory => _entry is CategoryGridEntry;

        public override AccessibleObject? Parent => _parent;

        public override AccessibleRole Role => AccessibleRole.Row;

        public override string? Name
        {
            get => _entry.PropertyLabel;
            set { }
        }

        public override string? Value
        {
            get
            {
                if (IsCategory)
                {
                    return null;
                }

                try
                {
                    return _entry.GetPropertyTextValue();
                }
                catch (Exception)
                {
                    return null;
                }
            }

            set => _view.NTSetEntryText(_entry, value);
        }

        public override string? Description => _entry.PropertyDescription;

        public override string? DefaultAction
            => _entry.Expandable ? (_entry.InternalExpanded ? SR.AccessibleActionCollapse : SR.AccessibleActionExpand) : null;

        public override Rectangle Bounds
        {
            get
            {
                if (!_view.IsHandleCreated || !_view.Visible)
                {
                    return Rectangle.Empty;
                }

                Rectangle label = _view.NTGetItemBounds(_entry, value: false);
                Rectangle value = _view.NTGetItemBounds(_entry, value: true);
                Rectangle row = label.IsEmpty ? value : value.IsEmpty ? label : Rectangle.Union(label, value);
                return row.IsEmpty ? Rectangle.Empty : _view.RectangleToScreen(row);
            }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates states = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (!_view.Enabled)
                {
                    states |= AccessibleStates.Unavailable;
                }

                if (_view.SelectedGridEntry == _entry)
                {
                    states |= AccessibleStates.Selected;
                    if (_view.FocusInside)
                    {
                        states |= AccessibleStates.Focused;
                    }
                }

                if (_entry.Expandable)
                {
                    states |= _entry.InternalExpanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                }

                if (!IsCategory && !_entry.IsTextEditable)
                {
                    states |= AccessibleStates.ReadOnly;
                }

                return states;
            }
        }

        public override void DoDefaultAction()
        {
            if (_entry.Expandable)
            {
                _view.SetExpand(_entry, !_entry.InternalExpanded);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & AccessibleSelection.TakeFocus) != 0 && _view.CanFocus)
            {
                _view.Focus();
            }

            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
            {
                _view.SelectGridEntry(_entry, pageIn: true);
            }
        }

        internal override PlatformAccessibleActions NTGetActions(AccessibleRole role, AccessibleStates states, string? defaultAction)
        {
            if ((states & AccessibleStates.Unavailable) != 0)
            {
                return PlatformAccessibleActions.None;
            }

            PlatformAccessibleActions actions = PlatformAccessibleActions.Select | PlatformAccessibleActions.Focus | PlatformAccessibleActions.ScrollIntoView;
            if (_entry.Expandable)
            {
                actions |= PlatformAccessibleActions.Expand | PlatformAccessibleActions.Collapse;
            }

            if (!IsCategory && _entry.IsTextEditable)
            {
                actions |= PlatformAccessibleActions.SetValue;
            }

            return actions;
        }

        internal override bool NTPerform(PlatformAccessibleAction action, string? text, double value)
        {
            switch (action)
            {
                case PlatformAccessibleAction.Expand:
                case PlatformAccessibleAction.Collapse:
                    if (_entry.Expandable && _entry.InternalExpanded != (action == PlatformAccessibleAction.Expand))
                    {
                        _view.SetExpand(_entry, action == PlatformAccessibleAction.Expand);
                    }

                    return _entry.Expandable;
                case PlatformAccessibleAction.SetValue:
                    return _view.NTSetEntryText(_entry, text);
                case PlatformAccessibleAction.Focus:
                    Select(AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection);
                    return true;
                default:
                    return base.NTPerform(action, text, value);
            }
        }

        internal override bool NTScrollIntoView()
        {
            _view.SelectGridEntry(_entry, pageIn: true);
            return true;
        }

        internal override (int Index, int Count) NTItemPosition
        {
            get
            {
                IReadOnlyList<GridEntry> entries = _view.NTAllGridEntries;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i] == _entry)
                    {
                        return (i, entries.Count);
                    }
                }

                return (-1, entries.Count);
            }
        }

        // The rows of the view's table: one column (UI Automation's GridItem of the upstream entries).
        internal override (int Row, int Column) NTCellPosition => NTItemPosition.Index is >= 0 and int row ? (row, 0) : (-1, -1);
    }
}
