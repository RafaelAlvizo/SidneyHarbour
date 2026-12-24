"""Phone + HUD (SH-051) UI art: converts the approved phone prototype's assets into Resources/UI/Phone.

    python -I Tools/art_scripts/art/make_phone_ui.py <prototype dir> <repo root>

<prototype dir> is the React prototype (its src/assets/img and src/assets/svg are read).
* The painted pictures (app art, car, coin, avatar, sun, pattern...) are resized to about twice the size they are drawn at.
* The pixel icons are drawn from the same 24-unit rect lists as the prototype's components/Icons.tsx, white at 4x,
  so the game tints them (-unity-background-image-tint-color) like the prototype's currentColor.
* The exported Figma SVGs are rasterised with headless Chrome (curves: the map marker, the status dots).
* The Figma dot pattern (7 px squares at 0.5 scale, vertical-hexagonal tiling) is baked into small repeat tiles.
"""
import os
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw

SRC = sys.argv[1]
ROOT = sys.argv[2]
OUT = os.path.join(ROOT, "Assets", "Sidney", "Resources", "UI", "Phone")
os.makedirs(OUT, exist_ok=True)
IMG = os.path.join(SRC, "src", "assets", "img")
SVG = os.path.join(SRC, "src", "assets", "svg")

# ---------------------------------------------------------------- painted pictures: name -> longest side in px
PICTURES = {
    "add-friends": 256, "avatar": 384, "backpack": 192, "car": 320, "coin": 128, "friends": 192,
    "profile": 256, "quests": 192, "store": 192, "sun": 160, "wallet": 192,
}
for name, size in PICTURES.items():
    im = Image.open(os.path.join(IMG, name + ".png")).convert("RGBA")
    k = size / max(im.size)
    im = im.resize((max(1, round(im.width * k)), max(1, round(im.height * k))), Image.LANCZOS)
    im.save(os.path.join(OUT, "img-" + name + ".png"), optimize=True)
# SH-073: pixel art exported at the size it is drawn at.  Three times larger with hard pixels, so it stays crisp when the panel scales.
for name in ["act-coffee", "act-coins", "act-furniture", "friend-add", "help", "hud-menu", "hud-phone", "my-house", "town",
             "quests/task-arcade", "quests/task-bank", "quests/task-car", "quests/task-car-green", "quests/task-home"]:
    im = Image.open(os.path.join(IMG, *(name + ".png").split("/"))).convert("RGBA")
    k = 1 if max(im.size) > 100 else 3
    im.resize((im.width * k, im.height * k), Image.NEAREST).save(os.path.join(OUT, "img-" + name.split("/")[-1] + ".png"), optimize=True)
# the page's stitch pattern (a 501.6 px tile, its 8 % alpha already baked in) and the pixel wave (kept crisp)
Image.open(os.path.join(IMG, "pattern.png")).convert("RGBA").resize((512, 512), Image.LANCZOS).save(os.path.join(OUT, "img-pattern.png"), optimize=True)
Image.open(os.path.join(IMG, "wave.png")).convert("RGBA").resize((132, 132), Image.NEAREST).save(os.path.join(OUT, "img-wave.png"), optimize=True)

# the minimap's painted town: the same picture, and the same bounds (SidMapMarkers.World), as the Map screen's
Image.open(os.path.join(IMG, "minimap.png")).convert("RGB").save(os.path.join(OUT, "img-minimap.png"), optimize=True)

