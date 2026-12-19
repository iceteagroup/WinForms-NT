#!/usr/bin/env bash
# Adds the methods classified by classify.py (DIR/NN-category.txt + .reason) to exclusions.txt, except "unclassified".
#   tools/upstream-tests/apply-classes.sh artifacts/upstream-tests/classes
set -euo pipefail
export PATH=/root/.dotnet:$PATH DOTNET_NOLOGO=1
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
for f in "$1"/*.txt; do
  category=$(basename "$f" .txt | sed -E 's/^[0-9]+-//')
  [[ "$category" == "unclassified" ]] && continue
  dotnet "$ROOT/artifacts/upstream-tests/tool/UpstreamSync.dll" exclude-tests "$ROOT/tests/System.Windows.Forms.UpstreamTests" "$f" "$category" "$(cat "$f.reason")"
done
