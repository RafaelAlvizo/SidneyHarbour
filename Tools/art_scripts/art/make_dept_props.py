"""Sidney Harbour Department Store: the design team's Meshy deliveries turned into game-ready models (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_dept_props.py -- <src dir> <repo root> [id ...] [--preview <dir>]

<src dir> is the "store assets" folder of the delivery (one sub-folder per model, each holding a Meshy "texture_fbx"
export).  Each model is, as for the coffee shop (make_cafe_props.py):
  · turned so its front faces Unity +Z (Meshy fronts face Blender -Y; SPECS can add a yaw where a model came out turned),
  · scaled to real-world size (Meshy normalises everything to ~1.9 m on its longest side),
  · given a pivot at the bottom centre (everything stands on the floor, a shelf or a counter),
  · decimated to a game budget (the deliveries are 0.3-2 million triangles each),
  · exported with its own material name to Assets/Sidney/DepartmentStore/Models/<id>.fbx.
Textures go alongside (T_<Id>.png colour, T_<Id>_N.png normal); make_dept_textures.py packs T_<Id>_MS.png (metallic,
smoothness) and resizes the maps.  dept_props.json records each model's size and triangle count.
"""
import bpy, sys, os, json, math, glob, shutil
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:]
PREVIEW = None
if '--preview' in ARGS:
    i = ARGS.index('--preview'); PREVIEW = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]
SRC, ROOT = ARGS[0], ARGS[1]
ONLY = ARGS[2:]
OUT = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Models')

# delivery folder -> (game id, target size in metres, measured axis, triangle budget, extra yaw in degrees)
SPECS = {
    # Furniture
    'White Sofa':          ('dept_cream_sofa',    2.05, 'x', 12000, 0),
    'Orange Brown Couch':  ('dept_leather_sofa',  2.15, 'x', 12000, 0),
    'Gray Blue Sofa':      ('dept_loveseat',      1.70, 'x', 12000, 0),
    'Armchair':            ('dept_armchair',      0.86, 'x', 9000, 0),
    'Knitted Ottoman':     ('dept_pouf',          0.62, 'x', 5000, 0),
    'Dining Chair':        ('dept_dining_chair',  0.96, 'z', 5000, 0),
    'Bed':                 ('dept_bed',           1.75, 'x', 14000, 0),
    'Indoor tree pot':     ('dept_tree_pot',      1.75, 'z', 9000, 0),
    'Leafy Plant':         ('dept_leafy_plant',   0.70, 'z', 6000, 0),
    'Trailing Plant':      ('dept_trailing_plant', 0.50, 'z', 6000, 0),
    'Pink Hydrangeas':     ('dept_hydrangea',     0.55, 'z', 7000, 0),
    'General Basket':      ('dept_basket',        0.46, 'x', 4000, 0),
    # Appliances
    'Washing Machine':     ('dept_washer',        0.86, 'z', 7000, 0),
    'Stand Mixer':         ('dept_stand_mixer',   0.38, 'z', 5000, 0),
    'AirFryer':            ('dept_air_fryer',     0.34, 'z', 4000, 0),
    'Coffeemaker':         ('dept_coffee_maker',  0.40, 'z', 4000, 0),
    'Copper Blender':      ('dept_blender',       0.42, 'z', 3500, 0),
    'Electric Kettle':     ('dept_kettle',        0.26, 'z', 3000, 0),
    # Cleaning
    'Mop Head':            ('dept_mop',           1.35, 'z', 3000, 0),
    'Soap Brush':          ('dept_soap_brush',    0.20, 'x', 2000, 0),
    # Gardening
    'Watering Can':        ('dept_watering_can',  0.52, 'x', 4000, 0),
    'Hose Reel':           ('dept_hose_reel',     0.62, 'z', 6000, 0),
    'Garden Gloves':       ('dept_gloves',        0.26, 'x', 2500, 0),
    'Pruners':             ('dept_pruners',       0.22, 'z', 2500, 0),
    # Grocery / Food
    'Banana Bunch':        ('dept_bananas',       0.26, 'x', 2500, 0),
    'Purple Grapes':       ('dept_grapes',        0.24, 'z', 3500, 0),
    'Green Kale':          ('dept_kale',          0.36, 'z', 3500, 0),
    'Spinach Bunch':       ('dept_spinach',       0.30, 'z', 3500, 0),
    'Baguettes':           ('dept_baguettes',     0.62, 'z', 5000, 0),
    'Cookie Platter':      ('dept_cookies',       0.34, 'x', 4000, 0),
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


def preview(o, gid, base):
    import importlib.util
    spec = importlib.util.spec_from_file_location('render_lib', os.path.join(os.path.dirname(__file__), 'render_lib.py'))
    rl = importlib.util.module_from_spec(spec); spec.loader.exec_module(rl)
    if base:
        m = o.material_slots[0].material if o.material_slots else None
        if m:
            m.use_nodes = True
            nt = m.node_tree; bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
            if bsdf:
                for l in list(bsdf.inputs['Base Color'].links): nt.links.remove(l)
                img = nt.nodes.new('ShaderNodeTexImage'); img.image = bpy.data.images.load(base)
                nt.links.new(img.outputs['Color'], bsdf.inputs['Base Color'])
    # the camera looks from the front (+Y, the side that faces Unity +Z) and a little to the right
    rl.render(os.path.join(os.path.abspath(PREVIEW), gid + '.png'), [o], w=420, h=360, elev=0.3, side=0.35, ground=False, samples=8, dist=1.35, yd=1.0)


def build(folder, spec):
    gid, size, axis, budget, yaw = spec
    fbxs = glob.glob(os.path.join(SRC, folder, '**', '*.fbx'), recursive=True)
    if not fbxs:
        print('DEPT missing', folder); return None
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
    print('DEPT', gid, json.dumps(info), flush=True)
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        try:
            preview(o, gid, base[0] if base else None)
        except Exception as e:
            print('DEPT preview failed', gid, e)
    return gid, info


if __name__ == '__main__':
    # several processes can share the work (ids on the command line): each writes its own part, merged into dept_props.json
    path = os.path.join(OUT, 'dept_props.json') if not ONLY else os.path.join(OUT, 'dept_props_part_' + ONLY[0] + '.json')
    report = json.load(open(path)) if os.path.exists(path) else {}
    for folder, spec in SPECS.items():
        if ONLY and spec[0] not in ONLY and folder not in ONLY:
            continue
        try:
            r = build(folder, spec)
        except Exception as e:
            print('DEPT FAILED', folder, e, flush=True); r = None
        if r: report[r[0]] = r[1]
        os.makedirs(OUT, exist_ok=True)
        with open(path, 'w') as f:
            json.dump(report, f, indent=1, sort_keys=True)
    print('DEPT done', len(report))