# ---------------------------------------------------------------- pixel icons (components/Icons.tsx RECTS, [x, y, w, h] on 24 units)
RECTS = {
    "home": "4 20 16 2,20 10 2 10,2 10 2 10,4 8 2 2,6 6 2 2,8 4 2 2,10 2 4 2,14 4 2 2,16 6 2 2,18 8 2 2,8 14 2 6,10 12 4 2,14 14 2 6",
    "arrow-left": "4 11 16 2,6 13 2 2,8 15 2 2,10 17 2 2,6 9 2 2,8 7 2 8,10 5 2 12",
    "arrow-right": "4 11 16 2,16 13 2 2,14 15 2 2,12 17 2 2,16 9 2 2,14 7 2 8,12 5 2 12",
    "map-pin": "7 2 10 2,5 4 2 2,17 4 2 2,7 17 2 2,9 19 2 2,15 17 2 2,13 19 2 2,11 21 2 2,5 14 2 3,17 14 2 3,3 6 2 8,19 6 2 8,10 6 4 2,8 8 2 4,10 12 4 2,14 8 2 4",
    "hand": "21 7 2 5,17 5 2 7,13 3 2 8,9 3 2 8,5 5 2 8,19 5 2 2,15 3 2 2,11 1 2 2,7 3 2 2,3 11 2 2,1 13 2 2,1 15 2 2,3 17 2 2,5 19 2 2,7 21 12 2,19 19 2 2,21 12 2 7,5 13 2 2,7 15 2 2",
    "user-plus-sharp": "18 18 2 4,18 16 2 6,16 18 6 2,7 2 10 2,7 10 10 2,15 4 2 6,7 4 2 6,4 14 2 8,6 14 8 2",
    "cellular-signal-3": "4 14 2 4,11 10 2 8,18 4 2 14,2 16 2 3,9 12 2 6,16 6 2 12,6 14 2 5,13 10 2 8,20 4 2 14,2 18 6 2,9 18 6 2,16 18 6 2",
    "battery-full": "4 5 14 2,4 17 14 2,2 7 2 10,18 5 2 14,20 9 2 6,6 9 2 6,10 9 2 6,14 9 2 6",
    "box": "14 4 4 2,10 2 4 2,6 8 4 2,6 18 4 2,10 10 4 2,10 20 4 2,14 8 4 2,14 18 4 2,6 4 4 2,2 6 4 2,2 16 4 2,18 6 4 2,18 16 4 2,2 6 2 12,20 6 2 12,12 12 2 8",
    "tree-pine": "11 2 2 2,9 4 2 2,13 4 2 2,15 6 2 2,7 6 2 2,7 10 2 2,5 12 2 2,7 14 2 2,5 16 2 2,3 18 18 2,13 8 2 2,15 10 2 2,9 8 2 2,17 12 2 2,15 14 2 2,17 16 2 2,11 20 2 2",
    "sofa": "5 3 14 2,3 5 2 3,1 8 6 2,1 10 2 7,3 17 18 2,21 10 2 7,17 8 6 2,17 10 2 2,7 12 10 2,5 10 2 2,11 5 2 7,19 5 2 3,19 19 2 2,3 19 2 2",
    "sparkle": "11 1 2 4,11 19 2 4,9 5 2 4,9 15 2 4,13 5 2 4,13 15 2 4,5 9 4 2,15 9 4 2,1 11 4 2,19 11 4 2,5 13 4 2,15 13 4 2",
    "users": "6 3 6 2,4 5 2 4,12 5 2 4,6 9 6 2,4 13 10 2,2 15 2 6,14 15 2 6,15 3 3 2,18 5 2 4,15 9 3 2,17 13 3 2,20 15 2 6",
    "user": "9 3 6 2,7 5 2 4,15 5 2 4,9 9 6 2,7 13 10 2,5 15 2 6,17 15 2 6",
    "caret-down": "5 9 14 2,7 11 10 2,9 13 6 2,11 15 2 2",
    "car": "7 5 10 2,5 7 2 4,17 7 2 4,3 11 18 2,1 13 2 5,21 13 2 5,3 18 18 2,5 20 3 2,16 20 3 2,5 14 3 2,16 14 3 2",
    "send": "4 4 2 16,6 4 3 2,9 6 3 2,12 8 3 2,15 10 3 2,18 11 2 2,15 12 3 2,12 14 3 2,9 16 3 2,6 18 3 2,6 11 8 2",
    "clock": "8 2 8 2,6 4 2 2,16 4 2 2,4 6 2 2,18 6 2 2,2 8 2 8,20 8 2 8,4 16 2 2,18 16 2 2,6 18 2 2,16 18 2 2,8 20 8 2,11 6 2 6,13 12 2 2,15 14 2 2",
    "gift": "7 2 4 2,13 2 4 2,5 4 2 2,17 4 2 2,2 6 20 2,2 8 2 4,20 8 2 4,2 12 20 2,4 14 2 6,18 14 2 6,4 20 16 2,11 4 2 16",
    "save": "2 2 14 2,2 4 2 16,2 20 20 2,20 8 2 12,16 4 2 2,18 6 2 2,6 4 2 6,12 4 2 6,8 8 4 2,6 14 12 2,6 16 2 4,16 16 2 4",
    # not in the prototype: the Add Friends "send request" arrow to a bar (the attached design frames), on the same grid
    "arrow-bar": "2 11 13 2,13 13 2 2,11 15 2 2,9 17 2 2,13 9 2 2,11 7 2 2,9 5 2 2,18 5 2 14",
}
S = 4
for name, data in RECTS.items():
    im = Image.new("RGBA", (24 * S, 24 * S), (255, 255, 255, 0))
    d = ImageDraw.Draw(im)
    for r in data.split(","):
        x, y, w, h = (float(v) for v in r.split())
        d.rectangle([x * S, y * S, (x + w) * S - 1, (y + h) * S - 1], fill=(255, 255, 255, 255))
    im.save(os.path.join(OUT, "icon-" + name + ".png"), optimize=True)

