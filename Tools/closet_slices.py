"""Diagnostic: horizontal outlines of a body at arm heights (are the arms joined to the torso?).
closet_slices.py <name fragment> ...  ->  Reports/Sidney/CharacterCloset/sections/slices_<name>.png (x right, y up; six heights)."""
import os, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
import bpy, numpy as np
sys.path.insert(0, str(Path(__file__).resolve().parent))
from closet_sections import section

SOURCE = Path(r'D:\WORK\VIDEOGAMES\Assets\Character closet\AVATAR_3D_MESHY_corto\AVATAR 3D MESHY')
OUT = ROOT / 'Reports/Sidney/CharacterCloset/sections'
S = 330
for path in sorted(SOURCE.rglob('*.fbx')):
    if not any(n.lower() in str(path).lower() for n in sys.argv[1:]): continue
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=str(path))
    o = next(x for x in bpy.data.objects if x.type == 'MESH'); me = o.data
    co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
    co = (np.array(o.matrix_world) @ np.c_[co, np.ones(len(co))].T).T[:, :3]
    tris = np.empty(len(me.loops), dtype=np.int64); me.loops.foreach_get('vertex_index', tris); tris = tris.reshape(-1, 3)
    lo = co.min(0); hi = co.max(0); H = hi[2] - lo[2]
    fr = (.24, .28, .32, .36, .40, .44)
    img = np.ones((S, S * len(fr), 4), dtype=np.float32)
    for k, f in enumerate(fr):
        seg = section(co, tris, 2, lo[2] + f * H)
        for t in np.linspace(0, 1, 10):
            p = seg[:, 0] * (1 - t) + seg[:, 1] * t
            x = np.clip(((p[:, 0] - lo[0]) / (hi[0] - lo[0]) * (S - 20)).astype(int) + 10 + k * S, 0, img.shape[1] - 1)
            y = np.clip(((p[:, 1] - lo[1]) / (hi[0] - lo[0]) * (S - 20)).astype(int) + 40, 0, S - 1)
            img[y, x, :3] = 0
    im = bpy.data.images.new('s', S * len(fr), S, alpha=True)
    im.pixels.foreach_set(img.ravel()); im.filepath_raw = str(OUT / ('slices_' + path.stem + '.png')); im.file_format = 'PNG'; im.save()
    print('SLICES', path.stem)
