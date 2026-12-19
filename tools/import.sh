#!/usr/bin/env bash
# Copies files (paths relative to dotnet/winforms src/System.Windows.Forms/) into the NT project, keeping their layout,
# and normalizes them: COM DispId attributes removed, Win32 constants replaced by values, UIA/metafile printing
# overrides removed. Existing files are never overwritten.
# Usage: tools/import.sh System/Windows/Forms/Foo.cs ...   (UPSTREAM defaults to ../winforms)
set -e
TOOLS=$(cd "$(dirname "$0")" && pwd)
UP=${UPSTREAM:-$TOOLS/../../winforms}/src/System.Windows.Forms
DST=$TOOLS/../src/System.Windows.Forms
for f in "$@"; do
  rel=${f#System/Windows/Forms/}; rel=${rel#System/}
  mkdir -p "$DST/$(dirname "$rel")"
  if [ ! -e "$DST/$rel" ]; then
    cp "$UP/$f" "$DST/$rel"
    sed -i -E '/^\s*\[DispId\([^]]*\)\]\s*$/d; s/\[DispId\([^]]*\)\]//' "$DST/$rel"
    python3 "$TOOLS/win32consts.py" "$DST/$rel"
    python3 "$TOOLS/csmembers.py" remove "$DST/$rel" SupportsUiaProviders PrintToMetaFileRecursive ReleaseUiaProvider 2>/dev/null || true
  fi
done
