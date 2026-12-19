#!/bin/bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# X11 interoperability check of the desktop backends on Linux: clipboard (xclip) and drag and drop in both directions
# (a GTK 3 window as the other application, the pointer driven by xdotool through XTEST), the PRIMARY selection of the
# text boxes (middle-click paste, xsel), under Xvfb; with the X11 backend also resizing from the edges of a window cut by
# its shape (no compositor) and the tray icon (StatusNotifierItem and its dbusmenu, against tests/X11Interop/sni_host.py
# on a private session bus).
#
#   tests/X11Interop/run.sh                          the X11 backend (the default with DISPLAY set)
#   WINFORMS_NT_PLATFORM=sdl tests/X11Interop/run.sh  the SDL3 backend
#   RUN_ON_DISPLAY=1 ...                             uses $DISPLAY instead of starting Xvfb
#
# Needs: Xvfb, xclip, xsel, xdotool, xwininfo (x11-utils), ImageMagick (convert), python3 with PyGObject and the GTK 3
# typelib (python3-gi, gir1.2-gtk-3.0). Exits with 1 when a check fails.
set -u
cd "$(dirname "$0")/../.."
OUT=$(mktemp -d)
FAILED=0

if [ "${RUN_ON_DISPLAY:-0}" != 1 ]; then
  Xvfb :97 -screen 0 1280x800x24 >/dev/null 2>&1 &
  XVFB=$!
  trap 'kill $XVFB 2>/dev/null; rm -rf "$OUT"' EXIT
  export DISPLAY=:97
  sleep 1
fi

PYTHON=
for p in python3 /usr/bin/python3 /usr/bin/python3.12 python3.12; do
  if $p -c "import gi; gi.require_version('Gtk', '3.0'); from gi.repository import Gtk" >/dev/null 2>&1; then PYTHON=$p; break; fi
done
[ -n "$PYTHON" ] || { echo "python3 with GTK 3 (PyGObject) not found"; exit 1; }

dotnet build tests/X11Interop -c Release -v q -nologo >/dev/null || { echo "build failed"; exit 1; }
APP="dotnet tests/X11Interop/bin/Release/net10.0/X11Interop.dll"

check() { # check <name> <file> <expected line (grep -F)>
  if grep -qF -- "$3" "$2"; then echo "PASS $1: $3"; else echo "FAIL $1: expected '$3'"; sed 's/^/    /' "$2"; FAILED=1; fi
}

origin() { # origin <log> -> "x y" of the window printed by the probe
  local w; w=$(grep -m1 '^WINDOW' "$1" | cut -d' ' -f2)
  xwininfo -id "$w" | awk '/Absolute upper-left X/ {x=$4} /Absolute upper-left Y/ {y=$4} END {print x, y}'
}

# --- Clipboard: WinForms-NT publishes, xclip reads -------------------------------------------------------------
timeout 30 $APP clip-set 12 > "$OUT/clipset.log" 2>&1 &
JOBS=$!
sleep 4
xclip -selection clipboard -o -t TARGETS > "$OUT/targets.txt" 2>&1
xclip -selection clipboard -o -t UTF8_STRING > "$OUT/text.txt" 2>&1
xclip -selection clipboard -o -t text/html > "$OUT/html.txt" 2>&1
xclip -selection clipboard -o -t text/rtf > "$OUT/rtf.txt" 2>&1
xclip -selection clipboard -o -t text/uri-list > "$OUT/uris.txt" 2>&1
xclip -selection clipboard -o -t image/png > "$OUT/image.png" 2>&1
check clipboard-out "$OUT/targets.txt" "image/png"
check clipboard-out "$OUT/text.txt" "Hello clipboard é"
check clipboard-out "$OUT/html.txt" "<b>bold é</b>"
check clipboard-out "$OUT/rtf.txt" '{\rtf1\ansi bold}'
check clipboard-out "$OUT/uris.txt" "file:///tmp/a%20file.txt"
file "$OUT/image.png" > "$OUT/image.txt"; check clipboard-out "$OUT/image.txt" "PNG image data, 3 x 2"
printf 'other' | xclip -selection clipboard -i >/dev/null 2>&1; sleep 1
check clipboard-owner "$OUT/clipset.log" "OWNED False"
wait $JOBS

