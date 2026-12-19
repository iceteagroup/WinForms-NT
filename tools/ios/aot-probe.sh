#!/bin/bash
# Builds an iOS sample with a given AOT configuration and, when the Mono AOT compiler crashes, runs the failing
# compilation again with --verbose (the last methods compiled before the crash) and under lldb (the native stack)
# (CI, .github/workflows/ios.yml, job ios-aot):
#   tools/ios/aot-probe.sh <name> <project> <rid> <configuration> [msbuild properties...]
# Prints "AOT-PROBE <name>: OK|FAILED in N s", keeps the build log in ios-aot/<name>.log and a successful app bundle in
# ios-aot/apps/<name>.app.
set -u
name=$1
project=$2
rid=$3
configuration=$4
shift 4
root=$(pwd)
out=$root/ios-aot
mkdir -p "$out/apps"
log="$out/$name.log"
projectdir=$(cd "$(dirname "$project")" && pwd)

# A clean build of the app (the AOT outputs of another configuration are not reused).
rm -rf "$projectdir/obj" "$projectdir/bin"
start=$(date +%s)
dotnet build "$project" -c "$configuration" -r "$rid" -p:ValidateXcodeVersion=false "$@" -v:detailed > "$log" 2>&1
status=$?
seconds=$(( $(date +%s) - start ))

grep -E "error|exited with code [1-9]" "$log" | grep -v -E "warning|0 Error" | sort -u | head -n 10 | cut -c1-300
if [ $status -eq 0 ]; then
  echo "AOT-PROBE $name: OK in $seconds s"
  # What the AOT compiler produced for the assemblies that used to fail, and whether System.Formats.Nrbf is bundled.
  for assembly in System.Private.Windows.Core System.Formats.Nrbf aot-instances; do
    found=$(find "$projectdir/obj" -path "*aot-output*" -name "$assembly*" 2>/dev/null | head -n 3 | xargs -I{} basename {} | tr '\n' ' ')
    echo "AOT-PROBE $name: aot output $assembly: ${found:-none}"
  done
  app=$(find "$projectdir/bin/$configuration" -maxdepth 3 -name "*.app" -type d | head -1)
  if [ -n "$app" ]; then
    du -sh "$app" | sed "s/^/AOT-PROBE $name: app size /"
    rm -rf "$out/apps/$name.app"
    cp -R "$app" "$out/apps/$name.app"
  fi
  exit 0
fi

echo "AOT-PROBE $name: FAILED in $seconds s"
for failed in $(grep -o -E "Failed to AOT compile [^,]+\.dll" "$log" | sed 's/Failed to AOT compile //' | sort -u); do
  echo "::group::AOT crash in $failed ($name)"
  # The command line of this assembly, as logged by the AOTCompile task ("Started external tool execution #N: ...").
  command=$(grep -F "Started external tool execution" "$log" | grep -F "/${failed%.dll}.aotdata," | head -n 1 | sed -E 's/^.*execution #[0-9]+: //')
  if [ -z "$command" ]; then
    echo "no command line for $failed in the log"
    echo "::endgroup::"
    continue
  fi

  echo "command: $command" | cut -c1-2000
  verbose="$out/$name-$failed-verbose.log"
  (
    cd "$projectdir" || exit
    eval "perl -e 'alarm shift; exec @ARGV' 900 $command --verbose" > "$verbose" 2>&1
    echo "exit code $?"
  )
  echo "last lines of the verbose compilation:"
  grep -v -E "^\s*$" "$verbose" | tail -n 30 | cut -c1-400
  # The native stack.
  (
    cd "$projectdir" || exit
    eval "perl -e 'alarm shift; exec @ARGV' 600 lldb --batch -o run -k 'bt 25' -k 'quit 1' -- $command" < /dev/null 2>&1 \
      | grep -E "frame #|stop reason|signal" | head -n 40 | cut -c1-400
  )
  echo "::endgroup::"
done
exit 1
