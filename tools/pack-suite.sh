#!/usr/bin/env bash
# Builds the IceTeaGroup.WinForms-NT.Suite package (src/System.Windows.Forms.Suite) into artifacts/packages.
#
#   tools/pack-suite.sh [--version <version>]
#
# The package goes with the WinForms-NT package of exactly the same version (tools/pack.sh). The default version is
# that of tools/pack.sh: 1.0.0-preview.<date>.<commit>.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"
VERSION=""
while [ $# -gt 0 ]; do
  case "$1" in
    --version) VERSION=$2; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

VERSION=${VERSION:-1.0.0-preview.$(date -u +%Y%m%d).$(git rev-parse --short=7 HEAD)}
PROJECT=src/System.Windows.Forms.Suite
dotnet build "$PROJECT" -c Release -nologo -v q
dotnet pack "$PROJECT" -c Release -nologo -v q --no-build -p:PackageVersion="$VERSION"
echo "artifacts/packages/IceTeaGroup.WinForms-NT.Suite.$VERSION.nupkg"
