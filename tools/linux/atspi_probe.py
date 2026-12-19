#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
"""Out-of-process AT-SPI2 client for the WinForms-NT SDL3 bridge (run by tools/linux/atspi-smoke.sh).

Drives the AtSpiSmoke form (tools/linux/atspi-smoke) through libatspi, the library Orca uses: finds the application on
the desktop, reads names, roles, states and interfaces of the tree, presses the button (Action), toggles the check box,
sets and edits text (EditableText), reads text by offset (Text), moves the caret, sets the track bar (Value), selects a
list item (Selection), hit tests (Component) and checks the events (focus, state, name, text, caret). Prints PASS/FAIL
lines; the exit code is the number of failures.
"""

import os
import sys
import time
import warnings

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi, GLib  # noqa: E402

warnings.simplefilter("ignore", DeprecationWarning)
APP_NAME = sys.argv[1] if len(sys.argv) > 1 else "AtSpiSmoke"
# "find": only check that the application and its window are on the desktop (the reconnection check).
MODE = sys.argv[2] if len(sys.argv) > 2 else "full"
failures = 0
events = []


def check(condition, label, detail=""):
    global failures
    if condition:
        print(f"PASS {label}")
    else:
        failures += 1
        print(f"FAIL {label} {detail}")
    sys.stdout.flush()


def pump(seconds):
    """Runs the GLib main context (libatspi delivers events through it)."""
    context = GLib.MainContext.default()
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        while context.pending():
            context.iteration(False)
        time.sleep(0.02)


def wait_for(predicate, seconds=5.0):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        pump(0.05)
        try:
            if predicate():
                return True
        except GLib.Error:
            pass
    return False


def on_event(event):
    try:
        source = event.source
        name = source.get_name() if source else None
        role = source.get_role_name() if source else None
    except GLib.Error:
        name, role = None, None
    events.append((event.type, event.detail1, event.detail2, name, role, event.any_data))


listener = Atspi.EventListener.new(on_event)
for event_type in ("object:state-changed", "object:property-change:accessible-name", "object:text-changed",
                   "object:text-caret-moved", "object:children-changed", "object:selection-changed", "focus:",
                   "window:activate", "window:create"):
    listener.register(event_type)


def find_app():
    desktop = Atspi.get_desktop(0)
    for i in range(desktop.get_child_count()):
        app = desktop.get_child_at_index(i)
        if app is not None and app.get_name() == APP_NAME:
            return app
    return None


app = None
end = time.monotonic() + 60
while app is None and time.monotonic() < end:
    pump(0.25)
    app = find_app()

check(app is not None, "application on the desktop", APP_NAME)
if app is None:
    sys.exit(1)

# ATSPI_PROBE_CACHE=1: the default cache of libatspi (as Orca); else none, every read goes to the application.
if os.environ.get("ATSPI_PROBE_CACHE") != "1":
    app.set_cache_mask(Atspi.Cache.NONE)
check(app.get_role() == Atspi.Role.APPLICATION, "application role")
check(app.get_toolkit_name() == "WinForms-NT", "toolkit name", app.get_toolkit_name())

frame = None
wait_for(lambda: app.get_child_count() > 0, 10)
check(app.get_child_count() >= 1, "application has a window", str(app.get_child_count()))
frame = app.get_child_at_index(0)
check(frame.get_role() == Atspi.Role.FRAME, "window role is frame", frame.get_role_name())
check(frame.get_name() == "AT-SPI smoke", "window name", frame.get_name())
check(frame.get_parent() is not None and frame.get_parent().get_role() == Atspi.Role.APPLICATION, "window parent is the application")
check(frame.get_index_in_parent() == 0, "window index in parent")
if MODE == "find":
    print(f"{failures} failure(s)")
    sys.exit(failures)


def walk(node, depth=0, out=None):
    out = [] if out is None else out
    out.append((depth, node))
    for i in range(node.get_child_count()):
        child = node.get_child_at_index(i)
        if child is not None:
            walk(child, depth + 1, out)
    return out


nodes = walk(frame)
for depth, node in nodes:
    print("  " * depth + f"- {node.get_role_name()} \"{node.get_name()}\"")


def find(role, name=None, attribute_id=None):
    for _, node in walk(frame):
        if node.get_role() != role:
            continue
        if name is not None and node.get_name() != name:
            continue
        if attribute_id is not None and node.get_attributes().get("id") != attribute_id:
            continue
        return node
    return None


