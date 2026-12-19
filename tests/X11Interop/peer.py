#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# The other application of tests/X11Interop/run.sh: a GTK 3 window (XDND through GDK) placed at X, Y.
#   peer.py target X Y [copy|move]   accepts drops of text, HTML, files and PNG and prints what it received
#   peer.py source X Y               drags text, HTML, a file and a PNG image (started by xdotool)
import os
import struct
import sys
import zlib

import gi

gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, GLib, Gtk  # noqa: E402



def png(width, height, noise=False):
    """A valid RGB PNG (red or random pixels) without imaging libraries."""
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    rows = b"".join(b"\x00" + (os.urandom(3 * width) if noise else b"\xff\x00\x00" * width) for _ in range(height))
    header = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b"")


# PEER_PNG=WxH: a large noisy image (sent incrementally, INCR, by GTK).
SIZE = [int(v) for v in os.environ.get("PEER_PNG", "4x3").split("x")]
PNG = png(SIZE[0], SIZE[1], noise="PEER_PNG" in os.environ)


def out(line):
    print(line, flush=True)


def main():
    mode, x, y = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
    action = Gdk.DragAction.MOVE if len(sys.argv) > 4 and sys.argv[4] == "move" else Gdk.DragAction.COPY
    window = Gtk.Window(title="peer-" + mode)
    window.set_default_size(400, 300)
    window.move(x, y)
    area = Gtk.EventBox()
    area.add(Gtk.Label(label=mode))
    window.add(area)
    names = ["text/uri-list", "text/html", "image/png", "text/plain;charset=utf-8", "UTF8_STRING"]
    targets = [Gtk.TargetEntry.new(name, Gtk.TargetFlags.OTHER_APP, i) for i, name in enumerate(names)]

    if mode == "target":
        area.drag_dest_set(0, targets, Gdk.DragAction.COPY | Gdk.DragAction.MOVE)
        pending = {}

        def motion(widget, context, mx, my, time):
            Gdk.drag_status(context, action, time)
            if not pending.get("motion"):
                pending["motion"] = True
                offered = [t.name() for t in context.list_targets()]
                out("PEER_MOTION offered=" + ",".join(offered) + " actions=" + str(int(context.get_actions())))
            return True

        def drop(widget, context, mx, my, time):
            offered = [t.name() for t in context.list_targets()]
            wanted = [n for n in names if n in offered]
            pending["left"] = len(wanted)
            pending["time"] = time
            for name in wanted:
                widget.drag_get_data(context, Gdk.Atom.intern(name, False), time)
            if not wanted:
                Gtk.drag_finish(context, False, False, time)
            return True

        def received(widget, context, mx, my, data, info, time):
            raw = data.get_data()
            if names[info] == "image/png":
                text = "png:%d:%s" % (len(raw), raw[:4] == b"\x89PNG")
            else:
                text = raw.decode("utf-8", "replace").replace("\r", "\\r").replace("\n", "\\n")
            out("PEER_DATA %s %s" % (names[info], text))
            pending["left"] -= 1
            if pending["left"] == 0:
                Gtk.drag_finish(context, True, action == Gdk.DragAction.MOVE, time)
                out("PEER_DROPPED action=" + action.value_nicks[0])
                GLib.timeout_add(300, Gtk.main_quit)

        area.connect("drag-motion", motion)
        area.connect("drag-drop", drop)
        area.connect("drag-data-received", received)
        area.connect("drag-leave", lambda *a: out("PEER_LEAVE"))
    else:
        area.drag_source_set(Gdk.ModifierType.BUTTON1_MASK, targets, Gdk.DragAction.COPY | Gdk.DragAction.MOVE)

        def get(widget, context, data, info, time):
            name = names[info]
            out("PEER_GET " + name)
            if name == "text/uri-list":
                data.set(data.get_target(), 8, b"file:///tmp/peer%20file.txt\r\n")
            elif name == "text/html":
                data.set(data.get_target(), 8, "<b>peer html ü</b>".encode("utf-8"))
            elif name == "image/png":
                data.set(data.get_target(), 8, PNG)
            else:
                data.set(data.get_target(), 8, "peer text ü".encode("utf-8"))

        def end(widget, context):
            out("PEER_END action=" + str(int(context.get_selected_action())))
            GLib.timeout_add(300, Gtk.main_quit)

        area.connect("drag-data-get", get)
        area.connect("drag-end", end)

    window.connect("destroy", Gtk.main_quit)
    window.show_all()
    GLib.timeout_add(30000, Gtk.main_quit)
    GLib.timeout_add(500, lambda: out("PEER_READY") or False)
    Gtk.main()


main()
