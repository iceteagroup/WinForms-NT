#!/usr/bin/env bash
# Headless-browser smoke tests of the WebAssembly build (docs/WASM.md): publishes samples/Gallery.Browser,
# samples/AllControls.Browser, samples/NorthwindDashboard.Browser and samples/OxyPlot.Browser (when its submodule is
# initialized), serves them and drives them in headless Chromium with Playwright.
#
#   tools/browser/smoke.sh [interp|aot] [output dir] [samples]   # interp (default): about 8 minutes; aot: about 30 minutes
#   tools/browser/smoke.sh interp artifacts/browser northwind     # only the Northwind dashboard
#
# samples: a comma-separated subset of gallery,allcontrols,northwind,oxyplot (default: all four; oxyplot is skipped with
# a message when the submodule samples/OxyPlot.Browser/oxyplot is not initialized).
# The Gallery and the Northwind dashboard use only the asynchronous calls (Application.RunAsync, ShowDialogAsync,
# MessageBox.ShowAsync): they run twice, with JavaScript Promise Integration and without it (run.js --no-jspi: the
# page as Safari and Firefox see it, the loop driven by the page's events; docs/WASM.md, "Two modes").
# Needs: the wasm-tools workload, Node with Playwright and its Chromium (NODE_PATH is set to the global modules),
# Python 3. Screenshots and logs go to the output dir (default artifacts/browser).
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
MODE=${1:-interp}
OUT=$(mkdir -p "${2:-$ROOT/artifacts/browser}" && cd "${2:-$ROOT/artifacts/browser}" && pwd)
SAMPLES=",${3:-gallery,allcontrols,northwind,oxyplot},"
export NODE_PATH=${NODE_PATH:-$(npm root -g)}
export WFNT_SHOTS=$OUT
cd "$ROOT"

servers=()
trap 'for p in "${servers[@]}"; do kill "$p" 2>/dev/null || true; done' EXIT
serve() { python3 tools/browser/serve.py "$1" "$2" > /dev/null 2>&1 & servers+=($!); sleep 1; }
want() { [[ $SAMPLES == *",$1,"* ]]; }

failed=0
run() { # name url args...
  local name=$1 url=$2
  shift 2
  if node tools/browser/run.js "$url" --log "$OUT/$name.log" "$@" > /dev/null 2>&1; then
    echo "ok     $name"
  else
    echo "FAILED $name (see $OUT/$name.log)"
    failed=1
  fi
}

