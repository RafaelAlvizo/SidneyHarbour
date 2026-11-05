"""Harbor Arcade, Part 2: the art the arcade minigames load at runtime.

    python Tools/art_scripts/art/make_arcade_minigames.py <minigame kit folder> [--no-emoji]

Reads the extracted minigame kit (the StitchingGame "Parlor Arcade" games; default ../stitching-minigames-kit next to
the repo) and writes Assets/Sidney/Resources/ArcadeGames/:

  Scenes/   the painted rooms the observation games are played on (aspect kept exactly: their hotspots are in %)
  Notions/  the sewing-notion cut-outs (threads, hoops, bags...), trimmed to their alpha and capped at 320 px.
            The kit ships most of them twice (thread-rush/ and where-i-see-it/); they are stored once.
  Emoji/    Microsoft Fluent Emoji (3D, MIT licence) for the item art the web games drew with system emoji, which
            Unity's text can't show.  Downloaded once from jsDelivr and cached in ArtSource/FluentEmoji.

Everything is plain PNG/JPG; SidneyAssetPostprocessor imports /Resources/ArcadeGames/ as clamped, mip-free sprites.
"""
import hashlib
import io
import os
import sys
import urllib.parse
import urllib.request

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Sidney', 'Resources', 'ArcadeGames')
CACHE = os.path.join(ROOT, 'ArtSource', 'FluentEmoji')

# scene name -> kit file (under public/minigames)
SCENES = {
    'fd1_original': 'find-differences/level-1/original.jpg',
    'fd1_changed': 'find-differences/level-1/differences.jpg',
    'fd2_original': 'find-differences/level-2/original.jpg',
    'fd2_changed': 'find-differences/level-2/differences.jpg',
    'fd3_original': 'find-differences/level-3/original.jpg',
    'fd3_changed': 'find-differences/level-3/differences.jpg',
    'sampler_room': 'vanished-sampler/stitching-room.jpg',
    'shop_exterior': 'where-i-see-it/exterior.png',
    'shop_interior': 'where-i-see-it/interior.png',
}

# notion name -> kit file; duplicates elsewhere in the kit are detected by content and skipped
NOTIONS = {
    'needle': 'where-i-see-it/needle.png',
    'scissors': 'where-i-see-it/rustic_scissors.png',
    'pink_bag': 'where-i-see-it/pink_bag.png',
    'green_bag': 'where-i-see-it/green_bag.png',
    'floral_bag': 'thread-rush/floral_bag.png',
    'floral_hoop': 'where-i-see-it/floral_hoop.png',
    'ocean_hoop': 'where-i-see-it/ocean_hoop.png',
    'sunflower_hoop': 'where-i-see-it/sunflower_hoop.png',
    'empty_hoop': 'where-i-see-it/hoop_empty.png',
    'hoop_fabric': 'where-i-see-it/hoop_fabric.png',
    'handbook': 'where-i-see-it/embroidery_handbook.png',
    'patterns': 'where-i-see-it/botanical_patterns.png',
    'open_book': 'where-i-see-it/open_book.png',
    'thread_rack': 'where-i-see-it/thread_rack.png',
    'thread_blue': 'where-i-see-it/thread_blue.png',
    'thread_cream': 'where-i-see-it/thread_cream.png',
    'thread_pink': 'where-i-see-it/thread_pink.png',
    'thread_purple': 'where-i-see-it/thread_purple.png',
    'thread_rainbow': 'where-i-see-it/thread_rainbow.png',
    'thread_red': 'where-i-see-it/thread_red.png',
    'thread_sage': 'where-i-see-it/thread_sage.png',
    'thread_teal': 'where-i-see-it/thread_teal.png',
    'thread_yellow': 'where-i-see-it/thread_yellow.png',
}

