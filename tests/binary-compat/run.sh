#!/usr/bin/env bash
# The tests of winforms-nt, the runner of compiled Windows Forms applications (docs/RUNNER.md, docs/BINARY-COMPAT.md):
# builds the sample applications of tests/binary-compat/apps as real Windows Forms applications (EnableWindowsTargeting,
# against Microsoft's reference assemblies; they reference nothing of WinForms-NT), then runs the compiled binaries,
# unmodified, through tools/winforms-nt:
#
#   1. statically: every type and member the binaries reference in the Windows Desktop assemblies must exist in the
#      compat directory (winforms-nt run --check);
#   2. on the headless platform, with the script tests/binary-compat/scripts/<App>.script (real input through the
#      platform window, expectations on the forms, screenshots) and the first-chance log of binding failures: the
#      script must pass, no member or type may be missing, and the exit code must be the application's own;
#   3. the command line: --help, --version, the error messages and exit codes (file not found, not a .NET assembly,
#      a .NET Framework application, a library, a single-file bundle, no display, unknown options), --check and
#      --log-missing on WinApiProbe (P/Invokes into Windows libraries, a missing member, a design-time type, COM),
#      an unhandled exception, a failed script step, a timeout, the application's satellite assembly, the old form
#      without a command; an application built on WinForms-NT (tests/binary-compat/winforms-nt-apps/NTHello), run as
#      its own process: --shot and --do passed on to it, its exit codes 3 and 5, --theme, --check;
#   4. with --x11: CustomerDesk on the X11 backend under Xvfb, driven from outside with xdotool;
#   5. with --tool: the .NET tool package (tools/pack-runner.sh) installed into a temporary tool path, CustomerDesk run
#      with the installed command from another directory (headless, and on X11 with --x11), then uninstalled.
#
#   6. with --published: CustomerDesk published as a self-contained folder (runs, on the launcher's runtime) and as a
#      single file (refused with a message). Not by default: publishing downloads the Windows runtime packs of
#      .NET 8 (about 300 MB in the NuGet cache).
#
#   tests/binary-compat/run.sh [--x11] [--tool] [--published] [--update-docs] [App...]
#
# Screenshots and logs: artifacts/binary-compat/results. --update-docs copies the screenshots to
# docs/images/binary-compat. Exit code: 0 when everything passed.
set -uo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$root/artifacts/binary-compat"
results="$out/results"
x11=false
tool_package=false
published=false
update_docs=false
apps=()
for argument in "$@"; do
  case "$argument" in
    --x11) x11=true ;;
    --tool) tool_package=true ;;
    --published) published=true ;;
    --update-docs) update_docs=true ;;
    *) apps+=("$argument") ;;
  esac
