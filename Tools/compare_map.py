"""Compares the Map screen as Unity renders it with the approved prototype's own pictures, pixel by pixel.

    python Tools/compare_map.py [folder with the audit's PNGs]      (default: Docs/map-screen/implementation)

The references are the prototype ("Map v3" package) captured at 1920 x 1080 in Chrome: Docs/map-screen/reference/prototype-*.png.
The audit (SidMapScreenAudit, standalone) puts the ten places exactly where the prototype pins them, so the same map is in view.
For every pair it prints the mean difference per region and the share of pixels that differ visibly, and writes a side-by-side
picture and a difference map into Docs/map-screen/comparison/.  Needs Pillow.
"""
import os
import sys
from PIL import Image, ImageChops, ImageStat

HERE = os.path.dirname(os.path.abspath(__file__))
DOCS = os.path.join(HERE, "..", "Docs", "map-screen")
REF = os.path.join(DOCS, "reference")
OUT = os.path.join(DOCS, "comparison")
SHOTS = sys.argv[1] if len(sys.argv) > 1 else os.path.join(DOCS, "implementation")
os.makedirs(OUT, exist_ok=True)

PAIRS = [("open", "prototype-open.png"), ("hover-coffee", "prototype-hover-coffee.png"), ("hover-home", "prototype-hover-home.png"), ("modal", "prototype-modal.png")]
# regions of the 1920 x 1080 frame: x0, y0, x1, y1
REGIONS = {
    "whole screen": (0, 0, 1920, 1080),
    "map frame": (420, 105, 1500, 979),
    "title plaque": (730, 120, 1190, 200),
    "left list": (60, 235, 360, 905),
    "right list": (1550, 235, 1870, 845),
    "map buttons": (1400, 730, 1470, 945),
    "Close": (1630, 985, 1790, 1055),
    "backdrop": (0, 0, 400, 220),
}


def stats(a, b, box):
    d = ImageChops.difference(a.crop(box), b.crop(box)).convert("L")
    hist = d.histogram()
    n = sum(hist)
    return ImageStat.Stat(d).mean[0], 100.0 * sum(hist[25:]) / n


def main():
    worst = 0.0
    for name, ref_name in PAIRS:
        mine_path = os.path.join(SHOTS, name + "-1920x1080.png")
        ref_path = os.path.join(REF, ref_name)
        if not os.path.exists(mine_path) or not os.path.exists(ref_path):
            print(name, ": missing", mine_path if not os.path.exists(mine_path) else ref_path)
            continue
        mine = Image.open(mine_path).convert("RGB")
        ref = Image.open(ref_path).convert("RGB")
        print("==", name)
        for region, box in REGIONS.items():
            if name == "modal" and region == "title plaque":
                continue
            mean, share = stats(mine, ref, box)
            print("   %-13s mean difference %5.2f / 255, %5.2f %% of pixels differ by more than 24" % (region, mean, share))
            if region == "whole screen":
                worst = max(worst, mean)
        side = Image.new("RGB", (1920 * 2 + 20, 1080), (255, 255, 255))
        side.paste(ref, (0, 0)); side.paste(mine, (1940, 0))
        side.resize((side.width // 2, side.height // 2), Image.LANCZOS).save(os.path.join(OUT, name + "-prototype-vs-unity.jpg"), quality=88)
        diff = ImageChops.difference(mine, ref).convert("L").point(lambda v: min(255, v * 4))
        diff.resize((960, 540), Image.LANCZOS).save(os.path.join(OUT, name + "-difference.png"))
    print("worst whole-screen mean difference: %.2f / 255" % worst)


if __name__ == "__main__":
    main()
