#!/bin/bash
# Runs the smoke mode of an iOS sample in a booted simulator (CI, .github/workflows/ios.yml):
#   tools/ios/smoke.sh <udid> <app> <bundle-id> <out-dir> [timeout-seconds]
# Installs the app, launches it with --smoke, answers its requests for simulator screenshots (Documents/smoke/requests,
# see samples/Gallery.iOS/Smoke.cs), waits for it to exit, copies Documents/smoke to <out-dir> with a final simulator
# screenshot, prints every screenshot as base64 of a PNG downscaled to 600 px (BEGIN-PNG/END-PNG lines) and the app log,
# and exits 1 unless the app reported SMOKE PASSED (the gallery's run includes the WKWebView check of WebSmoke.cs).
set -u
udid=$1
app=$2
bundle=$3
out=$4
limit=${5:-660}
mkdir -p "$out"
tools=$(cd "$(dirname "$0")" && pwd)

xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl uninstall "$udid" "$bundle" >/dev/null 2>&1 || true
xcrun simctl install "$udid" "$app" || { echo "SMOKE FAILED: install"; exit 1; }
# Location for the Device page (no prompt), and a position to report.
xcrun simctl privacy "$udid" grant location "$bundle" >/dev/null 2>&1 || true
xcrun simctl privacy "$udid" grant photos "$bundle" >/dev/null 2>&1 || true
xcrun simctl location "$udid" set 41.8902,12.4922 >/dev/null 2>&1 || true
# Notifications: simctl privacy has no notifications service (shown for the record); applesimutils writes the
# notification settings of the simulator when it is installed. Otherwise the app taps Allow on the prompt (tools/ios/tap.sh).
echo "notifications: simctl privacy: $(xcrun simctl privacy "$udid" grant notifications "$bundle" 2>&1 | head -n 2 | tr '\n' ' ')"
if command -v applesimutils >/dev/null 2>&1; then
  echo "notifications: applesimutils: $(perl -e 'alarm shift; exec @ARGV' 60 applesimutils --byId "$udid" --bundle "$bundle" --setPermissions notifications=YES 2>&1 | tail -n 2 | tr '\n' ' ')"
fi

data=$(xcrun simctl get_app_container "$udid" "$bundle" data)
smoke="$data/Documents/smoke"
rm -rf "$smoke"
mkdir -p "$smoke/requests"
echo "app data: $data"

