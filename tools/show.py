#!/usr/bin/env python3
"""Prints members of an upstream WinForms file without comments: show.py FILE TYPE.Member|Member ..."""
import sys, os
sys.path.insert(0, os.path.dirname(__file__))
from csmembers import parse, matches
path = sys.argv[1]
if not os.path.exists(path):
    path = os.path.join(os.path.dirname(__file__), '../../winforms/src/System.Windows.Forms/System/Windows/Forms', path)
src = open(path, encoding='utf-8-sig').read()
lines = src.split('\n')
for m in parse(src):
    if m[2] is not None and m[3] != 'type' and matches(m, sys.argv[2:]):
        print('\n'.join(l for l in lines[m[1]:m[2] + 1] if l.strip() and not l.strip().startswith('//') and not l.strip().startswith('[')))
