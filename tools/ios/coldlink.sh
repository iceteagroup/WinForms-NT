#!/bin/bash
# The cold start deep link check of the iOS gallery (CI, .github/workflows/ios.yml):
#   tools/ios/coldlink.sh prepare <udid>          the gallery is not running and has no previous result
#   tools/ios/coldlink.sh check <udid> <out-dir>  waits for the result the gallery wrote (samples/Gallery.iOS/ColdLinkSmoke.cs)
# Between the two, another app opens winformsnt://gallery/device?smoke=cold (the Northwind smoke run with
# SMOKE_OPEN_URL). iOS 26 asks for a confirmation ("Northwind wants to open WinForms-NT Gallery") as it does for
# `xcrun simctl openurl`: the check presses Open (tools/ios/tap.sh), then iOS launches the gallery with the link.
set -u
mode=$1
udid=$2
bundle=org.winformsnt.gallery
data=$(xcrun simctl get_app_container "$udid" "$bundle" data 2>/dev/null)
if [ -z "$data" ]; then
  echo "COLDLINK FAILED: the gallery is not installed"
  exit 1
fi

if [ "$mode" = prepare ]; then
  xcrun simctl terminate "$udid" "$bundle" >/dev/null 2>&1 || true
  rm -rf "$data/Documents/coldlink"
  exit 0
fi

out=$3
mkdir -p "$out"
tools=$(cd "$(dirname "$0")" && pwd)
xcrun simctl io "$udid" screenshot "$out/sim-coldlink-confirmation.png" >/dev/null 2>&1 || true
for _ in 1 2 3; do
  bash "$tools/tap.sh" "$udid" "Open" && break
  sleep 2
done
for _ in $(seq 1 40); do
  [ -f "$data/Documents/coldlink/result.txt" ] && break
  sleep 1
done

xcrun simctl io "$udid" screenshot "$out/sim-coldlink.png" >/dev/null 2>&1 || true
cp "$data/Documents/coldlink/"* "$out"/ 2>/dev/null || true
for png in "$out"/*.png; do
  [ -f "$png" ] || continue
  small=$(mktemp -t shot).png
  sips -Z 600 "$png" --out "$small" >/dev/null 2>&1 || cp "$png" "$small"
  echo "BEGIN-PNG coldlink/$(basename "$png")"
  base64 -i "$small" | fold -w 120
  echo "END-PNG coldlink/$(basename "$png")"
  rm -f "$small"
done

result=$(cat "$out/result.txt" 2>/dev/null)
echo "${result:-no result: the gallery was not launched by the link}"
case "$result" in
  *"LaunchUri winformsnt://gallery/device?smoke=cold"*"LinkReceived winformsnt://gallery/device?smoke=cold"*"Device page open"*)
    echo "COLDLINK PASSED"
    exit 0 ;;
esac
echo "COLDLINK FAILED"
exit 1
