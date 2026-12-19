#!/usr/bin/env bash
# Fetches third-party open-source Windows Forms applications and builds them, unmodified, as Windows Forms
# applications (EnableWindowsTargeting: against Microsoft's reference assemblies), for the binary compatibility runs
# of docs/BINARY-COMPAT.md. Nothing of them is committed: sources and binaries go to a work directory.
#
#   tests/binary-compat/third-party/fetch-and-build.sh [workdir] [name...]
#
# workdir: default artifacts/binary-compat/third-party. name: the applications to build (default: all), of Sudoku,
# GameOfLife, WinFormGraphics, DataGridViewSamples, TaskDialogDemo, FormatUtility, OxyPlotExampleBrowser, AntdUIDemo
# (AntdUI restores many packages: leave it out where disk space is short).
# Output: <workdir>/out/<Name>/<Name>.dll for each application.
set -uo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
root="$(cd "$(dirname "$0")/../../.." && pwd)"
work="${1:-$root/artifacts/binary-compat/third-party}"
shift || true
only=("$@")
mkdir -p "$work/src" "$work/out"

# wanted <name>...: true when one of the names was asked for (or none was named).
wanted() {
  [ ${#only[@]} -eq 0 ] && return 0
  local name asked
  for name in "$@"; do
    for asked in "${only[@]}"; do
      [ "$name" = "$asked" ] && return 0
    done
  done
  return 1
}

# The work directory may be inside this repository: its Directory.Build.props must not apply to foreign projects.
printf '<Project>\n</Project>\n' > "$work/Directory.Build.props"
printf '<Project>\n</Project>\n' > "$work/Directory.Build.targets"

# fetch <name> <repository> <commit> <sparse path>...
fetch() {
  local name="$1" url="$2" commit="$3"
  shift 3
  local dir="$work/src/$name"
  if [ -d "$dir/.git" ] && [ "$(git -C "$dir" rev-parse HEAD 2>/dev/null)" = "$commit" ]; then
    return 0
  fi
  rm -rf "$dir"
  git init -q "$dir"
  git -C "$dir" remote add origin "$url"
  (cd "$dir" && git sparse-checkout set --no-cone "$@")
  for attempt in 1 2 3 4; do
    if git -C "$dir" fetch -q --depth 1 --filter=blob:none origin "$commit"; then
      break
    fi
    sleep $((attempt * 2))
  done
  git -C "$dir" checkout -q FETCH_HEAD
}

# build <output name> <project file> [msbuild arguments]
build() {
  local name="$1" project="$2"
  shift 2
  wanted "$name" || return 0
  echo "== $name: $project"
  if dotnet build "$project" -c Release -v q -clp:NoSummary -o "$work/out/$name" \
      -p:EnableWindowsTargeting=true -p:UseAppHost=false -p:SatelliteResourceLanguages=en \
      -p:GenerateDocumentationFile=false -p:TreatWarningsAsErrors=false "$@" > "$work/out/$name.build.log" 2>&1; then
    echo "   built: $work/out/$name"
  else
    echo "   BUILD FAILED (see $work/out/$name.build.log)"
    grep -E ": error " "$work/out/$name.build.log" | sort -u | head -5
  fi
}

# dotnet/samples (code under the MIT license): the Windows Forms samples of the .NET documentation.
samples="$work/src/dotnet-samples"
wanted Sudoku GameOfLife WinFormGraphics DataGridViewSamples TaskDialogDemo FormatUtility && fetch dotnet-samples https://github.com/dotnet/samples.git 3810558800760fc39282cc939bac645735514209 /windowsforms/
# The project names its icon "Sudoku_icon.ico"; the file is "sudoku_icon.ico" (a case-sensitive file system).
build Sudoku "$samples/windowsforms/Sudoku/VB/sudoku/sudoku.vbproj" -p:ApplicationIcon=sudoku_icon.ico
build GameOfLife "$samples/windowsforms/Conway's-Game-of-Life/VB/Conway's-Game-of-Life/Conway's-Game-of-Life.vbproj"
build WinFormGraphics "$samples/windowsforms/graphics/WinFormGraphics/WinFormGraphics.csproj"
build DataGridViewSamples "$samples/windowsforms/datagridview/CSWinFormDataGridView/CSWinFormDataGridView.csproj"
build TaskDialogDemo "$samples/windowsforms/TaskDialogDemo/cs/TaskDialogDemo.csproj"
build FormatUtility "$samples/windowsforms/formatting-utility/cs/FormatUtility.csproj"

# OxyPlot (MIT): the Windows Forms example browser, with its plotting library (drawn with System.Drawing) built from source.
oxyplot="$work/src/oxyplot"
wanted OxyPlotExampleBrowser && fetch oxyplot https://github.com/oxyplot/oxyplot.git dc188b7b72a0a2d605b52fae45a1de1d6166e1f1 \
  /Source/OxyPlot/ /Source/OxyPlot.WindowsForms/ /Source/Examples/ExampleLibrary/ /Source/Examples/WindowsForms/ \
  /Source/Directory.Build.props /Source/Directory.Build.targets /Icons/ /LICENSE
build OxyPlotExampleBrowser "$oxyplot/Source/Examples/WindowsForms/ExampleBrowser/ExampleBrowser.WindowsForms.csproj" -f net8.0-windows

# AntdUI (Apache-2.0): the demo of a third-party control suite (custom-drawn controls, its own window chrome).
# The library also targets net11.0-windows, which this SDK cannot restore: one target framework is built.
antdui="$work/src/antdui"
wanted AntdUIDemo && fetch antdui https://github.com/AntdUI/AntdUI.git 81732455f15345e4d919eb412e1bd7a721bac674 /src/ /example/Demo/ /key.snk /LICENSE '/*.props' '/*.targets'
build AntdUIDemo "$antdui/example/Demo/Demo.csproj" -p:TargetFrameworks=net10.0-windows -p:TargetFramework=net10.0-windows
