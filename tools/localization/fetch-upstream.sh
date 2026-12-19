#!/usr/bin/env bash
# Fetches the resources and xlf translation files of dotnet/winforms (MIT) at the commit of the upstream tests
# (tests/System.Windows.Forms.UpstreamTests/upstream-commit.txt) into artifacts/upstream-winforms-xlf, with a sparse
# shallow clone, for tools/localization/import-translations.py (artifacts/upstream-winforms is the checkout of the
# upstream tests, tools/upstream-tests/sync.sh).
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
commit="$(tr -d '[:space:]' < "$root/tests/System.Windows.Forms.UpstreamTests/upstream-commit.txt")"
target="$root/artifacts/upstream-winforms-xlf"
if [ ! -d "$target/.git" ]; then
  git clone --filter=blob:none --no-checkout --depth 1 https://github.com/dotnet/winforms "$target"
fi
git -C "$target" sparse-checkout set \
  src/System.Windows.Forms/Resources \
  src/System.Windows.Forms.Primitives/src/Resources \
  src/System.Private.Windows.Core/src/Resources \
  src/System.Windows.Forms.Design/src/Resources
git -C "$target" fetch --depth 1 origin "$commit"
git -C "$target" checkout -q "$commit"
echo "dotnet/winforms $commit in $target"
