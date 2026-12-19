#!/bin/bash
# Measures the time to the first frame of an iOS sample in a booted simulator (CI, job ios-aot):
#   tools/ios/startup.sh <udid> <app> <bundle-id> <label> [runs]
# Installs the app and launches it <runs> times (default 4) in the smoke mode's startup-only variant, which writes the
# time of the first frame (samples/Gallery.iOS/Smoke.cs, startup.txt) and exits. Prints one STARTUP line per launch:
# the time from `xcrun simctl launch` and from the process start to the first frame.
set -u
udid=$1
app=$2
bundle=$3
label=$4
runs=${5:-4}

xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl uninstall "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl install "$udid" "$app" || { echo "STARTUP $label: install failed"; exit 1; }
data=$(xcrun simctl get_app_container "$udid" "$bundle" data)
for run in $(seq 1 "$runs"); do
  rm -f "$data/Documents/smoke/startup.txt"
  launched=$(perl -MTime::HiRes=time -e 'printf "%.0f", time * 1000')
  SIMCTL_CHILD_WINFORMS_NT_SMOKE=1 SIMCTL_CHILD_WINFORMS_NT_SMOKE_STARTUP_ONLY=1 \
    perl -e 'alarm shift; exec @ARGV' 120 \
    xcrun simctl launch --console --terminate-running-process "$udid" "$bundle" --smoke > /dev/null 2>&1
  if [ -f "$data/Documents/smoke/startup.txt" ]; then
    read -r frame total code < "$data/Documents/smoke/startup.txt"
    echo "STARTUP $label run $run: first frame $(( frame - launched )) ms after xcrun simctl launch, $total after the process started ($code)"
  else
    echo "STARTUP $label run $run: no first frame"
  fi
  xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
done
