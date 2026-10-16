"""Street and harbour props:
  traffic_light   pole on the kerb with an arm over the lane (+X) and a yellow three-lamp head
                  facing +Y (Unity +Z); lamps are separate objects Lamp_R / Lamp_Y / Lamp_G.
  bench, furn_garden_bench, sidney_lamp, sidney_lamp_basket, bin, a_board, mailbox_post, bollard
                  v0.7 storybook street furniture (see the block above BUILD for conventions).
  boat_fishing    chunky little fishing boat (teal hull, cream cabin, life ring, fenders, crane, crates).
  boat_sail       white sloop with cream sails and a blue stripe.
  boat_cruiser    small white motor cruiser with a navy stripe.
Origin at ground / waterline; front faces +Y.

    python make_street_props.py -- <out dir> [ids...] [--preview out.png]"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'
ROT_X = lambda a: Matrix.Rotation(a, 4, 'X')
ROT_Y = lambda a: Matrix.Rotation(a, 4, 'Y')


def hull(mb, L, W, H, color, band, rail=None, rng=None):
    """Rounded boat hull: stacked elliptical rings, pointed bow (+Y), rounded stern."""
    rows = 9; segs = 28
    rings = []
    for j in range(rows + 1):
        t = j / rows
        z = -H * 0.55 + H * t
        w = W / 2 * (0.55 + 0.45 * math.sin(t * math.pi / 2) ** 0.8)
        ring = []
        for k in range(segs):
            a = 2 * math.pi * k / segs
            x = math.cos(a); y = math.sin(a)
            # bow is pointy: squeeze the front half towards the centreline
            yy = y * L / 2 * (1.0 if y < 0 else 1.08)
            xx = x * w * (1 - 0.75 * max(0.0, y) ** 1.6) * (0.92 if y < 0 else 1)
            ring.append((xx, yy, z))
        rings.append(ring)
    bm = bmesh.new(); vs = [[bm.verts.new(p) for p in r] for r in rings]
    for j in range(rows):
        for k in range(segs):
            k2 = (k + 1) % segs
            bm.faces.new([vs[j][k], vs[j][k2], vs[j + 1][k2], vs[j + 1][k]])
    bot = bm.verts.new((0, 0, -H * 0.6));
    for k in range(segs): bm.faces.new([bot, vs[0][(k + 1) % segs], vs[0][k]])
    top = bm.faces.new(vs[-1][::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    zc = -H * 0.55
    def col(co, n):
        if co.z > H * 0.45 - H * 0.55 + 0.02 * 0: pass
        t = (co.z - zc) / H
        if t > 0.72: return band
        if 0.66 < t <= 0.72: return shade(band, -0.25)
        # faint plank lines
        return shade(color, -0.06) if int((co.z - zc) / 0.11) % 2 else color
    mb.merge(bm, 'M_Paint', color, smooth=True, colfn=col)
    if rail:
        top_z = H * 0.45 + 0.04
        pts = [(rings[-1][k][0] * 0.98, rings[-1][k][1] * 0.98, top_z) for k in range(segs)] + [(rings[-1][0][0] * 0.98, rings[-1][0][1] * 0.98, top_z)]
        mb.tube(pts, 0.05, 'M_Wood', rail, n=8)
    return H * 0.45


def fender(mb, x, y, z, c):
    mb.cyl((x, y, z - 0.18), 0.09, 0.36, 'M_Paint', c, n=12)
    mb.sphere((x, y, z + 0.18), 0.09, 'M_Paint', c, subdiv=1); mb.sphere((x, y, z - 0.18), 0.09, 'M_Paint', c, subdiv=1)
    mb.cyl((x, y, z + 0.05), 0.092, 0.06, 'M_Paint', hexc('#2F6B8A'), n=12)


def life_ring(mb, c, rotz, pos):
    for k in range(16):
        a = 2 * math.pi * k / 16
        col = hexc('#E86A4A') if (k // 2) % 2 == 0 else hexc('#FBF6EC')
        p = Vector((math.cos(a) * 0.26, 0, math.sin(a) * 0.26))
        p = Matrix.Rotation(rotz, 3, 'Z') @ p + Vector(pos)
        mb.sphere(tuple(p), 0.085, 'M_Paint', col, subdiv=1)


def boat_fishing():
    mb = MB(); rng = random.Random(3)
    teal = hexc('#3E7186'); cream = hexc('#F1E6CE'); wood = hexc('#9A6A44'); roof = hexc('#3F7A8C')
    deck = hull(mb, 6.0, 2.7, 1.7, teal, cream, rail=wood)
    mb.box((0, -0.4, deck - 0.02), (2.0, 4.0, 0.06), 'M_Wood', hexc('#C29A6C'))          # deck
    # cabin
    cy = 0.6
    mb.box((0, cy, deck + 0.85), (1.7, 1.7, 1.7), 'M_Paint', cream, bevel=0.1, segs=2)
    mb.box((0, cy, deck + 1.76), (2.0, 2.0, 0.14), 'M_Paint', roof, bevel=0.06, segs=2)
    for sx in (-1, 1):
        for wy in (cy - 0.35, cy + 0.4):
            mb.box((sx * 0.86, wy, deck + 1.1), (0.04, 0.5, 0.55), 'M_CarGlass', hexc('#3E5A78'), bevel=0.02, segs=1)
            mb.box((sx * 0.87, wy, deck + 1.1), (0.04, 0.58, 0.63), 'M_Wood', wood, bevel=0.02, segs=1)
    for wx in (-0.42, 0.42):
        mb.box((wx, cy + 0.86, deck + 1.15), (0.6, 0.04, 0.5), 'M_CarGlass', hexc('#3E5A78'), bevel=0.02, segs=1)
    mb.box((0, cy - 0.86, deck + 0.75), (0.6, 0.04, 1.2), 'M_Wood', wood, bevel=0.02, segs=1)   # back door
    # roof gear: searchlight, horn, exhaust, antenna, a crate
    mb.cyl((0.5, cy + 0.5, deck + 1.83), 0.14, 0.2, 'M_PaintedMetal', hexc('#5B5F63'), n=12)
    mb.sphere((0.5, cy + 0.66, deck + 2.0), 0.12, 'M_CarLight', hexc('#FFF0B8'), subdiv=2, scale=(1, 0.5, 1))
    mb.cyl((-0.5, cy - 0.3, deck + 1.83), 0.07, 0.7, 'M_PaintedMetal', hexc('#6A6E72'), n=10)
    mb.cyl((0.0, cy - 0.5, deck + 1.83), 0.02, 1.4, 'M_PaintedMetal', hexc('#DADADA'), n=6)
    mb.sphere((0.0, cy - 0.5, deck + 3.25), 0.05, 'M_Paint', hexc('#FFFFFF'), subdiv=1)
    mb.box((-0.3, cy + 0.2, deck + 2.0), (0.5, 0.4, 0.3), 'M_Wood', hexc('#B07A4C'), bevel=0.03, segs=1)
    # lantern beside the door
    mb.box((0.65, cy - 0.88, deck + 1.4), (0.14, 0.14, 0.2), 'M_LampGlow', hexc('#FFD98A'), bevel=0.02, segs=1)
    # aft deck: crates, coiled rope, little crane with a buoy
    for i, (x, y) in enumerate(((-0.55, -1.4), (0.3, -1.7), (-0.2, -2.0))):
        mb.box((x, y, deck + 0.22), (0.55, 0.45, 0.42), 'M_Wood', shade(hexc('#B07A4C'), rng.uniform(-0.1, 0.1)), bevel=0.03, segs=1)
    for k in range(4):
        mb.cyl((0.55, -0.9, deck + 0.05 + k * 0.05), 0.2 - k * 0.01, 0.05, 'M_Canvas', hexc('#D9B98A'), n=14)
    mb.cyl((0.7, -0.4, deck), 0.07, 1.3, 'M_PaintedMetal', hexc('#55595D'), n=10)
    mb.tube([(0.7, -0.4, deck + 1.25), (0.95, -1.6, deck + 1.6)], 0.05, 'M_PaintedMetal', hexc('#55595D'), n=8)
    mb.tube([(0.95, -1.6, deck + 1.6), (0.95, -1.6, deck + 1.0)], 0.01, 'M_PaintedMetal', hexc('#333333'), n=4)
    mb.sphere((0.95, -1.6, deck + 0.9), 0.14, 'M_Paint', hexc('#E86A4A'), subdiv=2, colfn=lambda co, n: hexc('#FBF6EC') if co.z > deck + 0.9 else hexc('#E86A4A'))
    # life rings on the cabin sides, fenders over the rail
    life_ring(mb, None, math.pi / 2, (0.88, cy - 0.1, deck + 0.75))
    life_ring(mb, None, math.pi / 2, (-0.88, cy - 0.1, deck + 0.75))
    for sx in (-1, 1):
        for y in (-1.6, 0.1, 1.5):
            fender(mb, sx * 1.12 * (1 - 0.25 * max(0, y / 3)), y, deck - 0.35, hexc('#FBF6EC'))
    # bow: a ladder at the stern
    for k in range(4):
        mb.box((0, -2.98, deck - 0.2 - k * 0.22), (0.5, 0.05, 0.05), 'M_Wood', wood)
    return mb.obj('boat_fishing')


def boat_sail():
    mb = MB()
    white = hexc('#FBF8F2'); blue = hexc('#2F6B9A'); sail = hexc('#F6EEDC')
    deck = hull(mb, 7.0, 2.3, 1.3, white, white, rail=hexc('#C9CED4'))
    mb.box((0, -0.5, deck + 0.02), (1.6, 4.4, 0.05), 'M_Wood', hexc('#D2A97A'))
    for sx in (-1, 1):
        mb.box((sx * 1.02, 0.4, deck - 0.25), (0.03, 4.4, 0.12), 'M_Paint', blue)
    mb.box((0, -0.6, deck + 0.3), (1.2, 1.8, 0.55), 'M_Paint', white, bevel=0.15, segs=2)        # little cabin
    for sx in (-1, 1): mb.box((sx * 0.61, -0.6, deck + 0.38), (0.03, 1.0, 0.2), 'M_CarGlass', hexc('#3E5A78'))
    mb.cyl((0, 0.6, deck), 0.07, 8.0, 'M_PaintedMetal', hexc('#E2E2E2'), n=10)                   # mast
    mb.cyl((0, 0.6, deck + 1.3), 0.05, 3.2, 'M_PaintedMetal', hexc('#E2E2E2'), n=8, rot=ROT_X(math.pi / 2))   # boom (aft)
    for pts in (((0, 0.55, deck + 1.4), (0, 0.55, deck + 7.8), (0, -2.55, deck + 1.4)), ((0, 0.75, deck + 1.2), (0, 0.75, deck + 7.3), (0, 3.3, deck + 0.6))):
        for sx in (-1, 1):
            q = [(sx * 0.02, y, z) for (_, y, z) in pts]
            mb.face(q, 'M_Canvas', sail, out=(sx, 0, 0))
    mb.box((0, -3.0, deck + 0.1), (0.5, 0.2, 0.2), 'M_Paint', blue, bevel=0.05, segs=1)
    life_ring(mb, None, 0.0, (0.0, -3.15, deck + 0.0))
    return mb.obj('boat_sail')


def boat_cruiser():
    mb = MB()
    white = hexc('#FBF8F2'); navy = hexc('#22476E')
    deck = hull(mb, 6.5, 2.4, 1.4, white, white, rail=hexc('#C9CED4'))
    for sx in (-1, 1):
        mb.box((sx * 1.13, 0.0, deck - 0.3), (0.03, 4.6, 0.22), 'M_Paint', navy)
    mb.box((0, -0.3, deck + 0.55), (1.8, 2.6, 1.0), 'M_Paint', white, bevel=0.25, segs=3)
    mb.box((0, 0.4, deck + 0.7), (1.82, 1.2, 0.45), 'M_CarGlass', hexc('#2E4A68'), bevel=0.12, segs=2)
    mb.box((0, -0.5, deck + 1.15), (1.7, 1.6, 0.08), 'M_Paint', navy, bevel=0.04, segs=1)
    mb.cyl((0, -0.6, deck + 1.2), 0.03, 0.9, 'M_PaintedMetal', hexc('#DADADA'), n=6)
    mb.box((0, -2.4, deck + 0.1), (1.6, 0.9, 0.06), 'M_Wood', hexc('#D2A97A'))
    life_ring(mb, None, 0.0, (0.0, -3.12, deck - 0.1))
    return mb.obj('boat_cruiser')


# ===================================================================================== v0.7 storybook street furniture
# Dark cast iron + warm wood, chunky and bevelled.  Colours are vertex colours tuned (cozynature.tint) for the
# shared Unity materials.  Pivots on the ground; prop fronts face +Y unless noted.
from cozynature import loft, lathe, tbox, prism, tint, C, mix, clamp, with_a, Puff, puff_mass, leafy, blossom_ball, daisy

IRON = '#17191C'


def iron_col(c=IRON, mat='M_PaintedMetal'):
    base = tint(mat, c)

    def f(co, n):
        return with_a(mix(shade(base, -0.15), shade(base, 0.22), clamp(n.z * 0.5 + 0.5)), 0.75 + 0.25 * clamp(co.z))
    return f


def wood_col(c, mat='M_Wood'):
    base = tint(mat, c)

    def f(co, n):
        return with_a(mix(shade(base, -0.18), shade(base, 0.08), clamp(n.z * 0.5 + 0.5)), 1.0)
    return f


def bench():
    """Park bench like ref1: four chunky honey-wood seat slats + three back slats on curly cast-iron ends.
    CONVENTION (unchanged from the old bench.fbx): long axis along X, backrest on the +Y side, so the sitter
    faces -Y in Blender (= Unity -Z, i.e. the seat front is the prop's back)."""
    mb = MB()
    wood = '#B97A48'
    ic = iron_col()
    for sx in (-0.8, 0.8):
        # front leg + seat rail + reclined back post + armrest with a scroll
        loft(mb, [(sx, -0.25, 0.0), (sx, -0.24, 0.2), (sx, -0.2, 0.42)], [0.045, 0.04, 0.038], 'M_PaintedMetal', IRON, n=8, cap0=True, colfn=ic)
        loft(mb, [(sx, 0.22, 0.0), (sx, 0.17, 0.25), (sx, 0.18, 0.45), (sx, 0.26, 0.7), (sx, 0.31, 0.9)], [0.045, 0.04, 0.038, 0.036, 0.034], 'M_PaintedMetal', IRON, n=8,
             cap0=True, round1=True, colfn=ic)
        loft(mb, [(sx, -0.24, 0.41), (sx, 0.2, 0.41)], [0.032, 0.032], 'M_PaintedMetal', IRON, n=6, colfn=ic)
        arm = [(sx, 0.22, 0.62), (sx, 0.0, 0.66), (sx, -0.22, 0.64), (sx, -0.3, 0.58), (sx, -0.28, 0.5), (sx, -0.22, 0.49)]
        loft(mb, arm, [0.034, 0.034, 0.034, 0.033, 0.03, 0.026], 'M_PaintedMetal', IRON, n=8, colfn=ic)
        loft(mb, [(sx, -0.24, 0.5), (sx, -0.235, 0.6)], [0.026, 0.026], 'M_PaintedMetal', IRON, n=6, colfn=ic)
        for y in (-0.25, 0.22):
            mb.sphere((sx, y, 0.02), 0.06, 'M_PaintedMetal', tint('M_PaintedMetal', IRON), subdiv=1, scale=(1, 1, 0.45), colfn=ic)
    # seat slats
    for k, y in enumerate((-0.2, -0.085, 0.03, 0.145)):
        tbox(mb, Matrix.Translation((0, y, 0.465)), (1.86, 0.1, 0.055), 'M_Wood', tint('M_Wood', shade(C(wood), (k % 2) * 0.05)), bevel=0.022, segs=2,
             colfn=wood_col(shade(C(wood), (k % 2) * 0.05)))
    # back slats, reclined ~15 deg
    for k, z in enumerate((0.6, 0.71, 0.82)):
        y = 0.215 + (z - 0.55) * 0.36
        tbox(mb, Matrix.Translation((0, y + 0.03, z)) @ Matrix.Rotation(-0.3, 4, 'X'), (1.84, 0.045, 0.085), 'M_Wood', tint('M_Wood', wood), bevel=0.02, segs=2,
             colfn=wood_col(wood))
    return mb.obj('bench')


def furn_garden_bench():
    """Little cottage-garden bench in honey wood: arched top rail, spindle back, round armrests.
    CONVENTION (unchanged from the old furn_garden_bench.fbx): long axis X, backrest on -Y, sitter faces +Y
    (Blender +Y = Unity +Z forward)."""
    mb = MB()
    W = 'M_WoodWarm'
    wood = '#C98A55'
    wc = wood_col(wood, W)
    tw = tint(W, wood)
    for sx in (-0.63, 0.63):
        tbox(mb, Matrix.Translation((sx, 0.17, 0.3)), (0.07, 0.07, 0.6), W, tw, bevel=0.02, segs=1, colfn=wc)            # front legs
        tbox(mb, Matrix.Translation((sx, -0.22, 0.45)) @ Matrix.Rotation(0.08, 4, 'X'), (0.07, 0.07, 0.9), W, tw, bevel=0.02, segs=1, colfn=wc)  # back posts
        mb.sphere((sx, -0.235, 0.92), 0.05, W, tw, subdiv=2, colfn=wc)
        tbox(mb, Matrix.Translation((sx, -0.02, 0.62)), (0.09, 0.5, 0.05), W, tw, bevel=0.02, segs=2, colfn=wc)              # armrests
        mb.sphere((sx, 0.2, 0.62), 0.045, W, tw, subdiv=2, colfn=wc)
        tbox(mb, Matrix.Translation((sx, -0.02, 0.12)), (0.05, 0.4, 0.05), W, shade(tw, -0.1), bevel=0.015, segs=1, colfn=wc)   # stretchers
    for k, y in enumerate((-0.14, -0.03, 0.08, 0.18)):
        tbox(mb, Matrix.Translation((0, y, 0.42)), (1.3, 0.095, 0.045), W, shade(tw, (k % 2) * 0.05), bevel=0.018, segs=2, colfn=wc)
    # arched top rail (a short loft) + bottom back rail + spindles
    top = [(x, -0.245, 0.8 + 0.06 * math.cos(x / 0.6 * math.pi / 2)) for x in (-0.6, -0.4, -0.2, 0.0, 0.2, 0.4, 0.6)]
    loft(mb, top, [0.035] * len(top), W, tw, n=8, colfn=wc)
    loft(mb, [(-0.6, -0.225, 0.52), (0.6, -0.225, 0.52)], [0.025, 0.025], W, tw, n=6, colfn=wc)
    for x in (-0.45, -0.3, -0.15, 0.0, 0.15, 0.3, 0.45):
        zt = 0.8 + 0.06 * math.cos(x / 0.6 * math.pi / 2)
        loft(mb, [(x, -0.225, 0.52), (x, -0.24, zt)], [0.018, 0.018], W, tw, n=6, cap1=False, colfn=wc)
    return mb.obj('furn_garden_bench')


# ------------------------------------------------------------------------------------- heritage lamp
def _lamp_post(mb):
    """Black heritage lamp post (ref3/ref1): stepped base, fluted shaft, lantern with warm glowing panes at ~4.0 m."""
    ic = iron_col()
    base = [(0.24, 0.0), (0.24, 0.06), (0.2, 0.1), (0.19, 0.32), (0.15, 0.38), (0.13, 0.62), (0.1, 0.7), (0.085, 0.78)]
    lathe(mb, base, 'M_PaintedMetal', IRON, n=10, colfn=ic)
    loft(mb, [(0, 0, 0.78), (0, 0, 2.2), (0, 0, 3.55)], [0.08, 0.07, 0.06], 'M_PaintedMetal', IRON, n=12, cap1=False,
         rfn=lambda i, a: 1 + 0.08 * max(0.0, math.cos(6 * a)), colfn=ic)
    for z in (1.1, 3.25):
        lathe(mb, [(0.06, z - 0.05), (0.1, z - 0.02), (0.1, z + 0.02), (0.06, z + 0.05)], 'M_PaintedMetal', IRON, n=10, colfn=ic, close_bottom=False, close_top=False)
    # lantern seat (flared cup)
    lathe(mb, [(0.06, 3.55), (0.09, 3.62), (0.2, 3.7), (0.22, 3.74), (0.14, 3.76)], 'M_PaintedMetal', IRON, n=12, colfn=ic)
    # glowing panes: a 6-sided lantern widening upwards
    glow = C('#FFF1CF')
    lathe(mb, [(0.14, 3.75), (0.17, 3.85), (0.2, 4.2)], 'M_Emissive', glow, n=6, rot=math.pi / 6, close_bottom=True, close_top=True,
          colfn=lambda co, n: with_a(mix(C('#FFE2A6'), C('#FFF8E8'), clamp((co.z - 3.75) / 0.45)), 1.0))
    # frame bars on the corners
    for k in range(6):
        a = k / 6 * math.tau + math.pi / 6
        loft(mb, [(math.cos(a) * 0.145, math.sin(a) * 0.145, 3.74), (math.cos(a) * 0.205, math.sin(a) * 0.205, 4.21)], [0.014, 0.014], 'M_PaintedMetal', IRON, n=4, colfn=ic)
    # roof: flared cap, little dome and finial
    lathe(mb, [(0.0, 4.18), (0.27, 4.2), (0.27, 4.24), (0.2, 4.3), (0.1, 4.42), (0.06, 4.48), (0.08, 4.52), (0.0, 4.6)],
          'M_PaintedMetal', IRON, n=10, colfn=ic)
    mb.sphere((0, 0, 4.64), 0.045, 'M_PaintedMetal', tint('M_PaintedMetal', IRON), subdiv=2, colfn=ic)


def sidney_lamp():
    mb = MB()
    _lamp_post(mb)
    return mb.obj('sidney_lamp')


def _basket(mb, rng, x, colours):
    """Hanging flower basket like ref3: dark bowl under a big round ball of massed pastel blossom."""
    ic = iron_col()
    z = 2.72
    for a in (0.0, 2.1, 4.2):
        loft(mb, [(x, 0, 3.08), (x + math.cos(a) * 0.17, math.sin(a) * 0.17, z + 0.08)], [0.008, 0.008], 'M_PaintedMetal', IRON, n=3, cap1=False, colfn=ic)
    lathe(mb, [(0.0, z - 0.14), (0.1, z - 0.12), (0.17, z - 0.04), (0.2, z + 0.06), (0.18, z + 0.08)], 'M_PaintedMetal', '#2E3530', n=10, at=(x, 0, 0),
          close_top=False, colfn=iron_col('#2E3530'))
    pal = {'#FF8FB1': 'pink', '#FFFFFF': 'white', '#C9A8F5': 'purple', '#FFD45E': 'yellow', '#FF6F91': 'rose'}
    from make_nature import CUSHION
    puffs = [Puff((x, 0, z + 0.1), 0.27, sz=0.85, bottom=0.75, sub=(11, 7), col=CUSHION[pal[colours[0]]])]
    puff_mass(mb, puffs, 'M_LeafBlob', leafy('#2E6B40', '#5CAE49', '#B4DB6B', z - 0.2, z + 0.35))
    for k in range(7):
        a = k / 7 * math.tau + rng.uniform(-0.2, 0.2); el = rng.uniform(-0.6, 1.0)
        d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el) * 0.85))
        col = colours[1 + k % (len(colours) - 1)] if k % 3 else '#6DB352'
        blossom_ball(mb, Vector((x, 0, z + 0.1)) + d * 0.26, rng.uniform(0.06, 0.08), col, sub=1, squash=0.85)


