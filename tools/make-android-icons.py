# Generates the launcher icons of the Android samples (samples/*.Android/Resources/mipmap-*/appicon.png).
#   python3 tools/make-android-icons.py   (from the repository root; needs Pillow)
import os
from PIL import Image, ImageDraw

SIZES = {'mdpi': 48, 'hdpi': 72, 'xhdpi': 96, 'xxhdpi': 144, 'xxxhdpi': 192}

for density, n in SIZES.items():
    # Gallery: a blue rounded tile with a window glyph.
    s = n * 4
    im = Image.new('RGBA', (s, s), (0, 0, 0, 0))
    g = ImageDraw.Draw(im)
    g.rounded_rectangle([0, 0, s - 1, s - 1], radius=s // 5, fill=(0, 120, 215, 255))
    m = s // 5
    g.rounded_rectangle([m, m, s - m, s - m], radius=s // 24, fill=(255, 255, 255, 255))
    g.rectangle([m, m, s - m, m + s // 8], fill=(160, 205, 245, 255))
    g.rectangle([m + s // 14, m + s // 5, m + s // 3, s - m - s // 14], fill=(0, 120, 215, 255))
    im = im.resize((n, n), Image.LANCZOS)
    path = f'samples/Gallery.Android/Resources/mipmap-{density}'
    os.makedirs(path, exist_ok=True)
    im.save(path + '/appicon.png')

    # Northwind: the dashboard logo (samples/NorthwindDashboard/Assets/logo.svg, a 32x32 drawing).
    k = s / 32
    im = Image.new('RGBA', (s, s), (0, 0, 0, 0))
    g = ImageDraw.Draw(im)
    g.rounded_rectangle([0, 0, s - 1, s - 1], radius=8 * k, fill=(0x4f, 0x46, 0xe5, 255))
    n_shape = [(9, 23), (9, 9), (12.3, 9), (19.5, 18.4), (19.5, 9), (23, 9), (23, 23), (19.7, 23), (12.5, 13.6), (12.5, 23)]
    g.polygon([(x * k, y * k) for x, y in n_shape], fill=(255, 255, 255, 255))
    im = im.resize((n, n), Image.LANCZOS)
    path = f'samples/NorthwindDashboard.Android/Resources/mipmap-{density}'
    os.makedirs(path, exist_ok=True)
    im.save(path + '/appicon.png')
