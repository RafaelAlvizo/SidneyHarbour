"""Morning Tide Coffee House textures (Python 3 + Pillow + numpy; run after make_cafe_props.py).

    python Tools/art_scripts/art/make_cafe_textures.py <src dir> <repo root>

· T_<Id>_MS.png for every Meshy model: metallic in R, smoothness (1 - roughness) in A (the Standard shader's
  _MetallicGlossMap layout), packed from the delivered maps; the little props are resized (a latte never fills the screen);
· T_CafeSign: the facade sign face, "Morning Tide" over "Coffee House" (DM Serif Display, Nunito) on the chocolate board;
· T_CafeMenu: the menu board over the counter, chalk (Caveat): the counter's real menu (coffee, London fog, scones, bread);
· T_CafeAFrame: the pavement chalkboard;
· T_CafePainting_0..2: three warm coffee paintings for the walls (a latte with a heart, a cappuccino, beans and leaves);
· T_CafeRug, T_CafeMat: the lounge rug and the doormat;
· T_CafeWindowDay / T_CafeWindowDusk: Beacon Avenue as seen through the front windows (the game swaps them by the hour).
"""
import sys, os, json, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

SRC, ROOT = sys.argv[1], sys.argv[2]
MODELS = os.path.join(ROOT, 'Assets/Sidney/CoffeeShop/Models')
TEX = os.path.join(ROOT, 'Assets/Sidney/CoffeeShop/Textures')
FONTS = os.path.join(ROOT, 'Assets/Sidney/Resources/Fonts')
SIZE = {'cafe_latte': 512, 'cafe_muffin': 512, 'cafe_cookies': 1024, 'cafe_cake': 1024, 'cafe_hydrangea': 1024, 'cafe_espresso': 2048}
os.makedirs(TEX, exist_ok=True)


def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


# ------------------------------------------------------------------ model maps
props = json.load(open(os.path.join(MODELS, 'cafe_props.json')))
for gid, info in props.items():
    tex = info['texture']; size = SIZE.get(gid, 1024)
    d = os.path.join(SRC, info['src'])
    met = Image.open(os.path.join(d, info['maps']['metallic'])).convert('L') if info['maps'].get('metallic') else None
    rough = Image.open(os.path.join(d, info['maps']['roughness'])).convert('L') if info['maps'].get('roughness') else None
    if met is not None or rough is not None:
        base = (met or rough).size
        m = np.asarray(met.resize(base)) if met else np.zeros(base[::-1], np.uint8)
        r = np.asarray(rough.resize(base)) if rough else np.full(base[::-1], 160, np.uint8)
        smooth = (255 - r.astype(np.float32)) * 0.85          # a touch less glossy: the toy town is soft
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

serif = lambda s: ImageFont.truetype(os.path.join(FONTS, 'DMSerifDisplay-Regular.ttf'), s)
hand = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Caveat-SemiBold.ttf'), s)
nunito = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Nunito-ExtraBold.ttf'), s)
lora = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Lora-Medium.ttf'), s)


def centered(d, cx, y, text, font, fill, spacing=0):
    if spacing:
        w = sum(d.textlength(c, font=font) for c in text) + spacing * (len(text) - 1)
        x = cx - w / 2
        for c in text:
            d.text((x, y), c, font=font, fill=fill); x += d.textlength(c, font=font) + spacing
        return w
    w = d.textlength(text, font=font)
    d.text((cx - w / 2, y), text, font=font, fill=fill)
    return w


def chalk(im, amount=0.18, seed=3):
    rng = np.random.default_rng(seed)
    a = np.asarray(im).astype(np.float32)
    lum = a[..., :3].mean(axis=2, keepdims=True)
    noise = rng.random(lum.shape) < amount
    a[..., :3] = np.where(noise & (lum > 120), a[..., :3] * 0.62, a[..., :3])
    return Image.fromarray(a.clip(0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))


def chalk_ground(W, H, seed, base='#2F2A26'):
    rng = random.Random(seed)
    im = Image.new('RGB', (W, H), hexc(base)); d = ImageDraw.Draw(im)
    for _ in range(int(W * H / 1500)):
        x, y = rng.randrange(W), rng.randrange(H); r = rng.randrange(8, 60)
        d.ellipse([x - r, y - r, x + r, y + r], fill=tuple(min(255, c + rng.randrange(2, 9)) for c in hexc(base)))
    return im.filter(ImageFilter.GaussianBlur(14))