done
cli=false
if [ ${#apps[@]} -eq 0 ]; then
  apps=(CustomerDesk VbNotes MdiPad PaintLab)
  cli=true
fi

mkdir -p "$results"
failures=0
fail() {
  echo "FAILED: $*"
  failures=$((failures + 1))
}

echo "== reference assemblies, compat directory, launcher"
"$root/tools/binary-compat/fetch-refpacks.sh" "$root/artifacts/refpacks" || exit 1
if ! dotnet build "$root/tools/winforms-nt" -c Release -v q -clp:NoSummary > "$results/launcher.build.log" 2>&1; then
  grep -E ": error " "$results/launcher.build.log" | sort -u | head -20
  exit 1
fi
launcher="$root/tools/winforms-nt/bin/Release/winforms-nt.dll"
compat="$root/tools/winforms-nt/bin/Release/compat"

# name -> project, expected exit code, arguments of the application
declare -A project=([CustomerDesk]=CustomerDesk/CustomerDesk.csproj [VbNotes]=VbNotes/VbNotes.vbproj [MdiPad]=MdiPad/MdiPad.csproj [PaintLab]=PaintLab/PaintLab.csproj)
declare -A exit_code=([CustomerDesk]=0 [VbNotes]=0 [MdiPad]=1 [PaintLab]=0)
declare -A entry=([CustomerDesk]=CustomerDesk.exe [VbNotes]=VbNotes.dll [MdiPad]=MdiPad.dll [PaintLab]=PaintLab.dll)

for app in "${apps[@]}"; do
  echo "== $app"
  if ! dotnet build "$here/apps/${project[$app]}" -c Release -v q -clp:NoSummary -o "$out/apps/$app" > "$results/$app.build.log" 2>&1; then
    grep -E ": error " "$results/$app.build.log" | sort -u | head -10
    fail "$app does not build"
    continue
  fi

  # 1. The static check.
  if dotnet "$launcher" run --check "$out/apps/$app" > "$results/$app.check.txt" 2>&1; then
    echo "   static: $(grep -E "^  $app\.dll " "$results/$app.check.txt" | sed -E 's/  +/ /g; s/^ //')"
  else
    cat "$results/$app.check.txt"
    fail "$app references types or members that the compat directory does not have"
  fi

  # 2. The run. A fresh profile: the applications' user settings (user.config) start from their defaults.
  profile="$results/profile-$app"
  if [ -d "$profile" ]; then
    find "$profile" -mindepth 1 -delete
  fi
  mkdir -p "$profile"
  arguments=()
  case "$app" in
    MdiPad) arguments=("$out/apps/MdiPad/sample.txt") ;;
    VbNotes) arguments=(/fromtest) ;;
  esac
  XDG_DATA_HOME="$profile" XDG_CONFIG_HOME="$profile" dotnet "$launcher" run --platform headless "--log-missing=$results/$app.missing.txt" --fail-on-missing \
    --timeout 120 --out "$results" --script "$here/scripts/$app.script" "$out/apps/$app/${entry[$app]}" "${arguments[@]}" > "$results/$app.log" 2>&1
  code=$?
  grep -E "winforms-nt: (script|[0-9]+ binding)" "$results/$app.log" | grep -v screenshot | sed 's/^/   /'
  if [ "$code" != "${exit_code[$app]}" ]; then
    grep -v "screenshot:" "$results/$app.log" | tail -15
    fail "$app: exit code $code, expected ${exit_code[$app]}"
  fi
  grep -q -E "script: [0-9]+ steps passed" "$results/$app.log" || fail "$app: the script did not pass"
  grep -q -E "winforms-nt: 0 binding failures" "$results/$app.log" || fail "$app: binding failures (see $results/$app.missing.txt)"
done

# 3. The command line of the launcher.
# check <expected exit code> <text expected in the output, or ""> <description> -- <arguments of winforms-nt run>
check_language=""
# check_command: the command of winforms-nt (run), or empty for the arguments as they are.
check_command=(run)
check() {
  local expected="$1" pattern="$2" what="$3"
  shift 4
  local output code
  # check_language: the language of the run (LANG), or empty for the environment's.
  output="$(env -u DISPLAY -u WAYLAND_DISPLAY -u WINFORMS_NT_PLATFORM ${check_language:+LANG=$check_language LC_ALL=$check_language} dotnet "$launcher" "${check_command[@]}" "$@" 2>&1)"
  code=$?
  echo "$output" > "$results/cli.last.txt"
  if [ "$code" != "$expected" ]; then
    echo "$output" | tail -8
    fail "command line: $what: exit code $code, expected $expected"
  elif [ -n "$pattern" ] && ! grep -q -E -- "$pattern" <<< "$output"; then
    echo "$output" | tail -8
    fail "command line: $what: the output lacks '$pattern'"
  else
    echo "   ok: $what (exit code $code)"
  fi
}

build_app() {
  local name="$1" project="$2"
  shift 2
  if ! dotnet build "$here/apps/$project" -c Release -v q -clp:NoSummary -o "$out/apps/$name" "$@" > "$results/$name.build.log" 2>&1; then
    grep -E ": error " "$results/$name.build.log" | sort -u | head -10
    fail "$name does not build"
    return 1
  fi
}