# ---------------------------------------------------------------- Figma SVG exports, rasterised by headless Chrome at 4x
CHROME = next((p for p in [r"C:\Program Files\Google\Chrome\Application\chrome.exe",
                           r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"] if os.path.exists(p)), None)
SVGS = {  # name -> (width, height) as drawn, and whether to whiten it (tinted in the game)
    "apple": (24, 24, True), "check": (24, 24, True), "close": (24, 24, True), "star": (24, 24, True),
    "plus": (20, 20, True), "deno": (48, 48, True), "map-marker": (32, 43, False),
    "online": (20, 20, False), "offline": (24, 24, False),
}
tmp = tempfile.mkdtemp(prefix="phone-ui-")
for name, (w, h, white) in SVGS.items():
    W, H = w * S, h * S
    html = os.path.join(tmp, name + ".html")
    with open(html, "w", encoding="utf-8") as f:
        f.write('<!doctype html><html><body style="margin:0;background:transparent">'
                f'<img src="file:///{os.path.join(SVG, name + ".svg").replace(os.sep, "/")}" style="display:block;width:{W}px;height:{H}px"></body></html>')
    shot = os.path.join(tmp, name + ".png")
    subprocess.run([CHROME, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                    "--default-background-color=00000000", "--allow-file-access-from-files", f"--window-size={max(W, 600)},{max(H, 600)}",
                    f"--screenshot={shot}", "file:///" + html.replace(os.sep, "/")], check=True, capture_output=True, timeout=60)
    im = Image.open(shot).convert("RGBA").crop((0, 0, W, H))
    if white:
        a = im.getchannel("A")
        im = Image.new("RGBA", im.size, (255, 255, 255, 0))
        im.putalpha(a)
    im.save(os.path.join(OUT, "icon-" + name + ".png"), optimize=True)

# ---------------------------------------------------------------- dot pattern tiles (28 x 17.5 at 4x)
for name, rgb, alpha in [("blue", (0x18, 0x6D, 0xD9), 255), ("ink", (0x2D, 0x43, 0x61), 51), ("amber", (0xBF, 0x8A, 0x3F), 115),
                         ("white", (255, 255, 255), 64)]:
    im = Image.new("RGBA", (112, 70), rgb + (0,))
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, 13, 13], fill=rgb + (alpha,))
    d.rectangle([56, 35, 69, 48], fill=rgb + (alpha,))
    im.save(os.path.join(OUT, "dots-" + name + ".png"), optimize=True)

# ---------------------------------------------------------------- the dashed rule (inventory value: 11.77 px dashes, 11.77 gaps, #F9DEB9)
im = Image.new("RGBA", (94, 8), (0xF9, 0xDE, 0xB9, 0))
ImageDraw.Draw(im).rectangle([0, 0, 46, 7], fill=(0xF9, 0xDE, 0xB9, 255))
im.save(os.path.join(OUT, "dash.png"), optimize=True)

# ---------------------------------------------------------------- the quest rows' rule (22 px dashes, 14 px gaps, 2 px, neutral-100)
im = Image.new("RGBA", (72, 4), (0xD5, 0xD9, 0xDF, 0))
ImageDraw.Draw(im).rectangle([0, 0, 43, 3], fill=(0xD5, 0xD9, 0xDF, 255))
im.save(os.path.join(OUT, "dash-row.png"), optimize=True)

# ---------------------------------------------------------------- the minimap's heading arrow (hud.css: a 52 px box, white 6 px stroke; red in the final frames), pointing up, in a 64 px box
K = 16
im = Image.new("RGBA", (64 * K, 64 * K), (255, 255, 255, 0))
d = ImageDraw.Draw(im)
pts = [(8, 8), (44, 21), (27, 28), (21, 44)]
P = [((x + 6) * K, (y + 6) * K) for x, y in pts]
d.line(P + [P[0]], fill=(255, 255, 255, 255), width=6 * K)
for x, y in P:
    d.ellipse([x - 3 * K, y - 3 * K, x + 3 * K, y + 3 * K], fill=(255, 255, 255, 255))
d.polygon(P, fill=(0xF1, 0x46, 0x41, 255))
im.rotate(-45, Image.BICUBIC, expand=False).resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, "icon-heading.png"), optimize=True)

