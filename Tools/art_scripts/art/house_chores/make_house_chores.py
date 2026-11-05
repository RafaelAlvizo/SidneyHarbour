"""House chores: the art the household chores load at runtime.

    python Tools/art_scripts/art/house_chores/make_house_chores.py <household-chores folder> [--no-raster] [--no-emoji] [--no-vectors] [--crop-only]

Reads the extracted web chores package (Stitching Sidney's household minigames: src/chores/...) and writes
Assets/Sidney/Resources/HouseChores/:

  <Chore>/...   the painted art each chore shipped with (backgrounds as JPG, cut-outs as PNG; webp converted),
                scaled down to what the game needs and padded to multiples of 4 so they compress
  <Chore>/...   the pieces the web chores drew with SVG/CSS (garments, baskets, the remote, the fuse panel...),
                rendered from the web code itself in headless Chrome by render_vectors.mjs (--no-vectors skips it)
  Emoji/        Microsoft Fluent Emoji (3D, MIT licence) for the chore icons, cached in ArtSource/FluentEmoji

SidneyAssetPostprocessor imports /Resources/HouseChores/ as clamped, mip-free sprites.
"""
import json
import os
import subprocess
import sys
import urllib.parse
import urllib.request

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Sidney', 'Resources', 'HouseChores')
CACHE = os.path.join(ROOT, 'ArtSource', 'FluentEmoji')

H = 'src/chores/assets/household/'
M = 'src/chores/minigames/mopFloor/assets/'

# out name -> (source, longest side cap, format)
RASTER = {
    'Trash/background': (H + 'take-out-trash/background-trash.png', 1840, 'jpg'),
    'Trash/bag-black': (H + 'take-out-trash/bag-black.png', 420, 'png'),
    'Trash/bag-blue': (H + 'take-out-trash/bag-blue.png', 420, 'png'),
    'Trash/bin-black': (H + 'take-out-trash/bin-black.png', 640, 'png'),
    'Trash/bin-blue': (H + 'take-out-trash/bin-blue.png', 640, 'png'),

    'Dishes/background': (H + 'washing-dishes/background.jpg', 1840, 'jpg'),
    'Dishes/sink': (H + 'washing-dishes/sink.png', 1200, 'png'),
    'Dishes/faucet': (H + 'washing-dishes/faucet.png', 640, 'png'),
    'Dishes/dry-rack': (H + 'washing-dishes/dry-rack.png', 760, 'png'),
    'Dishes/plate': (H + 'washing-dishes/plate.png', 420, 'png'),
    'Dishes/glass': (H + 'washing-dishes/glass.png', 420, 'png'),
    'Dishes/cup-peach': (H + 'washing-dishes/cup-peach.png', 420, 'png'),
    'Dishes/cup-cream': (H + 'washing-dishes/cup-cream.png', 420, 'png'),
    'Dishes/sponge': (H + 'washing-dishes/sponge.png', 360, 'png'),

    'Dusting/bg-bedroom': (H + 'dusting/background-bedroom.png', 1670, 'jpg'),
    'Dusting/bg-living-room': (H + 'dusting/background-living-room.png', 1670, 'jpg'),
    'Dusting/bg-garage': (H + 'dusting/background-garage.png', 1670, 'jpg'),
    'Dusting/duster': (H + 'dusting/duster.png', 640, 'png'),

    'Fuse/background': (H + 'fuse-box/fusebox-background.jpg', 1840, 'jpg'),

    'Leaves/yard': (H + 'leaf-blowing/yard-grass.jpg', 1840, 'jpg'),
    'Leaves/blower': (H + 'leaf-blowing/leaf-blower.png', 420, 'png'),

    'Plants/soil-dry': (H + 'plants/soil-dry.webp', 420, 'png'),
    'Plants/soil-wet': (H + 'plants/soil-wet.webp', 420, 'png'),
    'Plants/sprout': (H + 'plants/sprout.webp', 148, 'png'),
    'Plants/watering-can': (H + 'plants/watering-can.webp', 420, 'png'),

    'Grass/grass': (H + 'cutting-grass/grass.png', 880, 'png'),
    'Grass/lawnmower': (H + 'cutting-grass/lawnmower.png', 420, 'png'),
    'Grass/bush-1': (H + 'cutting-grass/bush-1.png', 420, 'png'),
    'Grass/bush-2': (H + 'cutting-grass/bush-2.png', 420, 'png'),
    'Grass/flower-pot-1': (H + 'cutting-grass/flower-pot-1.png', 300, 'png'),
    'Grass/flower-pot-2': (H + 'cutting-grass/flower-pot-2.png', 300, 'png'),

    'Mop/bg-bedroom': (M + 'BGBR.jpg', 1840, 'jpg'),
    'Mop/bg-bathroom': (M + 'BGBH.jpg', 1840, 'jpg'),
    'Mop/bg-kitchen': (M + 'BGK.jpg', 1840, 'jpg'),
    'Mop/bg-living-room': (M + 'BGLR.jpg', 1840, 'jpg'),
    'Mop/bucket': (M + 'Cube.png', 520, 'png'),
    'Mop/mop': (M + 'Mop.png', 720, 'png'),
}
for n in ['b1', 'b2', 'b3', 'b4', 'b5', 'b6']:
    RASTER['Dusting/bedroom-' + n] = (H + 'dusting/bedroom-%s.png' % n, 600, 'png')
