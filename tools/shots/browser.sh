#!/usr/bin/env bash
# The Northwind screenshot set (docs/NORTHWIND-SHOTS.md) of the WebAssembly build in headless Chromium (Playwright):
# Overview, Orders and the order dialog over Orders, light and dark, in a 1440x900 page at device pixel ratio 1.
#
#   tools/shots/browser.sh <out-dir> [published folder]
#
# Without a published folder, samples/NorthwindDashboard.Browser is published first with the interpreter
# (tools/browser/publish.sh, about 2 minutes; needs the wasm-tools workload) into <out-dir>/publish, removed at the end.
# Needs Node with Playwright and its Chromium, and Python 3 (tools/browser/serve.py). The page is driven with its query
# options (?view=, ?theme=, ?dialog, ?still). Writes browser-<light|dark>-<overview|orders|dialog>.png and the page
# logs; exits 1 unless the six pictures exist.
set -uo pipefail
out=${1:?output folder}
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$out"
out=$(cd "$out" && pwd)
published=${2:-}
export NODE_PATH=${NODE_PATH:-$(npm root -g)}
cd "$root"

own=
if [ -z "$published" ]; then
  published="$out/publish"
  own=1
  tools/browser/publish.sh samples/NorthwindDashboard.Browser interp "$published" || exit 1
fi

port=${SHOTS_PORT:-8397}
python3 tools/browser/serve.py "$published/wwwroot" "$port" > /dev/null 2>&1 &
server=$!
trap 'kill $server 2>/dev/null' EXIT
sleep 1

for theme in light dark; do
  for state in overview orders dialog; do
    case "$state" in
      overview) query="view=Overview&theme=$theme&still"; marker="NORTHWIND-STATE overview $theme" ;;
      orders) query="view=Orders&theme=$theme&still"; marker="NORTHWIND-STATE orders $theme" ;;
      dialog) query="dialog&view=Orders&theme=$theme&still"; marker="WFNT-ACTIVE OrderDialog" ;;
    esac
    name="browser-$theme-$state"
    if node tools/browser/run.js "http://127.0.0.1:$port/?$query" --size 1440x900 --scale 1 --wait "$marker" --settle 1500 \
        --shot "$out/$name.png" --log "$out/$name.log" > /dev/null 2>&1; then
      echo "ok     $name"
    else
      echo "FAILED $name (see $out/$name.log)"
    fi
  done
done

[ -n "$own" ] && rm -rf "$published"
missing=0
for theme in light dark; do
  for state in overview orders dialog; do
    [ -s "$out/browser-$theme-$state.png" ] || { echo "missing: browser-$theme-$state.png"; missing=1; }
  done
done
exit $missing