if $cli; then
  echo "== command line"
  customerdesk="$out/apps/CustomerDesk"
  check 0 "winforms-nt run \\[options\\] <App.dll" "run --help" -- --help
  check 0 "--check" "run -h" -- -h
  dotnet "$launcher" --help 2> /dev/null | grep -q -- "--log-missing" || fail "command line: --help does not write to the standard output"
  check 0 "^winforms-nt [0-9]+\\.[0-9]+" "run --version" -- --version
  check 2 "winforms-nt run \\[options\\] <App.dll" "run without arguments" --
  check_command=()
  check 0 "winforms-nt mcp \\[command\\]" "--help" -- --help
  check 0 "^winforms-nt [0-9]+\\.[0-9]+" "--version" -- --version
  check 2 "winforms-nt run \\[options\\] <App.dll" "no arguments" --
  check 2 "the first argument is a command: run .*winforms-nt run \\[options\\] App.exe" "the old form without a command" -- --shot "$results/cli-shot.png" "$customerdesk"
  check 2 "the first argument is a command: run .*winforms-nt run .*CustomerDesk" "an application without a command" -- "$customerdesk"
  check_command=(run)
  check 2 "unknown option --bogus" "an unknown option" -- --bogus "$customerdesk"
  check 2 "no application was given" "options without an application" -- --verbose
  check 2 "--platform gtk: unknown platform" "an unknown platform" -- --platform gtk "$customerdesk"
  check 2 "--timeout needs a value" "an option without its value" -- --timeout
  check 2 "the file does not exist" "a script that does not exist" -- --script "$results/no-such.script" "$customerdesk"
  check 6 "was not found" "a file that does not exist" -- "$results/NoSuchApp.dll"
  check 6 "is not a .NET assembly" "a file that is not an assembly" -- "$here/run.sh"
  check 6 "has no \\*.runtimeconfig.json" "a folder without an application" -- "$here/scripts"
  check 6 "is a library" "a library" -- "$compat/System.Windows.Forms.dll"
  check 6 "there is no display" "no display and nothing unattended" -- "$customerdesk"
  check 6 "has no System.Windows.Forms.dll" "a compat directory that is none" -- --compat "$here/scripts" "$customerdesk"
  check 0 "screenshot: .*cli-shot.png" "--shot without a display chooses the headless platform" -- --shot "$results/cli-shot.png" "$customerdesk/CustomerDesk.dll"
  check 0 "customerGrid.Rows.Count = 12" "--do, the folder as the application" -- --platform headless --do "print customerGrid Rows.Count" "$customerdesk"
  check 0 "CustomerDesk.dll -> application|-> compat: " "--verbose" -- --verbose --platform headless --do "wait 10" "$customerdesk/CustomerDesk.exe"
  check 3 "FAILED at step 1 \\(expect-title Nope\\)" "a failed script step" -- --platform headless --do "expect-title Nope" "$customerdesk"
  check 5 "timeout after 1 s" "--timeout" -- --platform headless --timeout 1 --do "wait 5000" "$customerdesk"
  check 0 "Result: nothing is missing" "--check of an application without findings" -- --check "$customerdesk/CustomerDesk.exe"

  if build_app WinApiProbe WinApiProbe/WinApiProbe.csproj; then
    probe="$out/apps/WinApiProbe"
    check 4 "Result: 3 references cannot be satisfied" "--check: missing references" -- --check "$probe"
    for expected in "user32.dll \\(3 functions\\)" "SetWindowLongPtrW +WinApiProbe.Native.SetWindowLongPtr" "gdi32.dll \\(1 function\\)" "dwmapi.dll" \
                    "member  System.ComponentModel.Design.CollectionEditor: System.Type CreateCollectionItemType\\(\\)" "type    \\[System.Windows.Forms.Design\\] System.Windows.Forms.Design.ControlDesigner" \
                    "WndProc is overridden in 1 type" "CreateParams is overridden" "1 COM type imported" "PresentationFramework \\(WPF: not provided\\)"; do
      grep -q -E -- "$expected" "$results/cli.last.txt" || fail "command line: --check of WinApiProbe lacks '$expected'"
    done
    cp "$results/cli.last.txt" "$results/WinApiProbe.check.txt"
    check 4 "3 binding failures" "--log-missing --fail-on-missing: the report of a run" -- --platform headless "--log-missing=$results/WinApiProbe.missing.txt" --fail-on-missing \
      --do "expect summaryLabel Text 13 probes, 11 failed" --shot "$results/winapiprobe.png" "$probe"
    for expected in "user32.dll +called by WinApiProbe.Native.GetSystemMetrics" "user32.dll +called by WinApiProbe.Native.SendMessage" "uxtheme.dll" \
                    "missing-method: Method not found: .*CollectionEditor.CreateCollectionItemType" "type-load: .*ControlDesigner" "COM is not supported" "assembly-not-found: .*PresentationFramework" "script: 4 steps passed"; do
      grep -q -E -- "$expected" "$results/cli.last.txt" || fail "command line: the --log-missing report of WinApiProbe lacks '$expected'"
    done
    grep -q "what the application needed and did not get" "$results/WinApiProbe.missing.txt" || fail "command line: the --log-missing file has no report"
    check 0 "" "without --fail-on-missing the application's exit code stays" -- --platform headless --log-missing --do "wait 10" "$probe"
    check 7 "^System.InvalidOperationException: WinApiProbe was asked to fail" "an unhandled exception of the application" -- --platform headless --do "wait 10" "$probe" /throw
    check_language=de_DE.UTF-8
    check 0 "Hallo aus der deutschen Satellitenassembly" "the application's satellite assembly (de)" -- --platform headless --do "print greetingLabel Text" "$probe"
    check_language=en_US.UTF-8
    check 0 "Hello from the neutral resources" "the neutral resources (en)" -- --platform headless --do "print greetingLabel Text" "$probe"
    check_language=""
    # Graphics.FromHwnd (System.Drawing.Managed's handle members): a graphics that measures, at 96 dpi.
    check 0 "Graphics.FromHwnd: 96" "Graphics.FromHwnd of a control" -- --platform headless --do "print resultList Items.6" "$probe"
    # A font family that is not installed: FontFamily throws, Font falls back.
    check 0 "FontFamily of a missing font: ArgumentException" "a missing font family" -- --platform headless --do "print resultList Items.11" "$probe"
  fi

  if build_app LegacyFx LegacyFx/LegacyFx.csproj; then
    check 6 "is a .NET Framework 4.8 application. Only applications compiled for .NET 6 or later" "a .NET Framework application" -- "$out/apps/LegacyFx/LegacyFx.exe"
    check 4 "Cannot be run: LegacyFx.exe is a .NET Framework 4.8 application" "--check of a .NET Framework application" -- --check "$out/apps/LegacyFx/LegacyFx.exe"
  fi

  # An apphost without its App.dll.
  mkdir -p "$out/apps/apphost-only"
  cp "$customerdesk/CustomerDesk.exe" "$out/apps/apphost-only/CustomerDesk.exe"
  check 6 "is a native executable, not a .NET assembly, and there is no CustomerDesk.dll next to it" "an apphost without its assembly" -- "$out/apps/apphost-only/CustomerDesk.exe"

  # An application built on WinForms-NT (net10.0, its own System.Windows.Forms): its own process, its own WinForms-NT.
  # The script options are passed on to its command line, where WinForms-NT reads them; its Main returns 0 whatever
  # happened, so the exit codes 3 and 5 are those WinForms-NT sets.
  echo "== an application built on WinForms-NT"
  if ! dotnet build "$here/winforms-nt-apps/NTHello" -c Release -v q -clp:NoSummary -o "$out/apps/NTHello" > "$results/NTHello.build.log" 2>&1; then
    grep -E ": error " "$results/NTHello.build.log" | sort -u | head -10
    fail "NTHello does not build"
  else
    nthello="$out/apps/NTHello"
    rm -f "$results/nthello.png" "$results/nthello-dark.png"
    check 0 "screenshot: .*nthello.png \\(360x183, 1 windows\\)" "a WinForms-NT application: --do, --shot" -- --platform headless --do "expect-title NT Hello" \
      --do "expect helloLabel Text Hello from WinForms-NT" --shot "$results/nthello.png" "$nthello/NTHello.dll"
    grep -q "script: 5 steps passed" "$results/cli.last.txt" || fail "command line: the script of the WinForms-NT application did not pass"
    [ -s "$results/nthello.png" ] || fail "command line: the WinForms-NT application wrote no screenshot"
    check 0 "argsLabel.Text = first" "a WinForms-NT application: its own arguments first, no display: headless" -- --do "print argsLabel Text" "$nthello" first second
    check 3 "FAILED at step 1 \\(expect-title Nope\\)" "a WinForms-NT application: a failed step" -- --platform headless --do "expect-title Nope" "$nthello/NTHello.dll"
    check 5 "timeout after 1 s" "a WinForms-NT application: --timeout" -- --platform headless --timeout 1 --do "wait 5000" "$nthello/NTHello.dll"
    check 0 "screenshot: .*nthello-dark.png \\(720x366" "a WinForms-NT application: --theme, --scale" -- --platform headless --theme windows11-dark --scale 2 \
      --shot "$results/nthello-dark.png" "$nthello/NTHello.dll"
    check 0 "applies to compiled Windows builds only" "a WinForms-NT application: --log-missing" -- --platform headless --log-missing --do "wait 10" "$nthello/NTHello.dll"
    check 0 "is built on WinForms-NT: .*nothing to check" "--check of a WinForms-NT application" -- --check "$nthello/NTHello.dll"
    check 6 "there is no display" "a WinForms-NT application without a display and nothing unattended" -- "$nthello/NTHello.dll"
    # Started without the runner: the same options on its own command line.
    output="$(cd "$results" && env -u DISPLAY -u WAYLAND_DISPLAY WINFORMS_NT_PLATFORM=headless dotnet "$nthello/NTHello.dll" --do="print helloLabel Text" 2>&1)"
    code=$?
    if [ "$code" != 0 ] || ! grep -q "helloLabel.Text = Hello from WinForms-NT" <<< "$output"; then
      echo "$output" | tail -8
      fail "command line: a WinForms-NT application started by dotnet does not run --do (exit code $code)"
    else
      echo "   ok: a WinForms-NT application started by dotnet runs --do itself (exit code $code)"
    fi
  fi
