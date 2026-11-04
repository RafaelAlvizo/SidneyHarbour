"""Harbor Arcade textures (plain Python 3 + Pillow; no Blender needed).

    python -I Tools/art_scripts/art/make_arcade_textures.py <repo root>

Writes to Assets/Sidney/Arcade/:
  Screens/T_ArcadeAttract_<n>.png  attract-mode loops, 8 frames (4 x 2) of 100 x 80 pixel art each; genres only,
                                   no titles (the real games and their names arrive in Part 2)
  Models/T_ArcadeCabinet_<v>.png   colour variants of the delivered cabinet (the approved design shows red, blue,
                                   teal and yellow cabinets; one colourway was delivered): hue-shifted trim / body
  Textures/T_ArcadeGlow.png        soft round halo for the neon glow cards
"""
import os, sys, math, colorsys, random
from PIL import Image, ImageDraw

ROOT = sys.argv[1] if len(sys.argv) > 1 else '.'
ARC = os.path.join(ROOT, 'Assets/Sidney/Arcade')
FW, FH, COLS, ROWS = 100, 80, 4, 2

# ------------------------------------------------------------------ 3x5 pixel font
FONT = {
    'A': '010101111101101', 'B': '110101110101110', 'C': '011100100100011', 'D': '110101101101110', 'E': '111100110100111',
    'G': '011100101101011', 'H': '101101111101101', 'I': '111010010010111', 'L': '100100100100111', 'N': '110101101101101',
    'O': '010101101101010', 'P': '110101110100100', 'R': '110101110101101', 'S': '011100010001110', 'T': '111010010010010',
    'U': '101101101101111', 'X': '101101010101101', 'Y': '101101010010010', '0': '111101101101111', '1': '010110010010111', '2': '110001010100111',
    '3': '110001010001110', '4': '101101111001001', '5': '111100110001110', '6': '011100111101111', '7': '111001010010010',
    '8': '111101111101111', '9': '111101111001110', ' ': '000000000000000', '-': '000000111000000', ':': '000010000010000',
}


