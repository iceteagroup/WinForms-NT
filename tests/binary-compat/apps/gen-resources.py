#!/usr/bin/env python3
"""Generates the binary resources of the sample applications (they are committed; this script documents them).

  python3 tests/binary-compat/apps/gen-resources.py

- CustomerDesk/Resources/*.png, app.ico: procedural pictures (no third-party artwork).
- CustomerDesk/MainForm.resx: what the Windows Forms designer writes for images and the form icon: the image file
  bytes as base64 with the type System.Drawing.Bitmap / System.Drawing.Icon (read back through ImageConverter and
  IconConverter by System.Resources.Extensions), and the ImageStream of an ImageList as a BinaryFormatter stream
  (CustomerDesk/Resources/imagelist.bin, written by tests/binary-compat/tools/ImageListResource).
"""
import base64
import os
import struct
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))


def png(width, height, pixel):
    """pixel(x, y) -> (r, g, b, a)"""
    raw = bytearray()
    for y in range(height):
        raw.append(0)
        for x in range(width):
            raw.extend(pixel(x, y))

    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(bytes(raw), 9))
            + chunk(b"IEND", b""))


def ico(sizes, pixel):
    """A classic icon: 32-bit device independent bitmaps with an AND mask. pixel(size, x, y) -> (r, g, b, a)"""
    images = []
    for size in sizes:
        xor = bytearray()
        for y in range(size - 1, -1, -1):
            for x in range(size):
                r, g, b, a = pixel(size, x, y)
                xor.extend((b, g, r, a))
        row = ((size + 31) // 32) * 4
        mask = bytes(row * size)
        header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, len(xor) + len(mask), 0, 0, 0, 0)
        images.append(header + bytes(xor) + mask)
    out = struct.pack("<HHH", 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    for size, image in zip(sizes, images):
        out += struct.pack("<BBBBHHII", size & 0xFF, size & 0xFF, 0, 0, 1, 32, len(image), offset)
        offset += len(image)
    return out + b"".join(images)


def disc(size, x, y, color):
    cx = cy = (size - 1) / 2
    d = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5
    radius = size / 2 - 1
    if d > radius:
        return (0, 0, 0, 0)
    shade = 1 - 0.45 * (d / radius)
    edge = 255 if d < radius - 1 else int(255 * (radius - d))
    return (int(color[0] * shade), int(color[1] * shade), int(color[2] * shade), max(0, min(255, edge)))


def logo(x, y):
    r, g, b, a = disc(96, x, y, (40, 120, 215))
    if a and 30 <= x <= 66 and (44 <= y <= 52 or (30 <= y <= 66 and 44 <= x <= 52)):
        return (255, 255, 255, 255)  # a white cross
    return (r, g, b, a)


def glyph(color, shape):
    def pixel(x, y):
        if shape == "square":
            inside = 2 <= x <= 13 and 3 <= y <= 12
        elif shape == "plus":
            inside = (6 <= x <= 9 and 2 <= y <= 13) or (2 <= x <= 13 and 6 <= y <= 9)
        else:  # folder
            inside = (1 <= x <= 14 and 5 <= y <= 13) or (1 <= x <= 6 and 3 <= y <= 5)
        if not inside:
            return (0, 0, 0, 0)
        border = shape == "square" and (x in (2, 13) or y in (3, 12))
        return (color[0] // 2, color[1] // 2, color[2] // 2, 255) if border else (*color, 255)
    return pixel


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)


def b64(data):
    text = base64.b64encode(data).decode()
    return "\n".join("        " + text[i:i + 80] for i in range(0, len(text), 80))


RESX_HEADER = """<?xml version="1.0" encoding="utf-8"?>
<root>
  <resheader name="resmimetype">
    <value>text/microsoft-resx</value>
  </resheader>
  <resheader name="version">
    <value>2.0</value>
  </resheader>
  <resheader name="reader">
    <value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
  </resheader>
  <resheader name="writer">
    <value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value>
  </resheader>
"""


def main():
    desk = os.path.join(HERE, "CustomerDesk")
    resources = os.path.join(desk, "Resources")
    pictures = {
        "logo.png": png(96, 96, logo),
        "open.png": png(16, 16, glyph((230, 180, 60), "folder")),
        "save.png": png(16, 16, glyph((60, 110, 200), "square")),
        "add.png": png(16, 16, glyph((50, 160, 80), "plus")),
    }
    for name, data in pictures.items():
        write(os.path.join(resources, name), data)
    icon = ico([16, 32, 48], lambda size, x, y: disc(size, x, y, (40, 120, 215)))
    write(os.path.join(resources, "app.ico"), icon)

    bitmap = 'type="System.Drawing.Bitmap, System.Drawing" mimetype="application/x-microsoft.net.object.bytearray.base64"'
    form = RESX_HEADER
    form += '  <metadata name="menuStrip.TrayLocation" type="System.Drawing.Point, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a">\n    <value>17, 17</value>\n  </metadata>\n'
    for key, name in (("openButton.Image", "open.png"), ("saveButton.Image", "save.png"), ("addButton.Image", "add.png")):
        form += f'  <data name="{key}" {bitmap}>\n    <value>\n{b64(pictures[name])}\n</value>\n  </data>\n'
    # The ImageStream of the ImageList, as the designer stores it: a BinaryFormatter stream of an ImageListStreamer
    # (written by tests/binary-compat/tools/ImageListResource with WinForms-NT's image list format).
    with open(os.path.join(resources, "imagelist.bin"), "rb") as f:
        image_stream = f.read()
    form += '  <metadata name="imageList.TrayLocation" type="System.Drawing.Point, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a">\n    <value>126, 17</value>\n  </metadata>\n'
    form += ('  <data name="imageList.ImageStream" mimetype="application/x-microsoft.net.object.binary.base64">\n    <value>\n'
             + b64(image_stream) + "\n</value>\n  </data>\n")
    form += ('  <data name="$this.Icon" type="System.Drawing.Icon, System.Drawing" '
             'mimetype="application/x-microsoft.net.object.bytearray.base64">\n    <value>\n' + b64(icon) + "\n</value>\n  </data>\n")
    form += "</root>\n"
    with open(os.path.join(desk, "MainForm.resx"), "w", newline="\n") as f:
        f.write(form)


if __name__ == "__main__":
    main()
