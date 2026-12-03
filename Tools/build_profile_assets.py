"""Builds the images of the My Profile screen (Assets/Sidney/Resources/UI/Profile/) from the approved reference frames and the supplied art.

    python Tools/build_profile_assets.py

Inputs (all in Docs/profile-screen/reference/, copied there from the Design Team's hand-off):
  frame-profile.jpg, frame-edit-profile.jpg, frame-more-options.jpg   the three 1920 x 1080 frames
  supplied-guilloche.png, supplied-stamp.png, supplied-grandma.png, supplied-grandpa.png   the four supplied pictures

The supplied pictures are used as they are (the stamp is only reduced to 3x its size on screen).  Everything the design shows only as pixels
(the background motif, the flag, the coins, the plus, the arrow, the cross, the star, the dashed rule, the header's soft gradient) is lifted from the
frames at 1:1: glyphs become masks (alpha = how far a pixel is between the background and the glyph colour) that the stylesheet tints.
Needs Pillow.  Texture settings (sprite, uncompressed, no mipmaps) are written next to every PNG so the import is the same on every machine.
"""
import hashlib
import os
import re
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "profile-screen", "reference")
OUT = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Profile")
TEMPLATE_META = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Login", "avatar-grandpa.png.meta")
os.makedirs(OUT, exist_ok=True)

f7 = Image.open(os.path.join(REF, "frame-profile.jpg")).convert("RGB")
f5 = Image.open(os.path.join(REF, "frame-edit-profile.jpg")).convert("RGB")
f6 = Image.open(os.path.join(REF, "frame-more-options.jpg")).convert("RGB")


