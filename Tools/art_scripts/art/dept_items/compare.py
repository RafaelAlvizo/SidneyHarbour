"""Side-by-side QA sheet: the reference image next to the Blender preview of each item.

    python Tools/art_scripts/art/dept_items/compare.py <preview dir> <out dir> id [id ...]
Writes <out dir>/<id>.jpg (reference left, model right).
"""
import os, sys, json
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = json.load(open(os.path.join(HERE, 'spec.json'), encoding='utf-8'))
prev, out, ids = sys.argv[1], sys.argv[2], sys.argv[3:]
os.makedirs(out, exist_ok=True)
by = {i['id']: i for i in SPEC['items']}
for iid in ids:
    r = Image.open(os.path.join(SPEC['refRoot'], by[iid]['ref'])).convert('RGB'); r.thumbnail((512, 512))
    p = Image.open(os.path.join(prev, iid + '.png')).convert('RGB'); p.thumbnail((512, 512))
    s = Image.new('RGB', (1024, 512), (255, 255, 255))
    s.paste(r, ((512 - r.width) // 2, (512 - r.height) // 2)); s.paste(p, (512 + (512 - p.width) // 2, (512 - p.height) // 2))
    s.save(os.path.join(out, iid + '.jpg'), quality=88)
    print('SHEET', os.path.join(out, iid + '.jpg'))