def sidney_lamp_basket():
    """The street lamp the town uses everywhere: lamp post + a curly bracket with two hanging flower baskets (+-X)."""
    rng = random.Random(12)
    mb = MB()
    _lamp_post(mb)
    ic = iron_col()
    for s in (-1, 1):
        loft(mb, [(0, 0, 3.12), (s * 0.3, 0, 3.14), (s * 0.55, 0, 3.12), (s * 0.66, 0, 3.08)], [0.024, 0.024, 0.022, 0.02], 'M_PaintedMetal', IRON, n=6, colfn=ic)
        loft(mb, [(s * 0.06, 0, 2.86), (s * 0.2, 0, 2.95), (s * 0.35, 0, 3.08)], [0.018, 0.018, 0.016], 'M_PaintedMetal', IRON, n=5, colfn=ic)
        mb.sphere((s * 0.68, 0, 3.08), 0.03, 'M_PaintedMetal', tint('M_PaintedMetal', IRON), subdiv=1, colfn=ic)
        _basket(mb, rng, s * 0.62, ['#FF8FB1', '#FFFFFF', '#C9A8F5', '#FF6F91'] if s > 0 else ['#FF6F91', '#FFD45E', '#FFFFFF', '#FF8FB1'])
    return mb.obj('sidney_lamp_basket')


