// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Layout;
using System.Windows.Forms.VisualStyles;

namespace System.Windows.Forms;

// The native COMBOBOX behind ComboBox, rebuilt from managed parts:
//  - the edit field of the DropDown and Simple styles is the managed EDIT engine (NTTextEditor);
//  - the list is the managed LISTBOX engine (NTListBox): shown in a popup window (NTListPopup, the ComboLBox of
//    Windows) for the DropDown and DropDownList styles, below the edit field for the Simple style;
//  - the notifications (CBN_DROPDOWN, CBN_CLOSEUP, CBN_SELCHANGE, CBN_SELENDOK, CBN_EDITUPDATE, CBN_EDITCHANGE) are
//    raised where the native control raised them, and handled like ComboBox.WmReflectCommand did;
//  - the field is painted with the COMBOBOX theme parts (or the FlatComboAdapter for the Flat and Popup styles);
//  - AutoComplete (SHAutoComplete on Windows) is NTAutoComplete.
public partial class ComboBox
{
    private NTTextEditor? _ntEditor;
    private NTListBox? _ntList;
    private NTListPopup? _ntPopup;
    private NTAutoComplete? _ntAutoComplete;
    private NTTimer? _ntCaretTimer;
    private NTTimer? _ntDragTimer;
    private bool _ntCaretOn = true;
    private bool _ntDroppedDown;
    private int _ntNotifiedIndex = -1;
    private bool _ntTrackingFromCombo;
    private bool _ntTrackEnteredList;
    private bool _ntMouseInList;
    private bool _ntButtonHot;
    private bool _ntButtonPressed;
    private bool _ntMouseEvents;
    private bool _ntDoubleClickFired;

    /// <summary>
    ///  Adds and removes only the items that have changed in the bound list. The result is that of filling the list again:
    ///  nothing is selected.
    /// </summary>
    private bool NTTryUpdateItems(IList list)
    {
        List<ObjectCollection.Entry> items = Items.InnerList;
        if (_sorted || !TryGetItemsToUpdate(list, items.Count, i => items[i].Item, out int index, out int removed, out int added))
        {
            return false;
        }

        string? text = IsHandleCreated && DropDownStyle != ComboBoxStyle.DropDownList ? WindowText : null;
        _ntList?.ClearSelection();
        _ntNotifiedIndex = -1;
        _selectedIndex = -1;
        ComboBoxAccessibleObject? accessibleObject = IsAccessibilityObjectCreated ? AccessibilityObject as ComboBoxAccessibleObject : null;
        for (int i = index + removed - 1; i >= index; i--)
        {
            accessibleObject?.ItemAccessibleObjects.Remove(items[i]);
            items.RemoveAt(i);
            _ntList?.RemoveAt(i);
        }

        for (int i = index; i < index + added; i++)
        {
            object item = list[i]!;
            items.Insert(i, new ObjectCollection.Entry(item));
            if (IsHandleCreated)
            {
                NativeInsert(i, item);
            }
        }

        if (text is not null)
        {
            WindowText = text;
        }

        if (AutoCompleteSource == AutoCompleteSource.ListItems)
        {
            SetAutoComplete(false, false);
        }

        RefreshTextsLater(NTRefreshTexts);
        return true;
    }

    private void NTRefreshTexts()
    {
        for (int i = 0; i < Items.Count && i < NTList.Count; i++)
        {
            string text = GetItemText(Items[i]) ?? string.Empty;
            if (text != NTList.GetText(i))
            {
                NTList.SetText(i, text);
            }
        }
    }

    /// <summary>The managed list (exists while the handle is created).</summary>
    internal NTListBox NTList => _ntList ?? throw new InvalidOperationException("The combo box handle is not created.");

    /// <summary>The managed list, if the handle is created.</summary>
    internal NTListBox? NTListIfCreated => _ntList;

    /// <summary>The dropdown popup, once the list has been dropped down.</summary>
    internal NTListPopup? NTDropDownPopup => _ntPopup;

    /// <summary>The AutoComplete object, when AutoComplete is enabled on the edit field.</summary>
    internal NTAutoComplete? NTAutoComplete => _ntAutoComplete;

    /// <summary>The edit field engine (DropDown and Simple styles).</summary>
    internal NTTextEditor NTEditor => _ntEditor ??= NTCreateEditor();

    private bool NTHasEdit => DropDownStyle != ComboBoxStyle.DropDownList;

    /// <summary>
    ///  Creates the handle like the messages to the edit (CB_GETEDITSEL, CB_SETEDITSEL) did, so that the selection is
    ///  kept before the combo box is shown. Returns whether the handle exists.
    /// </summary>
    private bool NTEnsureHandle()
    {
        if (!IsHandleCreated && !IsDisposed && !GetState(States.CreatingHandle))
        {
            CreateHandle();
        }

        return IsHandleCreated;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Public members that wrapped window messages
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>Not used: kept for source compatibility (the combo box is managed, see <c>ComboBox.NT.cs</c>).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    /// <summary>Not used: kept for source compatibility (the combo box is managed, see <c>ComboBox.NT.cs</c>).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);

    /// <summary>
    ///  Gets or sets a value indicating whether the combo box is displaying its drop-down portion.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ComboBoxDroppedDownDescr))]
    public bool DroppedDown
    {
        get => IsHandleCreated && _ntDroppedDown;
        set
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            // CB_SHOWDROPDOWN.
            if (value)
            {
                NTDropDown();
            }
            else
            {
                NTCloseUp(commit: false);
            }
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(FlatStyle.Standard)]
    [Localizable(true)]
    [SRDescription(nameof(SR.ComboBoxFlatStyleDescr))]
    public FlatStyle FlatStyle
    {
        get => _flatStyle;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (_flatStyle == value)
            {
                return;
            }

            bool previousUsesModernMetrics = UsesModernComboAdapter;
            _flatStyle = value;
            Properties.RemoveValue(s_propFlatComboAdapter);
            if (previousUsesModernMetrics != UsesModernComboAdapter)
            {
                // FlatStyle.System leaves (or enters) the modern field: its height and layout change.
                ResetHeightCache();
                CommonProperties.xClearPreferredSizeCache(this);
                NTUpdateHeight();
                NTLayout();
            }

            Invalidate();
        }
    }

    /// <summary>Whether the combo box (its edit field or list) has the focus.</summary>
    public override bool Focused => base.Focused;

