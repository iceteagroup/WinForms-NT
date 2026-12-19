#!/usr/bin/env bash
# Publishes a browser sample (docs/WASM.md) and prints the download sizes.
#
#   tools/browser/publish.sh <sample> <aot|interp> <output dir>
#   tools/browser/publish.sh samples/Gallery.Browser aot /tmp/gallery-aot
#
# The intermediate folder of the other mode is removed first: an interpreter publish over the obj folder of an AOT
# publish (or the reverse) mixes their outputs (the interpreter then fails with "NIY encountered" in a static
# constructor). Needs the wasm-tools workload (dotnet workload install wasm-tools).
set -euo pipefail
sample=${1:?sample project folder}
mode=${2:?aot or interp}
out=${3:?output folder}
aot=true
[ "$mode" = interp ] && aot=false

rm -rf "$sample/obj/Release" "$sample/bin/Release" "$out"
start=$(date +%s)
dotnet publish "$sample" -c Release -p:RunAOTCompilation=$aot -o "$out" --nologo -v q -clp:ErrorsOnly
echo "published ($mode) in $(( $(date +%s) - start )) s: $out/wwwroot"

fw="$out/wwwroot/_framework"
raw=$(find "$fw" -type f ! -name '*.br' ! -name '*.gz' -printf '%s\n' | awk '{s+=$1} END {print s}')
br=$(find "$fw" -type f -name '*.br' -printf '%s\n' | awk '{s+=$1} END {print s}')
native=$(find "$fw" -name 'dotnet.native.*.wasm' -printf '%s\n')
nativebr=$(find "$fw" -name 'dotnet.native.*.wasm.br' -printf '%s\n')
printf 'download: %.1f MB raw, %.1f MB brotli; dotnet.native.wasm %.1f MB raw, %.1f MB brotli\n' \
  "$(echo "$raw / 1048576" | bc -l)" "$(echo "$br / 1048576" | bc -l)" "$(echo "$native / 1048576" | bc -l)" "$(echo "$nativebr / 1048576" | bc -l)"
# The obj folder of an AOT build is large (LLVM bitcode of every assembly): keep the disk free.
rm -rf "$sample/obj/Release" "$sample/bin/Release"