# --- Clipboard: xclip publishes, WinForms-NT reads ---------------------------------------------------------------
get() { timeout 20 $APP clip-get > "$OUT/get.log" 2>&1; }
printf 'xclip text ü' | xclip -selection clipboard -t UTF8_STRING -i >/dev/null 2>&1; get; check clipboard-in "$OUT/get.log" "TEXT xclip text ü"
printf '<p>para ü</p>' | xclip -selection clipboard -t text/html -i >/dev/null 2>&1; get
check clipboard-in "$OUT/get.log" "HTMLHEADER True"; check clipboard-in "$OUT/get.log" "HTML <p>para ü</p>"
printf 'file:///tmp/x%%20y.txt\r\n' | xclip -selection clipboard -t text/uri-list -i >/dev/null 2>&1; get; check clipboard-in "$OUT/get.log" "FILES /tmp/x y.txt"
printf '{\\rtf1 hi}' | xclip -selection clipboard -t text/rtf -i >/dev/null 2>&1; get; check clipboard-in "$OUT/get.log" 'RTF {\rtf1 hi}'
convert -size 5x4 xc:red png:"$OUT/red.png"; xclip -selection clipboard -t image/png -i "$OUT/red.png" >/dev/null 2>&1; get; check clipboard-in "$OUT/get.log" "IMAGE 5x4"
convert -size 7x6 xc:green jpeg:"$OUT/g.jpg"; xclip -selection clipboard -t image/jpeg -i "$OUT/g.jpg" >/dev/null 2>&1; get; check clipboard-in "$OUT/get.log" "IMAGE 7x6"

# --- Drag from GTK into WinForms-NT (the left half accepts, the right half refuses) -----------------------------
drag_in() { # drag_in <offset x in the WinForms-NT window>
  timeout 30 $APP drop 15 > "$OUT/drop.log" 2>&1 &
  JOBS=$!
  timeout 30 $PYTHON tests/X11Interop/peer.py source 900 0 > "$OUT/peer.log" 2>&1 &
  JOBS="$JOBS $!"
  sleep 5
  read -r ax ay < <(origin "$OUT/drop.log")
  local tx=$((ax + $1)) ty=$((ay + 150))
  xdotool mousemove 1000 150 mousedown 1
  for i in 1 2 3 4 5 6 7 8 9 10; do xdotool mousemove $((1000 - (1000 - tx) * i / 10)) $((150 + (ty - 150) * i / 10)); sleep 0.1; done
  xdotool mousemove $((tx + 3)) $ty; sleep 0.3; xdotool mousemove $tx $ty; sleep 0.5
  xdotool mouseup 1
  sleep 3
  wait $JOBS
}
drag_in 100
check drop-in "$OUT/drop.log" "ENTER accept allowed=Copy, Move text=[peer text ü] files=[/tmp/peer file.txt] html=[<b>peer html ü</b>] image=[4x3]"
check drop-in "$OUT/drop.log" "DROP accept effect=Copy"
check drop-in "$OUT/peer.log" "PEER_END action=2"
drag_in 300
check drop-refused "$OUT/drop.log" "LEAVE refuse"
check drop-refused "$OUT/peer.log" "PEER_END action=0"

