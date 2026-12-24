#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# Packs IceTeaGroup.WinForms-NT.Templates, installs it into a private template hive and checks every template the way a user
# would get it: dotnet new, build, and run (templates/README.md).
#
#   app        default, --theme each built-in, --ui markup, --reference sdk, --mcp always|off, --code classic, --browser (publish),
#              --android/--ios (generated only: those builds need the workloads; --mobile builds them)
#   lib, controllib, test (dotnet test against a generated app, so the UI test drives a real MainForm)
#   items      every item template added to one app, which must build
#   VB         the same in Visual Basic (-lang VB): desktop apps, lib, controllib, test and every item template
#
#   templates/test.sh [--nt-version 1.0.0-preview.4] [--source <feed>] [--quick] [--mobile] [--no-pdf-build] [--keep]
#
# --source adds a local feed (a WinForms-NT package just packed: tools/pack.sh writes artifacts/packages).
# --no-pdf-build generates the PDF form (pdfform) and checks its IceTeaGroup.WinForms-NT.PdfViewer reference, but builds the
# items app without it: a release (publish.yml) tests a WinForms-NT the PDF viewer on nuget.org was not built against yet,
# since the PDF viewer is released after WinForms-NT, against it.
# --quick skips the theme matrix and the browser publish. Output: artifacts/template-tests (logs, generated projects).
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/.." && pwd)
NT_VERSION=""
SOURCE=""
QUICK=0
MOBILE=0
KEEP=0
PDF_BUILD=1
while [ $# -gt 0 ]; do
  case "$1" in
    --nt-version) NT_VERSION=$2; shift ;;
    --source) SOURCE=$(cd "$2" && pwd); shift ;;
    --quick) QUICK=1 ;;
    --mobile) MOBILE=1 ;;
    --keep) KEEP=1 ;;
    --no-pdf-build) PDF_BUILD=0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
  shift
done
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
OUT="$ROOT/artifacts/template-tests"
rm -rf "$OUT"; mkdir -p "$OUT/packs" "$OUT/work"
HIVE="$OUT/hive"
WORK="$OUT/work"

pack_args=(-c Release -o "$OUT/packs")
# The generated projects reference the version under test (published packs default to float: *-*).
[ -n "$NT_VERSION" ] && pack_args+=("-p:NtVersion=$NT_VERSION" "-p:NtDefault=$NT_VERSION")
dotnet pack "$HERE/WinForms-NT.Templates.csproj" "${pack_args[@]}" > "$OUT/pack.log" 2>&1 || { tail -20 "$OUT/pack.log"; exit 1; }
dotnet new install "$OUT"/packs/IceTeaGroup.WinForms-NT.Templates.*.nupkg --debug:custom-hive "$HIVE" > "$OUT/install.log" 2>&1 || { cat "$OUT/install.log"; exit 1; }

# Restore from nuget.org (and the local feed, when given) only; never from the machine's other feeds.
{
  echo '<?xml version="1.0" encoding="utf-8"?>'
  echo '<configuration><packageSources><clear />'
  [ -n "$SOURCE" ] && echo "<add key=\"template-tests-local\" value=\"$SOURCE\" />"
  echo '<add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>'
  echo '<packageSourceMapping><clear /></packageSourceMapping><disabledPackageSources><clear /></disabledPackageSources></configuration>'
} > "$WORK/NuGet.config"
echo '<Project />' > "$WORK/Directory.Build.props"
echo '<Project />' > "$WORK/Directory.Build.targets"

failed=0
check() { # name command...
  local name=$1; shift
  if "$@" > "$OUT/$name.log" 2>&1; then echo "ok     $name"; else echo "FAILED $name (see $OUT/$name.log)"; failed=1; fi
}
new() { # dir template args...
  local dir=$1 template=$2; shift 2
  (cd "$WORK" && dotnet new "$template" -o "$dir" -n "$dir" --no-restore --debug:custom-hive "$HIVE" "$@")
}
build() { dotnet build "$WORK/$1" -nologo -v q -warnaserror; }
# The app starts on the headless platform and is still running after 8 s: no exception at startup.
runs() {
  local dll
  dll=$(find "$WORK/$1" -name "$1.dll" -path "*/bin/Debug/*" -not -path "*/ref/*" | head -1)
  set +e
  WINFORMS_NT_PLATFORM=headless timeout 8 dotnet "$dll"
  local code=$?
  set -e
  [ $code = 124 ]
}
app() { # name args...: generate, build, run
  local name=$1; shift
  check "$name" bash -c "$(declare -f new build runs); WORK='$WORK' HIVE='$HIVE'; new $name winforms-nt $* && build $name && runs $name"
}

