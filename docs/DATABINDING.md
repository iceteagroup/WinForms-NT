# Data binding

Data binding is that of Windows Forms: `BindingSource`, `BindingContext`, `CurrencyManager`, `Binding` and the bound
controls are ported from dotnet/winforms (`src/System.Windows.Forms/DataBinding`) and work as documented there. This page
is about what WinForms-NT adds. Nothing here changes what a source that Windows Forms accepts does, and new members do
nothing until they are set.

## Data sources

Besides `IList`, `IListSource` and `BindingSource`, `DataGridView`, `ListBox`, `CheckedListBox`, `ComboBox`, combo box
columns and `BindingSource` take:

| Source | What it does |
| --- | --- |
| `ObservableCollection<T>` and other lists with `CollectionChanged` | Followed, with the `PropertyChanged` events of the items. Changes made by a worker thread are reported on the user interface thread |
| Types with only `IList<T>` | Changes made through the binding are made in the list too. Followed if it raises `CollectionChanged`; otherwise call `BindingSource.ResetBindings` |
| `IReadOnlyList<T>`, sets, queues, linked lists, concurrent collections, dictionaries and their values, LINQ queries, iterators | A copy of the items: set the source again to read them again. Followed if it raises `CollectionChanged` |
| Lists of `ExpandoObject` or of dictionaries with text keys, `JsonArray` of objects | A column for each key of the first 100 items; any key can be bound by name |
| Lists of structures | An edited value is written back to the list |
| Lists of an interface | The members that it inherits can be bound by name; they get no column of their own |

Text and other objects are refused, as in Windows Forms. A control has a position of its own in a source that is
copied: bind the controls to one `BindingSource` when they should show the same current item.

`BindingSource.LoadAsync` binds to the items of an `IAsyncEnumerable<T>` as they arrive:

```csharp
await customers.LoadAsync(repository.ReadCustomersAsync(), cancellationToken);
```

## Sorting and filtering any list: `BindingView<T>`

`Sort` and `Filter` of a `BindingSource`, and clicks on the headers of a grid, need a list that can sort and filter, such
as the `DataView` of a `DataTable`. `BindingView<T>` does it for a list of objects:

```csharp
var view = new BindingView<Customer>(customers);        // a List, BindingList, ObservableCollection…
grid.DataSource = view;                                 // or that of a BindingSource
view.ApplySort("Address.City");
view.Filter = "Name LIKE 'A%' AND Orders > 10";         // the syntax of DataView.RowFilter
view.ItemFilter = customer => customer.Orders > 10;     // or code
```

The list keeps its order. What is added to or removed from the view is added to or removed from the list. The view
follows a list that raises `ListChanged` or `CollectionChanged`: an item that changes goes to its new place, or away if
the filter doesn't allow it any more. After other changes call `Refresh`. A new item stays at the end until it is
committed. `Filter` uses reflection and is not for trimmed applications; `ItemFilter` is.

## Paths

`Address.City` works in the `DataPropertyName` of a grid column, in `DisplayMember` and `ValueMember` of lists and combo box
columns, and in `DataBindings`. When `Address` is null the value is empty; writing it does nothing in a `Binding`, and
raises `DataError` in a grid. A grid and a list show a new value when the item itself reports a change, not when
`Address` does. A column with a path can only be sorted with a `BindingView<T>`.

## Threads

A `PropertyChanged` event raised by a worker thread updates the bound controls on that thread, as in Windows Forms. With
`BindingSource.RaiseEventsOnUIThread` set, they are updated on the user interface thread, once for many changes in a row.

## Errors

`ErrorProvider`, `DataGridView` and `Binding` show the errors of `INotifyDataErrorInfo`, as those of `IDataErrorInfo`, and follow
`ErrorsChanged`.

## Commands

Buttons, tool strip items and other controls have `Command` and `CommandParameter`. Those of grid columns and of the
modern controls are described in [MODERN.md](MODERN.md#commands).

## Lists that live longer than the form

Disposing a control or a form releases the lists it was bound to, also through a `BindingSource` that is not disposed. A
manager of `BindingContext` with an event handler of the application stays connected to its list.
