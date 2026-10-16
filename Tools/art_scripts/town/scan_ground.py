import bpy, sys, glob, os, json
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
town, out = sys.argv[sys.argv.index('--')+1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
for f in sorted(glob.glob(os.path.join(town, 'Sidney_*.fbx'))):
    if 'Land' in f or 'Backdrop' in f or 'Water' in f: continue
    bpy.ops.import_scene.fbx(filepath=f)
objs = [o for o in bpy.data.objects if o.type == 'MESH' and o.name.startswith('Ground')]
print('ground objs', len(objs))
dg = bpy.context.evaluated_depsgraph_get()
trees = []
mats = []
for o in objs:
    me = o.data
    mw = o.matrix_world
    verts = [mw @ v.co for v in me.vertices]
    polys = [tuple(p.vertices) for p in me.polygons]
    pm = [p.material_index for p in me.polygons]
    names = [m.name if m else '' for m in me.materials]
    bb = (min(v.x for v in verts), min(v.y for v in verts), max(v.x for v in verts), max(v.y for v in verts))
    trees.append((BVHTree.FromPolygons(verts, polys), pm, names, bb))
    for n in names:
        if n not in mats: mats.append(n)
print(mats)
# world (Unity) x = blender x, unity z = -blender y? determine by probe: Unity world z = -(blender y) after axis conversion; up = blender z
X0, Z0, X1, Z1, R = -420.0, -300.0, 220.0, 260.0, 0.25
nx, nz = int((X1 - X0) / R), int((Z1 - Z0) / R)
cls = np.zeros((nz, nx), dtype=np.int16) - 1
hgt = np.zeros((nz, nx), dtype=np.float32) - 99
for j in range(nz):
    z = Z0 + (j + 0.5) * R
    for i in range(nx):
        x = X0 + (i + 0.5) * R
        best = None
        for t, pm, names, bb in trees:
            if x < bb[0] or x > bb[2] or z < bb[1] or z > bb[3]: continue
            hit = t.ray_cast(Vector((x, z, 50.0)), Vector((0, 0, -1)), 100.0)
            if hit[0] is not None and (best is None or hit[0].z > best[0]):
                best = (hit[0].z, mats.index(names[pm[hit[2]]]))
        if best: hgt[j, i], cls[j, i] = best[0], best[1]
np.save(os.path.join(out, 'cls25.npy'), cls); np.save(os.path.join(out, 'hgt25.npy'), hgt)
json.dump(mats, open(os.path.join(out, 'mats.json'), 'w'))
print('done', nx, nz)
