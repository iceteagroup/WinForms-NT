# Property editors

The controls name their property editors with `[Editor("<type name>, <assembly>", typeof(UITypeEditor))]`, and the
table of `UITypeEditor` names more by the type of the value. Classic has those editors in its design assemblies, and so
does WinForms-NT: they are in the design assembly, `System.Windows.Forms.Design` (src/System.Windows.Forms.Design,
laid out as dotnet/winforms'; see [DESIGNER.md](DESIGNER.md)), which applications ship
with System.Windows.Forms. This page lists every name, whether the type exists, and how the editors look and behave.

A `PropertyGrid` of an application and the WinForms-NT designer find them the same way, by the names of Windows Forms
(`System.Design`, `System.Drawing.Design`), which System.Windows.Forms resolves to the design assembly
(`Design/NTDesignAssembly.cs`):

- **Through a property:** `TypeDescriptor.GetProperties(x)["P"].GetEditor(typeof(UITypeEditor))`, by the name in the
  property's `[Editor]` attribute.
- **Through the type of a value alone:** `TypeDescriptor.GetEditor(type, typeof(UITypeEditor))`, by the name in the
  table in `Drawing/Design/UITypeEditor.cs` (of System.Windows.Forms). Every type that carries an `[Editor]` attribute
  for an editor of the design assembly is in that table too.

`DesignValueEditorTests.EveryEditorTheAttributesName_IsATypeOfTheDesignAssembly_ExceptTheListed` keeps this page
honest: it fails when an attribute names a type that is missing and is not in the test's list (the six attribute names
marked below as left to the designer or not done), and when a listed one arrives.

## Audit

45 names: 38 in `[Editor]` attributes, 7 more in the table of `UITypeEditor`. 6 existed, 32 are implemented by this
work (plus `FolderNameEditor`, a base no attribute names), 2 are left to the designer, 5 are not worth doing.

Public or not: an editor is public where Classic's is (`MultilineStringEditor`, `ArrayEditor`, `BinaryEditor`,
`ContentAlignmentEditor`, `CursorEditor`, `ImageEditor`, `BitmapEditor`, `IconEditor`, `BorderSidesEditor`,
`ShortcutKeysEditor`, `FolderNameEditor`; of these only `MultilineStringEditor` and `BinaryEditor` are sealed) and
internal otherwise: an internal editor is found by its name all the same, and stays free to change. The editors found
only by name (all of them) are kept in a trimmed application through `DynamicDependency` attributes next to the table.

Kind: **value** edits a plain value and needs nothing but `IWindowsFormsEditorService`; **context** also reads the
object edited (`ITypeDescriptorContext.Instance`), still with the standard services only; **design** needs the
designer itself.

