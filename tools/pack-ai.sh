#!/usr/bin/env bash
# Builds the IceTeaGroup.WinForms-NT.AI package (src/System.Windows.Forms.AI, Device.AI) into artifacts/packages.
#
#   tools/pack-ai.sh [no-ios] [--version <version>]
#
# The package goes with the WinForms-NT package of the same version (tools/pack.sh), which it depends on. By default
# Android and iOS are built too (the android and ios workloads and, for the Swift bridge, Xcode: macOS); no-ios leaves
# iOS out (Linux). ANDROID_SDK_ROOT, when set, is passed as AndroidSdkDirectory. The default version is that of
# tools/pack.sh: 1.0.0-preview.<date>.<commit>.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"
IOS=true
VERSION=""
while [ $# -gt 0 ]; do
  case "$1" in
    no-ios) IOS=false ;;
    --version) VERSION=$2; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

VERSION=${VERSION:-1.0.0-preview.$(date -u +%Y%m%d).$(git rev-parse --short=7 HEAD)}
CONFIG=Release
PROJECT=src/System.Windows.Forms.AI
PROPS="-p:NtAIiOS=$IOS ${ANDROID_SDK_ROOT:+-p:AndroidSdkDirectory=$ANDROID_SDK_ROOT}"

dotnet build "$PROJECT" -c $CONFIG -nologo -v q $PROPS

NUSPEC=System.Windows.Forms.AI.nuspec
if ! $IOS; then
  # A copy of the nuspec without the dependency group and files of iOS.
  NUSPEC=System.Windows.Forms.AI.partial.nuspec
  python3 - "$PROJECT/System.Windows.Forms.AI.nuspec" "$PROJECT/$NUSPEC" <<'PY'
import re, sys
text = open(sys.argv[1], encoding="utf-8").read()
text = re.sub(r'\s*<group targetFramework="net10\.0-ios[0-9.]*">.*?</group>', '', text, flags=re.S)
text = re.sub(r'\s*<!--[^>]*-->(?=\s*<file [^>]*net10\.0-ios)', '', text)
text = re.sub(r'\s*<file [^>]*net10\.0-ios[0-9.]*[/"][^>]*/>', '', text)
open(sys.argv[2], "w", encoding="utf-8").write(text)
PY
fi

dotnet pack "$PROJECT" -c $CONFIG -nologo -v q --no-build $PROPS -p:PackageVersion="$VERSION" -p:NtAINuspec="$NUSPEC"
rm -f "$PROJECT/System.Windows.Forms.AI.partial.nuspec"
echo "artifacts/packages/IceTeaGroup.WinForms-NT.AI.$VERSION.nupkg"
