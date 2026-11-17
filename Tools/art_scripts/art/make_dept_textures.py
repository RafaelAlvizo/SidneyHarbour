"""Sidney Harbour Department Store textures (Python 3 + Pillow + numpy; run after make_dept_props.py and make_dept_furniture.py).

    python Tools/art_scripts/art/make_dept_textures.py <src dir> <repo root>

· T_<Id>_MS.png for every Meshy model (metallic in R, smoothness in A, the Standard shader's _MetallicGlossMap), packed from
  the delivered maps; colour and normal maps resized to the model's budget (a kettle never fills the screen);
· Resources/DepartmentStore/T_DeptSign_<Section>.png: the five cloud signs' faces (the section colour, a white icon, the name
  in Nunito), drawn in the very outline the sign model uses (dept_furniture.json "outline"), so the board and its face agree;
  the in-game shop window shows the same art;
· Resources/DepartmentStore/T_DeptIcon_<Section>.png: the white icons alone (the shop window's header);
· T_DeptPainting_0..3: warm landscapes for the framed pictures (hills and a river, the images' style);
· T_DeptRug_*: the rugs (cream with a border for furniture, olive for gardening and grocery, beige for cleaning);
· T_DeptGardenDay / T_DeptGardenDusk: the side street seen through the gardening section's windows.
"""
import sys, os, json, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

SRC, ROOT = sys.argv[1], sys.argv[2]
MODELS = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Models')
TEX = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Textures')
RES = os.path.join(ROOT, 'Assets/Sidney/Resources/DepartmentStore')
FONTS = os.path.join(ROOT, 'Assets/Sidney/Resources/Fonts')
os.makedirs(TEX, exist_ok=True); os.makedirs(RES, exist_ok=True)
BIG = {'dept_cream_sofa', 'dept_leather_sofa', 'dept_loveseat', 'dept_armchair', 'dept_bed', 'dept_tree_pot', 'dept_washer'}
SMALL = {'dept_gloves', 'dept_pruners', 'dept_soap_brush', 'dept_bananas', 'dept_grapes', 'dept_kettle', 'dept_spinach', 'dept_kale'}
SECTIONS = [('furniture', 'Furniture', '#E2722E'), ('appliances', 'Appliances', '#2F7FC1'), ('cleaning', 'Cleaning', '#A8448F'),
            ('gardening', 'Gardening', '#7E9A2E'), ('grocery', 'Grocery /\nFood', '#E4472F'), ('store', 'Department Store', '#C8632E')]


