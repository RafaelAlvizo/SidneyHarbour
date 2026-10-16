"""Plans the v0.7 street surface layer from a raster scan of the old town ground meshes.

Input : Reports/Sidney/ground/cls25.npy, hgt25.npy, mats.json  (made by scan_ground.py: material and
        height of the top-most ground face every 0.25 m)  + Assets/Sidney/Resources/sidney_layout.json
Output: Assets/Sidney/Town/Generated/surface_plan.bytes  (read by SidneySurface.cs) + a preview PNG.

Classes:  0 untouched · 1 road · 2 kerb · 3 pavement (sidewalks, plazas, the old raised parking lots)
          4 roundabout zone (meshed analytically by SidneySurface.cs)
Run with the bpy venv python (numpy + bpy for the PNG):  python plan_surface.py -- <project root>
"""
import sys, os, json, struct, math
import numpy as np

ROOT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else '.'
G = os.path.join(ROOT, 'Reports', 'Sidney', 'ground')
cls = np.load(os.path.join(G, 'cls25.npy')); hgt = np.load(os.path.join(G, 'hgt25.npy'))
mats = [m.split('.')[0] for m in json.load(open(os.path.join(G, 'mats.json')))]
L = json.load(open(os.path.join(ROOT, 'Assets', 'Sidney', 'Resources', 'sidney_layout.json')))
X0, Z0, R = -420.0, -300.0, 0.25
NZ, NX = cls.shape
xs = X0 + (np.arange(NX) + 0.5) * R
zs = Z0 + (np.arange(NZ) + 0.5) * R
X, Z = np.meshgrid(xs, zs)


def is_mat(*names):
    ks = [k for k, m in enumerate(mats) if m in names]
    return np.isin(cls, ks)


def shift(a, dj, di, fill=False):
    out = np.full_like(a, fill)
    sj0, sj1 = max(0, -dj), NZ - max(0, dj); si0, si1 = max(0, -di), NX - max(0, di)
    out[sj0 + dj:sj1 + dj, si0 + di:si1 + di] = a[sj0:sj1, si0:si1]
    return out


def dilate(a, r):
    out = a.copy()
    for dj in range(-r, r + 1):
        for di in range(-r, r + 1):
            if dj * dj + di * di <= r * r: out |= shift(a, dj, di)
    return out


def erode(a, r):
    return ~dilate(~a, r)


town = (X > -392) & (X < -14) & (Z > -250) & (Z < 250)
low = (hgt > -0.06) & (hgt < 0.08)
road = (is_mat('M_Asphalt', 'M_RoadPaint') & low) | (is_mat('M_Asphalt', 'M_RoadPaint') & (hgt < 0.08) & (hgt > -0.5))
# holes in the old road mesh show the grass plane 3 cm below (it flickers): close them up
closed = erode(dilate(road, 3), 3)
road = road | (closed & low & town)
raised = (hgt >= 0.1) & (hgt < 0.5)
pave = is_mat('M_Concrete', 'M_Asphalt', 'M_ConcreteSmooth', 'M_Pavers', 'M_Cobble') & (hgt >= 0.1) & (hgt <= 0.22) & town

# shop interiors keep their own floors
def rect_mask(cx, cz, w, d, yaw, pad):
    a = math.radians(yaw)
    dx, dz = X - cx, Z - cz
    lx = dx * math.cos(a) - dz * math.sin(a); lz = dx * math.sin(a) + dz * math.cos(a)
    return (np.abs(lx) <= w / 2 + pad) & (np.abs(lz) <= d / 2 + pad)
keep = np.zeros_like(road)
for p in L['pois']:
    if p['kind'] == 'shop' and 'inside' in p and 'size' in p:
        keep |= rect_mask(p['inside'][0], p['inside'][2], p['size'][0], p['size'][1], p.get('yaw', 0), 0.35)
pave &= ~keep

plan = np.zeros((NZ, NX), np.uint8)
plan[pave] = 3
plan[road & town] = 1
# kerbs: road cells touching anything raised (on the road side, so no sliver of old pavement pokes through)
touch = np.zeros_like(road)
for dj, di in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)):
    touch |= shift(raised & ~road, dj, di)
plan[(plan == 1) & touch] = 2
# the Beacon roundabout is drawn analytically (round island, ring road, round kerbs)
RB = (-26.0, 0.0); RZ = 12.75
plan[(X - RB[0]) ** 2 + (Z - RB[1]) ** 2 < RZ * RZ] = 4

out = os.path.join(ROOT, 'Assets', 'Sidney', 'Town', 'Generated', 'surface_plan.bytes')
os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, 'wb') as f:
    f.write(b'SURF'); f.write(struct.pack('<fffii', X0, Z0, R, NX, NZ)); f.write(plan.tobytes())
print('plan', {k: int((plan == k).sum()) for k in range(5)}, 'holes filled', int((closed & low & town & ~(is_mat('M_Asphalt', 'M_RoadPaint'))).sum()))

try:
    import bpy
    pal = np.array([[0, 0, 0, 0], [0.33, 0.35, 0.42, 1], [1, 1, 1, 1], [0.95, 0.75, 0.55, 1], [1, 0, 0.6, 1]], np.float32)
    img = pal[plan]
    base = np.zeros((NZ, NX, 4), np.float32); base[..., 3] = 1; base[..., 1] = 0.35 + 0.2 * (hgt > 0.1); base[..., 2] = 0.3
    img = np.where(img[..., 3:4] > 0, img, base)
    im = bpy.data.images.new('plan', NX, NZ, alpha=True); im.pixels = img.ravel()
    im.filepath_raw = os.path.join(G, 'surface_plan.png'); im.file_format = 'PNG'; im.save()
    print('preview', im.filepath_raw)
except ImportError:
    pass