def write_meta(name, size):
    """A texture meta in the shape Unity writes for the project's other UI sprites (Login/avatar-grandpa.png.meta is the template)."""
    text = open(TEMPLATE_META, encoding="utf-8").read()
    h = hashlib.md5(("profile/" + name).encode()).hexdigest()
    uid = int(h[:15], 16)
    text = re.sub(r"^guid: \w+", "guid: " + h, text, count=1, flags=re.M)
    text = text.replace("avatar-grandpa_0", os.path.splitext(name)[0] + "_0")
    text = re.sub(r"(213: )\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(internalID: )(?!0\b)\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(avatar-grandpa_0|%s_0): \d+" % os.path.splitext(name)[0], r"\1: %d" % uid, text)
    text = re.sub(r"(spriteID: )(?!\s*$)[0-9a-f]{32}", r"\g<1>%s0800000000000000" % h[16:32], text)
    text = re.sub(r"width: 192", "width: %d" % size[0], text)
    text = re.sub(r"height: 192", "height: %d" % size[1], text)
    with open(os.path.join(OUT, name + ".meta"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def save(img, name):
    img.save(os.path.join(OUT, name))
    write_meta(name, img.size)
    print("wrote", name, img.size)


def ramp(px, bg, fg, ch=0):
    span = fg[ch] - bg[ch]
    return max(0, min(255, round((px[ch] - bg[ch]) / span * 255)))


def lift(img, box, bg, fg, color=(255, 255, 255), ch=0):
    """box = x0, y0, x1, y1 inclusive; returns a (w x h) RGBA mask of the glyph in `color`."""
    x0, y0, x1, y1 = box
    out = Image.new("RGBA", (x1 - x0 + 1, y1 - y0 + 1), color + (0,))
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            a = ramp(img.getpixel((x, y)), bg, fg, ch)
            if a > 0:
                out.putpixel((x - x0, y - y0), color + (a,))
    return out


def ink_box(img, region, bg, thr=40):
    xs, ys = [], []
    x0, y0, x1, y1 = region
    for y in range(y0, y1):
        for x in range(x0, x1):
            p = img.getpixel((x, y))
            if sum(abs(a - b) for a, b in zip(p, bg)) > thr:
                xs.append(x); ys.append(y)
    return min(xs), min(ys), max(xs), max(ys)


# ---- the supplied pictures, as they are
for src, dst in (("supplied-guilloche.png", "guilloche.png"), ("supplied-grandma.png", "avatar-grandma.png"), ("supplied-grandpa.png", "avatar-grandpa.png")):
    save(Image.open(os.path.join(REF, src)).convert("RGBA"), dst)
stamp = Image.open(os.path.join(REF, "supplied-stamp.png")).convert("RGBA")
# The frame shows the stamp turned 29 degrees anticlockwise and printed at 41% in pale red.  The game is rendered in linear colour space, where
# a 41% overlay comes out much fainter than in the design tool, so the pale colour is baked into the picture (colour and alpha curve chosen
# so that on the card's cream it gives the same pixels the design shows) and the picture is shown at full opacity.
STAMP_TURN, STAMP_INK, CARD = 29, 0.41, (247, 242, 225)
stamp = stamp.resize((636, 636), Image.LANCZOS).rotate(STAMP_TURN, resample=Image.BICUBIC)       # shown 264 x 264 around a 212 px ring
solid = [stamp.getpixel((x, y)) for y in range(0, 636, 3) for x in range(0, 636, 3)]
solid = [p for p in solid if p[3] > 200]
ink = [sum(p[i] for p in solid) / len(solid) for i in range(3)]
pale = tuple(int(round((1 - STAMP_INK) * CARD[i] + STAMP_INK * ink[i])) for i in range(3))


def lin(v):
    v /= 255.0
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4


def alpha_curve(a):
    want = CARD[1] + STAMP_INK * (a / 255.0) * (ink[1] - CARD[1])        # what the design shows, in sRGB
    k = (lin(want) - lin(CARD[1])) / (lin(pale[1]) - lin(CARD[1]))       # the linear-space blend of the pale colour that reaches it
    return max(0, min(255, int(round(k * 255))))


lut = [alpha_curve(a) for a in range(256)]
alpha = stamp.split()[3].point(lut)
flat = Image.new("RGBA", stamp.size, pale + (255,))
flat.putalpha(alpha)
save(flat, "stamp.png")

# ---- the blue background motif: one tile of 100 x 300 (the frame repeats every 100 px across and every 300 px down), averaged over the repeats
tile = None
for i in range(3):
    t = f7.crop((i * 100, 0, i * 100 + 100, 300))
    tile = t if tile is None else Image.blend(tile, t, 1.0 / (i + 1))
save(tile.convert("RGBA"), "bg-pattern.png")

# ---- the soft gradient of the cream bar above the paper (frame y 0..153), read in the middle of the card where nothing sits on it
grad = Image.new("RGBA", (4, 154))
for y in range(154):
    px = [f7.getpixel((x, y)) for x in range(880, 1040, 4)]
    c = tuple(sum(p[i] for p in px) // len(px) for i in range(3))
    for x in range(4):
        grad.putpixel((x, y), c + (255,))
save(grad, "header-gradient.png")

# ---- the dashed rule: 12.7 px dashes every 23.58 px, 5 px high, white (frame: 826..1461 x 404..408)
S = 8
w, h = 636, 5
big = Image.new("RGBA", (w * S, h * S), (255, 255, 255, 0))
d = ImageDraw.Draw(big)
n = -1
while True:
    x0 = (17 + 23.58 * n) * S
    if x0 > w * S:
        break
    d.rounded_rectangle((x0, 0, x0 + 12.7 * S, h * S - 1), radius=2 * S, fill=(255, 255, 255, 255))
    n += 1
save(big.resize((w, h), Image.LANCZOS), "dash-h.png")

# ---- the flag: Canada, 64 x 41 with rounded corners
flag = f7.crop((1398, 591, 1462, 632)).convert("RGBA")
mask = Image.new("L", (flag.width * S, flag.height * S), 0)
ImageDraw.Draw(mask).rounded_rectangle((0, 0, flag.width * S - 1, flag.height * S - 1), radius=5 * S, fill=255)
flag.putalpha(mask.resize(flag.size, Image.LANCZOS))
save(flag, "flag-ca.png")

# ---- the coins in the balance chip: 34 x 34, grey-blue on white in the frame
CHIP_WHITE, COIN = (255, 255, 255), (109, 131, 144)
cb = ink_box(f7, (1612, 88, 1664, 136), CHIP_WHITE, 30)
save(lift(f7, cb, CHIP_WHITE, COIN, COIN), "icon-coins.png")

# ---- the plus on the blue button (white on #2A74D3)
BLUE = (42, 116, 211)
pb = ink_box(f7, (1806, 94, 1840, 126), BLUE, 90)
save(lift(f7, pb, BLUE, (255, 255, 255)), "icon-plus.png")

# ---- the arrow of Back (navy on #F8F6E7)
FACE = (248, 246, 231)
ab = ink_box(f7, (440, 84, 470, 108), FACE, 90)
save(lift(f7, ab, FACE, (46, 67, 98)), "icon-back.png")

# ---- the cross of the modal's close button, and the star of the gold badge (both from the dimmed frames: use the frame's own two colours)
face_dim = f5.getpixel((1170, 262))
glyph_dim = tuple(round(v * 0.7) for v in (11, 45, 69))
xb = (1176, 252, 1195, 271)                      # measured on the frame (the button's own edges are close by)
save(lift(f5, xb, face_dim, glyph_dim), "icon-close.png")
gold_dim = f6.getpixel((1424, 342))
star_dim = tuple(round(v * 0.7) for v in (255, 255, 252))
sb = ink_box(f6, (1424, 341, 1456, 373), gold_dim, 20)
save(lift(f6, sb, gold_dim, star_dim, ch=1), "icon-star.png")
print("star box", sb, "cross box", xb, "coins box", cb, "plus box", pb, "arrow box", ab)