# ------------------------------------------------------------------------------------- small street furniture
def bin():
    """Dark-green ribbed litter bin with a gold band and a domed lid (r 0.3, h ~0.97)."""
    mb = MB()
    g = '#2F5A48'
    gc = iron_col(g, 'M_Paint')
    prof = [(0.22, 0.0), (0.25, 0.04), (0.26, 0.1), (0.28, 0.75), (0.29, 0.78)]
    lathe(mb, prof, 'M_Paint', g, n=24, rfn=lambda r, z, a: r * (1 + (0.04 * max(0.0, math.cos(12 * a)) if 0.12 < z < 0.74 else 0)), colfn=gc, close_top=False)
    lathe(mb, [(0.27, 0.62), (0.295, 0.63), (0.295, 0.69), (0.27, 0.7)], 'M_Paint', '#D9A84A', n=24, close_bottom=False, close_top=False,
          colfn=lambda co, n: with_a(mix(C('#A97A2A'), C('#F2CB6A'), n.z * 0.4 + 0.5), 1.0))
    lathe(mb, [(0.29, 0.78), (0.31, 0.8), (0.31, 0.84), (0.27, 0.88), (0.18, 0.93), (0.08, 0.96), (0.0, 0.97)], 'M_Paint', g, n=24, colfn=gc)
    mb.sphere((0, 0, 0.99), 0.045, 'M_Paint', C('#D9A84A'), subdiv=2)
    # dark mouth on the front (+Y)
    tbox(mb, Matrix.Translation((0, 0.265, 0.82)), (0.26, 0.06, 0.07), 'M_Paint', '#1C2420', bevel=0.025, segs=2)
    return mb.obj('bin')