def text(d, x, y, s, col, scale=1):
    for ch in s:
        g = FONT.get(ch.upper(), FONT[' '])
        for i, b in enumerate(g):
            if b == '1':
                px, py = x + (i % 3) * scale, y + (i // 3) * scale
                d.rectangle([px, py, px + scale - 1, py + scale - 1], fill=col)
        x += 4 * scale


def text_w(s, scale=1):
    return len(s) * 4 * scale - scale


def sprite(d, x, y, rows, col, scale=1):
    for j, row in enumerate(rows):
        for i, b in enumerate(row):
            if b == '1':
                d.rectangle([x + i * scale, y + j * scale, x + i * scale + scale - 1, y + j * scale + scale - 1], fill=col)


CRAB = [['00100000100', '00010001000', '00111111100', '01101110110', '11111111111', '10111111101', '10100000101', '00011011000'],
        ['00100000100', '10010001001', '10111111101', '11101110111', '11111111111', '01111111110', '00100000100', '01000000010']]
SHIP = ['0001000', '0011100', '1111111', '1111111']
BG = (14, 12, 34)


def frame_base(d):
    d.rectangle([0, 0, FW - 1, FH - 1], fill=BG)


def hud(d, k, score):
    text(d, 3, 2, '1UP', (255, 90, 120)); text(d, 18, 2, '%05d' % score, (255, 255, 255))
    text(d, FW - 3 - text_w('HI 09950'), 2, 'HI 09950', (120, 230, 255))
    if k % 2 == 0:
        s = 'PRESS E'
        text(d, (FW - text_w(s)) // 2, FH - 8, s, (255, 220, 80))


def invaders(k, d):
    frame_base(d)
    random.seed(1)
    for _ in range(26):
        x, y = random.randrange(FW), random.randrange(10, FH - 12)
        if (x + k) % 3: d.point((x, y), fill=(90, 90, 140))
    cols = [(120, 230, 255), (255, 120, 200), (255, 220, 80)]
    dx = [0, 2, 4, 6, 6, 4, 2, 0][k]
    for r in range(3):
        for c in range(5):
            sprite(d, 12 + dx + c * 15, 12 + r * 11, CRAB[k % 2], cols[r])
    sx = 20 + k * 7
    sprite(d, sx, FH - 17, SHIP, (140, 255, 140))
    by = FH - 22 - (k % 4) * 9
    d.rectangle([sx + 3, by, sx + 3, by + 3], fill=(255, 255, 255))
    for bx in (14, 44, 74):
        d.rectangle([bx, FH - 23, bx + 10, FH - 21], fill=(80, 200, 120))
    hud(d, k, 1240 + k * 30)


TETRO = {'I': [(0, 0), (1, 0), (2, 0), (3, 0)], 'O': [(0, 0), (1, 0), (0, 1), (1, 1)], 'T': [(0, 0), (1, 0), (2, 0), (1, 1)],
         'L': [(0, 0), (0, 1), (0, 2), (1, 2)], 'S': [(1, 0), (2, 0), (0, 1), (1, 1)], 'Z': [(0, 0), (1, 0), (1, 1), (2, 1)]}
TCOL = {'I': (90, 220, 255), 'O': (255, 220, 80), 'T': (200, 110, 255), 'L': (255, 150, 60), 'S': (110, 230, 120), 'Z': (255, 90, 110)}


def blocks(k, d):
    frame_base(d)
    C = 5; ox, oy, gw, gh = 30, 10, 8, 12
    d.rectangle([ox - 2, oy - 2, ox + gw * C + 1, oy + gh * C + 1], outline=(110, 100, 200))
    stack = ['ZZ.IIII.', 'ZZOO.TTT', 'LZOOSSTL', 'LLL.SSLL']
    keys = 'ZIOTSL'
    for j, row in enumerate(stack):
        for i, ch in enumerate(row):
            if ch != '.':
                c = TCOL[ch]; x, y = ox + i * C, oy + (gh - len(stack) + j) * C
                d.rectangle([x, y, x + C - 2, y + C - 2], fill=c)
    piece = 'T'; py = k; px = 3
    for (a, b) in TETRO[piece]:
        x, y = ox + (px + a) * C, oy + (py + b) * C
        d.rectangle([x, y, x + C - 2, y + C - 2], fill=TCOL[piece])
    text(d, 4, 14, 'NEXT', (200, 200, 255))
    for (a, b) in TETRO['L']:
        d.rectangle([6 + a * 4, 22 + b * 4, 8 + a * 4, 24 + b * 4], fill=TCOL['L'])
    text(d, 74, 14, 'LINE', (200, 200, 255)); text(d, 78, 22, '%02d' % (12 + k // 4), (255, 255, 255))
    hud(d, k, 3020 + k * 10)


def bricks(k, d):
    frame_base(d)
    cols = [(255, 90, 110), (255, 150, 60), (255, 220, 80), (110, 230, 120), (90, 200, 255)]
    for r in range(5):
        for c in range(9):
            if (r, c) in ((2, 3), (2, 4), (3, 4), (1, 7)) and k > 3: continue
            x, y = 6 + c * 10, 12 + r * 5
            d.rectangle([x, y, x + 8, y + 3], fill=cols[r])
    t = k / 7.0
    bx = int(20 + 60 * abs(math.sin(t * math.pi))); by = int(64 - 40 * abs(math.sin(t * math.pi * 1.5)))
    d.rectangle([bx, by, bx + 1, by + 1], fill=(255, 255, 255))
    px = int(min(80, max(4, bx - 8)))
    d.rectangle([px, FH - 14, px + 16, FH - 12], fill=(180, 140, 255))
    hud(d, k, 880 + k * 20)


def snake(k, d):
    frame_base(d)
    C = 4
    for x in range(4, FW - 4, C * 2):
        for y in range(12, FH - 12, C * 2):
            d.point((x, y), fill=(40, 40, 80))
    body = [(8 + i, 9) for i in range(9)] + [(16, 9 + j) for j in range(1, 4)]
    body = [(x + k, y) if i > 6 else (x + (k if i > 2 else 0), y) for i, (x, y) in enumerate(body)]
    head = (17 + k, 12)
    for (x, y) in body:
        d.rectangle([x * C, y * C, x * C + C - 2, y * C + C - 2], fill=(110, 240, 140))
    d.rectangle([head[0] * C, head[1] * C, head[0] * C + C - 2, head[1] * C + C - 2], fill=(220, 255, 120))
    d.rectangle([21 * C, 12 * C, 21 * C + C - 2, 12 * C + C - 2], fill=(255, 90, 110))
    hud(d, k, 410 + k * 10)


def racer(k, d):
    frame_base(d)
    d.rectangle([0, 10, FW, FH - 10], fill=(40, 120, 80))
    for y in range(10, FH - 10):
        t = (y - 10) / (FH - 20)
        half = int(10 + 30 * t)
        cx = FW // 2 + int(6 * math.sin(t * 3 + k * 0.5))
        d.line([cx - half, y, cx + half, y], fill=(70, 70, 90))
        if ((y + k * 3) // 4) % 2 == 0:
            d.point((cx - half, y), fill=(255, 255, 255)); d.point((cx + half, y), fill=(255, 90, 110))
            d.point((cx, y), fill=(255, 220, 80))
    car = ['0011100', '0111110', '1111111', '1101011', '1111111', '1100011']
    sprite(d, FW // 2 - 7, FH - 22, car, (255, 90, 110), 2)
    sprite(d, FW // 2 + 6 - (k % 4) * 3, 26 + k * 2, car, (90, 200, 255), 1)
    hud(d, k, 2200 + k * 80)


GAMES = [invaders, blocks, bricks, snake, racer]


def screens():
    out = os.path.join(ARC, 'Screens'); os.makedirs(out, exist_ok=True)
    for n, g in enumerate(GAMES):
        sheet = Image.new('RGB', (FW * COLS, FH * ROWS), BG)
        for k in range(COLS * ROWS):
            f = Image.new('RGB', (FW, FH), BG); d = ImageDraw.Draw(f)
            g(k, d)
            sheet.paste(f, ((k % COLS) * FW, (k // COLS) * FH))
        sheet.save(os.path.join(out, 'T_ArcadeAttract_%d.png' % n))


# ------------------------------------------------------------------ cabinet colourways
VARIANTS = {          # name: (trim hue, body hue or None)
    'Red':   (0.0, 0.64),     # red trim, royal-blue body
    'Teal':  (0.48, None),    # teal trim, purple body
    'Pink':  (0.92, 0.70),    # pink trim, indigo body
    'Sun':   (None, 0.56),    # original yellow trim, blue body
}


def cabinet_variants():
    src = os.path.join(ARC, 'Models/T_ArcadeCabinet.png')
    if not os.path.exists(src):
        print('missing', src); return
    im = Image.open(src).convert('RGB')
    px = im.load(); W, H = im.size
    hsv = [[colorsys.rgb_to_hsv(*(c / 255 for c in px[x, y])) for x in range(W)] for y in range(H)] if False else None
    for name, (trim, body) in VARIANTS.items():
        out = im.copy(); po = out.load()
        for y in range(H):
            for x in range(W):
                r, g, b = px[x, y]
                h, s, v = colorsys.rgb_to_hsv(r / 255, g / 255, b / 255)
                if trim is not None and 0.07 <= h <= 0.17 and s > 0.45 and v > 0.4:
                    h = trim
                    if name == 'Red': s = min(1, s * 1.05); v = v * 0.92
                    if name == 'Teal': s = s * 0.72; v = v * 0.82
                elif body is not None and 0.70 <= h <= 0.84 and s > 0.25:
                    h = body + (h - 0.77) * 0.5
                else:
                    continue
                rr, gg, bb = colorsys.hsv_to_rgb(h % 1.0, s, v)
                po[x, y] = (int(rr * 255), int(gg * 255), int(bb * 255))
        out.save(os.path.join(ARC, 'Models/T_ArcadeCabinet_%s.png' % name))
        print('variant', name)


def glow():
    out = os.path.join(ARC, 'Textures'); os.makedirs(out, exist_ok=True)
    S = 128
    im = Image.new('L', (S, S))
    p = im.load()
    for y in range(S):
        for x in range(S):
            dx, dy = (x + 0.5) / S * 2 - 1, (y + 0.5) / S * 2 - 1
            r = math.sqrt(dx * dx + dy * dy)
            p[x, y] = int(255 * max(0.0, 1 - r) ** 2.2)
    Image.merge('RGBA', (Image.new('L', (S, S), 255),) * 3 + (im,)).save(os.path.join(out, 'T_ArcadeGlow.png'))


if __name__ == '__main__':
    screens(); glow(); cabinet_variants()
    print('arcade textures done')