# --- Drag from WinForms-NT into GTK ------------------------------------------------------------------------------
drag_out() { # drag_out <copy|move> [escape]
  timeout 30 $APP drag 15 > "$OUT/drag.log" 2>&1 &
  JOBS=$!
  timeout 30 $PYTHON tests/X11Interop/peer.py target 900 0 "$1" > "$OUT/peer.log" 2>&1 &
  JOBS="$JOBS $!"
  sleep 5
  read -r ax ay < <(origin "$OUT/drag.log")
  xdotool mousemove $((ax + 100)) $((ay + 150)) mousedown 1; sleep 0.2
  for x in 10 30 60 100 200 300 400 500 600 700 800; do xdotool mousemove $((ax + 100 + x)) $((ay + 150)); sleep 0.1; done
  xdotool mousemove 1000 150; sleep 0.3; xdotool mousemove 1005 150; sleep 0.5
  if [ "${2:-}" = escape ]; then xdotool keydown Escape; sleep 0.3; xdotool keyup Escape; sleep 0.3; fi
  xdotool mouseup 1
  sleep 3
  wait $JOBS
}
drag_out copy
check drag-out "$OUT/peer.log" "PEER_DATA text/uri-list file:///tmp/dragged%20file.txt"
check drag-out "$OUT/peer.log" "PEER_DATA text/html <i>dragged html</i>"
check drag-out "$OUT/peer.log" "PEER_DATA text/plain;charset=utf-8 dragged text é"
check drag-out "$OUT/drag.log" "RESULT Copy"
drag_out move
check drag-out-move "$OUT/drag.log" "RESULT Move"
drag_out copy escape
check drag-out-escape "$OUT/drag.log" "RESULT None"
check drag-out-escape "$OUT/peer.log" "PEER_LEAVE"

# --- Drag between two WinForms-NT processes, and inside one ------------------------------------------------------
timeout 30 $APP drag 15 10 20 > "$OUT/drag.log" 2>&1 &
JOBS=$!
timeout 30 $APP drop 15 600 20 > "$OUT/drop.log" 2>&1 &
JOBS="$JOBS $!"
sleep 5
xdotool mousemove 110 170 mousedown 1; sleep 0.2
for x in 120 140 200 300 400 500 600 650 690; do xdotool mousemove $x 170; sleep 0.1; done
xdotool mousemove 700 170; sleep 0.5; xdotool mouseup 1
sleep 3; wait $JOBS
check winforms-to-winforms "$OUT/drop.log" "DROP accept effect=Copy text=[dragged text é] files=[/tmp/dragged file.txt] html=[<i>dragged html</i>]"
check winforms-to-winforms "$OUT/drag.log" "RESULT Copy"
timeout 30 $APP drag 15 10 20 > "$OUT/drag.log" 2>&1 &
JOBS=$!
sleep 5
xdotool mousemove 110 170 mousedown 1; sleep 0.2
for x in 120 140 200 260 300 320; do xdotool mousemove $x 170; sleep 0.1; done
xdotool mousemove 330 170; sleep 0.5; xdotool mouseup 1
sleep 3; wait $JOBS
check same-window "$OUT/drag.log" "SELFDROP effect=Move same=True"
check same-window "$OUT/drag.log" "RESULT Move"

# --- Frame clock: a one-second transition gets one frame per refresh (Present on X11, else the paced clock) -------------
timeout 30 $APP frames > "$OUT/frames.log" 2>&1
check frames "$OUT/frames.log" "FRAMES ok"
grep -E '^(CLOCK|VBLANKS|PACED|FRAMES [0-9])' "$OUT/frames.log" | sed 's/^/    /'

# --- PRIMARY selection: a middle click pastes it into the text boxes, selecting text owns it ---------------------------
point() { grep -m1 "^POINT $1 " "$OUT/primary.log" | cut -d' ' -f3-; }
timeout 40 $APP primary 25 > "$OUT/primary.log" 2>&1 &
JOBS=$!
sleep 5
printf 'beta ' | xsel --primary --input
# A left click first: the text box focused when the form was shown has its text selected (a paste would replace it).
read -r px py < <(point box6); xdotool mousemove "$px" "$py" click 1; sleep 0.3; xdotool click 2; sleep 0.7
check primary-paste "$OUT/primary.log" "TEXT box [alpha beta gamma]"
read -r px py < <(point readonly2); xdotool mousemove "$px" "$py" click 2; sleep 0.7
read -r px py < <(point rich0); xdotool mousemove "$px" "$py" click 2; sleep 0.7
check primary-paste-rich "$OUT/primary.log" "TEXT rich [beta rich text]"
read -r px py < <(point combo0); xdotool mousemove "$px" "$py" click 2; sleep 0.7
check primary-paste-combo "$OUT/primary.log" "beta combo"
# A double click on "alpha" selects the word, which owns PRIMARY.
read -r px py < <(point box1); xdotool mousemove "$px" "$py" click --repeat 2 --delay 80 1; sleep 0.7
xsel --primary --output > "$OUT/primary-out.txt" 2>&1; echo >> "$OUT/primary-out.txt"
check primary-own "$OUT/primary-out.txt" "alpha"
xclip -selection primary -o > "$OUT/primary-xclip.txt" 2>&1; echo >> "$OUT/primary-xclip.txt"
check primary-own-xclip "$OUT/primary-xclip.txt" "alpha"
wait $JOBS
check primary-readonly "$OUT/primary.log" "[read only]"
if grep -q "TEXT readonly" "$OUT/primary.log"; then echo "FAIL primary-readonly: the read-only text box changed"; FAILED=1; else echo "PASS primary-readonly: unchanged"; fi

