# OxyPlot example browser in the browser

**Website, samples and docs: [winforms-nt.org](https://winforms-nt.org)**

[OxyPlot](https://github.com/oxyplot/oxyplot)'s Windows Forms example browser (a tree of 754 examples and OxyPlot's
`PlotView`, which draws with System.Drawing) as a WinForms-NT WebAssembly page. OxyPlot's code is not copied into this
repository and not changed: it is compiled from the git submodule `oxyplot/`, pinned at commit
`dc188b7b72a0a2d605b52fae45a1de1d6166e1f1` (OxyPlot 2.2.1 clean-up). OxyPlot is MIT-licensed, Copyright (c) 2014
OxyPlot contributors (`oxyplot/LICENSE`, also in [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md) and served
with the page as `LICENSE-OxyPlot.txt`).

![The heat map example](../../docs/images/oxyplot-browser/heatmap.png)

| Dark theme (`?theme=windows11-dark`) | A phone (Pixel 7 emulation) |
|---|---|
| ![Two line series, dark theme](../../docs/images/oxyplot-browser/line-dark.png) | ![The pie example on a phone](../../docs/images/oxyplot-browser/phone-pie.png) |

## Get the sources

The submodule is not fetched by a plain clone, and the rest of the repository builds without it (this project is not
in `WinFormsNT.slnx`; building it without the submodule stops with the command below):

```bash
git submodule update --init samples/OxyPlot.Browser/oxyplot
```

It is shallow (`.gitmodules`). The full OxyPlot repository is large; only five paths are compiled, so a sparse
checkout is enough (instead of the command above, in a fresh clone):

```bash
git submodule init samples/OxyPlot.Browser/oxyplot
git clone --no-checkout --depth 1 --filter=blob:none https://github.com/oxyplot/oxyplot.git samples/OxyPlot.Browser/oxyplot
git -C samples/OxyPlot.Browser/oxyplot sparse-checkout set --no-cone \
  /Source/OxyPlot/ /Source/OxyPlot.WindowsForms/ /Source/Examples/ExampleLibrary/ /Source/Examples/WindowsForms/ /LICENSE
git submodule update --force samples/OxyPlot.Browser/oxyplot   # checks out the pinned commit: about 5 MB
```

## Build, publish, serve

Needs the .NET SDK and the `wasm-tools` workload, as the other browser samples ([docs/WASM.md](../../docs/WASM.md)):

```bash
tools/browser/publish.sh samples/OxyPlot.Browser interp /tmp/oxyplot   # interpreter: ~1 min, 9.1 MB brotli; aot: ~7.5 min, 17.0 MB
tools/browser/serve.py /tmp/oxyplot/wwwroot 8090                        # open http://127.0.0.1:8090/
# or: dotnet publish samples/OxyPlot.Browser -c Release [-p:RunAOTCompilation=false]
tools/browser/smoke.sh interp artifacts/browser oxyplot                 # the headless test (scenarios/oxyplot.js)
```

Page options: `?example=<index>|<Category/Title>|<text of a title>` (the example shown first; the first one by default,
`none` for none), `?theme=<theme name>`, `?dark`, `?window` (the form as a window on the page instead of the page),
`?nojspi` (behave as a browser without JavaScript Promise Integration), `?layout` (WFNT-NODES console lines for the
test). It uses only `Application.RunAsync`, so it runs with and without JSPI.

## How it is compiled

| Project | Compiles | Assembly |
|---|---|---|
| `lib/OxyPlot` | `oxyplot/Source/OxyPlot/**/*.cs` | `OxyPlot` |
| `lib/OxyPlot.WindowsForms` | `oxyplot/Source/OxyPlot.WindowsForms/**/*.cs`, against WinForms-NT and System.Drawing.Managed | `OxyPlot.WindowsForms` |
| `lib/ExampleLibrary` | `oxyplot/Source/Examples/ExampleLibrary/**/*.cs` and its `Resources/*` (embedded as `ExampleLibrary.Resources.*`) | `ExampleLibrary` |
| `OxyPlot.Browser.csproj` | `oxyplot/Source/Examples/WindowsForms/ExampleBrowser/**/*.cs` except `Program.cs`, `BrowserProgram.cs`, `SessionSettingsProvider.cs` | `OxyPlotBrowser` |

OxyPlot's own project files are not used: `OxyPlot.WindowsForms` and the example browser target `net*-windows` with
`UseWindowsForms` (which WinForms-NT replaces), and OxyPlot's `Directory.Build.props` adds packages and strong naming
(`OxyPlot.Sources.props` holds the shared settings and the submodule check). Every source file compiles unchanged; left
out are the example browser's `Program.cs` (the desktop entry point, replaced by `BrowserProgram.cs`) and
`MainForm.resx` (the designer's empty template, no resources).

What the page needs that the desktop has:

- `Application.ExecutablePath`: the form's constructor calls `Icon.ExtractAssociatedIcon(Application.ExecutablePath)`;
  the page's file system has no executable. WinForms-NT's browser backend now creates a stub there (a PE image without
  resources), so the form gets the default application icon, as an executable without an icon does on Windows.
- User settings: the example browser saves the selected example in `Properties.Settings` at every selection; their
  default provider has no folder in the browser (.NET for WebAssembly returns an empty path for every special folder)
  and throws. `SessionSettingsProvider` (in this sample) keeps them for the page's lifetime.
- On a page narrower than 700 px (a phone) `BrowserProgram` puts the tree above the plot.

The plot titles (OxyPlot's default 18 pt bold) are drawn since `SystemDrawing-NT` 4.2.0-preview.3 (the pictures above were taken
before and show the plots without them). OxyPlot measures text with `StringFormat.GenericTypographic` and draws it in a
rectangle of the measured size; at that size SDM's `MeasureString` returned a height below the line spacing its
`LineLimit` check used, so `DrawString` laid out no line (fixed in `SystemDrawing-NT` 4.2.0-preview.3:
[docs/sdm-issues/typographic-line-limit.md](../../docs/sdm-issues/typographic-line-limit.md)).
