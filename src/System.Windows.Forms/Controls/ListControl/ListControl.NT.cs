// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms;

public abstract partial class ListControl
{
    // With more items to move, the list is filled again.
    private const int MaximumItemsToUpdate = 16;

    // The parts of DisplayMember and ValueMember that name a member of the items; without a value: the last name.
    private string? _displayField;
    private string? _valueField;
    private Dictionary<string, PropertyDescriptor?>? _itemMembers;
    private bool _textRefreshPending;
    private object? _listSourceOwner;
    private IList? _listSource;

    /// <summary>
    ///  Gets what to bind to for <paramref name="dataSource"/>: a list with its items if it is a sequence but not a list.
    /// </summary>
    private object GetListSource(object dataSource)
    {
        if (!SourceList.IsSupported(dataSource))
        {
            return dataSource;
        }

        if (_listSource is null)
        {
            _listSource = SourceList.Create((IEnumerable)dataSource, forControl: true)!;
            _listSourceOwner = dataSource;
        }

        return _listSource;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // The list may live longer than this control. The selected value can still be read.
            UnwireDataSource();
            if (_dataManager is not null)
            {
                _dataManager.ItemChanged -= DataManager_ItemChanged;
                _dataManager.PositionChanged -= DataManager_PositionChanged;
            }

            (_listSource as ISourceList)?.Detach();
        }

        base.Dispose(disposing);
    }

    private string DisplayField => _displayField ?? _displayMember.BindingField;

    private string ValueField => _valueField ??= GetValueField(_valueMember);

    private void ResetFields()
    {
        _displayField = null;
        _valueField = null;
        _itemMembers = null;
    }

    /// <summary>
    ///  Gets the part of <paramref name="valueMember"/> that names a member of the items: a path, if they have it, or the
    ///  last name.
    /// </summary>
    private string GetValueField(BindingMemberInfo valueMember)
    {
        if (valueMember.BindingPath.Length == 0 || _dataManager is null)
        {
            return valueMember.BindingField;
        }

        // The lists that lead to the items are those of the display member.
        string member = valueMember.BindingMember;
        int listPathLength = _displayMember.BindingMember.Length - DisplayField.Length;
        if (listPathLength > 0 && member.Length > listPathLength
            && string.Compare(member, 0, _displayMember.BindingMember, 0, listPathLength, StringComparison.OrdinalIgnoreCase) == 0)
        {
            member = member[listPathLength..];
        }

        return member.Contains('.') && FindItemMember(member) is not null ? member : valueMember.BindingField;
    }

    /// <summary>Finds a member of the items that is not one of their properties, such as a path.</summary>
    private PropertyDescriptor? FindItemMember(string name)
    {
        if (_dataManager is null)
        {
            return null;
        }

        _itemMembers ??= [];
        if (!_itemMembers.TryGetValue(name, out PropertyDescriptor? member))
        {
            member = ItemMembers.Find(_dataManager.GetItemProperties(), ItemMembers.GetItemType(_dataManager.List), name);
            if (member is null)
            {
                // The type of the items may only be known once there are some.
                return null;
            }

            _itemMembers.Add(name, member);
        }

        return member;
    }

    // A list is not a value to show.
    private bool HasItemMember(string name)
        => FindItemMember(name) is { } member && !typeof(IList).IsAssignableFrom(member.PropertyType);

    // The items of a control without a data source: the display member is a path if they have no such property.
    private PropertyDescriptor? FindItemMember(object item, string field)
        => _displayMember.BindingPath.Length > 0 && field == _displayMember.BindingField
            ? ItemMembers.Find(TypeDescriptor.GetProperties(item), item.GetType(), _displayMember.BindingMember)
            : null;

    /// <summary>
    ///  Finds what has changed in the bound list, if it has reported that a few items were added, removed or moved.
    /// </summary>
    /// <param name="list">The bound list.</param>
    /// <param name="count">The number of items that the control has.</param>
    /// <param name="getItem">Gets an item that the control has.</param>
    /// <param name="index">The index of the first item that differs.</param>
    /// <param name="removed">The number of items that the control has there and the list doesn't.</param>
    /// <param name="added">The number of items that the list has there and the control doesn't.</param>
    /// <returns><see langword="false"/> when the control has to be filled again.</returns>
    private protected bool TryGetItemsToUpdate(
        IList list,
        int count,
        Func<int, object?> getItem,
        out int index,
        out int removed,
        out int added)
    {
        index = 0;
        removed = 0;
        added = 0;
        if (DataManager is not { IsMovingItems: true } manager || manager.List != list)
        {
            return false;
        }

        int listCount = list.Count;
        int common = Math.Min(count, listCount);
        if (Math.Abs(count - listCount) > MaximumItemsToUpdate)
        {
            return false;
        }

        while (index < common && IsSame(getItem(index), list[index]))
        {
            index++;
        }

        int sameAtEnd = 0;
        while (sameAtEnd < common - index && IsSame(getItem(count - 1 - sameAtEnd), list[listCount - 1 - sameAtEnd]))
        {
            sameAtEnd++;
        }

        removed = count - index - sameAtEnd;
        added = listCount - index - sameAtEnd;
        if (removed + added > MaximumItemsToUpdate)
        {
            return false;
        }

        for (int i = index; i < index + added; i++)
        {
            if (list[i] is null)
            {
                // Filling the list reports it.
                return false;
            }
        }

        return true;

        static bool IsSame(object? left, object? right)
            => ReferenceEquals(left, right) || (left is ValueType && left.Equals(right));
    }

    /// <summary>
    ///  Reads the texts of the items again soon: filling the list did it too, for the items that don't report their
    ///  changes. Once for many changes in a row.
    /// </summary>
    private protected void RefreshTextsLater(Action refreshTexts)
    {
        if (_textRefreshPending || !IsHandleCreated)
        {
            return;
        }

        _textRefreshPending = true;
        BeginInvoke(() =>
        {
            _textRefreshPending = false;
            if (IsHandleCreated && !IsDisposed)
            {
                refreshTexts();
            }
        });
    }

    private void ReleaseListSource(object? unlessOf)
    {
        if (_listSource is not null && _listSourceOwner != unlessOf)
        {
            (_listSource as ISourceList)?.Release();
            _listSource = null;
            _listSourceOwner = null;
        }
    }
}
