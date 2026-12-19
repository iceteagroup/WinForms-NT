#!/usr/bin/env bash
# Downloads the reference assemblies of Microsoft's Windows Desktop framework (the NuGet packages
# Microsoft.WindowsDesktop.App.Ref: metadata only, no code) into a directory, one folder per target framework:
#   <dir>/net6.0/*.dll  <dir>/net8.0/*.dll  <dir>/net9.0/*.dll  <dir>/net10.0/*.dll
# They are the input of tools/binary-compat/FacadeGen (the type lists of the facades) and of
# tools/binary-compat/ApiDiff (the API a compiled application may use). Nothing of them is committed or shipped.
#
#   tools/binary-compat/fetch-refpacks.sh [dir]          (default: artifacts/refpacks)
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
dir="${1:-$root/artifacts/refpacks}"
mkdir -p "$dir"

# target framework -> package version (the latest servicing release of each)
packs=("net6.0:6.0.36" "net8.0:8.0.34" "net9.0:9.0.23" "net10.0:10.0.15")

for entry in "${packs[@]}"; do
  tfm="${entry%%:*}"
  version="${entry##*:}"
  if [ -f "$dir/$tfm/System.Windows.Forms.dll" ]; then
    continue
  fi

  tmp="$(mktemp -d)"
  url="https://api.nuget.org/v3-flatcontainer/microsoft.windowsdesktop.app.ref/$version/microsoft.windowsdesktop.app.ref.$version.nupkg"
  for attempt in 1 2 3 4; do
    if curl -fsSL -o "$tmp/pack.nupkg" "$url"; then
      break
    fi
    sleep $((attempt * 2))
  done

  mkdir -p "$dir/$tfm"
  # Only the reference assemblies: no scripts, no analyzers.
  unzip -q -o -j "$tmp/pack.nupkg" "ref/$tfm/*.dll" -d "$dir/$tfm"
  rm -rf "$tmp"
  echo "$tfm: Microsoft.WindowsDesktop.App.Ref $version -> $dir/$tfm"
done
