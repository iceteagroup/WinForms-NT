# SDM: glyph masks of different sizes share a cache key

**Status:** SDM bug, fix proposed in [`glyph-cache.patch`](glyph-cache.patch) (against SDM `c964bd5`, branch
`42/no-sixlabors`). Fixed in SDM (commit e1128ad, in the package of `packages/`). No WinForms-NT workaround (see below).

## Symptom

After some text has been drawn in the process, later text shows glyphs at another size, overlapping their
neighbours: "ɴo alerts in the last 24 hours" and "ѕomething went wrong" (ModernVisualTests, after
`Avatar_Snapshot`), "Revenuequintie" in the Northwind map legend, misshapen letters in the card subtitle "Markers show customers…", "Mere"
for "Mère". Each drawing alone is right, which is why the reductions in `docs/PORTING.md` did not reproduce it.

| | before | after the patch |
|---|---|---|
| Modern EmptyState (after Avatar) | ![](glyph-cache/modern-emptystate-before.png) | ![](glyph-cache/modern-emptystate-after.png) |
| Northwind Customers, map legend | ![](glyph-cache/northwind-customers-legend-before.png) | ![](glyph-cache/northwind-customers-legend-after.png) |
| Northwind Customers, map card | ![](glyph-cache/northwind-customers-map-top-before.png) | ![](glyph-cache/northwind-customers-map-top-after.png) |

## Root cause

`Graphics.DrawString` draws unrotated text from `GlyphMaskCache.Shared`
(`NET/System/Drawing/Engine/Text/Layout/TextGeometry.Masks.cs`, `BuildMaskedFill`). A mask is keyed by
`GlyphMaskKey(faceId, glyph, linear, bold, subX, subY, mode, hinting, pixelsPerEm)` where `linear` is "the linear part
of the glyph-to-device transformation" and is supposed to carry the size.

But the outline the mask is rasterized from is **already scaled**: `GlyphOutlineCache` stores unhinted outlines up to
128 ppem pre-scaled to a *size bucket* (1/4 px), and `GlyphOutlineCache.GetToPixels` returns only the *residual* scale
`pixelsPerEm / (bucket / 4)`. So `linear = residual × (1/deviceScale) × layoutToWorld × worldToDevice`, which is
**exactly the identity for every size that is a multiple of 1/4 px** (10 px, 12 px, 13 px, 14 px, 9 pt = 12 px,
10.5 pt = 14 px, …). The size was only added to the key for hinted outlines
(`hinting != HintingMode.None ? pixelsPerEm : 0`, TextGeometry.Masks.cs line 108 at `c964bd5`); for unhinted ones it
is 0. Hence:

> `TextGeometry.Masks.cs:108` — two sizes on a quarter pixel of the same face, glyph, synthetic bold, rasterization
> mode and sub-pixel position (1/8 px) produce the same `GlyphMaskKey`; whichever size is drawn first wins and the
> other gets its mask.

