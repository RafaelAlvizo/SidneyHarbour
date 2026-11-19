"""Textures for the stitching room items of b_sew_b.py (quilts, window views, cushion prints, drawn fabric tiles)."""
import math, random
from PIL import Image, ImageDraw, ImageFilter
from dept_items.textures import tex, crop, circle_mask, ref

LADDER = 'dept_sew_blanket_ladder'
SEAT = 'dept_sew_window_seat'


def _frac(rel, px_box):
    """Pixel box -> fraction box for crop()."""
    w, h = ref(rel).size
    return (px_box[0] / w, px_box[1] / h, px_box[2] / w, px_box[3] / h)


def _crop_px(rel, px_box, size):
    return crop(rel, _frac(rel, px_box), size)


def _erase_bands(im, xb=(), yb=(), pad=9):
    """Paint over the window mullions baked into a cropped view: each band (a, b) in pixels is replaced by a blend of
    the pixels just outside it, so a clean view stays behind the modelled mullions."""
    px = im.load(); w, h = im.size
    for a, b in xb:
        a, b = a - pad, b + pad
        a = max(1, a); b = min(w - 2, b)
        for y in range(h):
            l, r = px[a - 1, y], px[b + 1, y]
            for x in range(a, b + 1):
                t = (x - a + 1) / (b - a + 2)
                px[x, y] = tuple(int(l[k] + (r[k] - l[k]) * t) for k in range(3))
    for a, b in yb:
        a, b = a - pad, b + pad
        a = max(1, a); b = min(h - 2, b)
        for x in range(w):
            l, r = px[x, a - 1], px[x, b + 1]
            for y in range(a, b + 1):
                t = (y - a + 1) / (b - a + 2)
                px[x, y] = tuple(int(l[k] + (r[k] - l[k]) * t) for k in range(3))
    return im


# ------------------------------------------------------------------ quilts on the blanket ladder
@tex('T_DeptItem_sew_b_quilt_yellow')
def quilt_yellow():
    a = _crop_px(LADDER, (352, 232, 468, 420), (128, 256))
    im = Image.new('RGB', (256, 256))
    im.paste(a, (0, 0)); im.paste(a.transpose(Image.FLIP_LEFT_RIGHT), (128, 0))
    return im


@tex('T_DeptItem_sew_b_quilt_floral')
def quilt_floral():
    return _crop_px(LADDER, (345, 530, 690, 705), (256, 256))


@tex('T_DeptItem_sew_b_quilt_spools')
def quilt_spools():
    return _crop_px(LADDER, (305, 790, 670, 990), (256, 256))


@tex('T_DeptItem_sew_b_quilt_daisy')
def quilt_daisy():
    return _crop_px(LADDER, (290, 1060, 680, 1280), (256, 256))


# ------------------------------------------------------------------ embroidery
@tex('T_DeptItem_sew_b_hoop')
def hoop():
    im = _crop_px('dept_sew_embroidery_corner', (442, 177, 682, 417), (256, 256))
    return circle_mask(im, (240, 228, 204))


