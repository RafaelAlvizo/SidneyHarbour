"""The painted town maps (UI/Map/map.png and UI/Phone/img-minimap.png) brought up to the places' new lots (SH-087): the four
buildings that left Beacon Avenue stand on their new lots, and the small gardens are drawn where they stood.  Uses the
pictures' own buildings, paving, grass and trees.

Run once on the design's pictures (python make_map_places.py -- <project root> [out folder]); it leaves a picture that already
has the gardens alone.  A fresh export of the design needs it again."""
import os, sys
from PIL import Image, ImageDraw, ImageFilter

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
root = args[0]
UI = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'UI')
# all numbers below are pixels of the 2682 x 2346 map; the minimap is the same picture at half the size
CAFE, LIBRARY, ARCADE, SEWING = (1228, 1138, 1281, 1222), (1280, 1138, 1331, 1222), (943, 996, 990, 1058), (1395, 980, 1445, 1056)
STRIP = (1446, 952, 1468, 1060)
TO = [(LIBRARY, (950, 843)), (ARCADE, (412, 903)), (SEWING, (848, 1289)), (CAFE, (1537, 1352))]
CLEAR = [(1224, 1132, 1336, 1229), (947, 990, 991, 1064), (1446, 948, 1471, 1064)]     # the lots they leave, shadows and all
PAVING = (1108, 944, 1196, 989)                                                         # a plain piece of Beacon's paving
HOMES = [(378, 868, 438, 942), (820, 1258, 876, 1320), (1512, 1318, 1562, 1386), (926, 802, 976, 862)]     # the homes that stood on the new lots
GARDENS = [((1230, 1150, 1326, 1224), 2), ((951, 996, 986, 1060), 1), ((1449, 996, 1469, 1060), 0)]
WALK = 6
GRASS = (612, 876, 668, 924)
TREES = [(1798, 1031, 21), (1517, 1624, 27)]


def patch(path, out):
    im = Image.open(path).convert('RGB')
    k = im.size[0] / 2682.0
    s = lambda *v: tuple(int(round(x * k)) for x in v)
    probe = im.getpixel(s(1255, 1180))
    if probe[1] > probe[0]:
        print('already has the gardens:', path); return
    src = im.copy()
    def tile(box, piece):
        x0, y0, x1, y1 = box; w, h = piece.size
        for y in range(y0, y1, h):
            for x in range(x0, x1, w):
                im.paste(piece.crop((0, 0, min(w, x1 - x), min(h, y1 - y))), (x, y))
    paving, grass = src.crop(s(*PAVING)), src.crop(s(*GRASS))
    for c in CLEAR:
        tile(s(*c), paving)
    # the buildings on their new lots: the lawn under them first (the home that stood there), then the building and a soft shadow
    for h in HOMES:
        tile(s(*h), grass)
    for box, (cx, cy) in TO:
        b = src.crop(s(*box)); w, h = b.size
        x, y = int(round(cx * k - w / 2)), int(round(cy * k - h / 2))
        m = 2
        tile((x - m, y - m, x + w + m, y + h + m), grass)
        shade = Image.new('L', im.size, 0); ImageDraw.Draw(shade).rectangle((x + 1, y + 3, x + w + m // 2, y + h + m // 2), fill=90)
        im.paste(Image.new('RGB', im.size, (60, 70, 60)), (0, 0), shade.filter(ImageFilter.GaussianBlur(2 * k)))
        if box is SEWING:                                                              # its own colour: the restaurant keeps the orange one
            r, g, bl = b.split(); b = Image.merge('RGB', (r.point(lambda v: int(v * .80)), g.point(lambda v: int(v * .84)), bl.point(lambda v: min(255, int(v * .85) + 34))))
        im.paste(b, (x, y))
    # the gardens: lawns with paths between them, an outline as the picture's own lawns have, and a tree on each
    d = ImageDraw.Draw(im); edge = tuple(int(v * .72) for v in grass.getpixel((2, 2)))
    n = 0
    for (x0, y0, x1, y1), paths in GARDENS:
        col = (x1 - x0 - paths * WALK) / (paths + 1.0)
        for c in range(paths + 1):
            gap = y0 + (y1 - y0) * (.36 if c % 2 == 0 else .55)
            for a, b_ in ((y0, gap - 3), (gap + 3, y1)):
                box = s(x0 + c * (col + WALK), a, x0 + c * (col + WALK) + col, b_)
                tile(box, grass); d.rectangle(box, outline=edge)
            tx, ty, r = TREES[0]; r_ = min(r, col * .62); cut = src.crop(s(tx - r, ty - r, tx + r, ty + r))
            size = max(4, int(round(2 * r_ * k))); cut = cut.resize((size, size), Image.LANCZOS)
            mask = Image.new('L', (size * 4, size * 4), 0); ImageDraw.Draw(mask).ellipse((3, 3, size * 4 - 4, size * 4 - 4), fill=255)
            px, py = s(x0 + c * (col + WALK) + col / 2, (gap + 5 + y1) / 2 if c % 2 == 0 else (y0 + gap - 5) / 2)
            im.paste(cut, (px - size // 2, py - size // 2), mask.resize((size, size), Image.LANCZOS)); n += 1
    im.save(out, optimize=True)
    print('%s: 4 buildings moved, 3 gardens, %d trees' % (out, n))


for name in (os.path.join('Map', 'map.png'), os.path.join('Phone', 'img-minimap.png')):
    path = os.path.join(UI, name)
    patch(path, os.path.join(args[1], os.path.basename(name)) if len(args) > 1 else path)
