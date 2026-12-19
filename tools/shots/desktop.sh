#!/usr/bin/env bash
# The Northwind screenshot set (docs/NORTHWIND-SHOTS.md) on the desktop backend of this machine: Overview, Orders and
# the order dialog over Orders, light and dark, in the real window (1440x900 client), read back from the screen.
#
#   tools/shots/desktop.sh <out-dir> [dotnet build options]
#
# Linux: the X11 backend; without DISPLAY (CI, containers) under its own Xvfb (1920x1200, 96 dpi, no window manager).
# Windows: the Win32 backend (run from the bash of Git for Windows); macOS: the AppKit backend (the terminal needs the
# screen recording permission; CI runners have it; on a display smaller than the page, the 1024x768 of a CI runner,
# the page keeps its 1440x900 and the pictures are the windows' own drawing, composed as on the screen).
# Writes <platform>-<light|dark>-<overview|orders|dialog>.png and <platform>-shots.log (what was captured and how:
# "SHOTS: capture: ..."); exits 1 unless the six pictures exist and the page had the size asked.
set -uo pipefail
out=${1:?output folder}
shift
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$out"
out=$(cd "$out" && pwd)

dotnet build "$root/samples/NorthwindDashboard" -c Release -nologo -v q -clp:ErrorsOnly "$@" || exit 1
app="$root/samples/NorthwindDashboard/bin/Release/net10.0/NorthwindDashboard.dll"

xvfb=
case "$(uname -s)" in
  Linux)
    platform=linux
    export WINFORMS_NT_PLATFORM=x11
    if [ -z "${DISPLAY:-}" ]; then
      for n in 97 98 99 100; do
        [ -e "/tmp/.X11-unix/X$n" ] && continue
        Xvfb ":$n" -screen 0 1920x1200x24 -dpi 96 -nolisten tcp > "$out/xvfb.log" 2>&1 &
        xvfb=$!
        export DISPLAY=":$n"
        break
      done
      for _ in $(seq 1 50); do [ -e "/tmp/.X11-unix/X${DISPLAY#:}" ] && break; sleep 0.1; done
    fi ;;
  Darwin)
    platform=macos
    export WINFORMS_NT_PLATFORM=mac ;;
  *)
    platform=windows
    export WINFORMS_NT_PLATFORM=win32 ;;
esac

log="$out/$platform-shots.log"
: > "$log"
missing=0
for theme in light dark; do
  dotnet "$app" --shots "$out" --theme "$theme" 2>&1 | tee -a "$log"
  status=${PIPESTATUS[0]}
  if [ "$status" != 0 ]; then
    echo "SHOTS: --theme $theme exited with $status" | tee -a "$log"
    missing=1
  fi
done

[ -n "$xvfb" ] && kill "$xvfb" 2>/dev/null
for theme in light dark; do
  for state in overview orders dialog; do
    [ -s "$out/$platform-$theme-$state.png" ] || { echo "missing: $platform-$theme-$state.png"; missing=1; }
  done
done
ls -l "$out"
exit $missing
