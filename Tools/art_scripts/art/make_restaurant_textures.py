"""Restaurant & Bar textures (Python 3 + Pillow + numpy; run after make_restaurant_props.py).

    python Tools/art_scripts/art/make_restaurant_textures.py <src dir> <repo root>

· T_<Id>_MS.png for every Meshy model: metallic in R, smoothness (1 - roughness) in A, the Standard shader's
  _MetallicGlossMap layout, packed from the delivered metallic and roughness maps;
· small props (chair, stool, sign, guitar, coat stand) are resized to 1024 (colour, normal and MS): they never fill
  the screen, and there are 28 chairs;
· T_RestSign: the facade sign face, "The Harbour Lights" over the approved "Restaurant & Bar" with its music note (DM Serif Display);
· T_RestMenuBoard / T_RestStageBoard: chalkboards (Caveat) for the menu by the door and the stage;
· T_RestBeam: the soft cone texture for the stage spotlight beams;
· T_RestPainting_0..2: little painted landscapes for the dining room walls.
"""
import sys, os, json, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

SRC, ROOT = sys.argv[1], sys.argv[2]
MODELS = os.path.join(ROOT, 'Assets/Sidney/Restaurant/Models')
TEX = os.path.join(ROOT, 'Assets/Sidney/Restaurant/Textures')
FONTS = os.path.join(ROOT, 'Assets/Sidney/Resources/Fonts')
SMALL = {'rest_dining_chair', 'rest_bar_stool', 'rest_dance_sign', 'rest_guitar', 'rest_coat_stand'}
os.makedirs(TEX, exist_ok=True)


def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


# ------------------------------------------------------------------ model maps
props = json.load(open(os.path.join(MODELS, 'restaurant_props.json')))
for gid, info in props.items():
    tex = info['texture']; size = 1024 if gid in SMALL else 2048
    d = os.path.join(SRC, info['src'])
    met = Image.open(os.path.join(d, info['maps']['metallic'])).convert('L') if info['maps'].get('metallic') else None
    rough = Image.open(os.path.join(d, info['maps']['roughness'])).convert('L') if info['maps'].get('roughness') else None
    if met is None and rough is None:
        continue
    base = (met or rough).size
    m = np.asarray(met.resize(base)) if met else np.zeros(base[::-1], np.uint8)
    r = np.asarray(rough.resize(base)) if rough else np.full(base[::-1], 160, np.uint8)
    # a touch less glossy than the raw maps: the toy town is soft, and bloom catches every highlight
    smooth = (255 - r.astype(np.float32)) * 0.85
    ms = np.zeros(m.shape + (4,), np.uint8)
    ms[..., 0] = m; ms[..., 1] = m; ms[..., 2] = m; ms[..., 3] = np.clip(smooth, 0, 255).astype(np.uint8)
    Image.fromarray(ms, 'RGBA').resize((size, size), Image.LANCZOS).save(os.path.join(MODELS, tex + '_MS.png'))
    for suffix in ('', '_N'):
        p = os.path.join(MODELS, tex + suffix + '.png')
        if os.path.exists(p):
            im = Image.open(p)
            if im.size[0] > size:
                im.convert('RGB').resize((size, size), Image.LANCZOS).save(p)
    print('maps', gid, size)


# ------------------------------------------------------------------ shared drawing helpers
def note(d, x, y, s, fill):
    """An eighth note (the fonts have no music glyphs): oval head, stem, a curling flag."""
    d.ellipse([x - 0.62 * s, y - 0.42 * s, x + 0.42 * s, y + 0.34 * s], fill=fill)
    d.rectangle([x + 0.28 * s, y - 2.3 * s, x + 0.44 * s, y], fill=fill)
    pts = [(x + 0.36 * s, y - 2.3 * s), (x + 0.9 * s, y - 1.75 * s), (x + 1.15 * s, y - 1.1 * s), (x + 0.95 * s, y - 0.55 * s),
           (x + 0.85 * s, y - 0.62 * s), (x + 0.95 * s, y - 1.1 * s), (x + 0.7 * s, y - 1.6 * s), (x + 0.36 * s, y - 1.85 * s)]
    d.polygon(pts, fill=fill)


def centered(d, cx, y, text, font, fill):
    w = d.textlength(text, font=font)
    d.text((cx - w / 2, y), text, font=font, fill=fill)
    return w


def chalk(im, amount=0.18, seed=3):
    """Chalk texture: speckle the bright strokes and soften the edges a little."""
    rng = np.random.default_rng(seed)
    a = np.asarray(im).astype(np.float32)
    lum = a[..., :3].mean(axis=2, keepdims=True)
    noise = rng.random(lum.shape) < amount
    bright = lum > 120
    a[..., :3] = np.where(noise & bright, a[..., :3] * 0.62, a[..., :3])
    return Image.fromarray(a.clip(0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))


serif = lambda s: ImageFont.truetype(os.path.join(FONTS, 'DMSerifDisplay-Regular.ttf'), s)
hand = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Caveat-SemiBold.ttf'), s)
nunito = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Nunito-ExtraBold.ttf'), s)

