"""Builds the images of the Map screen (Assets/Sidney/Resources/UI/Map/) from the approved "Map v3" design package.

    python Tools/build_map_assets.py <folder the Map v3 package was extracted to>

Inputs (the package's src/assets/, see its README):
  map.png              the illustrated town map (2682 x 2346), used as it is
  places/<id>.png      the ten buildings (1254 x 1254, transparent), reduced to 512 x 512

Everything the design draws with code is drawn here the same way, so no screenshot is needed:
  icon-*.png           the Pixelarticons glyphs the design uses (MIT, https://pixelarticons.com), as white masks the stylesheet tints
  backdrop-tile.png    the blue backdrop with its sprout-and-bud motif (map.css .backdrop), opaque, at 2x
  player-marker.png    the red "you are here" marker (App.tsx .player), at 3x
  dash.png             one period of the dashed rule under My Home

Needs Pillow.  Texture settings are written next to every PNG so the import is the same on every machine.
"""
import hashlib
import os
import re
import sys
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Map")
TEMPLATE_META = os.path.join(HERE, "..", "Assets", "Sidney", "Resources", "UI", "Login", "avatar-grandpa.png.meta")
os.makedirs(OUT, exist_ok=True)

PLACES = ["home", "arcade", "bank", "dept", "book", "library", "coffee", "stitchery", "market", "realty"]