fi

# 4. X11 under Xvfb: the application is driven from outside, as a user would, with xdotool.
if $x11; then
  echo "== CustomerDesk on X11 (Xvfb, xdotool)"
  if ! command -v Xvfb > /dev/null || ! command -v xdotool > /dev/null; then
    echo "   skipped: Xvfb or xdotool is missing"
  else
    display=":$((90 + RANDOM % 9))"
    Xvfb "$display" -screen 0 1280x800x24 -nolisten tcp > "$results/xvfb.log" 2>&1 &
    xvfb=$!
    sleep 1
    profile="$results/profile-x11"
    if [ -d "$profile" ]; then
      find "$profile" -mindepth 1 -delete
    fi
    mkdir -p "$profile"
    DISPLAY="$display" XDG_DATA_HOME="$profile" XDG_CONFIG_HOME="$profile" dotnet "$launcher" run --platform x11 "--log-missing=$results/CustomerDesk-x11.missing.txt" --fail-on-missing \
      --timeout 90 --out "$results" --script "$here/scripts/CustomerDesk.x11.script" "$out/apps/CustomerDesk/CustomerDesk.exe" > "$results/CustomerDesk-x11.log" 2>&1 &
    pid=$!

    # The script waits (wait-for) for what these do.
    window=""
    for attempt in $(seq 1 40); do
      window="$(DISPLAY="$display" xdotool search --name '^CustomerDesk' 2> /dev/null | head -1)"
      [ -n "$window" ] && break
      sleep 0.25
    done
    if [ -z "$window" ]; then
      fail "X11: the window of CustomerDesk did not appear"
    else
      sleep 2
      export DISPLAY="$display"
      xdotool windowfocus "$window" 2> /dev/null
      # The application takes the focus change in before the keys arrive.
      sleep 0.5
      # Ctrl+N: the shortcut of File > New customer (adds a row, shows the details tab, selects the name).
      xdotool key --window "$window" ctrl+n
      sleep 0.7
      xdotool type --delay 30 "Typed by xdotool"
      sleep 0.3
      # A click with the pointer: the "Active customer" check box, found through the window geometry.
      eval "$(xdotool getwindowgeometry --shell "$window")"
      xdotool mousemove $((X + 324)) $((Y + 275)) click 1
      unset DISPLAY
    fi

    wait "$pid"
    code=$?
    kill "$xvfb" 2> /dev/null
    grep -E "winforms-nt: (script|[0-9]+ binding)" "$results/CustomerDesk-x11.log" | grep -v screenshot | sed 's/^/   /'
    [ "$code" = 0 ] || { tail -15 "$results/CustomerDesk-x11.log"; fail "X11: exit code $code"; }
    grep -q -E "script: [0-9]+ steps passed" "$results/CustomerDesk-x11.log" || fail "X11: the script did not pass"
  fi