# ------------------------------------------------------------------ facade sign face (3.3 x 1.18 m)
W, H = 2048, 732
im = Image.new('RGB', (W, H), hexc('#3A3436'))
d = ImageDraw.Draw(im)
# a faint inner border and a subtle vignette so the board reads as painted wood, not a flat colour
for k in range(40):
    d.rectangle([k, k, W - 1 - k, H - 1 - k], outline=tuple(int(c * (0.82 + 0.18 * k / 40)) for c in hexc('#3A3436')))
d.rounded_rectangle([46, 46, W - 47, H - 47], radius=36, outline=hexc('#D9B067'), width=7)
cream = hexc('#F7EBD3'); gold = hexc('#E3B868')
# the venue's name large, the approved "Restaurant & Bar" with its note beneath, a little rule between
size = 260
while d.textlength('The Harbour Lights', font=serif(size)) > W - 200: size -= 4
centered(d, W / 2, 70, 'The Harbour Lights', serif(size), cream)
f2 = serif(150)
w2 = d.textlength('Restaurant & Bar', font=f2)
x0 = W / 2 - (w2 + 120) / 2
d.line([(W / 2 - 330, 418), (W / 2 - 60, 418)], fill=gold, width=5); d.line([(W / 2 + 60, 418), (W / 2 + 330, 418)], fill=gold, width=5)
d.ellipse([W / 2 - 12, 406, W / 2 + 12, 430], fill=gold)
d.text((x0, 455), 'Restaurant & Bar', font=f2, fill=gold)
note(d, x0 + w2 + 62, 615, 40, gold)
im.save(os.path.join(TEX, 'T_RestSign.png'))

# ------------------------------------------------------------------ chalkboards
def board(name, title, lines, footer=None, seed=1, cloche=True):
    W, H = 1024, 1400
    im = Image.new('RGB', (W, H), hexc('#2E3330'))
    rng = random.Random(seed)
    d = ImageDraw.Draw(im)
    for _ in range(900):          # old chalk smudges
        x, y = rng.randrange(W), rng.randrange(H); r = rng.randrange(8, 60)
        d.ellipse([x - r, y - r, x + r, y + r], fill=tuple(min(255, c + rng.randrange(2, 9)) for c in hexc('#2E3330')))
    im = im.filter(ImageFilter.GaussianBlur(14)); d = ImageDraw.Draw(im)
    white = hexc('#F4F1E8'); gold = hexc('#F2C76E'); pink = hexc('#F2A6C2')
    centered(d, W / 2, 40, title, hand(190), white)
    y = 270
    if cloche:
        cx = W / 2
        d.arc([cx - 120, y - 10, cx + 120, y + 190], 180, 360, fill=gold, width=12)
        d.line([cx - 150, y + 92, cx + 150, y + 92], fill=gold, width=12)
        d.ellipse([cx - 16, y - 28, cx + 16, y + 4], outline=gold, width=8)
        y += 150
    for (item, price, col) in lines:
        f = hand(76)
        d.text((80, y), item, font=f, fill=white if col is None else col)
        if price:
            w = d.textlength(price, font=f)
            d.text((W - 80 - w, y), price, font=f, fill=gold)
            # dotted leader
            x = 80 + d.textlength(item, font=f) + 20
            while x < W - 100 - w:
                d.ellipse([x, y + 58, x + 7, y + 65], fill=(150, 150, 140)); x += 26
        y += 108
    if footer:
        centered(d, W / 2, H - 170, footer, hand(70), pink)
    chalk(im, seed=seed).save(os.path.join(TEX, name + '.png'))


board('T_RestMenuBoard', 'Menu', [
    ('Clam chowder', '9', None), ('Fish & chips', '12', None), ('Seafood linguine', '14', None),
    ('Chocolate lava cake', '7', None), ('Sparkling lemonade', '4', None), ('Berry spritzer', '5', None)],
    footer='Dancing every night!', seed=2)
board('T_RestStageBoard', 'Live music', [
    ('Drums, guitar', '', None), ('& good friends', '', None), ('', '', None), ('Coming soon!', '', hexc('#F2C76E'))],
    footer='Dance floor open', seed=5, cloche=False)

# ------------------------------------------------------------------ light beam (cone UV: u around, v along; tip at v = 1)
W, H = 64, 256
a = np.zeros((H, W, 4), np.float32)
v = np.linspace(1, 0, H)[:, None]             # image row 0 is v = 1 (the lamp)
u = np.linspace(0, 1, W)[None, :]
along = (v ** 1.6) * (0.25 + 0.75 * np.exp(-((1 - v) * 3.0)))
edge = 0.55 + 0.45 * np.cos((u - 0.5) * 2 * math.pi * 4) ** 2
a[..., 0:3] = 255
a[..., 3] = np.clip(along * edge * 255, 0, 255)
Image.fromarray(a.astype(np.uint8), 'RGBA').save(os.path.join(TEX, 'T_RestBeam.png'))