def cup_icon(d, cx, cy, s, col, width=None, steam=True):
    """A coffee cup on its saucer in outline (chalk or gold leaf)."""
    w = width or max(3, int(s * 0.07))
    d.arc([cx - s * 0.62, cy + s * 0.32, cx + s * 0.62, cy + s * 0.62], 0, 180, fill=col, width=w)          # saucer
    d.line([cx - s * 0.62, cy + s * 0.47, cx + s * 0.62, cy + s * 0.47], fill=col, width=w)
    d.polygon([(cx - s * 0.42, cy - s * 0.12), (cx + s * 0.42, cy - s * 0.12), (cx + s * 0.3, cy + s * 0.42), (cx - s * 0.3, cy + s * 0.42)], outline=col, width=w)
    d.arc([cx + s * 0.28, cy - s * 0.04, cx + s * 0.62, cy + s * 0.26], 270, 90, fill=col, width=w)          # handle
    if steam:
        for k, dx in enumerate((-0.18, 0.0, 0.18)):
            pts = [(cx + s * dx + math.sin(t * 0.9 + k) * s * 0.06, cy - s * 0.2 - t * s * 0.07) for t in range(8)]
            d.line(pts, fill=col, width=max(2, w - 1), joint='curve')


def leaf(d, x, y, length, angle, col):
    a = math.radians(angle)
    pts = []
    for k in range(13):
        t = k / 12
        wv = math.sin(t * math.pi) * length * 0.22
        pts.append((x + math.cos(a) * t * length - math.sin(a) * wv, y + math.sin(a) * t * length + math.cos(a) * wv))
    for k in range(12, -1, -1):
        t = k / 12
        wv = -math.sin(t * math.pi) * length * 0.22
        pts.append((x + math.cos(a) * t * length - math.sin(a) * wv, y + math.sin(a) * t * length + math.cos(a) * wv))
    d.polygon(pts, fill=col)


# ------------------------------------------------------------------ the facade sign (3.84 x 2.1 m: the board's rectangle)
W, H = 2048, 1120
board = hexc('#3B2418'); cream = hexc('#F7EBD3'); gold = hexc('#E6B85C')
im = Image.new('RGB', (W, H), board)
d = ImageDraw.Draw(im)
for k in range(30):        # a soft painted-wood vignette towards the edges
    d.rectangle([k, k, W - 1 - k, H - 1 - k], outline=tuple(int(c * (0.86 + 0.14 * k / 30)) for c in board))
size = 330
while d.textlength('Morning Tide', font=serif(size)) > W - 300: size -= 4
centered(d, W / 2, 150, 'Morning Tide', serif(size), cream)
y = 690
tw = centered(d, W / 2, y - 76, 'COFFEE HOUSE', nunito(116), gold, spacing=22)
d.line([(W / 2 - tw / 2 - 190, y), (W / 2 - tw / 2 - 50, y)], fill=gold, width=7); d.line([(W / 2 + tw / 2 + 50, y), (W / 2 + tw / 2 + 190, y)], fill=gold, width=7)
centered(d, W / 2, 850, 'SIDNEY HARBOUR', nunito(64), hexc('#D9C29A'), spacing=16)
im.save(os.path.join(TEX, 'T_CafeSign.png'))

# ------------------------------------------------------------------ the menu board (2.54 x 1.14 m): the counter's real menu
W, H = 2048, 920
im = chalk_ground(W, H, 2); d = ImageDraw.Draw(im)
white = hexc('#F4F1E8'); amber = hexc('#F2C76E'); pink = hexc('#F2B5A6')
centered(d, W / 2, 26, 'Morning Tide', hand(150), white)
def column(x0, x1, title, rows, y):
    centered(d, (x0 + x1) / 2, y, title, hand(104), amber)
    d.line([((x0 + x1) / 2 - 170, y + 128), ((x0 + x1) / 2 + 170, y + 128)], fill=amber, width=5)
    y += 170
    for item, price in rows:
        f = hand(84)
        d.text((x0, y), item, font=f, fill=white)
        w = d.textlength(price, font=f)
        d.text((x1 - w, y), price, font=f, fill=amber)
        x = x0 + d.textlength(item, font=f) + 24
        while x < x1 - w - 30:
            d.ellipse([x, y + 64, x + 7, y + 71], fill=(150, 146, 136)); x += 28
        y += 120
