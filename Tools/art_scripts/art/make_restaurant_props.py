"""Restaurant & Bar props: turn the design team's Meshy deliveries into game-ready models (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_restaurant_props.py -- <src dir> <repo root> [id ...]

<src dir> holds one sub-folder per delivery (the unzipped Meshy "texture_fbx" exports, any depth).  Each model is
  · rotated so its front faces Unity +Z (Meshy fronts face Blender -Y),
  · scaled to real-world size (Meshy normalises everything to ~1.9 m on the longest side),
  · given a pivot: bottom centre (floor props), top centre (ceiling pieces: z = 0 is the ceiling),
  · decimated to a game budget (the deliveries are 150k-960k triangles; 28 dining chairs alone would be 5 million),
  · exported with its own material name to Assets/Sidney/Restaurant/Models/<id>.fbx.
Its textures go alongside: T_<Id>.png (colour), T_<Id>_N.png (normal), T_<Id>_MS.png (metallic in R, smoothness in A,
packed by make_restaurant_textures.py from the delivered metallic and roughness maps).
restaurant_props.json records each model's size, triangle count and the measured seat height (chairs and stools),
so the game seats people on the cushion instead of in it.
"""
import bpy, sys, os, json, math, glob, shutil
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

ARGS = sys.argv[sys.argv.index('--') + 1:]
SRC, ROOT = ARGS[0], ARGS[1]
ONLY = ARGS[2:]
OUT = os.path.join(ROOT, 'Assets/Sidney/Restaurant/Models')

# delivery folder -> (game id, pivot mode, target size in metres, measured axis, triangle budget, extra yaw in degrees)
SPECS = {
    'DiningChair':    ('rest_dining_chair', 'floor',   0.96, 'z', 4200, 0),     # height to the top of the back
    'OrangeStool':    ('rest_bar_stool',    'floor',   0.76, 'z', 3200, 0),     # seat top ~0.76 at a 1.08 m bar
    'BarCounter':     ('rest_bar_counter',  'floor',   1.10, 'z', 14000, 0),    # counter height
    'GoldenDrums':    ('rest_drum_kit',     'floor',   1.45, 'z', 36000, 0),    # to the top of the high cymbal
    'AcousticGuitar': ('rest_guitar',       'floor',   1.08, 'z', 9000, 0),     # guitar on its stand
    'CoatHanger':     ('rest_coat_stand',   'floor',   1.85, 'z', 9000, 0),
    'Chandelier':     ('rest_chandelier',   'ceiling', 1.05, 'x', 16000, 0),    # diameter
    'DancingSign':    ('rest_dance_sign',   'floor',   1.15, 'z', 6000, 0),     # the A-frame chalkboard by the door
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def bounds(o):
    bpy.context.view_layer.update()
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    return mn, mx


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def export(o, path):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True); bpy.context.view_layer.objects.active = o
    # the town kit's settings (cozylib.export): Blender +Y comes out as Unity +Z
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='FACE', add_leaf_bones=False,
                             object_types={'MESH'}, use_mesh_modifiers=True, path_mode='STRIP', embed_textures=False)


def decimate(o, budget):
    """Collapse decimation to the budget (UVs and seams kept), in two passes so the second can correct the ratio."""
    for _ in range(2):
        t = tris(o)
        if t <= budget * 1.03:
            break
        mod = o.modifiers.new('dec', 'DECIMATE')
        mod.decimate_type = 'COLLAPSE'; mod.ratio = max(0.002, budget / t); mod.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier=mod.name)
    # shading: smooth with an auto-smooth angle so hard edges stay crisp after the collapse
    for p in o.data.polygons:
        p.use_smooth = True
    try:
        bpy.ops.object.shade_auto_smooth(angle=math.radians(40))
    except Exception:
        pass