# file name -> Fluent Emoji folder (the CLDR name).  These stand in for the emoji the web games used.
EMOJI = {
    'thread': 'Thread', 'yarn': 'Yarn', 'needle': 'Sewing needle', 'pushpin': 'Pushpin', 'round_pushpin': 'Round pushpin',
    'scissors': 'Scissors', 'ribbon': 'Ribbon', 'reminder_ribbon': 'Reminder ribbon', 'ruler': 'Straight ruler',
    'triangle_ruler': 'Triangular ruler', 'blossom': 'Cherry blossom', 'bandage': 'Adhesive bandage', 'tea': 'Hot beverage',
    'tomato': 'Tomato', 'wheel': 'Wheel', 'wavy': 'Wavy dash', 'knot': 'Knot', 'crayon': 'Crayon', 'chopsticks': 'Chopsticks',
    'abacus': 'Abacus', 'ring': 'Hollow red circle', 'pencil': 'Pencil', 'book': 'Open book', 'cloud': 'Cloud',
    'mushroom': 'Mushroom', 'socks': 'Socks', 'cookie': 'Cookie', 'mouse': 'Mouse face', 'glasses': 'Glasses',
    'star': 'Glowing star', 'hourglass': 'Hourglass not done', 'basket': 'Basket', 'bulb': 'Light bulb',
    'magnifier': 'Magnifying glass tilted right', 'lock': 'Locked', 'teddy': 'Teddy bear', 'couch': 'Couch and lamp',
    'bed': 'Bed', 'house': 'House with garden', 'crown': 'Crown', 'envelope': 'Envelope', 'footprints': 'Footprints',
    'button': 'Radio button', 'window': 'Window', 'note': 'Memo', 'trophy': 'Trophy', 'sparkles': 'Sparkles',
    'puzzle': 'Puzzle piece', 'palette': 'Artist palette', 'cabinet': 'File cabinet', 'joystick': 'Joystick',
    'stopwatch': 'Stopwatch', 'heart': 'Red heart', 'eye': 'Eye', 'dice': 'Game die', 'bucket': 'Bucket',
    'droplet': 'Droplet', 'sponge': 'Sponge', 'swap': 'Counterclockwise arrows button', 'seedling': 'Seedling',
    'sunflower': 'Sunflower', 'wave': 'Water wave', 'rainbow': 'Rainbow', 'barn': 'House', 'tulip': 'Tulip',
    'party': 'Party popper', 'brain': 'Brain', 'target': 'Bullseye', 'gift': 'Wrapped gift', 'drawer': 'Card file box',
    'teacup': 'Teacup without handle', 'lipstick': 'Lipstick', 'cat': 'Cat face',
}


def kit_path(kit, rel):
    return os.path.join(kit, 'public', 'minigames', *rel.split('/'))


def digest(path):
    with open(path, 'rb') as f:
        return hashlib.sha1(f.read()).hexdigest()


def scenes(kit):
    os.makedirs(os.path.join(OUT, 'Scenes'), exist_ok=True)
    for name, rel in SCENES.items():
        im = Image.open(kit_path(kit, rel)).convert('RGB')
        im.save(os.path.join(OUT, 'Scenes', name + '.jpg'), quality=90, optimize=True)
        print('scene', name, im.size)
    hoop = Image.open(kit_path(kit, 'discover-the-code/hoop-fabric.png')).convert('RGBA')
    hoop.thumbnail((768, 768), Image.LANCZOS)
    hoop.save(os.path.join(OUT, 'Scenes', 'code_hoop.png'), optimize=True)


def notions(kit):
    os.makedirs(os.path.join(OUT, 'Notions'), exist_ok=True)
    seen = {}
    for name, rel in NOTIONS.items():
        path = kit_path(kit, rel)
        h = digest(path)
        if h in seen:
            print('notion', name, 'is the same picture as', seen[h])
        seen.setdefault(h, name)
        im = Image.open(path).convert('RGBA')
        box = im.getchannel('A').point(lambda a: 255 if a > 8 else 0).getbbox()
        if box:
            im = im.crop(box)
        im.thumbnail((320, 320), Image.LANCZOS)
        # square canvas so every notion sits in the same box
        side = max(im.size)
        canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
        canvas.paste(im, ((side - im.width) // 2, (side - im.height) // 2))
        canvas.save(os.path.join(OUT, 'Notions', name + '.png'), optimize=True)
        print('notion', name, canvas.size)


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


if __name__ == '__main__':
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    kit = os.path.abspath(args[0]) if args else os.path.abspath(os.path.join(ROOT, '..', 'stitching-minigames-kit'))
    scenes(kit)
    notions(kit)
    if '--no-emoji' not in sys.argv:
        emoji()
