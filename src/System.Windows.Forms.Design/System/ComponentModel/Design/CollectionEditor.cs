// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.ComponentModel.Design;

/// <summary>
///  Edits the items of a collection in a dialog: the list of items, a property grid for the selected one, Add, Remove
///  and the order. The new items are instances of <see cref="CollectionItemType"/> (the type of the collection's
///  indexer). WinForms-NT: written for this assembly (Microsoft's is in System.Design); derived editors override
///  <see cref="CreateNewItemTypes"/>, <see cref="CreateInstance"/> and <see cref="GetDisplayText"/>.
/// </summary>
/// <remarks>
///  OK puts the items into the collection (a new array for an array); when the items and their order are the same
///  the collection is not cleared and filled again. Cancel leaves the collection as it was and gives the items that
///  were looked at in the property grid their property values back. An array of more than one dimension is not
///  edited.
/// </remarks>
public class CollectionEditor : UITypeEditor
{
    public CollectionEditor(Type type)
    {
        CollectionType = type;
        CollectionItemType = ItemType(type);
    }

    /// <summary>The type of the collection edited.</summary>
    protected Type CollectionType { get; }

    /// <summary>The type of its items (its indexer's type, or <see cref="object"/>).</summary>
    protected Type CollectionItemType { get; }

    /// <summary>The context of the edit under way (the component whose collection it is), or null.</summary>
    protected ITypeDescriptorContext? Context { get; private set; }

    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        // A list of items cannot stand for an array of several dimensions: it is left alone.
        if (value is not IEnumerable items || value is Array { Rank: > 1 })
        {
            return value;
        }

        Context = context;
        object?[] original = [.. items.Cast<object?>()];
        using CollectionForm form = new(this, [.. original], context?.PropertyDescriptor?.DisplayName);
        DialogResult result = await NTEditorAsync.ShowDialog(provider.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService, form, nonBlocking).ConfigureAwait(true);
        if (result != DialogResult.OK)
        {
            // The items are the collection's own: what the property grid changed in them is taken back.
            form.RestoreItems();
            form.DiscardNewItems(kept: []);
            return value;
        }

