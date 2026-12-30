# The release tests of WinForms-NT, run by test-release.sh: the headless tests, the dotnet/winforms tests and the
# platform-neutral tests of the Win32 backend (real windows on Windows). See docs/PACKAGING.md.
tests=tests/System.Windows.Forms
build() { step "build-$1" dotnet build "$tests.$1" -c Release -clp:ErrorsOnly; }
run() { dotnet_test "$1" "$tests.$1" -c Release --no-build --blame-hang-timeout 3m --blame-hang-dump-type none; }

step upstream-sources tools/upstream-tests/sync.sh
build Tests; build UpstreamTests; build Win32.Tests
failed=
run Tests || failed=1
run UpstreamTests || failed=1
run Win32.Tests || failed=1
[ -z "$failed" ]
