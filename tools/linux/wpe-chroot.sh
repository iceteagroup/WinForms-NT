#!/bin/bash
# Runs the WebBrowser and WebView2 demos on WPE WebKit 2.0 (the Wayland/offscreen host, docs/WEBBROWSER.md) on a machine
# whose distribution does not package WPE (Ubuntu 24.04): a Debian 13 chroot with WPE WebKit and WPEBackend-fdo, the
# repository and the .NET SDK bind-mounted into it, SDL's offscreen video driver (no X server, no compositor).
#   sudo bash tools/linux/wpe-chroot.sh setup [dir]     # debootstrap + packages (about 1.2 GB), once
#   sudo bash tools/linux/wpe-chroot.sh run [dir]       # builds nothing: build the demos first (dotnet build samples/...)
#   sudo bash tools/linux/wpe-chroot.sh clean [dir]     # unmounts and deletes the chroot
# Output: <dir>/tmp/out/wpe-form.png (DrawToBitmap of the form, the page painted by the control) and the demo logs.
set -eu
command=${1:-run}
root=${2:-/opt/trixie-wpe}
repo=$(cd "$(dirname "$0")/../.." && pwd)
dotnet_root=${DOTNET_ROOT:-$HOME/.dotnet}

mount_all() {
  mountpoint -q "$root" || mount --bind "$root" "$root"     # bubblewrap (the WebKit sandbox) needs / to be a mount point
  mountpoint -q "$root/proc" || mount -t proc proc "$root/proc"
  mountpoint -q "$root/dev" || mount --rbind /dev "$root/dev"
  mountpoint -q "$root/sys" || mount --rbind /sys "$root/sys"
  mkdir -p "$root/root/.dotnet" "$root/work" "$root/tmp/out"
  mountpoint -q "$root/root/.dotnet" || mount --bind "$dotnet_root" "$root/root/.dotnet"
  mountpoint -q "$root/work" || mount --bind "$repo" "$root/work"
}

case "$command" in
  setup)
    command -v debootstrap >/dev/null || apt-get install -y debootstrap
    debootstrap --variant=minbase --include=ca-certificates trixie "$root" http://deb.debian.org/debian
    cp /etc/resolv.conf "$root/etc/"
    chroot "$root" bash -c "apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
      libwpewebkit-2.0-1 libwpebackend-fdo-1.0-1 libwayland-server0 libegl1 libegl-mesa0 libgl1-mesa-dri libicu76 \
      fontconfig fonts-dejavu-core bubblewrap"
    ;;
  run)
    mount_all
    cat > "$root/tmp/run-demos.sh" <<'EOF'
#!/bin/bash
export DOTNET_ROOT=/root/.dotnet PATH=/root/.dotnet:$PATH HOME=/root SDL_VIDEODRIVER=offscreen
export XDG_RUNTIME_DIR=/tmp/xdg; mkdir -p $XDG_RUNTIME_DIR; chmod 700 $XDG_RUNTIME_DIR
cd /tmp/out
status=0
timeout 240 dotnet /work/samples/WebBrowserDemo/bin/Debug/net10.0/WebBrowserDemo.dll --auto /tmp/out/wpe.png || status=1
timeout 240 dotnet /work/samples/WebView2Demo/bin/Debug/net10.0/WebView2Demo.dll --auto /tmp/out/wv2.png || status=1
exit $status
EOF
    chmod +x "$root/tmp/run-demos.sh"
    chroot "$root" /tmp/run-demos.sh
    ;;
  clean)
    for m in work root/.dotnet sys dev proc; do
      mountpoint -q "$root/$m" && umount -R "$root/$m"
    done
    mountpoint -q "$root" && umount "$root"
    rm -rf "$root"
    ;;
  *)
    echo "usage: $0 setup|run|clean [dir]" >&2
    exit 2
    ;;
esac
