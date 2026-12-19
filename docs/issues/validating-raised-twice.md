# Validating is raised twice when a click on a text box is refused

**Status:** fixed. A WinForms-NT bug in the shared mouse handling, not in a particular control: found with the
DataRepeater ([DATAREPEATER.md](../DATAREPEATER.md)), reproduced with two plain text boxes. It also affected the
MaskedTextBox, RichTextBox, DateTimePicker, MonthCalendar, ListBox, TreeView and ListView, which all take the focus
before the base mouse down.

## Symptom

The focus is on a control whose `Validating` handler sets `e.Cancel = true`. The user clicks a text box: the handler
runs **twice** for that one click. Windows Forms raises `Validating` once per attempt to move the focus. The focus stays
where it was, as it should.

A handler that reports the problem reports it twice. The DataRepeater raises `DataError` from the `Validating` of its
bound controls: with the default handler, a click on a text box of another item while the current item holds a value
the data refuses shows two message boxes. (A click on an item header, a label or a button reports it once.)

## Reproduction

In a test class deriving from `HeadlessTest` (`tests/System.Windows.Forms.Tests`):

```csharp
Form form = new() { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None };
TextBox a = new() { Location = new Point(10, 10), Width = 100 };
TextBox b = new() { Location = new Point(10, 50), Width = 100 };
form.Controls.AddRange([a, b]);
form.Show();
DoEvents();

int count = 0;
a.Validating += (_, e) => { count++; e.Cancel = true; };
a.Focus();
DoEvents();

HeadlessWindow window = WindowOf(form);
window.MouseMove(20, 60);
window.MouseDown(20, 60);      // on b
Assert.Equal(1, count);        // 2
```

Both calls happen in the mouse down (the mouse up adds none). It is the same when `b` is inside a Panel.

## Cause

The mouse down asks for the focus twice:

1. `TextBoxBase.NTOnMouseDown` (`src/System.Windows.Forms/Controls/TextBox/TextBoxBase.NT.cs`) takes the focus itself:
   `if (CanFocus && !Focused) Focus();`
2. then the base method, `Control.NTOnMouseDown` (`src/System.Windows.Forms/Control.NT.Input.cs`), does the same for
   every selectable control: `... && !Focused && CanFocus) Focus();`

When the first request succeeds, the second finds the control focused and does nothing. When validation refuses the
first, the control is still not focused and the second request validates again:

`Control.Focus` → `NTWindowManager.SetFocus` → `Control.NTOnSetFocus` → `ContainerControl.ActivateControl` →
`UpdateFocusedControl` → `EnterValidation` → `ValidateThroughAncestor` → `OnValidating`.

`DateTimePicker.NTOnMouseDown` and `MonthCalendar.NTOnMouseDown` also call `Focus()` before the base method: to check
for the same effect.

## Fix

One focus request per mouse press, whoever makes it:

- `NTTopLevelWindow` dispatches a press through `Control.NTDispatchMouseDown`, which marks the press as being dispatched.
- `Control.Focus()` records a request made for the control the press is dispatched to (`NTNoteFocusRequest`). The
  requests of other controls during the press do not count: a `Validating` handler that puts the focus back on its own
  control (`e.Cancel = true; textBox.Focus();`) does not make the clicked control ask again.
- The base `Control.NTOnMouseDown` does not ask for the focus again when the control already asked for it in this
  press (and was refused). A control that has not asked is focused by the base as before.
- The PropertyGrid's in-place editor, which forwards a press to its text box, goes through the same dispatch.

Tests: `tests/System.Windows.Forms.Tests/ValidatingOnClickTests.cs`. A refused click raises `Validating` once and a
second click once more, with the focus kept, for a TextBox (sibling and inside a Panel), MaskedTextBox, RichTextBox,
DateTimePicker, MonthCalendar, ListBox, TreeView, ListView and a Button, also when the handler focuses its own control;
an accepted click still focuses a text box and puts the caret at the click (no select-all). Without the fix 9 of the 11 cases fail (the Button and the accepted click
pass either way).

### Recheck

- **ComboBox (`DropDownList`, and a press on the button of a `DropDown`):** its mouse down asked for the focus and then
  `NTDropDown` asked again: `Validating` twice. Fixed as the native combo box does (Wine's `combo.c`, `COMBO_LButtonDown`):
  when the focus is refused the press stops there, without dropping the list down. Tests: the `ComboBox`,
  `ComboBoxDropDown` and `NumericUpDown` cases, also with a handler that focuses its own control (the two ComboBox
  cases fail without this fix).
- **Not changed: DataGridView with a handler that focuses its own control.** The press asks once; the handler's
  `Focus()` re-enters `ContainerControl` activation, which makes the active control the refusing one again before the
  outer validation marks the grid as `ValidationCancelled`. The grid then handles the click (`OnCellMouseClick` →
  `BeginEdit` → the editing control asks for the focus) and the refusing control validates a second time, on the
  mouse up. This is the ported `ContainerControl` logic (`ValidateThroughAncestor`, the `currentActiveControl ==
  _activeControl` check), and the same re-entrance happens with native focus messages on Windows, so it is left as
  is until it can be compared with Windows Forms on Windows. Without the handler's `Focus()` the grid validates once.