# Simulator screenshots on request (they show the keyboard and the system sheets, which the app cannot render).
(
  while true; do
    for request in "$smoke"/requests/*; do
      [ -f "$request" ] || continue
      case "$request" in *.done) continue ;; esac
      [ -f "$request.done" ] && continue
      name=$(basename "$request")
      xcrun simctl io "$udid" screenshot "$out/sim-$name.png" >/dev/null 2>&1
      # Commands the app asks for between steps (open a URL, move the location...).
      if [ -s "$request" ] && grep -q '^cmd:' "$request"; then
        while IFS= read -r line; do
          case "$line" in
            cmd:openurl\ *) xcrun simctl openurl "$udid" "${line#cmd:openurl }" ;;
            cmd:location\ *) xcrun simctl location "$udid" set "${line#cmd:location }" ;;
            cmd:appearance\ *) xcrun simctl ui "$udid" appearance "${line#cmd:appearance }" ;;
            # A remote notification: the APNs payload file the app wrote in Documents/smoke (Device.PushNotifications).
            cmd:push\ *) echo "push: $(xcrun simctl push "$udid" "$bundle" "$smoke/${line#cmd:push }" 2>&1 | tr '\n' ' ')" ;;
            # Sends the app to the background (Settings comes to the front), pushes FILE, waits SECONDS, takes a
            # screenshot (the banner), taps LABEL, then brings the app back if the tap did not.
            cmd:pushbackground\ *)
              rest=${line#cmd:pushbackground }
              file=${rest%% *}; rest=${rest#* }
              xcrun simctl launch "$udid" com.apple.Preferences >/dev/null 2>&1
              sleep 1
              echo "push: $(xcrun simctl push "$udid" "$bundle" "$smoke/$file" 2>&1 | tr '\n' ' ')"
              sleep "${rest%% *}"
              xcrun simctl io "$udid" screenshot "$out/sim-$name-banner.png" >/dev/null 2>&1
              bash "$tools/tap.sh" "$udid" "${rest#* }"
              sleep 2
              xcrun simctl launch "$udid" "$bundle" >/dev/null 2>&1 || true
              sleep 1 ;;
            # Taps the element labelled LABEL (an alert button, a banner).
            cmd:tap\ *) bash "$tools/tap.sh" "$udid" "${line#cmd:tap }" ;;
            # Biometrics of the simulator: enroll/unenroll Face ID and Touch ID, a matching or non-matching face/finger.
            cmd:biometric\ *)
              case "${line#cmd:biometric }" in
                enroll|unenroll)
                  [ "${line#cmd:biometric }" = enroll ] && value=1 || value=0
                  xcrun simctl spawn "$udid" notifyutil -s com.apple.BiometricKit.enrollmentChanged "$value" >/dev/null 2>&1
                  xcrun simctl spawn "$udid" notifyutil -p com.apple.BiometricKit.enrollmentChanged >/dev/null 2>&1 ;;
                match|nomatch)
                  kind=${line#cmd:biometric }
                  xcrun simctl spawn "$udid" notifyutil -p "com.apple.BiometricKit_Sim.pearl.$kind" >/dev/null 2>&1
                  xcrun simctl spawn "$udid" notifyutil -p "com.apple.BiometricKit_Sim.fingerTouch.$kind" >/dev/null 2>&1 ;;
              esac
              echo "biometric: ${line#cmd:biometric }" ;;
            # The app opened another app (Maps, Messages...): after SECONDS, a screenshot of it, then the app comes back.
            cmd:away\ *)
              sleep "${line#cmd:away }"
              xcrun simctl io "$udid" screenshot "$out/sim-$name-away.png" >/dev/null 2>&1
              xcrun simctl launch "$udid" "$bundle" >/dev/null 2>&1 || true
              sleep 1 ;;
            # Sends the app to the background (Settings comes to the front) for SECONDS, takes a screenshot (a banner),
            # taps LABEL, then brings the app back if the tap did not.
            cmd:background\ *)
              rest=${line#cmd:background }
              xcrun simctl launch "$udid" com.apple.Preferences >/dev/null 2>&1
              sleep "${rest%% *}"
              xcrun simctl io "$udid" screenshot "$out/sim-$name-banner.png" >/dev/null 2>&1
              bash "$tools/tap.sh" "$udid" "${rest#* }"
              sleep 2
              xcrun simctl launch "$udid" "$bundle" >/dev/null 2>&1 || true
              sleep 1 ;;
          esac
        done < "$request"
      fi
      touch "$request.done"
    done
    sleep 0.3
  done
) &
watcher=$!

start=$(date +%s)
launched=$(perl -MTime::HiRes=time -e 'printf "%.0f", time * 1000')
SIMCTL_CHILD_WINFORMS_NT_SMOKE=1 SIMCTL_CHILD_WINFORMS_NT_SMOKE_SYSTEM_SHOTS=1 \
  SIMCTL_CHILD_WINFORMS_NT_SMOKE_OPEN_URL="${SMOKE_OPEN_URL:-}" \
  perl -e 'alarm shift; exec @ARGV' "$limit" \
  xcrun simctl launch --console --terminate-running-process "$udid" "$bundle" --smoke > "$out/console.log" 2>&1
status=$?
echo "launch exited with $status after $(( $(date +%s) - start )) s"
xcrun simctl io "$udid" screenshot "$out/sim-final.png" >/dev/null 2>&1 || true
xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
kill $watcher >/dev/null 2>&1 || true

cp "$smoke"/*.png "$out"/ 2>/dev/null || true
cp "$smoke"/smoke.log "$out"/ 2>/dev/null || true
cp "$smoke"/result.txt "$out"/ 2>/dev/null || true
# Time to the first frame, from the launch command (the app writes the time of its first frame in startup.txt).
if [ -f "$smoke/startup.txt" ]; then
  read -r frame total code < "$smoke/startup.txt"
  echo "STARTUP $bundle: first frame $(( frame - launched )) ms after xcrun simctl launch, $total after the process started ($code)"
fi

echo "::group::console ($bundle)"
tail -n 300 "$out/console.log"
echo "::endgroup::"
echo "::group::smoke.log ($bundle)"
cat "$out/smoke.log" 2>/dev/null
echo "::endgroup::"
echo "::group::system log ($bundle)"
xcrun simctl spawn "$udid" log show --last 10m --style compact --predicate "process CONTAINS \"iOS\" AND (eventMessage CONTAINS \"WinFormsNT\" OR eventMessage CONTAINS \"SMOKE\" OR eventMessage CONTAINS \"Exception\" OR messageType == 16 OR messageType == 17)" 2>/dev/null | tail -n 200
ls -t ~/Library/Logs/DiagnosticReports 2>/dev/null | head -5
echo "::endgroup::"

# The screenshots in the log (decode with base64 -d), downscaled to 600 px.
for png in "$out"/*.png; do
  [ -f "$png" ] || continue
  name=$(basename "$png")
  small=$(mktemp -t shot).png
  sips -Z 600 "$png" --out "$small" >/dev/null 2>&1 || cp "$png" "$small"
  echo "BEGIN-PNG $bundle/$name"
  base64 -i "$small" | fold -w 120
  echo "END-PNG $bundle/$name"
  rm -f "$small"
done

result=$(cat "$out/result.txt" 2>/dev/null)
echo "${result:-SMOKE FAILED: no result (the app did not finish)}"
case "$result" in
  "SMOKE PASSED"*) exit 0 ;;
  *) exit 1 ;;
esac
