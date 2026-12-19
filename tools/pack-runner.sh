#!/usr/bin/env bash
# Builds winforms-nt, the runner of compiled Windows Forms applications (docs/RUNNER.md), for distribution:
#
#   tools/pack-runner.sh [--version <version>] [--output <dir>] [--zip]
#
#   (always)         the .NET tool package artifacts/packages/IceTeaGroup.WinForms-NT.Runner.<version>.nupkg
#                    (dotnet tool install -g IceTeaGroup.WinForms-NT.Runner: the command is winforms-nt)
#   --output <dir>   also a plain folder: winforms-nt.dll, the compat directory and the scripts winforms-nt (sh)
#                    and winforms-nt.cmd that start it with the installed dotnet; for users without dotnet tool
#   --zip            also artifacts/packages/winforms-nt-<version>.zip with that folder
#
# Works from a clean checkout: the reference assemblies of Microsoft's Windows Desktop framework, from which the
# type-forwarding facades are generated, are downloaded first (tools/binary-compat/fetch-refpacks.sh, network
# access to nuget.org). They are not part of what is packed. The default version is that of tools/pack.sh:
# 1.0.0-preview.<date>.<commit>.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/.." && pwd)
cd "$ROOT"
VERSION=""
OUTPUT=""
ZIP=false
while [ $# -gt 0 ]; do
  case "$1" in
    --version) VERSION=$2; shift ;;
    --output) OUTPUT=$2; shift ;;
    --zip) ZIP=true ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done

VERSION=${VERSION:-1.0.0-preview.$(date -u +%Y%m%d).$(git rev-parse --short=7 HEAD)}
PROJECT=tools/winforms-nt
PACKAGES="$ROOT/artifacts/packages"

tools/binary-compat/fetch-refpacks.sh "$ROOT/artifacts/refpacks"

# The tool package: the launcher and its compat directory under tools/net10.0/any.
dotnet pack "$PROJECT" -c Release -nologo -v q -clp:NoSummary -p:RunnerVersion="$VERSION" -o "$PACKAGES"
echo "artifacts/packages/IceTeaGroup.WinForms-NT.Runner.$VERSION.nupkg"

if $ZIP && [ -z "$OUTPUT" ]; then
  OUTPUT="$ROOT/artifacts/winforms-nt-$VERSION"
  REMOVE_OUTPUT=true
fi

if [ -n "$OUTPUT" ]; then
  mkdir -p "$OUTPUT"
  OUTPUT=$(cd "$OUTPUT" && pwd)
  # No apphost: it would be the executable of this machine's system only. The two scripts start the launcher with
  # the dotnet of the user's machine, whatever the system.
  dotnet publish "$PROJECT" -c Release -nologo -v q -clp:NoSummary --no-build -p:RunnerVersion="$VERSION" -p:UseAppHost=false -o "$OUTPUT"
  rm -f "$OUTPUT"/winforms-nt.pdb
  cat > "$OUTPUT/winforms-nt" <<'SH'
#!/bin/sh
# winforms-nt: runs a compiled Windows Forms application on WinForms-NT (winforms-nt run App.exe), and the MCP server (winforms-nt mcp; README.md).
exec dotnet "$(dirname "$0")/winforms-nt.dll" "$@"
SH
  chmod +x "$OUTPUT/winforms-nt"
  printf '@echo off\r\ndotnet "%%~dp0winforms-nt.dll" %%*\r\n' > "$OUTPUT/winforms-nt.cmd"
  echo "$OUTPUT"

  if $ZIP; then
    archive="$PACKAGES/winforms-nt-$VERSION.zip"
    rm -f "$archive"
    name="winforms-nt-$VERSION"
    staging=$(mktemp -d)
    cp -R "$OUTPUT" "$staging/$name"
    (cd "$staging" && zip -q -r "$archive" "$name")
    rm -rf "$staging/$name"
    rmdir "$staging"
    echo "artifacts/packages/winforms-nt-$VERSION.zip"
    if [ "${REMOVE_OUTPUT:-false}" = true ]; then
      rm -rf "$ROOT/artifacts/winforms-nt-$VERSION"
    fi
  fi
fi