def a_board():
    """A-frame chalk board in warm wood; each face carries the 'TODAY: SOUP & SCONES' strip of T_Signs (same UVs as before)."""
    mb = MB()
    wood = '#B98352'
    tw = tint('M_Wood', wood); wc = wood_col(wood)
    H, Wd, spread = 0.98, 0.6, 0.24
    ang = math.atan2(spread, H)
    for s in (-1, 1):
        M = Matrix.Translation((0, s * spread / 2, H / 2)) @ Matrix.Rotation(s * ang, 4, 'X')
        for x in (-Wd / 2 + 0.03, Wd / 2 - 0.03):
            tbox(mb, M @ Matrix.Translation((x, 0, 0)), (0.06, 0.045, H + 0.02), 'M_Wood', tw, bevel=0.018, segs=1, colfn=wc)
        for z in (-H / 2 + 0.12, H / 2 - 0.05):
            tbox(mb, M @ Matrix.Translation((0, 0, z)), (Wd, 0.045, 0.06), 'M_Wood', tw, bevel=0.018, segs=1, colfn=wc)
        tbox(mb, M @ Matrix.Translation((0, 0, 0.03)), (Wd - 0.08, 0.025, H - 0.25), 'M_Paint', '#26382F')
        # sign strip + chalk doodles on the outer face
        off = s * 0.0135
        def P(x, z):
            return tuple(M @ Vector((x, off, z)))
        if s < 0:
            pts = [P(-0.24, -0.08), P(0.24, -0.08), P(0.24, 0.04), P(-0.24, 0.04)]
            uvs = [(0.0, 0.969), (0.125, 0.969), (0.125, 1.0), (0.0, 1.0)]
        else:
            pts = [P(0.24, -0.08), P(-0.24, -0.08), P(-0.24, 0.04), P(0.24, 0.04)]
            uvs = [(0.0, 0.969), (0.125, 0.969), (0.125, 1.0), (0.0, 1.0)]
        mb.face(pts, 'M_Sign', (1, 1, 1, 1), uvs=uvs, out=tuple(M.to_3x3() @ Vector((0, s, 0))))
        nrm = M.to_3x3() @ Vector((0, s, 0))
        for k, (x, c) in enumerate(((-0.14, '#FF9AB8'), (0.0, '#FFFFFF'), (0.14, '#FFE07A'))):
            daisy(mb, M @ Vector((x, s * 0.016, 0.2)), nrm, 0.05, c, '#FFFFFF' if c != '#FFFFFF' else '#FFE07A', mat='M_Paint', cup=0.0, spin=k)
    loft(mb, [(-Wd / 2 + 0.03, -0.08, 0.4), (-Wd / 2 + 0.03, 0.08, 0.4)], [0.008, 0.008], 'M_PaintedMetal', IRON, n=4)
    loft(mb, [(Wd / 2 - 0.03, -0.08, 0.4), (Wd / 2 - 0.03, 0.08, 0.4)], [0.008, 0.008], 'M_PaintedMetal', IRON, n=4)
    return mb.obj('a_board')