| Editor (namespace) | Named by | Kind | Style | Status |
|---|---|---|---|---|
| `AnchorEditor` (S.W.F.Design) | `AnchorStyles` | value | drop-down | existed |
| `DockEditor` (S.W.F.Design) | `DockStyle` | value | drop-down | existed |
| `FormatStringEditor` (S.W.F.Design) | `DataGridViewCellStyle.Format`, `ListControl.FormatString` | value | dialog | existed |
| `StringCollectionEditor` (S.W.F.Design) | `DomainUpDown.Items`, `DataGridViewComboBoxColumn.Items`; table: `string[]`, `StringCollection`... | value | dialog | existed |
| `DataGridViewColumnCollectionEditor` (S.W.F.Design) | `DataGridView.Columns` | value | dialog | existed |
| `UITypeEditor` (S.D.Design) | `ControlBindingsCollection` (it means "no editor") | value | none | existed |
| `MultilineStringEditor` (S.CM.Design) | `Text` of buttons, labels, text boxes; `ToolTipText`; `NotifyIcon.Text`, `BalloonTipText`; `ToolTip` | value | drop-down, resizable | **implemented** |
| `ContentAlignmentEditor` (S.D.Design) | table: `ContentAlignment` (`TextAlign`, `ImageAlign`...) | value | drop-down | **implemented** |
| `CursorEditor` (S.D.Design) | `Cursor` | value | drop-down | **implemented** |
| `BorderSidesEditor` (S.W.F.Design) | `ToolStripStatusLabelBorderSides` | value | drop-down | **implemented** |
| `ShortcutKeysEditor` (S.W.F.Design) | `Keys` (`ToolStripMenuItem.ShortcutKeys`) | value | drop-down | **implemented** |
| `LinkAreaEditor` (S.W.F.Design) | `LinkLabel.LinkArea` | context (the label's text) | dialog | **implemented** |
| `MaskPropertyEditor` (S.W.F.Design) | `MaskedTextBox.Mask` | value | dialog | **implemented** |
| `MaskedTextBoxTextEditor` (S.W.F.Design) | `MaskedTextBox.Text` | context (the mask) | drop-down | **implemented** |
| `DataGridViewCellStyleEditor` (S.W.F.Design) | `DataGridViewCellStyle` | value | dialog | **implemented** |
| `StringArrayEditor` (S.W.F.Design) | `TextBoxBase.Lines`, `ToolStripTextBox.Lines` | value | dialog | **implemented** (the string collection editor) |
| `ListControlStringCollectionEditor` (S.W.F.Design) | `Items` of list and combo boxes, `AutoCompleteCustomSource` | value | dialog | **implemented** (the string collection editor) |
| `ColumnHeaderCollectionEditor` (S.W.F.Design) | `ListView.Columns` | value | dialog | **implemented** |
| `ListViewItemCollectionEditor` (S.W.F.Design) | `ListView.Items` | value | dialog | **implemented** |
| `ListViewSubItemCollectionEditor` (S.W.F.Design) | `ListViewItem.SubItems` | value | dialog | **implemented** |
| `ListViewGroupCollectionEditor` (S.W.F.Design) | `ListView.Groups` | value | dialog | **implemented** |
| `TabPageCollectionEditor` (S.W.F.Design) | `TabControl.TabPages` | value | dialog | **implemented** |
| `ToolStripCollectionEditor` (S.W.F.Design) | `ToolStripItemCollection` | value | dialog | **implemented** (derives from `ToolStripItemCollectionEditor`) |
| `TreeNodeCollectionEditor` (S.W.F.Design) | `TreeNodeCollection` | value | dialog | **implemented** |
| `ImageCollectionEditor` (S.W.F.Design) | `ImageList.ImageCollection` | value | dialog | **implemented** |
| `ArrayEditor` (S.CM.Design) | table: `Array` | value | dialog | **implemented** |
| `BinaryEditor` (S.CM.Design) | table: `byte[]`, `Stream` | value | dialog | **implemented** |
| `ImageEditor` (S.D.Design) | table: `Image` | value | file dialog; paints the value | **implemented** |
| `BitmapEditor` (S.D.Design) | table: `Bitmap` | value | file dialog; paints the value | **implemented** |
| `IconEditor` (S.D.Design) | table: `Icon` | value | file dialog; paints the value | **implemented** (its own editor, not an image editor) |
| `InitialDirectoryEditor` (S.W.F.Design) | `FileDialog.InitialDirectory`, `FolderBrowserDialog.InitialDirectory` | value | folder dialog | **implemented** (a `FolderNameEditor`) |
| `SelectedPathEditor` (S.W.F.Design) | `FolderBrowserDialog.SelectedPath` | value | folder dialog | **implemented** (a `FolderNameEditor`) |
| `HelpNamespaceEditor` (S.W.F.Design) | `HelpProvider.HelpNamespace` | value | file dialog | **implemented** (a `FileNameEditor`) |
| `ImageIndexEditor` (S.W.F.Design) | `ImageIndex`, `ImageKey`, `StateImageIndex`... of buttons, labels, tab pages, list view items, column headers, groups, tree nodes, tree views (26 properties) | context (the related `ImageList`) | drop-down; paints the value | **implemented** |
| `ToolStripImageIndexEditor` (S.W.F.Design) | `ToolStripItem.ImageKey` | context | drop-down; paints the value | **implemented** (an `ImageIndexEditor`) |
| `DataMemberFieldEditor` (S.W.F.Design) | `DisplayMember`, `ValueMember` | context (`DataSource`, `DataMember`) | drop-down | **implemented** |
| `DataMemberListEditor` (S.W.F.Design) | `DataMember` of `BindingSource`, `DataGridView`, `DataRepeater`, `ErrorProvider` | context (`DataSource`) | drop-down | **implemented** |
| `DataGridViewColumnDataPropertyNameEditor` (S.W.F.Design) | `DataGridViewColumn.DataPropertyName` | context (the grid's `DataSource`) | drop-down | **implemented** |
| `StyleCollectionEditor` (S.W.F.Design) | `TableLayoutStyleCollection` | design | dialog | **left to the designer**: rows and columns are edited together with the controls in them, and written as one change to the source |
| `DataGridViewComponentEditor` (S.W.F.Design) | `DataGridView` (a `ComponentEditor`) | design | dialog | **left to the designer**: a component editor is a command of the designer (its smart tag has Edit Columns) |
| `DataGridColumnCollectionEditor` (S.W.F.Design) | `GridColumnStylesCollection` | | | not done: of `DataGrid`, which WinForms-NT does not support |
| `DataGridColumnStyleFormatEditor` (S.W.F.Design) | `DataGridTextBoxColumn.Format` | | | not done: of `DataGrid` |
| `DataGridColumnStyleMappingNameEditor` (S.W.F.Design) | `DataGridColumnStyle.MappingName` | | | not done: of `DataGrid` |
| `DataGridTableStyleMappingNameEditor` (S.W.F.Design) | `DataGridTableStyle.MappingName` | | | not done: of `DataGrid` |
| `MetafileEditor` (S.D.Design) | table: `Metafile` | | | not done: no control of the library has a metafile property; an `Image` property takes the image editor |

Also in the design assembly, named by no attribute: `CollectionEditor`, `DateTimeEditor`, `ColorEditor`, `FontEditor`,
`FileNameEditor`, `ToolStripItemCollectionEditor` (they existed) and `FolderNameEditor` (new).

### For the designer

The editors are not used by the designer yet (the owner's decision, for now); they serve the `PropertyGrid` of an
application. For a later integration:

- The **context** editors work in a designer as they are: they read the image list and the data source from the
  live objects through `ITypeDescriptorContext.Instance`. A data source that exists only as a type of the project
  (not as an object on the design surface) is the designer's to offer.
- The collection editors change the live collection (`Clear`, then `Add` for each item, between
  `OnComponentChanging` and `OnComponentChanged` of the context; no `Clear` when the items and their order are the
  same). New tab pages, columns, tool strip items, tree nodes and images are plain objects: siting them as
  components and writing them to the source is the designer's.
- The image, icon, file and folder editors show a common dialog (`CommonDialog.ShowDialog(owner)`), not a form
  through `IWindowsFormsEditorService.ShowDialog`. The owner is `IUIService.GetDialogOwnerWindow()` when the host
  has that service, else the active form. Without an `IWindowsFormsEditorService` they do nothing, like the others.
- With `ArrayEditor`, `BinaryEditor`, `ContentAlignmentEditor` and the image editors, properties that had no editor
  before now have one (`int[]`, `byte[]`, `Image`...): a host that falls back on its own editor "when the library
  has none" sees the library's.

## Look and feel

The owner's rule: the editors look and behave almost as Classic's (the editors of Windows Forms), with their
measures, their keys and what OK, Cancel, Enter and Escape do. What is shared (`NTEditorUI.cs`, `NTSidePicker.cs`,
`NTCellPicker.cs`, `NTPickerList.cs` in `System/Windows/Forms/Design` of the design assembly) is in logical units that
the platform scales:

- **Dialogs:** Classic's measures: a 12 margin, 6 between controls, OK and Cancel (75 x 23) at the bottom right,
  anchored; OK is the accept button and Cancel the cancel button (Enter and Escape); no icon, no task bar button,
  only the close box in the title bar (a dialog that can be sized shows a size grip), centered on the owner. The
  buttons beside a list (move up, move down, delete) are pictures drawn in the text color, with their name for a
  screen reader (and as a tool tip in the collection and tree node dialogs).
  A label is above a list and on the left of a one-line field, as high as the field so that both texts are on one
  line. Dialogs with a list or a grid are resizable down to their first size, and their parts are anchored. The tab
  order is the reading order, OK and Cancel last. The collection editor's dialog has the same measures.
- **Access keys:** every label and button of the new dialogs and drop-downs has one (Alt and the letter; a label's
  key goes to the field after it), different within a dialog in each of the 14 languages: the first free letter of
  a word, or the English key in parentheses in Japanese, Korean and Chinese. OK and Cancel have Enter and Escape.
- **Drop-downs of one click** (dock, content alignment, cursor, image index, data member): a click picks and closes;
  the arrow keys (and Tab between the buttons of dock and alignment) move, Enter (and Space on a button) picks,
  Escape or a click outside closes without a pick. The lists
  select the row under the mouse, scroll beyond ten rows, and find a row by its first letters.
- **Drop-downs with several inputs** (anchor, border sides, shortcut keys, multi-line text, masked text): the value
  is taken when the drop-down closes (Enter, or a click outside); Escape cancels. Enter on a focused button presses
  that button (Reset resets) and does not close. The focus starts where typing is most useful (the key list, the
  text, the top bar of a picker).
- **The grid makes a drop-down as wide as its value column** when that is wider: the pickers follow (the box of the
  anchor and border side pickers, the middle column of the alignment buttons, the list of keys).
- **Colors:** `SystemColors` only (window, control, highlight, gray text), so the editors follow the theme, dark
  ones too. The buttons of the dock and alignment drop-downs are drawn by the theme (`ButtonRenderer`). A bar that
  is on in the anchor and border side pickers has Classic's colors on a white window (A0A0A0 in a frame of 646464);
  they are made of the window and text colors, so that the bar stands out as much in a dark theme. Fills and frames
  are whole device pixels at every scale (`NTPixelGrid`). An error is the system's error picture with a line in the
  text color, not a color of its own.
- **Texts:** all resource strings (`NT...Editor_...` in `SR.resx`), translated into the 13 languages (machine
  translations, to review, in `Resources/Localization/NT.<culture>.txt`); the pseudo-localization test opens every
  dialog and drop-down. Buttons, check boxes and labels take the width their text needs in the language shown, the
  lists above them and the drop-downs grow with them, and a test checks every dialog in every language.
- **Nested dialogs** (Open, Save, a message) are shown over the editor's dialog, and without blocking where the
  platform cannot block; a dialog closed meanwhile is not touched afterwards. A file that cannot be read or decoded
  is reported in a message and changes nothing.
- **Fonts and pictures** an editor makes (bold, fixed pitch, the error picture, copies of images) are disposed with
  it.

Per editor, with what Cancel (or Escape) does:

| Editor | What it shows | Cancel |
|---|---|---|
| Anchor | Classic's box of 90 x 90: sunken, with the control as a raised block in its middle and a bar from each side to the block. A click on a bar, or Space on the focused one, anchors the control to that side (a filled bar) or releases it (a dotted outline), and the drop-down stays open. The focus starts on the top bar; the arrow keys go to the bar of their direction and Tab goes round (left, top, right, bottom). Each bar is a check button to a screen reader. | Esc: the value stays. Enter or a click outside takes the anchors shown. |
| Dock | Classic's 94 x 116: a button per side around Fill, laid out as the sides dock, and None below; the one of the current value is pressed. A click, or Enter or Space on the focused button, picks and closes. Up and Down go through Top, Fill, Bottom and None (from Left and Right as from Fill), Left and Right through Left, Fill and Right; Tab goes round. | Esc or a click outside: the value stays. |
| Multi-line string | A text box that fills the drop-down, no wrapping, scroll bars when needed; a gray line below with the keys: Enter is a new line, Ctrl+Enter accepts, Esc cancels. The drop-down is resizable and as wide as that line. A value with lone line feeds is shown with the platform's line breaks and returned unchanged when nothing was typed. | Esc: the value stays. A click outside accepts. |
| Content alignment | Classic's 125 x 89: three rows of three buttons (24, 59 and 24 wide, 25 high), the one of the current value pressed, a focus frame on the keyboard button, whose name ("Top, Left") is the accessible name, in the language shown. Arrows, Home, End and Tab move; Enter or Space picks. | Esc or a click outside: nothing picked, the value stays. |
| Cursor | Classic's list: the standard cursors in the order of the converter (not alphabetical), each with its picture in a framed box of 32 and its name, in rows of 36; eight rows show, and the drop-down can be made larger. | As above. |
| Border sides | A picker without check boxes, in the look of the anchor editor: a sunken box with the label as a raised block and a bar along each of its edges. A click on a bar (or near it), or Space on the focused one, turns the side on (filled) or off (a dotted outline); the bar under the mouse is shaded. None and All below set no side and every side. The focus starts on the top bar; the arrow keys go to the bar of their direction, Down from the bottom bar to None, Left and Right between None and All, Up back to the picture; Tab goes round. Each bar is a check button to a screen reader. | Esc: the value stays. |
| Shortcut keys | Classic's layout: "Modifiers:" over Ctrl, Shift and Alt in a row, "Key:" over a drop-down list of the keys ("(none)", letters, digits, F1 to F24, editing and navigation keys) with Reset beside it, on the control color. Escape while the list is open closes the list alone. The editor is the `Keys` type's, so it edits every `Keys` property. For the shortcut of a `ToolStripMenuItem` there is a line below: a combination the menu would refuse (a letter alone, Shift and a letter, Enter, Tab...) shows there that it needs Ctrl or Alt, and is not returned: the value stays. Any other `Keys` property (a key of a control of the application) takes every key, alone or with modifiers, and has no such line. A key the list does not offer (set in code) is added so that it is not lost. | Esc: the value stays. |
| Link area | The label's text, read-only, with the link selected; selecting with the mouse or Shift+arrows sets Start and Length, and the two numbers set the selection. A click or moving the caret selects nothing and leaves the link. The numbers count text elements (an emoji is one), as the link label does. Without a label (no context) only the numbers. | The value stays. |
| Input mask | Common masks with a description, and `<Custom>`; the mask as text; a masked text box to try it. Typing a mask selects its row or `<Custom>`; a double click on a row accepts it; the columns follow the size of the dialog. A mask that is not valid shows the error line and disables OK. | The value stays. |
| Masked text | One masked text box with the mask, prompt, culture and typing options (reset on prompt and space, skip literals, insert mode) of the box edited. | Esc: the value stays. |
| Cell style | A property grid on a copy of the style, and a preview of a cell, normal and selected, with the style's colors (those of a grid where it has none), font, alignment, padding and format: a date with a date format, a number with another. | The style stays (the copy is dropped). |
| Collections | Classic's layout (491 x 334): "Members:" over the items, each with its index on a raised block; move up and move down beside the list; Add and Remove under it; on the right the property grid (with its toolbar) for the selected item under a label that names it ("Column1 properties:"); the item type to add in a list above Add where there are several. Remove is also the Delete key. Each derived editor creates its item with a text (a column header, a tab page...) and lists items by their text ("(empty)" for an empty one). A plain value (a number, a string, an enumeration value) is edited as `Value` in the grid, so arrays of numbers work. Add is disabled for a type the editor cannot create, with the reason as its tool tip (a tool tip shows on a disabled control too) and its accessible description. An array of several dimensions is not edited. | The collection stays, and the items looked at in the grid get their property values back (the browsable properties that can be set; not what is inside an object a property refers to). |
| Tree nodes | Classic's layout (642 x 366): a tree of copies of the nodes (with the image lists of the tree edited) with Add Root and Add Child under it, each half as wide as the tree; move up, move down (among siblings) and delete (also the Delete key) in a column beside it; a property grid with its toolbar and description on the right. New nodes are named Node and a number no node has. Buttons that cannot act are disabled. | The tree stays as it was (only copies were edited). |
| Strings | Classic's 475 x 281: the instruction over a text box with one string per line (Enter is a new line), OK and Cancel below; the dialog can be made larger. | The strings stay. |
| Images | The images with a thumbnail, index and name; Add (several files at once, each named after its file), Remove (also the Delete key), up and down; the selected image enlarged by a whole factor with sharp pixels, its index and the size it was added in, and its name. OK refills the list only when something changed, with the images as they were added where the list still has them (not its scaled copies). | The list stays; the copies the dialog made are disposed. |
| Binary | The byte count, a dump (offset, 16 bytes in hexadecimal, their characters) in a fixed-pitch font, read-only; Import, Export, Clear. Only the first 64 KB are shown, and the line above says so; the data is kept whole. A stream that cannot seek is copied into memory first (the copy replaces it); a property of its own stream type gets the data written into its stream. | The value stays (for a stream that cannot seek: its copy). |
| Image index and key | The values without an image as the property's converter names them ("(none)"; for a tree node "(default)" -1, the tree's image, and "(none)" -2), then the images of the related image list with their index (and name), or by name for a key. Without an image list, or with no (named) images, a gray line says why instead of an empty list; it is never selected. | Esc or a click outside: the value stays. |
| Data members | "(none)", then the fields of the bound list (or its list members for `DataMember`). Without a data source a gray line says so. | As above. |
| Image, bitmap, icon | The Open dialog with the file types of the editor; the value's picture in the grid is the image fitted into the box. A file that cannot be loaded is reported and the value stays. | The value stays. |
| Folders, help file | The folder dialog starting at the current value, with a description for what is asked; the Open dialog listing help files. | The value stays. |

## Tests

`tests/System.Windows.Forms.Tests`: `DesignValueEditorTests` (the audit, the edit styles, the lookup through the
properties, which editors are public, a round trip per editor with a service that runs a step in place of the user,
keys through the headless window, what Cancel leaves, files that cannot be loaded, and every dialog and drop-down in
each of the 13 languages: every text fits and the access keys differ), `PropertyGridTests` (five of the drop-downs
opened with F4 in a real grid and driven with the keyboard; the image and folder editors through the file dialog,
with a file that is no image), `PseudoLocalizationTests` (every text is a resource string), `DesignEditorTests`
(the editors that existed). The tests save pictures of the editors as `screenshots/editor-*.png` (German and
Japanese as `editor-de-*`, `editor-ja-*`), the drop-downs side by side in the themes and at 100 to 200 % as
`screenshots/editor-drop-downs-<theme>-<scale>.png` (that test also checks that the bars of the pickers are whole
pixels of their exact colors at every scale) and `screenshots/PropertyGrid_*DropDown.png` next to the test assembly.

### Not as Classic's

- **Border sides:** Classic has six check boxes (None, All and the four sides); the owner's decision is a picker
  without check boxes.
- **Shortcut keys:** the focus starts in the list of keys (Classic: on Ctrl); the list starts with "(none)" and is
  ordered letters, digits, function keys (Classic: by name, and an empty selection is none); the line for an invalid
  menu shortcut is WinForms-NT's. Enter on Reset presses Reset (Classic: closes the drop-down).
- **Anchor and border sides:** the arrow keys go to the bar of their direction (Classic: to the next or the previous
  bar); the bar under the mouse is shaded and a click a few units beside a bar counts.
- **Collections:** the item type to add is a list above Add (Classic: Add is a split button with a menu); no help
  button in the title bar (there is no help to open).
- **Tree nodes:** the label is "Nodes:" and the title "Tree Node Editor" (Classic: "Select a node to edit:",
  "TreeNode Editor").
- **Images, link area, binary, masks, cell styles, format strings, image index, data members:** the dialogs and
  lists of WinForms-NT (described above) with the shared measures; Classic edits images in the collection dialog,
  shows image indexes as a plain list, picks data members in a tree with project data sources, and its mask dialog
  has "Use ValidatingType", which need the designer.

```bash
dotnet test tests/System.Windows.Forms.Tests --filter "FullyQualifiedName~DesignValueEditorTests|FullyQualifiedName~DesignEditorTests|FullyQualifiedName~PropertyGridTests|FullyQualifiedName~PseudoLocalizationTests"
```
