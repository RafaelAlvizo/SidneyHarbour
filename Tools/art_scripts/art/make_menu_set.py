"""Title-screen set piece for the harbour promenade: a low mossy fieldstone wall to sit on, a
split-rail fence running off one end, clumps of flowers and a wooden SIDNEY signpost with a
gull.  Origin = ground at the middle of the wall's front face; the front faces +Y (Unity +Z).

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
    for k in range(14):                                            # moss on the capstones
        mb.sphere((rng.uniform(-WALL_L / 2, WALL_L / 2), -WALL_D * rng.uniform(0.1, 0.9), WALL_H + 0.0), rng.uniform(0.06, 0.12), 'M_LeafBlob', hexc('#7FA25A'), subdiv=1, scale=(1.4, 1, 0.35))
    # trailing flowers over the right end and clumps along the base
    def clump(cx, cy, n, r, z=0.0):
        for k in range(n):
            a = rng.uniform(0, math.tau); d = rng.uniform(0, r)
            p = (cx + math.cos(a) * d, cy + math.sin(a) * d, z + rng.uniform(0.05, 0.25))
            mb.sphere(p, rng.uniform(0.11, 0.17), 'M_LeafBlob', hexc(rng.choice(['#5FA850', '#6DB45A', '#4F9446'])), subdiv=1)
            for j in range(2):
                mb.sphere((p[0] + rng.uniform(-0.1, 0.1), p[1] + rng.uniform(-0.1, 0.1), p[2] + 0.1), rng.uniform(0.05, 0.08), 'M_LeafBlob', rng.choice(FLOWERS), subdiv=1)
    for cx in (-1.4, -0.4, 0.9, 1.7):
        clump(cx, 0.35, 9, 0.35)
    clump(WALL_L / 2 - 0.2, -WALL_D / 2, 10, 0.3, z=WALL_H)
    clump(-WALL_L / 2 + 0.1, -WALL_D / 2, 6, 0.25, z=WALL_H)
    # split-rail fence running off the left end of the wall
    wood = hexc('#9A6A44')
    x0 = -WALL_L / 2 - 0.15
    for k in range(4):
        px = x0 - k * 1.5
        mb.box((px, -0.3, 0.55), (0.16, 0.16, 1.1), 'M_Wood', wood, bevel=0.03, segs=1)
        mb.box((px, -0.3, 1.12), (0.2, 0.2, 0.06), 'M_Wood', shade(wood, -0.1), bevel=0.02, segs=1)
    for z in (0.45, 0.9):
        mb.box((x0 - 2.25, -0.3, z), (4.6, 0.1, 0.12), 'M_Wood', shade(wood, 0.06), bevel=0.03, segs=1)
    clump(x0 - 1.5, 0.15, 10, 0.5); clump(x0 - 3.6, 0.1, 8, 0.4)
    # wooden SIDNEY signpost with a gull on top (front-right)
    sx, sy = WALL_L / 2 + 0.9, 0.5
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
