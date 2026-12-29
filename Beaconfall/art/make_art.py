"""Draws Beaconfall's art and converts it for the C64:

    python Beaconfall/art/make_art.py

  build/sky.spr     15 hi-res sprite frames, shown at twice their size
                    (sky.asm): 0-9 the skyline (glow above, mountains as
                    holes in it, the ground's reflection below), 10-12 stars,
                    13-14 the ringed planet.
  build/logo.img    the title.
  build/panel.img   the instrument panel, rows 21-24.
  build/font.asm    the lettering (the presentation's body font).
  build/preview.png all of it, for looking at.
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, '..', '..')
OUT = os.path.join(HERE, 'build')
sys.path.insert(0, os.path.join(ROOT, 'tools'))
import c64font  # noqa: E402
import c64img  # noqa: E402

BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]


def dither(x, y, level):
    """Whether pixel (x, y) is on at a brightness of level (0..1)."""
    return level * 16 > BAYER[y & 3][x & 3] + 0.5


# ---- sprites --------------------------------------------------------------

SKYLINE = 10
ROWS = 21
HORIZON = 16                    # the sprite row the ground starts on


def ridge():
    """The mountains' height in sprite rows, at each of the 240 columns;
    the ends meet."""
    n = SKYLINE * 24
    rnd = random.Random(11)
    peaks = [(8, 5.5, 13), (31, 7.4, 15), (52, 4.2, 10), (80, 6.4, 17), (97, 3.6, 8), (128, 7.8, 14), (143, 5.6, 9),
             (171, 4.4, 16), (199, 6.9, 13), (216, 3.4, 9)]
    out = []
    for x in range(n):
        h = 0.8
        for px, ph, pw in peaks:
            d = min(abs(x - px), n - abs(x - px))
            h = max(h, ph * (1 - d / pw))
        out.append(h)
    return [max(0, int(h + rnd.choice([0, 0.35, 0.6]))) for h in out]


def skyline():
    heights = ridge()
    img = Image.new('1', (SKYLINE * 24, ROWS))
    for x in range(img.width):
        for y in range(ROWS):
            if y >= HORIZON:
                on = True
            else:
                on = y < HORIZON - heights[x] and (y >= 6 or dither(x, y, (y + 1) / 7))
            img.putpixel((x, y), on)
    return img


def stars():
    img = Image.new('1', (3 * 24, ROWS))
    rnd = random.Random(5)
    for f in range(3):
        for _ in range(5):
            img.putpixel((f * 24 + rnd.randrange(24), rnd.randrange(ROWS)), 1)
    return img


def planet():
    """A gas giant lit from the lower left, where the sun has gone down."""
    img = Image.new('1', (48, ROWS))
    cx, cy, r = 24, 10, 8.6
    tilt = -0.28
    for y in range(ROWS):
        for x in range(48):
            dx, dy = x - cx + 0.0, y - cy + 0.0
            on = False
            d = math.hypot(dx, dy)
            inside = d <= r
            if inside:
                z = math.sqrt(max(0, r * r - dx * dx - dy * dy))
                light = (-0.62 * dx + 0.42 * dy + 0.66 * z) / r
                band = 0.14 * math.sin((dy - tilt * dx) * 1.5)
                on = dither(x, y, max(0.0, light * 1.05 + band))
            u = dx * math.cos(tilt) + dy * math.sin(tilt)
            v = -dx * math.sin(tilt) + dy * math.cos(tilt)
            e = math.hypot(u / 22.5, v / 4.6)
            if 0.80 <= e <= 1.0:
                if v > 0 or not inside:
                    on = True
            elif inside and v > 0 and (0.70 <= e < 0.80 or 1.0 < e <= 1.16):
                on = False              # its shadow on the globe
            img.putpixel((x, y), on)
    return img


def frames(img):
    out = bytearray()
    for f in range(img.width // 24):
        for y in range(ROWS):
            bits = 0
            for x in range(24):
                bits = bits << 1 | (1 if img.getpixel((f * 24 + x, y)) else 0)
            out += bits.to_bytes(3, 'big')
        out.append(1)
    return out


# ---- the title --------------------------------------------------------------

# Strokes on a 6 x 8 grid, one list of polylines a letter.
LETTERS = {
    'B': [[(0, 0), (4, 0), (5, 1), (5, 3), (4, 4), (0, 4)], [(4, 4), (5, 5), (5, 7), (4, 8), (0, 8), (0, 0)]],
    'E': [[(5, 0), (0, 0), (0, 8), (5, 8)], [(0, 4), (4, 4)]],
    'A': [[(0, 8), (0, 3), (3, 0), (5, 3), (5, 8)], [(0, 5), (5, 5)]],
    'C': [[(5, 0), (1, 0), (0, 1), (0, 7), (1, 8), (5, 8)]],
    'O': [[(1, 0), (4, 0), (5, 1), (5, 7), (4, 8), (1, 8), (0, 7), (0, 1), (1, 0)]],
    'N': [[(0, 8), (0, 0), (5, 8), (5, 0)]],
    'F': [[(5, 0), (0, 0), (0, 8)], [(0, 4), (4, 4)]],
    'L': [[(0, 0), (0, 8), (5, 8)]],
}
P = c64img.PALETTE


def logo():
    """BEACONFALL, chrome cut by the horizon: 288 x 40."""
    w, h = 288, 40
    mask = Image.new('L', (w * 4, h * 4))
    d = ImageDraw.Draw(mask)
    x = 5
    for i, ch in enumerate('BEACONFALL'):
        for line in LETTERS[ch]:
            pts = [((x + px * 4.2) * 4, (5 + py * 3.75) * 4) for px, py in line]
            d.line(pts, fill=255, width=19, joint='curve')
            for p in pts:
                d.ellipse([p[0] - 9, p[1] - 9, p[0] + 9, p[1] + 9], fill=255)
        x += 28.2
    mask = mask.resize((w, h), Image.LANCZOS)
    rows = [1, 7, 10, 2, 4]             # white, yellow, light red, red, violet
    img = Image.new('RGB', (w, h), P[0])
    for y in range(h):
        colour = P[rows[y // 8]]
        for px in range(w):
            if mask.getpixel((px, y)) > 118 and not (y > 21 and y % 4 == 3):
                img.putpixel((px, y), colour)
    return img


# ---- the panel ------------------------------------------------------------

SCOPE = (112, 8, 96, 24)                # x, y (in the panel), width, height


def text(img, font, x, y, s, colour):
    for ch in s:
        g = font.get(ch)
        for gy, row in enumerate(g):
            for gx, c in enumerate(row):
                if c == '#':
                    img.putpixel((x + gx, y + gy), colour)
        x += len(g[0]) + 1


def read_font(path):
    glyphs, name = {}, None
    for line in open(path, encoding='latin-1'):
        line = line.rstrip('\n')
        if line.startswith('=') and len(line) > 1:
            name = c64font.NAMES.get(line[1:], line[1:])
            glyphs[name] = []
        elif name and line and set(line) <= set('#.'):
            glyphs[name].append(line)
    return glyphs


def panel(font):
    img = Image.new('RGB', (320, 32), P[0])
    d = ImageDraw.Draw(img)
    # The scope: an ellipse of dots, the craft in its middle.
    x, y, w, h = SCOPE
    for a in range(0, 360, 5):
        px = x + w / 2 - 0.5 + (w / 2 - 1) * math.cos(math.radians(a))
        py = y + h / 2 - 0.5 + (h / 2 - 1) * math.sin(math.radians(a))
        img.putpixel((round(px), round(py)), P[5])
    # Struts either side of it.
    for sx, step in ((104, -1), (215, 1)):
        d.line([(sx, 9), (sx, 30)], fill=P[11])
        d.line([(sx + 2 * step, 12), (sx + 2 * step, 27)], fill=P[11])
    text(img, font, 0, 8, 'SCORE', P[12])
    text(img, font, 0, 16, 'SHIELD', P[12])
    text(img, font, 0, 24, 'CORES', P[12])
    text(img, font, 224, 8, 'NIGHT', P[12])
    text(img, font, 224, 16, 'BEACONS', P[12])
    text(img, font, 224, 24, 'BEST', P[12])
    # What the program only colours (Panel.cs): eight shield cells, three
    # cores of two cells, six lamps.
    for c in range(8):
        for yy in range(1, 6):
            d.line([(40 + c * 8, 16 + yy), (46 + c * 8, 16 + yy)], fill=P[11])
    core = ['..######........', '.#......#.......', '#..####..#......', '#..####..#......', '.#......#.......',
            '..######........']
    lamp = ['...#....', '..###...', '.#.#.#..', '..###...', '..#.#...', '.#...#..']
    for n in range(3):
        stamp(img, core, 40 + n * 16, 24, P[11])
    for n in range(6):
        stamp(img, lamp, 272 + n * 8, 16, P[11])
    return img


def stamp(img, rows, x, y, colour):
    for dy, row in enumerate(rows):
        for dx, c in enumerate(row):
            if c == '#':
                img.putpixel((x + dx, y + dy), colour)


def main():
    os.makedirs(OUT, exist_ok=True)
    sheet = [skyline(), stars(), planet()]
    data = b''.join(bytes(frames(s)) for s in sheet)
    assert len(data) == 15 * 64
    open(os.path.join(OUT, 'sky.spr'), 'wb').write(data)

    body = os.path.join(ROOT, 'C64Presentation', 'art', 'font', 'body.txt')
    font = read_font(body)
    os.system('python "%s" build "%s" "%s" --label Body --mono 8' % (
        os.path.join(ROOT, 'tools', 'c64font.py'), body, os.path.join(OUT, 'font.asm')))
    pics = {'logo': logo(), 'panel': panel(font)}
    for name, img in pics.items():
        src = os.path.join(OUT, name + '.png')
        img.save(src)
        c64img.main(['convert', src, os.path.join(OUT, name + '.img'), '--mode', 'hires']) \
            if c64img.main.__code__.co_argcount else os.system('python "%s" convert "%s" "%s" --mode hires' % (
                os.path.join(ROOT, 'tools', 'c64img.py'), src, os.path.join(OUT, name + '.img')))

    prev = Image.new('RGB', (960, 420), (20, 20, 40))
    x = 0
    for s, y in ((sheet[0], 0), (sheet[1], 90), (sheet[2], 90)):
        prev.paste(s.convert('RGB').resize((s.width * 4, s.height * 4), Image.NEAREST), (x if y else 0, y))
        x = x + s.width * 4 + 20 if y else 0
    prev.paste(pics['logo'].resize((864, 120), Image.NEAREST), (0, 190))
    prev.paste(pics['panel'].resize((960, 96), Image.NEAREST), (0, 320))
    prev.save(os.path.join(OUT, 'preview.png'))


if __name__ == '__main__':
    main()
