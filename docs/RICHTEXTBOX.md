# RichTextBox

`System.Windows.Forms.RichTextBox` is a managed rich text editor: the RichEdit window of Windows Forms is replaced by a
document model, a layout and painting engine on System.Drawing.Managed, and an editing engine. The Windows Forms API is
kept and behaves like RichEdit; the HTML API and the optional formatting toolbar come from the Wisej.NET modern
RichTextBox (`Wisej.Web.Controls.Modern.RichTextBox`).

Sources: `src/System.Windows.Forms/Controls/RichTextBox/`.

| File | Content |
|---|---|
| `NTRichDocument.cs` | The model: `NTRichDocument`, `NTRichParagraph`, `NTRichRun`, `NTCharFormat`, `NTParaFormat`, `NTRichPicture`, `NTRichTable` |
| `RichTextConverter*.cs` | The converter ported from Wisej (`RichTextConverter.cs`): HTML sanitizer and parser, plain text writer, RTF reader, HTML reader, and the RTF and HTML writers |
| `NTRichTextEditor*.cs` | The engine: text and selection, editing and formatting, undo, layout, painting, keyboard/mouse/IME, bidirectional lines (`.Bidi.cs`), table editing (`.Tables.cs`) |
| `RichTextBox.cs` | The Windows Forms API |
| `RichTextBox.NT.cs` | Hosting: engine creation, scroll bars, selection margin, links, cursor, drag and drop |
| `RichTextBox.Html.cs`, `RichTextBox.Commands.cs`, `RichTextBox.Toolbar.cs`, `RichTextBoxToolbarTypes.cs`, `NTRichTextIcons.cs` | The Wisej API: `Html`, `SelectedHtml`, `HtmlChanged`, `ExecuteCommand`, the toolbar and its types and icons |

## Engine

`TextBoxBase` hosts an `NTTextEngine` (`Controls/TextBox/NTTextEngine.cs`): the abstract editing engine (text, selection,
clipboard, undo, lines and coordinates, scrolling, painting, input). `NTTextEditor` is the plain text engine of TextBox and
MaskedTextBox (vertical scrolling in lines); `NTRichTextEditor` is RichTextBox's (vertical scrolling in pixels).
`TextBoxBase` creates the engine with `NTCreateEngine` and drives it the same way for both.

## Document model

- A document is a list of **paragraphs**; a paragraph is a list of **runs** (text in one character format), a paragraph
  format and the format of its paragraph mark (the format typed text gets in an empty paragraph).
- **Text** (`Text`, every index of the API): the paragraphs separated by `\n` (one character, like RichEdit's paragraph
  mark). A line break inside a paragraph (RTF `\line`, HTML `br`, Shift+Enter) is `\v`; a picture is the object character
  U+FFFC. Tables have RichEdit's table structure characters (RichEdit 4.1 and later): a row starts with U+FFF9 and a
  paragraph mark, a cell ends with the cell mark `\a` (in place of the paragraph mark of its last paragraph), and the row
  ends with U+FFFB and a paragraph mark, so a row "A | B" is `"\uFFF9\nA\aB\a\uFFFB\n"`. An index in the marks belongs
  to the nearest cell paragraph (an empty selection there moves to it). The document always ends with a paragraph outside
  a table, as in RichEdit. Hidden text is part of the text.
- **Character format** (`NTCharFormat`, immutable): font family, size in points, bold/italic/underline/strikeout, fore
  and back colors (`Color.Empty` is automatic: the control's colors), baseline offset in pixels (SelectionCharOffset,
  RTF `\up`/`\dn`), superscript/subscript, protected, hyperlink address, hidden (RTF `\v`), character style (`\cs`).
