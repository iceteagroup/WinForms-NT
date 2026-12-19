#!/usr/bin/env bash
# The end-to-end test of the MCP of WinForms-NT (docs/MCP.md): samples/AllControls on the headless platform, driven
# through "winforms-nt mcp", from the command line and as the stdio MCP server:
#
#   1. the command line: help, tools, schema, errors and exit codes, argument parsing (positional, rest of the line,
#      --option, flags, @file, --json);
#   2. apps_launch (headless), apps_list, app_info, windows_list, tree, find, props_get/set, invoke (click, select,
#      menu), keyboard, mouse (click, wheel, drag), screenshot, display (scale, screens, theme), exceptions, logs,
#      wait (ready, idle, property, exit), run (a script file, a script, steps);
#   3. modal dialogs: a click that opens a dialog answers with "modal", the next calls (tree, screenshot, a click on
#      its button) run inside its loop; a dialog opened from inside a dialog;
#   4. several instances (name#2), apps_restart, apps_terminate; applications started by themselves
#      (WINFORMS_NT_MCP=1) before and after winforms-nt mcp; a read-only application;
#   5. the stdio MCP server: initialize, tools/list, tools/call (apps_list, screenshot as image content, an error).
#
#   tests/mcp/run.sh
#
# A private registry directory (WINFORMS_NT_MCP_DIR) is used; every application started is ended at the end.
# Screenshots and logs: artifacts/mcp/results. Exit code: 0 when everything passed.
set -uo pipefail
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
results="$root/artifacts/mcp/results"
refpacks="${REFPACKS:-$root/artifacts/refpacks}"
rm -rf "$results"
mkdir -p "$results"

failures=0
passed=0
ok() {
  echo "ok: $*"
  passed=$((passed + 1))
}
fail() {
  echo "FAILED: $*"
  failures=$((failures + 1))
}

echo "== build"
"$root/tools/binary-compat/fetch-refpacks.sh" "$refpacks" > "$results/refpacks.log" 2>&1 || { cat "$results/refpacks.log"; exit 1; }
if ! dotnet build "$root/tools/winforms-nt/winforms-nt.csproj" -c Debug -p:RefPacks="$refpacks/" -v q -clp:NoSummary > "$results/runner.build.log" 2>&1; then
  grep -E ": error " "$results/runner.build.log" | sort -u | head -20
  exit 1
fi
if ! dotnet build "$root/samples/AllControls/AllControls.csproj" -c Debug -v q -clp:NoSummary > "$results/sample.build.log" 2>&1; then
  grep -E ": error " "$results/sample.build.log" | sort -u | head -20
  exit 1
fi
launcher="$root/tools/winforms-nt/bin/Debug/winforms-nt.dll"
app="$root/samples/AllControls/bin/Debug/net10.0/AllControls.dll"