@tex('T_DeptItem_sew_b_flower_pillow')
def flower_pillow():
    """The armchair's embroidered cushion (drawn: in the reference the knit throw covers part of it)."""
    S = 512
    im = Image.new('RGB', (S, S), (243, 222, 180))
    d = ImageDraw.Draw(im)
    rng = random.Random(4)
    for _ in range(2600):                                  # linen weave speckle
        x, y = rng.randrange(S), rng.randrange(S)
        c = rng.choice([(236, 212, 168), (248, 230, 192)])
        d.point((x, y), fill=c)
    stem = (128, 140, 52)
    def leaf(cx, cy, ang, L=46, W=20):
        pts = []
        for k in range(13):
            t = k / 12 * 2 * math.pi
            u, v = math.cos(t) * L / 2, math.sin(t) * W / 2 * (1 - 0.3 * math.cos(t))
            ca, sa = math.cos(ang), math.sin(ang)
            pts.append((cx + u * ca - v * sa, cy + u * sa + v * ca))
        d.polygon(pts, fill=(124, 142, 56), outline=(98, 116, 40))
    def flower(cx, cy, r):
        for k in range(6):
            a = k / 6 * 2 * math.pi
            px, py = cx + math.cos(a) * r * 0.55, cy + math.sin(a) * r * 0.55
            d.ellipse((px - r * 0.48, py - r * 0.48, px + r * 0.48, py + r * 0.48), fill=(240, 128, 112), outline=(214, 100, 86))
        d.ellipse((cx - r * 0.3, cy - r * 0.3, cx + r * 0.3, cy + r * 0.3), fill=(250, 200, 60), outline=(226, 160, 40))
    base = (256, 430)
    for tip in ((150, 200), (256, 150), (370, 236), (196, 260), (330, 180)):
        d.line([base, ((base[0] + tip[0]) / 2 + 8, (base[1] + tip[1]) / 2), tip], fill=stem, width=9)
    d.line([base, (150, 470)], fill=stem, width=9); d.line([base, (370, 470)], fill=stem, width=9)
    for (x, y, a) in ((150, 470, 2.6), (370, 470, 0.5), (210, 360, 2.9), (310, 350, 0.2), (120, 320, 3.6), (400, 300, -0.3),
                      (240, 300, 2.2), (360, 150, -0.6), (176, 160, 3.9)):
        leaf(x, y, a)
    flower(150, 200, 70); flower(262, 140, 76); flower(372, 236, 72); flower(200, 290, 56)
    d.rectangle((6, 6, S - 7, S - 7), outline=(226, 196, 150), width=10)
    return im.filter(ImageFilter.SMOOTH)


# ------------------------------------------------------------------ window views
@tex('T_DeptItem_sew_b_view_sunny')
def view_sunny():
    """The woodland behind the white window: the whole opening, the baked-in mullions painted out."""
    rel = 'dept_sew_sunny_curtain_window'
    x0, y0, x1, y1 = 246, 335, 872, 955
    im = ref(rel).crop((x0, y0, x1, y1))
    im = _erase_bands(im, xb=[(371 - x0, 417 - x0), (702 - x0, 749 - x0)], yb=[(448 - y0, 513 - y0)])
    return im.resize((512, 512), Image.LANCZOS)


@tex('T_DeptItem_sew_b_view_garden')
def view_garden():
    """The garden behind the window seat (centre window opening, mullions painted out, cut above the cushions)."""
    x0, y0, x1, y1 = 420, 283, 843, 640
    im = ref(SEAT).crop((x0, y0, x1, y1))
    im = _erase_bands(im, xb=[(549 - x0, 566 - x0), (696 - x0, 712 - x0)], yb=[(438 - y0, 453 - y0), (593 - y0, 609 - y0)])
    return im.resize((512, 512), Image.LANCZOS)


@tex('T_DeptItem_sew_b_view_leaves')
def view_leaves():
    """The sunlit leaves behind the beige bay window."""
    return _crop_px('dept_sew_beige_bay_window', (462, 280, 738, 568), (256, 256))


# ------------------------------------------------------------------ cushion prints
@tex('T_DeptItem_sew_b_pillow_damask')
def pillow_damask():
    return _crop_px(SEAT, (225, 690, 330, 800), (256, 256))


@tex('T_DeptItem_sew_b_pillow_cream')
def pillow_cream():
    return _crop_px(SEAT, (370, 680, 490, 800), (256, 256))


# ------------------------------------------------------------------ drawn fabric tiles (seamless)
@tex('T_DeptItem_sew_b_curtain_floral')
def curtain_floral():
    """Beige drape with brown five-petal flowers, a seamless tile (the window seat's curtains)."""
    S = 256
    im = Image.new('RGB', (S, S), (238, 212, 170))
    d = ImageDraw.Draw(im)
    def flower(cx, cy, r):
        for ox in (-S, 0, S):
            for oy in (-S, 0, S):
                x, y = cx + ox, cy + oy
                for k in range(5):
                    a = k / 5 * 2 * math.pi + 0.3
                    px, py = x + math.cos(a) * r * 0.6, y + math.sin(a) * r * 0.6
                    d.ellipse((px - r * 0.45, py - r * 0.45, px + r * 0.45, py + r * 0.45), fill=(146, 112, 84))
                d.ellipse((x - r * 0.22, y - r * 0.22, x + r * 0.22, y + r * 0.22), fill=(232, 204, 160))
                d.line([(x + r * 0.7, y + r * 0.6), (x + r * 1.5, y + r * 1.4)], fill=(146, 112, 84), width=4)
    for (x, y, r) in ((40, 40, 26), (170, 70, 22), (100, 150, 28), (220, 190, 24), (30, 210, 20), (150, 240, 18)):
        flower(x, y, r)
    return im.filter(ImageFilter.SMOOTH)


