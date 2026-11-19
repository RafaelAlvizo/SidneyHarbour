"""Textures for the bedroom items of b_bed_a.py (quilt prints, the dehumidifier's humidity display).

The quilt prints are seamless repeats re-composed from the reference: flowers and vine sprigs are cut out of the flat,
evenly lit part of the printed quilt with a soft oval mask and scattered (with wrap-around) over the quilt's own
cream ground, so the print tiles without seams or mirror lines.
"""
from PIL import Image, ImageDraw, ImageFilter, ImageStat
from dept_items.textures import tex, crop, circle_mask, ref


def _patch(src, c, w, h, scale):
    """A soft-edged cut-out of src centred at c (pixels) of size w x h, scaled; returns (image, mask)."""
    im = src.crop((int(c[0] - w / 2), int(c[1] - h / 2), int(c[0] + w / 2), int(c[1] + h / 2)))
    W, H = max(8, int(w * scale)), max(8, int(h * scale))
    im = im.resize((W, H), Image.LANCZOS)
    m = Image.new('L', (W, H), 0)
    ix, iy = int(W * 0.1), int(H * 0.1)
    ImageDraw.Draw(m).ellipse((ix, iy, W - ix, H - iy), fill=255)
    m = m.filter(ImageFilter.GaussianBlur(min(W, H) * 0.07))
    return im, m


def _scatter(src, patches, places, size=512, scale=1.0):
    """Paste patches[k] at each (k, x, y) of places on a ground of the source's median colour, wrapping at the edges."""
    cut = [_patch(src, p[0], p[1], p[2], scale) for p in patches]
    # the ground: the median of the cream (bright, warm) pixels of the cut-outs, so the soft edges vanish into it
    px = [q for im, _ in cut for q in im.getdata() if q[0] > 175 and q[0] - q[2] > 22]
    bg = tuple(sorted(q[i] for q in px)[len(px) // 2] for i in range(3))
    out = Image.new('RGB', (size, size), bg)
    for k, x, y in places:
        im, m = cut[k]
        for dx in (-size, 0, size):
            for dy in (-size, 0, size):
                out.paste(im, (int(x - im.width / 2) + dx, int(y - im.height / 2) + dy), m)
    return out


@tex('T_DeptItem_bed_a_hydrangea')
def hydrangea():
    """The blue hydrangea quilt: blue hydrangea heads and olive leafy vines on cream (about 0.9 m per repeat)."""
    src = ref('dept_bed_blue_floral_bed')
    patches = [((870, 712), 175, 145),       # 0 hydrangea with leaves
               ((1140, 674), 150, 92),       # 1 hydrangea (upper)
               ((632, 765), 140, 120),       # 2 hydrangea (left)
               ((1000, 725), 120, 150),      # 3 vine
               ((1285, 715), 110, 150),      # 4 vine
               ((720, 700), 110, 110)]       # 5 vine
    places = [(3, 352, 40), (4, 96, 210), (5, 410, 330), (3, 180, 455), (4, 250, 110), (5, 20, 390), (4, 480, 220),
              (0, 100, 70), (1, 360, 190), (2, 170, 320), (0, 420, 450), (1, 250, 470)]
    return _scatter(src, patches, places, scale=1.25)


@tex('T_DeptItem_bed_a_coralquilt')
def coral_quilt():
    """The coral flower quilt: coral five-petal flowers and olive sprigs on cream (about 0.7 m per repeat)."""
    src = ref('dept_bed_coral_flower_bed')
    patches = [((652, 512), 100, 70),        # 0 flower
               ((535, 632), 100, 95),        # 1 flower
               ((755, 675), 105, 100),       # 2 flower
               ((930, 567), 115, 90),        # 3 flower
               ((670, 600), 95, 85),         # 4 sprig
               ((840, 600), 85, 85),         # 5 sprig
               ((1030, 625), 85, 95),        # 6 sprig
               ((560, 560), 70, 70)]         # 7 sprig
    places = [(4, 250, 40), (5, 480, 120), (6, 120, 200), (7, 360, 260), (4, 20, 330), (5, 250, 420), (6, 470, 470),
              (7, 130, 470), (5, 380, 30),
              (0, 90, 70), (1, 350, 150), (2, 200, 300), (3, 450, 330), (0, 60, 420), (1, 330, 480)]
    return _scatter(src, patches, places, scale=1.5)


@tex('T_DeptItem_bed_a_humidity')
def humidity():
    """The glowing '45 % Humidity' ring on the coral front of the dehumidifier."""
    im = crop('dept_bed_dehumidifier', (0.29, 0.24, 0.50, 0.38), (256, 256))
    return circle_mask(im, bg=(229, 154, 136))
