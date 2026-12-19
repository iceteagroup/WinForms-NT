# SDM 4.2 (a54ad8ac, fixed in 87424ba1): text measured with GenericTypographic does not fit its own measured size

**Status: fixed** in SDM `4.2` @ `87424ba1` ("Text: LineLimit lays out the first line once its ascent + descent fits"),
in the branch package `Managed.System.Drawing` 4.2.0-preview.20261122.96a4d51 (`4.2` @ `96a4d518`, packages/README.md).
The repro below, run again with both packages (Liberation Sans for Arial; "ink" counts the dark pixels drawn in the
ceilinged box):

| Font (bold) | Measured height | `GetHeight` | Ceilinged box | a54ad8a: chars / lines / ink | 96a4d51: chars / lines / ink |
|---|---:|---:|---|---|---|
| 9.6 pt | 14.300 | 14.719 | 119 x 15 | 19 / 1 / 478 | 19 / 1 / 478 |
| 12 pt | 17.875 | 18.398 | 148 x 18 | 0 / 0 / 0 | **19 / 1 / 684** |
| 14.4 pt | 21.450 | 22.078 | 178 x 22 | 0 / 0 / 0 | **19 / 1 / 1011** |
| 18 pt | 26.812 | 27.598 | 222 x 27 | 0 / 0 / 0 | **19 / 1 / 1525** |

The measured sizes are unchanged; the first line is now laid out once the box holds its ascent + descent (further lines
still need whole line spacings, as GDI+). OxyPlot's plot titles are drawn again (`tools/browser/smoke.sh` and the
example browser through the runner; docs/BINARY-COMPAT.md).

Found with OxyPlot's Windows Forms example browser (`samples/OxyPlot.Browser`): the plot titles are not drawn, on the
desktop (Linux) and in the browser. Not worked around in WinForms-NT (the drawing is OxyPlot's, straight to SDM).

OxyPlot's `GraphicsRenderContext.DrawText` measures a string with `StringFormat.GenericTypographic` (flags
`FitBlackBox | LineLimit | NoClip`), rounds the size up (`Size.Ceiling`) and draws the string in a rectangle of that
size with the same format. With GDI+ the text fits the size `MeasureString` returned. With SDM, `MeasureString` returns
a height below the line spacing (`Font.GetHeight`), and the `LineLimit` check (`TextLayout.GetMaxLines`:
`floor(height / lineHeight)` lines) then lays out no line at all when the rounding up does not reach the line spacing:

```csharp
using Font font = new("Arial", 14.4f, FontStyle.Bold);
StringFormat format = StringFormat.GenericTypographic;
SizeF size = g.MeasureString("Normal distribution", font, int.MaxValue, format);   // 177.07 x 21.450
Size box = Size.Ceiling(size);                                                    // 178 x 22, GetHeight = 22.078
g.MeasureString("Normal distribution", font, box, format, out int chars, out int lines); // 0 chars, 0 lines
g.DrawString("Normal distribution", font, Brushes.Black, new RectangleF(0, 0, box.Width, box.Height), format); // nothing
```

| Font (Liberation Sans for Arial and Segoe UI, bold) | Measured height | `GetHeight` | Lines in the ceilinged size |
|---|---:|---:|---:|
| 9.6 pt (OxyPlot's 12: axis labels, legends) | 14.300 | 14.719 | 1 |
| 12 pt | 17.875 | 18.398 | 0 |
| 14.4 pt (OxyPlot's 18: titles) | 21.450 | 22.078 | 0 |
| 18 pt | 26.812 | 27.598 | 0 |

Expected (GDI+): the measured height is the line spacing (or the `LineLimit` check uses the height `MeasureString`
reports), so a string always fits the size measured for it. To be fixed in SDM; nothing in WinForms-NT depends on it.