if want gallery; then
  tools/browser/publish.sh samples/Gallery.Browser "$MODE" "$OUT/gallery"
  serve "$OUT/gallery/wwwroot" 8391
  run gallery-input http://127.0.0.1:8391/ --scenario tools/browser/scenarios/gallery.js --shot "$OUT/gallery.png"
  run gallery-io http://127.0.0.1:8391/ --scenario tools/browser/scenarios/gallery-io.js
  run gallery-bench "http://127.0.0.1:8391/?bench" --wait WFNT-BENCH-DONE
  run gallery-dpr http://127.0.0.1:8391/ --scenario tools/browser/scenarios/gallery-dpr.js
  run gallery-hidpi "http://127.0.0.1:8391/?window" --scale 2 --size 1100x700 --shot "$OUT/gallery-hidpi.png"
  run gallery-page-hidpi http://127.0.0.1:8391/ --scale 2 --size 1100x700 --shot "$OUT/gallery-page-hidpi.png"
  # The main form is the page: no frame, the viewport's size, closed by code only; closing it closes the tab (a tab
  # opened by a script) or shows the end page or goes to ExitUrl; leaving the page asks FormClosing; ?window opts out.
  run gallery-page http://127.0.0.1:8391/ --scenario tools/browser/scenarios/gallery-page.js
  # Scrolling on a phone (touch emulation) and a desktop viewport (the wheel), with JSPI and without: every scrollable
  # control pans and flings and passes the movement to the page at its end, per axis; dialogs open centered inside the
  # page with their caption and are fitted again after a rotation (?scrolltest).
  run gallery-scroll-phone "http://127.0.0.1:8391/?scrolltest" --device "Pixel 7" --scenario tools/browser/scenarios/gallery-scroll.js
  run gallery-scroll-desktop "http://127.0.0.1:8391/?scrolltest" --size 1280x800 --scenario tools/browser/scenarios/gallery-scroll.js
  run gallery-nojspi-scroll-phone "http://127.0.0.1:8391/?scrolltest" --no-jspi --device "Pixel 7" --scenario tools/browser/scenarios/gallery-scroll.js
  run gallery-nojspi-scroll-desktop "http://127.0.0.1:8391/?scrolltest" --no-jspi --size 1280x800 --scenario tools/browser/scenarios/gallery-scroll.js
  # Without JSPI: input, menus, the About message box, the clipboard, dropped files, the file dialogs, the timings.
  run gallery-accessibility "http://127.0.0.1:8391/?a11ytest" --scenario tools/browser/scenarios/gallery-accessibility.js
  run gallery-accessibility-phone "http://127.0.0.1:8391/?a11ytest" --device "Pixel 7" --scenario tools/browser/scenarios/gallery-accessibility.js
  run gallery-nojspi-accessibility "http://127.0.0.1:8391/?a11ytest" --no-jspi --scenario tools/browser/scenarios/gallery-accessibility.js
  run gallery-nojspi-input http://127.0.0.1:8391/ --no-jspi --scenario tools/browser/scenarios/gallery.js --shot "$OUT/gallery-nojspi.png"
  run gallery-nojspi-io http://127.0.0.1:8391/ --no-jspi --scenario tools/browser/scenarios/gallery-io.js
  run gallery-nojspi-bench "http://127.0.0.1:8391/?bench" --no-jspi --wait WFNT-BENCH-DONE
  run gallery-nojspi-page http://127.0.0.1:8391/ --no-jspi --scenario tools/browser/scenarios/gallery-page.js
  for log in gallery-nojspi-input gallery-nojspi-io gallery-nojspi-bench gallery-nojspi-page gallery-nojspi-accessibility gallery-nojspi-scroll-phone gallery-nojspi-scroll-desktop; do
    if ! grep -q "WFNT-START blocking=none" "$OUT/$log.log"; then
      echo "FAILED $log: the page did not run without JSPI"
      failed=1
    fi
  done
fi

if want allcontrols; then
  tools/browser/publish.sh samples/AllControls.Browser "$MODE" "$OUT/allcontrols"
  serve "$OUT/allcontrols/wwwroot" 8392
  run allcontrols-smoke "http://127.0.0.1:8392/?smoke&small" --wait WFNT-SMOKE-DONE --timeout 600
  if ! grep -q "WFNT-SMOKE .* 0 failure(s)" "$OUT/allcontrols-smoke.log"; then
    echo "FAILED allcontrols-smoke: $(grep -h 'WFNT-SMOKE \|WFNT-FAIL' "$OUT/allcontrols-smoke.log" | head -5)"
    failed=1
  fi

  run allcontrols-media "http://127.0.0.1:8392/?tab=14" --size 1366x860 --scenario tools/browser/scenarios/allcontrols-media.js
  # AllControls is left as written for the desktop (Application.Run, ShowDialog, DoEvents): without JSPI it must say
  # so on the page, naming the asynchronous replacement, instead of hanging.
  run allcontrols-nojspi-refuses http://127.0.0.1:8392/ --no-jspi --wait "Use await Application.RunAsync" --timeout 120
fi

