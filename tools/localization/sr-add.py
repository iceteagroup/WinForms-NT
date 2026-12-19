#!/usr/bin/env python3
"""Adds or updates WinForms-NT strings in SR.resx (text insertion: the file keeps its layout) and regenerates SR.cs.

Usage: sr-add.py strings.txt [more.txt...]

Each input line is `Name = Value` (blank lines and lines starting with # are skipped; `\\n`, `\\r` and `\\t` in the
value are line breaks and tabs). New names go to the end of SR.resx, after the "WinForms-NT strings" marker; existing
names get the new value.
"""
import html
import os
import re
import subprocess
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
RESOURCES = os.path.join(ROOT, 'src', 'System.Windows.Forms', 'Resources')
RESX = os.path.join(RESOURCES, 'SR.resx')
MARKER = '  <!-- WinForms-NT strings (not in dotnet/winforms): translated in Resources/Localization/NT.<culture>.json. -->\n'


def parse(path):
    entries = []
    with open(path, encoding='utf-8') as f:
        for line in f:
            line = line.rstrip('\n')
            if not line.strip() or line.lstrip().startswith('#'):
                continue
            name, _, value = line.partition(' = ')
            value = value.replace('\\n', '\n').replace('\\r', '\r').replace('\\t', '\t')
            entries.append((name.strip(), value))
    return entries


def escape(value):
    return html.escape(value, quote=False)


def main():
    with open(RESX, encoding='utf-8') as f:
        text = f.read()
    if MARKER not in text:
        text = text.replace('</root>', '\n' + MARKER + '</root>')
    added = updated = 0
    for path in sys.argv[1:]:
        for name, value in parse(path):
            pattern = re.compile(r'(<data name="' + re.escape(name) + r'" xml:space="preserve">\s*<value>)(.*?)(</value>)', re.S)
            if pattern.search(text):
                text = pattern.sub(lambda m: m.group(1) + escape(value) + m.group(3), text, count=1)
                updated += 1
            else:
                entry = f'  <data name="{name}" xml:space="preserve">\n    <value>{escape(value)}</value>\n  </data>\n'
                text = text.replace('</root>', entry + '</root>')
                added += 1
    with open(RESX, 'w', encoding='utf-8') as f:
        f.write(text)
    print(f'{added} added, {updated} updated')
    subprocess.check_call([sys.executable, os.path.join(ROOT, 'tools', 'gen-sr.py'), RESX, os.path.join(RESOURCES, 'SR.cs'),
                           'System.Windows.Forms.Resources.SR'])


if __name__ == '__main__':
    main()
