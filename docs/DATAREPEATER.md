# DataRepeater

`DataRepeater` displays data in a customizable list format: the controls placed on its **item template** are repeated
for each record of a data source, in a scrolling list of items. It is the `Wisej.Web.DataRepeater` of Wisej.NET
(`Wisej/Wisej.Framework/Web/Controls/DataRepeater` in iceteagrouplab/Wisej.NET; the control Visual Basic Power Packs
introduced) rebuilt for WinForms-NT, in System.Windows.Forms (namespace `System.Windows.Forms`, sources in
`src/System.Windows.Forms/Controls/DataRepeater`). Its designers are built into the
[WinForms-NT designer](https://github.com/iceteagroup/WinForms-NT-Designer) ([DESIGNER.md](DESIGNER.md)).

```csharp
var repeater = new DataRepeater { Dock = DockStyle.Fill, ItemSize = new Size(200, 60) };

var name = new TextBox { Name = "name", Location = new Point(8, 8), Width = 200 };
name.DataBindings.Add("Text", customers, "Name");           // the template's controls are bound as usual
var open = new Button { Name = "open", Text = "Open", Location = new Point(220, 6) };
open.Click += (s, e) => Open(((DataRepeaterItem)((Control)s).Parent).ItemIndex);   // every item's button
repeater.ItemTemplate.Controls.AddRange([name, open]);

repeater.DataSource = customers;                             // IList, BindingList, DataTable, BindingSource
Controls.Add(repeater);
```

![The DataRepeater tab of the AllControls sample](images/allcontrols/datarepeater.png)

## Approach

As for the modern controls ([MODERN.md](MODERN.md)): the C# shape of the Wisej.NET control is kept and its web side is
replaced.

- **Kept**: the public types (`DataRepeater`, `DataRepeaterItem`, `DataRepeaterLayoutStyles`, the event arguments and
  handlers), properties, events, methods, defaults and their meaning; the three data managers (no data, a data source,
  virtual mode); the bindings of the items; the cloning of the template.
- **Replaced**: in Wisej.NET the items are bound to the cells of a virtual scroller in the browser
  (`wisej.web.DataRepeater.js`), which asks the server for the items in view. Here the repeater is a scrolling container
  (`ContainerControl`, with the scroll bars, wheel, touch panning and accessibility of every scrolling control) whose
  layout engine places an item on every record in view; the item header and the line between items are drawn in the
  non-client area of the items.
- **Mapped**: `Wisej.Web.BorderStyle` (None, Solid, Dashed, Dotted, Double) becomes the Windows Forms `BorderStyle`
  (`BorderStyle`: None, FixedSingle, Fixed3D; `ItemBorderStyle`: no line, a line, an etched line); theme properties
  become theme palette names (below); `ResponsiveProperty`, `ApiCategory` and the client rendering are gone.

## How it works

- **Items.** While the application runs, the template is not displayed. An item is an instance of the template's type
  whose properties, child controls, event handlers and extender properties (ToolTip, ErrorProvider...) are copied from
  the template as a designer would serialize them. `ItemCloning` (with `Handled`) lets the application build the item
  itself; `ItemCloned` follows every new item. The fields of the form refer to the controls of the template: reach the
  controls of an item through `DataRepeaterItem.Controls["name"]`. The items are cloned when the repeater is created
  (shown) and initialized, from the template as it is then, and again when controls are added to or removed from the
  template. The handlers of the form and of a class derived from `DataRepeater` are the handlers of every item; the
  objects of a list of objects (`ComboBox.Items`) are shared by the items, and anchored controls keep their distance
  to the edges of the items.
- **Virtual list.** Only the records in view have an item, plus `PrefetchItems` on each side and the current record
  (it holds the focus). An item that scrolls out of view is reused for the record that scrolls in: a list of a million
  records has a dozen item controls. `ItemUpdate` is raised each time an item gets a record, or its record changes:
  that is where an item is adapted to its record. `DisplayedItems`, `FirstDisplayedItemIndex`,
  `ScrollItemIntoView`. A list longer than the scroll range (536 million pixels) is scrolled proportionally:
  every record is still reached, by the scroll bar, the keys and `ScrollItemIntoView`.
- **Binding.** The `DataBindings` of the template's controls describe the bindings; each item applies them to its own
  record (format strings, `Format` and `Parse` events, null values, update modes). Values are written on validation or
  as they change (`DataSourceUpdateMode`), and when the item is left; `CancelEdit` (Escape) shows the record again.
  An item keeps its record when rows are inserted, removed or moved around it (a sorted or filtered view): its index
  follows, what is being typed stays in it and is written to that record, and the record the user works on stays the
  current one. `DataError` reports what a conversion or the data source refuses (a message box when nobody handles
  it): the item keeps the value and stays the current item until the value is corrected or the edit canceled. Without
  `DataSource`, the repeater displays the data source of the first binding of its template. As every container
  control, the repeater has its own `BindingContext`: a `BindingSource` shares its position with the other controls
  bound to it, a plain list does not.
- **Current item.** `CurrentItemIndex` is the position of the data source (a `BindingNavigator` on the same
  `BindingSource` moves with it); `CurrentItem`, `CurrentItemIndexChanged`, `ItemSelected`. The header of the current
  item is highlighted; `ItemSelectedBackColor` and `ItemSelectedForeColor` color the whole item.
- **Keyboard and mouse.** A click in an item makes it current; a click on its header gives it the focus. With the focus
  on an item (not in one of its controls): Up/Down (Left/Right in a horizontal list), Page Up/Down, Home and End move
  between the items, Insert adds an item (`AllowUserToAddItems`, `UserAddedItems`), Delete deletes the current one
  (`AllowUserToDeleteItems`, `UserDeletingItems` to cancel, `UserDeletedItems`). Tab moves through the controls of the
  current item, then to the next record; after the last record the focus leaves the repeater. Escape cancels what was
  entered in the current item. The focus stays on the current item when its record is deleted, and on the repeater
  when the list becomes empty.
- **Virtual mode.** `VirtualMode = true`, `ItemCount`, and `ItemValueNeeded` for each bound property of each item
  in view (the default binding property of a control without bindings: `Text` for a text box); `ItemValuePushed` when
  the user changes a value; `NewItemNeeded` when an item is added.
- **Layout.** `LayoutStyle` (vertical or horizontal list), `ItemSize` (the height of the items in a vertical list,
  their width in a horizontal list; the other dimension is the one of the control), `ItemHeaderVisible`,
  `ItemHeaderSize` (the header is on the left, on the right with `RightToLeft`, above the item in a horizontal list),
  `ItemBorderStyle`, `BorderStyle`, `ScrollBarVisible` (false: the list still scrolls with the wheel, the keyboard and
  touch), `AutoSize` (the size of all the items). The item size, the item header and the template scale with the form
  (`AutoScaleMode`), like the items.

Theme palette names: `DataRepeater.HeaderBack`, `DataRepeater.HeaderFore`, `DataRepeater.HeaderSelectedBack` and
`DataRepeater.HeaderSelectedFore` (default: the highlight colors of the theme), `DataRepeater.ItemBorder`.

## Differences from Wisej.NET

- `IsCurrentItemModified` and `DataRepeaterItem.Modified` are true once the user changed a bound value of the item,
  until it is written or canceled (in Wisej.NET they are never set).
- In the virtual mode, the value of a control without a `Binding` (its default binding property) is pushed when it
  changes (Wisej.NET does not raise `ItemValuePushed` for it).
- `UserDeletingItems` is raised once per deletion, for the Delete key and for `RemoveAt`; `CurrentItemIndexChanged` and
  `ItemSelected` once per change of the current item.
- A value the data refuses is not canceled for the user (Wisej.NET cancels the edit, which removes a row just added):
  `DataError` is raised and the item keeps the value. Escape cancels.
- When rows are inserted, removed or moved, the items keep their records instead of being bound again.
- In the virtual mode, `ItemCount` keeps the current index while it exists (Wisej.NET goes back to the first item).
- `ItemSelectedBackColor` and `ItemSelectedForeColor` are empty by default (the themes of Wisej.NET define none).
- `ScrollControlIntoView` is not hidden: a control that takes the focus in an item partly in view is scrolled into view.
- The size of the template is the size of the items (next section), as with the Power Packs control; Wisej.NET's
  designer writes `ItemSize` instead. Both work at run time.
- Not ported: the responsive profiles.

A click on a text box of another item while the current item holds a value the data refuses raises `DataError` once
(it was raised twice before the fix described in [issues/validating-raised-twice.md](issues/validating-raised-twice.md)).

## Designing

A sited repeater in design mode shows its template as its only item: a child control reached through the read-only
`ItemTemplate` property, which the WinForms-NT designer treats as a part of the repeater (as the panels of a
SplitContainer). Controls are dropped on the template, and the code is the one Visual Studio writes for the Power Packs
control:

```csharp
((System.ComponentModel.ISupportInitialize)(this.dataRepeater1)).BeginInit();
...
this.dataRepeater1.ItemTemplate.Controls.Add(this.nameBox);
this.dataRepeater1.ItemTemplate.Size = new System.Drawing.Size(298, 60);
this.dataRepeater1.LayoutStyle = System.Windows.Forms.DataRepeaterLayoutStyles.Vertical;
...
((System.ComponentModel.ISupportInitialize)(this.dataRepeater1)).EndInit();
```

- The template is resized along the list only (its bottom edge, or its right edge in a horizontal list), and the
  designer writes `ItemTemplate.Size`: setting the size of the template sets `ItemSize` along the list. Between
  `BeginInit` and `EndInit` the size is applied in `EndInit`, when `LayoutStyle` is known (the designer writes the
  template first).
- When `ItemSize` or `LayoutStyle` changes while designing, the repeater reports the new size of its template through
  `IComponentChangeService`, so the designer writes it and the two stay in step.
- The designers (`DataRepeaterDesigner`: smart tag with Layout Style, Show Item Header, Enable Adding, Enable Deleting,
  and the item size of a new repeater; `DataRepeaterItemDesigner`: selection rules of the template, the hint of an empty
  template) are built into the WinForms-NT designer: see [DESIGNER.md](DESIGNER.md).

## Tests

`tests/System.Windows.Forms.Tests/DataRepeaterTests.cs` (items and binding, reuse while scrolling, the current item,
keyboard, adding and deleting, the virtual mode, layout, designing; snapshots `datarepeater-*.png`),
`DataRepeaterDesignTimeTests.cs` (what the repeater does and reports while it is designed), and the DataRepeater tab of `samples/AllControls` with its smoke steps.
