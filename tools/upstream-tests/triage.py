#!/usr/bin/env python3
# Summarizes the failures of an upstream test run (TRX): groups by normalized message and by test method.
#   tools/upstream-tests/triage.py results.trx [--methods out.txt] [--grep REGEX] [--top N]
# --methods writes the failed test methods (Namespace.Class.Method, one per line) for "UpstreamSync exclude-tests".
import re
import sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def failing_line(stack):
    m = re.search(r"(/\S+/Upstream/\S+?\.cs)(?:\(|:line )(\d+)", stack)
    if not m:
        return ""
    try:
        with open(m.group(1), encoding="utf-8") as f:
            return f.read().splitlines()[int(m.group(2)) - 1].strip()
    except (OSError, IndexError):
        return ""


def main():
    args = sys.argv[1:]
    trx = args[0]
    methods_out = args[args.index("--methods") + 1] if "--methods" in args else None
    pattern = re.compile(args[args.index("--grep") + 1], re.S) if "--grep" in args else None
    top = int(args[args.index("--top") + 1]) if "--top" in args else 60
    line_pattern = re.compile(args[args.index("--line") + 1]) if "--line" in args else None

    root = ET.parse(trx).getroot()
    outcomes = Counter()
    failures = []
    for r in root.iterfind(".//t:UnitTestResult", NS):
        outcome = r.get("outcome")
        outcomes[outcome] += 1
        if outcome != "Failed":
            continue
        name = r.get("testName")
        message = r.findtext(".//t:ErrorInfo/t:Message", "", NS) or ""
        stack = r.findtext(".//t:ErrorInfo/t:StackTrace", "", NS) or ""
        if pattern and not pattern.search(name + "\n" + message + "\n" + stack):
            continue
        if line_pattern and not line_pattern.search(failing_line(stack)):
            continue
        failures.append((name, message, stack))

    print("outcomes:", dict(outcomes))
    print("failures (filtered):", len(failures))

    def method_of(name):
        return name.split("(")[0]

    def normalize(message, stack):
        first = " ".join(message.strip().splitlines()[:3])
        first = re.sub(r"\d+", "N", first)
        first = re.sub(r'"[^"]*"', '"S"', first)
        # The first WinForms-NT frame (where the exception came from), if any.
        frame = ""
        for line in stack.splitlines():
            m = re.search(r"at (System\.Windows\.Forms\.(?!Tests)[\w.`<>+]+)\(", line)
            if m and "UpstreamTests" not in line:
                frame = m.group(1)
                break
        return (first[:220], frame)

    groups = defaultdict(list)
    for name, message, stack in failures:
        groups[normalize(message, stack)].append(name)

    print("\n== by message ==")
    for (msg, frame), names in sorted(groups.items(), key=lambda kv: -len(kv[1]))[:top]:
        unique = sorted({method_of(n) for n in names})
        print(f"{len(names):5d} cases {len(unique):4d} methods | {msg} | {frame}")
        for n in unique[:3]:
            print("        ", n)

    # The failing assertion lines of the upstream sources (normalized): shows the dominant expectations.
    lines = Counter()
    for name, message, stack in failures:
        source = failing_line(stack)
        if source:
            lines[re.sub(r"\d+", "N", source)] += 1
    print("\n== by failing line ==")
    for line, n in lines.most_common(top):
        print(f"{n:5d}  {line[:200]}")

    by_method = Counter(method_of(n) for n, _, _ in failures)
    print("\n== by class ==")
    by_class = Counter(m.rsplit(".", 1)[0] for m in by_method)
    for c, n in by_class.most_common(top):
        print(f"{n:5d} methods  {c}")

    if methods_out:
        with open(methods_out, "w") as f:
            for m in sorted(by_method):
                f.write(m + "\n")


main()
