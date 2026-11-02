"""Title-screen set piece for the harbour promenade: a low mossy fieldstone wall to sit on, tidy
flower beds with BC lupines (clear of the sitter's legs), a little harbour corner at the near end
(crate, rope coil, buoy, lantern) and a wooden SIDNEY signpost with a gull beside the far end.
The promenade's own railing runs behind it, so the set has no fence of its own.
Origin = ground at the middle of the wall's front face; the front faces +Y (Unity +Z).

    python make_menu_set.py -- <out dir>   ->  <out>/Assets/Sidney/Props/menu_set.fbx"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'
FONT = os.path.join(os.path.dirname(__file__), '..', '..', '..', 'Assets', 'Sidney', 'Fonts', 'Nunito-ExtraBold.ttf')
FLOWERS = [hexc('#F59AB5'), hexc('#FFFFFF'), hexc('#FF8A9B'), hexc('#F7C6D9'), hexc('#FFD45E'), hexc('#E86A8A')]
WALL_H, WALL_L, WALL_D = 0.62, 3.6, 0.8


def build():
    rng = random.Random(11)
    mb = MB()
    # fieldstone wall: rounded stones in three courses with a flat capstone top
    stones = [hexc('#B9B2A6'), hexc('#A79F93'), hexc('#C7C0B4'), hexc('#9C9488')]
    for row in range(3):
        z = 0.1 + row * 0.18
        x = -WALL_L / 2 + (0.15 if row % 2 else 0.0)
        while x < WALL_L / 2 - 0.1:
            w = rng.uniform(0.32, 0.52)
            mb.sphere((x + w / 2, -WALL_D / 2, z), 0.5, 'M_Stone', rng.choice(stones), subdiv=2, scale=(w * 1.05, WALL_D * 1.0, 0.2 + rng.uniform(0, 0.04)), jitter=0.05, rng=rng)
            x += w
    mb.box((0, -WALL_D / 2, WALL_H - 0.05), (WALL_L + 0.1, WALL_D + 0.1, 0.12), 'M_Stone', hexc('#C9C2B6'), bevel=0.05, segs=2)
    for k in range(10):                                            # soft moss on the capstones, kept off the seat
        mx = rng.uniform(-WALL_L / 2 + 0.1, WALL_L / 2 - 0.1)
        if -0.85 < mx < -0.05: mx += 0.9
        mb.sphere((mx, -WALL_D * rng.uniform(0.15, 0.85), WALL_H + 0.0), rng.uniform(0.05, 0.09), 'M_LeafBlob', hexc('#86A962'), subdiv=1, scale=(1.5, 1, 0.3))
    LEAVES = ['#5E9F4E', '#6BAE58', '#4E8C45', '#78B865']
    def bloom(p, col, r=0.028):
        """A little five-petal flower facing up, with a sunny centre."""
        for k in range(5):
            a = k / 5 * math.tau
            mb.sphere((p[0] + math.cos(a) * r, p[1] + math.sin(a) * r, p[2]), r * 0.85, 'M_LeafBlob', col, subdiv=1, scale=(1, 1, 0.45))
        mb.sphere((p[0], p[1], p[2] + r * 0.25), r * 0.5, 'M_LeafBlob', hexc('#FFD45E'), subdiv=1)
    def lupine(p, h, col):
        """A BC roadside lupine: a leafy foot and a tapering spike of little bells."""
        mb.cyl((p[0], p[1], p[2]), 0.01, h * 0.6, 'M_LeafBlob', hexc('#4E8C45'), n=5)
        for k in range(5):                                         # palm-like leaves round the foot
            a = k / 5 * math.tau + rng.uniform(-0.3, 0.3)
            mb.sphere((p[0] + math.cos(a) * 0.055, p[1] + math.sin(a) * 0.055, p[2] + 0.06), 0.045, 'M_LeafBlob', hexc(rng.choice(LEAVES)), subdiv=1, scale=(1.5, 0.7, 0.35))
        n = 12
        for k in range(n):                                         # whorls of little bells, paler toward the tip
            t = k / (n - 1)
            z = p[2] + h * (0.42 + 0.58 * t)
            rr = 0.03 * (1 - 0.65 * t) + 0.006
            for j in range(3):
                a = j / 3 * math.tau + k * 0.9
                mb.sphere((p[0] + math.cos(a) * rr * 0.7, p[1] + math.sin(a) * rr * 0.7, z), rr * 0.8, 'M_LeafBlob', shade(col, 0.16 * t + rng.uniform(-0.03, 0.03)), subdiv=1, scale=(1, 1, 0.75))
    def bed(x0, x1, y0, y1, z=0.0, dens=26, spikes=3, cols=None):
        """A tidy flower bed: plump leafy cushions, mounded in the middle, dotted with blooms, lupines standing out of it."""
        cols = cols or FLOWERS
        def mound(x, y):
            u = (x - x0) / max(1e-3, x1 - x0) * 2 - 1; v = (y - y0) / max(1e-3, y1 - y0) * 2 - 1
            return max(0.0, 1 - 0.6 * (u * u + v * v))
        for k in range(int(dens * 1.6)):
            x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
            p = (x, y, z + 0.03 + 0.07 * mound(x, y) + rng.uniform(0, 0.03))
            mb.sphere(p, rng.uniform(0.06, 0.095), 'M_LeafBlob', hexc(rng.choice(LEAVES)), subdiv=1, scale=(1.3, 1.2, 0.8), jitter=0.12, rng=rng)
        for k in range(int(dens * 1.1)):
            x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
            p = (x, y, z + 0.1 + 0.08 * mound(x, y))
            bloom(p, rng.choice(cols), rng.uniform(0.022, 0.034))
        for k in range(spikes):
            lupine((rng.uniform(x0, x1), rng.uniform(y0, y1), z + 0.04), rng.uniform(0.3, 0.42), hexc(rng.choice(['#8E7CD8', '#B07ACC', '#F2A7C3', '#F6F0FA'])))
    # beds along the base of the wall, leaving the stones under the sitter's legs (x -0.95..0.05) clear
    bed(-1.75, -1.05, 0.08, 0.3, dens=18, spikes=3)
    bed(0.15, 1.75, 0.08, 0.32, dens=34, spikes=5)
    # flowers trailing over the far end of the capstones
    bed(WALL_L / 2 - 0.55, WALL_L / 2 - 0.08, -WALL_D + 0.12, -0.12, z=WALL_H, dens=12, spikes=2)
    # a little harbour corner at the near end: crate with a rope coil, a striped buoy and a lantern on the wall
    wood = hexc('#9A6A44')
    cx, cy = -WALL_L / 2 - 0.45, -0.25
    mb.box((cx, cy, 0.22), (0.5, 0.46, 0.44), 'M_Wood', hexc('#B08356'), bevel=0.02, segs=1, rot=0.18)
    for zz in (0.1, 0.34):                                         # slats
        mb.box((cx, cy, zz), (0.52, 0.48, 0.06), 'M_Wood', hexc('#946A44'), bevel=0.01, segs=1, rot=0.18)
    ring = []
    for k in range(3 * 16 + 1):                                    # three turns of rope on the lid
        a = k / 16 * math.tau
        r = 0.15 - 0.012 * (k / 16)
        ring.append((cx + math.cos(a) * r, cy + math.sin(a) * r, 0.47 + 0.022 * (k / 16)))
    mb.tube(ring, 0.017, 'M_Paint', hexc('#E7D3A8'), n=6)
    bx, by = cx + 0.12, cy + 0.38                                  # the buoy leans against the crate
    for k, col in enumerate(['#E8553E', '#FAF6EE', '#E8553E']):
        mb.cyl((bx, by, 0.04 + k * 0.1), 0.11, 0.1, 'M_Paint', hexc(col), n=14)
    mb.sphere((bx, by, 0.36), 0.05, 'M_Paint', hexc('#E8553E'), subdiv=1)
    lx, ly, lz = -WALL_L / 2 + 0.22, -WALL_D / 2, WALL_H + 0.01  # lantern on the near end of the capstones
    mb.box((lx, ly, lz + 0.02), (0.16, 0.16, 0.04), 'M_Paint', hexc('#2F3B44'), bevel=0.01, segs=1)
    mb.box((lx, ly, lz + 0.13), (0.12, 0.12, 0.18), 'M_LampGlow', hexc('#FFD889'))
    for ox in (-1, 1):
        for oy in (-1, 1):
            mb.box((lx + ox * 0.062, ly + oy * 0.062, lz + 0.13), (0.018, 0.018, 0.2), 'M_Paint', hexc('#2F3B44'))
    mb.cyl((lx, ly, lz + 0.23), 0.105, 0.07, 'M_Paint', hexc('#2F3B44'), n=4, r2=0.02, smooth=False)
    mb.tube([(lx - 0.04, ly, lz + 0.3), (lx, ly, lz + 0.35), (lx + 0.04, ly, lz + 0.3)], 0.008, 'M_Paint', hexc('#2F3B44'), n=4)
    bed(cx - 0.3, cx + 0.25, cy + 0.32, cy + 0.6, dens=10, spikes=2)
    # wooden SIDNEY signpost with a gull on top, just past the far end of the wall
    sx, sy = WALL_L / 2 + 0.45, -0.1
    mb.box((sx, sy, 0.75), (0.14, 0.14, 1.5), 'M_Wood', wood, bevel=0.03, segs=1)
    sign = hexc('#A9714A')
    mb.box((sx + 0.05, sy + 0.08, 1.25), (1.45, 0.08, 0.42), 'M_Wood', sign, bevel=0.04, segs=2)
    mb.box((sx + 0.82, sy + 0.08, 1.25), (0.3, 0.079, 0.3), 'M_Wood', sign, bevel=0.04, segs=2, rot=0.0)
    # the gull
    gx, gy, gz = sx, sy, 1.55
    mb.sphere((gx, gy, gz + 0.12), 0.12, 'M_Paint', hexc('#FAF8F2'), subdiv=2, scale=(0.9, 1.4, 0.85))
    mb.sphere((gx, gy + 0.15, gz + 0.26), 0.08, 'M_Paint', hexc('#FAF8F2'), subdiv=2)
    mb.sphere((gx, gy + 0.25, gz + 0.25), 0.03, 'M_Paint', hexc('#F0A040'), subdiv=1, scale=(0.7, 1.6, 0.6))
    for s in (-1, 1):
        mb.sphere((gx + s * 0.09, gy - 0.03, gz + 0.16), 0.09, 'M_Paint', hexc('#AEB6BE'), subdiv=1, scale=(0.35, 1.5, 0.6))
        mb.sphere((gx + s * 0.045, gy + 0.21, gz + 0.29), 0.012, 'M_Paint', hexc('#2B2420'), subdiv=1)
    o = mb.obj('menu_set')
    # raised letters on the board (both faces)
    import bpy
    cu = bpy.data.curves.new('sign_text', 'FONT'); cu.body = 'SIDNEY'; cu.font = bpy.data.fonts.load(FONT); cu.size = 0.27
    cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.extrude = 0.015
    for side, yy, rz in ((1, sy + 0.17, math.pi), (-1, sy - 0.01, 0)):
        txt = bpy.data.objects.new('txt', cu.copy()); bpy.context.scene.collection.objects.link(txt)
        txt.location = (sx + 0.05, yy, 1.25); txt.rotation_euler = (math.pi / 2, 0, rz)
        bpy.context.view_layer.objects.active = txt; bpy.ops.object.select_all(action='DESELECT'); txt.select_set(True)
        bpy.ops.object.convert(target='MESH')
        me = txt.data
        me.materials.clear(); me.materials.append(material('M_Paint'))
        col = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        for d in col.data: d.color = hexc('#FFF4DE')
        txt.data.uv_layers.new(name='UVMap')
        txt.parent = o; txt.matrix_parent_inverse = o.matrix_world.inverted()
    return o


if __name__ == '__main__':
    reset()
    o = build()
    export([o], PROPS + 'menu_set.fbx')
    print('exported menu_set')
    if '--preview' in sys.argv:
        from render_lib import render
        render(sys.argv[sys.argv.index('--preview') + 1], [o], w=1400, h=700, elev=0.25, side=0.2, lens=40, dist=1.2, samples=20, yd=1.0, sun_az=200)