def mailbox_post():
    """Red rounded-top mailbox (ref4) on a chunky wooden post; door faces +Y, little flag on +X."""
    mb = MB()
    wood = '#9E6A42'
    tw = tint('M_Wood', wood); wc = wood_col(wood)
    tbox(mb, Matrix.Translation((0, 0, 0.5)), (0.11, 0.11, 1.0), 'M_Wood', tw, bevel=0.025, segs=2, colfn=wc)
    tbox(mb, Matrix.Translation((0, 0.02, 0.99)), (0.2, 0.44, 0.05), 'M_Wood', tw, bevel=0.015, segs=1, colfn=wc)
    tbox(mb, Matrix.Translation((0, 0.08, 0.86)) @ Matrix.Rotation(0.7, 4, 'X'), (0.06, 0.05, 0.26), 'M_Wood', tw, bevel=0.015, segs=1, colfn=wc)
    red = C('#D8483C')
    W, Hb, z0 = 0.13, 0.16, 1.015
    poly = [(-W, z0), (W, z0)] + [(math.cos(i / 8 * math.pi) * W, z0 + Hb + math.sin(i / 8 * math.pi) * W) for i in range(9)]
    rc = lambda co, n: with_a(mix(shade(red, -0.22), shade(red, 0.12), clamp(n.z * 0.5 + 0.5)), 1.0)
    prism(mb, poly, -0.2, 0.2, 'M_Paint', red, colfn=rc)
    # door: slightly proud, darker, with a brass knob
    door = [(x * 0.92, z) for x, z in poly]
    prism(mb, [(x, z0 + (z - z0) * 0.96 + 0.008) for x, z in door], 0.2, 0.225, 'M_Paint', shade(red, -0.1))
    mb.sphere((0, 0.235, z0 + 0.15), 0.022, 'M_Paint', C('#E8C060'), subdiv=2)
    # flag
    tbox(mb, Matrix.Translation((W + 0.015, -0.02, z0 + 0.17)), (0.02, 0.025, 0.3), 'M_Paint', '#F2C230', bevel=0.008, segs=1)
    tbox(mb, Matrix.Translation((W + 0.015, 0.04, z0 + 0.29)), (0.02, 0.12, 0.07), 'M_Paint', '#F2C230', bevel=0.01, segs=1)
    return mb.obj('mailbox_post')


