"""Paint the transparent twig atlas used by Sidney's street and forest tree meshes.
Run with Pillow: python tree_sprays.py <project root>.
"""
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw

TILE = 512
# Tile order matches the UVs in make_nature.py. Each tile grows from bottom to top.
PALETTES = [
    ("maple", (81, 124, 60)), ("oak", (99, 126, 64)),
    ("cherry", (125, 158, 64)), ("plum", (77, 39, 62)),
    ("arbutus", (79, 132, 82)), ("fir", (56, 86, 54)),
    ("autumn", (191, 121, 55)), ("blossom", (214, 165, 170)),
]


def paint(kind, base, seed):
    rng = random.Random(seed)
    tile = Image.new("RGBA", (TILE, TILE))
    draw = ImageDraw.Draw(tile)

    def color(tone):
        return tuple(min(255, round(c * tone)) for c in base) + (255,)

    def leaf(x, y, angle, length):
        # Draw the two folded halves separately so a distant spray still catches the light.
        co, si = math.cos(angle), math.sin(angle)
        width = length * {"maple": .54, "oak": .36, "arbutus": .25}.get(kind, .32)
        def point(u, v):
            return (x + co * u * length - si * v * width,
                    y + si * u * length + co * v * width)
        profile = [(0, 0), (.18, .64), (.44, 1), (.69, .76), (1, 0)]
        if kind in ("maple", "autumn"):
            profile = [(0, 0), (.10, .73), (.03, 1.04), (.32, .76), (.50, 1.18),
                       (.54, .53), (.72, .47), (1, 0)]
        elif kind == "oak":
            profile = [(0, 0), (.18, .62), (.27, .42), (.36, .87), (.47, .61),
                       (.57, 1), (.66, .65), (.75, .81), (.91, .45), (1, 0)]
        tone = rng.uniform(.67, 1.19)
        for side, light in ((1, .94), (-1, 1.09)):
            draw.polygon([point(u, side * v) for u, v in profile], fill=color(tone * light))
        draw.line([point(.05, 0), point(.78, .02)], fill=color(tone * 1.21), width=1)

    conifer = kind == "fir"
    for i in range(12 if conifer else 9):
        t = (i + .5) / (12 if conifer else 9)
        y = 478 - 405 * t
        x = 255 + 11 * math.sin(4 * t)
        for side in (-1, 1):
            span = (67 + 121 * math.sin(math.pi * (.11 + .88 * t))) * rng.uniform(.85, 1)
            tip = (x + side * span, y - 45 - 37 * t)
            mid = (x + side * span * .55, y - 14)
            draw.line([(x, y), mid, tip], fill=(85, 81, 54, 255), width=3)
            count = 11 if conifer else 6
            for j in range(count):
                s = (j + .4) / count
                px = x + (tip[0] - x) * s
                py = y + (tip[1] - y) * s ** 1.5
                for flank in (-1, 1):
                    theta = -.5 + flank * (.67 + rng.uniform(-.21, .21))
                    if side < 0:
                        theta = math.pi - theta
                    reach = rng.uniform(30, 52) * (1 - .25 * t)
                    if conifer:
                        end = (px + math.cos(theta) * reach, py + math.sin(theta) * reach)
                        draw.line([(px, py), end], fill=color(.9), width=2)
                        for k in range(8):
                            for sign in (-1, 1):
                                a = theta + sign * .66
                                nx = px + (end[0] - px) * k / 8
                                ny = py + (end[1] - py) * k / 8
                                draw.line([(nx, ny), (nx + 13 * math.cos(a), ny + 13 * math.sin(a))],
                                          fill=color(rng.uniform(.72, 1.38)), width=3)
                    else:
                        leaf(px, py, theta, reach)
    draw.line([(255, 506), (255, 477), (261, 447)], fill=(96, 84, 61, 255), width=4)
    # The leader ties the lateral shoots together in the transparent gaps.
    leader = Image.new("RGBA", tile.size)
    ImageDraw.Draw(leader).line([(255 + 11 * math.sin(4 * i / 16), 486 - 421 * i / 16)
                                  for i in range(17)], fill=(92, 84, 60, 255), width=5)
    leader.alpha_composite(tile)
    return leader


if __name__ == "__main__":
    atlas = Image.new("RGBA", (4 * TILE, 2 * TILE))
    for index, (kind, base) in enumerate(PALETTES):
        atlas.paste(paint(kind, base, 301 + index), (index % 4 * TILE, index // 4 * TILE))
    atlas.save(Path(sys.argv[1]) / "Assets/Sidney/Textures/T_TreeSprays.png")

