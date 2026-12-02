"""Draws the small icons and the soft shadow of the Registration screen (Assets/Sidney/Resources/UI/Register/).

The design frame ("Components and Assets") shows these only as screenshots, so they are redrawn here at 4x (they are shown at
1/4 size in the USS, which keeps them crisp when the panel scales up).  Needs Pillow:  python Tools/build_register_icons.py
"""
import math, os, sys
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Sidney", "Resources", "UI", "Register")
os.makedirs(OUT, exist_ok=True)
SS = 4          # extra supersampling on top of the 4x


def canvas(logical):
    px = logical * 4 * SS
    return Image.new("RGBA", (px, px), (0, 0, 0, 0)), px / logical


def save(img, logical, name):
    size = logical * 4
    img.resize((size, size), Image.LANCZOS).save(os.path.join(OUT, name))
    print("wrote", name, size)


def check(name, logical, color, width, pts):
    img, k = canvas(logical)
    d = ImageDraw.Draw(img)
    p = [(x * k, y * k) for x, y in pts]
    d.line(p, fill=color, width=int(width * k), joint="curve")
    for x, y in (p[0], p[-1]):                              # round caps
        r = width * k / 2
        d.ellipse((x - r, y - r, x + r, y + r), fill=color)
    save(img, logical, name)


# the tick of a ticked box (white on the blue box, 24 px box) and of a valid field (green)
check("icon-check-white.png", 24, (255, 255, 255, 255), 2.0, [(6.2, 12.6), (10.2, 16.4), (17.6, 7.8)])
check("icon-check-green.png", 20, (71, 152, 0, 255), 2.0, [(3.6, 10.4), (8.0, 14.6), (16.2, 5.6)])

# the warning of an error line: a rounded diamond outline with an exclamation mark (red #D42A2A)
img, k = canvas(20)
d = ImageDraw.Draw(img)
red = (212, 42, 42, 255)
cx = cy = 10 * k
r = 8.3 * k
w = int(1.7 * k)
d.polygon([(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)], outline=red, width=w)
# round the diamond's corners by painting a dot over each tip
for (x, y) in [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]:
    d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=red)
d.line([(cx, 5.6 * k), (cx, 11.0 * k)], fill=red, width=int(1.9 * k))
d.ellipse((cx - 1.05 * k, 12.6 * k, cx + 1.05 * k, 14.7 * k), fill=red)
save(img, 20, "icon-alert.png")

# a soft shadow for the Back button's hover state: a blurred rounded rectangle exactly the size of the pill plus a margin, drawn as a
# child of the pill, so the pill's own area is cut out (otherwise it would dim the pill).  Image 168 x 98 = pill 120 x 50 + 24 all round.
W, H, R, BLUR, PAD = 168, 98, 20, 8, 24
K = 4
img = Image.new("RGBA", (W * K, H * K), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle((PAD * K, (PAD + 4) * K, (W - PAD) * K, (H - PAD + 4) * K), radius=R * K, fill=(45, 67, 97, 120))
img = img.filter(ImageFilter.GaussianBlur(BLUR * K / 1.6))
hole = Image.new("L", (W * K, H * K), 255)
ImageDraw.Draw(hole).rounded_rectangle((PAD * K - 2, PAD * K - 2, (W - PAD) * K + 2, (H - PAD) * K + 2), radius=R * K + 2, fill=0)
img.putalpha(Image.composite(Image.new("L", img.size, 0), img.getchannel("A"), Image.eval(hole, lambda v: 255 - v)))
img.resize((W, H), Image.LANCZOS).save(os.path.join(OUT, "shadow-soft.png"))
print("wrote shadow-soft.png", W, H)
