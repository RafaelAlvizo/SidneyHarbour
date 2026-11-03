"""Harbor Arcade props: turn the Meshy deliveries into game-ready models (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_arcade_props.py -- <src dir> <repo root>

<src dir> holds one sub-folder per delivery (the unzipped Meshy "texture_remesh_tri_fbx" exports; any depth),
named after the Meshy asset.  Each model is
  · rotated so its front faces Unity +Z (Meshy fronts face Blender -Y),
  · scaled to real-world size (Meshy normalises everything to ~1.9 m on the longest side),
  · given a bottom-centre pivot (floor props) or a bottom-centre-back pivot (wall pieces: z = 0 is the wall),
  · exported with its own material name and loose textures to Assets/Sidney/Arcade/Models/.
The cabinet's screen plane is measured by ray casts against its texture and written to arcade_props.json,
so the game can lay animated attract screens exactly over the painted ones.
"""
import bpy, bmesh, sys, os, json, math, glob, shutil
import mathutils
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index('--') + 1:]
SRC, ROOT = ARGS[0], ARGS[1]
OUT = os.path.join(ROOT, 'Assets/Sidney/Arcade/Models')

# delivery name -> (game id, mode, target size in metres, measured axis)
#   floor: pivot bottom centre;  wall: pivot bottom centre back (the piece hangs on a wall)
SPECS = {
    'Retro_Alien_Arcade':      ('arcade_cabinet',      'floor', 1.82, 'z'),   # height
    'Crimson_Bar_Stool':       ('arcade_stool',        'floor', 0.66, 'z'),   # height (seat top ~0.64)
    'Neon_Pixel_Invader':      ('arcade_neon_invader', 'wall',  1.30, 'x'),   # width
    'Harbor_Arcade':           ('arcade_sign_stacked', 'wall',  2.30, 'x'),   # the stacked "Harbor / Arcade / Game Room" sign
    'Harbor_Arcade_Game_Room': ('arcade_sign_banner',  'wall',  4.70, 'x'),   # the long banner (fills the 5 m fascia)
}


def find(name, pattern):
    hits = [p for p in glob.glob(os.path.join(SRC, name, '**', pattern), recursive=True)]
    return hits[0] if hits else None


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def bounds(objs):
    bpy.context.view_layer.update()
    for o in objs: o.data.update()
    mn = Vector((1e9, 1e9, 1e9)); mx = -mn
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            mn = Vector(map(min, mn, w)); mx = Vector(map(max, mx, w))
    return mn, mx


def export(o, path):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True); bpy.context.view_layer.objects.active = o
    # the town kit's settings (cozylib.export): Blender +Y comes out as Unity +Z
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='FACE', add_leaf_bones=False,
                             object_types={'MESH'}, use_mesh_modifiers=True, path_mode='STRIP', embed_textures=False)


