#!/bin/bash
# The Northwind screenshot set (docs/NORTHWIND-SHOTS.md) in a booted iOS simulator: Overview, Orders and the order
# dialog over Orders, light and dark, at the device's own size, captured with `xcrun simctl io <udid> screenshot`.
#
#   tools/shots/ios.sh <udid> <app> <out-dir> <iphone|ipad>
#   tools/shots/ios.sh "$IPHONE" samples/NorthwindDashboard.iOS/bin/Debug/net10.0-ios/iossimulator-arm64/NorthwindiOS.app shots iphone
#
# Each state is a launch with arguments (samples/NorthwindDashboard.iOS/AppDelegate.cs), the way tools/ios/smoke.sh
# launches the app (its console comes back through simctl, in the background here):
#   xcrun simctl launch --console --terminate-running-process <udid> org.winformsnt.northwind --view <overview|orders> --theme <light|dark> [--dialog]
# (not --stdout=<file>/--stderr=<file>: with a path that is not absolute SpringBoard denies the launch, "The request was
# denied by service delegate (SBMainWorkspace)"). The app writes "NORTHWIND-STATE <state> <theme> ..." (its console and
# Documents/northwind-state.log) once the state is shown; the picture is taken after that line, once two screenshots in
# a row are the same (the clock of the status bar is fixed at 9:41), and only then: a state the app did not report has
# no picture (the screen as it was goes to <prefix>-FAILED-<theme>-<state>.png, for the diagnosis).
#
# A launch that fails or an app that exits before its line is tried again (twice, the last time without --console);
# then the system log of the simulator and the crash reports are printed, and the run stops: the states after it would
# fail the same way. Writes <prefix>-<light|dark>-<overview|orders|dialog>.png and <prefix>.log; exits 1 unless the six
# pictures exist and every state was reported.
set -u
udid=$1
app=$2
out=$3
prefix=$4
bundle=org.winformsnt.northwind
mkdir -p "$out"
out=$(cd "$out" && pwd)
log="$out/$prefix.log"
console="$out/$prefix-console.txt"
state_wait=${SHOTS_STATE_WAIT:-75}

say() { echo "$@" | tee -a "$log"; }

: > "$log"
[ -d "$app" ] || { say "no app at $app"; exit 1; }
say "device: $(xcrun simctl list devices | grep "$udid" | head -1 | sed 's/^ *//')"
say "app: $(plutil -p "$app/Info.plist" 2>/dev/null | grep -E 'CFBundleIdentifier|CFBundleExecutable|MinimumOSVersion|DTPlatformName' | tr -s ' ' | tr '\n' ';')"

# As tools/ios/smoke.sh: nothing of an earlier install.
xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl uninstall "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl install "$udid" "$app" || { say "install failed"; exit 1; }
xcrun simctl ui "$udid" appearance light >/dev/null 2>&1 || true
xcrun simctl status_bar "$udid" override --time "9:41" --batteryState charged --batteryLevel 100 --cellularBars 4 --wifiBars 3 >/dev/null 2>&1 || true
data=$(xcrun simctl get_app_container "$udid" "$bundle" data 2>/dev/null)
if [ -z "$data" ]; then
  say "no data container for $bundle (not installed?)"
  exit 1
fi

state_log="$data/Documents/northwind-state.log"
launcher=
app_pid=

# The app's line of a state, if it wrote it.
state_line() {
  cat "$state_log" "$console" 2>/dev/null | grep "NORTHWIND-STATE $1 $2 " | tail -1
}

# Is what was launched still there? With --console simctl stays until the app exits; else the app's process (a
# process of this Mac).
alive() {
  if [ -n "$launcher" ]; then
    kill -0 "$launcher" 2>/dev/null
  elif [ -n "$app_pid" ]; then
    kill -0 "$app_pid" 2>/dev/null
  else
    return 1
  fi
}

stop_app() {
  xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
  if [ -n "$launcher" ]; then
    kill "$launcher" 2>/dev/null
    wait "$launcher" 2>/dev/null
  fi

  launcher=
  app_pid=
}

