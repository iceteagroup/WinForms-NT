#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# The AT-SPI2 bridge of the SDL3 and X11 backends (Linux screen readers) end to end: a private D-Bus session with the
# accessibility bus (at-spi2-core) and an X server (Xvfb), the AtSpiSmoke form, and the out-of-process libatspi client
# tools/linux/atspi_probe.py. Exit code: the number of failed checks.
#
#   sudo apt-get install at-spi2-core gir1.2-atspi-2.0 python3-gi xvfb dbus
#   dotnet build tools/linux/atspi-smoke -c Release
#   tools/linux/atspi-smoke.sh [path/to/AtSpiSmoke.dll]
set -u
here="$(cd "$(dirname "$0")" && pwd)"
dll="${1:-$here/atspi-smoke/bin/Release/net10.0/AtSpiSmoke.dll}"

# A Python with GObject introspection and Atspi (the system one; another python3 may come first on the PATH).
python=""
for candidate in /usr/bin/python3 python3 /usr/bin/python3.12 /usr/bin/python3.13; do
  if command -v "$candidate" >/dev/null 2>&1 \
     && "$candidate" -c "import gi; gi.require_version('Atspi', '2.0'); from gi.repository import Atspi" >/dev/null 2>&1; then
    python="$candidate"
    break
  fi
done
if [ -z "$python" ]; then
  echo "FAIL no python with gi.repository.Atspi (apt-get install gir1.2-atspi-2.0 python3-gi)"
  exit 1
fi

if [ -z "${ATSPI_SMOKE_INNER:-}" ]; then
  if [ "${ATSPI_SMOKE_PLATFORM:-}" = wayland ]; then
    # The Wayland backend on the compositor of WAYLAND_DISPLAY (a headless sway or weston, docs/ARCHITECTURE.md), with a
    # session bus of our own.
    [ -n "${WAYLAND_DISPLAY:-}" ] || { echo "FAIL ATSPI_SMOKE_PLATFORM=wayland needs WAYLAND_DISPLAY (a running compositor)"; exit 1; }
    exec dbus-run-session -- env ATSPI_SMOKE_INNER=1 bash "$0" "$@"
  fi

  # An X server and a session bus of our own (the accessibility bus is started by org.a11y.Bus activation).
  exec xvfb-run -a -s "-screen 0 1024x768x24" dbus-run-session -- env ATSPI_SMOKE_INNER=1 bash "$0" "$@"
fi

# ATSPI_SMOKE_PLATFORM=x11 runs the bridge on the X11 backend, =wayland on the Wayland backend (the default is SDL3 with
# its X11 driver).
export WINFORMS_NT_PLATFORM="${ATSPI_SMOKE_PLATFORM:-sdl}"
export SDL_VIDEO_DRIVER=x11
export WINFORMS_NT_ATSPI_DEBUG=1
unset NO_AT_BRIDGE

# Two runs, each with a fresh form: without the client-side cache of libatspi (every read reaches the application),
# then with its default cache, as Orca uses it (cached names, states and children stay right only through the events
# of the bridge).
failures=0
for cache in 0 1; do
  echo "=== libatspi cache: $cache"
  log="$(mktemp)"
  dotnet "$dll" 180 >"$log" 2>&1 &
  app=$!

  # Wait for the form.
  for _ in $(seq 1 120); do
    grep -q READY "$log" && break
    kill -0 "$app" 2>/dev/null || break
    sleep 0.5
  done

  ATSPI_PROBE_CACHE=$cache "$python" -I "$here/atspi_probe.py" AtSpiSmoke
  failures=$((failures + $?))

  echo "--- application output"
  cat "$log"
  kill "$app" 2>/dev/null
  wait "$app" 2>/dev/null
  rm -f "$log"
done

# Reconnection: the accessibility bus and the registry restart while the application runs; the bridge connects to
# the new bus and embeds the application again, where a new client finds it.
echo "=== accessibility bus restart"
log="$(mktemp)"
dotnet "$dll" 120 >"$log" 2>&1 &
app=$!
for _ in $(seq 1 120); do
  grep -q READY "$log" && break
  kill -0 "$app" 2>/dev/null || break
  sleep 0.5
done
"$python" -I "$here/atspi_probe.py" AtSpiSmoke find
failures=$((failures + $?))
# Only this session's accessibility bus: the launcher activated by our session bus (it detaches from it: found by
# its environment), its bus daemon and the registry under it.
ours() {
  tr '\0' '\n' < "/proc/$1/environ" 2>/dev/null | grep -qxF "DBUS_SESSION_BUS_ADDRESS=$DBUS_SESSION_BUS_ADDRESS"
}
killtree() {
  for child in $(pgrep -P "$1"); do killtree "$child"; done
  kill "$1" 2>/dev/null
}
for process in $(pgrep -f "at-spi-bus-launcher|at-spi2-registryd"); do
  if ours "$process"; then killtree "$process"; fi
done
sleep 3
"$python" -I "$here/atspi_probe.py" AtSpiSmoke find
status=$?
failures=$((failures + status))
if grep -q "connected again" "$log"; then echo "PASS bridge connected again"; else echo "FAIL bridge connected again"; failures=$((failures + 1)); fi
echo "--- application output"
cat "$log"
kill "$app" 2>/dev/null
wait "$app" 2>/dev/null
rm -f "$log"

exit $failures