column(150, 930, 'Coffee & tea', [('Cup of coffee', '5'), ('London fog', '5')], 200)
column(1118, 1898, 'From the oven', [('Blueberry scone', '4'), ('Sourdough loaf', '7')], 200)
d.line([(W / 2, 230), (W / 2, 640)], fill=(120, 116, 108), width=3)
centered(d, W / 2, 720, "Ask Rosa about today's bakes", hand(86), pink)
chalk(im, seed=2).save(os.path.join(TEX, 'T_CafeMenu.png'))

# ------------------------------------------------------------------ the pavement A-frame (0.56 x 0.78 m)
W, H = 720, 1000
im = chalk_ground(W, H, 5); d = ImageDraw.Draw(im)
centered(d, W / 2, 40, 'Good morning!', hand(96), pink)
cup_icon(d, W / 2, 360, 300, white, width=11)
centered(d, W / 2, 560, 'Fresh coffee', hand(104), white)
centered(d, W / 2, 680, '& warm pastries', hand(86), amber)
centered(d, W / 2, 840, 'Come on in', hand(92), white)
chalk(im, seed=5).save(os.path.join(TEX, 'T_CafeAFrame.png'))


# ------------------------------------------------------------------ paintings (0.55 x 0.75, portrait)
def painting(name, bg, kind, seed):
    W, H = 600, 820
    rng = random.Random(seed)
    im = Image.new('RGB', (W, H)); d = ImageDraw.Draw(im)
    for y in range(H):
        t = y / H
        d.line([(0, y), (W, y)], fill=tuple(int(bg[0][i] * (1 - t) + bg[1][i] * t) for i in range(3)))
    beans = hexc('#4A2C1A')
    for _ in range(26 if kind != 'beans' else 70):
        x, y = rng.randrange(20, W - 20), rng.randrange(int(H * 0.68), H - 10) if kind != 'beans' else rng.randrange(20, H - 20)
        a = rng.uniform(0, 180)
        bean = Image.new('RGBA', (60, 40)); bd = ImageDraw.Draw(bean)
        bd.ellipse([4, 4, 56, 36], fill=beans + (255,)); bd.arc([10, 6, 50, 34], 200, 340, fill=(30, 18, 10, 255), width=4)
        im.paste(bean.rotate(a, expand=True), (x - 30, y - 20), bean.rotate(a, expand=True))
    d = ImageDraw.Draw(im)
    if kind in ('latte', 'cappuccino'):
        cx, cy = W / 2, H * 0.52
        d.ellipse([cx - 230, cy + 120, cx + 230, cy + 200], fill=hexc('#F6EEDF'))                     # saucer
        d.ellipse([cx - 150, cy + 130, cx + 150, cy + 175], fill=hexc('#E9DCC6'))
        d.chord([cx - 170, cy - 100, cx + 170, cy + 180], 0, 180, fill=hexc('#FBF5EA'))                # cup body
        d.rectangle([cx - 170, cy - 40, cx + 170, cy + 40], fill=hexc('#FBF5EA'))
        d.arc([cx + 140, cy - 30, cx + 240, cy + 80], 270, 90, fill=hexc('#FBF5EA'), width=26)        # handle
        d.ellipse([cx - 170, cy - 85, cx + 170, cy + 5], fill=hexc('#F3E9D8'))
        d.ellipse([cx - 150, cy - 75, cx + 150, cy - 5], fill=hexc('#B7783E'))                        # the coffee
        if kind == 'latte':
            hx, hy = cx, cy - 42
            d.ellipse([hx - 52, hy - 30, hx + 2, hy + 14], fill=hexc('#FBF2E2')); d.ellipse([hx - 2, hy - 30, hx + 52, hy + 14], fill=hexc('#FBF2E2'))
            d.polygon([(hx - 50, hy - 2), (hx + 50, hy - 2), (hx, hy + 30)], fill=hexc('#FBF2E2'))
        else:
            d.ellipse([cx - 120, cy - 66, cx + 120, cy - 14], fill=hexc('#F4E6CE'))
            for _ in range(60):
                x, y = rng.uniform(cx - 90, cx + 90), rng.uniform(cy - 58, cy - 22)
                d.ellipse([x - 3, y - 2, x + 3, y + 2], fill=hexc('#9A5A2A'))
            d.rounded_rectangle([cx + 120, cy + 110, cx + 260, cy + 128], 8, fill=hexc('#8A4A22'))    # a cinnamon stick
        for k in range(3):
            pts = [(cx - 50 + k * 50 + math.sin(t * 0.8 + k) * 14, cy - 110 - t * 22) for t in range(8)]
            d.line(pts, fill=hexc('#FFF8EC'), width=8, joint='curve')
    else:
        for k in range(7):
            leaf(d, W * 0.3 + k * 30, H * 0.3 + k * 50, 170, -40 + k * 18, hexc(['#5E8C4A', '#6FA05A', '#4E7A3C'][k % 3]))
        d.ellipse([W * 0.42, H * 0.18, W * 0.62, H * 0.32], fill=hexc('#C9423A'))                     # a coffee cherry or two
        d.ellipse([W * 0.55, H * 0.24, W * 0.72, H * 0.36], fill=hexc('#A8322C'))
    im = im.filter(ImageFilter.GaussianBlur(1.4))
    im.save(os.path.join(TEX, name + '.png'))