app HelloApp
app HelloSdk --reference sdk
app AppMarkup --ui markup --theme bootstrap
app AppMcpAlways --mcp always --theme dark
app AppMcpOff --mcp off --nt-version float
app AppClassicCode --code classic
if [ $QUICK = 0 ]; then
  for theme in windows11 macos gnome android ios react classic light; do app "AppTheme_$theme" --theme "$theme"; done
  check AppBrowser bash -c "cd '$WORK' && dotnet new winforms-nt -o AppBrowser -n AppBrowser --browser --no-restore --debug:custom-hive '$HIVE' && dotnet build AppBrowser/AppBrowser/AppBrowser.csproj -nologo -v q -warnaserror && dotnet publish AppBrowser/AppBrowser.Browser -c Release -nologo -v q && test -f AppBrowser/AppBrowser.Browser/bin/Release/net10.0/browser-wasm/publish/wwwroot/index.html -o -f AppBrowser/AppBrowser.Browser/bin/Release/net10.0/publish/wwwroot/index.html"
fi
check AppMobileGenerated bash -c "cd '$WORK' && dotnet new winforms-nt -o AppMobile -n AppMobile --android --ios --no-restore --debug:custom-hive '$HIVE' && test -f AppMobile/Platforms/Android/MainActivity.cs && test -f AppMobile/Platforms/iOS/AppDelegate.cs && grep -q 'net10.0;net10.0-android;net10.0-ios' AppMobile/AppMobile.csproj"
if [ $MOBILE = 1 ]; then
  check AppAndroid bash -c "cd '$WORK' && dotnet new winforms-nt -o AppAndroid -n AppAndroid --android --no-restore --debug:custom-hive '$HIVE' && dotnet build AppAndroid -nologo -v q"
fi

# The restore post-action restores the project files only, not the XAML or C# file the IDE opens (MSB4068 on a .xaml).
check RestoreAction bash -c "cd '$WORK' && for t in winforms-nt winforms-nt-lib; do out=\$(dotnet new \$t -o Restore\${t//-/} -n Restore\${t//-/} --debug:custom-hive '$HIVE' 2>&1); echo \"\$out\"; echo \"\$out\" | grep -q 'Restore succeeded' || exit 1; echo \"\$out\" | grep -q 'Post action failed' && exit 1; echo \"\$out\" | grep '^Restoring ' | grep -v 'proj:\$' && exit 1; done; true"
check Lib bash -c "$(declare -f new build); WORK='$WORK' HIVE='$HIVE'; new Lib winforms-nt-lib && build Lib"
check ControlLib bash -c "$(declare -f new build); WORK='$WORK' HIVE='$HIVE'; new ControlLib winforms-nt-controllib && build ControlLib"

# The UI test template against an app: MainForm of the generated app, clicked headless.
check UITests bash -c "cd '$WORK' && dotnet new winforms-nt -o TestedApp -n TestedApp --no-restore --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-test -o TestedApp.Tests -n TestedApp.Tests --app ../TestedApp/TestedApp.csproj --no-restore --debug:custom-hive '$HIVE' \
  && cat >> TestedApp.Tests/UITests.cs <<'CS'