fi

# 5. The .NET tool package, installed and run from another directory.
if $tool_package; then
  echo "== the tool package IceTeaGroup.WinForms-NT.Runner"
  version="0.1.0-test.$(date -u +%Y%m%d%H%M%S)"
  temp="$(mktemp -d)"
  if ! "$root/tools/pack-runner.sh" --version "$version" --output "$temp/folder" > "$results/pack-runner.log" 2>&1; then
    grep -E ": error |error:" "$results/pack-runner.log" | sort -u | head -10
    fail "tools/pack-runner.sh"
  elif ! (cd "$temp" && dotnet tool install IceTeaGroup.WinForms-NT.Runner --tool-path "$temp/tools" --add-source "$root/artifacts/packages" --version "$version") > "$results/tool-install.log" 2>&1; then
    # Installed from outside the repository: its NuGet.config maps package sources, which --add-source cannot be combined with.
    tail -5 "$results/tool-install.log"
    fail "dotnet tool install IceTeaGroup.WinForms-NT.Runner"
  else
    echo "   installed: $(tail -1 "$results/tool-install.log")"
    mkdir -p "$temp/elsewhere"
    tool_display=""
    # The command of a tool is a native host: it finds .NET in the default location or through DOTNET_ROOT.
    if [ -z "${DOTNET_ROOT:-}" ]; then
      export DOTNET_ROOT="$(dirname "$(readlink -f "$(command -v dotnet)")")"
    fi
    run_installed() {
      local what="$1" command="$2" log="$3"
      shift 3
      # tool_display: the X display of the run, or empty for none.
      (cd "$temp/elsewhere" && env -u DISPLAY -u WAYLAND_DISPLAY -u WINFORMS_NT_PLATFORM ${tool_display:+DISPLAY=$tool_display} \
        XDG_DATA_HOME="$temp/profile" XDG_CONFIG_HOME="$temp/profile" "$command" "$@") > "$results/$log" 2>&1
      local code=$?
      if [ "$code" != 0 ]; then
        tail -8 "$results/$log"
        fail "$what: exit code $code"
      else
        echo "   ok: $what"
      fi
    }

    run_installed "the installed command: --version" "$temp/tools/winforms-nt" tool-version.log --version
    grep -q "winforms-nt $version" "$results/tool-version.log" || fail "the installed command reports another version than $version"
    run_installed "the installed command: --check" "$temp/tools/winforms-nt" tool-check.log run --check "$out/apps/CustomerDesk/CustomerDesk.exe"
    run_installed "the installed command: CustomerDesk headless, --shot, from another directory" "$temp/tools/winforms-nt" tool-headless.log \
      run --log-missing --fail-on-missing --shot tool-customerdesk.png --do "expect customerGrid Rows.Count 12" "$out/apps/CustomerDesk/CustomerDesk.exe"
    [ -s "$temp/elsewhere/tool-customerdesk.png" ] && cp "$temp/elsewhere/tool-customerdesk.png" "$results/" || fail "the installed command wrote no screenshot into its working directory"
    run_installed "the folder layout (--output): CustomerDesk headless" "$temp/folder/winforms-nt" folder-headless.log \
      run --script "$here/scripts/CustomerDesk.script" --out "$temp/elsewhere" "$out/apps/CustomerDesk"
    grep -q -E "script: [0-9]+ steps passed" "$results/folder-headless.log" || fail "the folder layout: the script did not pass"

    if $x11 && command -v Xvfb > /dev/null; then
      display=":$((80 + RANDOM % 9))"
      Xvfb "$display" -screen 0 1280x800x24 -nolisten tcp > "$results/xvfb-tool.log" 2>&1 &
      xvfb=$!
      sleep 1
      # No --platform: the X11 backend is the default where there is a display.
      tool_display="$display"
      run_installed "the installed command: CustomerDesk on X11 (Xvfb), from another directory" "$temp/tools/winforms-nt" tool-x11.log \
        run --log-missing --fail-on-missing --verbose --shot tool-customerdesk-x11.png --do "expect customerGrid Rows.Count 12" "$out/apps/CustomerDesk/CustomerDesk.exe"
      kill "$xvfb" 2> /dev/null
      grep -q "screenshot: .*tool-customerdesk-x11.png (.*X11" "$results/tool-x11.log" || fail "the installed command on X11 did not read the screen back"
      [ -s "$temp/elsewhere/tool-customerdesk-x11.png" ] && cp "$temp/elsewhere/tool-customerdesk-x11.png" "$results/"
    fi

    dotnet tool uninstall IceTeaGroup.WinForms-NT.Runner --tool-path "$temp/tools" > "$results/tool-uninstall.log" 2>&1 || fail "dotnet tool uninstall IceTeaGroup.WinForms-NT.Runner"
    [ -e "$temp/tools/winforms-nt" ] && fail "the command is still there after the uninstall"
  fi

  # Nothing is left: the temporary folders, the test package and its copy in the NuGet cache.
  if [ -n "$temp" ] && [ -d "$temp" ]; then
    find "$temp" -mindepth 1 -delete
    rmdir "$temp"
  fi
  rm -f "$root/artifacts/packages/IceTeaGroup.WinForms-NT.Runner.$version.nupkg"
  cache="${NUGET_PACKAGES:-$HOME/.nuget/packages}/iceteagroup.winforms-nt.runner/$version"
  if [ -d "$cache" ]; then
    find "$cache" -delete
  fi