painting('T_CafePainting_0', (hexc('#7A4A2B'), hexc('#5A3420')), 'latte', 1)
painting('T_CafePainting_1', (hexc('#C98A4E'), hexc('#8C5A32')), 'cappuccino', 2)
painting('T_CafePainting_2', (hexc('#E9D7B6'), hexc('#C9A77A')), 'beans', 3)

# ------------------------------------------------------------------ the lounge rug and the doormat
W, H = 1024, 1024
im = Image.new('RGB', (W, H), hexc('#EFE2C8')); d = ImageDraw.Draw(im)
for k, (m, col) in enumerate([(30, '#C9A77A'), (54, '#EFE2C8'), (70, '#B9895A'), (90, '#EFE2C8')]):
    d.rounded_rectangle([m, m, W - m, H - m], 40, outline=hexc(col), width=12 if k % 2 == 0 else 8)
for i in range(16):
    a = i * math.pi / 8
    for r in (150, 260):
        x, y = W / 2 + math.cos(a) * r, H / 2 + math.sin(a) * r
        d.ellipse([x - 16, y - 16, x + 16, y + 16], fill=hexc('#D9BE92'))
d.ellipse([W / 2 - 90, H / 2 - 90, W / 2 + 90, H / 2 + 90], outline=hexc('#C9A77A'), width=10)
for x in range(110, W - 110, 64):
    d.line([(x, 110), (x + 32, 140)], fill=hexc('#D9BE92'), width=6); d.line([(x, H - 110), (x + 32, H - 140)], fill=hexc('#D9BE92'), width=6)
noise = (np.random.default_rng(1).random((H, W, 1)) * 18 - 9)
im = Image.fromarray(np.clip(np.asarray(im).astype(np.float32) + noise, 0, 255).astype(np.uint8))
im.save(os.path.join(TEX, 'T_CafeRug.png'))
W, H = 1024, 512
im = Image.new('RGB', (W, H), hexc('#B98A55')); d = ImageDraw.Draw(im)
d.rounded_rectangle([24, 24, W - 24, H - 24], 30, outline=hexc('#6E4A2E'), width=18)
centered(d, W / 2, H / 2 - 70, 'welcome', lora(120), hexc('#5A3A22'))
noise = (np.random.default_rng(2).random((H, W, 1)) * 30 - 15)
Image.fromarray(np.clip(np.asarray(im).astype(np.float32) + noise, 0, 255).astype(np.uint8)).save(os.path.join(TEX, 'T_CafeMat.png'))


