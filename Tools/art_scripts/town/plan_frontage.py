"""Plans the hard frontage that meets the street surface: the front paths and driveways of the old town ground that
run up to the back of the pavement.

When the roads were narrowed (Nov 2026) every pavement moved in towards the street with its kerb, and the strip it
left behind becomes a grass verge (SidneySurface.Narrow).  Where a front path or a driveway meets that strip, the
verge is paved instead so the path still reaches the pavement.  This raster says where those are.

Input : Reports/Sidney/ground/cls25.npy, hgt25.npy, mats.json (scan_ground.py: material and height of the top-most
        ground face every 0.25 m) + Assets/Sidney/Town/Generated/surface_plan.bytes (plan_surface.py)
Output: Assets/Sidney/Town/Generated/frontage_plan.bytes, gzip of the same layout as surface_plan.bytes
        ('FRNT', x0, z0, res, nx, nz, then one byte per cell: 1 hard walkable ground, 0 anything else)
Run with any python that has numpy:  python plan_frontage.py -- <project root>
"""
import sys, os, json, struct, gzip
import numpy as np

ROOT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else '.'
G = os.path.join(ROOT, 'Reports', 'Sidney', 'ground')
cls = np.load(os.path.join(G, 'cls25.npy')); hgt = np.load(os.path.join(G, 'hgt25.npy'))
mats = [m.split('.')[0] for m in json.load(open(os.path.join(G, 'mats.json')))]
b = open(os.path.join(ROOT, 'Assets', 'Sidney', 'Town', 'Generated', 'surface_plan.bytes'), 'rb').read()
x0, z0, res, nx, nz = struct.unpack('<fffii', b[4:24])
plan = np.frombuffer(b[24:], np.uint8).reshape(nz, nx)
assert cls.shape == plan.shape, (cls.shape, plan.shape)

# walkable paving: front paths (raised pavers / concrete at 0.32 m), driveways and yards; never a wall (a low garden
# wall is 0.8 m high) and never the grass, beds or planting of a garden
HARD = ('M_Pavers', 'M_Concrete', 'M_ConcreteSmooth', 'M_Cobble', 'M_Stone', 'M_Gravel', 'M_Asphalt')
ks = [k for k, m in enumerate(mats) if m in HARD]
hard = np.isin(cls, ks) & (hgt >= 0.08) & (hgt <= 0.45) & (plan == 0)

out = os.path.join(ROOT, 'Assets', 'Sidney', 'Town', 'Generated', 'frontage_plan.bytes')
raw = b'FRNT' + struct.pack('<fffii', x0, z0, res, nx, nz) + hard.astype(np.uint8).tobytes()
with open(out, 'wb') as f: f.write(gzip.compress(raw, 9, mtime=0))
print('frontage', int(hard.sum()), 'hard cells ->', out, os.path.getsize(out), 'bytes')
