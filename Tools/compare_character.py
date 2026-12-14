"""Compares the character screen as Unity draws it with the approved design frames (SH-052).

    python Tools/compare_character.py <folder the audit wrote its PNGs to> [output folder]

The audit (SidCustomizerScreenAudit, -sidneyCustomizerAudit) writes character.png, hair.png, beard.png, eyes.png and skin.png at
1920 x 1080; the frames are in Docs/character-creation/reference.  For each pair this prints the mean difference per colour channel
(0-255) over the whole picture and over the parts that are meant to be the same, and writes a side-by-side picture and a
difference picture.  Not everything can match: the game has no "None" tile and no "Your look so far" row, lists its own
characters and colours, the 3D character is alive (it breathes), and since the review of 2026-12-14 the dressing room is
sharp where the frames have it out of focus, so read the numbers of the chrome, not of the tiles or the backdrop.

Needs Pillow.
"""
import os
import sys
from PIL import Image, ImageChops, ImageStat

HERE = os.path.dirname(os.path.abspath(__file__))
REFERENCE = os.path.join(HERE, "..", "Docs", "character-creation", "reference")
FRAMES = ["character", "hair", "beard", "eyes", "skin"]

# parts of the frame that should be alike in every tab (x0, y0, x1, y1)
REGIONS = {
    "backdrop left": (0, 160, 300, 980),
    "backdrop top": (300, 0, 940, 200),
    "your look card": (30, 30, 290, 160),
    "turn buttons": (300, 980, 700, 1045),
    "panel edge": (940, 30, 990, 1050),
    "tabs": (980, 66, 1852, 172),
    "title and help": (980, 186, 1852, 270),
    "footer": (980, 915, 1852, 1010),
    "character": (400, 210, 740, 960),
}


def mean(a, b, box=None):
    if box:
        a, b = a.crop(box), b.crop(box)
    return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3.0


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    audit = sys.argv[1]
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(audit, "compare")
    os.makedirs(out, exist_ok=True)
    for name in FRAMES:
        mine = os.path.join(audit, name + ".png")
        if not os.path.exists(mine):
            print(name, ": no picture from the audit")
            continue
        a = Image.open(os.path.join(REFERENCE, name + ".png")).convert("RGB")
        b = Image.open(mine).convert("RGB")
        if b.size != a.size:
            b = b.resize(a.size, Image.LANCZOS)
        print("%-10s whole %.2f" % (name, mean(a, b)) + "".join("  %s %.2f" % (k, mean(a, b, v)) for k, v in REGIONS.items()))
        side = Image.new("RGB", (a.width * 2, a.height))
        side.paste(a, (0, 0))
        side.paste(b, (a.width, 0))
        side.save(os.path.join(out, name + "-design-vs-unity.jpg"), quality=88)
        ImageChops.difference(a, b).point(lambda v: min(255, v * 3)).save(os.path.join(out, name + "-difference.png"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