# ---------------------------------------------------------------- a white 20 px-radius tile at 3x, for the HUD pieces that stay on uGUI (nine-sliced and tinted there)
im = Image.new("RGBA", (144 * 4, 144 * 4), (255, 255, 255, 0))
ImageDraw.Draw(im).rounded_rectangle([0, 0, 144 * 4 - 1, 144 * 4 - 1], radius=60 * 4, fill=(255, 255, 255, 255))
im.resize((144, 144), Image.LANCZOS).save(os.path.join(OUT, "ui-round.png"), optimize=True)

# ---------------------------------------------------------------- the empty inventory slot: a dashed 2 px #F5CD96 outline, 24 px corners
W = 160 * 2
im = Image.new("RGBA", (W, W), (0, 0, 0, 0))
big = Image.new("RGBA", (W * 4, W * 4), (0, 0, 0, 0))
d = ImageDraw.Draw(big)
d.rounded_rectangle([4 * 2, 4 * 2, W * 4 - 1 - 4 * 2, W * 4 - 1 - 4 * 2], radius=23 * 8, outline=(0xF5, 0xCD, 0x96, 255), width=2 * 8)
# cut the outline into 12 px dashes with 12 px gaps along the straight runs (the corners stay whole, as the browser draws them)
cut = ImageDraw.Draw(big)
step = 12 * 8
for i in range(0, W * 4, step * 2):
    for a, b in [(i + step, i + 2 * step)]:
        if a > 26 * 8 and b < W * 4 - 26 * 8:
            cut.rectangle([a, 0, b - 1, 3 * 8], fill=(0, 0, 0, 0))
            cut.rectangle([a, W * 4 - 3 * 8, b - 1, W * 4], fill=(0, 0, 0, 0))
            cut.rectangle([0, a, 3 * 8, b - 1], fill=(0, 0, 0, 0))
            cut.rectangle([W * 4 - 3 * 8, a, W * 4, b - 1], fill=(0, 0, 0, 0))
big.resize((W, W), Image.LANCZOS).save(os.path.join(OUT, "slot-empty.png"), optimize=True)

print("wrote", len(os.listdir(OUT)), "files to", OUT)
