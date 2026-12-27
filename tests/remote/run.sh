#!/usr/bin/env bash
# The end-to-end tests of the remote backend and winforms-nt serve (docs/REMOTE.md), in headless Chromium (Playwright).
# The applications are served by the runner (tools/winforms-nt) as they are, and checked from the server side through
# their MCP (winforms-nt mcp):
#
#   1. samples/AllControls, without the backend next to it (serve loads the runner's copy, a startup hook): the page,
#      the pixels (identical to the application's own picture), mouse and keyboard, a blocking MessageBox, a reload that
#      returns to the same instance, the end of the application (e2e.js);
#   2. closing the tab ends the application, a reload does not (leave.js);
#   3. the key of the session, on a copy of AllControls with System.Windows.Forms.Remote.dll copied next to it: signed
#      messages, another browser and a replay refused, the HTTPS message of an insecure page (keys.js);
#   4. files and text dragged onto the page (tests/remote/apps/WinFormsDropProbe, which references the backend), with
#      an upload limit (drop.js);
#   5. a paste without the paste key, a WebView2 in an iframe, WINFORMS_NT_REMOTE_PAGE_MODE=0 and _TRACE=1
#      (tests/remote/apps/WinFormsFeatureProbe, without the backend), features.js;
#   6. an unmodified Windows build (tests/binary-compat/apps/CustomerDesk, net8.0-windows, compiled against Microsoft's
#      reference assemblies): served through winforms-nt run and the compat directory, it renders, takes clicks and
#      typing, and a reload returns to it (compat.js).
#   7. local scrolling (tests/remote/apps/WinFormsScrollProbe) behind a link of 100 ms each way: a panel, a list, a tree,
#      a list view, grids, text boxes and the Modern controls move in the page before the server answers, and end where it does (scroll.js).
#
#   tests/remote/run.sh [step...]      (steps: allcontrols leave keys drop features compat scroll; default: all)
#
# Needs Node.js with Playwright and Chromium (NODE_PATH: where Playwright is, default the global modules). The runner's
# build fetches Microsoft's reference assemblies first (tools/binary-compat/fetch-refpacks.sh). Screenshots and logs:
# artifacts/remote.
set -uo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export NODE_PATH="${NODE_PATH:-$(npm root -g)}"
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
results="$root/artifacts/remote"
steps=("$@")
[ ${#steps[@]} -eq 0 ] && steps=(allcontrols leave keys drop features compat scroll)
wants() { [[ " ${steps[*]} " == *" $1 "* ]]; }
rm -rf "$results"
mkdir -p "$results"

build() {
  if ! dotnet build "$@" -nologo -v q -clp:NoSummary > "$results/build.log" 2>&1; then
    grep -E ": error " "$results/build.log" | sort -u | head -20
    echo "FAILED: dotnet build $*"
    exit 1
  fi
}

echo "== build"
"$root/tools/binary-compat/fetch-refpacks.sh" "$root/artifacts/refpacks" > "$results/refpacks.log" 2>&1 || { cat "$results/refpacks.log"; exit 1; }
build "$root/tools/winforms-nt"
build "$root/samples/AllControls"
build "$root/tests/remote/apps/WinFormsDropProbe"
build "$root/tests/remote/apps/WinFormsFeatureProbe"
if wants scroll; then
  build "$root/tests/remote/apps/WinFormsScrollProbe"
fi
runner=(dotnet "$root/tools/winforms-nt/bin/Debug/winforms-nt.dll")
[ -f "$root/tools/winforms-nt/bin/Debug/compat/System.Windows.Forms.Remote.dll" ] || { echo "FAILED: the runner's compat directory has no remote backend"; exit 1; }
app="$root/samples/AllControls/bin/Debug/net10.0/AllControls.dll"
# Without the remote backend (the runner's copy is loaded); a copy of it with the DLL copied there too.
rm -f "$(dirname "$app")/System.Windows.Forms.Remote.dll"
copied="$results/AllControls-copied"
cp -r "$(dirname "$app")" "$copied"
cp "$root/src/System.Windows.Forms.Remote/bin/Debug/net10.0/System.Windows.Forms.Remote.dll" "$copied/"
if wants compat; then
  if ! dotnet build "$root/tests/binary-compat/apps/CustomerDesk/CustomerDesk.csproj" -c Release -nologo -v q -clp:NoSummary -o "$results/CustomerDesk" > "$results/build.log" 2>&1; then
    grep -E ": error " "$results/build.log" | sort -u | head -20
    echo "FAILED: CustomerDesk does not build"
    exit 1
  fi
fi

# A private MCP registry: the applications started by serve inherit it (WINFORMS_NT_MCP turns MCP on).
export WINFORMS_NT_MCP_DIR="$results/mcp-registry" WINFORMS_NT_MCP=1
status=0
serve=""
trap '[ -n "$serve" ] && kill $serve 2>/dev/null; wait 2>/dev/null' EXIT

# start <log> [options and application...]: winforms-nt serve on a free port, in the background; sets $port.
start() {
  local log="$1"
  shift
  [ -n "$serve" ] && { kill $serve 2>/dev/null; wait $serve 2>/dev/null; }
  port=$((20000 + RANDOM % 20000))
  "${runner[@]}" serve --port "$port" "$@" > "$log" 2>&1 &
  serve=$!
  for _ in $(seq 1 100); do
    grep -q " at http" "$log" && return 0
    kill -0 $serve 2>/dev/null || break
    sleep 0.1
  done
  cat "$log"
  echo "FAILED: winforms-nt serve did not start"
  status=1
  return 1
}

if wants allcontrols; then
  echo "== AllControls, without the backend next to it"
  if start "$results/serve.log" "$app"; then
    node "$here/e2e.js" "http://127.0.0.1:$port/" "$results" "${runner[@]}" || status=1
    cat "$results/serve.log"
    grep -q "ended (exit code 0" "$results/serve.log" || { echo "FAILED: the session did not end with exit code 0"; status=1; }
  fi
fi

if wants leave; then
  echo "== closing the tab, reloading it"
  if start "$results/serve-leave.log" --leave 3 "$app"; then
    node "$here/leave.js" "http://127.0.0.1:$port/" "$results/serve-leave.log" 3 640 790 || status=1
    cat "$results/serve-leave.log"
  fi
fi

if wants keys; then
  echo "== the key of the session (the backend next to the application)"
  if start "$results/serve-keys.log" --host 0.0.0.0 --insecure "$copied/AllControls.dll"; then
    node "$here/keys.js" "http://127.0.0.1:$port/" "$results/serve-keys.log" || status=1
    cat "$results/serve-keys.log"
  fi
fi

if wants drop; then
  echo "== files dropped from the browser"
  if WINFORMS_NT_REMOTE_MAX_UPLOAD=3 start "$results/serve-drop.log" "$root/tests/remote/apps/WinFormsDropProbe/bin/Debug/net10.0/WinFormsDropProbe.dll"; then
    node "$here/drop.js" "http://127.0.0.1:$port/" "$results/serve-drop.log" "$results" || status=1
    cat "$results/serve-drop.log"
  fi
fi

if wants features; then
  echo "== a paste without the paste key, a web view, the main form as a window, the trace"
  if WINFORMS_NT_REMOTE_PAGE_MODE=0 WINFORMS_NT_REMOTE_TRACE=1 start "$results/serve-features.log" "$root/tests/remote/apps/WinFormsFeatureProbe/bin/Debug/net10.0/WinFormsFeatureProbe.dll"; then
    node "$here/features.js" "http://127.0.0.1:$port/" "$results/serve-features.log" "$results" || status=1
    grep -v "^WINFORMS-NT-REMOTE " "$results/serve-features.log"
  fi
fi

if wants compat; then
  echo "== an unmodified Windows build (CustomerDesk.exe, net8.0-windows)"
  profile="$results/profile-CustomerDesk"
  mkdir -p "$profile"
  if XDG_DATA_HOME="$profile" XDG_CONFIG_HOME="$profile" start "$results/serve-compat.log" "$results/CustomerDesk/CustomerDesk.exe"; then
    node "$here/compat.js" "http://127.0.0.1:$port/" "$results" "${runner[@]}" || status=1
    cat "$results/serve-compat.log"
    grep -q "ended (exit code 0" "$results/serve-compat.log" || { echo "FAILED: the session did not end with exit code 0"; status=1; }
  fi
fi

if wants scroll; then
  echo "== local scrolling behind a slow link"
  if start "$results/serve-scroll.log" "$root/tests/remote/apps/WinFormsScrollProbe/bin/Debug/net10.0/WinFormsScrollProbe.dll"; then
    node "$here/scroll.js" "http://127.0.0.1:$port/" "$results" __winformsntScroll panel list tree listview:x grid:x variable || status=1
    tail -20 "$results/serve-scroll.log"
  fi
  if SCROLL_PROBE_SET=text start "$results/serve-scroll-text.log" "$root/tests/remote/apps/WinFormsScrollProbe/bin/Debug/net10.0/WinFormsScrollProbe.dll"; then
    node "$here/scroll.js" "http://127.0.0.1:$port/" "$results" __winformsntScroll text rich field:field || status=1
    tail -20 "$results/serve-scroll-text.log"
  fi
  if SCROLL_PROBE_SET=modern start "$results/serve-scroll-modern.log" "$root/tests/remote/apps/WinFormsScrollProbe/bin/Debug/net10.0/WinFormsScrollProbe.dll"; then
    node "$here/scroll.js" "http://127.0.0.1:$port/" "$results" __winformsntScroll timeline scheduler gantt:x chart:x heatmap:turns board:finger lane || status=1
    tail -20 "$results/serve-scroll-modern.log"
  fi
fi

[ $status -eq 0 ] && echo "== passed" || echo "== FAILED"
exit $status