button = find(Atspi.Role.PUSH_BUTTON, "OK")
check(button is not None, "push button OK")
check_box = find(Atspi.Role.CHECK_BOX, "Remember")
check(check_box is not None, "check box Remember")
name_box = find(Atspi.Role.TEXT, attribute_id="nameBox")
check(name_box is not None, "text nameBox")
status = find(Atspi.Role.LABEL, "Ready")
check(status is not None, "label Ready")
slider = find(Atspi.Role.SLIDER)
check(slider is not None, "slider")
color_list = find(Atspi.Role.LIST, attribute_id="colors")
check(color_list is not None, "list colors")
notes = find(Atspi.Role.TEXT, attribute_id="notes")
check(notes is not None, "multi-line text notes")
if None in (button, check_box, name_box, status, slider, color_list, notes):
    print(f"{failures} failure(s)")
    sys.exit(failures)

# Parents and indexes are consistent.
check(button.get_parent().get_name() == frame.get_name(), "button parent is the frame")
check(button.get_parent().get_child_at_index(button.get_index_in_parent()).get_name() == "OK", "index in parent")

# States and interfaces.
states = button.get_state_set()
check(states.contains(Atspi.StateType.ENABLED) and states.contains(Atspi.StateType.SENSITIVE), "button enabled")
check(states.contains(Atspi.StateType.FOCUSABLE) and states.contains(Atspi.StateType.SHOWING), "button focusable, showing")
check(name_box.get_state_set().contains(Atspi.StateType.EDITABLE), "text editable")
check(name_box.get_state_set().contains(Atspi.StateType.SINGLE_LINE), "text single line")
check(notes.get_state_set().contains(Atspi.StateType.MULTI_LINE), "notes multi line")
interfaces = name_box.get_interfaces()
check("Text" in interfaces and "EditableText" in interfaces and "Component" in interfaces, "text interfaces", str(interfaces))
check("Action" in button.get_interfaces(), "button has Action", str(button.get_interfaces()))

