"""Sidney Harbour Department Store: the purchasable items (one model per reference image), Blender 5.2.

    blender -b --factory-startup -P Tools/art_scripts/art/make_dept_items.py -- <repo root> [options]

Options
    --only id,id,...     build just these items (ids from dept_items/spec.json)
    --module sew|bed|gar|kit|liv   build one builder module's items
    --preview <dir>      also render a QA preview of each item to <dir>/<id>.png (Cycles, 512 px)
    --no-export          do not write the FBX / json (previews only)

The master list is dept_items/spec.json (id, name, section, room, category, mount, reference image ...).  The builders
live in dept_items/b_*.py (a few per room of the design folder); the shared helpers in dept_items/common.py; picture
textures are made beforehand by dept_items/textures.py (system Python + Pillow).

Writes Assets/Sidney/DepartmentStore/Items/Models/<id>.fbx and Assets/Sidney/DepartmentStore/Items/Models/dept_items_<builder file>.json
(triangles, materials, the builder's placement data).  The Unity side (SidneyDeptItems.cs) turns them into prefabs,
materials and preview images.
"""
import sys, os, json, math, importlib, traceback
sys.path.insert(0, os.path.dirname(__file__))
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
ROOT = os.path.abspath(ARGS[0])


def opt(name, default=None):
    if name in ARGS:
        i = ARGS.index(name)
        return ARGS[i + 1] if i + 1 < len(ARGS) and not ARGS[i + 1].startswith('--') else True
    return default


ONLY = [s for s in (opt('--only') or '').split(',') if s]
MODULE = opt('--module')
PREVIEW = opt('--preview')
EXPORT = not opt('--no-export', False)
SPEC = json.load(open(os.path.join(os.path.dirname(__file__), 'dept_items', 'spec.json'), encoding='utf-8'))
OUT = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Items/Models')
TEX = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Items/Textures')

from dept_items import common
common.TEX_DIR = TEX
from bldkit import KB
from cozylib import export

import glob
for f in sorted(glob.glob(os.path.join(os.path.dirname(__file__), 'dept_items', 'b_*.py'))):
    importlib.import_module('dept_items.' + os.path.splitext(os.path.basename(f))[0])

TRI_BUDGET = {'floor': 14000, 'rug': 4000, 'wall': 8000, 'ceiling': 9000, 'surface': 7000, 'any': 7000}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def bounds(o):
    mn = Vector((1e9,) * 3); mx = -mn
    for c in o.bound_box:
        v = o.matrix_world @ Vector(c)
        mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    return mn, mx


def check_pivot(it, mn, mx):
    """Problems with the pivot convention (see common.py)."""
    p = []
    m = it['mount']
    if m in ('floor', 'rug', 'any', 'surface'):
        if abs(mn.z) > 0.01:
            p.append('lowest point z=%.3f (should be 0)' % mn.z)
        cx, cy = (mn.x + mx.x) / 2, (mn.y + mx.y) / 2
        if abs(cx) > 0.06 or abs(cy) > 0.06:
            p.append('footprint centre (%.2f, %.2f) is off the origin' % (cx, cy))
    elif m == 'wall':
        if abs(mn.y) > 0.01:
            p.append('back y=%.3f (should touch y=0)' % mn.y)
        if mn.z < -0.01:
            p.append('below the floor z=%.3f' % mn.z)
        if abs((mn.x + mx.x) / 2) > 0.06:
            p.append('not centred on x')
    elif m == 'ceiling':
        if abs(mx.z) > 0.01:
            p.append('top z=%.3f (should be 0 at the ceiling)' % mx.z)
        if abs((mn.x + mx.x) / 2) > 0.06 or abs((mn.y + mx.y) / 2) > 0.06:
            p.append('canopy not centred on the origin')
    return p


