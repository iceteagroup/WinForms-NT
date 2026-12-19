# SDM 4.2.0-preview.1: MeasureString in an area shorter than one line, and words split by wrapping

Found when WinForms-NT moved from SDM branch builds (`Managed.System.Drawing` 4.2.0-preview.20261120.c876342) to
`SystemDrawing-NT` 4.2.0-preview.1 from nuget.org. Both were worked around in WinForms-NT; the first was a regression in
SDM.

**Status.** 1 is fixed in SDM `4.2` @ `b354581d` ("Text: the first line is laid out in an area shorter than a line"),
in the branch package `Managed.System.Drawing` 4.2.0-preview.20261122.a54ad8a (`4.2` @ `a54ad8ac`) that WinForms-NT uses
until the next `IceTeaGroup.SystemDrawing-NT` is published (packages/README.md). The `ButtonBaseAdapter.GetTextSize` workaround is
removed; the AllControls sample tests pass in Debug. The related difference of item 1 (two lines in an area one line high)
is unchanged, and 2 is not an SDM issue: `TextRenderer.WidestWord` stays. Measured again with
`Managed.System.Drawing` 4.2.0-preview.20261122.96a4d51 (`4.2` @ `96a4d518`): item 1 and the related case give the
same values as with a54ad8a (below), to the hundredth.

## 1. A line that does not fit the height of the layout area is trimmed away

```csharp
using StringFormat format = new() { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces,
    Trimming = StringTrimming.Character, Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
g.MeasureString("Go", SystemFonts.DefaultFont /* 16 px line */, new SizeF(2147483637, 3), format);
```

| SDM | Result |
|---|---|
| 4.2.0-preview.20261120.c876342 | 20 x 3 |
| 4.2.0-preview.1 | 4 x 2 (4 x 1.5 measured again with Selawik 9 pt, a 15.96 px line) |
| 4.2.0-preview.20261122.a54ad8a (`b354581d`) | 19.72 x 3, the width measured without a height limit (fixed) |
| 4.2.0-preview.20261122.96a4d51 (`96a4d518`) | 19.72 x 3 with Selawik 9 pt (18.78 x 3 with SDM's own `SystemFonts.DefaultFont`, Liberation Sans 8.25 pt, a 12.65 px line): unchanged |

GDI+ lays out a line that is only partly visible vertically (it is drawn clipped) unless `StringFormatFlags.LineLimit`
is set; `MeasureString` returns the line's width and the area's height. 4.2.0-preview.1 trims the line instead, so the
measured width depends on the height of the area.

Effect in WinForms-NT: a Button with `UseCompatibleTextRendering` (the default there) asked for its preferred size with a
small height got a smaller width. FlowLayout measures a row with the height left in the panel and lays it out with the
row's height, so it broke rows differently in the two passes ("EndIndex / BreakIndex mismatch" in Debug builds, the
AllControls sample tests). Workaround (removed with the fixed SDM): `ButtonBaseAdapter.GetTextSize` measured an area
shorter than one line without the height and clipped the height.

A related difference, same call without trimming: `"Go\nLast row"` in an area exactly one line high (16 px) measures
19.7 wide with 4.2.0-preview.1 and 49.4 wide with the branch build (the width of the first line only, against the widest
of the lines laid out). Not needed by WinForms-NT so far. Unchanged in 4.2.0-preview.20261122.a54ad8a: 19.72 x 16 in a
16 px area and 19.72 x 15.96 in an area of exactly the line height (the first line only), 49.40 x 33.42 without a height
limit. Unchanged in 4.2.0-preview.20261122.96a4d51 (Selawik 9 pt, 15.96 px line): 19.72 x 16 (3 characters, 1 line)
in a 16 px area, 19.72 x 15.96 in an area of exactly the line height, 49.40 x 33.42 (11 characters, 2 lines) without a
height limit. Which of the two GDI+ gives was not checked on Windows.

## 2. Wrapping splits a word wider than the layout width

`MeasureString` with a layout width narrower than a word now breaks the word between characters (as GDI+ does). Windows
Forms' `TextRenderer` is GDI (`DrawText` with `DT_WORDBREAK`): lines break between words only, and a word wider than the
box overflows it. Not an SDM bug (GDI+ behaves so); WinForms-NT's `TextRenderer` now never gives SDM a layout width
narrower than the widest word (`TextRenderer.WidestWord`, words separated where GDI separates them: spaces, tabs, line
feeds, not a lone carriage return or a no-break space). Upstream tests
`TextBox_GetPreferredSize_InvokeWithNewLineMultiline_ReturnsExpected` (width 10) caught it.
