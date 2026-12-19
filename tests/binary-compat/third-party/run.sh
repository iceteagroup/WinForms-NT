#!/usr/bin/env bash
# Runs the third-party applications built by fetch-and-build.sh through winforms-nt on the headless platform:
# a static check of every reference into the Windows Desktop assemblies (compat-tool appcheck), then the application
# itself with the first-chance log of missing members and a screenshot (or the script
# tests/binary-compat/third-party/scripts/<Name>.script when there is one).
#
#   tests/binary-compat/third-party/run.sh [workdir] [name...]
#
# Results: <workdir>/results/<Name>.png, <Name>.log (the run), <Name>.missing.txt, <Name>.appcheck.txt
set -uo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
work="${1:-$root/artifacts/binary-compat/third-party}"
shift || true
results="$work/results"
mkdir -p "$results"

dotnet build "$root/tools/winforms-nt" -c Release -v q -clp:NoSummary > "$results/launcher.build.log" 2>&1 || { cat "$results/launcher.build.log"; exit 1; }
launcher="$root/tools/winforms-nt/bin/Release/winforms-nt.dll"
tool="$root/tools/binary-compat/CompatTool/bin/Release/net10.0/compat-tool.dll"
compat="$root/tools/winforms-nt/bin/Release/compat"

names=("$@")
if [ ${#names[@]} -eq 0 ]; then
  for directory in "$work"/out/*/; do
    names+=("$(basename "$directory")")
  done
fi

for name in "${names[@]}"; do
  app="$work/out/$name"
  if ! ls "$app"/*.runtimeconfig.json > /dev/null 2>&1; then
    echo "$name: not built"
    continue
  fi

  dotnet "$tool" appcheck --impl "$compat" "$app" > "$results/$name.appcheck.txt" 2>&1
  static="$(grep -c -E '^  (type|member) ' "$results/$name.appcheck.txt")"

  arguments=(--platform headless "--log-missing=$results/$name.missing.txt" --timeout 90 --out "$results")
  if [ -f "$here/scripts/$name.script" ]; then
    arguments+=(--script "$here/scripts/$name.script")
  else
    arguments+=(--shot "$results/$name.png")
  fi

  dotnet "$launcher" run "${arguments[@]}" "$app" > "$results/$name.log" 2>&1
  code=$?
  summary="$(grep -E '^# ' "$results/$name.missing.txt" 2>/dev/null | sed 's/^# //')"
  echo "$name: exit code $code; static check: $static missing references; run: ${summary:-no summary}"
  grep -E "script: .*FAILED|Unhandled exception" "$results/$name.log" | head -5 | sed 's/^/    /'
done