# Launches the app with the arguments of a state and waits for its line: launch <attempt> <state> <theme> <arguments...>.
# Returns 0 when the state was reported; 1 when the launch failed, the app exited or the line did not come in time.
launch() {
  local attempt=$1 state=$2 theme=$3 start line
  shift 3
  stop_app
  rm -f "$state_log" "$console"
  start=$(date +%s)
  if [ "$attempt" -lt 3 ]; then
    xcrun simctl launch --console --terminate-running-process "$udid" "$bundle" "$@" > "$console" 2>&1 &
    launcher=$!
  else
    # The plainest launch; the line then comes from Documents/northwind-state.log only.
    if ! xcrun simctl launch "$udid" "$bundle" "$@" > "$console" 2>&1; then
      say "launch failed (attempt $attempt, without --console): $(tr '\n' ' ' < "$console")"
      return 1
    fi

    app_pid=$(sed -n 's/^.*: \([0-9][0-9]*\)$/\1/p' "$console" | tail -1)
  fi

  while [ $(( $(date +%s) - start )) -lt "$state_wait" ]; do
    line=$(state_line "$state" "$theme")
    if [ -n "$line" ]; then
      say "state: ${line#*NORTHWIND-STATE }"
      return 0
    fi

    if ! alive; then
      # A last look: the line may have come just before the process went.
      line=$(state_line "$state" "$theme")
      if [ -n "$line" ]; then
        say "state: ${line#*NORTHWIND-STATE } (the app exited after it)"
        return 1
      fi

      if grep -q -E "An error was encountered|failed to launch|denied by service delegate" "$console" 2>/dev/null; then
        say "launch failed (attempt $attempt, $(( $(date +%s) - start )) s): $(grep -v '^$' "$console" | head -6 | tr '\n' ' ')"
      else
        say "the app exited before NORTHWIND-STATE $state $theme (attempt $attempt, $(( $(date +%s) - start )) s); its console:"
        tail -n 40 "$console" 2>/dev/null | tee -a "$log"
      fi

      return 1
    fi

    sleep 1
  done

  say "no NORTHWIND-STATE $state $theme from the app after $state_wait s (attempt $attempt); its console:"
  tail -n 40 "$console" 2>/dev/null | tee -a "$log"
  return 1
}

# Why a launch failed: the app's console, the system log of the simulator (SpringBoard about the app, the app itself)
# and the newest crash reports.
diagnose() {
  echo "::group::diagnostics ($prefix)"
  {
    echo "--- console of the last launch"
    tail -n 80 "$console" 2>/dev/null
    echo "--- installed: $(xcrun simctl get_app_container "$udid" "$bundle" app 2>&1)"
    echo "--- system log (last 3 minutes)"
    perl -e 'alarm shift; exec @ARGV' 90 xcrun simctl spawn "$udid" log show --last 3m --style compact --predicate \
      '(process == "SpringBoard" AND (eventMessage CONTAINS[c] "northwind" OR eventMessage CONTAINS[c] "denied")) OR process CONTAINS[c] "Northwind" OR (process == "runningboardd" AND eventMessage CONTAINS[c] "northwind") OR (process == "ReportCrash" AND eventMessage CONTAINS[c] "northwind")' \
      2>&1 | tail -n 200
    echo "--- crash reports"
    ls -t "$HOME/Library/Logs/DiagnosticReports" 2>/dev/null | head -8
    report=$(ls -t "$HOME/Library/Logs/DiagnosticReports"/*orthwind* 2>/dev/null | head -1)
    if [ -n "$report" ]; then
      echo "--- $report"
      head -n 150 "$report"
    fi
  } 2>&1 | tee -a "$log"
  echo "::endgroup::"
}

# A screenshot that no longer changes: at most $2 seconds.
stable() {
  local file=$1 limit=${2:-30} start
  start=$(date +%s)
  xcrun simctl io "$udid" screenshot "$file.a.png" >/dev/null 2>&1
  while [ $(( $(date +%s) - start )) -lt "$limit" ]; do
    sleep 1
    xcrun simctl io "$udid" screenshot "$file.b.png" >/dev/null 2>&1
    if cmp -s "$file.a.png" "$file.b.png"; then
      mv "$file.b.png" "$file"
      rm -f "$file.a.png"
      return 0
    fi

    mv "$file.b.png" "$file.a.png"
  done

  mv "$file.a.png" "$file"
  say "not stable after $limit s: $file"
}

failed=0
rm -f "$out/$prefix"-light-*.png "$out/$prefix"-dark-*.png "$out/$prefix"-FAILED-*.png
for theme in light dark; do
  for state in overview orders dialog; do
    case "$state" in
      overview) arguments="--view overview --theme $theme" ;;
      orders) arguments="--view orders --theme $theme" ;;
      dialog) arguments="--view orders --dialog --theme $theme" ;;
    esac
    start=$(date +%s)
    file="$out/$prefix-$theme-$state.png"
    shown=0
    for attempt in 1 2 3; do
      # shellcheck disable=SC2086
      if launch "$attempt" "$state" "$theme" $arguments; then
        shown=1
        break
      fi

      sleep 5
    done

    if [ "$shown" = 1 ]; then
      stable "$file"
      say "$file: $arguments, $(( $(date +%s) - start )) s"
    else
      failed=1
      xcrun simctl io "$udid" screenshot "$out/$prefix-FAILED-$theme-$state.png" >/dev/null 2>&1 || true
      say "FAILED $prefix-$theme-$state: $arguments, $(( $(date +%s) - start )) s; the other states are not tried"
      diagnose
      break 2
    fi
  done
done

stop_app
xcrun simctl status_bar "$udid" clear >/dev/null 2>&1 || true
rm -f "$console"
for theme in light dark; do
  for state in overview orders dialog; do
    [ -s "$out/$prefix-$theme-$state.png" ] || { say "missing: $prefix-$theme-$state.png"; failed=1; }
  done
done
exit $failed
