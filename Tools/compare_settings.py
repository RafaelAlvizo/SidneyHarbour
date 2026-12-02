"""Compares a rendering of the Settings screen with the approved reference cards.

    python Tools/compare_settings.py <audit folder> <output folder> [audio-scroll-offset]

The audit (SidSettingsScreenAudit) writes <name>-1920x1080.png; the card is 1323 x 906 at (299, 53) of that frame.  Each section is cut out
and compared with its reference card (Docs/settings-screen/reference/): audio-top with the 1920 x 1080 frame, graphics, controls and
accessibility with their cards, and audio-bottom (the list scrolled to its end) with the tall Audio card, shifted by the scroll offset.
Writes <name>-diff.png (red = different) and <name>-sidebyside.png, and prints the mean per-channel difference (0-255) for the whole card
and its regions.  The four rounded corners (where the picture behind the card shows) are left out.
"""
import os, sys
from PIL import Image, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "settings-screen", "reference")
CARD = (299, 53, 299 + 1323, 53 + 906)

REGIONS = {
    "header": (3, 3, 1320, 87), "tabs": (30, 100, 325, 410), "list": (370, 100, 1300, 796),
    "footer": (30, 800, 1300, 890), "dividers": (325, 100, 345, 800),
}


def mean_diff(a, b, box):
    d = ImageChops.difference(a.crop(box), b.crop(box)).convert("RGB")
    h = d.histogram()
    total = sum(sum(i * c for i, c in enumerate(h[k * 256:(k + 1) * 256])) for k in range(3))
    n = d.width * d.height * 3
    return total / n if n else 0


def mask_corners(img, r=44):
    img = img.copy()
    w, h = img.size
    for (x0, y0) in ((0, 0), (w - r, 0), (0, h - r), (w - r, h - r)):
        img.paste((255, 0, 255), (x0, y0, x0 + r, y0 + r))
    return img


def compare(name, cand_path, ref_path, ref_crop, out, shift=0):
    cand = Image.open(cand_path).convert("RGB").crop(CARD)
    ref = Image.open(ref_path).convert("RGB")
    if ref_crop:
        ref = ref.crop(ref_crop)
    if shift:
        # the list scrolled by `shift`: the reference's row at y is on screen at y - shift (inside the list window only)
        shifted = Image.new("RGB", cand.size, (255, 0, 255))
        shifted.paste(ref.crop((0, 0, ref.width, ref.height)), (0, 0))
        win = ref.crop((0, 111 + shift, 1323, 796 + shift))
        base = cand.copy(); base.paste(win, (0, 111))
        # compare only the list window; the rest of the card is the same as the unscrolled card
        ref = base
    a, b = mask_corners(cand), mask_corners(ref)
    diff = ImageChops.difference(a, b).convert("L").point(lambda v: 255 if v > 24 else 0)
    red = Image.merge("RGB", (diff, Image.new("L", diff.size, 0), Image.new("L", diff.size, 0)))
    vis = Image.blend(cand, red, 0.0)
    over = cand.copy(); over.paste((255, 0, 0), mask=diff)
    over.save(os.path.join(out, name + "-diff.png"))
    sbs = Image.new("RGB", (cand.width * 2 + 10, cand.height), (255, 255, 255))
    sbs.paste(ref, (0, 0)); sbs.paste(cand, (cand.width + 10, 0)); sbs.save(os.path.join(out, name + "-sidebyside.png"))
    full = mean_diff(a, b, (0, 0, cand.width, cand.height))
    parts = "  ".join("%s %.2f" % (k, mean_diff(a, b, v)) for k, v in REGIONS.items())
    share = diff.histogram()[255] / (diff.width * diff.height) * 100
    print("%-18s whole card %.2f/255  (%.1f%% of pixels differ by more than 24)   %s" % (name, full, share, parts))


def main():
    folder, out = sys.argv[1], sys.argv[2]
    shift = int(float(sys.argv[3])) if len(sys.argv) > 3 else 0
    os.makedirs(out, exist_ok=True)
    frame = os.path.join(REF, "audio-frame-1920x1080.png")
    compare("audio-top", os.path.join(folder, "audio-top-1920x1080.png"), frame, CARD, out)
    for n, ref in (("graphics", "graphics-card.png"), ("controls", "controls-card.png"), ("accessibility", "accessibility-card.png")):
        compare(n, os.path.join(folder, n + "-1920x1080.png"), os.path.join(REF, ref), None, out)
    if shift:
        compare("audio-bottom", os.path.join(folder, "audio-bottom-1920x1080.png"), os.path.join(REF, "audio-card-full.png"), None, out, shift)


if __name__ == "__main__":
    main()
