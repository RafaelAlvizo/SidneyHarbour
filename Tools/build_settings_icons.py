"""Cuts the small icons of the Settings screen out of the approved reference cards (Docs/settings-screen/reference/) and draws the dashed
dividers (Assets/Sidney/Resources/UI/Settings/).

The design shows the section icons and the chevrons only as pixels, so they are lifted from the reference at 1:1: each one becomes a white
mask (alpha = how much of the glyph colour is in the pixel) that the stylesheet tints navy or white.  Needs Pillow:
    python Tools/build_settings_icons.py
"""
import os
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "settings-screen", "reference")
OUT = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Settings")
os.makedirs(OUT, exist_ok=True)

NAVY, WHITE, TEAL = (45, 67, 97), (255, 255, 255), (39, 100, 103)
FACE = (248, 246, 231)


def alpha_of(px, bg, fg):
    """0..255: where between the background and the glyph colour the red channel is."""
    span = fg[0] - bg[0]
    return max(0, min(255, round((px[0] - bg[0]) / span * 255)))


def lift(img, box, bg, fg, canvas, at):
    """Copy the glyph in box (x0, y0, x1, y1 inclusive) as a white mask onto a transparent canvas x canvas image at offset `at`."""
    out = Image.new("RGBA", (canvas, canvas), (255, 255, 255, 0))
    x0, y0, x1, y1 = box
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            a = alpha_of(img.getpixel((x, y)), bg, fg)
            if a > 0:
                out.putpixel((at[0] + x - x0, at[1] + y - y0), (255, 255, 255, a))
    return out


def bbox(img, region, bg, thr=40):
    xs, ys = [], []
    x0, y0, x1, y1 = region
    for y in range(y0, y1):
        for x in range(x0, x1):
            p = img.getpixel((x, y))
            if sum(abs(a - b) for a, b in zip(p, bg)) > thr:
                xs.append(x); ys.append(y)
    return min(xs), min(ys), max(xs), max(ys)


audio = Image.open(os.path.join(REF, "audio-card-full.png")).convert("RGB")
# the nav icons share one 24 x 24 box (left edge 25 px inside the button, vertically centred); each glyph sits where the design has it
# (card pixels: Audio 68..89 x 131..150, Graphics 71..90 x 207..226, Controls 71..90 x 285..300, Accessibility 72..89 x 359..378)
nav = {
    "audio":         ((68, 131, 89, 150), TEAL, WHITE, (0, 2)),
    "graphics":      ((71, 207, 90, 226), WHITE, NAVY, (3, 2)),
    "controls":      ((71, 285, 90, 300), WHITE, NAVY, (3, 4)),
    "accessibility": ((72, 359, 89, 378), WHITE, NAVY, (4, 2)),
}
for name, (box, bg, fg, at) in nav.items():
    lift(audio, box, bg, fg, 24, at).save(os.path.join(OUT, "icon-%s.png" % name))

# the chevrons on the step buttons (card pixels: left button 848..891 x 185..227, right 1188..1231)
for name, (x0, x1) in {"left": (856, 884), "right": (1196, 1224)}.items():
    bb = bbox(audio, (x0, 192, x1, 216), FACE)
    w, h = bb[2] - bb[0] + 1, bb[3] - bb[1] + 1
    canvas = 16
    lift(audio, bb, FACE, NAVY, canvas, ((canvas - w) // 2, (canvas - h) // 2)).save(os.path.join(OUT, "chevron-%s.png" % name))
    print(name, bb, w, h)

# dashed dividers: white dashes 12 on / 12 off, the first one cut to 6 (the design's pattern); horizontal 3 px thick, vertical 4 px
def dashes(n):
    return [(i % 24) < 6 or ((i - 6) % 24) >= 12 and ((i - 6) % 24) < 24 and False for i in range(n)]

def on(i):
    # on for 0..5, off for 6..17, on for 18..29, off 30..41 ...
    return i < 6 or ((i - 18) % 24) < 12 and i >= 18

for name, w, h in (("dash-h", 1317, 3), ("dash-v", 4, 686)):
    img = Image.new("RGBA", (w, h), (255, 255, 255, 0))
    for y in range(h):
        for x in range(w):
            i = x if w > h else y
            if on(i):
                img.putpixel((x, y), (255, 255, 255, 255))
    img.save(os.path.join(OUT, name + ".png"))
print("done", os.listdir(OUT))
