#!/usr/bin/env bash
# Regenerates tests/System.Windows.Forms.UpstreamTests/Upstream from a dotnet/winforms checkout.
#
#   tools/upstream-tests/sync.sh                 regenerate (applies exclusions.txt)
#   tools/upstream-tests/sync.sh --auto-exclude  regenerate, build, add the members that do not compile to
#                                                exclusions.txt, repeat until the project builds
#
# UPSTREAM is a dotnet/winforms checkout at the commit of upstream-commit.txt. Default: artifacts/upstream-winforms,
# fetched (sparse, depth 1: only the test sources) when missing.
set -euo pipefail
export PATH=/root/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PROJECT="$ROOT/tests/System.Windows.Forms.UpstreamTests"
TOOL="$ROOT/tools/upstream-tests/UpstreamSync"
LOGDIR="$ROOT/artifacts/upstream-tests"
COMMIT=$(cat "$PROJECT/upstream-commit.txt")
UPSTREAM=${UPSTREAM:-$ROOT/artifacts/upstream-winforms}
mkdir -p "$LOGDIR"

if [[ ! -d "$UPSTREAM/src/test" ]]; then
  echo "fetching dotnet/winforms $COMMIT (test sources) into $UPSTREAM"
  rm -rf "$UPSTREAM"
  git init -q "$UPSTREAM"
  git -C "$UPSTREAM" remote add origin https://github.com/dotnet/winforms.git
  # MSYS_NO_PATHCONV: Git Bash on Windows would rewrite the /src/... patterns into Windows paths. It also stops the
  # conversion of /d/... paths, so the command runs in the checkout instead of taking it with -C.
  (cd "$UPSTREAM" && MSYS_NO_PATHCONV=1 git sparse-checkout set --no-cone /src/test/ /src/Common/tests/ /src/System.Windows.Forms.Primitives/tests/)
  git -C "$UPSTREAM" fetch -q --depth 1 --filter=blob:none origin "$COMMIT"
  git -C "$UPSTREAM" checkout -q FETCH_HEAD
fi

dotnet build "$TOOL" -v q -clp:NoSummary --disable-build-servers -o "$LOGDIR/tool" > /dev/null
sync_tool() { dotnet "$LOGDIR/tool/UpstreamSync.dll" "$@"; }

generate() {
  sync_tool generate "$PROJECT" "$UPSTREAM"
  # Test data files (images...) read by the tests from the output directory.
  cp -r "$UPSTREAM/src/test/unit/System.Windows.Forms/bitmaps" "$PROJECT/Upstream/bitmaps"
}

generate

if [[ "${1:-}" == "--auto-exclude" ]]; then
  for i in $(seq 1 ${MAX_ROUNDS:-30}); do
    echo "build round $i"
    if dotnet build "$PROJECT" -v q -clp:NoSummary --disable-build-servers -p:UseSharedCompilation=false > "$LOGDIR/build.log" 2>&1; then
      echo "build succeeded"
      exit 0
    fi
    grep -E ": error " "$LOGDIR/build.log" | sort -u > "$LOGDIR/errors.log" || true
    echo "$(wc -l < "$LOGDIR/errors.log") errors"
    sync_tool exclude-errors "$PROJECT" "$LOGDIR/errors.log"
    generate
  done
  echo "still failing after ${MAX_ROUNDS:-30} rounds" >&2
  exit 1
fi