def render_preview(it, o, path):
    sc = bpy.context.scene
    mn, mx = bounds(o)
    ctr = (mn + mx) / 2; size = max((mx - mn).length, 0.2)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.device = 'CPU'
    sc.cycles.use_denoising = True
    sc.render.resolution_x = sc.render.resolution_y = 512
    sc.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    bg = world.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.55, 0.52, 0.56, 1); bg.inputs[1].default_value = 0.9
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(40), math.radians(10), math.radians(150)); sun.data.energy = 3.2; sun.data.angle = math.radians(12)
    m = it['mount']
    d = Vector((0.55, 1.0, 0.45)) if m not in ('wall', 'ceiling') else (Vector((0.3, 1.0, 0.12)) if m == 'wall' else Vector((0.45, 1.0, -0.3)))
    if m == 'rug':
        d = Vector((0.3, 1.0, 0.9))
    d.normalize()
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    cam.location = ctr + d * size * 1.75
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_end = size * 40
    # a soft floor (except under wall / ceiling items)
    if m not in ('ceiling',):
        bpy.ops.mesh.primitive_plane_add(size=size * 8, location=(ctr.x, ctr.y, min(0, mn.z) - 0.001))
        g = bpy.context.object
        gm = bpy.data.materials.new('floor'); gm.use_nodes = True
        gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.5, 0.47, 0.5, 1)
        g.data.materials.append(gm)
    if m == 'wall':
        bpy.ops.mesh.primitive_plane_add(size=size * 8, location=(ctr.x, -0.002, ctr.z), rotation=(math.radians(90), 0, 0))
        w = bpy.context.object
        wm = bpy.data.materials.new('wall'); wm.use_nodes = True
        wm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.6, 0.56, 0.6, 1)
        w.data.materials.append(wm)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    items = SPEC['items']
    if ONLY:
        items = [i for i in items if i['id'] in ONLY]
    if MODULE:
        items = [i for i in items if i['module'] == MODULE]
    report = {}
    by_module = {}
    for it in items:
        iid = it['id']
        fn = common.REGISTRY.get(iid)
        if fn is None:
            print('SKIP (no builder yet)', iid)
            continue
        reset()
        kb = KB()
        try:
            meta = fn(kb) or {}
        except Exception:
            traceback.print_exc()
            print('FAIL', iid)
            report[iid] = {'error': traceback.format_exc().splitlines()[-1]}
            continue
        tris = kb.tri_count()
        o = kb.obj(iid)
        mn, mx = bounds(o)
        probs = check_pivot(it, mn, mx)
        budget = TRI_BUDGET.get(it['mount'], 10000)
        if tris > budget:
            probs.append('%d triangles (budget %d)' % (tris, budget))
        mats = [m.name for m in o.data.materials]
        rec = dict(tris=tris, materials=mats, size=[round(mx.x - mn.x, 3), round(mx.y - mn.y, 3), round(mx.z - mn.z, 3)],
                   min=[round(v, 3) for v in mn], max=[round(v, 3) for v in mx])
        rec.update(meta)
        report[iid] = rec
        print('ITEM %-34s %6d tris  size %.2f x %.2f x %.2f  %s' % (iid, tris, *rec['size'], ('PROBLEMS: ' + '; '.join(probs)) if probs else 'ok'))
        if probs:
            rec['problems'] = probs
        if EXPORT:
            export([o], os.path.join(OUT, iid + '.fbx'))
            by_module.setdefault(fn.__module__.split('.')[-1][2:], {})[iid] = {k: v for k, v in rec.items() if k != 'problems'}
        if PREVIEW:
            os.makedirs(PREVIEW, exist_ok=True)
            render_preview(it, o, os.path.join(os.path.abspath(PREVIEW), iid + '.png'))
    if EXPORT:
        os.makedirs(OUT, exist_ok=True)
        for mod, recs in by_module.items():
            p = os.path.join(OUT, 'dept_items_%s.json' % mod)
            data = json.load(open(p, encoding='utf-8')) if os.path.exists(p) else {}
            data.update(recs)
            data = {k: data[k] for k in sorted(data)}
            json.dump(data, open(p, 'w', encoding='utf-8'), indent=1)
    print('DONE %d items' % len(report))


main()
