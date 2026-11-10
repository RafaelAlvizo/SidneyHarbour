"""Inventory of the supplied character-closet exports (bodies, dressed chibis, hairstyles).

Reads the FBX files where the user keeps them (read-only), writes everything to
Reports/Sidney/CharacterCloset on D:.  For every file: objects, armatures and bones,
vertex groups (skinning), shape keys, UVs, materials and images, bounds, and the
connected pieces of each mesh (is the hair / clothing a separate shell?).

    Toolchain/bpy-venv/Scripts/python.exe Tools/inspect_character_closet.py [--render] [name ...]
"""
import os, sys, json, time
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
os.environ['OPENBLAS_NUM_THREADS'] = '1'
os.environ['OMP_NUM_THREADS'] = '2'
(ROOT / 'LocalToolData/Temp').mkdir(parents=True, exist_ok=True)
import bpy, numpy as np
from mathutils import Vector

SOURCE = Path(os.environ.get('SIDNEY_CLOSET_SOURCE', r'D:\WORK\VIDEOGAMES\Assets\Character closet\AVATAR_3D_MESHY_corto\AVATAR 3D MESHY'))
REPORT = ROOT / 'Reports/Sidney/CharacterCloset'
REPORT.mkdir(parents=True, exist_ok=True)
args = [a for a in sys.argv[1:] if not a.startswith('--')]
RENDER = '--render' in sys.argv


def pieces(mesh):
    """Connected shells of a mesh: (vertex count, lo, hi) per shell, largest first."""
    n = len(mesh.vertices)
    if n == 0: return []
    ev = np.empty(len(mesh.edges) * 2, dtype=np.int64); mesh.edges.foreach_get('vertices', ev); ev = ev.reshape(-1, 2)
    co = np.empty(n * 3, dtype=np.float64); mesh.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
    # the exports are triangle soups welded per UV island: weld by position first so a shell is a real surface
    key = np.round(co * 20000).astype(np.int64)
    _, weld = np.unique(key, axis=0, return_inverse=True)
    weld = weld.reshape(-1)
    m = int(weld.max()) + 1
    parent = np.arange(m)
    a = weld[ev[:, 0]]; b = weld[ev[:, 1]]
    for _ in range(200):
        pa = parent[a]; pb = parent[b]
        lo = np.minimum(pa, pb)
        before = parent.copy()
        np.minimum.at(parent, pa, lo); np.minimum.at(parent, pb, lo)
        parent = parent[parent]
        if np.array_equal(parent, before): break
    for _ in range(50):
        nxt = parent[parent]
        if np.array_equal(nxt, parent): break
        parent = nxt
    lab = parent[weld]
    out = []
    for l in np.unique(lab):
        sel = co[lab == l]
        out.append((int(len(sel)), [round(float(v), 4) for v in sel.min(0)], [round(float(v), 4) for v in sel.max(0)]))
    out.sort(key=lambda p: -p[0])
    return out


def inspect(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory = str(ROOT / 'LocalToolData/Temp')
    bpy.ops.import_scene.fbx(filepath=str(path))
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    arms = [o for o in bpy.data.objects if o.type == 'ARMATURE']
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    lo = [min(p[a] for p in pts) for a in range(3)]; hi = [max(p[a] for p in pts) for a in range(3)]
    rec = {'file': str(path.relative_to(SOURCE)), 'bytes': path.stat().st_size,
           'bounds': [[round(v, 4) for v in lo], [round(v, 4) for v in hi]],
           'objects': [{'name': o.name, 'type': o.type, 'parent': o.parent.name if o.parent else None,
                        'scale': [round(v, 4) for v in o.scale], 'rotation': [round(v, 4) for v in o.rotation_euler]} for o in bpy.data.objects],
           'armatures': [{'name': a.name, 'bones': [b.name for b in a.data.bones]} for a in arms],
           'actions': [a.name for a in bpy.data.actions],
           'images': [{'name': i.name, 'size': list(i.size)} for i in bpy.data.images],
           'meshes': []}
    for o in meshes:
        me = o.data
        sh = pieces(me)
        rec['meshes'].append({
            'name': o.name, 'vertices': len(me.vertices), 'faces': len(me.polygons),
            'triangles': int(sum(len(p.vertices) - 2 for p in me.polygons)),
            'uv_layers': [u.name for u in me.uv_layers], 'color_layers': [c.name for c in me.color_attributes],
            'vertex_groups': [g.name for g in o.vertex_groups],
            'modifiers': [m.type for m in o.modifiers],
            'shape_keys': [k.name for k in me.shape_keys.key_blocks] if me.shape_keys else [],
            'materials': [m.name if m else None for m in me.materials],
            'shells': len(sh), 'largest_shells': sh[:12]})
    return rec, meshes, lo, hi


def render(path, meshes, lo, hi):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'; scene.cycles.samples = 8; scene.cycles.use_denoising = False
    scene.render.threads_mode = 'FIXED'; scene.render.threads = 2
    scene.render.resolution_x = 512; scene.render.resolution_y = 640; scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'Standard'
    scene.world = bpy.data.worlds.new('Studio'); scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.5, .5, .5, 1)
    scene.world.node_tree.nodes['Background'].inputs[1].default_value = 1.0
    lo = Vector(lo); hi = Vector(hi); center = (lo + hi) / 2; size = max(hi - lo)
    for tag, direction in (('front', Vector((0, -4, .15))), ('side', Vector((4, 0, .15))), ('back', Vector((0, 4, .15))), ('top', Vector((0, -.01, 4)))):
        bpy.ops.object.camera_add(location=center + direction * size)
        cam = bpy.context.object; cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
        cam.data.type = 'ORTHO'; cam.data.ortho_scale = size * 1.25; scene.camera = cam
        scene.render.filepath = str(REPORT / 'renders' / (path.stem + '_' + tag + '.png'))
        bpy.ops.render.render(write_still=True)


records = []
out = REPORT / 'inventory.json'
if out.exists() and args:
    records = [r for r in json.loads(out.read_text()) if not any(a.lower() in r['file'].lower() for a in args)]
for path in sorted(SOURCE.rglob('*.fbx')):
    if args and not any(a.lower() in str(path).lower() for a in args): continue
    t = time.time()
    rec, meshes, lo, hi = inspect(path)
    records.append(rec)
    out.write_text(json.dumps(records, indent=1))
    print(rec['file'], '| meshes', len(meshes), '| verts', sum(m['vertices'] for m in rec['meshes']), '| tris', sum(m['triangles'] for m in rec['meshes']),
          '| armatures', len(rec['armatures']), '| bones', sum(len(a['bones']) for a in rec['armatures']),
          '| groups', sum(len(m['vertex_groups']) for m in rec['meshes']), '| shells', [m['shells'] for m in rec['meshes']],
          '| size', [round(hi[a] - lo[a], 3) for a in range(3)], '| %.0fs' % (time.time() - t), flush=True)
    if RENDER: render(path, meshes, lo, hi)