fi

# 6. Published forms of an application.
if $published; then
  echo "== published applications"
  if dotnet publish "$here/apps/CustomerDesk/CustomerDesk.csproj" -c Release -v q -clp:NoSummary --self-contained true \
       -o "$out/apps/CustomerDesk-selfcontained" > "$results/CustomerDesk-selfcontained.build.log" 2>&1; then
    # The folder has its own copy of the runtime and of Microsoft's Windows Forms: neither is loaded.
    [ -f "$out/apps/CustomerDesk-selfcontained/System.Windows.Forms.dll" ] || fail "the self-contained folder has no System.Windows.Forms.dll of its own"
    check 0 "Result: nothing is missing" "--check of a self-contained application" -- --check "$out/apps/CustomerDesk-selfcontained/CustomerDesk.exe"
    profile="$results/profile-selfcontained"
    [ -d "$profile" ] && find "$profile" -mindepth 1 -delete
    mkdir -p "$profile"
    XDG_DATA_HOME="$profile" XDG_CONFIG_HOME="$profile" check 0 "script: 55 steps passed" "a self-contained application runs" -- --platform headless --log-missing --fail-on-missing \
      --out "$results" --script "$here/scripts/CustomerDesk.script" "$out/apps/CustomerDesk-selfcontained/CustomerDesk.exe"
    find "$out/apps/CustomerDesk-selfcontained" -delete
  else
    grep -E ": error " "$results/CustomerDesk-selfcontained.build.log" | sort -u | head -5
    fail "CustomerDesk does not publish self-contained"
  fi

  # CustomerDesk published as one file (framework-dependent, win-x64): CustomerDesk.exe holds the assemblies.
  if dotnet publish "$here/apps/CustomerDesk/CustomerDesk.csproj" -c Release -v q -clp:NoSummary -p:PublishSingleFile=true --self-contained false \
       -o "$out/apps/CustomerDesk-singlefile" > "$results/CustomerDesk-singlefile.build.log" 2>&1; then
    check 6 "is a single-file application" "a single-file application" -- "$out/apps/CustomerDesk-singlefile/CustomerDesk.exe"
  else
    grep -E ": error " "$results/CustomerDesk-singlefile.build.log" | sort -u | head -5
    fail "CustomerDesk does not publish as a single file"
  fi

fi

if $update_docs; then
  mkdir -p "$root/docs/images/binary-compat"
  cp "$results"/*.png "$root/docs/images/binary-compat/"
  echo "screenshots copied to docs/images/binary-compat"
fi

if [ "$failures" -gt 0 ]; then
  echo "binary compatibility: $failures FAILED"
  exit 1
fi
echo "binary compatibility: all passed (results in $results)"
