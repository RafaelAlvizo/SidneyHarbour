"""Picture textures for the department store items (system Python 3 + Pillow, not Blender).

    python Tools/art_scripts/art/dept_items/textures.py <repo root> [name ...]

Each builder file b_<x>.py may have a texture module tex_<x>.py that registers functions with @tex('T_DeptItem_<what>'),
returning a PIL image.  Most are crops of the approved reference image (the embroidery in a hoop, a quilt's print, a
window's view, a painted panel), squared up and cleaned; some are drawn.  Output:
Assets/Sidney/DepartmentStore/Items/Textures/<name>.png (power-of-two sizes, at most 1024 px).
"""
import os, sys, json, importlib
from PIL import Image, ImageDraw, ImageFilter, ImageOps, ImageEnhance

HERE = os.path.dirname(os.path.abspath(__file__))
SPEC = json.load(open(os.path.join(HERE, 'spec.json'), encoding='utf-8'))
REF_ROOT = SPEC['refRoot']
REG = {}


def tex(name):
    def deco(fn):
        assert name not in REG, 'duplicate texture ' + name
        REG[name] = fn
        return fn
    return deco


def ref(rel):
    """The reference image (a path relative to the design folder, or an item id)."""
    for it in SPEC['items']:
        if it['id'] == rel:
            rel = it['ref']
            break
    return Image.open(os.path.join(REF_ROOT, rel)).convert('RGB')


def crop(rel, box, size=(512, 512)):
    """Crop a reference image by fractions (left, top, right, bottom of 0..1) and resize to size."""
    im = ref(rel)
    w, h = im.size
    c = im.crop((int(box[0] * w), int(box[1] * h), int(box[2] * w), int(box[3] * h)))
    return c.resize(size, Image.LANCZOS)


def circle_mask(im, bg=(255, 255, 255)):
    """Fill everything outside the inscribed circle with bg (for round hoops / mirrors)."""
    m = Image.new('L', im.size, 0)
    ImageDraw.Draw(m).ellipse((0, 0, im.size[0] - 1, im.size[1] - 1), fill=255)
    out = Image.new('RGB', im.size, bg)
    out.paste(im, (0, 0), m)
    return out


def main():
    root = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else '.')
    only = sys.argv[2:]
    sys.path.insert(0, os.path.dirname(HERE))
    import glob
    for f in sorted(glob.glob(os.path.join(HERE, 'tex_*.py'))):
        importlib.import_module('dept_items.' + os.path.splitext(os.path.basename(f))[0])
    reg = importlib.import_module('dept_items.textures').REG       # the modules register into the imported copy, not __main__
    out = os.path.join(root, 'Assets/Sidney/DepartmentStore/Items/Textures')
    os.makedirs(out, exist_ok=True)
    for name, fn in sorted(reg.items()):
        if only and name not in only:
            continue
        im = fn()
        assert im.size[0] <= 1024 and im.size[1] <= 1024, name + ' is larger than 1024 px'
        im.save(os.path.join(out, name + '.png'), optimize=True)
        print('TEX', name, im.size)


if __name__ == '__main__':
    main()
