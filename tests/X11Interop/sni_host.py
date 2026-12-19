#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
#
# A minimal StatusNotifierWatcher and host for tests/X11Interop/run.sh (the panel side of a tray icon): owns
# org.kde.StatusNotifierWatcher on the session bus, and when an item registers prints its properties and menu layout,
# then activates it (left click), sends a context-menu request (right click) and clicks the first menu entry and the
# entry of the submenu, as a panel would.
import sys

from gi.repository import Gio, GLib

WATCHER_XML = """
<node>
  <interface name="org.kde.StatusNotifierWatcher">
    <method name="RegisterStatusNotifierItem"><arg type="s" direction="in"/></method>
    <method name="RegisterStatusNotifierHost"><arg type="s" direction="in"/></method>
    <property name="RegisteredStatusNotifierItems" type="as" access="read"/>
    <property name="IsStatusNotifierHostRegistered" type="b" access="read"/>
    <property name="ProtocolVersion" type="i" access="read"/>
  </interface>
</node>
"""

loop = GLib.MainLoop()
bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
items = []


def call(name, path, iface, method, args, reply):
    return bus.call_sync(name, path, iface, method, args, GLib.VariantType(reply) if reply else None,
                         Gio.DBusCallFlags.NONE, 3000, None)


def labels(node, depth=0):
    ident, props, children = node
    out = []
    if ident != 0:
        kind = props.get("type", "")
        out.append("  " * depth + (kind if kind == "separator" else props.get("label", "?"))
                   + (" [checkmark=%d]" % props.get("toggle-state", 0) if "toggle-type" in props else "")
                   + (" [disabled]" if props.get("enabled", True) is False else ""))
    for child in children:
        out += labels(child, depth + (1 if ident != 0 else 0))
    return out


def find(node, label):
    ident, props, children = node
    if props.get("label") == label:
        return ident
    for child in children:
        found = find(child, label)
        if found is not None:
            return found
    return None


def probe(service):
    sender = service
    props = call(sender, "/StatusNotifierItem", "org.freedesktop.DBus.Properties", "GetAll",
                 GLib.Variant("(s)", ("org.kde.StatusNotifierItem",)), "(a{sv})").unpack()[0]
    print("ITEM Id=%s Title=%s Status=%s ToolTip=%s Menu=%s" % (props["Id"], props["Title"], props["Status"],
                                                                props["ToolTip"][2], props["Menu"]), flush=True)
    pixmaps = props["IconPixmap"]
    print("PIXMAP %s" % " ".join("%dx%d:%d" % (w, h, len(data)) for (w, h, data) in pixmaps), flush=True)
    if pixmaps:
        w, h, data = pixmaps[0]
        center = ((h // 2) * w + w // 2) * 4
        print("PIXEL argb=%02x%02x%02x%02x" % tuple(data[center:center + 4]), flush=True)
    version = call(sender, props["Menu"], "org.freedesktop.DBus.Properties", "Get",
                   GLib.Variant("(ss)", ("com.canonical.dbusmenu", "Version")), "(v)").unpack()[0]
    print("MENUVERSION %d" % version, flush=True)
    revision, layout = call(sender, props["Menu"], "com.canonical.dbusmenu", "GetLayout",
                            GLib.Variant("(iias)", (0, -1, [])), "(u(ia{sv}av))").unpack()
    for line in labels(layout):
        print("MENU " + line, flush=True)
    call(sender, "/StatusNotifierItem", "org.kde.StatusNotifierItem", "Activate", GLib.Variant("(ii)", (10, 10)), None)
    call(sender, "/StatusNotifierItem", "org.kde.StatusNotifierItem", "ContextMenu", GLib.Variant("(ii)", (10, 10)), None)
    for label in ("Open", "Check", "Child"):
        ident = find(layout, label)
        print("CLICKING %s id=%s" % (label, ident), flush=True)
        call(sender, props["Menu"], "com.canonical.dbusmenu", "Event",
             GLib.Variant("(isvu)", (ident, "clicked", GLib.Variant("i", 0), 0)), None)
    GLib.timeout_add(1500, after_clicks, sender, props["Menu"])
    return False


def after_clicks(sender, menu):
    revision, layout = call(sender, menu, "com.canonical.dbusmenu", "GetLayout",
                            GLib.Variant("(iias)", (0, -1, [])), "(u(ia{sv}av))").unpack()
    for line in labels(layout):
        print("AFTER " + line, flush=True)
    print("HOST_DONE", flush=True)
    loop.quit()
    return False


def on_call(connection, sender, path, iface, method, params, invocation):
    if method == "RegisterStatusNotifierItem":
        service = params.unpack()[0]
        print("REGISTER %s from %s" % (service, sender), flush=True)
        items.append(service)
        invocation.return_value(None)
        GLib.timeout_add(300, probe, service)
    else:
        invocation.return_value(None)


def on_get(connection, sender, path, iface, prop):
    if prop == "RegisteredStatusNotifierItems":
        return GLib.Variant("as", items)
    if prop == "IsStatusNotifierHostRegistered":
        return GLib.Variant("b", True)
    return GLib.Variant("i", 0)


node = Gio.DBusNodeInfo.new_for_xml(WATCHER_XML)
bus.register_object("/StatusNotifierWatcher", node.interfaces[0], on_call, on_get, None)
Gio.bus_own_name_on_connection(bus, "org.kde.StatusNotifierWatcher", Gio.BusNameOwnerFlags.NONE, None, None)
print("WATCHER_READY", flush=True)
GLib.timeout_add(int(sys.argv[1]) * 1000 if len(sys.argv) > 1 else 20000, loop.quit)
loop.run()
