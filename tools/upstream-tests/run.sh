#!/usr/bin/env bash
# Builds and runs the upstream tests (tests/System.Windows.Forms.UpstreamTests) with the xUnit v3 runner.
#   tools/upstream-tests/run.sh [-c Release] [xunit runner options, e.g. -class "System.Windows.Forms.Tests.ButtonTests"]
# Results: artifacts/upstream-tests/results.trx (summarize with tools/upstream-tests/triage.py) and run.log.
set -euo pipefail
export PATH=/root/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
CONFIG=Debug
if [[ "${1:-}" == "-c" ]]; then CONFIG=$2; shift 2; fi
OUT="$ROOT/artifacts/upstream-tests"
mkdir -p "$OUT"
PROJECT="$ROOT/tests/System.Windows.Forms.UpstreamTests"
if [[ -z "${NO_BUILD:-}" ]]; then
  dotnet build "$PROJECT" -c "$CONFIG" -v q -clp:NoSummary --disable-build-servers
fi
cd "$PROJECT/bin/$CONFIG/net10.0"
# The verbose log shows the test that hangs, if any (last [STARTING] without [FINISHED]).
timeout "${TIMEOUT:-1800}" dotnet System.Windows.Forms.UpstreamTests.dll -noLogo -noColor -reporter verbose \
  -trx "$OUT/results.trx" "$@" > "$OUT/run.log" 2>&1 || status=$?
grep -E "^\s*=== TEST EXECUTION SUMMARY|Total:" -A3 "$OUT/run.log" | tail -4 || true
exit ${status:-0}
