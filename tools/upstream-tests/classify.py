#!/usr/bin/env python3
# Classifies the failed test methods of an upstream test run (TRX) with the rules below (test name, failing source
# line, message) and writes one file of method names per category, for "UpstreamSync exclude-tests". Methods that no
# rule matches are listed as "unclassified": they need a look (WinForms-NT bug, or a new rule).
#   tools/upstream-tests/classify.py results.trx OUTDIR
# A method is classified by its first failing case that matches a rule; a method with failures that match different
# rules gets the category of the first rule in RULES order.
import os
import re
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}

# (category, reason, where: name|line|message, regex)
RULES = [
    ("native", "CreateParams: window class names and Win32 styles are Windows-specific", "name", r"CreateParams"),
    ("native", "CreateParams: window class names and Win32 styles are Windows-specific", "line", r"createParams\.|CreateParams"),
    ("uia", "UI Automation / MSAA accessible objects are not implemented (Windows UIA)", "name", r"CreateAccessibilityInstance|AccessibleObject|AccessibilityObject|AccessibleRole|AccessibleDefaultAction|Uia"),
    ("uia", "UI Automation / MSAA accessible objects are not implemented (Windows UIA)", "line", r"AccessibilityObject|AccessibleRole|accessibleObject|instance\.Role"),
    ("native", "ActiveX: AxHost cannot host COM controls", "line", r"AxHost"),
    ("by-design", "transparent back colors: the painter composes the parent underneath, OnPaintBackground does not repaint the parent into the child", "line", r"parentCallCount"),
    ("by-design", "notifications of native controls: managed controls repaint through Control.Invalidate (Invalidated events) and do not recreate a window when a style changes", "line", r"(invalidated|styleChanged|created|parentInvalidated|parentStyleChanged|parentCreated|childInvalidated)CallCount"),
    ("native", "keyboard tooltips: native item rectangles (LVM_GETITEMRECT, TVM_GETITEMRECT)", "name", r"IKeyboardToolTip|KeyboardToolTip|NeighboringTools|NativeScreenRectangle"),
    ("native", "native window with custom CreateParams styles (borders computed by AdjustWindowRectEx)", "name", r"CustomStyle|CustomCreateParams"),
    ("net11-api", ".NET 11 visual styles modes and modern renderers (WinForms-NT implements the .NET 10 API)", "name", r"VisualStylesMode|Modern|ToggleSwitch|DarkMode"),
    ("native", "the test fakes replies of the native control (WndProc overrides: GetItemRect, GetVersion, LB_ERRSPACE, EM_*, OLE interfaces, failing CreateWindowEx)", "name", r"Invalid(Get|Set)|Custom(Get|Set|InsertMark|PosFromChar|LineFromChar|CharFromPos|CanUndo)|CantCreate|Win32Exception|ErrorAdding|GetOleInterface|CustomGetVersion"),
    ("native", "the test counts native messages (WM_SETREDRAW, version messages)", "line", r"RedrawMessages|SetVersionCallCount"),
    ("native", "Win32 icon handles (HICON) and COM interop", "message", r"HICON|Icon handles|GetIUnknownForObject|PlatformNotSupportedException : C"),
    ("by-design", "one UI thread and no OLE: no cross-thread handle checks, no STA requirement for drag and drop", "name", r"DifferentThread|NonSTAThread"),
    ("by-design", "handles: WinForms-NT creates no window to answer a query (upstream sends a message, which creates the window) and realizes a child inside its realized parent (no parking window); image lists have no native handle", "line", r"IsHandleCreated|\.Created\)|HandleCreated\)"),
    ("by-design", "the upstream private implementation differs (TestAccessor reflection on private members)", "message", r"RuntimeBinderException"),
    ("not-implemented", "RightToLeftLayout mirroring (IsMirrored, WS_EX_LAYOUTRTL)", "line", r"IsMirrored"),
    ("native", "tooltips: persistent (TTS) tooltips and IWin32Window handles of non-WinForms windows", "name", r"IsPersistent|NonControlWindow"),
    ("by-design", "assembly attributes: WinForms-NT is its own product (ProductName/ProductVersion)", "line", r"ProductName|ProductVersion|CompanyName"),
    ("native", "keyboard cues follow the native UI state (WM_QUERYUISTATE/WM_UPDATEUISTATE)", "line", r"ShowFocusCues|ShowKeyboardCues"),
    ("by-design", "capture and focus need a control realized in a shown top-level window", "line", r"\.Capture\)|CanFocus|\.Focused\)"),
    ("by-design", "negative sizes: WinForms-NT keeps the client size of a control without a window at least empty (Windows Forms lets it go negative); the layout engines assert on negative sizes", "message", r"Expected: \{(X=-?\d+,Y=-?\d+,)?Width=-\d|Expected: \{Width=\d+, Height=-\d"),
]


def main():
    trx, outdir = sys.argv[1], sys.argv[2]
    os.makedirs(outdir, exist_ok=True)
    root = ET.parse(trx).getroot()
    cases = defaultdict(list)  # method -> [(name, line, message)]
    for r in root.iterfind(".//t:UnitTestResult", NS):
        if r.get("outcome") != "Failed":
            continue
        name = r.get("testName")
        message = r.findtext(".//t:ErrorInfo/t:Message", "", NS) or ""
        stack = r.findtext(".//t:ErrorInfo/t:StackTrace", "", NS) or ""
        cases[name.split("(")[0]].append((name, failing_line(stack), message))

    results = defaultdict(list)
    for method, items in sorted(cases.items()):
        category = None
        for cat, reason, where, regex in RULES:
            for name, line, message in items:
                text = {"name": name, "line": line, "message": message}[where]
                if re.search(regex, text):
                    category = (cat, reason)
                    break
            if category:
                break
        if category:
            results[category].append(method)
        else:
            name, line, message = items[0]
            results[("unclassified", "")].append(f"{method}\t{line}\t{' '.join(message.split())[:200]}")

    for i, ((cat, reason), methods) in enumerate(sorted(results.items())):
        path = os.path.join(outdir, f"{i:02d}-{cat}.txt")
        with open(path, "w") as f:
            f.write("\n".join(methods) + "\n")
        with open(path + ".reason", "w") as f:
            f.write(reason)
        print(f"{len(methods):5d} {cat}: {reason[:100]} -> {path}")


def failing_line(stack):
    m = re.search(r"(/\S+/Upstream/\S+?\.cs)(?:\(|:line )(\d+)", stack)
    if not m:
        return ""
    try:
        with open(m.group(1), encoding="utf-8") as f:
            return f.read().splitlines()[int(m.group(2)) - 1].strip()
    except (OSError, IndexError):
        return ""


main()