        IReadOnlyList<object?> edited = form.Items;
        switch (value)
        {
            case Array array:
                Array copy = Array.CreateInstance(array.GetType().GetElementType()!, edited.Count);
                for (int i = 0; i < edited.Count; i++)
                {
                    copy.SetValue(edited[i], i);
                }

                return copy;
            case IList { IsReadOnly: false, IsFixedSize: false } list:
                context?.OnComponentChanging();

                // The same items in the same order: only their properties changed, the collection stays as it is.
                if (!edited.SequenceEqual(original, ReferenceEqualityComparer.Instance))
                {
                    NTSetItems(list, edited);
                }

                form.DiscardNewItems(kept: edited);
                context?.OnComponentChanged();
                return value;
            default:
                return value;
        }
    }

    /// <summary>Fills the collection with the edited items, when their number or their order changed.</summary>
    private protected virtual void NTSetItems(IList list, IReadOnlyList<object?> items)
    {
        list.Clear();
        foreach (object? item in items)
        {
            list.Add(item);
        }
    }

    /// <summary>An item that Add made in the dialog does not go into the collection (Remove, or Cancel).</summary>
    private protected virtual void NTDiscardItem(object item)
    {
    }

    /// <summary>The types Add can create (the item type by default).</summary>
    protected virtual Type[] CreateNewItemTypes() => [CollectionItemType];

    /// <summary>A new item of <paramref name="itemType"/>.</summary>
    protected virtual object? CreateInstance(Type itemType)
        => itemType == typeof(string) ? "" : Activator.CreateInstance(itemType);

    /// <summary>An item's text in the list.</summary>
    protected virtual string GetDisplayText(object? value)
        => value is null ? SR.toStringNone
            : value is string { Length: 0 } ? SR.NTCollectionEditor_Empty
            : TypeDescriptor.GetProperties(value)["Name"]?.GetValue(value) is string { Length: > 0 } name ? name
            : TypeDescriptor.GetProperties(value)["Text"]?.GetValue(value) is string { Length: > 0 } text ? text
            : value.ToString() ?? value.GetType().Name;

    /// <summary>
    ///  Whether Add can make an item of <paramref name="itemType"/>: an editor that creates its items itself can;
    ///  the default needs a string, a value, or a class with a public constructor without parameters.
    /// </summary>
    private bool CanCreate(Type itemType)
    {
        MethodInfo? create = GetType().GetMethod(nameof(CreateInstance), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(Type)]);
        return (create is not null && create.DeclaringType != typeof(CollectionEditor))
            || itemType == typeof(string)
            || itemType.IsValueType
            || (!itemType.IsAbstract && !itemType.IsInterface && itemType.GetConstructor(Type.EmptyTypes) is not null);
    }

    private static Type ItemType(Type type)
    {
        PropertyInfo? indexer = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(p => p.Name == "Item" && p.GetIndexParameters() is [{ ParameterType: var index }] && index == typeof(int) && p.PropertyType != typeof(object));
        return indexer?.PropertyType
            ?? type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IList<>))?.GetGenericArguments()[0]
            ?? (type.IsArray ? type.GetElementType()! : typeof(object));
    }

    /// <summary>
    ///  The dialog, laid out as Classic's: the members with their index, the selected member's properties under a
    ///  label that names it, Add, Remove, up and down, OK and Cancel, with the measures of the other editors'
    ///  dialogs (<see cref="NTEditorUI"/>).
    /// </summary>
    internal sealed class CollectionForm : Form
    {
        private readonly CollectionEditor _editor;
        private readonly List<object?> _items;
        private readonly Type[] _itemTypes;
        private readonly ListBox _list;
        private readonly PropertyGrid _grid;
        private readonly Label _properties;
        private readonly ComboBox _types;
        private readonly Button _add;
        private readonly Button _remove;
        private readonly Button _up;
        private readonly Button _down;
        private readonly ToolTip _tips = new();

        /// <summary>The items the dialog was opened with, and the property values of those shown in the grid, for Cancel.</summary>
        private readonly HashSet<object> _original = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<object, List<(PropertyDescriptor Property, object? Value)>> _snapshots = new(ReferenceEqualityComparer.Instance);

        /// <summary>The items Add made in the dialog.</summary>
        private readonly List<object> _new = [];
        private int _shown = -1;
        private bool _filling;

        public CollectionForm(CollectionEditor editor, List<object?> items, string? title)
        {
            const int M = NTEditorUI.Margin;
            const int Gap = NTEditorUI.Gap;
            _editor = editor;
            _items = items;
            foreach (object? item in items)
            {
                if (item is not null && !IsPlainValue(item.GetType()))
                {
                    _original.Add(item);
                }
            }

            // Classic's layout: "Members:" over the list with the up and down buttons beside it, Add and Remove under
            // the list (one at each end), the properties of the selected item under their label on the right, OK and
            // Cancel in a row of their own. The list is as wide as Add and Remove need in the language shown.
            const int Arrow = 24;
            int button = Math.Max(NTEditorUI.ButtonWidthFor(SR.NTCollectionEditor_Add), NTEditorUI.ButtonWidthFor(SR.NTCollectionEditor_Remove));
            int listWidth = Math.Max(186, 2 * button + Gap);

            // Several item types (a grid's column types): Add creates one of the type chosen above it.
            _itemTypes = editor.CreateNewItemTypes();
            bool severalTypes = _itemTypes.Length > 1;
            NTEditorUI.Dialog(
                this,
                title is null ? SR.NTCollectionEditor_Title : string.Format(CultureInfo.CurrentCulture, SR.CollectionEditorCaption, title),
                new Size(M + listWidth + Gap + Arrow + 18 + 233 + M, 334 + (severalTypes ? NTEditorUI.FieldHeight + Gap : 0)),
                sizable: true);
            Size client = ClientSize;
            int bottom = client.Height - M - NTEditorUI.ButtonHeight;
            int actionsTop = bottom - Gap - 3 - NTEditorUI.ButtonHeight;
            int typesTop = actionsTop - Gap - NTEditorUI.FieldHeight;
            int listTop = M + NTEditorUI.LabelHeight;
            int listBottom = (severalTypes ? typesTop : actionsTop) - Gap;

            Label members = NTEditorUI.Label(SR.NTCollectionEditor_Members, M, M, listWidth);
            _list = new ListBox
            {
                Name = "items",
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                Bounds = new Rectangle(M, listTop, listWidth, listBottom - listTop),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
            };
            _list.ItemHeight = _list.Font.Height + 2 * SystemInformation.BorderSize.Height + 2;
            _list.DrawItem += DrawItem;
            _up = NTEditorUI.GlyphButton("up", NTEditorUI.Glyph.Up, SR.NTCollectionEditor_MoveUp, new Rectangle(_list.Right + Gap, listTop, Arrow, Arrow), () => MoveSelected(-1));
            _down = NTEditorUI.GlyphButton("down", NTEditorUI.Glyph.Down, SR.NTCollectionEditor_MoveDown, new Rectangle(_list.Right + Gap, listTop + Arrow + Gap, Arrow, Arrow), () => MoveSelected(1));
            _tips.SetToolTip(_up, SR.NTCollectionEditor_MoveUp);
            _tips.SetToolTip(_down, SR.NTCollectionEditor_MoveDown);
            _types = new ComboBox
            {
                Name = "types",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Visible = severalTypes,
                Bounds = new Rectangle(M, typesTop, listWidth, NTEditorUI.FieldHeight),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
            };
            foreach (Type type in _itemTypes)
            {
                _types.Items.Add(type.Name);
            }

            if (_itemTypes.Length > 0)
            {
                _types.SelectedIndex = 0;
            }

            // Add at the left end of the list and Remove at its right end, as wide as each other.
            int actionWidth = Math.Max(button, 78);
            _add = NTEditorUI.Button("add", SR.NTCollectionEditor_Add, new Rectangle(M, actionsTop, actionWidth, NTEditorUI.ButtonHeight), Add);
            _remove = NTEditorUI.Button("remove", SR.NTCollectionEditor_Remove, new Rectangle(_list.Right - actionWidth, actionsTop, actionWidth, NTEditorUI.ButtonHeight), Remove);
            _add.Anchor = _remove.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            int gridLeft = _up.Right + 18 + Gap;
            _properties = NTEditorUI.Label(SR.NTCollectionEditor_Properties, gridLeft, M, client.Width - M - gridLeft);
            _properties.Name = "propertiesLabel";
            _properties.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _properties.AutoEllipsis = true;
            _grid = new PropertyGrid
            {
                Name = "properties",
                Bounds = new Rectangle(gridLeft, listTop, client.Width - M - gridLeft, actionsTop - Gap - listTop),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                HelpVisible = false,
                CommandsVisibleIfAvailable = false,
            };

            // A label is followed by its field in the tab order: its access key goes there.
            Controls.AddRange([members, _list, _up, _down, _types, _add, _remove, _properties, _grid]);
            NTEditorUI.OkCancel(this);

            _list.SelectedIndexChanged += (_, _) =>
            {
                if (!_filling)
                {
                    ShowSelected();
                }
            };
            _list.KeyDown += (_, e) =>
            {
                if (e.KeyData == Keys.Delete)
                {
                    e.Handled = true;
                    Remove();
                }
            };
            _types.SelectedIndexChanged += (_, _) => ShowCanAdd();
            _grid.PropertyValueChanged += (_, _) => ShowText(_list.SelectedIndex);
            Refill(_items.Count > 0 ? 0 : -1);
            ShowCanAdd();
        }

        public IReadOnlyList<object?> Items => _items;

        /// <summary>Tells the editor about the items Add made that do not go into the collection.</summary>
        public void DiscardNewItems(IReadOnlyList<object?> kept)
        {
            foreach (object item in _new)
            {
                if (!kept.Contains(item, ReferenceEqualityComparer.Instance))
                {
                    _editor.NTDiscardItem(item);
                }
            }
        }

        /// <summary>The tool tips of the dialog (why Add is disabled).</summary>
        internal ToolTip NTTips => _tips;

        /// <summary>
        ///  Cancel: the items the dialog was opened with get back the property values they had when the property
        ///  grid first showed them (the browsable properties that can be set).
        /// </summary>
        public void RestoreItems()
        {
            foreach ((object item, List<(PropertyDescriptor Property, object? Value)> values) in _snapshots)
            {
                foreach ((PropertyDescriptor property, object? value) in values)
                {
                    try
                    {
                        if (!Equals(property.GetValue(item), value))
                        {
                            property.SetValue(item, value);
                        }
                    }
                    catch (Exception ex) when (!ex.IsCriticalException())
                    {
                        // A property that refuses its old value (it depends on another one): the others still go back.
                    }
                }
            }

            _snapshots.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tips.Dispose();
            }

            base.Dispose(disposing);
        }

        private Type SelectedType => _itemTypes[Math.Clamp(_types.SelectedIndex, 0, _itemTypes.Length - 1)];

        /// <summary>Add is disabled, with the reason as its tool tip, for an item type the editor cannot create.</summary>
        private void ShowCanAdd()
        {
            bool can = _itemTypes.Length > 0 && _editor.CanCreate(SelectedType);
            _add.Enabled = can;
            string reason = can || _itemTypes.Length == 0 ? "" : string.Format(CultureInfo.CurrentCulture, SR.NTCollectionEditor_CannotCreate, SelectedType.Name);
            _add.AccessibleDescription = reason;

            // The tool tip of a control shows while the control is disabled too (ToolTip.NT.cs).
            _tips.SetToolTip(_add, reason);
        }

        private void Add()
        {
            if (_itemTypes.Length == 0 || !_editor.CanCreate(SelectedType))
            {
                return;
            }

            object? item = _editor.CreateInstance(SelectedType);
            if (item is not null)
            {
                _new.Add(item);
            }

            _items.Add(item);
            Refill(_items.Count - 1);
        }

        private void Remove()
        {
            int index = _list.SelectedIndex;
            if (index < 0)
            {
                return;
            }

            _items.RemoveAt(index);
            Refill(Math.Min(index, _items.Count - 1));
        }

        private void MoveSelected(int by)
        {
            int index = _list.SelectedIndex;
            int to = index + by;
            if (index < 0 || to < 0 || to >= _items.Count)
            {
                return;
            }

            (_items[index], _items[to]) = (_items[to], _items[index]);
            Refill(to);
        }

        /// <summary>The items changed (added, removed, moved): the list is filled again and the grid shows the selected one.</summary>
        private void Refill(int select)
        {
            _filling = true;
            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();
                foreach (object? item in _items)
                {
                    _list.Items.Add(_editor.GetDisplayText(item));
                }

                _list.EndUpdate();
                _list.SelectedIndex = select;
            }
            finally
            {
                _filling = false;
            }

            _shown = -1;
            ShowSelected();
        }

        /// <summary>
        ///  The grid shows the selected item. It is left alone while the selection is the item it already shows, so
        ///  that it keeps its row and its focus.
        /// </summary>
        private void ShowSelected()
        {
            int index = _list.SelectedIndex;
            _remove.Enabled = index >= 0;
            _up.Enabled = index > 0;
            _down.Enabled = index >= 0 && index < _items.Count - 1;
            if (index == _shown)
            {
                return;
            }

            _shown = index;
            _grid.SelectedObject = GridObject(index);
            ShowPropertiesLabel(index);
        }

        /// <summary>The label over the grid names the item whose properties it shows ("Column1 properties:").</summary>
        private void ShowPropertiesLabel(int index)
        {
            _properties.Text = index < 0
                ? SR.NTCollectionEditor_Properties
                : string.Format(CultureInfo.CurrentCulture, SR.NTCollectionEditor_ItemProperties, ((string)_list.Items[index]).Replace("&", "&&"));
            FitPropertiesHeading();
        }

        /// <summary>
        ///  A long item name ("properties" included) widens the dialog, up to the screen. Shrinking it again ellipsizes
        ///  the heading rather than drawing past the edge.
        /// </summary>
        private void FitPropertiesHeading()
        {
            // The same flags the label paints with (the access key hidden, one line). A little spare, or the
            // ellipsis still replaces the last letters when the width is only just the measured text.
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.HidePrefix;
            int needed = TextRenderer.MeasureText(_properties.Text, _properties.Font, new Size(int.MaxValue, int.MaxValue), flags).Width + 24;
            int extra = needed - _properties.Width;
            if (extra <= 0)
            {
                return;
            }

            int room = SystemInformation.WorkingArea.Width - Width - 8;
            if (room <= 0)
            {
                return;
            }

            ClientSize = new Size(ClientSize.Width + Math.Min(extra, room), ClientSize.Height);
            // The heading is anchored to both sides, so the extra width is its. If that has not been applied yet
            // (the dialog is still being built), give it the width here.
            PerformLayout();
            int limit = ClientSize.Width - _properties.Left - NTEditorUI.Margin;
            if (_properties.Width < needed && _properties.Width < limit)
            {
                _properties.Width = Math.Min(needed, limit);
            }
        }

        /// <summary>
        ///  A row of the list, as Classic draws it: the index of the item on a raised block at the left (as wide as
        ///  the highest index needs), then its text on the color of the selection.
        /// </summary>
        private void DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _list.Items.Count)
            {
                return;
            }

            Graphics g = e.Graphics;
            Font font = e.Font ?? _list.Font;
            string last = Math.Max(0, _list.Items.Count - 1).ToString(CultureInfo.CurrentCulture);
            int width = Math.Max(4 + last.Length * (font.Height / 2), TextRenderer.MeasureText(last, font).Width) + 4 * SystemInformation.BorderSize.Width;
            Rectangle number = new(e.Bounds.X, e.Bounds.Y, width, e.Bounds.Height);
            ControlPaint.DrawButton(g, number, ButtonState.Normal);
            TextRenderer.DrawText(
                g,
                e.Index.ToString(CultureInfo.CurrentCulture),
                font,
                number,
                SystemColors.ControlText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            bool selected = (e.State & DrawItemState.Selected) != 0;
            Rectangle text = new(e.Bounds.X + width, e.Bounds.Y, e.Bounds.Width - width, e.Bounds.Height);
            using (var back = (selected ? SystemColors.Highlight : SystemColors.Window).GetCachedSolidBrushScope())
            {
                g.FillRectangle(back, text);
            }

            if ((e.State & DrawItemState.Focus) != 0)
            {
                ControlPaint.DrawFocusRectangle(g, text);
            }

            text.X += 2;
            text.Width -= 2;
            TextRenderer.DrawText(
                g,
                (string)_list.Items[e.Index],
                font,
                text,
                selected ? SystemColors.HighlightText : SystemColors.WindowText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        /// <summary>A property of the item at <paramref name="index"/> changed: its text in the list follows; the grid is not touched.</summary>
        private void ShowText(int index)
        {
            if (index < 0 || index >= _items.Count)
            {
                return;
            }

            string text = _editor.GetDisplayText(_items[index]);
            if (!Equals(_list.Items[index], text))
            {
                _filling = true;
                try
                {
                    _list.Items[index] = text;
                    _list.SelectedIndex = index;
                }
                finally
                {
                    _filling = false;
                }

                ShowPropertiesLabel(index);
            }
        }

        /// <summary>
        ///  What the property grid shows for the item at <paramref name="index"/>: the item, or, for an item that is a
        ///  plain value (a number, a string, an enumeration value), a holder with the one property Value.
        /// </summary>
        private object? GridObject(int index)
        {
            if (index < 0)
            {
                return null;
            }

            object? item = _items[index];
            Type type = item?.GetType() ?? _editor.CollectionItemType;
            if (IsPlainValue(type))
            {
                return new ValueHolder(_items, index, type);
            }

            if (item is not null)
            {
                Snapshot(item);
            }

            return item;
        }

        /// <summary>Keeps the property values of an item of the collection before the grid can change them.</summary>
        private void Snapshot(object item)
        {
            if (!_original.Contains(item) || _snapshots.ContainsKey(item))
            {
                return;
            }

            List<(PropertyDescriptor, object?)> values = [];
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(item))
            {
                if (property.IsReadOnly || !property.IsBrowsable)
                {
                    continue;
                }

                try
                {
                    values.Add((property, property.GetValue(item)));
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    // A property that cannot be read now is not shown by the grid either.
                }
            }

            _snapshots[item] = values;
        }

        private static bool IsPlainValue(Type type)
            => type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
                || type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(Guid);
    }

    /// <summary>Shows a plain value of the list in the property grid as one property, Value, that writes back to the list.</summary>
    private sealed class ValueHolder(List<object?> items, int index, Type type) : CustomTypeDescriptor
    {
        public override PropertyDescriptorCollection GetProperties() => new([new ValueProperty(items, index, type)]);

        public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes) => GetProperties();

        public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
    }

    private sealed class ValueProperty(List<object?> items, int index, Type type) : PropertyDescriptor("Value", null)
    {
        public override Type ComponentType => typeof(ValueHolder);

        public override bool IsReadOnly => false;

        public override Type PropertyType => type;

        public override bool CanResetValue(object component) => false;

        public override object? GetValue(object? component) => items[index];

        public override void ResetValue(object component)
        {
        }

        public override void SetValue(object? component, object? value)
        {
            items[index] = value;
            OnValueChanged(component, EventArgs.Empty);
        }

        public override bool ShouldSerializeValue(object component) => false;
    }
}
