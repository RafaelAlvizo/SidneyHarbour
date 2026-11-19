"""Textures for the garden seating / tables items (gar_b)."""
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance
from dept_items.textures import tex, crop, circle_mask


@tex('T_DeptItem_gar_b_lace')
def lace():
    """The cast-iron lace of the round patio table top (the perspective ellipse stretched back to a circle), on a
    dark background outside the circle (the rim covers the edge)."""
    im = crop('dept_gar_black_patio_table', (0.160, 0.104, 0.840, 0.252), (512, 512))
    im = ImageEnhance.Contrast(im).enhance(1.2)
    out = Image.new('RGB', im.size, (40, 39, 42))
    m = Image.new('L', im.size, 0)
    ImageDraw.Draw(m).ellipse((10, 10, 501, 501), fill=255)
    out.paste(im, (0, 0), m.filter(ImageFilter.GaussianBlur(3)))
    return out


def _stripes(size, bands, bg):
    im = Image.new('RGB', (size, size), bg)
    d = ImageDraw.Draw(im)
    for x0, x1, c in bands:
        d.rectangle((int(x0 * size), 0, int(x1 * size), size), fill=c)
    # a faint woven grain so it reads as fabric
    g = Image.effect_noise((size, size), 18).convert('RGB')
    im = Image.blend(im, Image.composite(im, g, Image.new('L', (size, size), 230)), 0.5)
    return im.filter(ImageFilter.GaussianBlur(0.6))


@tex('T_DeptItem_gar_b_stripe_blue')
def stripe_blue():
    """Porch swing pillows: cream ticking with soft blue-grey stripes of mixed widths."""
    blue, blue_l = (138, 158, 196), (176, 190, 218)
    bands = []
    pat = [(0.03, 0.065, blue), (0.10, 0.115, blue_l), (0.15, 0.20, blue), (0.245, 0.26, blue_l),
           (0.30, 0.335, blue), (0.375, 0.39, blue_l)]
    for off in (0.0, 0.5):
        for a, b, c in pat:
            bands.append((a + off, b + off, c))
    return _stripes(256, bands, (240, 226, 200))


@tex('T_DeptItem_gar_b_stripe_navy')
def stripe_navy():
    """Nest chair pillow: cream with bold navy stripes."""
    navy = (66, 75, 112)
    bands = [(0.0, 0.10, navy), (0.30, 0.47, navy), (0.68, 0.85, navy)]
    return _stripes(256, bands, (242, 230, 206))
