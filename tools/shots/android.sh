#!/usr/bin/env bash
# The Northwind screenshot set (docs/NORTHWIND-SHOTS.md) on an Android device or emulator: Overview, Orders and the
# order dialog over Orders, light and dark, at the device's own size, captured with `adb exec-out screencap -p`.
#
#   tools/shots/android.sh <apk> <out-dir> [prefix] [adb serial]
#   tools/shots/android.sh samples/NorthwindDashboard.Android/bin/Debug/net10.0-android/android-x64/org.winformsnt.northwind-Signed.apk shots android
#
# The app is driven with its deep links (samples/NorthwindDashboard.Android/MainActivity.cs):
#   winformsnt://northwind/<overview|orders>?theme=<light|dark>[&dialog=1]
# The first link of each theme starts the app (cold), the others reach the running activity. The app logs
# "NORTHWIND-STATE <state> <theme> ..." (logcat tag Northwind) once a state is shown; the picture is taken after that
# line, once two screenshots in a row are the same. Writes <prefix>-<light|dark>-<overview|orders|dialog>.png and
# <prefix>.log; exits 1 unless the six pictures exist and every state was reported.
set -uo pipefail
apk=${1:?apk}
out=${2:?output folder}
prefix=${3:-android}
serial=${4:-}
package=org.winformsnt.northwind
adb=${ADB:-adb}
command -v "$adb" >/dev/null 2>&1 || adb="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-/opt/android-sdk}}/platform-tools/adb"
run() { if [ -n "$serial" ]; then "$adb" -s "$serial" "$@"; else "$adb" "$@"; fi; }
mkdir -p "$out"
log="$out/$prefix.log"

run install -r "$apk" || { echo "install failed"; exit 1; }
echo "device: $(run shell getprop ro.product.model | tr -d '\r'), Android $(run shell getprop ro.build.version.release | tr -d '\r'), $(run shell wm size | tr -d '\r'), $(run shell wm density | tr -d '\r')" | tee "$log"

# Waits for the app's line of a state (at most $3 seconds; an emulator without acceleration starts the app in a minute).
reported() {
  local start line
  start=$(date +%s)
  while [ $(( $(date +%s) - start )) -lt "${3:-240}" ]; do
    line=$(run logcat -d -s Northwind:I 2>/dev/null | grep "NORTHWIND-STATE $1 $2 " | tail -1)
    if [ -n "$line" ]; then
      echo "${line#*NORTHWIND-STATE }" | tr -d '\r' | sed "s/^/state: /" | tee -a "$log"
      return 0
    fi

    sleep 2
  done

  echo "no NORTHWIND-STATE $1 $2 from the app" | tee -a "$log"
  return 1
}

# A screenshot that no longer changes: at most $2 seconds.
stable() {
  local file=$1 limit=${2:-60} start
  start=$(date +%s)
  run exec-out screencap -p > "$file.a"
  while [ $(( $(date +%s) - start )) -lt "$limit" ]; do
    sleep 2
    run exec-out screencap -p > "$file.b"
    if cmp -s "$file.a" "$file.b"; then
      mv "$file.b" "$file"
      rm -f "$file.a"
      return 0
    fi

    mv "$file.b" "$file.a"
  done

  mv "$file.a" "$file"
  echo "not stable after $limit s: $file" | tee -a "$log"
}

failed=0
for theme in light dark; do
  run shell am force-stop "$package"
  for state in overview orders dialog; do
    case "$state" in
      overview) link="winformsnt://northwind/overview?theme=$theme" ;;
      orders) link="winformsnt://northwind/orders?theme=$theme" ;;
      dialog) link="winformsnt://northwind/orders?theme=$theme&dialog=1" ;;
    esac
    start=$(date +%s)
    run logcat -c
    run shell "am start -a android.intent.action.VIEW -d '$link' $package" > /dev/null
    file="$out/$prefix-$theme-$state.png"
    rm -f "$file"
    if reported "$state" "$theme"; then
      stable "$file"
      echo "$file: $link, $(( $(date +%s) - start )) s" | tee -a "$log"
    else
      failed=1
    fi
  done
done

run shell am force-stop "$package"
for theme in light dark; do
  for state in overview orders dialog; do
    [ -s "$out/$prefix-$theme-$state.png" ] || { echo "missing: $prefix-$theme-$state.png"; failed=1; }
  done
done
exit $failed
