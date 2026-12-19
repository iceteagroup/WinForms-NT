#!/usr/bin/env bash
# Builds A11yProbe (an out-of-process accessibility client, see A11yProbe.java) and runs it against the app in the
# foreground of the connected device or emulator: it reads the virtual view hierarchy of the WinForms view and performs
# accessibility actions (focus, set text, click, scroll), as TalkBack would. Expects samples/Gallery.Android on screen:
#   dotnet build samples/Gallery.Android -p:AndroidSdkDirectory=/opt/android-sdk -p:RuntimeIdentifier=android-x64
#   adb install -r samples/Gallery.Android/bin/Debug/net10.0-android/android-x64/org.winformsnt.gallery-Signed.apk
#   adb shell monkey -p org.winformsnt.gallery -c android.intent.category.LAUNCHER 1
#   tools/android-a11y/run.sh
# Needs a JDK (javac) and the d8 of the Android build tools.
set -euo pipefail
SDK=${ANDROID_SDK_ROOT:-/opt/android-sdk}
ADB=${ADB:-$SDK/platform-tools/adb}
PLATFORM=$(ls -d "$SDK"/platforms/android-* | sort -V | tail -1)
BUILD_TOOLS=$(ls -d "$SDK"/build-tools/* | sort -V | tail -1)
HERE=$(cd "$(dirname "$0")" && pwd)
OUT=$(mktemp -d)
trap 'rm -rf "$OUT"' EXIT
javac -source 8 -target 8 -nowarn -Xlint:-options -cp "$PLATFORM/android.jar" -d "$OUT/classes" "$HERE/A11yProbe.java"
"$BUILD_TOOLS/d8" --min-api 24 --lib "$PLATFORM/android.jar" --output "$OUT/probe.jar" $(find "$OUT/classes" -name '*.class')
"$ADB" push "$OUT/probe.jar" /data/local/tmp/a11y-probe.jar >/dev/null
"$ADB" shell "CLASSPATH=/data/local/tmp/a11y-probe.jar:/system/framework/uiautomator.jar app_process /system/bin A11yProbe" | tee "$OUT/result.txt"
grep -q '^DONE' "$OUT/result.txt"