    internal bool MouseIsOver
    {
        get => _mouseOver;
        set
        {
            if (_mouseOver != value)
            {
                _mouseOver = value;
                if (!value)
                {
                    _ntButtonHot = false;
                }

                Invalidate();
            }
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ComboBoxSelectedTextDescr))]
    [AllowNull]
    public string SelectedText
    {
        get => DropDownStyle == ComboBoxStyle.DropDownList ? string.Empty : Text.Substring(SelectionStart, SelectionLength);
        set
        {
            if (DropDownStyle != ComboBoxStyle.DropDownList)
            {
                CreateControl();
                if (IsHandleCreated)
                {
                    // EM_REPLACESEL: an edit made through the API notifies like the user's (CBN_EDITCHANGE).
                    NTTextEditor editor = NTEditor;
                    editor.Replace(editor.SelectionStart, editor.SelectionLength, value ?? string.Empty);
                }
            }
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ComboBoxSelectionLengthDescr))]
    public int SelectionLength
    {
        get => NTHasEdit && NTEnsureHandle() ? NTEditor.SelectionLength : 0;
        set
        {
            // SelectionLength can be negative...
            Select(SelectionStart, value);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ComboBoxSelectionStartDescr))]
    public int SelectionStart
    {
        get => NTHasEdit && NTEnsureHandle() ? NTEditor.SelectionStart : 0;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            Select(value, SelectionLength);
        }
    }

    /// <summary>Selects a range of text in the editable portion of the combo box (CB_SETEDITSEL).</summary>
    public void Select(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);

        // the Length can be negative to support Selecting in the "reverse" direction..
        // but start + length cannot be negative... this means Length is far negative...
        ArgumentOutOfRangeException.ThrowIfLessThan(length, -start);

        int end = start + length;
        if (NTHasEdit && NTEnsureHandle())
        {
            NTEditor.Select(start, end);
        }
    }

    // The edit field and the list with the items: ComboBox.NT.Accessibility.cs.
    protected override AccessibleObject CreateAccessibilityInstance() => new ComboBoxAccessibleObject(this);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _autoCompleteCustomSource?.CollectionChanged -= OnAutoCompleteCustomSourceChanged;
            _ntCaretTimer?.Stop();
            _ntDragTimer?.Stop();
            _ntAutoComplete?.Dispose();
            _ntAutoComplete = null;
            _ntPopup?.Dispose();
            _ntPopup = null;
            _ntList?.Dispose();
            NTDisposeEditMenu();
        }

        base.Dispose(disposing);
    }

    private FlatComboAdapter FlatComboBoxAdapter
    {
        get
        {
            if (!Properties.TryGetValue(s_propFlatComboAdapter, out FlatComboAdapter? comboAdapter) || !comboAdapter.IsValid(this))
            {
                comboAdapter = CreateFlatComboAdapterInstance();
                Properties.AddValue(s_propFlatComboAdapter, comboAdapter);
            }

            return comboAdapter;
        }
    }

    internal virtual FlatComboAdapter CreateFlatComboAdapterInstance() => new(this, smallButton: false);

    // ------------------------------------------------------------------------------------------------------------
    // Window text
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  WM_GETTEXT / WM_SETTEXT: the text of the edit field, or the text of the selected item of a drop-down list.
    /// </summary>
    internal override string WindowText
    {
        get
        {
            if (!IsHandleCreated)
            {
                return base.WindowText;
            }

            if (!NTHasEdit)
            {
                int index = _ntList?.CurrentSelection ?? -1;
                return index >= 0 ? _ntList!.GetText(index) : string.Empty;
            }

            return NTEditor.Text;
        }
        set
        {
            value ??= string.Empty;
            base.WindowText = value;
            if (!IsHandleCreated)
            {
                return;
            }

            if (NTHasEdit)
            {
                NTSetEditText(value);
            }
            else
            {
                Invalidate();
            }
        }
    }

    /// <summary>WM_SETTEXT to the edit field: no CBN_EDITCHANGE; the text is selected when the combo has the focus.</summary>
    private void NTSetEditText(string? text)
    {
        if (!NTHasEdit)
        {
            return;
        }

        NTTextEditor editor = NTEditor;
        if (editor.Text != (text ?? string.Empty))
        {
            editor.SetText(text);
        }

        if (Focused)
        {
            editor.SelectAll();
        }

        _ntAutoComplete?.Reset();
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Creation (WM_CREATE) and destruction
    // ------------------------------------------------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NTCreateList();
        _childEdit = NTHasEdit ? new NTChildEditWindow(this) : null;

        // The window was created with its caption: the edit field starts with the text.
        if (NTHasEdit)
        {
            NTEditor.SetText(base.WindowText);
        }

        NTSyncEditor();

        if (Properties.ContainsKey(s_propItemHeight))
        {
            // someone has set the item height - update it
            UpdateItemHeight();
        }

        // Resize a simple style ComboBox on handle creation to respect the requested height.
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            Height = _requestedHeight;
        }

        SetAutoComplete(false, false);

        if (_itemsCollection is not null)
        {
            foreach (object item in _itemsCollection)
            {
                NativeAdd(item);
            }

            // Now update the current selection.
            if (_selectedIndex >= 0)
            {
                NTSetCurrentSelection(_selectedIndex);
                UpdateText();
                _selectedIndex = -1;
            }
        }

        _ntNotifiedIndex = NTList.CurrentSelection;
        NTUpdateHeight();
        NTLayout();
    }

    /// <summary>
    ///  Whether the combo box takes the height it is given instead of the native one (one line of text): the editing
    ///  control of a DataGridView combo cell fills the cell, as the cell's box does when it is not edited.
    /// </summary>
    internal virtual bool NTTakesAnyHeight => false;

    /// <summary>The native combo box resizes itself when its edit or item height changes.</summary>
    private void NTUpdateHeight()
    {
        if (DropDownStyle != ComboBoxStyle.Simple && !NTTakesAnyHeight && Height != GetComboHeight())
        {
            ResetHeightCache();
            Height = GetComboHeight();
        }
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        NTCloseUp(commit: false, notify: false);
        if (Disposing)
        {
            _itemsCollection = null;
            _selectedIndex = -1;
        }
        else
        {
            _selectedIndex = SelectedIndex;
        }

        if (NTHasEdit && _ntEditor is { } editor)
        {
            // Keep the text for the next window.
            base.WindowText = editor.Text;
        }

        _ntAutoComplete?.Close();
        base.OnHandleDestroyed(e);

        _ntPopup?.Dispose();
        _ntPopup = null;
        _ntList?.Dispose();
        _ntList = null;
    }

    private void NTCreateList()
    {
        NTListBox list = new()
        {
            SelectionMode = SelectionMode.One,
            VariableHeight = DrawMode == DrawMode.OwnerDrawVariable,
            VerticalScrollBar = true,
            ItemHeight = DrawMode == DrawMode.Normal ? NTNormalListRowHeight : ItemHeight,
            Enabled = Enabled,
        };

        list.MeasureItem = NTMeasureItem;
        list.Invalidated += rect =>
        {
            if (DropDownStyle == ComboBoxStyle.Simple)
            {
                Rectangle listArea = NTSimpleListClient;
                if (rect is { } r)
                {
                    r.Offset(listArea.Location);
                    r.Intersect(listArea);
                    Invalidate(r);
                }
                else
                {
                    Invalidate(listArea);
                }
            }
        };
        list.ScrollBarsChanged += () =>
        {
            if (DropDownStyle == ComboBoxStyle.Simple)
            {
                Invalidate(NTSimpleListBounds);
            }
        };
        list.SelChange += NTOnListSelChange;
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            // The dropdown styles show the list in a popup, which hosts its overlay scroll indicators.
            list.SetOverlayHost(this, () => NTSimpleListClient.Location);
        }

        _ntList = list;
    }

    /// <summary>The height of the items of a <see cref="DrawMode.Normal"/> combo box (CB_GETITEMHEIGHT): the text.</summary>
    internal int NTNormalItemHeight => ListBox.NTGetTextMetricHeight(Font);

    /// <summary>
    ///  The height of the rows of the list of a <see cref="DrawMode.Normal"/> combo box: the text, with the room of the
    ///  Windows 11 drop-down lists above and below it (<see cref="NTFluentMenu.ListItemPadding"/>) in the drop-down
    ///  styles. <see cref="ItemHeight"/> stays the height of the text, as on Windows.
    /// </summary>
    private int NTNormalListRowHeight
        => NTNormalItemHeight + (DropDownStyle == ComboBoxStyle.Simple ? 0 : 2 * NTFluentMenu.ListItemPadding);

    /// <summary>WM_MEASUREITEM for an item of an owner draw variable list.</summary>
    private int NTMeasureItem(int index)
    {
        if (DrawMode != DrawMode.OwnerDrawVariable)
        {
            return ItemHeight;
        }

        using Graphics graphics = CreateGraphicsInternal();
        MeasureItemEventArgs mie = new(graphics, index, ItemHeight);
        OnMeasureItem(mie);
        return mie.ItemHeight;
    }

    private NTTextEditor NTCreateEditor()
    {
        NTTextEditor editor = new() { Font = Font, Multiline = false };
        _ntEditor = editor;
        editor.TextChanged += NTOnEditorTextChanged;
        editor.SelectionChanged += NTRestartCaretBlink;
        editor.SelectionChanged += () => NTPrimarySelection.OnSelectionChanged(editor, Focused);
        editor.Invalidated += rect =>
        {
            if (rect is { } r)
            {
                Invalidate(Rectangle.Inflate(r, 1, 1));
            }
            else
            {
                Invalidate(NTEditRectangle);
            }
        };
        return editor;
    }

    /// <summary>CB_LIMITTEXT and WM_SETFONT on the edit field.</summary>
    private void NTSyncEditor()
    {
        if (!NTHasEdit)
        {
            return;
        }

        NTTextEditor editor = NTEditor;
        editor.Font = Font;
        editor.MaxLength = MaxLength == 0 ? int.MaxValue : MaxLength;

        // WS_EX_RTLREADING | WS_EX_RIGHT of the edit field.
        bool rightToLeft = RightToLeft == RightToLeft.Yes;
        editor.RightToLeft = rightToLeft;
        editor.Alignment = rightToLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        NTLayout();
    }

    private void NTOnFontChanged()
    {
        if (_ntList is { } list && DrawMode == DrawMode.Normal)
        {
            list.ItemHeight = NTNormalListRowHeight;
        }

        NTSyncEditor();
        NTUpdateHeight();
        NTLayout();
    }

    /// <summary>The ComboBox code changed the item height (CB_SETITEMHEIGHT).</summary>
    private void UpdateItemHeight()
    {
        if (!IsHandleCreated)
        {
            // If we don't create control here we report item heights incorrectly later on.
            CreateControl();
        }

        if (_ntList is not { } list)
        {
            return;
        }

        if (DrawMode == DrawMode.OwnerDrawFixed)
        {
            list.ItemHeight = ItemHeight;
        }
        else if (DrawMode == DrawMode.OwnerDrawVariable)
        {
            list.ItemHeight = ItemHeight;
            using Graphics graphics = CreateGraphicsInternal();
            for (int i = 0; i < Items.Count; i++)
            {
                int original = list.GetItemHeight(i);
                MeasureItemEventArgs mievent = new(graphics, i, original);
                OnMeasureItem(mievent);
                if (mievent.ItemHeight != original)
                {
                    list.SetItemHeight(i, mievent.ItemHeight);
                }
            }
        }

        NTUpdateHeight();
        NTLayout();
        Invalidate();
    }

    private void InvalidateEverything()
    {
        if (IsHandleCreated)
        {
            Invalidate();
            _ntPopup?.Invalidate();
        }
    }

    private void NTInvalidateList()
    {
        Invalidate();
        _ntPopup?.Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Native list operations (CB_ADDSTRING, CB_INSERTSTRING, CB_DELETESTRING, CB_RESETCONTENT, CB_GETLBTEXT)
    // ------------------------------------------------------------------------------------------------------------

    private int NativeAdd(object item)
    {
        Debug.Assert(IsHandleCreated, "Shouldn't be calling Native methods before the handle is created.");
        return NTList.Add(GetItemText(item));
    }

    private void NativeClear()
    {
        Debug.Assert(IsHandleCreated, "Shouldn't be calling Native methods before the handle is created.");
        string? saved = null;
        if (DropDownStyle != ComboBoxStyle.DropDownList)
        {
            saved = WindowText;
        }

        NTList.Clear();
        _ntNotifiedIndex = -1;
        if (saved is not null)
        {
            WindowText = saved;
        }

        Invalidate();
    }

    private string NativeGetItemText(int index) => NTList.GetText(index);

    private int NativeInsert(int index, object item)
    {
        Debug.Assert(IsHandleCreated, "Shouldn't be calling Native methods before the handle is created.");
        int insertIndex = NTList.Insert(index, GetItemText(item));
        Debug.Assert(insertIndex == index, $"NativeComboBox inserted at {insertIndex} not the requested index of {index}");
        if (_ntNotifiedIndex >= index)
        {
            _ntNotifiedIndex++;
        }

        return insertIndex;
    }

    private void NativeRemoveAt(int index)
    {
        Debug.Assert(IsHandleCreated, "Shouldn't be calling Native methods before the handle is created.");

        // Windows combo does not invalidate the selected region if you remove the currently selected item.
        if (DropDownStyle == ComboBoxStyle.DropDownList && SelectedIndex == index)
        {
            Invalidate();
        }

        NTList.RemoveAt(index);
        if (_ntNotifiedIndex == index)
        {
            _ntNotifiedIndex = -1;
        }
        else if (_ntNotifiedIndex > index)
        {
            _ntNotifiedIndex--;
        }
    }

    /// <summary>CB_SETCURSEL: selects an item without notification.</summary>
    private void NTSetCurrentSelection(int index)
    {
        if (_ntList is not { } list)
        {
            return;
        }

        list.SetCurrentSelection(index);
        _ntNotifiedIndex = list.CurrentSelection;
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // AutoComplete (SHAutoComplete)
    // ------------------------------------------------------------------------------------------------------------

    private void SetAutoComplete(bool reset, bool recreate)
    {
        _ = reset;
        _ = recreate;
        if (!IsHandleCreated)
        {
            return;
        }

        // The DropDownList style completes in InterceptAutoCompleteKeystroke; the edit styles use the AutoComplete object.
        if (AutoCompleteMode == AutoCompleteMode.None || !NTHasEdit || AutoCompleteSource == AutoCompleteSource.None)
        {
            if (_ntAutoComplete is { } existing)
            {
                existing.Close();
                existing.Mode = AutoCompleteMode.None;
            }

            return;
        }

        if (_ntAutoComplete is null)
        {
            _ntAutoComplete = new NTAutoComplete(this, () => NTEditor);
            _ntAutoComplete.Accepted += () => NotifyAutoComplete(true);
        }

        _ntAutoComplete.Mode = AutoCompleteMode;
        _ntAutoComplete.Source = AutoCompleteSource;
        _ntAutoComplete.Strings = AutoCompleteSource switch
        {
            AutoCompleteSource.CustomSource => () => _autoCompleteCustomSource is { } custom ? custom.Cast<string?>() : [],
            AutoCompleteSource.ListItems => GetStringsForAutoComplete,
            _ => null,
        };
    }

    internal override void NTObserveKeyDown(Keys keyData)
    {
        // Enter accepts the text: the URL history and the most recently used list record it.
        if (keyData == Keys.Return && NTHasEdit && _ntAutoComplete is { } autoComplete)
        {
            autoComplete.OnTextAccepted(Text);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Notifications (WmReflectCommand)
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>CBN_SELCHANGE.</summary>
    private void NTNotifySelChange()
    {
        _ntNotifiedIndex = _ntList?.CurrentSelection ?? -1;
        UpdateText();
        if (!NTHasEdit)
        {
            // A drop-down list shows the text of its selection, and repaints when the selection changes (as Windows'
            // combo box does). UpdateText may not: the text is read from the selection, so setting it to the new
            // selection's text is no change, and WindowText's repaint never runs (Up/Down in a closed combo box).
            Invalidate();
        }

        OnSelectedIndexChanged(EventArgs.Empty);
    }

    /// <summary>CBN_SELENDOK.</summary>
    private void NTNotifySelEndOk() => OnSelectionChangeCommittedInternal(EventArgs.Empty);

    /// <summary>CBN_DROPDOWN.</summary>
    private void NTNotifyDropDown()
    {
        _currentText = Text;
        _dropDown = true;
        OnDropDown(EventArgs.Empty);
    }

    /// <summary>CBN_CLOSEUP.</summary>
    private void NTNotifyCloseUp()
    {
        OnDropDownClosed(EventArgs.Empty);
        if (FormattingEnabled && Text != _currentText && _dropDown)
        {
            OnTextChanged(EventArgs.Empty);
        }

        _dropDown = false;
    }

    /// <summary>The user changed the selection of the list (keyboard, mouse, type-ahead).</summary>
    private void NTOnListSelChange()
    {
        if (_ntList is not { } list || list.CurrentSelection == _ntNotifiedIndex)
        {
            return;
        }

        if (!_ntDroppedDown)
        {
            // A closed combo (or the list of a simple one) commits each change: CBN_SELENDOK, then CBN_SELCHANGE.
            NTNotifySelEndOk();
        }

        NTNotifySelChange();
        if (NTHasEdit && Focused)
        {
            NTEditor.SelectAll();
        }
    }

    /// <summary>The user edited the text of the edit field: CBN_EDITUPDATE, the list follows, CBN_EDITCHANGE.</summary>
    private void NTOnEditorTextChanged()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        bool fromAutoComplete = _ntAutoComplete?.IsUpdating == true;
        OnTextUpdate(EventArgs.Empty);
        if (!fromAutoComplete)
        {
            NTUpdateListFromEdit(select: _ntDroppedDown);
        }

        OnTextChanged(EventArgs.Empty);
        Invalidate(NTEditRectangle);
        if (!fromAutoComplete)
        {
            _ntAutoComplete?.OnUserTextChanged();
        }
    }

    /// <summary>
    ///  CBUpdateLBox: the list follows the edit text. The item starting with the text is selected when the list is
    ///  dropped down; otherwise the selection is removed and the item is only scrolled into view.
    /// </summary>
    private int NTUpdateListFromEdit(bool select)
    {
        if (_ntList is not { } list)
        {
            return -1;
        }

        string text = NTEditor.Text;
        int index = text.Length > 0 ? list.FindPrefix(text, 0) : -1;
        list.SetCurrentSelection(select ? index : -1);
        if (!select)
        {
            _ntNotifiedIndex = list.CurrentSelection;
        }

        list.CaretIndex = Math.Max(0, Math.Min(index, list.Count - 1));
        list.TopIndex = Math.Max(0, index);
        return index;
    }

    // ------------------------------------------------------------------------------------------------------------
    // Drop down and close up
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>CBDropDown: notifies CBN_DROPDOWN and shows the list below (or above) the combo box.</summary>
    private void NTDropDown()
    {
        if (_ntDroppedDown || DropDownStyle == ComboBoxStyle.Simple || !IsHandleCreated || _ntList is null)
        {
            return;
        }

        if (CanFocus && !Focused)
        {
            Focus();
        }

        _ntDroppedDown = true;
        NTNotifyDropDown();
        if (!_ntDroppedDown || _ntList is not { } list || IsDisposed)
        {
            return;
        }

        if (NTHasEdit)
        {
            // The item matching the edit text is selected and its text goes in the edit field.
            int index = NTUpdateListFromEdit(select: true);
            if (index >= 0)
            {
                NTSetEditText(list.GetText(index));
            }
        }

        if (DrawMode == DrawMode.Normal)
        {
            // The theme may have changed since the list was created (the rows of the Windows 11 lists are taller).
            list.ItemHeight = NTNormalListRowHeight;
        }

        _ntNotifiedIndex = list.CurrentSelection;
        _ntPopup ??= NTCreatePopup(list);
        NTListPopup popup = _ntPopup;
        popup.List = list;
        popup.ListBackColor = BackColor;
        popup.Font = Font;

        // The list of a right-to-left combo box has its scroll bar on the left and opens from the right edge.
        bool rightToLeft = RightToLeft == RightToLeft.Yes;
        popup.RightToLeft = rightToLeft ? RightToLeft.Yes : RightToLeft.No;

        Rectangle anchor = RectangleToScreen(ClientRectangle);
        Size size = NTGetDropDownSize(list);
        popup.NTShowPopup(this, NTPopupManager.PlaceNear(anchor, size, alignRight: rightToLeft), new NTPopupOptions
        {
            AutoClose = true,
            ConsumeOutsideClick = true,
            TakesKeyboard = false,
            ExcludedScreenArea = anchor,
        });

        if (list.CurrentSelection >= 0)
        {
            list.EnsureVisible(list.CurrentSelection);
        }

        Invalidate();
    }

    private Size NTGetDropDownSize(NTListBox list)
    {
        int width = Math.Max(DropDownWidth, Width);
        int height = GetCalculatedDropDownHeight();
        if (DrawMode == DrawMode.Normal && DropDownHeight == DefaultDropDownHeight)
        {
            // MaxDropDownItems rows of the list, which can be taller than ItemHeight (NTNormalListRowHeight).
            height = (list.ItemHeight * Math.Min(Math.Max(list.Count, 1), MaxDropDownItems)) + 2;
        }
        else if (DrawMode == DrawMode.OwnerDrawVariable && DropDownHeight == DefaultDropDownHeight)
        {
            height = 2;
            int count = Math.Min(Math.Max(list.Count, 1), MaxDropDownItems);
            for (int i = 0; i < count; i++)
            {
                height += list.Count > 0 ? list.GetItemHeight(i) : ItemHeight;
            }
        }

        int itemHeight = list.ItemHeight;
        if (_integralHeight && DrawMode != DrawMode.OwnerDrawVariable && itemHeight > 0)
        {
            // Without CBS_NOINTEGRALHEIGHT the list shows whole items.
            int inner = height - 2;
            if (inner > itemHeight)
            {
                inner -= inner % itemHeight;
            }

            height = inner + 2;
        }

        return new Size(width, Math.Max(height, itemHeight + 2));
    }

    private NTListPopup NTCreatePopup(NTListBox list)
    {
        NTListPopup popup = new(list, NTDrawListItem);
        popup.ItemClicked += index =>
        {
            if (_ntList is { } l)
            {
                l.SetCurrentSelection(index);
            }

            NTCloseUp(commit: true);
        };
        popup.CloseRequested += _ => NTCloseUp(commit: false);
        return popup;
    }

    /// <summary>
    ///  CBRollUp: hides the list. A commit notifies CBN_SELENDOK and the selection change (CBN_SELCHANGE); a cancel
    ///  puts back the last notified selection. Then CBN_CLOSEUP.
    /// </summary>
    private void NTCloseUp(bool commit, bool notify = true)
    {
        if (!_ntDroppedDown)
        {
            return;
        }

        _ntDroppedDown = false;
        _ntTrackingFromCombo = false;
        if (_ntList is { } list && notify)
        {
            if (commit)
            {
                NTNotifySelEndOk();
                if (list.CurrentSelection != _ntNotifiedIndex)
                {
                    NTNotifySelChange();
                }
            }
            else if (list.CurrentSelection != _ntNotifiedIndex)
            {
                list.SetCurrentSelection(_ntNotifiedIndex);
            }
        }

        if (_ntPopup is { } popup && popup.NTIsPopupOpen)
        {
            popup.NTHidePopup();
        }

        if (IsDisposed)
        {
            return;
        }

        if (NTHasEdit && Focused && _ntEditor is { } editor)
        {
            editor.SelectAll();
        }

        Invalidate();
        if (notify)
        {
            NTNotifyCloseUp();
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The width of the dropdown button.</summary>
    private static int NTButtonWidth => SystemInformation.NTClassicScrollBarSize;

    /// <summary>The height of the edit field of a simple combo box.</summary>
    private int NTSimpleEditHeight => Math.Min(Height, GetComboHeight());

    /// <summary>The dropdown button (empty for the simple style).</summary>
    internal Rectangle NTButtonRectangle
    {
        get
        {
            if (DropDownStyle == ComboBoxStyle.Simple)
            {
                return Rectangle.Empty;
            }

            if (UsesModernComboAdapter)
            {
                return ModernButtonRectangle;
            }

            Rectangle client = ClientRectangle;
            int width = Math.Min(NTButtonWidth, Math.Max(0, client.Width - 2));
            int x = RightToLeft == RightToLeft.Yes ? 1 : client.Width - 1 - width;
            return new Rectangle(x, 1, width, Math.Max(0, client.Height - 2));
        }
    }

    /// <summary>The edit field or, for a drop-down list, the area of the selected item.</summary>
    internal Rectangle NTEditRectangle
    {
        get
        {
            if (UsesModernComboAdapter)
            {
                return ModernEditRectangle;
            }

            Rectangle client = ClientRectangle;
            if (DropDownStyle == ComboBoxStyle.Simple)
            {
                return new Rectangle(3, 3, Math.Max(0, client.Width - 6), Math.Max(0, NTSimpleEditHeight - 6));
            }

            Rectangle button = NTButtonRectangle;
            int left = RightToLeft == RightToLeft.Yes ? button.Right + 1 : 3;
            int right = RightToLeft == RightToLeft.Yes ? client.Width - 3 : button.Left - 1;
            return new Rectangle(left, 3, Math.Max(0, right - left), Math.Max(0, client.Height - 6));
        }
    }

    /// <summary>The list of a simple combo box, with its border.</summary>
    private Rectangle NTSimpleListBounds
    {
        get
        {
            int top = NTSimpleEditHeight;
            return new Rectangle(0, top, Width, Math.Max(0, Height - top));
        }
    }

    /// <summary>The list of a simple combo box inside its border (list coordinates origin).</summary>
    internal Rectangle NTSimpleListClient
    {
        get
        {
            Rectangle bounds = NTSimpleListBounds;
            return Rectangle.Inflate(bounds, -1, -1);
        }
    }

    private void NTLayout()
    {
        if (NTHasEdit && _ntEditor is { } editor)
        {
            Rectangle edit = NTEditRectangle;
            int lineHeight = editor.LineHeight;
            editor.TextArea = new Rectangle(edit.X + 1, edit.Y + Math.Max(0, (edit.Height - lineHeight) / 2), Math.Max(0, edit.Width - 2), Math.Min(edit.Height, lineHeight));
        }

        if (DropDownStyle == ComboBoxStyle.Simple && _ntList is { } list)
        {
            list.Size = NTSimpleListClient.Size;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        NTLayout();
        Invalidate();
    }

    protected override void OnParentBackColorChanged(EventArgs e)
    {
        base.OnParentBackColorChanged(e);
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            Invalidate();
        }
    }

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);
        NTSyncEditor();
        NTLayout();
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (_ntList is { } list)
        {
            list.Enabled = Enabled;
        }

        if (!Enabled)
        {
            NTCloseUp(commit: false);
        }

        base.OnEnabledChanged(e);
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>The theme state of the field: 1 normal, 2 hot, 3 pressed/focused, 4 disabled.</summary>
    private int NTFieldState => !Enabled ? 4 : _ntDroppedDown || _ntButtonPressed ? 3 : Focused && NTHasEdit ? 3 : MouseIsOver ? 2 : 1;

    // Whether a BackColor of the application is painted over the theme's box: not when it is the theme's own fill (the
    // DataGridView sets the cell's color on its editor), where it would only cover the corners of a rounded border.
    private bool NTPaintsOwnBackColor(int part, int state)
    {
        if (!ShouldSerializeBackColor())
        {
            return false;
        }

        Color? fill = NTVisualStyles.GetColor("COMBOBOX", part, state, ColorProperty.FillColor);
        return fill is null || fill.Value.ToArgb() != BackColor.ToArgb();
    }

    // The inside of the theme's box (its content area), where a BackColor of the application is painted: a theme whose
    // border is inset or rounded keeps it (a fill one pixel in covered it).
    private static Rectangle NTInsideBorder(int part, int state, Rectangle client)
    {
        Rectangle content = NTVisualStyles.GetContentRectangle("COMBOBOX", part, state, client);
        return content.Width > 0 && content.Height > 0 && client.Contains(content) ? content : Rectangle.Inflate(client, -1, -1);
    }

    internal override bool NTPaintNativeClient(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            NTPaintSimple(g, e.ClipRectangle);
            return true;
        }

        if (UsesModernComboAdapter)
        {
            NTPaintModern(g, e.ClipRectangle);
            return true;
        }

        Rectangle client = ClientRectangle;
        Rectangle button = NTButtonRectangle;
        bool flat = FlatStyle is FlatStyle.Flat or FlatStyle.Popup;
        int state = NTFieldState;

        if (flat)
        {
            g.FillRectangle(NTThemeBrushes.Brush(Enabled ? BackColor : SystemColors.Control), client);
        }
        else if (NTHasEdit)
        {
            int fieldState = state switch { 3 => 3, 4 => 4, 2 => 2, _ => 1 };
            NTVisualStyles.DrawBackground(g, "COMBOBOX", 4, fieldState, client);
            if (Enabled && NTPaintsOwnBackColor(4, fieldState))
            {
                g.FillRectangle(NTThemeBrushes.Brush(BackColor), NTInsideBorder(4, fieldState, client));
            }
        }
        else
        {
            NTVisualStyles.DrawBackground(g, "COMBOBOX", 5, state, client);
            NTSetPaintedHalo("COMBOBOX", 5, state, client);
            if (Enabled && NTPaintsOwnBackColor(5, state))
            {
                g.FillRectangle(NTThemeBrushes.Brush(BackColor), NTInsideBorder(5, state, client));
            }
        }

        if (NTHasEdit)
        {
            NTPaintEdit(g, e.ClipRectangle);
        }
        else
        {
            NTPaintSelectedItem(g);
        }

        if (flat)
        {
            FlatComboBoxAdapter.DrawFlatCombo(this, g);
        }
        else
        {
            int buttonState = !Enabled ? 4 : _ntDroppedDown || _ntButtonPressed ? 3 : _ntButtonHot || (!NTHasEdit && MouseIsOver) ? 2 : 1;
            NTVisualStyles.DrawBackground(g, "COMBOBOX", RightToLeft == RightToLeft.Yes ? 7 : 6, buttonState, button);
        }

        return true;
    }

    private void NTPaintEdit(Graphics g, Rectangle clip)
    {
        Color back = Enabled ? BackColor : SystemColors.Control;
        Color fore = Enabled ? ForeColor : SystemColors.GrayText;
        if (!Enabled)
        {
            g.FillRectangle(NTThemeBrushes.Brush(back), NTEditRectangle);
        }

        NTEditor.Paint(g, clip, fore, back, Focused, Focused && Enabled && _ntCaretOn);
    }

    /// <summary>The selected item of a drop-down list (WM_DRAWITEM with ODS_COMBOBOXEDIT for owner draw combo boxes).</summary>
    private void NTPaintSelectedItem(Graphics g)
    {
        Rectangle rect = NTEditRectangle;
        int lineHeight = GetComboHeight() - 6;
        if (NTTakesAnyHeight && rect.Height > lineHeight && lineHeight > 0)
        {
            // Taller than a native combo box (a DataGridView cell's editor): the item stays one line high, centered.
            rect = new Rectangle(rect.X, rect.Y + ((rect.Height - lineHeight) / 2), rect.Width, lineHeight);
        }
        int index = _ntList?.CurrentSelection ?? -1;
        bool focused = Focused && !_ntDroppedDown;
        DrawItemState state = DrawItemState.ComboBoxEdit;
        if (focused)
        {
            state |= DrawItemState.Selected | DrawItemState.Focus;
        }

        if (!Enabled)
        {
            state |= DrawItemState.Disabled;
        }

        if (!ShowFocusCues)
        {
            state |= DrawItemState.NoFocusRect;
        }

        if (DrawMode != DrawMode.Normal)
        {
            Drawing.Drawing2D.GraphicsState saved = g.Save();
            try
            {
                g.SetClip(rect, Drawing.Drawing2D.CombineMode.Intersect);
                using DrawItemEventArgs e = new(g, Font, rect, index, state, ForeColor, BackColor);
                OnDrawItem(e);
            }
            finally
            {
                g.Restore(saved);
            }

            return;
        }

        Color fore = !Enabled ? SystemColors.GrayText : ForeColor;
        Color back = BackColor;
        if (focused && Enabled)
        {
            back = SystemColors.Highlight;
            fore = SystemColors.HighlightText;
            g.FillRectangle(NTThemeBrushes.Brush(back), rect);
        }

        string text = index >= 0 ? _ntList!.GetText(index) : string.Empty;
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        Rectangle textRect = Rectangle.Inflate(rect, -1, 0);
        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
        }

        TextRenderer.DrawText(g, text, Font, textRect, fore, focused && Enabled ? back : Color.Empty, flags);
        if (focused && (state & DrawItemState.NoFocusRect) == 0)
        {
            ControlPaint.DrawFocusRectangle(g, rect, fore, back);
        }
    }

    private void NTPaintSimple(Graphics g, Rectangle clip)
    {
        // The parent's background shows below the parts (WmEraseBkgnd).
        Rectangle client = ClientRectangle;
        Color parentBack = ParentInternal?.BackColor ?? SystemColors.Control;
        g.FillRectangle(NTThemeBrushes.Brush(parentBack), client);

        Rectangle editBounds = new(0, 0, client.Width, NTSimpleEditHeight);
        if (UsesModernComboAdapter)
        {
            NTPaintModern(g, clip);
        }
        else
        {
            NTBorders.PaintThemedEditBorder(g, editBounds, Enabled, Focused, MouseIsOver);
            g.FillRectangle(NTThemeBrushes.Brush(Enabled ? BackColor : SystemColors.Control), Rectangle.Inflate(editBounds, -1, -1));
            NTPaintEdit(g, clip);
        }

        if (_ntList is not { } list)
        {
            return;
        }

        Rectangle listBounds = NTSimpleListBounds;
        if (listBounds.Height <= 0)
        {
            return;
        }

        NTBorders.PaintThemedEditBorder(g, listBounds, Enabled, focused: false, hot: false);
        Rectangle listClient = NTSimpleListClient;
        Drawing.Drawing2D.GraphicsState state = g.Save();
        try
        {
            g.TranslateTransform(listClient.X, listClient.Y);
            g.IntersectClip(new Rectangle(Point.Empty, listClient.Size));
            Rectangle listClip = clip;
            listClip.Offset(-listClient.X, -listClient.Y);
            list.Focused = false;
            list.Paint(g, listClip, BackColor, NTDrawListItem);
            list.PaintScrollBars(g);
        }
        finally
        {
            g.Restore(state);
        }
    }

    /// <summary>WM_DRAWITEM for the items of the list.</summary>
    private void NTDrawListItem(Graphics g, int index, Rectangle bounds, DrawItemState state)
    {
        if (index < 0)
        {
            return;
        }

        if (DrawMode != DrawMode.Normal)
        {
            Drawing.Drawing2D.GraphicsState saved = g.Save();
            try
            {
                g.SetClip(bounds, Drawing.Drawing2D.CombineMode.Intersect);
                using DrawItemEventArgs e = new(g, Font, bounds, index, state, ForeColor, BackColor);
                OnDrawItem(e);
            }
            finally
            {
                g.Restore(saved);
            }

            return;
        }

        bool selected = (state & DrawItemState.Selected) != 0;
        if (DropDownStyle != ComboBoxStyle.Simple && NTFluentMenu.IsEnabled)
        {
            // Windows 11: the item under the mouse gets the subtle rounded highlight, the chosen item the accent pill.
            bool rtl = RightToLeft == RightToLeft.Yes;
            Color fluentFore = NTFluentMenu.PaintListItem(g, bounds, BackColor, Enabled ? ForeColor : SystemColors.GrayText, selected, index == _ntNotifiedIndex, rtl);
            TextFormatFlags fluentFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
            Rectangle fluentText = new(bounds.X + NTFluentMenu.ListTextIndent, bounds.Y, bounds.Width - NTFluentMenu.ListTextIndent, bounds.Height);
            if (rtl)
            {
                fluentFlags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
                fluentText.X = bounds.X;
            }

            TextRenderer.DrawText(g, _ntList!.GetText(index), Font, fluentText, fluentFore, fluentFlags);
            return;
        }

        Color back = selected ? SystemColors.Highlight : BackColor;
        Color fore = selected ? SystemColors.HighlightText : Enabled ? ForeColor : SystemColors.GrayText;
        if (selected)
        {
            g.FillRectangle(NTThemeBrushes.Brush(back), bounds);
        }

        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
        Rectangle text = new(bounds.X + 2, bounds.Y, bounds.Width - 2, bounds.Height);
        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
            text.X = bounds.X;
        }

        TextRenderer.DrawText(g, _ntList!.GetText(index), Font, text, fore, back, flags);
    }

    // ------------------------------------------------------------------------------------------------------------
    // Caret of the edit field
    // ------------------------------------------------------------------------------------------------------------

    private void NTRestartCaretBlink()
    {
        _ntCaretOn = true;
        if (!Focused || !NTHasEdit)
        {
            return;
        }

        int blink = SystemInformation.CaretBlinkTime;
        if (blink > 0)
        {
            _ntCaretTimer ??= new NTTimer(NTOnCaretTimer);
            _ntCaretTimer.Interval = blink;
            _ntCaretTimer.Stop();
            _ntCaretTimer.Start();
        }

        Invalidate(Rectangle.Inflate(NTEditor.CaretBounds, 1, 0));
        NTUpdateTextInputArea();
    }

    private void NTOnCaretTimer()
    {
        if (!Focused || IsDisposed || !NTHasEdit)
        {
            _ntCaretTimer?.Stop();
            _ntCaretOn = true;
            return;
        }

        _ntCaretOn = !_ntCaretOn;
        Invalidate(Rectangle.Inflate(NTEditor.CaretBounds, 1, 0));
    }

    private void NTUpdateTextInputArea()
    {
        if (!Focused || !NTHasEdit || NTTopLevel is not { } window || !IsHandleCreated)
        {
            return;
        }

        window.UpdateTextInputArea(NTClientToSurface(NTEditor.CompositionCaretBounds));
    }

    internal override void NTOnTextComposition(string text, int cursor, int selectionLength)
    {
        if (!NTHasEdit || !Enabled)
        {
            return;
        }

        NTEditor.SetComposition(text, cursor, selectionLength);
        NTUpdateTextInputArea();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Focus
    // ------------------------------------------------------------------------------------------------------------

    private bool _ntFocusingForPaste;

    internal override void NTOnSetFocus()
    {
        base.NTOnSetFocus();
        if (!Focused)
        {
            return;
        }

        if (NTHasEdit && IsHandleCreated)
        {
            // CBN_SETFOCUS: the text of the edit field is selected.
            if (MouseButtons == MouseButtons.None && !_ntFocusingForPaste)
            {
                NTEditor.SelectAll();
            }

            NTRestartCaretBlink();
        }

        Invalidate();
    }

    internal override void NTOnKillFocus()
    {
        NTCloseUp(commit: false);
        _ntAutoComplete?.Close();
        _ntCaretTimer?.Stop();
        if (_ntEditor is { } editor)
        {
            editor.EndComposition();
            editor.MouseUp();
        }

        NTTopLevel?.EndTextInput();
        base.NTOnKillFocus();
        Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------------------------------------------------

    /// <summary>COMBOBOX (and its EDIT) answer WM_GETDLGCODE with DLGC_WANTCHARS | DLGC_WANTARROWS.</summary>
    internal override NTDialogCodes NTDialogCode => NTDialogCodes.WantChars | NTDialogCodes.WantArrows;

    internal override void NTDefaultKeyDown(KeyEventArgs e)
    {
        if (!Enabled || !IsHandleCreated || _ntList is not { } list)
        {
            base.NTDefaultKeyDown(e);
            return;
        }

        Keys keyData = e.KeyData;
        Keys key = keyData & Keys.KeyCode;
        bool alt = (keyData & Keys.Alt) != 0;
        bool control = (keyData & Keys.Control) != 0;

        if (NTHasEdit && _ntAutoComplete is { } autoComplete && autoComplete.HandleKeyDown(keyData))
        {
            return;
        }

        // F4 and Alt+Up/Down toggle the list.
        if (DropDownStyle != ComboBoxStyle.Simple && ((key == Keys.F4 && !alt) || (alt && key is Keys.Up or Keys.Down)))
        {
            if (_ntDroppedDown)
            {
                NTCloseUp(commit: true);
            }
            else
            {
                NTDropDown();
            }

            return;
        }

        if (_ntDroppedDown)
        {
            switch (key)
            {
                case Keys.Escape:
                    NTCloseUp(commit: false);
                    return;
                case Keys.Return:
                    NTCloseUp(commit: true);
                    return;
            }
        }

        if (!alt && !control)
        {
            bool listKey = key is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown
                || (!NTHasEdit && key is Keys.Home or Keys.End or Keys.Left or Keys.Right);
            if (listKey)
            {
                Keys listKeyData = !NTHasEdit && key is Keys.Left or Keys.Right ? (key == Keys.Left ? Keys.Up : Keys.Down) : key;
                if (list.CurrentSelection < 0 && listKeyData is Keys.Up or Keys.Down && list.Count > 0)
                {
                    // Nothing selected: the arrows select the first item.
                    list.SetCurrentSelection(0);
                    NTOnListSelChange();
                }
                else
                {
                    list.HandleKeyDown(listKeyData);
                }

                return;
            }
        }

        if (NTHasEdit)
        {
            NTEditKeyDown(e);
            return;
        }

        base.NTDefaultKeyDown(e);
    }

    private void NTEditKeyDown(KeyEventArgs e)
    {
        Keys keyData = e.KeyData;
        Keys key = keyData & Keys.KeyCode;
        bool shift = (keyData & Keys.Shift) != 0;
        bool control = (keyData & Keys.Control) != 0;
        NTTextEditor editor = NTEditor;
        if ((keyData & Keys.Alt) == 0)
        {
            if (key == Keys.Delete && shift && !control)
            {
                editor.Cut();
                return;
            }

            if (key == Keys.Insert && shift && !control)
            {
                editor.Paste();
                return;
            }

            if (key == Keys.Insert && control && !shift)
            {
                editor.Copy();
                return;
            }

            if (editor.HandleKeyDown(keyData))
            {
                editor.BreakUndoMerge();
                return;
            }
        }

        base.NTDefaultKeyDown(e);
    }

    internal override void NTDefaultKeyPress(KeyPressEventArgs e)
    {
        if (!Enabled || !IsHandleCreated || _ntList is not { } list)
        {
            base.NTDefaultKeyPress(e);
            return;
        }

        if (!NTHasEdit)
        {
            // The list of a drop-down list searches the typed characters.
            if (!list.HandleChar(e.KeyChar))
            {
                base.NTDefaultKeyPress(e);
            }

            return;
        }

        NTTextEditor editor = NTEditor;
        editor.EndComposition();
        switch (e.KeyChar)
        {
            case '\x03':
                editor.Copy();
                return;
            case '\x16':
                editor.Paste();
                return;
            case '\x18':
                editor.Cut();
                return;
            case '\x1a':
                editor.Undo();
                return;
            case '\r':
            case '\x1b':
                return;
        }

        if (!editor.HandleChar(e.KeyChar))
        {
            base.NTDefaultKeyPress(e);
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------------------------------------------------

    private Point NTToSimpleList(Point location)
    {
        Rectangle listClient = NTSimpleListClient;
        return new Point(location.X - listClient.X, location.Y - listClient.Y);
    }

    internal override void NTOnMouseDown(Point location, MouseButtons button, int clicks)
    {
        if (button == MouseButtons.Middle && Enabled && NTHasEdit && !_ntDroppedDown && !NTButtonRectangle.Contains(location)
            && NTEditRectangle.Contains(location) && NTPrimarySelection.Platform is not null)
        {
            // X11: the middle button pastes the PRIMARY selection into the edit field at the click point.
            bool wasFocused = Focused;
            if (CanFocus && !wasFocused)
            {
                // Not the whole text selected on focus (the paste would replace it), even if the button is up by then.
                _ntFocusingForPaste = true;
                try
                {
                    Focus();
                }
                finally
                {
                    _ntFocusingForPaste = false;
                }
            }

            NTPrimarySelection.HandleMiddleClick(NTEditor, location, readOnly: false, wasFocused, text => NTEditor.PasteText(text));
            base.NTOnMouseDown(location, button, clicks);
            return;
        }

        if (button != MouseButtons.Left || !Enabled || !IsHandleCreated || _ntList is not { } list)
        {
            base.NTOnMouseDown(location, button, clicks);
            return;
        }

        _ntMouseEvents = true;
        if (CanFocus && !Focused)
        {
            Focus();

            // As the native combo box (WM_LBUTTONDOWN): when the focus is refused (a Validating handler of the focused
            // control canceled), the press does nothing more: no drop-down, and no second focus request that would
            // raise Validating again (the base mouse down does not ask again for this press).
            if (!Focused)
            {
                base.NTOnMouseDown(location, button, clicks);
                return;
            }
        }

        if (clicks >= 2)
        {
            _ntDoubleClickFired = true;
        }

        bool inButton = NTButtonRectangle.Contains(location);
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            Rectangle listBounds = NTSimpleListBounds;
            if (listBounds.Contains(location))
            {
                Point p = NTToSimpleList(location);
                _ntMouseInList = true;
                if (!list.ScrollBarMouseDown(p, button))
                {
                    list.Focused = Focused;
                    list.MouseDown(p, clicks, Keys.None);
                }
            }
            else
            {
                NTEditMouseDown(location, clicks);
            }
        }
        else if (_ntDroppedDown)
        {
            // A press on the combo box closes the list (the hot item is not chosen).
            NTCloseUp(commit: false);
            if (NTHasEdit && !inButton)
            {
                NTEditMouseDown(location, clicks);
            }
        }
        else if (!NTHasEdit || inButton)
        {
            _ntButtonPressed = inButton || !NTHasEdit;
            NTDropDown();
            _ntTrackingFromCombo = _ntDroppedDown;
            _ntTrackEnteredList = false;
        }
        else
        {
            NTEditMouseDown(location, clicks);
        }

        base.NTOnMouseDown(location, button, clicks);
    }

    private void NTEditMouseDown(Point location, int clicks)
    {
        if (!NTHasEdit)
        {
            return;
        }

        NTTextEditor editor = NTEditor;
        editor.EndComposition();
        editor.MouseDown(location, clicks, (ModifierKeys & Keys.Shift) != 0);
        _ntDragTimer ??= new NTTimer(() =>
        {
            if (_ntEditor is { IsMouseSelecting: true, NeedsDragScroll: true } e)
            {
                e.DragScroll();
            }
            else if (_ntEditor is not { IsMouseSelecting: true })
            {
                _ntDragTimer?.Stop();
            }
        })
        {
            Interval = 50,
        };

        _ntDragTimer.Start();
    }

    internal override void NTOnMouseMove(Point location)
    {
        bool hot = NTButtonRectangle.Contains(location);
        if (hot != _ntButtonHot)
        {
            _ntButtonHot = hot;
            Invalidate(NTButtonRectangle);
        }

        if (_ntTrackingFromCombo && _ntDroppedDown && _ntPopup is { } popup)
        {
            // The button is still down after dropping the list: the list tracks the mouse.
            Point p = popup.PointToClient(PointToScreen(location));
            if (popup.ClientRectangle.Contains(p))
            {
                _ntTrackEnteredList = true;
                popup.TrackMouse(p, buttonDown: true);
            }
        }
        else if (_ntMouseInList && _ntList is { } list)
        {
            Point p = NTToSimpleList(location);
            if (list.IsScrollBarTracking)
            {
                list.ScrollBarMouseMove(p);
            }
            else
            {
                list.MouseMove(p, (MouseButtons & MouseButtons.Left) != 0);
            }
        }
        else if (_ntEditor is { IsMouseSelecting: true } editor)
        {
            editor.MouseMove(location);
        }
        else if (DropDownStyle == ComboBoxStyle.Simple && _ntList is { } simpleList && NTSimpleListBounds.Contains(location))
        {
            simpleList.ScrollBarMouseMove(NTToSimpleList(location));
        }

        base.NTOnMouseMove(location);
    }

    internal override void NTOnMouseUp(Point location, MouseButtons button)
    {
        if (button != MouseButtons.Left)
        {
            base.NTOnMouseUp(location, button);
            return;
        }

        bool pressed = _ntButtonPressed;
        _ntButtonPressed = false;
        if (pressed)
        {
            Invalidate();
        }

        if (_ntTrackingFromCombo)
        {
            _ntTrackingFromCombo = false;
            if (_ntDroppedDown && _ntTrackEnteredList && _ntPopup is { } popup)
            {
                // Released on an item after dragging from the combo box: the item is chosen.
                popup.ReleaseOn(popup.PointToClient(PointToScreen(location)));
            }
        }

        if (_ntMouseInList && _ntList is { } list)
        {
            _ntMouseInList = false;
            list.ScrollBarMouseUp(NTToSimpleList(location), button);
            list.MouseUp();
        }

        _ntEditor?.MouseUp();
        _ntDragTimer?.Stop();
        if (_ntEditor is { } editor)
        {
            NTPrimarySelection.OnMouseSelectionEnded(editor);
        }

        // ComboBox.WndProc(WM_LBUTTONUP): the click events.
        if (_ntMouseEvents && !ValidationCancelled && !IsDisposed)
        {
            _ntMouseEvents = false;
            if (Capture && ClientRectangle.Contains(location))
            {
                if (_ntDoubleClickFired)
                {
                    OnDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, location));
                    OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, location));
                }
                else
                {
                    OnClick(new MouseEventArgs(MouseButtons.Left, 1, location));
                    OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, location));
                }
            }
        }

        _ntDoubleClickFired = false;
        if (!IsDisposed)
        {
            base.NTOnMouseUp(location, button);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _ntEditor?.MouseUp();
            _ntDragTimer?.Stop();
            if (_ntMouseInList && _ntList is { } list)
            {
                _ntMouseInList = false;
                list.CancelScrollBar();
                list.CancelMouse();
            }

            _ntTrackingFromCombo = false;
        }

        base.OnMouseCaptureChanged(e);
    }

    internal override bool NTHandlesMouseWheel => true;

    /// <summary>The edit field takes typed text (DropDownList combo boxes have none).</summary>
    internal override bool NTAcceptsTextEditing => NTHasEdit && Enabled;

    /// <summary>The wheel changes the selection: a finger dragged on a combo box scrolls its container instead.</summary>
    internal override bool NTTouchScrolls => false;

    internal override bool NTOnMouseWheel(Point location, int deltaX, int deltaY)
    {
        bool handled = base.NTOnMouseWheel(location, deltaX, deltaY);
        if (deltaY == 0 || _ntList is not { } list || !Enabled)
        {
            return handled;
        }

        if (_ntDroppedDown || (DropDownStyle == ComboBoxStyle.Simple && NTSimpleListBounds.Contains(location)))
        {
            list.MouseWheel(deltaY);
            return true;
        }

        if (Focused && list.Count > 0)
        {
            // A closed combo box changes its selection like the arrow keys.
            int index = list.CurrentSelection < 0 ? 0 : Math.Clamp(list.CurrentSelection - Math.Sign(deltaY), 0, list.Count - 1);
            if (index != list.CurrentSelection)
            {
                list.SetCurrentSelection(index);
                NTOnListSelChange();
            }

            return true;
        }

        return handled;
    }

    internal override Cursor NTCurrentCursor
        => NTHasEdit && Cursor == DefaultCursor && IsHandleCreated
            && NTEditRectangle.Contains(PointToClient(MousePosition)) ? Cursors.IBeam : base.NTCurrentCursor;
}
