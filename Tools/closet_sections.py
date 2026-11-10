"""Diagnostic: cross-sections of the supplied wigs and bodies (is a wig a hollow cap or a solid?).

Draws, per FBX, the sagittal section (x = centre, shown as y/z) and the horizontal section at
65 % of the height (x/y) into Reports/Sidney/CharacterCloset/sections/<name>.png.
"""
import os, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
import bpy, numpy as np

SOURCE = Path(r'D:\WORK\VIDEOGAMES\Assets\Character closet\AVATAR_3D_MESHY_corto\AVATAR 3D MESHY')
OUT = ROOT / 'Reports/Sidney/CharacterCloset/sections'
OUT.mkdir(parents=True, exist_ok=True)
names = [a for a in sys.argv[1:]]
S = 400


def section(co, tris, axis, value):
    """Segments where triangles cross the plane co[axis] == value, as an (n, 2, 3) array."""
    d = co[tris][:, :, axis] - value
    segs = []
    for a, b, c in ((0, 1, 2), (1, 2, 0), (2, 0, 1)):
        m = (d[:, a] * d[:, b] < 0) & (d[:, a] * d[:, c] < 0)          # vertex a alone on its side
        ta = d[m, a] / (d[m, a] - d[m, b]); tb = d[m, a] / (d[m, a] - d[m, c])
        p = co[tris[m, a]] + (co[tris[m, b]] - co[tris[m, a]]) * ta[:, None]
        q = co[tris[m, a]] + (co[tris[m, c]] - co[tris[m, a]]) * tb[:, None]
        segs.append(np.stack([p, q], 1))
    return np.concatenate(segs) if segs else np.zeros((0, 2, 3))


def draw(img, segs, u, v, lo, scale, ox, colour):
    for t in np.linspace(0, 1, 12):
        p = segs[:, 0] * (1 - t) + segs[:, 1] * t
        x = np.clip(((p[:, u] - lo[u]) * scale).astype(int) + ox, 0, img.shape[1] - 1)
        y = np.clip(((p[:, v] - lo[v]) * scale).astype(int) + 10, 0, img.shape[0] - 1)
        img[y, x, :3] = colour


for path in sorted(SOURCE.rglob('*.fbx')):
    if names and not any(n.lower() in str(path).lower() for n in names): continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    o = next(x for x in bpy.data.objects if x.type == 'MESH')
    me = o.data
    co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
    co = (np.array(o.matrix_world) @ np.c_[co, np.ones(len(co))].T).T[:, :3]
    tris = np.empty(len(me.loops), dtype=np.int64); me.loops.foreach_get('vertex_index', tris); tris = tris.reshape(-1, 3)
    lo = co.min(0); hi = co.max(0); size = (hi - lo).max(); scale = (S - 20) / size
    img = np.ones((S, S * 2, 4), dtype=np.float32)
    cx = (lo[0] + hi[0]) / 2
    draw(img, section(co, tris, 0, cx), 1, 2, lo, scale, 10, (0, 0, 0))                                 # sagittal: y right, z up
    draw(img, section(co, tris, 0, cx + .25 * (hi[0] - lo[0])), 1, 2, lo, scale, 10, (.85, .2, .2))     # a quarter out, red
    for f, c in ((.65, (0, 0, 0)), (.4, (.2, .3, .9)), (.85, (.1, .6, .2))):
        draw(img, section(co, tris, 2, lo[2] + f * (hi[2] - lo[2])), 0, 1, lo, scale, S + 10, c)      # horizontal: x right, y up
    im = bpy.data.images.new('s', S * 2, S, alpha=True)
    im.pixels.foreach_set(img.ravel()); im.filepath_raw = str(OUT / (path.parent.parent.name.replace(' ', '') + '_' + path.stem + '.png')); im.file_format = 'PNG'; im.save()
    print('SECTION', path.stem, 'lo', np.round(lo, 3), 'hi', np.round(hi, 3), flush=True)