# Pixelarticons 2.4 (MIT, (c) Gerrit Halfmann): the path data of the icons the design imports, on their 24 x 24 grid.
ICONS = {
    "home": "M4 20h16v2H4zm16-10h2v10h-2zM2 10h2v10H2zm2-2h2v2H4zm2-2h2v2H6zm2-2h2v2H8zm2-2h4v2h-4zm4 2h2v2h-2zm2 2h2v2h-2zm2 2h2v2h-2zM8 14h2v6H8zm2-2h4v2h-4zm4 2h2v6h-2z",
    "gamepad": "M4 4h16v2H4zm0 14h16v2H4zM2 6h2v12H2zm18 0h2v12h-2zM8 9h2v6H8z M6 11h6v2H6zm8-2h2v2h-2zm2 4h2v2h-2z",
    "banknote": "M3 5h18v2H3zM1 7h2v10H1zm2 10h18v2H3zM21 7h2v10h-2zM11 9h2v2h-2zm-2 2h2v2H9zm2 2h2v2h-2zm2-2h2v2h-2zm4 0h2v2h-2zM5 11h2v2H5z",
    "store": "M3 13h2v8H3zm2 8h14v2H5zm14-8h2v8h-2zm-9-2h4v2h-4zm4-2h4v2h-4zm4 2h4v2h-4zM6 9h4v2H6zm-4 2h4v2H2zM0 7h2v4H0zm2-2h2v2H2zm18 0h2v2h-2zm2 2h2v4h-2zM4 3h16v2H4zm6 12h4v2h-4zm-2 2h2v4H8zm6 0h2v4h-2z",
    "book-open": "M2 3h9v2H2zM0 19h11v2H0zM13 3h9v2h-9zm0 16h11v2H13zM11 5h2v18h-2zM0 5h2v14H0zm22 0h2v14h-2zm-7 2h5v2h-5zm0 4h5v2h-5zm0 4h2v2h-2z",
    "library": "M3 4h2v17H3zm4 4h2v13H7zm4-2h2v15h-2zm4 0h2v5h-2zm2 5h2v5h-2zm2 5h2v5h-2z",
    "coffee": "M4 4h16v2H4zm0 2h2v8H4zm2 8h10v2H6zm14-8h2v4h-2zm-2 4h2v2h-2zm-2-4h2v8h-2zM2 18h18v2H2z",
    "scissors": "M5 2h4v2H5zm0 12h4v2H5zm0-6h4v2H5zm0 12h4v2H5zM3 4h2v4H3zm0 12h2v4H3zM9 4h2v4H9zm0 12h2v4H9zm0-8h2v2H9zm2 2h2v2h-2zm-2 4h2v2H9zm2-2h2v2h-2zm2-2h2v2h-2zm2 4h2v2h-2zm2 2h2v2h-2zm2 2h2v2h-2zM15 8h2v2h-2zm2-2h2v2h-2zm2-2h2v2h-2z",
    "apple": "M11 8h3v2h-3zm3-2h4v2h-4zm4 2h2v3h-2zm-2 3h2v4h-2zm2 4h2v5h-2zm-4 5h4v2h-4zm-3-2h3v2h-3zm-4 2h4v2H7zm-2-2h2v2H5zm-2-8h2v8H3zm2-2h2v2H5zm2-2h4v2H7zm5-3h2v2h-2zm2-2h2v2h-2z",
    "key": "M11 18H3V16H11V18ZM23 15H21V18H17V16H19V13H21V11H11V8H13V9H23V15ZM3 16H1V8H3V16ZM17 16H15V15H13V16H11V13H17V16ZM9 14H5V10H9V14ZM11 8H3V6H11V8Z",
    "arrow-right": "M4 11v2h16v-2zm12 2v2h2v-2zm-2 2v2h2v-2zm-2 2v2h2v-2zm4-6V9h2v2z M14 15V7h2v8zm-2 2V5h2v12z",
    "plus": "M13 11h7v2h-7v7h-2v-7H4v-2h7V4h2v7Z",
    "minus": "M4 11h16v2H4z",
    "map-pin": "M7 2h10v2H7zM5 4h2v2H5zm14 0h-2v2h2zM7 17h2v2H7zm2 2h2v2H9zm6-2h2v2h-2zm-2 2h2v2h-2zm-2 2h2v2h-2zm-6-7h2v3H5zm12 0h2v3h-2zM3 6h2v8H3zm18 0h-2v8h2zM10 6h4v2h-4zM8 8h2v4H8zm2 4h4v2h-4zm4-4h2v4h-2z",
    "sparkle": "M11 1h2v4h-2zm0 22h2v-4h-2zM9 5h2v4H9zm0 14h2v-4H9zm4-14h2v4h-2zm0 14h2v-4h-2zM5 9h4v2H5zm14 0h-4v2h4zM1 11h4v2H1zm22 0h-4v2h4zM5 13h4v2H5zm14 0h-4v2h4z",
    "check": "M10 18H8v-2h2v2Zm-2-2H6v-2h2v2Zm4-2v2h-2v-2h2Zm-6 0H4v-2h2v2Zm8 0h-2v-2h2v2Zm2-2h-2v-2h2v2Zm2-2h-2V8h2v2Zm2-2h-2V6h2v2Z",
    "user": "M9 2h6v2H9zm0 8h6v2H9zm6-6h2v6h-2zM7 4h2v6H7zM4 18h2v4H4zm14 0h2v4h-2zM8 14h8v2H8zm-2 2h2v2H6zm10 0h2v2h-2z",
}


