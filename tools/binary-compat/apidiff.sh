#!/usr/bin/env bash
# Regenerates docs/binary-compat/api-diff-<tfm>.md: the public API of Microsoft's Windows Desktop reference assemblies
# (Windows Forms part) that the compat directory of winforms-nt (WinForms-NT + SDM + facades) does not provide.
#
#   tools/binary-compat/apidiff.sh [tfm...]        (default: net8.0 net9.0 net10.0)
set -euo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
root="$(cd "$(dirname "$0")/../.." && pwd)"
refs="$root/artifacts/refpacks"

"$root/tools/binary-compat/fetch-refpacks.sh" "$refs"
dotnet build "$root/tools/binary-compat/Compat" -c Release -v q -clp:NoSummary > /dev/null
tool="$root/tools/binary-compat/CompatTool/bin/Release/net10.0/compat-tool.dll"
compat="$root/tools/binary-compat/Compat/bin/Release"

declare -A packs=([net6.0]=6.0.36 [net8.0]=8.0.34 [net9.0]=9.0.23 [net10.0]=10.0.15)
mkdir -p "$root/docs/binary-compat"
for tfm in "${@:-net8.0 net9.0 net10.0}"; do
  for t in $tfm; do
    dotnet "$tool" apidiff --ref "$refs/$t" --tfm "$t" --pack "Microsoft.WindowsDesktop.App.Ref ${packs[$t]}" \
      --impl "$compat" --out "$root/docs/binary-compat/api-diff-$t.md"
  done
done
cp "$compat/facades.txt" "$root/docs/binary-compat/facades.txt"