def measure_screen(o, image):
    """Cast rays from in front of the cabinet; keep hits whose texel is the screen's dark navy; fit their plane."""
    px = list(image.pixels); W, H = image.size
    me = o.data; uv = me.uv_layers.active.data
    deps = bpy.context.evaluated_depsgraph_get()
    mn, mx = bounds([o])
    hits = []
    steps = 90
    for i in range(steps):
        for j in range(steps):
            x = mn.x + (mx.x - mn.x) * (i + 0.5) / steps
            z = mn.z + (mx.z - mn.z) * (j + 0.5) / steps
            origin = Vector((x, mx.y + 1.0, z))
            ok, loc, nrm, face, ob, _ = bpy.context.scene.ray_cast(deps, origin, Vector((0, -1, 0)))
            if not ok:
                continue
            poly = me.polygons[face]
            co = [o.matrix_world @ me.vertices[v].co for v in poly.vertices]
            w = mathutils.interpolate.poly_3d_calc(co, loc)
            u = sum(uv[li].uv.x * wk for li, wk in zip(poly.loop_indices, w))
            v = sum(uv[li].uv.y * wk for li, wk in zip(poly.loop_indices, w))
            tx = min(W - 1, max(0, int(u % 1.0 * W))); ty = min(H - 1, max(0, int(v % 1.0 * H)))
            k = (ty * W + tx) * 4
            r, g, b = px[k], px[k + 1], px[k + 2]
            navy = b > 0.12 and b < 0.45 and r < 0.22 and g < 0.24 and b > r + 0.04
            hits.append((loc.copy(), nrm.copy(), navy))
    screen = [h for h in hits if h[2]]
    # the screen is the big navy patch above the control panel: drop the coin door / marquee strays by height band
    zs = sorted(h[0].z for h in screen)
    if not zs:
        return None
    zmed = zs[len(zs) // 2]
    screen = [h for h in screen if abs(h[0].z - zmed) < 0.35]
    pts = [h[0] for h in screen]
    c = sum(pts, Vector()) / len(pts)
    n = sum((h[1] for h in screen), Vector()).normalized()
    # extents in the plane: x across, "up" along the plane
    up = Vector((0, 0, 1)); up = (up - n * up.dot(n)).normalized(); right = up.cross(n).normalized()
    xs = sorted((p - c).dot(right) for p in pts); ys = sorted((p - c).dot(up) for p in pts)
    lo = lambda a: a[int(len(a) * 0.03)]; hi = lambda a: a[int(len(a) * 0.97) - 1]
    cx, cy = (lo(xs) + hi(xs)) / 2, (lo(ys) + hi(ys)) / 2
    c = c + right * cx + up * cy
    return dict(center=[round(c.x, 4), round(c.y, 4), round(c.z, 4)], normal=[round(n.x, 4), round(n.y, 4), round(n.z, 4)],
                width=round(hi(xs) - lo(xs), 4), height=round(hi(ys) - lo(ys), 4), samples=len(pts))


def build(name, spec):
    gid, mode, size, axis = spec
    fbx = find(name, '*.fbx')
    if not fbx:
        print('ARCADE missing', name); return None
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
    # front to +Y (Unity +Z)
    o.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
    o.data.update()
    mn, mx = bounds([o])
    ext = {'x': mx.x - mn.x, 'y': mx.y - mn.y, 'z': mx.z - mn.z}[axis]
    s = size / ext
    o.data.transform(Matrix.Scale(s, 4))
    o.data.update()
    mn, mx = bounds([o])
    # pivot: bottom centre (floor) or bottom centre of the back face (wall)
    off = Vector((-(mn.x + mx.x) / 2, -(mn.y + mx.y) / 2 if mode == 'floor' else -mn.y, -mn.z))
    o.data.transform(Matrix.Translation(off))
    o.data.update()
    o.name = gid; o.data.name = gid
    mat_name = 'M_' + ''.join(p.capitalize() for p in gid.split('_'))
    for slot in o.material_slots:
        if slot.material: slot.material.name = mat_name
    # textures alongside, named for the importer rules (_N = normal map)
    tex = 'T_' + ''.join(p.capitalize() for p in gid.split('_'))
    base = [p for p in glob.glob(os.path.join(os.path.dirname(fbx), '*.png')) if p.endswith('_tri.png')]
    normal = [p for p in glob.glob(os.path.join(os.path.dirname(fbx), '*_normal.png'))]
    os.makedirs(OUT, exist_ok=True)
    if base: shutil.copyfile(base[0], os.path.join(OUT, tex + '.png'))
    if normal: shutil.copyfile(normal[0], os.path.join(OUT, tex + '_N.png'))
    info = {'material': mat_name, 'texture': tex, 'size': [round(v, 4) for v in (bounds([o])[1] - bounds([o])[0])],
            'tris': sum(len(p.vertices) - 2 for p in o.data.polygons), 'mode': mode}
    if gid == 'arcade_cabinet' and base:
        img = bpy.data.images.load(base[0])
        info['screen'] = measure_screen(o, img)
    export(o, os.path.join(OUT, gid + '.fbx'))
    print('ARCADE', gid, json.dumps(info))
    return gid, info


if __name__ == '__main__':
    report = {}
    for name, spec in SPECS.items():
        r = build(name, spec)
        if r: report[r[0]] = r[1]
    with open(os.path.join(OUT, 'arcade_props.json'), 'w') as f:
        json.dump(report, f, indent=1)
    print('ARCADE done', len(report))