def write_meta(name, size, mipmaps=False, max_size=2048, compressed=False):
    """A texture meta in the shape Unity writes for the project's other UI sprites (Login/avatar-grandpa.png.meta is the template)."""
    text = open(TEMPLATE_META, encoding="utf-8").read()
    h = hashlib.md5(("map/" + name).encode()).hexdigest()
    uid = int(h[:15], 16)
    stem = os.path.splitext(os.path.basename(name))[0]
    text = re.sub(r"^guid: \w+", "guid: " + h, text, count=1, flags=re.M)
    text = text.replace("avatar-grandpa_0", stem + "_0")
    text = re.sub(r"(213: )\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(internalID: )(?!0\b)\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(%s_0): \d+" % re.escape(stem), r"\1: %d" % uid, text)
    text = re.sub(r"(spriteID: )(?!\s*$)[0-9a-f]{32}", r"\g<1>%s0800000000000000" % h[16:32], text)
    text = re.sub(r"width: 192", "width: %d" % size[0], text)
    text = re.sub(r"height: 192", "height: %d" % size[1], text)
    text = re.sub(r"enableMipMap: \d", "enableMipMap: %d" % (1 if mipmaps else 0), text)
    text = re.sub(r"maxTextureSize: \d+", "maxTextureSize: %d" % max_size, text)
    text = re.sub(r"spriteMeshType: \d", "spriteMeshType: 0", text)              # a full rectangle: nothing is trimmed off a picture
    if compressed:
        text = re.sub(r"textureCompression: \d", "textureCompression: 2", text)   # high quality (BC7): the big map picture
    with open(os.path.join(OUT, name + ".meta"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def save(img, name, **meta):
    img.save(os.path.join(OUT, name), optimize=True)
    write_meta(name, img.size, **meta)
    print("wrote", name, img.size)


# ---------------------------------------------------------------- icons (rectilinear paths on a 24 grid)
def polygons(d):
    """The subpaths of a path made of M/H/V/Z commands (absolute or relative), as lists of points."""
    out, cur, x, y, sx, sy = [], [], 0.0, 0.0, 0.0, 0.0
    for cmd, args in re.findall(r"([MmHhVvZzLl])([^MmHhVvZzLl]*)", d):
        nums = [float(n) for n in re.findall(r"-?\d*\.?\d+", args)]
        if cmd in "Mm":
            if cur: out.append(cur)
            for i in range(0, len(nums), 2):
                x, y = (nums[i], nums[i + 1]) if cmd == "M" or (not cur and i == 0 and not out and False) else (x + nums[i], y + nums[i + 1])
                if i == 0: cur = [(x, y)]; sx, sy = x, y
                else: cur.append((x, y))
        elif cmd in "Hh":
            for n in nums: x = n if cmd == "H" else x + n; cur.append((x, y))
        elif cmd in "Vv":
            for n in nums: y = n if cmd == "V" else y + n; cur.append((x, y))
        elif cmd in "Ll":
            for i in range(0, len(nums), 2):
                x, y = (nums[i], nums[i + 1]) if cmd == "L" else (x + nums[i], y + nums[i + 1]); cur.append((x, y))
        else:
            if cur: out.append(cur)
            cur = []; x, y = sx, sy
    if cur: out.append(cur)
    return out


def inside(poly, px, py):
    hit = False
    for i in range(len(poly)):
        (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % len(poly)]
        if (y0 > py) != (y1 > py) and px < x0 + (py - y0) * (x1 - x0) / (y1 - y0): hit = not hit
    return hit


def icon(d, cell=4):
    polys = polygons(d)
    img = Image.new("RGBA", (24 * cell, 24 * cell), (255, 255, 255, 0))
    px = img.load()
    for j in range(24):
        for i in range(24):
            if any(inside(p, i + 0.5, j + 0.5) for p in polys):
                for v in range(cell):
                    for u in range(cell): px[i * cell + u, j * cell + v] = (255, 255, 255, 255)
    return img


# ---------------------------------------------------------------- curves
def cubic(p0, p1, p2, p3, n=24):
    pts = []
    for k in range(n + 1):
        t = k / n; a = (1 - t) ** 3; b = 3 * (1 - t) ** 2 * t; c = 3 * (1 - t) * t * t; e = t ** 3
        pts.append((a * p0[0] + b * p1[0] + c * p2[0] + e * p3[0], a * p0[1] + b * p1[1] + c * p2[1] + e * p3[1]))
    return pts


def stroke(draw, pts, width, fill, k, ox=0.0, oy=0.0, closed=False):
    """A round-capped, round-joined polyline, in supersampled pixels."""
    P = [((x + ox) * k, (y + oy) * k) for x, y in pts]
    if closed: P = P + [P[0]]
    draw.line(P, fill=fill, width=int(round(width * k)), joint="curve")
    r = width * k / 2
    for x, y in P: draw.ellipse([x - r, y - r, x + r, y + r], fill=fill)


# ---------------------------------------------------------------- the backdrop tile (map.css .backdrop and its ::before)
def backdrop_tile(scale=2, ss=4):
    p300, p200 = (0x74, 0xA7, 0xE8), (0xA3, 0xC5, 0xF0)                       # Alias Primary/300 and /200
    base = tuple(p300[i] * 0.57 + p200[i] * 0.43 for i in range(3))           # color-mix(in srgb, Primary/300 57%, Primary/200)
    ink = tuple((base[i] + p300[i]) / 2 for i in range(3))                    # Primary/300 at 50 % over it
    k = scale * ss
    mask = Image.new("L", (100 * k, 81 * k), 0)
    d = ImageDraw.Draw(mask)

    def sprout(x, y):
        for a, b in (((-5, -15), (5, -5)), ((5, -15), (-5, -5)), ((0, -3), (0, 12))): stroke(d, [a, b], 3, 255, k, x, y)
        for c in (((0, 8), (-6, 8), (-11, 5), (-13, -1)), ((0, 8), (6, 8), (11, 5), (13, -1)), ((0, 12), (-4, 12), (-8, 11), (-10, 8)), ((0, 12), (4, 12), (8, 11), (10, 8))):
            stroke(d, cubic(*c), 3, 255, k, x, y)

    def bud(x, y):
        stroke(d, [(0, -4), (4, 0), (0, 4), (-4, 0)], 3, 255, k, x, y, closed=True)

    sprout(25, 24); bud(75, 19); sprout(75, 64); bud(25, 60)
    mask = mask.resize((100 * scale, 81 * scale), Image.LANCZOS)
    out = Image.new("RGB", mask.size)
    out.putdata([tuple(int(round(base[i] + (ink[i] - base[i]) * a / 255)) for i in range(3)) for a in list(mask.tobytes())])
    return out


# ---------------------------------------------------------------- the red "you are here" marker (App.tsx .player, 48 x 62)
def player_marker(scale=3, ss=4):
    red, white = (0xF1, 0x46, 0x41, 255), (255, 255, 255, 255)                 # Alias Error/500; Surface/Default
    k = scale * ss
    img = Image.new("RGBA", (48 * k, 62 * k), (255, 255, 255, 0))
    d = ImageDraw.Draw(img)
    import math
    body = cubic((24, 57), (24, 57), (5, 36.5), (5, 22))
    body += [(24 + 19 * math.cos(math.radians(a)), 22 + 19 * math.sin(math.radians(a))) for a in range(180, 361, 3)]
    body += cubic((43, 22), (43, 36.5), (24, 57), (24, 57))
    d.polygon([(x * k, y * k) for x, y in body], fill=red)
    stroke(d, body, 3, white, k, closed=True)
    d.ellipse([(24 - 7.5) * k, (22 - 7.5) * k, (24 + 7.5) * k, (22 + 7.5) * k], fill=white)
    return img.resize((48 * scale, 62 * scale), Image.LANCZOS)


def main():
    if len(sys.argv) < 2:
        print(__doc__); sys.exit(2)
    src = os.path.join(sys.argv[1], "src", "assets")
    town = Image.open(os.path.join(src, "map.png")).convert("RGB")
    save(town, "map.png", mipmaps=True, max_size=4096, compressed=True)
    for place in PLACES:
        art = Image.open(os.path.join(src, "places", place + ".png")).convert("RGBA")
        save(art.resize((512, 512), Image.LANCZOS), "place-" + place + ".png", mipmaps=True)
    for name, d in ICONS.items():
        save(icon(d), "icon-" + name + ".png", mipmaps=True)
    save(backdrop_tile(), "backdrop-tile.png")
    save(player_marker(), "player-marker.png", mipmaps=True)
    dash = Image.new("RGBA", (24, 4), (255, 255, 255, 0))
    ImageDraw.Draw(dash).rectangle([0, 0, 11, 3], fill=(255, 255, 255, 255))
    save(dash, "dash.png")


if __name__ == "__main__":
    main()
