#!/usr/bin/env bash
# Builds the WinForms-NT NuGet package (packaging/WinForms-NT.nuspec) into artifacts/packages.
#
#   tools/pack.sh [desktop-only | no-ios] [--version <version>]
#
# By default the Android and iOS assemblies are built too (the android and ios workloads are needed: macOS has both);
# desktop-only packs net10.0 alone, no-ios leaves iOS out (Linux has no ios workload). ANDROID_SDK_ROOT, when set, is
# passed as AndroidSdkDirectory. The default version is 1.0.0-preview.<date>.<commit>.
# The package is also the project SDK (packaging/sdk, docs/PACKAGING.md "Project SDK"); tests/Packaging/run.sh packs it
# and checks it.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"
PLATFORMS="android ios"
VERSION=""
while [ $# -gt 0 ]; do
  case "$1" in
    desktop-only) PLATFORMS="" ;;
    no-ios) PLATFORMS="android" ;;
    --version) VERSION=$2; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

VERSION=${VERSION:-1.0.0-preview.$(date -u +%Y%m%d).$(git rev-parse --short=7 HEAD)}
CONFIG=Release
BUILD="dotnet build -c $CONFIG -nologo -v q"

for project in System.Windows.Forms System.Windows.Forms.Mcp System.Windows.Forms.Design System.Windows.Forms.Analyzers System.Windows.Forms.Win32 System.Windows.Forms.Mac System.Windows.Forms.Sdl System.Windows.Forms.X11 System.Windows.Forms.Wayland System.Windows.Forms.Remote \
               System.Windows.Forms.WebView.Windows System.Windows.Forms.WebView.Mac System.Windows.Forms.WebView.Linux \
               System.Windows.Forms.Browser; do
  $BUILD "src/$project"
done
OMIT=""
if [ -d src/System.Windows.Forms.WebView2 ]; then
  $BUILD src/System.Windows.Forms.WebView2
else
  OMIT=webview2
fi

NUSPEC=WinForms-NT.nuspec
for platform in android ios; do
  case " $PLATFORMS " in
    *" $platform "*)
      if [ "$platform" = android ]; then
        $BUILD src/System.Windows.Forms.Android ${ANDROID_SDK_ROOT:+-p:AndroidSdkDirectory=$ANDROID_SDK_ROOT}
      else
        $BUILD src/System.Windows.Forms.iOS
      fi
      ;;
    *) OMIT="$OMIT $platform" ;;
  esac
done

if [ -n "$OMIT" ]; then
  # A copy of the nuspec without the dependency groups and files of the platforms (and assemblies) left out.
  NUSPEC=WinForms-NT.partial.nuspec
  python3 - "$ROOT/packaging/WinForms-NT.nuspec" "$ROOT/packaging/$NUSPEC" $OMIT <<'PY'
import re, sys
text = open(sys.argv[1], encoding="utf-8").read()
for platform in sys.argv[3:]:
    if platform == "webview2":
        text = re.sub(r'\s*<file src="\.\./src/System\.Windows\.Forms\.WebView2/[^>]*/>', '', text)
        continue
    text = re.sub(r'\s*<group targetFramework="net10\.0-' + platform + r'[0-9.]*">.*?</group>', '', text, flags=re.S)
    text = re.sub(r'\s*<file [^>]*net10\.0-' + platform + r'[0-9.]*[/"][^>]*/>', '', text)
open(sys.argv[2], "w", encoding="utf-8").write(text)
PY
fi

dotnet pack packaging/WinForms-NT.Package.csproj -c $CONFIG -nologo -v q \
  -p:PackageVersion="$VERSION" -p:WinFormsNTNuspec="$NUSPEC"
rm -f "packaging/WinForms-NT.partial.nuspec"
echo "artifacts/packages/IceTeaGroup.WinForms-NT.$VERSION.nupkg"