for n in ['g1', 'g2', 'g3', 'g4']:
    RASTER['Dusting/garage-' + n] = (H + 'dusting/garage-%s.png' % n, 600, 'png')
for n in ['l1', 'l2', 'l3', 'l4']:
    RASTER['Dusting/living-' + n] = (H + 'dusting/living-%s.png' % n, 600, 'png')
for i in range(1, 9):
    RASTER['Leaves/leaf-%d' % i] = (H + 'leaf-blowing/leaf-%d.png' % i, 128, 'png')
for p in ['coneflower', 'elephantEar', 'hellebore', 'kalanchoe', 'lily', 'ponytail']:
    for s in ['healthy', 'weak']:
        RASTER['Plants/%s-%s' % (p, s)] = (H + 'plants/%s-%s.webp' % (p, s), 400, 'png')
for g in ['bay', 'cottage', 'house', 'lilac']:
    RASTER['Plants/garden-' + g] = (H + 'plants/garden-%s.jpg' % g, 1440, 'jpg')
for b in ['round-shrub', 'box-hedge', 'dome-shrub']:
    RASTER['Bushes/' + b] = (H + 'bushes/%s.jpg' % b, 1280, 'jpg')
for v in ['village-street', 'harbor', 'cottage-bay', 'island-bay', 'countryside']:
    RASTER['Windows/' + v] = (H + 'window-cleaning/views/%s.jpg' % v, 1280, 'jpg')
for n, f in [('bathroom-mat', 'BH1'), ('bathroom-bin', 'BH2'), ('bedroom-bed', 'BR1'), ('bedroom-flowers', 'BR2'),
             ('bedroom-lamp', 'BR3'), ('bedroom-rug', 'BR4'), ('kitchen-fridge', 'K1'), ('kitchen-table', 'K2'),
             ('kitchen-chair-left', 'K3'), ('kitchen-chair-right', 'K4'), ('living-sofa', 'LR1'),
             ('living-table', 'LR2-table-v2'), ('living-tv', 'LR3-tv-v2')]:
    RASTER['Mop/' + n] = (M + f + '.png', 1024, 'png')

# file name -> Fluent Emoji folder (the CLDR name)
EMOJI = {
    'wrench': 'Wrench', 'antenna': 'Antenna bars', 'battery': 'Battery', 'potted_plant': 'Potted plant',
    'broom': 'Broom', 'plate': 'Fork and knife with plate', 'wastebasket': 'Wastebasket', 'zap': 'High voltage',
    'fallen_leaf': 'Fallen leaf', 'basket': 'Basket', 'window': 'Window', 'scissors': 'Scissors',
    'seedling': 'Seedling', 'bucket': 'Bucket', 'droplet': 'Droplet', 'check_button': 'Check mark button',
    'pushpin': 'Pushpin', 'round_pushpin': 'Round pushpin', 'sparkles': 'Sparkles', 'party': 'Party popper',
    'soap': 'Soap', 'sponge': 'Sponge', 'herb': 'Herb',
}