# --- Resizing without a compositor: the edge zones of the visible frame stand for the resize margin cut by the shape ----
if [ "${WINFORMS_NT_PLATFORM:-x11}" = x11 ]; then
timeout 30 $APP drop 15 > "$OUT/resize.log" 2>&1 &
JOBS=$!
sleep 5
W=$(grep -m1 '^WINDOW' "$OUT/resize.log" | cut -d' ' -f2)
geometry() { xwininfo -id "$W" | awk '/Absolute upper-left X/ {x=$4} /Absolute upper-left Y/ {y=$4} /Width:/ {w=$2} /Height:/ {h=$2} END {print x, y, w, h}'; }
read -r wx wy ww wh < <(geometry)
rx=$((wx + ww - 8 - 3)); ry=$((wy + wh / 2))
xdotool mousemove $rx $ry; sleep 0.2; xdotool mousedown 1; sleep 0.2
for i in 1 2 3 4 5; do xdotool mousemove $((rx + i * 20)) $ry; sleep 0.1; done
xdotool mouseup 1; sleep 1
read -r _ _ ww2 _ < <(geometry)
echo "WIDTH $((ww2 - ww))" > "$OUT/resize.txt"
check resize-edge "$OUT/resize.txt" "WIDTH 100"
wait $JOBS
fi

# --- Tray icon: StatusNotifierItem and dbusmenu (X11 backend) -------------------------------------------------------
if [ "${WINFORMS_NT_PLATFORM:-x11}" = x11 ] && command -v dbus-daemon >/dev/null; then
  BUS=$(dbus-daemon --session --fork --print-address=1 --print-pid=1 --nopidfile)
  BUS_ADDRESS=$(echo "$BUS" | head -1); BUS_PID=$(echo "$BUS" | tail -1)
  DBUS_SESSION_BUS_ADDRESS=$BUS_ADDRESS timeout 30 $PYTHON tests/X11Interop/sni_host.py 20 > "$OUT/host.log" 2>&1 &
  JOBS=$!
  sleep 1.5
  DBUS_SESSION_BUS_ADDRESS=$BUS_ADDRESS timeout 30 $APP tray 8 > "$OUT/tray.log" 2>&1
  wait $JOBS; kill "$BUS_PID" 2>/dev/null
  check tray "$OUT/host.log" "ITEM Id=X11Interop Title=Tray tooltip Status=Active ToolTip=Tray tooltip Menu=/MenuBar"
  check tray "$OUT/host.log" "PIXMAP 32x32:4096"
  check tray "$OUT/host.log" "MENU Check [checkmark=0]"
  check tray "$OUT/host.log" "MENU   Child"
  check tray "$OUT/tray.log" "CLICK Left"
  check tray "$OUT/tray.log" "CLICK Right"
  check tray "$OUT/tray.log" "MENU Open"
  check tray "$OUT/tray.log" "MENU Child"
  check tray "$OUT/host.log" "AFTER Check [checkmark=1]"
fi

grep -m1 '^PLATFORM' "$OUT/clipset.log" 2>/dev/null
[ $FAILED = 0 ] && echo "All X11 interop checks passed." || echo "Some X11 interop checks failed."
exit $FAILED
