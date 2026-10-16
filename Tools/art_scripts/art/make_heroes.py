"""The two playable heroes (character select), after the reference sheet ref2.png:
  Leo (hero_boy)  - red knit beanie, blue jacket over a cream hoodie, crossbody bag, dark cargo
                    shorts, striped socks and red/white sneakers.
  Mia (hero_girl) - straw hat with a blue ribbon bow, little pigtails, white sailor top, denim
                    overall-shorts, sandals, and a little duck plush clipped to her overalls.
Built with the shared chibi clay-toy builder in make_characters.py, on the same Unity-humanoid
skeleton as the townsfolk so every animation retargets.

    python make_heroes.py -- <out dir> [hero_boy hero_girl]
Output: <out>/Assets/Sidney/Characters/hero_*.fbx and the hero materials merged into
characters.json (read from <out> if present, else from the project)."""
import sys, os, json
sys.path.insert(0, os.path.dirname(__file__))
import bpy
import make_characters as mc
from cozylib import reset, clear_scene

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
CHARS = OUT + '/Assets/Sidney/Characters/'
PROJECT_CHARS = mc.PROJECT_CHARS

HEROES = [
    dict(id='hero_boy', name='Leo', skin='#F9CFB2', hair='messy', hair_color='#4A2E20', brow='#3E2418',
         hat='beanie', hat_color='#C8483B', hat2='#E4DCCB', hat3='#8A8076',
         top='#F2EADB', collar='hood', hood_cuffs=True, jacket='#5677A6',
         bottom='#56524D', bottom_type='cargo', socks=('#F6F2EA', '#C8483B'),
         shoes='#C8483B', shoe_type='sneakers', sole='#F7F4EE', bag='#7A5236', bag_side=-1, build=0.98),
    dict(id='hero_girl', name='Mia', skin='#FAD2B6', hair='pigtails', hair_color='#6B4128', hair_acc='#4F74A8', brow='#4E2E1E',
         hat='straw', hat_color='#E2C48A', hat2='#4F74A8',
         top='#F8F4EC', collar='sailor', collar_color='#3E5A8A', tie='#4F74A8', sleeves='puff',
         overalls=True, bottom='#7192C2', bottom_type='overall_shorts', shoes='#8A5A3B', shoe_type='sandals',
         extras=['duck'], mouth='open', lashes=True, build=0.95),
]


def build(spec):
    arm, body = mc.make_character(dict(spec))
    return arm


def hero_boy(spec): return build(spec)


def hero_girl(spec): return build(spec)


def materials(ids):
    m = {}
    for cid in ids:
        for k, role in (('CH_Skin_' + cid, 'skin'), ('CH_Hair_' + cid, 'hair'), ('CH_Cloth_%s_top' % cid, 'cloth'), ('CH_Cloth_%s_bottom' % cid, 'cloth'),
                        ('CH_Shoe_' + cid, 'cloth'), ('CH_Acc_' + cid, 'cloth')):
            m[k] = {'kind': 'toy', 'color': [1, 1, 1], 'role': role, 'soft': True}
    return m


if __name__ == '__main__':
    reset()
    only = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    for spec in HEROES:
        if only and spec['id'] not in only: continue
        clear_scene()
        for a in list(bpy.data.armatures): bpy.data.armatures.remove(a)
        arm = build(spec)
        print('tris', spec['id'], mc.tri_count(arm))
        mc.export_char(arm, CHARS + spec['id'] + '.fbx')
        print('exported', spec['id'])
    # merge the hero materials and names into characters.json
    src = os.path.join(CHARS, 'characters.json')
    if not os.path.exists(src): src = os.path.join(PROJECT_CHARS, 'characters.json')
    data = json.load(open(src))
    data['materials'].update(materials([h['id'] for h in HEROES]))
    data['heroes'] = [{'id': h['id'], 'name': h['name']} for h in HEROES]
    os.makedirs(CHARS, exist_ok=True)
    json.dump(data, open(CHARS + 'characters.json', 'w'), indent=1)
    print('characters.json updated')