def bollard():
    """Dark cast-iron bollard (~0.9 m) with a collar and a round cap (ref1/ref3)."""
    mb = MB()
    prof = [(0.14, 0.0), (0.14, 0.04), (0.115, 0.08), (0.1, 0.12), (0.092, 0.6), (0.11, 0.64), (0.115, 0.68), (0.1, 0.71),
            (0.098, 0.74), (0.1, 0.8), (0.08, 0.86), (0.04, 0.895), (0.0, 0.9)]
    lathe(mb, prof, 'M_PaintedMetal', IRON, n=16, colfn=iron_col())
    return mb.obj('bollard')


def traffic_light():
    """Toy traffic light: chunky dark-green pole with a fluted base on the kerb, an arm over the lane (+X), and a
    rounded yellow three-lamp head facing +Y (Unity +Z).  Lamps are separate objects Lamp_R / Lamp_Y / Lamp_G."""
    mb = MB()
    pole = '#2F4A40'; head = C('#F4C232')
    pc = iron_col(pole, 'M_PaintedMetal')
    lathe(mb, [(0.2, 0.0), (0.2, 0.06), (0.16, 0.1), (0.15, 0.4), (0.11, 0.48), (0.085, 0.55)], 'M_PaintedMetal', pole, n=14, colfn=pc)
    loft(mb, [(0, 0, 0.55), (0, 0, 4.7)], [0.08, 0.072], 'M_PaintedMetal', pole, n=12, cap1=False, colfn=pc)
    mb.sphere((0, 0, 4.76), 0.1, 'M_PaintedMetal', tint('M_PaintedMetal', pole), subdiv=2, colfn=pc)
    loft(mb, [(0, 0, 4.58), (1.5, 0, 4.6), (3.0, 0, 4.58)], [0.06, 0.055, 0.05], 'M_PaintedMetal', pole, n=10, round1=True, colfn=pc)
    loft(mb, [(0.08, 0, 4.0), (0.5, 0, 4.4), (0.95, 0, 4.57)], [0.03, 0.03, 0.03], 'M_PaintedMetal', pole, n=6, colfn=pc)
    hx = 2.75
    tbox(mb, Matrix.Translation((hx, 0, 4.42)), (0.08, 0.08, 0.3), 'M_PaintedMetal', tint('M_PaintedMetal', pole), bevel=0.02, colfn=pc)
    hc = lambda co, n: with_a(mix(shade(head, -0.18), shade(head, 0.12), clamp(n.z * 0.4 + 0.5 + n.y * 0.2)), 1.0)
    tbox(mb, Matrix.Translation((hx, 0.0, 3.72)), (0.46, 0.34, 1.14), 'M_Paint', head, bevel=0.15, segs=3, colfn=hc)
    tbox(mb, Matrix.Translation((hx, -0.08, 3.72)), (0.64, 0.06, 1.3), 'M_Paint', shade(head, -0.06), bevel=0.05, segs=2, colfn=hc)   # backplate
    for k in range(3):
        z = 4.06 - k * 0.34
        # rounded visor hood around the top of each lamp
        for a0 in range(8):
            a = a0 / 8 * math.pi; b = (a0 + 1) / 8 * math.pi
            p1 = (hx + math.cos(a) * 0.155, 0.16, z + math.sin(a) * 0.155); p2 = (hx + math.cos(b) * 0.155, 0.16, z + math.sin(b) * 0.155)
            p3 = (p2[0], 0.33, p2[2] - 0.02); p4 = (p1[0], 0.33, p1[2] - 0.02)
            m = (a + b) / 2
            mb.face([p1, p2, p3, p4], 'M_Paint', shade(head, -0.2), out=(math.cos(m), 0, math.sin(m)))
            mb.face([p4, p3, p2, p1], 'M_Paint', shade(head, -0.4), out=(-math.cos(m), 0, -math.sin(m)))
    # pedestrian push-button box on the pole
    tbox(mb, Matrix.Translation((0, 0.11, 1.15)), (0.17, 0.12, 0.24), 'M_Paint', head, bevel=0.04, segs=2, colfn=hc)
    mb.cyl((0, 0.17, 1.15), 0.035, 0.02, 'M_Paint', C('#F6F1E6'), n=10, rot=Matrix.Rotation(-math.pi / 2, 4, 'X'))
    root = mb.obj('traffic_light')
    for i, (nm, c) in enumerate((('Lamp_R', '#3A1F1F'), ('Lamp_Y', '#3A341C'), ('Lamp_G', '#1E3324'))):
        lm = MB()
        lm.sphere((0, 0, 0), 0.12, 'M_CarLight', hexc(c), subdiv=2, scale=(1, 0.45, 1))
        o = lm.obj(nm, root); o.location = (hx, 0.17, 4.06 - i * 0.34)
    return root


BUILD = {'traffic_light': traffic_light, # boats now come from make_boats.py
         'bench': bench, 'furn_garden_bench': furn_garden_bench, 'sidney_lamp': sidney_lamp, 'sidney_lamp_basket': sidney_lamp_basket,
         'bin': bin, 'a_board': a_board, 'mailbox_post': mailbox_post, 'bollard': bollard}

if __name__ == '__main__':
    reset()
    args = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    prev = None
    if '--preview' in args: prev = args[args.index('--preview') + 1]; args = args[:args.index('--preview')]
    objs = []
    for name, fn in BUILD.items():
        if args and name not in args: continue
        clear_scene() if prev is None else None
        o = fn()
        if prev is None: export([o], PROPS + name + '.fbx'); print('exported', name)
        else: objs.append(o)
    if prev:
        from render_lib import render
        render(prev, objs, w=2200, h=700, elev=0.25, side=0.35, lens=50, dist=1.0, samples=20, yd=1.0, sun_az=200, ground=False)