`TextRenderingHint.AntiAlias` (what WinForms-NT's `TextRenderer` uses) does not grid-fit, so all WinForms-NT text is
unhinted and affected. The other candidates were checked and are fine: `GlyphOutlineCache` keys by
(face, glyph, bucket, hinting mode) and is correct; the outline (non-mask) path and layout/advances use the exact size
(advances were right in every broken image: only the glyph shapes are wrong, which is why the glyphs overlap); font
fallback and per-`Font` caching play no part (the faces are the same `OpenTypeFace` because WinForms-NT loads Selawik
once into one `PrivateFontCollection`, and the face id is in the key).

Why it looked order- and unit-dependent:

- The sub-pixel position must also match (1/8 px of the glyph origin, both axes), so only some glyphs of a string
  collide: "N" of the 10 px avatar "ND" landed on the same eighth of a pixel as the "N" of the 14 px title.
- Pixel-unit fonts are always on a quarter pixel (residual 1); point fonts usually are not (10 pt = 13.33 px:
  residual 1.0063), which explains the earlier "pixel fonts glitch, point fonts don't" observation. Point fonts on a
  quarter pixel (7.5 pt, 9 pt, 10.5 pt, 12 pt at 96 dpi) collide just the same.
- Many collisions go unnoticed: in the Avatar + EmptyState run, 727 of 954 mask lookups were hits and many of those
  were masks of another size (111), mostly the other Selawik face at 13 px drawn with its 12 px masks (one pixel off, still readable).

### Evidence

A trace (0-based line numbers) in `BuildMaskedFill` (face id, glyph, ppem, `linear`, sub-pixel, hit) during
`--filter "FullyQualifiedName~Avatar_Snapshot|FullyQualifiedName~EmptyState_Snapshot"`:

```
line 47:  face=1 glyph=58 ppem=10 lin=(1,1) sub=3,1 mode=BoxFilter hint=None hit=False      <- Avatar "N", 10 px bold
line 49:  face=1 glyph=81 ppem=10 lin=(1,1) sub=0,1 mode=BoxFilter hint=None hit=False      <- Avatar "S", 10 px bold
line 345: face=1 glyph=58 ppem=14 lin=(1,1) sub=3,1 mode=BoxFilter hint=None hit=True 10x11 <- title "N", 14 px: 10 px mask
line 228: face=1 glyph=81 ppem=14 lin=(1,1) sub=0,1 mode=BoxFilter hint=None hit=True 9x11  <- title "S", 14 px: 10 px mask
line 162: face=2 glyph=137 ppem=13 lin=(1,1) sub=5,0 mode=BoxFilter hint=None hit=True 9x10 <- created at 12 px
```

The SDM corpus (`tests/System.Drawing.Corpus`, all 1,278 cases in one process, compared with the GDI+ goldens v1)
has the same result with and without the patch (1,085 matches, no regression); side by side, only text cases change,
by 0.003 % on average (cases that were drawn with another size's masks).

## Minimal repro

`tests/System.Windows.Forms.Tests/GlyphMaskCacheTests.cs` (SDM public API only; skipped until SDM has the fix):
load Selawik Bold into a fresh `PrivateFontCollection` (a face no other test used), draw "N" at 10 px at all 64
sub-pixel positions, then draw "N" at 14 px and measure its ink height. Without the fix it is 7 px (the 10 px glyph)
instead of 10 px; also 12 → 16 px, 14 → 10 px and 7.5 pt → 10.5 pt. With the patch the 4 cases pass.

The patch adds the same test at engine level to SDM (`tests/System.Drawing.Engine.Tests/Text/GlyphMaskCacheTests.cs`:
`KeysDistinguishTheOutlineSize`, `MaskedTextIsDrawnAtItsSizeAfterAnotherSize`, with `Resources/Arial.ttf`); it fails
without the code change (mask height 11 instead of 14, etc.).

## Proposed fix (`glyph-cache.patch`)

Key the mask by the size the cached outline is stored at, i.e. the part of the glyph scale that `linear` does not
include:

```csharp
float outlineSize = hinting != HintingMode.None ? pixelsPerEm : GlyphOutlineCache.GetSizeBucket(pixelsPerEm);
var key = new GlyphMaskKey(face.Face.Id, g.Glyph, linear, bold, subX, subY, glyphMode, hinting, outlineSize);
```

and rename the `GlyphMaskKey` field `pixelsPerEm` to `outlineSize` with the documentation of what it means. The size
bucket (not the exact ppem) is enough because `linear` already holds the residual scale, so sizes within one bucket
still differ by `linear`; above 128 ppem the bucket is 0 and `linear` holds the full scale, as before. Masks are not
shared any less than intended (two masks of different sizes were never meant to be shared).

Validation with the patch applied in a local checkout of SDM:

- `System.Drawing.Engine.Tests`: 2,178 passed (build with `-p:LangVersion=13` and run with `DOTNET_ROLL_FORWARD=Major`
  on a .NET 10-only machine: the net8.0 test project does not compile as C# 14, unrelated to this change).
- Corpus: no change against the GDI+ goldens (see above).
- WinForms-NT: all tests pass, including the unskipped repro; both repros above render correctly (images above).

Applied in SDM as e1128ad (historical: `git apply docs/sdm-issues/glyph-cache.patch` in an SDM checkout before that commit).

## WinForms-NT workaround: none

The collision needs only the same face, glyph, sub-pixel position and a size on a quarter pixel, so every caller of
`Graphics.DrawString` is exposed, not only `TextRenderer` (Label, GroupBox, ChartView, the text editor and others draw
directly). The options considered were not safe enough to ship:

- nudging every em size off the quarter pixel (by an amount that depends on the size, so residuals differ) changes
  layout and metrics of all text slightly, needs a `Font` per size, and still leaves rare collisions;
- drawing with a non-uniform transform (M22 = 1 + ε) to bypass the mask path makes every glyph rasterize from its
  outline on each draw (the mask cache exists for performance), changes antialiasing slightly, and only covers
  `TextRenderer`;
- grid fitting (`AntiAliasGridFit`) keys masks correctly but changes the look of all text.

The fix belongs in SDM; until it lands the repro test stays skipped and `docs/PORTING.md` lists the issue.
