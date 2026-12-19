#!/usr/bin/env python3
"""Adds or updates strings in SR.resx and regenerates SR.cs: add-sr.py Name "Value" [Name "Value"...]

Kept for existing scripts: it calls tools/localization/sr-add.py, which edits SR.resx as text (its comments and layout
are kept). New strings need their translations too: see docs/LOCALIZATION.md.
"""
import os
import subprocess
import sys
import tempfile

args = sys.argv[1:]
with tempfile.NamedTemporaryFile('w', suffix='.txt', delete=False, encoding='utf-8') as f:
    for name, value in zip(args[0::2], args[1::2]):
        f.write(f"{name} = {value.replace(chr(13), '').replace(chr(10), chr(92) + 'n')}\n")
try:
    subprocess.check_call([sys.executable, os.path.join(os.path.dirname(os.path.abspath(__file__)), 'localization', 'sr-add.py'), f.name])
finally:
    os.unlink(f.name)