if want northwind; then
  # Every view, wheel and finger scrolling (drag and fling over the pre-painted scroll margin), the order dialog
  # (modal), the search palette, the dark theme and back, the Tablet and Phone profiles; then the timings and HiDPI.
  tools/browser/publish.sh samples/NorthwindDashboard.Browser "$MODE" "$OUT/northwind"
  serve "$OUT/northwind/wwwroot" 8393
  run northwind http://127.0.0.1:8393/ --size 1440x900 --scenario tools/browser/scenarios/northwind.js
  run northwind-bench "http://127.0.0.1:8393/?bench" --size 1440x900 --wait WFNT-BENCH-DONE
  run northwind-hidpi "http://127.0.0.1:8393/?theme=dark&view=Sales" --size 1280x800 --scale 2 --shot "$OUT/northwind-hidpi-dark-sales.png"
  run northwind-dialog "http://127.0.0.1:8393/?dialog&view=Orders" --size 1280x800 --wait "WFNT-ACTIVE OrderDialog" --shot "$OUT/northwind-dialog.png"
  # The asynchronous calls in both modes: the page starts, switches views, opens the order dialog (ShowDialogAsync) and
  # closes it, answers a message box (MessageBox.ShowAsync); then without JSPI (the API removed from the page, and
  # the backend's own switch ?nojspi) also the timings, the dialog at startup and the tour.
  WFNT_EXPECT_BLOCKING=jspi run northwind-async http://127.0.0.1:8393/ --size 1440x900 --scenario tools/browser/scenarios/northwind-async.js
  WFNT_EXPECT_BLOCKING=none run northwind-nojspi http://127.0.0.1:8393/ --size 1440x900 --no-jspi --scenario tools/browser/scenarios/northwind-async.js
  WFNT_EXPECT_BLOCKING=none run northwind-nojspi-query "http://127.0.0.1:8393/?nojspi" --size 1440x900 --scenario tools/browser/scenarios/northwind-async.js
  run northwind-nojspi-bench "http://127.0.0.1:8393/?bench" --no-jspi --size 1440x900 --wait WFNT-BENCH-DONE
  run northwind-nojspi-dialog "http://127.0.0.1:8393/?dialog&view=Orders" --no-jspi --size 1280x800 --wait "WFNT-ACTIVE OrderDialog" --shot "$OUT/northwind-nojspi-dialog.png"
  run northwind-nojspi-tour "http://127.0.0.1:8393/?tour&interval=300" --no-jspi --size 1280x800 --wait WFNT-TOUR-DONE
fi

if want oxyplot; then
  # OxyPlot's example browser, compiled unchanged from the submodule: examples selected in the tree (wheel or finger,
  # click or tap, Right to expand), each plot painted without an error; with JSPI, without it and on a phone.
  if [ ! -f samples/OxyPlot.Browser/oxyplot/Source/OxyPlot/PlotModel/PlotModel.cs ]; then
    echo "skip   oxyplot (the submodule is not initialized: git submodule update --init samples/OxyPlot.Browser/oxyplot)"
  else
    tools/browser/publish.sh samples/OxyPlot.Browser "$MODE" "$OUT/oxyplot"
    serve "$OUT/oxyplot/wwwroot" 8394
    run oxyplot "http://127.0.0.1:8394/?layout" --size 1280x800 --scenario tools/browser/scenarios/oxyplot.js
    run oxyplot-nojspi "http://127.0.0.1:8394/?layout" --no-jspi --size 1280x800 --scenario tools/browser/scenarios/oxyplot.js
    run oxyplot-phone "http://127.0.0.1:8394/?layout" --device "Pixel 7" --scenario tools/browser/scenarios/oxyplot.js
    if ! grep -q "WFNT-START blocking=none" "$OUT/oxyplot-nojspi.log"; then
      echo "FAILED oxyplot-nojspi: the page did not run without JSPI"
      failed=1
    fi
  fi
fi

grep -h "WFNT-BENCH \|WFNT-READY\|WFNT-SMOKE \|TIMES\|MEASURE\|CHECK FAILED" "$OUT"/*.log || true
exit $failed