WINFORMS_NT_MCP_DIR="$(mktemp -d)"
export WINFORMS_NT_MCP_DIR
unset WINFORMS_NT_MCP WINFORMS_NT_PLATFORM WINFORMS_NT_MCP_READONLY
started=()
cleanup() {
  for pid in "${started[@]}"; do
    kill "$pid" 2> /dev/null
  done

  # Whatever the registry still lists (launched by the tests through winforms-nt mcp).
  for entry in "$WINFORMS_NT_MCP_DIR"/*.json; do
    [ -f "$entry" ] || continue
    pid="$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1])).get("pid", ""))' "$entry" 2> /dev/null)"
    [ -n "$pid" ] && kill "$pid" 2> /dev/null
  done

  rm -rf "$WINFORMS_NT_MCP_DIR"
}
trap cleanup EXIT

mcp() {
  dotnet "$launcher" mcp "$@"
}

# check <name> <python condition on d, the JSON result> <arguments of winforms-nt mcp...>: the command succeeds and
# its JSON result (--raw) satisfies the condition. The output is kept in $out.
out=""
check() {
  local name="$1" condition="$2"
  shift 2
  out="$(timeout 120 dotnet "$launcher" mcp "$@" --raw 2>&1)"
  local code=$?
  if [ $code -ne 0 ]; then
    fail "$name (exit code $code): $(echo "$out" | head -5)"
    return 1
  fi

  if python3 -c 'import json,sys; d=json.loads(sys.argv[1]); sys.exit(0 if eval(sys.argv[2]) else 1)' "$out" "$condition" 2> "$results/check.err"; then
    ok "$name"
    return 0
  fi

  fail "$name: $condition is false for $(echo "$out" | head -c 600) $(tail -1 "$results/check.err")"
  return 1
}

# refuse <name> <exit code> <text in the error> <arguments...>: the command fails with that exit code and message.
refuse() {
  local name="$1" expected="$2" text="$3"
  shift 3
  out="$(timeout 120 dotnet "$launcher" mcp "$@" 2>&1)"
  local code=$?
  if [ $code -eq "$expected" ] && [[ "$out" == *"$text"* ]]; then
    ok "$name"
  else
    fail "$name: exit code $code (expected $expected), output: $(echo "$out" | head -3) (expected to contain '$text')"
  fi
}

# value <python expression on d>: a value of the last JSON result.
value() {
  python3 -c 'import json,sys; d=json.loads(sys.argv[1]); print(eval(sys.argv[2]))' "$out" "$1"
}

# png <file> <python condition on w, h>: a PNG file of that size.
png() {
  local name="$1" file="$2" condition="$3"
  if python3 - "$file" "$condition" << 'EOF'
import struct, sys
data = open(sys.argv[1], "rb").read(32)
assert data[:8] == b"\x89PNG\r\n\x1a\n", "not a PNG"
w, h = struct.unpack(">II", data[16:24])
sys.exit(0 if eval(sys.argv[2]) else 1)
EOF
  then
    ok "$name"
  else
    fail "$name: $file is not a PNG with $condition"
  fi
}

echo "== command line"
if mcp help | grep -q "winforms-nt mcp <tool>" && mcp tools | grep -q "screenshot" && mcp help set | grep -q -- "--value"; then
  ok "help, tools, help <tool>"
else
  fail "help, tools, help <tool>"
fi

if mcp schema | python3 -c 'import json,sys; t=json.load(sys.stdin); sys.exit(0 if len(t) >= 20 and all(x["inputSchema"]["type"] == "object" for x in t) else 1)'; then
  ok "schema"
else
  fail "schema"
fi

refuse "unknown command: exit code 2" 2 "unknown command" frobnicate
refuse "a required argument missing: exit code 2" 2 "target is needed" props-get
refuse "an unknown option: exit code 2" 2 "unknown option --nope" tree --nope 1
refuse "no application: exit code 6" 6 "no WinForms-NT application" app-info
check "list without applications" 'd["apps"] == []' list

echo "== launch"
check "launch App.dll headless" 'd["app"] == "AC" and d["platform"] == "Headless" and d["forms"][0]["name"] == "AllControlsMain"' \
  launch "$app" --platform headless --name AC
check "list" 'len(d["apps"]) == 1 and d["apps"][0]["state"] == "responsive" and d["apps"][0]["forms"] == 1' list
check "app-info" 'd["platform"] == "Headless" and d["name"] == "AC" and d["screens"][0]["primary"] and d["idle"] in (True, False)' app-info
check "windows" 'len(d["windows"]) == 1 and d["windows"][0]["kind"] == "form" and d["windows"][0]["active"]' windows
check "tree --depth 3" 'd["tree"][0]["type"] == "MainForm" and any("children_omitted" in c or "children" in c for c in d["tree"][0]["children"])' tree --depth 3
check "tree of a control, properties" 'd["tree"][0]["SelectedIndex"] == 0' tree MainTabs --depth 1 --properties SelectedIndex

echo "== find, get, set"
check "find by name" 'd["count"] == 1 and d["matches"][0]["name"] == "CounterButton" and d["matches"][0]["visible"]' find CounterButton
counter_id="$(value 'd["matches"][0]["id"]')"
check "find by #id" 'd["matches"][0]["name"] == "CounterButton"' find "#$counter_id"
check "find by text" 'd["matches"][0]["id"] == "'"$counter_id"'"' find Click me
check "find by path" 'd["matches"][0]["id"] == "'"$counter_id"'"' find "AllControlsMain/MainTabs/CounterButton"
check "find type: --all" 'd["count"] > 5 and all(m["type"] in ("Button",) for m in d["matches"])' find type:Button --all
check "get" 'd["values"]["Text"]["value"] == "Click me"' get CounterButton Text
check "get --paths" 'd["values"]["Size"]["value"]["width"] > 0 and d["values"]["Enabled"]["value"] is True' get CounterButton --paths Size,Enabled
check "set a color by name" 'd["value"] == "Red"' set CounterButton BackColor Red
check "set the rest of the line" 'd["value"] == "Around the Corner"' set CounterButton Text Around the Corner
check "set a number (JSON)" 'd["value"] == 60' set VolumeTrack Value 60
check "set a structure (JSON object)" 'd["value"] == {"width": 400, "height": 300}' set AllControlsMain MinimumSize '{"width": 400, "height": 300}'
check "set a structure member" 'd["value"] == 310' set AllControlsMain MinimumSize.Height 310
check "the structure was written back" 'd["values"]["MinimumSize"]["value"] == {"width": 400, "height": 310}' get AllControlsMain MinimumSize
echo "Read from a file" > "$results/value.txt"
check "set @file" 'd["value"].strip() == "Read from a file"' set CounterButton Text "@$results/value.txt"
check "--json" 'd["values"]["Text"]["value"].strip() == "Read from a file"' get --json '{"target": "CounterButton", "path": "Text"}'
refuse "set a value of the wrong type" 1 "is not a Int32" set VolumeTrack Value abc

echo "== invoke, keyboard, mouse"
check "invoke click" 'd["done"] == "click"' invoke CounterButton click
check "the click counted" 'd["values"]["Text"]["value"] == "Clicked 1 time"' get CounterButton Text
check "mouse click" 'd["done"] == "click" and d["window"]' mouse click CounterButton
check "the mouse click counted" 'd["values"]["Text"]["value"] == "Clicked 2 times"' get CounterButton Text
check "mouse click with modifiers, at a point" 'd["done"] == "click" and d["at"]["x"] > 0' mouse click CounterButton --x 3 --y -3 --modifiers Control+Shift
check "mouse wheel" 'd["done"] == "wheel"' mouse wheel VolumeTrack --delta 120
check "the wheel moved the track bar" 'd["values"]["Value"]["value"] != 60' get VolumeTrack Value
before="$(value 'd["values"]["Value"]["value"]')"
check "mouse drag" 'd["done"] == "drag"' mouse drag VolumeTrack --x 5 --to-x -5 --to-y 10
check "the drag moved the track bar" 'd["values"]["Value"]["value"] != '"$before" get VolumeTrack Value
check "mouse move in screen coordinates" 'd["screen"] == {"x": 600, "y": 400}' mouse move --screen --x 600 --y 400
check "invoke select a tab by text" 'd["done"] == "select"' invoke MainTabs select Text
check "the tab is selected" 'd["values"]["SelectedIndex"]["value"] == 1' get MainTabs SelectedIndex
check "keyboard text into a text box" '"FindBox" in str(d["focused"])' keyboard --target FindBox --text "Hello World"
check "the text was typed" 'd["values"]["Text"]["value"] == "Hello World"' get FindBox Text
check "keyboard Control+A" 'd["done"] == ["A, Control"]' keyboard Control+A
check "everything is selected" 'd["values"]["SelectionLength"]["value"] == 11' get FindBox SelectionLength
check "keyboard a sequence" 'len(d["done"]) == 2' keyboard "Delete x"
check "the sequence was typed" 'd["values"]["Text"]["value"] == "x"' get FindBox Text
check "invoke a method with arguments" 'd["done"] == "AppendText"' invoke FindBox AppendText --args '["abc"]'
check "invoke select an index" 'd["done"] == "select"' invoke MainTabs select 0

echo "== screenshots and displays"
check "screenshot -o" 'd["width"] > 1000 and d["path"].endswith("all.png")' screenshot -o "$results/all.png"
png "screenshot is a PNG of its size" "$results/all.png" "w == $(value 'd["width"]') and h == $(value 'd["height"]')"
check "screenshot of a control" 'd["width"] > 10' screenshot CounterButton -o "$results/counter.png"
shot_size="$(value '(d["width"], d["height"])')"
check "the control's size" "(d['values']['Size']['value']['width'], d['values']['Size']['value']['height']) == $shot_size" get CounterButton Size
check "screenshot --max-size" 'd["width"] <= 300 and d["height"] <= 300' screenshot --max-size 300 -o "$results/small.png"
refuse "screenshot --source screen on headless" 1 "cannot read the screen back" screenshot --source screen -o "$results/none.png"
check "display --scale" 'd["window_scale"] == 1.5 and "scale" in d["changed"]' display --scale 1.5
check "screenshot at scale 1.5" "(d['width'], d['height']) == tuple(round(v * 1.5) for v in $shot_size)" screenshot CounterButton -o "$results/counter-1.5.png"
check "display --scale 1" 'd["window_scale"] == 1' display --scale 1
check "display --screens" 'len(d["screens"]) == 2 and d["screens"][1]["scale"] == 2' display --screens '[{"width": 1600, "height": 900}, {"x": 1600, "width": 1920, "height": 1080, "scale": 2}]'
check "display --width --height" 'd["screens"][0]["bounds"]["width"] == 1920' display --width 1920 --height 1080
check "display --theme" 'd["theme"] == "windows11-dark"' display --theme windows11-dark
check "display --color-mode" '"color_mode" in d["changed"]' display --color-mode light
check "display --theme back" 'd["theme"] == "windows11-light"' display --theme windows11-light

echo "== wait, exceptions, logs"
check "wait ready" 'd["condition"] == "ready"' wait ready
check "wait idle" 'd["condition"] == "idle"' wait idle --timeout 10000
check "wait property" 'd["condition"] == "property"' wait property --target CounterButton --path Text --value "Clicked 3 times" --timeout 3000
refuse "wait property times out with the value" 1 "is 'Clicked 3 times', expected 'nope'" wait property --target CounterButton --path Text --value nope --timeout 500
check "wait form" 'd["condition"] == "form"' wait form --target AllControlsMain --timeout 2000
check "exceptions" 'isinstance(d["exceptions"], list)' exceptions
check "logs" 'isinstance(d["lines"], list)' logs --lines 20

echo "== run"
cat > "$results/steps.script" << EOF
# a script in the language of winforms-nt run --script
select MainTabs 0
click CounterButton
expect CounterButton Text Clicked 4 times
print CounterButton Text
set FindBox Typed by a script
shot $results/run.png
menu Help > About
click OK
expect-form AllControlsMain
EOF
check "run a script file" 'd["failed"] == 0 and d["steps"] == 9 and d["results"][3]["message"] == "CounterButton.Text = Clicked 4 times"' run "$results/steps.script"
png "run: the shot" "$results/run.png" "w > 1000"
refuse "run: a failed step, exit code 3" 3 "1 FAILED of 1 steps" run --script "expect CounterButton Text nope"
check "run steps" 'd["failed"] == 0 and d["results"][0]["ok"] and d["results"][1]["result"]["values"]["Text"]["value"] == "Clicked 4 times" and d["results"][2]["result"]["done"] == "click"' \
  run --steps '[{"tool": "props_set", "args": {"target": "FindBox", "path": "Text", "value": "x"}}, {"tool": "props_get", "args": {"target": "CounterButton"}}, {"tool": "invoke", "args": {"target": "CounterButton", "action": "click"}}]'
refuse "run steps: a failed step, exit code 3" 3 "1 FAILED of 1 steps" run --steps '[{"tool": "invoke", "args": {"target": "nobody", "action": "click"}}]'

echo "== data"
check "data: a tab with lists" 'd["done"] == "select"' invoke MainTabs select "Lists & Combos"
check "data: a list box, paged" 'd["kind"] == "ListBox" and d["count"] == 5000 and len(d["rows"]) == 3 and d["more"]' data PeopleList --limit 3
check "data: a checked list box with its check states" 'd["rows"][2][2] == "Indeterminate"' data DepartmentChecks --limit 3
check "data: a tab with a list view" 'd["done"] == "select"' invoke MainTabs select ListView
check "data: a list view, its columns and sub-items" 'd["kind"] == "list-view" and d["columns"][0]["name"] == "Name" and len(d["rows"][0]) == len(d["columns"])' data FilesView --limit 2
check "data: a tab with a repeater" 'd["done"] == "select"' invoke MainTabs select DataRepeater
check "data: a data repeater, its rows and the items on screen" 'd["kind"] == "repeater" and d["count"] == 5000 and d["displayed"][0]["current"] and "FirstBox" in d["displayed"][0]["controls"]' data PeopleRepeater --limit 2 --columns FirstName,LastName
refuse "data: not a data control" 1 "give their data" data AllControlsMain

echo "== actions"
check "actions: a tab with lists" 'd["done"] == "select"' invoke MainTabs select "Lists & Combos"
check "actions: those of a list box" '{"select_items", "click_item", "select"} <= {a["name"] for a in d["actions"] if a["from"] == "control"} and "allowed" in d["public_methods"]' actions PeopleList
check "actions: several items selected" 'd["selected"] == [1, 3]' invoke PeopleList select_items --arguments '{"items": [1, 3]}'
check "actions: a real click on an item, by its text" 'd["done"] == "click_item"' invoke PeopleList click_item "Kenji Murphy #0003"
check "actions: the click selected it" 'd["values"]["SelectedIndex"]["value"] == 2' get PeopleList SelectedIndex
check "actions: a checked list box item" 'd["state"] == "Checked"' invoke DepartmentChecks check --arguments '{"item": "Sales"}'
check "actions: a tab header clicked" 'd["done"] == "click_tab"' invoke MainTabs click_tab Trees
check "actions: the tab is selected" 'd["values"]["SelectedTab.Text"]["value"] == "Trees"' get MainTabs SelectedTab.Text
check "actions: a node clicked by its path" 'd["done"] == "click_node"' invoke FolderTree click_node 1
refuse "actions: an unknown action" 1 "unknown action" invoke PeopleList no_such_action

echo "== modal dialogs"
check "a menu item opens a message box: modal, with its caption, text, icon and buttons" 'd["modal"]["type"] == "NTMessageBoxForm" and d["modal"]["message_box"]["caption"] == "About" and len(d["modal"]["message_box"]["text"]) > 0 and d["modal"]["message_box"]["icon"] == "Information" and [b["text"] for b in d["modal"]["message_box"]["buttons"]] == ["OK"] and d["modal"]["message_box"]["buttons"][0]["default"]' invoke --action menu --value "Help > About"
check "windows: the dialog" 'len(d["windows"]) == 2 and d["windows"][1]["kind"] == "dialog" and d["windows"][1]["modal"]' windows
dialog_id="$(value 'd["windows"][1]["id"]')"
check "tree of the dialog" 'any(c["type"] == "Button" and c["text"] == "OK" for c in d["tree"][0]["children"])' tree "#$dialog_id"
check "screenshot of the dialog" 'd["width"] > 100' screenshot "#$dialog_id" -o "$results/about.png"
check "click its OK" 'd["done"] == "click" and d["target"]["text"] == "OK"' invoke OK click
check "the dialog closed" 'len(d["windows"]) == 1' windows
check "a tab of dialogs" 'd["done"] == "select"' invoke MainTabs select "Dialogs & Components"
check "a button opens a modal form: modal" 'd["modal"]["type"] == "ContactDialog"' invoke ShowContact click
check "type into the dialog" 'd["done"] == ["x"]' keyboard --target NameBox --text x
check "a dialog over the dialog: modal" 'd["modal"]["type"] == "NTMessageBoxForm"' invoke --action menu --value "Help > About"
check "windows: two dialogs" '[w["kind"] for w in d["windows"]] == ["form", "dialog", "dialog"]' windows
check "click the inner dialog's OK" 'd["done"] == "click"' invoke OK click
check "the first dialog is still up" '[w["type"] for w in d["windows"]] == ["MainForm", "ContactDialog"]' windows
check "close the first dialog" 'd["done"] == "close"' invoke type:ContactDialog close
check "no dialog is left" 'len(d["windows"]) == 1' windows
check "the application is responsive after the dialogs" 'len(d["forms"]) == 1 and d["forms"][0]["name"] == "AllControlsMain"' app-info

echo "== instances, restart, applications started by themselves"
check "a second instance" 'd["app"] == "AC#2"' launch "$app" --platform headless --name AC
pid2="$(value 'd["pid"]')"
check "list: AC and AC#2" '[a["app"] for a in d["apps"]] == ["AC", "AC#2"]' list
refuse "no --app with two applications" 1 "2 applications are running" app-info
check "--app name#2" 'd["pid"] == '"$pid2" app-info --app "AC#2"
check "--app pid" 'd["pid"] == '"$pid2" app-info --app "$pid2"
check "terminate AC#2" 'd["ended"] == "exit"' terminate --app "AC#2"
check "restart" 'd["restarted"] == "AC" and d["forms"][0]["name"] == "AllControlsMain"' restart --app AC
check "the restarted application answers" 'd["values"]["Text"]["value"] == "Click me"' get CounterButton Text --app AC

WINFORMS_NT_MCP=Before WINFORMS_NT_PLATFORM=headless WINFORMS_NT_MCP_READONLY=1 dotnet "$app" > "$results/before.log" 2>&1 &
started+=($!)
disown $!
check "an application started by itself, before" 'd["app"] == "Before"' apps-wait Before --timeout 60000
check "wait ready on it" 'd["condition"] == "ready"' wait ready --app Before --timeout 30000
check "it is read-only" 'd["readonly"] is True' app-info --app Before
refuse "read-only: set is refused" 1 "read-only" set CounterButton Text x --app Before
check "read-only: get works" 'd["values"]["Text"]["value"] == "Click me"' get CounterButton Text --app Before

(sleep 3; WINFORMS_NT_MCP=After WINFORMS_NT_PLATFORM=headless dotnet "$app" > "$results/after.log" 2>&1) &
started+=($!)
disown $!
check "an application started by itself, after" 'd["app"] == "After"' apps-wait After --timeout 60000
check "list: three applications" 'sorted(a["app"] for a in d["apps"]) == ["AC", "After", "Before"]' list
check "terminate After" 'd["ended"] == "exit"' terminate --app After
refuse "wait exit of a running application" 1 "still running" wait exit --app Before --timeout 300
check "terminate --force" 'd["ended"] == "killed"' terminate --app Before --force

echo "== the stdio MCP server"
if python3 - "$launcher" "$results" > "$results/stdio.log" 2>&1 << 'EOF'
import json, subprocess, sys
launcher, results = sys.argv[1], sys.argv[2]
server = subprocess.Popen(["dotnet", launcher, "mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
def send(message):
    server.stdin.write(json.dumps(message) + "\n")
    server.stdin.flush()
def answer(id):
    while True:
        line = server.stdout.readline()
        assert line, "the server ended"
        message = json.loads(line)
        if message.get("id") == id:
            return message
def call(id, name, arguments):
    send({"jsonrpc": "2.0", "id": id, "method": "tools/call", "params": {"name": name, "arguments": arguments}})
    return answer(id)["result"]
send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "run.sh", "version": "1"}}})
init = answer(1)["result"]
assert init["protocolVersion"] == "2025-06-18" and init["serverInfo"]["name"] == "winforms-nt" and "tools" in init["capabilities"], init
print("ok: initialize")
send({"jsonrpc": "2.0", "method": "notifications/initialized"})
send({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
tools = answer(2)["result"]["tools"]
names = [t["name"] for t in tools]
assert {"apps_list", "apps_launch", "screenshot", "invoke", "run"} <= set(names), names
assert all(t["inputSchema"]["type"] == "object" and "description" in t for t in tools)
print(f"ok: tools/list ({len(tools)} tools)")
apps = call(3, "apps_list", {})
assert not apps.get("isError") and apps["content"][0]["type"] == "text", apps
listed = json.loads(apps["content"][0]["text"])
assert [a["app"] for a in listed["apps"]] == ["AC"], listed
print("ok: tools/call apps_list")
shot = call(4, "screenshot", {"app": "AC", "max_size": 400})
kinds = [c["type"] for c in shot["content"]]
assert kinds == ["text", "image"] and shot["content"][1]["mimeType"] == "image/png", kinds
import base64
png = base64.b64decode(shot["content"][1]["data"])
assert png[:8] == b"\x89PNG\r\n\x1a\n"
print("ok: tools/call screenshot (an image content item)")
error = call(5, "props_get", {"target": "nothing-here"})
assert error["isError"] and "nothing-here" in error["content"][0]["text"], error
print("ok: tools/call with an error (isError)")
modal = call(6, "invoke", {"action": "menu", "value": "Help > About"})
assert json.loads(modal["content"][0]["text"])["modal"]["text"] == "About", modal
closed = call(7, "invoke", {"target": "OK", "action": "click"})
assert not closed.get("isError"), closed
print("ok: tools/call a modal dialog and its button")
send({"jsonrpc": "2.0", "id": 8, "method": "no/such/method"})
assert answer(8)["error"]["code"] == -32601
send({"jsonrpc": "2.0", "id": 9, "method": "ping"})
assert answer(9)["result"] == {}
print("ok: unknown method, ping")
server.stdin.close()
assert server.wait(timeout=30) == 0
print("ok: the server ends with its input")
EOF
then
  grep "^ok" "$results/stdio.log" | while read -r line; do echo "$line (stdio)"; done
  passed=$((passed + $(grep -c "^ok" "$results/stdio.log")))
else
  grep "^ok" "$results/stdio.log"
  fail "stdio MCP server: $(tail -3 "$results/stdio.log")"
fi

echo "== a server attached to one application (an assistant started by the application, with its pid)"
# The application starts, then the assistant's server with its pid at once: the first call waits for it to register.
WINFORMS_NT_MCP=Pinned WINFORMS_NT_PLATFORM=headless dotnet "$app" > "$results/pinned.log" 2>&1 &
pinned_pid=$!
started+=($pinned_pid)
disown $pinned_pid
if python3 - "$launcher" "$pinned_pid" > "$results/pinned-server.log" 2>&1 << 'EOF'
import json, subprocess, sys
launcher, pid = sys.argv[1], sys.argv[2]
server = subprocess.Popen(["dotnet", launcher, "mcp", "--app", pid], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
n = 0
def request(method, params):
    global n
    n += 1
    server.stdin.write(json.dumps({"jsonrpc": "2.0", "id": n, "method": method, "params": params}) + "\n")
    server.stdin.flush()
    while True:
        message = json.loads(server.stdout.readline())
        if message.get("id") == n:
            return message
def call(name, arguments):
    result = request("tools/call", {"name": name, "arguments": arguments})["result"]
    return result.get("isError", False), result["content"][0]["text"]
init = request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "run.sh", "version": "1"}})["result"]
assert pid in init["instructions"], init["instructions"]
tools = request("tools/list", {})["result"]["tools"]
assert not any(t["name"].startswith("apps_") for t in tools) and not any("app" in t["inputSchema"]["properties"] for t in tools), [t["name"] for t in tools]
print("ok: attached: no tools that manage applications, no app argument")
error, text = call("app_info", {})
assert not error and json.loads(text)["pid"] == int(pid) and json.loads(text)["name"] == "Pinned", text
print("ok: the first call waits for the application to register")
error, text = call("windows_list", {})
assert not error and json.loads(text)["windows"][0]["kind"] == "form", text
print("ok: the tools act on it without an app argument")
error, text = call("app_info", {"app": "AC"})
assert error and "attached to" in text, text
error, text = call("apps_list", {})
assert error and "not available" in text, text
print("ok: another application and apps_list are refused")
server.stdin.close()
assert server.wait(timeout=30) == 0
EOF
then
  grep "^ok" "$results/pinned-server.log"
  passed=$((passed + $(grep -c "^ok" "$results/pinned-server.log")))
else
  grep "^ok" "$results/pinned-server.log"
  fail "attached server: $(tail -3 "$results/pinned-server.log")"
fi

# Ended by a signal: the exit record is written; the attached server says so, and the record still answers.
kill -TERM "$pinned_pid" 2> /dev/null
sleep 2
check "a terminated application leaves its exit record" '"ended" in d and d["exit_code"] == 143' exceptions --app Pinned
WINFORMS_NT_MCP_APP="$pinned_pid" refuse "WINFORMS_NT_MCP_APP: an application that ended" 6 "ended at" app-info
check "the CLI without WINFORMS_NT_MCP_APP: the one application left" 'd["name"] == "AC"' app-info

echo "== the end"
check "terminate" 'd["ended"] == "exit"' terminate
check "list: none, the ended ones recorded" 'd["apps"] == [] and len(d["recently_ended"]) >= 1' list
check "exceptions of an application that ended" '"ended" in d and isinstance(d["exceptions"], list)' exceptions --app AC

echo
if [ $failures -eq 0 ]; then
  echo "All $passed checks passed."
  exit 0
fi

echo "$failures FAILED, $passed passed."
exit 1