# ------------------------------------------------------------------ paintings (soft gradients, painterly shapes)
def painting(name, sky, hills, water, sun, seed):
    W, H = 640, 480
    rng = random.Random(seed)
    im = Image.new('RGB', (W, H))
    d = ImageDraw.Draw(im)
    for y in range(H):
        t = y / H
        c = tuple(int(sky[0][i] * (1 - t) + sky[1][i] * t) for i in range(3))
        d.line([(0, y), (W, y)], fill=c)
    if sun:
        d.ellipse([W * 0.62, H * 0.22, W * 0.62 + 90, H * 0.22 + 90], fill=hexc(sun))
    for k, (col, base, amp) in enumerate(hills):
        pts = [(0, H)]
        ph = rng.random() * 6
        for x in range(0, W + 20, 20):
            pts.append((x, H * base - amp * (0.6 * math.sin(x / 90 + ph) + 0.4 * math.sin(x / 37 + ph * 2))))
        pts.append((W, H))
        d.polygon(pts, fill=hexc(col))
    if water:
        d.rectangle([0, H * 0.74, W, H], fill=hexc(water))
        for _ in range(40):
            x = rng.randrange(W); y = rng.randrange(int(H * 0.76), H)
            d.line([x, y, x + rng.randrange(20, 60), y], fill=tuple(min(255, c + 30) for c in hexc(water)), width=3)
        # little sailboats
        for bx in (W * 0.25, W * 0.48):
            d.polygon([(bx, H * 0.73), (bx + 22, H * 0.62), (bx + 26, H * 0.73)], fill=(250, 248, 240))
            d.rectangle([bx - 6, H * 0.73, bx + 34, H * 0.745], fill=(120, 80, 60))
    im = im.filter(ImageFilter.GaussianBlur(1.6))
    im.save(os.path.join(TEX, name + '.png'))


painting('T_RestPainting_0', (hexc('#F6C88E'), hexc('#F3A7A0')), [('#8A7BA8', 0.62, 40), ('#5E7D6E', 0.72, 26)], '#6F9DB8', '#FFE7A8', 1)
painting('T_RestPainting_1', (hexc('#A9D3EA'), hexc('#EAF4F0')), [('#9DB7C9', 0.5, 60), ('#6E9A6A', 0.66, 34), ('#4F7C55', 0.8, 22)], None, None, 2)
painting('T_RestPainting_2', (hexc('#5E6FA8'), hexc('#F2A07B')), [('#3F4B6E', 0.66, 30)], '#3E5E86', '#FFD58A', 3)
# ------------------------------------------------------------------ the street seen through the front windows at dusk
W, H = 512, 576
im = Image.new('RGB', (W, H)); d = ImageDraw.Draw(im)
top, mid, low = hexc('#2C3A6E'), hexc('#7B6FA6'), hexc('#F1A97E')
for y in range(H):
    t = y / H
    c = [int(top[i] + (mid[i] - top[i]) * min(1, t / 0.6)) if t < 0.6 else int(mid[i] + (low[i] - mid[i]) * (t - 0.6) / 0.4) for i in range(3)]
    d.line([(0, y), (W, y)], fill=tuple(c))
# the houses across Beacon Avenue as soft silhouettes with lit windows, a lamp post, warm bokeh
rng = random.Random(9)
x = -20
while x < W:
    bw = rng.randrange(110, 170); bh = rng.randrange(170, 260)
    d.rectangle([x, H - bh, x + bw, H], fill=hexc(rng.choice(['#3E3F66', '#46426E', '#3A4468'])))
    d.polygon([(x - 8, H - bh), (x + bw / 2, H - bh - 46), (x + bw + 8, H - bh)], fill=hexc('#34345A'))
    for wy in range(H - bh + 30, H - 60, 64):
        for wx in range(x + 18, x + bw - 30, 46):
            if rng.random() < 0.7:
                d.rectangle([wx, wy, wx + 22, wy + 30], fill=hexc(rng.choice(['#FFD58A', '#FFC47A', '#FBE3A8'])))
    x += bw + rng.randrange(6, 20)
d.rectangle([W * 0.72, H * 0.35, W * 0.72 + 8, H], fill=hexc('#2A2A3E'))
d.ellipse([W * 0.72 - 18, H * 0.35 - 30, W * 0.72 + 26, H * 0.35 + 8], fill=hexc('#FFE2A0'))
im = im.filter(ImageFilter.GaussianBlur(5))
glow = Image.new('RGB', (W, H), (0, 0, 0)); g = ImageDraw.Draw(glow)
for _ in range(26):
    cx, cy, r = rng.randrange(W), rng.randrange(int(H * 0.45), H), rng.randrange(10, 30)
    g.ellipse([cx - r, cy - r, cx + r, cy + r], fill=hexc(rng.choice(['#8C6A3A', '#7A5A44', '#5E4C70'])))
glow = glow.filter(ImageFilter.GaussianBlur(6))
im = Image.fromarray(np.clip(np.asarray(im).astype(np.int32) + np.asarray(glow).astype(np.int32), 0, 255).astype(np.uint8))
im.save(os.path.join(TEX, 'T_RestWindowView.png'))
print('textures done')