- **Paragraph format** (`NTParaFormat`, immutable): alignment (left, center, right, justify), left indent of the lines
  after the first (RTF `\li`), first line indent relative to it (`\fi`), right indent, space before/after, line spacing
  (a multiple), tab stops, numbering (bullet, decimal, letters, roman) with start and level, right-to-left, block
  element (h1–h3, blockquote, pre: for HTML), horizontal rule, an exact or minimum line height (RTF `\slN\slmult0`,
  RichEdit's line spacing rules 3 and 4), the paragraph style (`\s`), and the table cell (table, row, column, span).
  Lengths are pixels at 96 DPI (15 twips).
- **Pictures**: PNG and JPEG data with a display size; other images (pasted bitmaps, toolbar pictures) are stored as PNG.
- **Tables**: a table is a run of cell paragraphs; a cell is one or more consecutive paragraphs with the same table,
  row and column (the row is an identifier, the column an index); columns have widths, a cell can span columns. Layout
  is a grid (scaled to the width of the view), the paragraphs of a cell one below the other.
- **Document-level RTF**: the stylesheet group and the information group, headers and footers and the unknown `\*`
  destinations of the document header are kept as read (`StyleSheetRtf`, `PreservedRtf`) and written back.

`NTRichDocument` extracts fragments (`Extract`: a document whose last paragraph is open) and replaces ranges with
fragments (`Replace`), which is how typing, deleting, pasting, dropping and every API that changes text work. Deleting
across paragraphs merges them (the result keeps the format of the first unless the deletion started at its beginning);
inserting several paragraphs gives the head of the target paragraph the format of the first inserted paragraph mark.
Across table cells, the rows entirely in the range (with their row marks) are removed and the text of the other cells is
cleared; rows copied whole stay a table in the fragment, and a fragment inserted into a cell becomes paragraphs of the
cell (no nested tables). `PlainText()` is the text with tabs between cells and a paragraph mark after a row (the
clipboard's text and plain text files).

## Supported RTF

Read (RichEdit, WordPad, Word): `\ansicpg` and font charsets (code pages through `CodePagesEncodingProvider`), `\uN`
with `\uc`, `\'xx`, the font and color tables, `\plain`, `\b \i \ul…\ulnone \strike \f \fs \cf \highlight \cb \chcbpat
\super \sub \nosupersub \up \dn \protect \v` (hidden text, kept), `\deleted` (dropped), `\cs \s`, `\par \line \tab` and
the special characters, `\pard \ql \qc \qr \qj \li \fi \ri \sb \sa \sl \slmult` (multiple, at least, exactly)
`\tx \rtlpar \ltrpar`, lists as `\pntext` + `{\*\pn…}`
(`\pnlvlblt \pnlvlbody \pndec \pnlcltr \pnucltr \pnlcrm \pnucrm \pnstart`) or Word's `\listtext`/`\ls`/`\ilvl`,
paragraph borders as rules, `HYPERLINK` fields, `\pict` with `\pngblip`/`\jpegblip` (`\picw \pich \picwgoal \pichgoal
\picscalex \picscaley`), tables (`\trowd \cellx \clmgf \clmrg \intbl \cell \row`, several paragraphs per cell, nested
tables flattened), embedded objects shown through their `\result`; `\stylesheet`, `\info`, `\header…`, `\footer…` and
unknown `\*` destinations before the text are kept for the round trip; other destinations are skipped.

Written like RichEdit: `{\rtf1\ansi\ansicpg1252\deff0\nouicompat\deflang1033`, font table (`\fcharset2 Symbol` for bullets),
color table, `\pard` paragraphs with the formatting above, character formatting written as differences, `\'xx` for the
Windows-1252 characters and `\uN?` for the others, `{\pntext…}{\*\pn…}` numbering, `HYPERLINK` fields, PNG/JPEG
`\pict`, tables with borders (`\par` between the paragraphs of a cell), `\v`, `\s`/`\cs` with the stylesheet read, the
kept destinations (headers and footers after the document formatting, not in a selection's RTF). Reading what is
written gives the same document.

## Supported HTML

`Html` returns a sanitized fragment and assigning it sanitizes the value (the Wisej sanitizer: only formatting elements,
safe addresses, inline styles). Read: `p div br span b strong i em u ins s strike del sub sup font a ul ol li blockquote
pre code h1–h6 hr img table/thead/tbody/tfoot/tr/td/th small big mark`, styles `color background-color font-weight
font-style font-size font-family text-decoration vertical-align text-align margin(-left/-right/-top/-bottom) padding-left
text-indent line-height` (a number or percentage: a multiple; a length: an exact height) `white-space list-style-type
display` (only `none`: hidden text), `td width`; `img` only with `data:image/png|jpeg` addresses; `a` only with
http, https, mailto, tel, ftp or relative addresses. Written: paragraphs (or the block element) with their alignment,
indents, spacing and line height (`px` for an exact or minimum height), lists (`ul`/`ol` with `type` and `start`),
tables (cell widths, `p` elements for the paragraphs of a cell), links with `target="_blank"`, pictures as data
addresses, hidden text as `display:none` spans, and spans/`b`/`i`/`u`/`s`/`sup`/`sub` for the character formatting that
differs from the control's font. Clipboard HTML uses the CF_HTML format.

## Behavior

- **Selection API**: `SelectionFont` is null when the selection has several fonts or sizes; `SelectionColor` and
  `SelectionBackColor` are `Color.Empty` for several colors; `SelectionCharOffset`, `SelectionIndent`,
  `SelectionHangingIndent`, `SelectionRightIndent` are 0, `SelectionTabs` is empty, `SelectionAlignment` is Left and
  `SelectionBullet`/`SelectionProtected` are false when the paragraphs or characters differ. A selection that ends with a
  paragraph mark does not include the next paragraph. Setting a character property with an empty selection sets the
  format of the next typed text. Like RichTextBox, these members create the handle.
- **Editing**: typing takes the format of the character before the caret (not a link); Enter splits the paragraph
  (Shift+Enter: line break; in an empty list item: ends the list); Backspace at the start of a list item removes the
  numbering; protected text cannot be changed by the user (the `Protected` event is raised); `MaxLength` limits user
  input; Insert toggles overwrite mode; IME composition is drawn at the caret.
- **Keyboard**: arrows, Ctrl+arrows (words; Ctrl+Up/Down: paragraphs), Home/End, Ctrl+Home/End, Page Up/Down, Shift to
  extend, Ctrl+A/C/X/V/Z/Y, Ctrl/Shift+Insert/Delete, Ctrl+Backspace/Delete, and RichEdit's formatting shortcuts (when
  `RichTextShortcutsEnabled`): Ctrl+B/I/U, Ctrl+L/E/R/J, Ctrl+1/2/5 (line spacing), Ctrl+Shift+L (bullet and numbering
  styles), Ctrl+Shift+&gt;/&lt; (font size), Ctrl+= and Ctrl+Shift+= (subscript, superscript).
- **Mouse**: click, Shift+click, double click (word), triple click (paragraph), drag to select (with
  `AutoWordSelection`, by words), the selection margin (`ShowSelectionMargin`: click selects lines), links (hand
  cursor; a click raises `LinkClicked` with the address of a hyperlink or the text of a detected URL).
- **Undo/redo**: multi-level; a step keeps copies of the paragraphs it changed. Typing, backspaces and deletes in a
  paragraph are merged; `UndoActionName`/`RedoActionName` report Typing, Delete, Cut, Paste, Drag and drop or Unknown.
- **Clipboard and drag and drop**: copy puts RTF, CF_HTML and text; paste takes RTF, then HTML, then text, then a
  picture (`Paste(DataFormats.Format)` takes one format, `CanPaste` checks it). With `EnableAutoDragDrop` the selection
  can be dragged (moved, or copied with Ctrl) and text, RTF and HTML dropped.
- **Layout and painting**: mixed fonts on a line with a common baseline, word wrap (or `WordWrap = false` with a
  horizontal scroll bar), `RightMargin`, `ZoomFactor` (fonts, pictures and indents), tabs (paragraph stops, then every
  half inch), justification, list markers, table borders, run backgrounds, the selection in the highlight colors, the
  caret, detected URLs (`DetectUrls`), scroll bars shown when needed (`ScrollBars`, `VScroll`/`HScroll` events),
  `ContentsResized`. Colors follow the theme (`SystemColors` through `NTTheme`).
- **Right to left**: `RightToLeft` and RTL paragraphs (`\rtlpar`) align left-aligned paragraphs to the right and have
  their indents and list markers at the right. A line with right-to-left characters, or any line of a right-to-left
  paragraph, is laid out in visual order across its formatted runs: the levels of `NTTextEditor.Bidi.cs` (strong
  characters keep their direction, numbers are left to right, neutrals between two characters of one direction take
  it, the others the paragraph direction, trailing spaces the paragraph level) reversed with rule L2 of the Unicode
  algorithm. The caret, hit testing, links and the selection highlight use the visual position of each character (at a
  direction boundary the caret stays with the text in the paragraph direction); Left and Right move the caret visually
  on such lines and to the next or previous line past their visual end; Shift extends the logical selection; Home and
  End go to the start and end of the line in reading order. Right-to-left segments are drawn as shaped strings from
  their left edge; their width comes from per-character advances, so contextual Arabic forms can be slightly off.
- **Tables**: Tab (when the box receives it: `AcceptsTab`) moves to the next cell and selects its content (Shift+Tab:
  the previous one); Tab in the last cell adds a row. Enter adds a paragraph to the cell; typing at the end of the last cell stays in it.
  The caret passes over the table marks (Right at the end of a cell goes to the start of the next one); Backspace at
  the start of a cell and Delete at its end do not merge cells, between the paragraphs of a cell they do. Rows and
  columns are inserted and deleted with `ExecuteCommand` (`InsertRowAbove`, `InsertRowBelow`, `InsertColumnLeft`,
  `InsertColumnRight`, `DeleteRow`, `DeleteColumn`, `DeleteTable`) and the toolbar's table menu; dragging a column
  border (a split cursor) resizes the column. Each is one undo step.
- **Hidden text** takes no room, is not drawn, and the caret moves over it as over one position; typing next to it is
  visible text.
- **Files**: `LoadFile`/`SaveFile` with RichText, RichNoOleObjs, PlainText, UnicodePlainText and TextTextOleObjs.

## Toolbar (WinForms-NT extension, from Wisej.NET)

`ShowToolbar` (false by default, for compatibility) shows a toolbar at the top of the control, inside its border: a
`ToolStrip` (flow layout, so it wraps on narrow controls) with the Wisej theme's look (`NTRichTextToolbarRenderer`:
toolbar, hover, pressed and checked colors as `RichTextBox.*` palette names, light and dark defaults) and its SVG icons,
drawn as vectors in the color of the state. Groups, in order, as selected by `ToolbarItems`:

| Flag | Items |
|---|---|
| History | Undo, Redo |
| BlockFormat | Paragraph, Heading 1–3, Quote, Code |
| FontName, FontSize | the fonts of `Fonts` (each shown in itself), the sizes of `FontSizes` |
| Bold, Italic, Underline, Strikethrough | toggles |
| Script | Superscript, Subscript |
| ForeColor, BackColor | the Wisej palette (Automatic and 21 swatches); the last color shows as a bar on the icon |
| Lists | Bulleted, Numbered |
| Indent | Outdent, Indent |
| Alignment | Left, Center, Right, Justify |
| Link | Link (an address field), Unlink |
| Table, Picture | a grid picker (up to 8 × 10) and the commands on the table of the caret (insert/delete rows and columns, delete the table), a picture file |
| ClearFormatting | Clear formatting |

`ToolbarButtons` adds application buttons (`RichTextBoxToolbarButton`: name, image or image source, text, tooltip,
enabled) after them; a click raises `ToolbarButtonClick`. The toolbar reflects the selection (pressed toggles,
alignment, lists, font, size, block, undo/redo) and is disabled while the control is read-only.

`ExecuteCommand(RichTextBoxCommand, string?)` runs the same commands from code: Undo, Redo, Bold, Italic, Underline,
Strikethrough, Superscript, Subscript, ForeColor/BackColor (a CSS color), BulletedList, NumberedList, Outdent, Indent,
AlignLeft/Center/Right, Justify, FormatBlock (p, h1, h2, h3, blockquote, pre), CreateLink (a safe address), Unlink,
RemoveFormat, InsertHtml (sanitized), InsertText, SelectAll, FontName, FontSize (points), InsertTable ("3x4", at most 100
rows and 30 columns), and the table commands above (WinForms-NT additions). Invalid arguments are ignored, as in Wisej.

The captions and tooltips of the toolbar are resources (`RichTextBoxToolbar_*` in `Resources/SR.resx`), so they are
localized with the other strings; the block format items keep invariant names (`Heading 1`...).

## Native text input (iOS)

The iOS keyboard (UITextInput, `System.Windows.Forms.iOS/IOSTextInput.cs`) edits a mirror of the focused text engine,
computed by `NTTextInputDocument` (core) from the `NTTextEngine` abstraction, so it works with RichTextBox as with
TextBox: the text the keyboard sees (`InputText`: the same indexes, with line feeds for line breaks, tabs for cell marks
and zero-width spaces for row marks), the marked text of a composition at the caret, index mapping, caret rectangles
with the height of the rich line, the word at an index for the edit menu.

## Not implemented / differences

- OLE objects other than PNG/JPEG pictures, `IRichEditOleCallback`, `LanguageOption`/IME conversion events
  (`ImeChange` is never raised), accessibility (UI Automation text pattern).
- RTF: styles are kept and written back but not applied from the stylesheet (the formatting of the text is read as
  written, as RichEdit does); sections, footnotes, fields other than HYPERLINK; headers and footers are kept, not shown;
  cell vertical merges, cell widths of rows after the first (all rows share the column widths).
- Tables: no nested tables (flattened), no row resizing; `Text` assigned with table marks does not create a table.
- HTML: CSS classes and style sheets are dropped by the sanitizer; Markdown (Wisej `Markdown`) is not ported.
- The upstream tests that depend on native repaint counts, RichEdit messages or RichEdit quirks are excluded (see
  `tests/System.Windows.Forms.UpstreamTests/exclusions.txt`).