def hexc(h):
    h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def mix(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


nunito = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Nunito-ExtraBold.ttf'), s)
fredoka = lambda s: ImageFont.truetype(os.path.join(FONTS, 'Fredoka-Bold.ttf'), s)

# ------------------------------------------------------------------ Meshy model maps
props_path = os.path.join(MODELS, 'dept_props.json')
props = json.load(open(props_path)) if os.path.exists(props_path) else {}
for gid, info in props.items():
    tex = info['texture']; size = 1024 if gid in BIG else 512 if gid in SMALL else 1024
    d = os.path.join(SRC, info['src'])
    def load(key):
        try: return Image.open(os.path.join(d, info['maps'][key])).convert('L') if info['maps'].get(key) else None
        except OSError as e: print('  (no', key, 'map:', e.__class__.__name__, ')'); return None
    met, rough = load('metallic'), load('roughness')
    if met is not None or rough is not None:
        base = (met or rough).size
        m = np.asarray(met.resize(base)) if met else np.zeros(base[::-1], np.uint8)
        r = np.asarray(rough.resize(base)) if rough else np.full(base[::-1], 160, np.uint8)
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


# ------------------------------------------------------------------ icons (white, drawn at 4x and reduced)
def icon(kind, S=512, col=(255, 255, 255, 255)):
    im = Image.new('RGBA', (S, S), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    u = S / 100.0
    def R(x0, y0, x1, y1, r): d.rounded_rectangle([x0 * u, y0 * u, x1 * u, y1 * u], radius=r * u, fill=col)
    def E(x0, y0, x1, y1, c=col): d.ellipse([x0 * u, y0 * u, x1 * u, y1 * u], fill=c)
    def Pg(pts, c=col): d.polygon([(x * u, y * u) for x, y in pts], fill=c)
    hole = (0, 0, 0, 0)
    if kind == 'furniture':          # a sofa
        R(14, 30, 86, 62, 9)        # back
        R(6, 44, 26, 78, 8); R(74, 44, 94, 78, 8)      # arms
        R(20, 54, 80, 76, 6)        # seat
        d.line([(50 * u, 56 * u), (50 * u, 74 * u)], fill=hole, width=int(3 * u))
        R(12, 76, 20, 88, 2); R(80, 76, 88, 88, 2)
    elif kind == 'appliances':       # an oven
        R(14, 8, 86, 92, 9)
        R(21, 15, 79, 27, 4); d.rounded_rectangle([21 * u, 15 * u, 79 * u, 27 * u], radius=4 * u, fill=hole)
        for k in range(4): E(26 + k * 13, 17, 34 + k * 13, 25)
        d.rounded_rectangle([22 * u, 36 * u, 78 * u, 82 * u], radius=6 * u, fill=hole)
        R(30, 44, 70, 47, 1.5)
        d.rounded_rectangle([30 * u, 54 * u, 70 * u, 74 * u], radius=4 * u, outline=col, width=int(3.5 * u))
    elif kind == 'cleaning':         # a spray bottle
        Pg([(36, 8), (70, 8), (78, 16), (78, 22), (56, 22), (56, 32), (40, 32), (40, 22), (30, 22), (30, 14)])
        Pg([(30, 14), (14, 18), (14, 24), (30, 22)])
        Pg([(40, 32), (56, 32), (60, 44), (36, 44)])
        R(28, 42, 68, 94, 8)
        d.rounded_rectangle([36 * u, 58 * u, 60 * u, 80 * u], radius=4 * u, fill=hole)
    elif kind == 'gardening':        # a sprout
        d.line([(50 * u, 92 * u), (50 * u, 52 * u)], fill=col, width=int(7 * u))
        Pg([(50, 56), (40, 40), (24, 30), (8, 30), (12, 46), (24, 56), (40, 60)])
        Pg([(50, 50), (58, 30), (74, 16), (94, 14), (92, 32), (80, 46), (60, 52)])
        d.line([(16 * u, 33 * u), (44 * u, 54 * u)], fill=hole, width=int(2.4 * u))
        d.line([(88 * u, 20 * u), (56 * u, 46 * u)], fill=hole, width=int(2.4 * u))
    elif kind == 'store':            # a shopping bag
        R(16, 34, 84, 94, 8)
        d.arc([32 * u, 10 * u, 68 * u, 52 * u], 180, 360, fill=col, width=int(7 * u))
        E(29, 44, 37, 52, hole); E(63, 44, 71, 52, hole)
    elif kind == 'grocery':          # an apple
        E(10, 28, 58, 94); E(42, 28, 90, 94)
        E(30, 22, 70, 50, hole)
        E(24, 34, 52, 60); E(48, 34, 76, 60)
        d.line([(50 * u, 34 * u), (54 * u, 12 * u)], fill=col, width=int(6 * u))
        Pg([(56, 22), (66, 10), (82, 8), (78, 20), (64, 26)])
    return im


def text_center(d, cx, cy, text, font, fill, shadow=None, spacing=0):
    lines = text.split('\n')
    hs = [font.getbbox(l)[3] - font.getbbox(l)[1] for l in lines]
    asc = [font.getbbox(l)[1] for l in lines]
    total = sum(hs) + spacing * (len(lines) - 1)
    y = cy - total / 2
    for l, h, a in zip(lines, hs, asc):
        w = font.getlength(l)
        if shadow: d.text((cx - w / 2 + shadow[0], y - a + shadow[1]), l, font=font, fill=shadow[2])
        d.text((cx - w / 2, y - a), l, font=font, fill=fill)
        y += h + spacing


# ------------------------------------------------------------------ the cloud signs' faces
furn = json.load(open(os.path.join(MODELS, 'dept_furniture.json')))
sg = furn['dept_sign_furniture']
x0, x1, z0, z1 = sg['bounds']; outline = sg['outline']
W = 1600; H = int(round(W * (z1 - z0) / (x1 - x0)))
SS = 2
def to_px(x, z):     # the viewer looks at the face: +u is -x (see the sign's UVs)
    return ((1 - (x - x0) / (x1 - x0)) * W * SS, (1 - (z - z0) / (z1 - z0)) * H * SS)
for sid, name, hx in SECTIONS:
    base = hexc(hx)
    im = Image.new('RGB', (W * SS, H * SS), base)
    px = np.zeros((H * SS, W * SS, 3), np.float32)
    ys = np.linspace(0, 1, H * SS)[:, None]
    top, bot = np.array(mix(base, (255, 255, 255), 0.18), np.float32), np.array(mix(base, (0, 0, 0), 0.12), np.float32)
    px[:] = top * (1 - ys[..., None]) + bot * ys[..., None]
    im = Image.fromarray(px.clip(0, 255).astype(np.uint8), 'RGB')
    # a soft inner glow line just inside the outline, and a gloss band up top
    mask = Image.new('L', im.size, 0); md = ImageDraw.Draw(mask)
    md.polygon([to_px(x, z) for x, z in outline], fill=255)
    inner = mask.resize((mask.size[0] // 8, mask.size[1] // 8)).filter(ImageFilter.GaussianBlur(28 * SS / 8)).resize(mask.size, Image.BILINEAR)
    hl = Image.new('RGB', im.size, mix(base, (255, 255, 255), 0.35))
    edge = Image.eval(inner, lambda v: 0 if v > 250 else int(110 * (1 - abs(v - 150) / 150)) if v > 0 else 0)
    im = Image.composite(hl, im, edge)
    d = ImageDraw.Draw(im)
    isz = 230 if sid == 'store' else 330
    ic = icon(sid, S=int(isz * SS))
    shadow = Image.new('RGBA', ic.size, (0, 0, 0, 0)); shadow.putalpha(ic.split()[3].point(lambda a: int(a * 0.28)))
    shadow = shadow.filter(ImageFilter.GaussianBlur(6 * SS))
    two = '\n' in name
    icy = int(H * SS * (0.06 if two else 0.03 if sid == 'store' else 0.1))
    im.paste((0, 0, 0), (int(W * SS / 2 - ic.size[0] / 2 + 6 * SS), icy + 8 * SS), shadow)
    im.paste(ic, (int(W * SS / 2 - ic.size[0] / 2), icy), ic)
    if sid == 'store':
        text_center(d, W * SS / 2, H * SS * 0.6, 'Sidney Harbour', fredoka(int(120 * SS)), (255, 240, 214), shadow=(4 * SS, 6 * SS, mix(base, (0, 0, 0), 0.35)))
        text_center(d, W * SS / 2, H * SS * 0.79, name, nunito(int(150 * SS)), (255, 255, 255), shadow=(5 * SS, 8 * SS, mix(base, (0, 0, 0), 0.35)))
    else:
        f = nunito(int((185 if two else 250) * SS))
        text_center(d, W * SS / 2, H * SS * (0.66 if two else 0.7), name, f, (255, 255, 255), shadow=(5 * SS, 8 * SS, mix(base, (0, 0, 0), 0.35)), spacing=int(10 * SS))
    face = im.resize((W, H), Image.LANCZOS)
    face.save(os.path.join(RES, 'T_DeptSign_' + sid.capitalize() + '.png'))
    # the shop window's banner: the same face cut to the cloud, inside a white rim, on transparency
    pad = 40 * SS
    big = Image.new('RGBA', (W * SS + 2 * pad, H * SS + 2 * pad), (0, 0, 0, 0))
    poly = [(x + pad, y + pad) for x, y in (to_px(a, b) for a, b in outline)]
    m2 = Image.new('L', big.size, 0); ImageDraw.Draw(m2).polygon(poly, fill=255)
    rim = m2.copy(); rd = ImageDraw.Draw(rim)
    rd.line(poly + [poly[0]], fill=255, width=2 * 14 * SS, joint='curve')
    for p in poly: rd.ellipse([p[0] - 14 * SS, p[1] - 14 * SS, p[0] + 14 * SS, p[1] + 14 * SS], fill=255)
    big.paste((255, 255, 255, 255), (0, 0), rim)
    big.paste(im.convert('RGBA'), (pad, pad), m2.crop((pad, pad, pad + W * SS, pad + H * SS)))
    big.resize((big.size[0] // (2 * SS) * 1, big.size[1] // (2 * SS) * 1), Image.LANCZOS).save(os.path.join(RES, 'T_DeptBadge_' + sid.capitalize() + '.png'))
    icon(sid, S=1024).resize((256, 256), Image.LANCZOS).save(os.path.join(RES, 'T_DeptIcon_' + sid.capitalize() + '.png'))
    print('sign', sid, W, H)


# ------------------------------------------------------------------ paintings (warm landscapes)
def painting(seed, path, w=900, h=600):
    rng = random.Random(seed)
    im = Image.new('RGB', (w, h)); d = ImageDraw.Draw(im)
    sky_top, sky_bot = [((150, 200, 228), (250, 228, 196)), ((140, 190, 230), (246, 236, 210)), ((242, 196, 150), (252, 232, 196)), ((168, 206, 226), (238, 236, 214))][seed % 4]
    for y in range(h):
        d.line([(0, y), (w, y)], fill=mix(sky_top, sky_bot, min(1, y / (h * 0.6))))
    # sun and clouds
    sx = rng.uniform(0.2, 0.8) * w
    d.ellipse([sx - 40, h * 0.18 - 40, sx + 40, h * 0.18 + 40], fill=(255, 240, 200))
    for k in range(3):
        cx, cy = rng.uniform(0.1, 0.9) * w, rng.uniform(0.1, 0.3) * h
        for j in range(4): d.ellipse([cx + j * 30 - 50, cy - 18 - (j % 2) * 10, cx + j * 30 + 10, cy + 18], fill=(255, 250, 244))
    # far mountains, hills in layers
    layers = [((150, 170, 180), 0.42, 0.28), ((132, 172, 120), 0.52, 0.16), ((110, 160, 92), 0.62, 0.12), ((96, 146, 78), 0.74, 0.1)]
    if seed % 2 == 0: layers[0] = ((168, 180, 196), 0.36, 0.34)
    for col, base, amp in layers:
        pts = [(0, h)]
        ph = rng.uniform(0, 6); fq = rng.uniform(4, 8); fq2 = rng.uniform(9, 14)
        for x in range(0, w + 20, 20):
            y = h * base - amp * h * (0.5 + 0.38 * math.sin(x / w * fq + ph) + 0.12 * math.sin(x / w * fq2 + ph * 2))
            pts.append((x, y))
        pts.append((w, h)); d.polygon(pts, fill=col)
    # a winding river
    if seed % 4 != 2:
        pts_l, pts_r = [], []
        for k in range(30):
            t = k / 29; y = h * (0.58 + 0.42 * t); x = w * (0.5 + 0.18 * math.sin(t * 4 + seed)); ww = 6 + t * 120
            pts_l.append((x - ww, y)); pts_r.append((x + ww, y))
        d.polygon(pts_l + pts_r[::-1], fill=(120, 182, 214))
    # little trees
    for k in range(9):
        tx, ty = rng.uniform(0.02, 0.98) * w, rng.uniform(0.6, 0.9) * h; s = rng.uniform(14, 26) * (ty / h)
        d.rectangle([tx - 2, ty, tx + 2, ty + s * 0.8], fill=(110, 80, 50))
        d.ellipse([tx - s * 0.6, ty - s * 1.2, tx + s * 0.6, ty + s * 0.2], fill=(70, 128, 62))
    im = im.filter(ImageFilter.GaussianBlur(1.2))
    im.save(path)


for k in range(4):
    painting(k, os.path.join(TEX, 'T_DeptPainting_%d.png' % k))
print('paintings 4')


# ------------------------------------------------------------------ rugs
def rug(path, field, border, motif, w=1024, h=680, pattern='diamond'):
    im = Image.new('RGB', (w, h), border); d = ImageDraw.Draw(im)
    b = 60
    d.rectangle([b, b, w - b, h - b], fill=field)
    d.rectangle([b + 26, b + 26, w - b - 26, h - b - 26], outline=motif, width=8)
    d.rectangle([b + 46, b + 46, w - b - 46, h - b - 46], outline=mix(motif, field, 0.5), width=4)
    if pattern == 'diamond':
        for x in range(b + 110, w - b - 80, 90):
            for y in range(b + 110, h - b - 80, 90):
                d.polygon([(x, y - 16), (x + 16, y), (x, y + 16), (x - 16, y)], outline=mix(motif, field, 0.4), width=3)
    elif pattern == 'lines':
        for y in range(b + 100, h - b - 80, 40):
            d.line([(b + 90, y), (w - b - 90, y)], fill=mix(motif, field, 0.6), width=3)
    # a woven texture
    arr = np.asarray(im).astype(np.float32)
    rng = np.random.default_rng(3)
    arr *= (0.96 + 0.06 * rng.random((h, w, 1)))
    for y in range(0, h, 6): arr[y] *= 0.985
    Image.fromarray(arr.clip(0, 255).astype(np.uint8)).save(path)


rug(os.path.join(TEX, 'T_DeptRug_Cream.png'), (240, 228, 204), (226, 208, 176), (205, 178, 140))
rug(os.path.join(TEX, 'T_DeptRug_Olive.png'), (146, 156, 84), (236, 226, 196), (208, 196, 150), pattern='none')
rug(os.path.join(TEX, 'T_DeptRug_Beige.png'), (234, 214, 182), (246, 236, 214), (214, 190, 150), pattern='lines')
rug(os.path.join(TEX, 'T_DeptRug_Sand.png'), (228, 206, 170), (244, 232, 208), (200, 170, 128))
print('rugs 4')


# ------------------------------------------------------------------ the side street through the gardening windows
def street_view(path, dusk):
    w, h = 1024, 1024
    im = Image.new('RGB', (w, h)); d = ImageDraw.Draw(im)
    top, bot = ((112, 170, 226), (210, 232, 246)) if not dusk else ((70, 72, 130), (246, 166, 120))
    for y in range(h): d.line([(0, y), (w, y)], fill=mix(top, bot, y / (h * 0.75) if y < h * 0.75 else 1))
    rng = random.Random(5)
    # houses across the side street, trees in front
    for k in range(4):
        x = k * 270 - 40; hh = rng.randint(330, 420)
        col = [(246, 220, 196), (214, 230, 214), (246, 236, 214), (226, 214, 236)][k]
        if dusk: col = mix(col, (90, 80, 120), 0.35)
        d.rectangle([x, h - hh, x + 230, h], fill=col)
        d.polygon([(x - 14, h - hh), (x + 115, h - hh - 120), (x + 244, h - hh)], fill=(82, 92, 116) if not dusk else (60, 60, 92))
        for r in range(2):
            for c in range(2):
                wc = (176, 206, 222) if not dusk else (255, 214, 140)
                d.rectangle([x + 40 + c * 100, h - hh + 50 + r * 120, x + 90 + c * 100, h - hh + 130 + r * 120], fill=wc)
    for k in range(7):
        tx = k * 160 + rng.randint(-30, 30); ty = rng.randint(560, 640)
        g = (88, 150, 76) if not dusk else (58, 92, 70)
        d.rectangle([tx - 8, ty, tx + 8, h], fill=(110, 80, 56) if not dusk else (70, 56, 50))
        for j in range(5):
            d.ellipse([tx - 90 + rng.randint(-20, 20), ty - 160 + j * 30 + rng.randint(-15, 15), tx + 90 + rng.randint(-20, 20), ty + 10 + j * 20], fill=mix(g, (255, 255, 255), j * 0.04))
    d.rectangle([0, h - 90, w, h], fill=(150, 196, 110) if not dusk else (80, 110, 80))
    im = im.filter(ImageFilter.GaussianBlur(2.0))
    im.save(path)


street_view(os.path.join(TEX, 'T_DeptGardenDay.png'), False)
street_view(os.path.join(TEX, 'T_DeptGardenDusk.png'), True)
print('views 2')
print('textures done')