public class MainFormTests
{
    [Fact]
    public void MainFormCountsClicks()
    {
        using var app = HeadlessApp.Start();
        var form = app.Show(new TestedApp.MainForm());
        app.Click(\"clickButton\");
        app.Click(\"clickButton\");
        Assert.Equal(\"Clicked 2 times\", app.Find<Label>(\"statusLabel\").Text);
    }
}
CS
  dotnet test TestedApp.Tests -nologo -v q"

# Every item template in one app.
check Items bash -c "cd '$WORK' && dotnet new winforms-nt -o ItemsApp -n ItemsApp --no-restore --debug:custom-hive '$HIVE' && cd ItemsApp && dotnet restore -v q \
  && for t in form dialog usercontrol component markupform theme pdfform; do dotnet new winforms-nt-\$t --debug:custom-hive '$HIVE' || exit 1; done \
  && if [ $PDF_BUILD = 0 ]; then test -f PdfViewerForm1.cs && mv PdfViewerForm1.cs PdfViewerForm1.cs.skipped; fi \
  && dotnet new winforms-nt-form -n CustomerForm --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-dialog -n ClassicDialog --code classic --debug:custom-hive '$HIVE' \
  && grep -q 'okButton = new();' Dialog1.Designer.cs && grep -q 'okButton = new Button();' ClassicDialog.Designer.cs \
  && dotnet new winforms-nt-inheritedform -n CustomerDetailForm --base ItemsApp.CustomerForm --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedusercontrol -n AddressControl --base ItemsApp.UserControl1 --debug:custom-hive '$HIVE' \
  && ! dotnet new winforms-nt-inheritedform -n NoBaseForm --debug:custom-hive '$HIVE' \
  && grep -q 'class CustomerDetailForm : ItemsApp.CustomerForm' CustomerDetailForm.cs && grep -q 'class AddressControl : ItemsApp.UserControl1' AddressControl.cs \
  && dotnet new winforms-nt-form -n XamlForm --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-usercontrol -n XamlControl --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedform -n XamlDetailForm --base ItemsApp.XamlForm --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedusercontrol -n XamlDetailControl --base ItemsApp.XamlControl --design xaml --debug:custom-hive '$HIVE' \
  && grep -q 'x:Class=.ItemsApp.XamlForm' XamlForm.Designer.xaml && grep -q 'XamlLoader.Load(this, typeof(XamlDetailForm))' XamlDetailForm.Designer.cs && ! test -f CustomerForm.Designer.xaml \
  && grep -q 'namespace ItemsApp;' CustomerForm.cs && test -f Themes/Theme1.json && grep -q IceTeaGroup.WinForms-NT.PdfViewer ItemsApp.csproj \
  && dotnet build -nologo -v q -warnaserror"

# Visual Basic (-lang VB): desktop apps (no browser, Android or iOS head), libraries, UI tests and every item template.
vbapp() { # name args...: generate, build, run
  local name=$1; shift
  check "$name" bash -c "$(declare -f new build runs); WORK='$WORK' HIVE='$HIVE'; new $name winforms-nt -lang VB $* && build $name && runs $name"
}
vbapp VbApp
vbapp VbSdk --reference sdk
vbapp VbMarkup --ui markup --theme bootstrap
vbapp VbMcpAlways --mcp always --theme dark
vbapp VbMcpOff --mcp off
check VbLib bash -c "$(declare -f new build); WORK='$WORK' HIVE='$HIVE'; new VbLib winforms-nt-lib -lang VB && build VbLib"
check VbControlLib bash -c "$(declare -f new build); WORK='$WORK' HIVE='$HIVE'; new VbControlLib winforms-nt-controllib -lang VB && build VbControlLib"
check VbUITests bash -c "cd '$WORK' && dotnet new winforms-nt -lang VB -o VbTestedApp -n VbTestedApp --no-restore --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-test -lang VB -o VbTestedApp.Tests -n VbTestedApp.Tests --app ../VbTestedApp/VbTestedApp.vbproj --no-restore --debug:custom-hive '$HIVE' \
  && cat >> VbTestedApp.Tests/UITests.vb <<'VB'

Public Class MainFormTests
    <Fact>
    Public Sub MainFormCountsClicks()
        Using app = HeadlessApp.Start()
            app.Show(New VbTestedApp.MainForm())
            app.Click(\"clickButton\")
            app.Click(\"clickButton\")
            Assert.Equal(\"Clicked 2 times\", app.Find(Of Label)(\"statusLabel\").Text)
        End Using
    End Sub
End Class
VB
  dotnet test VbTestedApp.Tests -nologo -v q"
check VbItems bash -c "cd '$WORK' && dotnet new winforms-nt -lang VB -o VbItemsApp -n VbItemsApp --no-restore --debug:custom-hive '$HIVE' && cd VbItemsApp && dotnet restore -v q \
  && for t in form dialog usercontrol component markupform theme pdfform; do dotnet new winforms-nt-\$t -lang VB --debug:custom-hive '$HIVE' || exit 1; done \
  && if [ $PDF_BUILD = 0 ]; then test -f PdfViewerForm1.vb && mv PdfViewerForm1.vb PdfViewerForm1.vb.skipped; fi \
  && dotnet new winforms-nt-inheritedform -lang VB -n DetailForm --base VbItemsApp.Form1 --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedusercontrol -lang VB -n AddressControl --base VbItemsApp.UserControl1 --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-form -lang VB -n XamlForm --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-usercontrol -lang VB -n XamlControl --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedform -lang VB -n XamlDetailForm --base VbItemsApp.XamlForm --design xaml --debug:custom-hive '$HIVE' \
  && dotnet new winforms-nt-inheritedusercontrol -lang VB -n XamlDetailControl --base VbItemsApp.XamlControl --design xaml --debug:custom-hive '$HIVE' \
  && grep -q 'XamlLoader.Load(Me, GetType(XamlDetailForm))' XamlDetailForm.Designer.vb && ! test -f Form1.Designer.xaml \
  && grep -q 'Inherits VbItemsApp.Form1' DetailForm.Designer.vb \
  && test -f Form1.Designer.vb && test -f Themes/Theme1.json && grep -q IceTeaGroup.WinForms-NT.PdfViewer VbItemsApp.vbproj \
  && dotnet build -nologo -v q -warnaserror"

[ $KEEP = 1 ] || rm -rf "$WORK"/*/bin "$WORK"/*/obj "$WORK"/*/*/bin "$WORK"/*/*/obj
[ $failed = 0 ] && echo "template tests: OK" || { echo "template tests: FAILED"; exit 1; }