# ------------------------------------------------------------------ Beacon Avenue through the front windows (day, dusk)
def street(name, sky, lit, seed):
    W, H = 768, 640
    rng = random.Random(seed)
    im = Image.new('RGB', (W, H)); d = ImageDraw.Draw(im)
    for y in range(H):
        t = y / H
        d.line([(0, y), (W, y)], fill=tuple(int(sky[0][i] * (1 - t) + sky[1][i] * t) for i in range(3)))
    ground = int(H * 0.8)
    x = -30
    fronts = ['#F2D7A6', '#C9DDE8', '#F4CFC2', '#D9E5C4', '#F7EAD0', '#E8C9A0'] if not lit else ['#8C7A8E', '#7A7896', '#94808C', '#7E8A8C']
    while x < W:
        bw = rng.randrange(150, 230); bh = rng.randrange(260, 380)
        col = hexc(rng.choice(fronts))
        d.rectangle([x, ground - bh, x + bw, ground], fill=col)
        d.polygon([(x - 10, ground - bh), (x + bw / 2, ground - bh - 60), (x + bw + 10, ground - bh)], fill=hexc('#5B5E78' if not lit else '#3E3C58'))
        for wy in range(ground - bh + 40, ground - 140, 80):
            for wx in range(x + 22, x + bw - 40, 56):
                d.rectangle([wx, wy, wx + 30, wy + 42], fill=hexc('#FFD58A') if lit and rng.random() < 0.7 else hexc('#BFD8E6' if not lit else '#55557A'))
        # a shopfront with an awning
        aw = hexc(rng.choice(['#3E7461', '#B0503F', '#2F6A93', '#E0A43A']))
        for k in range(int(bw / 24)):
            d.rectangle([x + 10 + k * 24, ground - 132, x + 22 + k * 24, ground - 104], fill=aw if k % 2 == 0 else hexc('#FBF1E0'))
        d.rectangle([x + 16, ground - 100, x + bw - 16, ground - 10], fill=hexc('#FFE2A6') if lit else hexc('#9FC4D4'))
        x += bw + rng.randrange(4, 14)
    d.rectangle([0, ground, W, H], fill=hexc('#D9C9A8' if not lit else '#6E6478'))                       # the pavement
    d.rectangle([0, ground + 40, W, H], fill=hexc('#9A97A8' if not lit else '#4E4A60'))                   # the road
    # a lamp post and a cherry tree on the near pavement
    lx = int(W * 0.7)
    d.rectangle([lx, int(H * 0.36), lx + 10, H], fill=hexc('#2A2A30'))
    d.ellipse([lx - 20, int(H * 0.36) - 34, lx + 30, int(H * 0.36) + 6], fill=hexc('#FFE2A0' if lit else '#E8E2C8'))
    tx = int(W * 0.18)
    d.rectangle([tx, int(H * 0.55), tx + 22, H], fill=hexc('#6B4A3A'))
    for _ in range(26):
        r = rng.randrange(40, 80)
        cx, cy = tx + rng.randrange(-110, 130), int(H * 0.42) + rng.randrange(-80, 60)
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=hexc(rng.choice(['#F4B6C9', '#F7C6D4', '#EFA6BD'] if not lit else ['#8E6A86', '#9A7590'])))
    im = im.filter(ImageFilter.GaussianBlur(4))
    if lit:
        glow = Image.new('RGB', (W, H)); g = ImageDraw.Draw(glow)
        for _ in range(30):
            cx, cy, r = rng.randrange(W), rng.randrange(int(H * 0.4), H), rng.randrange(10, 30)
            g.ellipse([cx - r, cy - r, cx + r, cy + r], fill=hexc(rng.choice(['#8C6A3A', '#7A5A44', '#5E4C70'])))
        glow = glow.filter(ImageFilter.GaussianBlur(6))
        im = Image.fromarray(np.clip(np.asarray(im).astype(np.int32) + np.asarray(glow).astype(np.int32), 0, 255).astype(np.uint8))
    im.save(os.path.join(TEX, name + '.png'))


street('T_CafeWindowDay', (hexc('#8EC3EC'), hexc('#E4F1F8')), False, 11)
street('T_CafeWindowDusk', (hexc('#2C3A6E'), hexc('#F1A97E')), True, 11)
print('textures done')