def mult4(im):
    w, h = im.size
    nw, nh = (w + 3) // 4 * 4, (h + 3) // 4 * 4
    if (nw, nh) == (w, h):
        return im
    if im.mode == 'RGBA':
        canvas = Image.new('RGBA', (nw, nh), (0, 0, 0, 0))
        canvas.paste(im, ((nw - w) // 2, (nh - h) // 2))
        return canvas
    return im.resize((nw, nh), Image.LANCZOS)


def raster(src):
    for name, (rel, cap, fmt) in RASTER.items():
        im = Image.open(os.path.join(src, rel))
        im = im.convert('RGBA' if fmt == 'png' else 'RGB')
        if max(im.size) > cap:
            s = cap / max(im.size)
            im = im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.LANCZOS)
        im = mult4(im)
        path = os.path.join(OUT, *name.split('/')) + '.' + fmt
        os.makedirs(os.path.dirname(path), exist_ok=True)
        if fmt == 'jpg':
            im.save(path, quality=88, optimize=True)
        else:
            im.save(path, optimize=True)
        print('raster', name, im.size)


def emoji():
    os.makedirs(os.path.join(OUT, 'Emoji'), exist_ok=True)
    os.makedirs(CACHE, exist_ok=True)
    for name, folder in EMOJI.items():
        stem = folder.lower().replace(' ', '_')
        cached = os.path.join(CACHE, stem + '_3d.png')
        if not os.path.exists(cached):
            url = 'https://cdn.jsdelivr.net/gh/microsoft/fluentui-emoji@main/assets/%s/3D/%s_3d.png' % (
                urllib.parse.quote(folder), stem)
            try:
                data = urllib.request.urlopen(url, timeout=30).read()
            except Exception as e:  # noqa: BLE001 - report and keep going
                print('emoji MISSING', name, folder, e)
                continue
            with open(cached, 'wb') as f:
                f.write(data)
        im = Image.open(cached).convert('RGBA')
        im.thumbnail((160, 160), Image.LANCZOS)
        im.save(os.path.join(OUT, 'Emoji', name + '.png'), optimize=True)
        print('emoji', name)


def vectors(src):
    """Runs render_vectors.mjs (the web chores' own SVG/CSS pieces, in headless Chrome) and crops what it shot."""
    work = os.path.join(ROOT, 'LocalToolData', 'HouseChoresRender')
    os.makedirs(work, exist_ok=True)
    if '--crop-only' not in sys.argv:
        subprocess.check_call(['node', os.path.join(HERE, 'render_vectors.mjs'), src, work])
    with open(os.path.join(work, 'manifest.json'), encoding='utf-8') as f:
        manifest = json.load(f)
    shots = {}
    for piece in manifest:
        page = piece['page']
        if page not in shots:
            shots[page] = Image.open(os.path.join(work, page)).convert('RGBA')
        x, y, w, h = piece['rect']
        im = shots[page].crop((round(x), round(y), round(x + w), round(y + h)))
        if piece.get('scale', 1) != 1:
            s = piece['scale']
            im = im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.LANCZOS)
        im = mult4(im)
        fmt = piece.get('fmt', 'png')
        path = os.path.join(OUT, *piece['name'].split('/')) + '.' + fmt
        os.makedirs(os.path.dirname(path), exist_ok=True)
        (im.convert('RGB') if fmt == 'jpg' else im).save(path, **({'quality': 90} if fmt == 'jpg' else {'optimize': True}))
        print('vector', piece['name'], im.size)


if __name__ == '__main__':
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    if not args:
        sys.exit(__doc__)
    src = os.path.abspath(args[0])
    os.makedirs(OUT, exist_ok=True)
    if '--no-raster' not in sys.argv:
        raster(src)
    if '--no-emoji' not in sys.argv:
        emoji()
    if '--no-vectors' not in sys.argv:
        vectors(src)
