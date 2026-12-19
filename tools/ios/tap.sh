#!/bin/bash
# Taps the element whose accessibility label contains <label> on the screen of a booted simulator (a system alert's
# button, a notification banner), for the smoke runs (tools/ios/smoke.sh):
#   tools/ios/tap.sh <udid> <label>
# Uses idb (idb_companion, which injects touches into the simulator) when installed, else the macOS accessibility of the
# Simulator app (System Events). Prints the method used; exits 1 when nothing was tapped.
set -u
udid=$1
label=$2
# "LABEL@X,Y": X,Y (points) is tapped when LABEL is not found, for system views whose elements idb cannot see (the
# contact picker runs in another process).
fallback=""
case "$label" in
  *@*,*) fallback=${label##*@}; label=${label%@*} ;;
esac

if command -v idb >/dev/null 2>&1; then
  idb connect "$udid" >/dev/null 2>&1 || true
  # The element may not be on screen yet (an alert that is still appearing): look for it for up to TAP_WAIT seconds.
  deadline=$(( $(date +%s) + ${TAP_WAIT:-8} ))
  while :; do
    json=$(perl -e 'alarm shift; exec @ARGV' 30 idb ui describe-all --udid "$udid" --json 2>/dev/null)
    point=$(printf '%s' "$json" | LABEL="$label" python3 -c '
import json, os, sys
label = os.environ["LABEL"]
try:
    items = json.loads(sys.stdin.read() or "[]")
except Exception:
    items = []
best = None
for item in items:
    text = " ".join(str(item.get(k) or "") for k in ("AXLabel", "AXValue", "title"))
    frame = item.get("frame") or {}
    if label in text and frame.get("width", 0) > 0:
        # The smallest element that matches (the button, not the alert around it).
        area = frame["width"] * frame["height"]
        if best is None or area < best[0]:
            best = (area, frame["x"] + frame["width"] / 2, frame["y"] + frame["height"] / 2)
if best:
    print(f"{best[1]:.0f} {best[2]:.0f}")
  ')
    [ -n "$point" ] && break
    [ "$(date +%s)" -ge "$deadline" ] && break
    sleep 1
  done
  if [ -n "$point" ] && idb ui tap --udid "$udid" $point >/dev/null 2>&1; then
    echo "tap: \"$label\" with idb at $point"
    exit 0
  fi

  if [ -n "$fallback" ] && idb ui tap --udid "$udid" ${fallback%,*} ${fallback#*,} >/dev/null 2>&1; then
    echo "tap: \"$label\" not found by idb, tapped its position $fallback"
    exit 0
  fi

  echo "tap: idb did not find \"$label\"; on screen:"
  printf '%s' "$json" | python3 -c '
import json, sys
try:
    items = json.loads(sys.stdin.read() or "[]")
except Exception:
    items = []
for item in items[:40]:
    print("  ", item.get("type"), repr(item.get("AXLabel")), item.get("frame"))
'
fi

# The Simulator app's window exposes the simulated screen to the macOS accessibility API.
if pgrep -x Simulator >/dev/null 2>&1; then
  result=$(LABEL="$label" perl -e 'alarm shift; exec @ARGV' 60 osascript -e '
on run
  set wanted to system attribute "LABEL"
  tell application "System Events" to tell process "Simulator"
    repeat with w in windows
      repeat with e in (entire contents of w)
        try
          set texts to ((description of e) as text) & " " & ((name of e) as text) & " " & ((value of e) as text)
          if texts contains wanted then
            click e
            return "clicked " & ((role of e) as text)
          end if
        end try
      end repeat
    end repeat
  end tell
  return "not found"
end run' 2>&1)
  echo "tap: System Events: $result"
  case "$result" in clicked*) exit 0 ;; esac
else
  echo "tap: the Simulator app is not running"
fi

exit 1
