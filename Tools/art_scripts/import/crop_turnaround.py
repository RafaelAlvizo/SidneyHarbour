"""Splits a three-view character turnaround (front, side, back on a plain background) into
three images with transparent backgrounds.  python crop_turnaround.py <sheet.png> <out dir> <name>"""
import sys, os
import numpy as np
from PIL import Image, ImageFilter

sheet, out, name = sys.argv[1:4]
im = Image.open(sheet).convert('RGB')
a = np.asarray(im).astype(np.float32)
H, W, _ = a.shape
# the background is a soft grey gradient: estimate it per row from the left/right margins
bg = (a[:, :12].mean(axis=1) + a[:, -12:].mean(axis=1)) / 2
diff = np.sqrt(((a - bg[:, None, :]) ** 2).sum(axis=2))
fg = diff > 18
# drop the soft grey contact shadow: unsaturated pixels darker than the background
mx, mn = a.max(axis=2), a.min(axis=2)
sat = (mx - mn) / np.maximum(mx, 1)
shadow = (sat < 0.12) & (a.mean(axis=2) < bg.mean(axis=1)[:, None] - 2) & (diff < 70)
fg &= ~shadow


def keep_big(m, min_px=400):
    # flood-fill labelling; keep only sizeable blobs (no specks)
    lab = np.zeros(m.shape, np.int32); n = 0; keep = np.zeros_like(m)
    for y, x in zip(*np.nonzero(m)):
        if lab[y, x]: continue
        n += 1; stack = [(y, x)]; lab[y, x] = n; px = []
        while stack:
            cy, cx = stack.pop(); px.append((cy, cx))
            for ny, nx in ((cy + 1, cx), (cy - 1, cx), (cy, cx + 1), (cy, cx - 1)):
                if 0 <= ny < m.shape[0] and 0 <= nx < m.shape[1] and m[ny, nx] and not lab[ny, nx]:
                    lab[ny, nx] = n; stack.append((ny, nx))
        if len(px) >= min_px:
            ys, xs = zip(*px); keep[list(ys), list(xs)] = True
    return keep
fg = keep_big(fg)
# columns with (almost) no foreground separate the figures
cols = fg.sum(axis=0) > 3
runs, start = [], None
for x in range(W + 1):
    on = x < W and cols[x]
    if on and start is None: start = x
    if not on and start is not None:
        if x - start > 40: runs.append((start, x))
        start = None
print('figures at columns', runs)
assert len(runs) == 3, 'expected three figures, found %d' % len(runs)
for (x0, x1), view in zip(runs, ['front', 'side', 'back']):
    rows = np.where(fg[:, x0:x1].sum(axis=1) > 2)[0]
    y0, y1 = rows.min(), rows.max() + 1
    pad = 24
    X0, X1, Y0, Y1 = max(0, x0 - pad), min(W, x1 + pad), max(0, y0 - pad), min(H, y1 + pad)
    # alpha: keep everything connected to the figure, feather the edge a little
    mask = Image.fromarray((fg[Y0:Y1, X0:X1] * 255).astype(np.uint8))
    mask = mask.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.GaussianBlur(0.8))
    crop = im.crop((X0, Y0, X1, Y1)).convert('RGBA')
    crop.putalpha(mask)
    # square canvas, figure centred (what image-to-3D models expect)
    side = max(crop.size) + 2 * pad
    canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    canvas.paste(crop, ((side - crop.size[0]) // 2, (side - crop.size[1]) // 2), crop)
    path = os.path.join(out, '%s_%s.png' % (name, view))
    canvas.save(path)
    print(view, path, canvas.size)
