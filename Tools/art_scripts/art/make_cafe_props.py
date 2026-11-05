"""Coffee shop props: the design team's Meshy deliveries turned into game-ready models (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_cafe_props.py -- <src dir> <repo root> [id ...] [--preview <dir>]

<src dir> (ArtSource/CoffeeShop) holds one sub-folder per delivery (the Meshy "texture_fbx" exports).  Each model is
  · turned so its front faces Unity +Z (Meshy fronts face Blender -Y),
  · scaled to real-world size (Meshy normalises everything to ~1.9 m on its longest side),
  · given a pivot at the bottom centre (they all stand on a counter, a table or the floor),
  · decimated to a game budget (the deliveries are 0.5-3.5 million triangles: a latte would be bigger than a house),
  · exported with its own material name to Assets/Sidney/CoffeeShop/Models/<id>.fbx.
Textures go alongside: T_<Id>.png (colour), T_<Id>_N.png (normal); T_<Id>_MS.png (metallic in R, smoothness in A) is packed
by make_cafe_textures.py from the delivered metallic and roughness maps.
cafe_props.json records each model's size and triangle count.  --preview renders each converted model (Cycles) for a look.
"""
import bpy, sys, os, json, math, glob, shutil
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:]
PREVIEW = None
if '--preview' in ARGS:
    i = ARGS.index('--preview'); PREVIEW = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]
SRC, ROOT = ARGS[0], ARGS[1]
ONLY = ARGS[2:]
OUT = os.path.join(ROOT, 'Assets/Sidney/CoffeeShop/Models')

# delivery folder -> (game id, target size in metres, measured axis, triangle budget, extra yaw in degrees)
SPECS = {
    'EspressoStation':  ('cafe_espresso',  0.98, 'x', 16000, 0),    # the coffee machine with its grinder: across the counter
    'LatteCup':         ('cafe_latte',     0.155, 'x', 2400, 0),    # cup and saucer, handle included
    'BlueberryMuffin':  ('cafe_muffin',    0.085, 'x', 1800, 0),
    'CookiePedestal':   ('cafe_cookies',   0.27, 'x', 6000, 0),     # the cloche of cookies on its gold stand
    'StrawberryCake':   ('cafe_cake',      0.28, 'x', 6000, 0),     # the strawberry cream cake on its stand
    'HydrangeaBouquet': ('cafe_hydrangea', 0.30, 'z', 8000, 0),     # the table vase (scaled up for the planters outside)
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
    """Collapse decimation to the budget (UVs kept), in passes so the last can correct the ratio."""
    for _ in range(3):
        t = tris(o)
        if t <= budget * 1.03:
            break
        mod = o.modifiers.new('dec', 'DECIMATE')
        mod.decimate_type = 'COLLAPSE'; mod.ratio = max(0.001, budget / t); mod.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in o.data.polygons:
        p.use_smooth = True
    try:
        bpy.ops.object.shade_auto_smooth(angle=math.radians(40))
    except Exception:
        pass


def preview(o, gid):
    import importlib.util
    spec = importlib.util.spec_from_file_location('render_lib', os.path.join(os.path.dirname(__file__), 'render_lib.py'))
    rl = importlib.util.module_from_spec(spec); spec.loader.exec_module(rl)
    rl.render(os.path.join(os.path.abspath(PREVIEW), gid + '.png'), [o], w=640, h=480, elev=0.35, side=0.45, ground=False, samples=12, dist=1.3)


def build(folder, spec):
    gid, size, axis, budget, yaw = spec
    fbxs = glob.glob(os.path.join(SRC, folder, '**', '*.fbx'), recursive=True)
    if not fbxs:
        print('CAFE missing', folder); return None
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
    decimate(o, budget)
    o.data.transform(Matrix.Rotation(math.pi + math.radians(yaw), 4, 'Z'))
    o.data.update()
    mn, mx = bounds(o)
    ext = {'x': mx.x - mn.x, 'y': mx.y - mn.y, 'z': mx.z - mn.z}[axis]
    s = size / ext
    o.data.transform(Matrix.Scale(s, 4))
    o.data.update()
    mn, mx = bounds(o)
    o.data.transform(Matrix.Translation(Vector((-(mn.x + mx.x) / 2, -(mn.y + mx.y) / 2, -mn.z))))
    o.data.update()
    o.name = gid; o.data.name = gid
    P = ''.join(p.capitalize() for p in gid.split('_'))
    mat_name = 'M_' + P
    for slot in o.material_slots:
        if slot.material: slot.material.name = mat_name
    tex = 'T_' + P
    d = os.path.dirname(fbx)
    def pick(suffix):
        hits = glob.glob(os.path.join(d, '*' + suffix + '.png'))
        return hits[0] if hits else None
    base = [p for p in glob.glob(os.path.join(d, '*.png')) if p.endswith('_texture.png')]
    os.makedirs(OUT, exist_ok=True)
    if base: shutil.copyfile(base[0], os.path.join(OUT, tex + '.png'))
    if pick('_normal'): shutil.copyfile(pick('_normal'), os.path.join(OUT, tex + '_N.png'))
    src = {'metallic': pick('_metallic'), 'roughness': pick('_roughness')}
    mn, mx = bounds(o)
    info = {'material': mat_name, 'texture': tex, 'size': [round(v, 4) for v in (mx - mn)], 'tris': tris(o), 'source_tris': src_tris,
            'maps': {k: os.path.basename(v) if v else None for k, v in src.items()}, 'src': os.path.relpath(d, SRC)}
    export(o, os.path.join(OUT, gid + '.fbx'))
    print('CAFE', gid, json.dumps(info))
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        if base:
            m = o.material_slots[0].material if o.material_slots else None
            if m:
                m.use_nodes = True
                nt = m.node_tree; bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
                if bsdf and not bsdf.inputs['Base Color'].is_linked:
                    img = nt.nodes.new('ShaderNodeTexImage'); img.image = bpy.data.images.load(base[0])
                    nt.links.new(img.outputs['Color'], bsdf.inputs['Base Color'])
        preview(o, gid)
    return gid, info


if __name__ == '__main__':
    path = os.path.join(OUT, 'cafe_props.json')
    report = json.load(open(path)) if os.path.exists(path) else {}
    for folder, spec in SPECS.items():
        if ONLY and spec[0] not in ONLY and folder not in ONLY:
            continue
        r = build(folder, spec)
        if r: report[r[0]] = r[1]
    os.makedirs(OUT, exist_ok=True)
    with open(path, 'w') as f:
        json.dump(report, f, indent=1, sort_keys=True)
    print('CAFE done', len(report))