@tex('T_DeptItem_sew_b_stripes')
def stripes():
    """Ticking stripes in caramel and cream, horizontal, a seamless tile (the beige bay window's drapes)."""
    S = 256
    im = Image.new('RGB', (S, S), (238, 206, 150))
    d = ImageDraw.Draw(im)
    n = 16
    for k in range(n):
        y = k * S / n
        d.rectangle((0, y, S, y + S / n * 0.5), fill=(214, 156, 92))
    rng = random.Random(2)
    px = im.load()
    for _ in range(4000):
        x, y = rng.randrange(S), rng.randrange(S)
        c = px[x, y]; e = rng.randint(-10, 10)
        px[x, y] = (max(0, min(255, c[0] + e)), max(0, min(255, c[1] + e)), max(0, min(255, c[2] + e)))
    return im


@tex('T_DeptItem_sew_b_gingham')
def gingham():
    S = 128
    im = Image.new('RGB', (S, S), (250, 236, 230))
    px = im.load()
    n = 8
    for y in range(S):
        for x in range(S):
            a = (x * n // S) % 2 == 0; b = (y * n // S) % 2 == 0
            px[x, y] = (226, 92, 98) if a and b else ((238, 166, 168) if a or b else (250, 236, 230))
    return im


@tex('T_DeptItem_sew_b_cutmat')
def cutmat():
    """A green self-healing cutting mat with its grid."""
    S = 256
    im = Image.new('RGB', (S, S), (110, 164, 136))
    d = ImageDraw.Draw(im)
    d.rectangle((0, 0, S - 1, S - 1), outline=(150, 196, 170), width=6)
    for k in range(1, 12):
        v = int(k * S / 12)
        d.line([(v, 6), (v, S - 6)], fill=(156, 200, 176), width=2)
        d.line([(6, v), (S - 6, v)], fill=(156, 200, 176), width=2)
    return im


@tex('T_DeptItem_sew_b_patchwork')
def patchwork():
    """The chair cushion's patchwork: coral floral, cream and pink gingham squares."""
    S = 256
    im = Image.new('RGB', (S, S), (246, 226, 206))
    d = ImageDraw.Draw(im)
    q = S // 3
    for i in range(3):
        for j in range(3):
            x0, y0 = i * q, j * q
            kind = (i + j) % 3
            if kind == 0:
                d.rectangle((x0, y0, x0 + q, y0 + q), fill=(236, 150, 128))
                for (fx, fy) in ((0.3, 0.3), (0.7, 0.65), (0.25, 0.8)):
                    cx, cy = x0 + fx * q, y0 + fy * q
                    for k in range(5):
                        a = k / 5 * 2 * math.pi
                        d.ellipse((cx + math.cos(a) * 7 - 6, cy + math.sin(a) * 7 - 6, cx + math.cos(a) * 7 + 6, cy + math.sin(a) * 7 + 6), fill=(250, 224, 206))
            elif kind == 1:
                d.rectangle((x0, y0, x0 + q, y0 + q), fill=(248, 232, 210))
                for (fx, fy) in ((0.35, 0.4), (0.7, 0.7)):
                    cx, cy = x0 + fx * q, y0 + fy * q
                    for k in range(5):
                        a = k / 5 * 2 * math.pi
                        d.ellipse((cx + math.cos(a) * 7 - 6, cy + math.sin(a) * 7 - 6, cx + math.cos(a) * 7 + 6, cy + math.sin(a) * 7 + 6), fill=(236, 140, 118))
                    d.ellipse((cx + 10, cy + 6, cx + 24, cy + 14), fill=(150, 170, 110))
            else:
                n = 6
                for a in range(n):
                    for b in range(n):
                        c = (240, 170, 160) if (a + b) % 2 else ((228, 120, 116) if a % 2 == 0 and b % 2 == 0 else (250, 222, 214))
                        d.rectangle((x0 + a * q / n, y0 + b * q / n, x0 + (a + 1) * q / n, y0 + (b + 1) * q / n), fill=c)
            d.rectangle((x0, y0, x0 + q, y0 + q), outline=(214, 170, 140), width=2)
    return im