def seat_height(o, half=0.12):
    """Top of the seat: the highest surface a ray from above meets near the middle of the footprint (chairs: in front
    of the back rest)."""
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    bvh = BVHTree.FromObject(o, deps)
    mn, mx = bounds(o)
    cx, cy = (mn.x + mx.x) / 2, (mn.y + mx.y) / 2
    hits = []
    for i in range(-2, 3):
        for j in range(-2, 3):
            p = Vector((cx + i * half / 2, cy + j * half / 2 + (mx.y - mn.y) * 0.12, mx.z + 1))
            loc, nrm, idx, d = bvh.ray_cast(p, Vector((0, 0, -1)))
            if loc is not None and nrm.z > 0.6:
                hits.append(loc.z)
    hits.sort()
    return round(hits[len(hits) // 2], 3) if hits else None


def build(folder, spec):
    gid, mode, size, axis, budget, yaw = spec
    fbxs = glob.glob(os.path.join(SRC, folder, '**', '*.fbx'), recursive=True)
    if not fbxs:
        print('REST missing', folder); return None
    fbx = fbxs[0]
    reset()
    bpy.ops.import_scene.fbx(filepath=fbx)
    objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    for e in [x for x in bpy.context.scene.objects if x != o]: bpy.data.objects.remove(e, do_unlink=True)
    o.parent = None
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    src_tris = tris(o)
    # merge the duplicate vertices Meshy leaves along UV islands' edges only where they share a UV (keeps the seams)
    # then decimate; front to +Y (Unity +Z)
    decimate(o, budget)
    o.data.transform(Matrix.Rotation(math.pi + math.radians(yaw), 4, 'Z'))
    o.data.update()
    mn, mx = bounds(o)
    ext = {'x': mx.x - mn.x, 'y': mx.y - mn.y, 'z': mx.z - mn.z}[axis]
    s = size / ext
    o.data.transform(Matrix.Scale(s, 4))
    o.data.update()
    mn, mx = bounds(o)
    off = Vector((-(mn.x + mx.x) / 2, -(mn.y + mx.y) / 2, -mn.z if mode == 'floor' else -mx.z))
    o.data.transform(Matrix.Translation(off))
    o.data.update()
    o.name = gid; o.data.name = gid
    mat_name = 'M_' + ''.join(p.capitalize() for p in gid.split('_'))
    for slot in o.material_slots:
        if slot.material: slot.material.name = mat_name
    tex = 'T_' + ''.join(p.capitalize() for p in gid.split('_'))
    d = os.path.dirname(fbx)
    def pick(suffix):
        hits = [p for p in glob.glob(os.path.join(d, '*' + suffix + '.png'))]
        return hits[0] if hits else None
    base = [p for p in glob.glob(os.path.join(d, '*.png')) if p.endswith('_texture.png')]
    os.makedirs(OUT, exist_ok=True)
    if base: shutil.copyfile(base[0], os.path.join(OUT, tex + '.png'))
    if pick('_normal'): shutil.copyfile(pick('_normal'), os.path.join(OUT, tex + '_N.png'))
    # metallic + roughness are packed into T_<Id>_MS by make_restaurant_textures.py (they wait in the source folder)
    src = {'metallic': pick('_metallic'), 'roughness': pick('_roughness')}
    mn, mx = bounds(o)
    info = {'material': mat_name, 'texture': tex, 'size': [round(v, 4) for v in (mx - mn)], 'tris': tris(o), 'source_tris': src_tris,
            'mode': mode, 'maps': {k: os.path.basename(v) if v else None for k, v in src.items()}, 'src': os.path.relpath(d, SRC)}
    if gid in ('rest_dining_chair', 'rest_bar_stool'):
        info['seat_top'] = seat_height(o, 0.1 if gid == 'rest_bar_stool' else 0.14)
    export(o, os.path.join(OUT, gid + '.fbx'))
    print('REST', gid, json.dumps(info))
    return gid, info


if __name__ == '__main__':
    path = os.path.join(OUT, 'restaurant_props.json')
    report = json.load(open(path)) if os.path.exists(path) else {}
    for folder, spec in SPECS.items():
        if ONLY and spec[0] not in ONLY and folder not in ONLY:
            continue
        r = build(folder, spec)
        if r: report[r[0]] = r[1]
    os.makedirs(OUT, exist_ok=True)
    with open(path, 'w') as f:
        json.dump(report, f, indent=1, sort_keys=True)
    print('REST done', len(report))
