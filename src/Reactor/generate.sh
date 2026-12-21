#!/usr/bin/env bash
# Regenerates WinFormsNt.Reactor/Generated (the property and event keys, the fluent methods and the factories,
# docs/REACTOR.md) from the public API of the IceTeaGroup.WinForms-NT package the adapter builds against. Needs a
# checkout of iceteagroup/NT-Reactor (the generator, tools/reactor-gen): next to this repository, or NT_REACTOR=<folder>.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
reactor="${NT_REACTOR:-$here/../../../NT-Reactor}"
dotnet restore "$here/WinFormsNt.Reactor" >/dev/null
packages="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
assets="$here/WinFormsNt.Reactor/obj/project.assets.json"
# The package and System.Drawing.Managed (its dependency), at the versions restore chose.
lib() { python3 -c "import json,sys; a=json.load(open('$assets')); print(next(k for k in a['libraries'] if k.lower().startswith(sys.argv[1]+'/')).lower())" "$1"; }
dotnet run --project "$reactor/tools/reactor-gen" -- --stack winforms \
  --lib "$packages/$(lib iceteagroup.winforms-nt)/lib/net10.0" \
  --lib "$packages/$(lib iceteagroup.systemdrawing-nt)/lib/net10.0" \
  --out "$here/WinFormsNt.Reactor/Generated"
