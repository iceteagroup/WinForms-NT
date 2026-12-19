#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Packs WinForms-NT and builds and runs the projects of tests/Packaging against the package, from the local feed
# artifacts/packages (NuGet.config), as a user's projects would (docs/PACKAGING.md):
#
#   WinFormsApp          `dotnet new winforms` with Sdk="IceTeaGroup.WinForms-NT/<version>" and net10.0: build, run headless,
#                        ApplicationHighDpiMode / ApplicationDefaultFont
#   BrowserApp           the same sources with the RuntimeIdentifier browser-wasm (version from global.json): publish,
#                        Chromium with JSPI (the form, a click) and without (the "use RunAsync" message)
#   BrowserAppAsync      the form with an asynchronous Main: Chromium with and without JSPI
#   AndroidApp           the same sources for net10.0 and net10.0-android: build for Android (not deployed)
#   PackageReferenceApp  the recommended form: Microsoft.NET.Sdk, ImplicitUsings and <PackageReference Include="IceTeaGroup.WinForms-NT" Version="*-*" />
#
#   tests/Packaging/run.sh [--no-pack] [--skip browser,android] [--version 1.0.0-preview.2]
#
# Needs: the android workload (ANDROID_SDK_ROOT, default /opt/android-sdk) and the wasm-tools workload; Node with
# Playwright and its Chromium (NODE_PATH is set to the global modules), Python 3. The package is packed without iOS
# (tools/pack.sh no-ios). The version must be the one in global.json and WinFormsApp.csproj. The packed version is
# removed from the NuGet global packages folder first, so that the projects restore the package just packed.
# Screenshots and logs: artifacts/packaging-tests. Build outputs of the projects are deleted at the end.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
HERE="$ROOT/tests/Packaging"
VERSION=1.0.0-preview.2
PACK=1
SKIP=","
while [ $# -gt 0 ]; do
  case "$1" in
    --no-pack) PACK=0 ;;
    --skip) SKIP=",$2,"; shift ;;
    --version) VERSION=$2; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export ANDROID_SDK_ROOT=${ANDROID_SDK_ROOT:-/opt/android-sdk}
export NODE_PATH=${NODE_PATH:-$(npm root -g 2>/dev/null || true)}
OUT="$ROOT/artifacts/packaging-tests"
mkdir -p "$OUT"
skip() { [[ $SKIP == *",$1,"* ]]; }

if [ "$PACK" = 1 ]; then
  "$ROOT/tools/pack.sh" no-ios --version "$VERSION" > "$OUT/pack.log" 2>&1 || { tail -20 "$OUT/pack.log"; exit 1; }
fi
PACKAGES=$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')
rm -rf "$PACKAGES/iceteagroup.winforms-nt/$VERSION"

failed=0
check() { # name command...
  local name=$1
  shift
  if "$@" > "$OUT/$name.log" 2>&1; then
    echo "ok     $name"
  else
    echo "FAILED $name (see $OUT/$name.log)"
    failed=1
  fi
}

# A build without warnings (the project files are a user's: any warning is the SDK's).
build() { # project args...
  local project=$1
  shift
  dotnet build "$HERE/$project" -c Release -nologo "$@" | tee /dev/stderr | grep -E "^\s+0 Warning\(s\)" > /dev/null
}

# Runs the desktop application headless; the form prints WFNT-SHOWN and closes. $1: the dll, $2: text expected.
run_headless() {
  local output
  output=$(WINFORMS_NT_PLATFORM=headless WINFORMS_NT_TEST_EXIT=1 timeout 120 dotnet "$1")
  echo "$output"
  [[ $output == *"$2"* ]]
}

check winformsapp-build build WinFormsApp
check winformsapp-run run_headless "$HERE/WinFormsApp/bin/Release/net10.0/WinFormsApp.dll" "WFNT-SHOWN HighDpiMode=SystemAware Font=Selawik, 9pt, Regular"
check winformsapp-properties-build build WinFormsApp -p:ApplicationHighDpiMode=PerMonitorV2 "-p:ApplicationDefaultFont=DejaVu Serif%2C 11pt%2C style=Italic"
check winformsapp-properties-run run_headless "$HERE/WinFormsApp/bin/Release/net10.0/WinFormsApp.dll" "WFNT-SHOWN HighDpiMode=PerMonitorV2 Font=DejaVu Serif, 11pt, Italic"
check packagereference-build build PackageReferenceApp
check packagereference-run run_headless "$HERE/PackageReferenceApp/bin/Release/net10.0/PackageReferenceApp.dll" "WFNT-SHOWN PackageReference"

if ! skip android; then
  check android-build build AndroidApp -f net10.0-android -p:AndroidSdkDirectory="$ANDROID_SDK_ROOT"
  check android-desktop-build build AndroidApp -f net10.0
fi

if ! skip browser; then
  servers=()
  trap 'for p in "${servers[@]}"; do kill "$p" 2>/dev/null || true; done' EXIT
  browser() { # name port url-suffix wait-marker run.js args...
    local name=$1 port=$2 suffix=$3 marker=$4
    shift 4
    check "$name" node "$ROOT/tools/browser/run.js" "http://127.0.0.1:$port/$suffix" --wait "$marker" --shot "$OUT/$name.png" --timeout 180 "$@"
  }
  publish() { dotnet publish "$HERE/$1" -c Release -nologo | tee /dev/stderr | grep -E "^\s*$1 -> " > /dev/null; }
  check browserapp-publish publish BrowserApp
  python3 "$ROOT/tools/browser/serve.py" "$HERE/BrowserApp/bin/Release/net10.0/publish/wwwroot" 8191 > /dev/null 2>&1 & servers+=($!)
  check browserappasync-publish publish BrowserAppAsync
  python3 "$ROOT/tools/browser/serve.py" "$HERE/BrowserAppAsync/bin/Release/net10.0/publish/wwwroot" 8192 > /dev/null 2>&1 & servers+=($!)
  sleep 1
  browser browserapp-jspi 8191 "" WFNT-SHOWN --scenario "$HERE/click.js"
  browser browserapp-nojspi 8191 "" "Application.RunAsync" --no-jspi
  browser browserappasync-jspi 8192 "" WFNT-SHOWN --scenario "$HERE/click.js"
  browser browserappasync-nojspi 8192 "" WFNT-SHOWN --scenario "$HERE/click.js" --no-jspi
fi

# The build outputs (several hundred MB with the browser and Android builds).
for project in WinFormsApp BrowserApp BrowserAppAsync AndroidApp PackageReferenceApp; do
  rm -rf "$HERE/$project/bin" "$HERE/$project/obj"
done

[ "$failed" = 0 ] && echo "all ok" || { echo "some checks failed"; exit 1; }
