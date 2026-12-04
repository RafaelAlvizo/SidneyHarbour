"""Builds the new pictures of the Registration screen (Assets/Sidney/Resources/UI/Register/) from the approved references.

    python Tools/build_register_assets.py

Inputs (Docs/register-screen/):
  reference-1920x1080.png   the approved Registration frame
  reference-dropdown.jpg    the Design Team's Dropdown component sheet (1:1 with the frame)

Lifted from them at 1:1 (glyphs become masks: alpha = how far a pixel is between the background and the glyph colour; the stylesheet tints them):
  icon-chevron-down.png   the dropdown's arrow (the frame's Country field)
  icon-chevron-up.png     the same, turned over (the sheet's Open state)
  icon-check-small.png    the tick after the selected option (the sheet's "Open - Selected")
  icon-info.png           the notice's (i) in front of "We required players to be 18 years old or over..."
Drawn:
  shadow-panel.png        the soft shadow of the option list, a nine-slice picture (sigma 5, 3 px down, 50 % black: the game blends in linear colour space, where this measures like the sheet's ~12 % grey at the list's edge; 20 px corners)
Texture settings (sprite, uncompressed, no mipmaps) are written next to every PNG so the import is the same on every machine.  Needs Pillow.
"""
import hashlib
import os
import re
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "register-screen")
OUT = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Register")
TEMPLATE_META = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Login", "avatar-grandpa.png.meta")

frame = Image.open(os.path.join(REF, "reference-1920x1080.png")).convert("RGB")
sheet = Image.open(os.path.join(REF, "reference-dropdown.jpg")).convert("RGB")


def write_meta(name, size):
    text = open(TEMPLATE_META, encoding="utf-8").read()
    h = hashlib.md5(("register/" + name).encode()).hexdigest()
    uid = int(h[:15], 16)
    base = os.path.splitext(name)[0]
    text = re.sub(r"^guid: \w+", "guid: " + h, text, count=1, flags=re.M)
    text = text.replace("avatar-grandpa_0", base + "_0")
    text = re.sub(r"(213: )\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(internalID: )(?!0\b)\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(%s_0): \d+" % base, r"\1: %d" % uid, text)
    text = re.sub(r"(spriteID: )(?!\s*$)[0-9a-f]{32}", r"\g<1>%s0800000000000000" % h[16:32], text)
    text = re.sub(r"width: 192", "width: %d" % size[0], text)
    text = re.sub(r"height: 192", "height: %d" % size[1], text)
    with open(os.path.join(OUT, name + ".meta"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def save(img, name):
    img.save(os.path.join(OUT, name))
    write_meta(name, img.size)
    print("wrote", name, img.size)


def lift(img, box, bg, fg):
    """box = x0, y0, x1, y1 inclusive; a white mask of the glyph, alpha from the red channel between bg and fg."""
    x0, y0, x1, y1 = box
    out = Image.new("RGBA", (x1 - x0 + 1, y1 - y0 + 1), (255, 255, 255, 0))
    span = fg - bg[0]
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            a = max(0, min(255, round((img.getpixel((x, y))[0] - bg[0]) / span * 255)))
            out.putpixel((x - x0, y - y0), (255, 255, 255, a))
    return out


down = lift(frame, (686, 630, 705, 641), (255, 254, 251), 10)
save(down, "icon-chevron-down.png")
save(down.transpose(Image.FLIP_TOP_BOTTOM), "icon-chevron-up.png")
save(lift(sheet, (151, 1382, 162, 1389), (233, 241, 252), 10), "icon-check-small.png")
save(lift(frame, (232, 691, 251, 710), (247, 244, 226), 10), "icon-info.png")

# the option list's shadow: a rounded rectangle, blurred, in a picture with 24 px of room all round; slices 44 = room + corner
ROOM, RADIUS, CORE = 24, 20, 48
size = CORE + 2 * ROOM
mask = Image.new("L", (size, size), 0)
ImageDraw.Draw(mask).rounded_rectangle((ROOM, ROOM + 3, ROOM + CORE - 1, ROOM + CORE + 2), radius=RADIUS, fill=255)
mask = mask.filter(ImageFilter.GaussianBlur(5)).point(lambda v: round(v * 0.50))
shadow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
shadow.putalpha(mask)
save(shadow, "shadow-panel.png")
