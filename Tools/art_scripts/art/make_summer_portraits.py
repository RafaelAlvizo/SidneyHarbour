"""Summer, the Sidney BC News reporter who guides Play Tutorial (SidSlideTour).

Reads the seven poses in ArtSource/Summer (transparent PNGs, 1024 x 1536, as supplied) and writes the game's
portraits to Assets/Sidney/Resources/Harbour/summer_<pose>.png, plus summer_face.png (the round face on her tips and the
objective chip).  Stray near-transparent pixels are removed, the colour under transparent pixels is bled out from
the figure's edge (no dark fringe when the picture is scaled), and every pose is put on the same footing: feet on
one line, the same height, the figure centred on the same column.

    python Tools/art_scripts/art/make_summer_portraits.py [repo root]
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

POSES = ["wave", "present", "point", "thumbs", "notepad", "clap", "mic"]
W, H = 1024, 1536
FEET_Y = 1490          # the soles of her shoes, in every pose
BODY_X = 512           # the middle of her body (hips), in every pose
TALL = 1464            # head to sole, in every pose (the notepad pose was drawn a little larger)


def clean(im):
    a = np.array(im.convert("RGBA"))
    alpha = a[..., 3]
    alpha[alpha < 14] = 0
    # single stray specks far from the figure: keep only what touches the big shape
    solid = Image.fromarray((alpha > 0).astype(np.uint8) * 255)
    near = np.array(solid.filter(ImageFilter.GaussianBlur(6))) > 40
    alpha[~near] = 0
    a[..., 3] = alpha
    return a


def bleed(a, passes=12):
    """Colour for the transparent pixels round the figure: the mean of their opaque neighbours, a ring at a time."""
    rgb = a[..., :3].astype(np.float32)
    known = a[..., 3] > 0
    for _ in range(passes):
        total = np.zeros_like(rgb)
        count = np.zeros(known.shape, np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dx == 0 and dy == 0:
                    continue
                k = np.roll(np.roll(known, dy, 0), dx, 1)
                c = np.roll(np.roll(rgb, dy, 0), dx, 1)
                total += c * k[..., None]
                count += k
        grow = (~known) & (count > 0)
        rgb[grow] = total[grow] / count[grow][:, None]
        known = known | grow
    rgb[~known] = rgb[known].mean(0) if known.any() else 0
    out = a.copy()
    out[..., :3] = np.clip(rgb, 0, 255).astype(np.uint8)
    return out


def hips_x(alpha):
    """The middle of the figure at trouser height (arms are above it in every pose)."""
    rows = alpha[1000:1300]
    cols = np.where(rows.max(0) > 128)[0]
    return int((cols.min() + cols.max()) / 2) if len(cols) else W // 2


def main():
    root = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else ".")
    src = os.path.join(root, "ArtSource", "Summer")
    dst = os.path.join(root, "Assets", "Sidney", "Resources", "Harbour")
    os.makedirs(dst, exist_ok=True)
    for pose in POSES:
        im = Image.open(os.path.join(src, pose + ".png"))
        if im.size != (W, H):
            im = im.resize((W, H), Image.LANCZOS)
        a = clean(im)
        ys = np.where(a[..., 3].max(1) > 128)[0]
        tall = int(ys.max() - ys.min())
        if abs(tall - TALL) > 12:
            k = TALL / tall
            small = Image.fromarray(a).resize((round(W * k), round(H * k)), Image.LANCZOS)
            canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
            canvas.paste(small, ((W - small.width) // 2, (H - small.height) // 2))
            a = clean(canvas)
            ys = np.where(a[..., 3].max(1) > 128)[0]
        dy = FEET_Y - int(ys.max())
        dx = BODY_X - hips_x(a[..., 3])
        box = Image.fromarray(a).getbbox()
        # never push a hand off the picture
        dx = max(-box[0] + 4, min(dx, W - box[2] - 4))
        dy = max(-box[1] + 4, min(dy, H - box[3] - 4))
        moved = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        moved.paste(Image.fromarray(a), (dx, dy))
        out = Image.fromarray(bleed(np.array(moved)))
        out.save(os.path.join(dst, "summer_" + pose + ".png"), optimize=True)
        print(pose, "shift", dx, dy, "box", out.getbbox())
        if pose == "present":
            # the face for the objective chip: a square round her head
            b = np.array(out)[..., 3]
            head = np.where(b[: 520].max(0) > 128)[0]
            cx = int((head.min() + head.max()) / 2)
            top = int(np.where(b.max(1) > 128)[0].min())
            size = 500
            face = out.crop((cx - size // 2, top - 6, cx + size // 2, top - 6 + size)).resize((256, 256), Image.LANCZOS)
            face.save(os.path.join(dst, "summer_face.png"), optimize=True)


if __name__ == "__main__":
    main()
