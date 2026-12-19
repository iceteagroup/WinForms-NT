#!/usr/bin/env bash
# Regenerates src/System.Windows.Forms/Markup/Generated (the generated fluent markup methods, docs/MARKUP.md) from
# the public API of System.Windows.Forms. The generated files are deleted first: the generator builds
# System.Windows.Forms, which must not depend on the previous output.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
rm -f "$root"/src/System.Windows.Forms/Markup/Generated/*.g.cs
dotnet run --project "$root/tools/markup-gen" -- "$root/src/System.Windows.Forms/Markup/Generated"