# Component: extents and hit test.
extents = Atspi.Component.get_extents(button, Atspi.CoordType.SCREEN)
check(extents.width > 0 and extents.height > 0, "button extents", f"{extents.x},{extents.y} {extents.width}x{extents.height}")
frame_extents = Atspi.Component.get_extents(frame, Atspi.CoordType.SCREEN)
check(frame_extents.width >= 480 and frame_extents.height >= 360, "frame extents", f"{frame_extents.width}x{frame_extents.height}")
hit = Atspi.Component.get_accessible_at_point(frame, extents.x + extents.width // 2, extents.y + extents.height // 2, Atspi.CoordType.SCREEN)
check(hit is not None and hit.get_name() == "OK", "hit test finds the button", hit.get_name() if hit else "None")
window_extents = Atspi.Component.get_extents(button, Atspi.CoordType.WINDOW)
check(window_extents.width == extents.width, "window coordinates")

# Action: press the button.
action_names = [Atspi.Action.get_action_name(button, i) for i in range(Atspi.Action.get_n_actions(button))]
check(action_names[:1] == ["click"], "button actions", str(action_names))
events.clear()
Atspi.Action.do_action(button, 0)
check(wait_for(lambda: status.get_name() == "Clicked 1"), "button pressed through Action", status.get_name())
check(wait_for(lambda: any(e[0] == "object:property-change:accessible-name" and e[3] == "Clicked 1" for e in events)),
      "name change event", str(events[-5:]))

# Toggle the check box.
events.clear()
Atspi.Action.do_action(check_box, 0)
check(wait_for(lambda: check_box.get_state_set().contains(Atspi.StateType.CHECKED)), "check box toggled")
check(wait_for(lambda: any(e[0] == "object:state-changed:checked" and e[1] == 1 for e in events)), "checked event", str(events[-5:]))

# The check box shows a label: the frame reports a new child.
check(wait_for(lambda: any(e[0] == "object:children-changed:add" and e[4] == "frame" for e in events)), "children changed event",
      str(events[-5:]))
check(wait_for(lambda: any(frame.get_child_at_index(i).get_name() == "Extra options" for i in range(frame.get_child_count()))),
      "new child read")

# Text.
text_length = Atspi.Text.get_character_count(name_box)
check(Atspi.Text.get_text(name_box, 0, -1) == "Ada Lovelace" and text_length == 12, "GetText", Atspi.Text.get_text(name_box, 0, -1))
word = Atspi.Text.get_string_at_offset(name_box, 5, Atspi.TextGranularity.WORD)
check((word.content, word.start_offset, word.end_offset) == ("Lovelace", 4, 12), "word at offset", str((word.content, word.start_offset, word.end_offset)))
char = Atspi.Text.get_text_at_offset(name_box, 0, Atspi.TextBoundaryType.CHAR)
check(char.content == "A", "char at offset")
line = Atspi.Text.get_string_at_offset(notes, 15, Atspi.TextGranularity.LINE)
check(line.content == "Second line", "line at offset", repr(line.content))

# Focus: move the focus to the button, then to the text box (the focus of the form at start), then move the caret.
events.clear()
check(Atspi.Component.grab_focus(button), "GrabFocus button")
check(wait_for(lambda: any(e[0] == "object:state-changed:focused" and e[1] == 1 and e[3] == "OK" for e in events)),
      "focus event of the button", str(events[-5:]))
check(wait_for(lambda: any(e[0] == "focus:" and e[3] == "OK" for e in events)), "focus: event", str(events[-5:]))
events.clear()
check(Atspi.Component.grab_focus(name_box), "GrabFocus")
check(wait_for(lambda: name_box.get_state_set().contains(Atspi.StateType.FOCUSED)), "text focused")
check(wait_for(lambda: any(e[0] == "object:state-changed:focused" and e[1] == 1 and e[4] == "text" for e in events)),
      "focus event", str(events[-5:]))
events.clear()
check(Atspi.Text.set_caret_offset(name_box, 3), "SetCaretOffset")
check(wait_for(lambda: Atspi.Text.get_caret_offset(name_box) == 3), "caret offset", str(Atspi.Text.get_caret_offset(name_box)))
check(wait_for(lambda: any(e[0] == "object:text-caret-moved" and e[1] == 3 for e in events)), "caret moved event", str(events[-5:]))
char_extents = Atspi.Text.get_character_extents(name_box, 0, Atspi.CoordType.SCREEN)
box_extents = Atspi.Component.get_extents(name_box, Atspi.CoordType.SCREEN)
check(char_extents.width > 0 and box_extents.x <= char_extents.x < box_extents.x + box_extents.width, "character extents",
      f"{char_extents.x},{char_extents.y} {char_extents.width}x{char_extents.height}")

# EditableText.
events.clear()
check(Atspi.EditableText.set_text_contents(name_box, "Grace Hopper"), "SetTextContents")
check(wait_for(lambda: Atspi.Text.get_text(name_box, 0, -1) == "Grace Hopper"), "text set", Atspi.Text.get_text(name_box, 0, -1))
check(wait_for(lambda: any(e[0] == "object:text-changed:insert" for e in events)), "text changed event", str(events[-5:]))
check(Atspi.EditableText.insert_text(name_box, 5, ",", 1), "InsertText")
check(wait_for(lambda: Atspi.Text.get_text(name_box, 0, -1) == "Grace, Hopper"), "text inserted", Atspi.Text.get_text(name_box, 0, -1))

# Value.
check(Atspi.Value.get_current_value(slider) == 4 and Atspi.Value.get_maximum_value(slider) == 10, "slider value", str(Atspi.Value.get_current_value(slider)))
Atspi.Value.set_current_value(slider, 7)
check(wait_for(lambda: Atspi.Value.get_current_value(slider) == 7), "slider set", str(Atspi.Value.get_current_value(slider)))

# Selection.
check(Atspi.Selection.get_n_selected_children(color_list) == 0, "nothing selected")
Atspi.Selection.select_child(color_list, 1)
check(wait_for(lambda: Atspi.Selection.is_child_selected(color_list, 1)), "list item selected")
selected = Atspi.Selection.get_selected_child(color_list, 0)
check(selected is not None and selected.get_name() == "Green", "selected child", selected.get_name() if selected else "None")

# Table: the grid's shape, a cell with its position and column header (Orca's table navigation).
grid = find(Atspi.Role.TABLE, attribute_id="people")
check(grid is not None, "table people")
if grid is not None:
    check("Table" in grid.get_interfaces(), "table has Table", str(grid.get_interfaces()))
    check(Atspi.Table.get_n_rows(grid) == 2 and Atspi.Table.get_n_columns(grid) == 2, "table size",
          f"{Atspi.Table.get_n_rows(grid)}x{Atspi.Table.get_n_columns(grid)}")
    cell = Atspi.Table.get_accessible_at(grid, 1, 0)
    check(cell is not None and cell.get_role() == Atspi.Role.TABLE_CELL, "cell (1, 0)", cell.get_role_name() if cell else "None")
    if cell is not None:
        value = Atspi.Text.get_text(cell, 0, -1) if "Text" in cell.get_interfaces() else ""
        check("TableCell" in cell.get_interfaces(), "cell has TableCell", str(cell.get_interfaces()))
        position = Atspi.TableCell.get_position(cell)
        check(tuple(position)[-2:] == (1, 0), "cell position", str(position))
        headers = Atspi.TableCell.get_column_header_cells(cell)
        check(len(headers) == 1 and headers[0].get_name() == "Name", "cell column header", str([h.get_name() for h in headers]))
    header = Atspi.Table.get_column_header(grid, 1)
    check(header is not None and header.get_name() == "City", "column header 1", header.get_name() if header else "None")

# The edit field of a combo box has the Text interface (word reading, caret).
combo = find(Atspi.Role.COMBO_BOX, attribute_id="fruit")
check(combo is not None, "combo box fruit")
if combo is not None:
    edit = next((n for _, n in walk(combo) if n is not combo and "Text" in n.get_interfaces()), None)
    check(edit is not None, "combo box edit field with Text")
    if edit is not None:
        check(Atspi.Text.get_text(edit, 0, -1) == "Apple pie", "combo edit text", Atspi.Text.get_text(edit, 0, -1))
        word = Atspi.Text.get_string_at_offset(edit, 7, Atspi.TextGranularity.WORD)
        check(word.content.strip() == "pie", "combo edit word at offset", repr(word.content))
        check(Atspi.Text.set_caret_offset(edit, 6), "combo edit SetCaretOffset")
        check(wait_for(lambda: Atspi.Text.get_caret_offset(edit) == 6), "combo edit caret", str(Atspi.Text.get_caret_offset(edit)))

# Text attributes: the defaults of a text box, the runs of a rich text box (Orca's font and color announcements).
defaults = Atspi.Text.get_default_attributes(name_box)
check(defaults.get("family-name", "") != "" and defaults.get("weight") == "400", "text box default attributes", str(defaults))
rich = find(Atspi.Role.TEXT, attribute_id="rich")
check(rich is not None, "rich text rich")
if rich is not None:
    attrs, start, end = Atspi.Text.get_text_attributes(rich, 7)
    check(attrs.get("weight") == "700" and (start, end) == (6, 10), "bold run attributes", f"{attrs} {start}-{end}")
    attrs, start, end = Atspi.Text.get_text_attributes(rich, 12)
    check(attrs.get("fg-color") == "255,0,0" and (start, end) == (11, 14), "red run attributes", f"{attrs} {start}-{end}")
    run, start, end = Atspi.Text.get_attribute_run(rich, 1, False)
    check("weight" not in run and (start, end) == (0, 6), "plain run without the defaults", f"{run} {start}-{end}")
    check(Atspi.Text.get_text_attribute_value(rich, 8, "weight") == "700", "attribute value", Atspi.Text.get_text_attribute_value(rich, 8, "weight"))

# Offsets are characters (code points): the emoji is one character.
emoji = find(Atspi.Role.TEXT, attribute_id="emoji")
check(emoji is not None, "text emoji")
if emoji is not None:
    check(Atspi.Text.get_character_count(emoji) == 9, "character count in code points", str(Atspi.Text.get_character_count(emoji)))
    check(Atspi.Text.get_text(emoji, 2, 3) == "b", "text by character offsets", repr(Atspi.Text.get_text(emoji, 2, 3)))
    ch = Atspi.Text.get_string_at_offset(emoji, 1, Atspi.TextGranularity.CHAR)
    check(ch.content == "\U0001F600" and (ch.start_offset, ch.end_offset) == (1, 2), "the emoji is one character", f"{ch.content!r} {ch.start_offset}-{ch.end_offset}")
    word = Atspi.Text.get_string_at_offset(emoji, 6, Atspi.TextGranularity.WORD)
    check(word.content == "smile" and word.start_offset == 4, "word after the emoji", f"{word.content!r} {word.start_offset}")
    check(Atspi.Text.set_caret_offset(emoji, 3), "SetCaretOffset after the emoji")
    check(wait_for(lambda: Atspi.Text.get_caret_offset(emoji) == 3), "caret offset after the emoji", str(Atspi.Text.get_caret_offset(emoji)))

# Relations: the label before the text box labels it; the radio buttons of a group box are members of the group; a
# combo box controls its list. Containers: a named group box is a panel, an unnamed layout panel a filler.
def related(node, relation_type):
    out = []
    for relation in node.get_relation_set():
        if relation.get_relation_type() == relation_type:
            out.extend(relation.get_target(i) for i in range(relation.get_n_targets()))
    return out


labels = related(name_box, Atspi.RelationType.LABELLED_BY)
check(len(labels) == 1 and labels[0].get_name() == "Name:" and labels[0].get_role() == Atspi.Role.LABEL, "text labelled by its label",
      str([l.get_name() for l in labels]))
if labels:
    check([t.get_attributes().get("id") for t in related(labels[0], Atspi.RelationType.LABEL_FOR)] == ["nameBox"], "label for the text")
small = find(Atspi.Role.RADIO_BUTTON, "Small")
check(small is not None and sorted(t.get_name() for t in related(small, Atspi.RelationType.MEMBER_OF)) == ["Large", "Small"],
      "radio button member of its group", str([t.get_name() for t in related(small, Atspi.RelationType.MEMBER_OF)] if small else None))
if combo is not None:
    controlled = related(combo, Atspi.RelationType.CONTROLLER_FOR)
    check(len(controlled) == 1 and controlled[0].get_role() == Atspi.Role.LIST, "combo box controller for its list", str(controlled))
group = find(Atspi.Role.PANEL, "Size")
check(group is not None and group.get_child_count() == 2, "group box is a named panel")
filler = find(Atspi.Role.FILLER, attribute_id="layout")
check(filler is not None and filler.get_child_at_index(0).get_name() == "Inside", "unnamed panel is a filler")
check(find(Atspi.Role.PANEL, attribute_id="layout") is None, "no unnamed panel")

# Tables: a ListView in details view is a table of sub-item cells; rows are selected through the Table interface; a
# large grid exposes the rows around its view and realizes the others on demand.
files = find(Atspi.Role.TABLE, attribute_id="files")
check(files is not None, "details list view is a table")
if files is not None:
    check(Atspi.Table.get_n_rows(files) == 2 and Atspi.Table.get_n_columns(files) == 2, "list view table size",
          f"{Atspi.Table.get_n_rows(files)}x{Atspi.Table.get_n_columns(files)}")
    size_cell = Atspi.Table.get_accessible_at(files, 1, 1)
    check(size_cell is not None and size_cell.get_name() == "2 KB", "list view cell", size_cell.get_name() if size_cell else "None")
    header = Atspi.Table.get_column_header(files, 1)
    check(header is not None and header.get_name() == "Size", "list view column header", header.get_name() if header else "None")
    check(Atspi.Table.add_row_selection(files, 1), "AddRowSelection")
    check(wait_for(lambda: Atspi.Table.is_row_selected(files, 1)), "row selected", str(Atspi.Table.get_selected_rows(files)))
if grid is not None:
    check(Atspi.Table.add_row_selection(grid, 0), "grid AddRowSelection")
    check(wait_for(lambda: list(Atspi.Table.get_selected_rows(grid)) == [0]), "grid row selected", str(Atspi.Table.get_selected_rows(grid)))
big = find(Atspi.Role.TABLE, attribute_id="big")
check(big is not None, "large grid")
if big is not None:
    check(Atspi.Table.get_n_rows(big) == 1000 and big.get_child_count() < 200, "large grid virtualized",
          f"{Atspi.Table.get_n_rows(big)} rows, {big.get_child_count()} children")
    far = Atspi.Table.get_accessible_at(big, 900, 0)
    check(far is not None and tuple(Atspi.TableCell.get_position(far))[-2:] == (900, 0), "large grid realizes a far row",
          f"{far.get_name()} {Atspi.TableCell.get_position(far)}" if far else "None")

print(f"{failures} failure(s)")
sys.exit(failures)
