"""The Star Theater on the painted town maps (UI/Map/map.png and UI/Phone/img-minimap.png, the same picture at half the size):
the flat-roofed building beside Harbour Homes Realty gives way to the theater, drawn in the pictures' own manner.
Run after make_map_places.py on a fresh export (python make_map_theater.py -- <project root> [out folder]); a picture that
already has the theater is left alone."""
import math, os, sys
from PIL import Image, ImageDraw, ImageFilter

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
UI = os.path.join(args[0], 'Assets', 'Sidney', 'Resources', 'UI')
# pixels of the 2682 x 2346 map (4.19 to the metre): the theater's walls are x -43.2..-21.6, z 15..34.5 in the town
OLD, PAVING = (1577, 970, 1626, 1054), (1630, 906, 1676, 964)
X0, X1, Y0, Y1 = 1580, 1668, 953, 1034
SS = 8
LINE, ROOF, ROOF_L, CREAM, WALL, RED, GOLD = '#5B3A33', '#C9705A', '#DB8A6E', '#FBEFD6', '#F3CFA4', '#B8322F', '#F2B93F'


def star(d, cx, cy, r, fill, line=None):
    d.polygon([(cx + (r if k % 2 == 0 else r * .45) * math.sin(k * math.pi / 5), cy - (r if k % 2 == 0 else r * .45) * math.cos(k * math.pi / 5)) for k in range(10)], fill=fill, outline=line, width=6 if line else 0)


def patch(path, out):
    im = Image.open(path).convert('RGB'); k = im.size[0] / 2682.0
    s = lambda *v: tuple(int(round(a * k)) for a in v)
    r, g, b = im.getpixel(s(1624, 1031))
    if r > g + 70: print('already has the theater:', path); return
    pave = im.crop(s(*PAVING)); x0, y0, x1, y1 = s(*OLD); w, h = pave.size
    for y in range(y0, y1, h):
        for x in range(x0, x1, w): im.paste(pave.crop((0, 0, min(w, x1 - x), min(h, y1 - y))), (x, y))
    # a soft shadow, then the building at eight times the size
    shade = Image.new('L', im.size, 0); ImageDraw.Draw(shade).rectangle(s(X0 + 3, Y0 + 6, X1 + 4, Y1 + 5), fill=95)
    im.paste(Image.new('RGB', im.size, (70, 60, 60)), (0, 0), shade.filter(ImageFilter.GaussianBlur(3 * k)))
    W, H = X1 - X0, Y1 - Y0; art = Image.new('RGBA', ((W + 8) * SS, (H + 12) * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(art)
    B = lambda a, b_, c, e: tuple(int((v + 4) * SS) for v in (a, b_, c, e))
    box = lambda a, b_, c, e, fill, r=1.5, wd=1.2: d.rounded_rectangle(B(a, b_, c, e), r * SS, fill=fill, outline=LINE, width=int(wd * SS))
    for x in (0, W - 23): box(x, 9, x + 23, H - 3, WALL); box(x + 2.5, 11.5, x + 20.5, H - 14, CREAM, 1, .7); d.rectangle(B(x + 4.5, H - 10.5, x + 18.5, H - 5), fill=GOLD if x else '#8FB7C9')
    box(18, 0, W - 18, H - 3, ROOF); box(21, 3, W - 21, H - 20, ROOF_L, 1, .8)
    for y in range(10, H - 22, 9): d.line(B(22, y, W - 22, y), fill=ROOF, width=int(.7 * SS))
    box(18, H - 18, W - 18, H - 2, CREAM)                                                  # the facade seen from above, the marquee under it
    box(23, H - 8, W - 23, H + 3, RED, 2)
    for x in range(27, W - 24, 5): d.ellipse(B(x - .9, H + .2, x + .9, H + 2), fill='#FFE9A8')
    star(d, (W / 2 + 4) * SS, (H - 13 + 4) * SS, 9.5 * SS, GOLD, LINE)
    art = art.resize((int(round(art.width / SS * k)), int(round(art.height / SS * k))), Image.LANCZOS)
    im.paste(art, s(X0 - 4, Y0 - 4), art)
    im.save(out, optimize=True); print('drew the theater:', out)


for name in (os.path.join('Map', 'map.png'), os.path.join('Phone', 'img-minimap.png')):
    path = os.path.join(UI, name); patch(path, os.path.join(args[1], os.path.basename(name)) if len(args) > 1 else path)
