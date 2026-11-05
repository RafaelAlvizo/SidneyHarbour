"""Morning Tide Coffee House: the room and its furniture, in the storybook kit's style (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_cafe_furniture.py -- <repo root> [id ...] [--preview <dir>]

Everything the approved concept shows that the design team did not deliver as a Meshy model (CoffeeShop1/3/4.png):
the room shell (plank floor, walnut wainscot and the panelled wall behind the counter, cream plaster, a beamed ceiling
with recessed lights, the front wall with the door and two windows that line up with the facade's display windows),
the coffee counter, the curved glass pastry case and its pastries, bentwood chairs, cream tub armchairs, the caramel
leather sofa, round and square tables, the coffee table, brass dome pendants and wall sconces, picture frames, the
arched menu board, potted plants, a wall shelf, the street-side rattan bistro set, the terracotta planters, the
chalkboard A-frame and the glass cloche for the cookie stand.

Conventions as the building kit (bldkit): Blender Z up, metres, the front of each piece faces +Y (Unity +Z), the pivot
is the centre of its footprint on the floor (wall pieces: the centre of their back on the wall, ceiling pieces: the
ceiling point), colours live in the vertex colours, material names map onto the shared Unity materials.  Two materials
are the coffee shop's own (Assets/Sidney/CoffeeShop/Materials): M_CafeGlow, lamps that are lit day and night, and
M_CafeChalk, the dark boards the game mounts its lettering on.
Writes Assets/Sidney/CoffeeShop/Models/<id>.fbx and cafe_furniture.json (sizes, seat heights, sit points).
"""
import sys, os, math, random, json
sys.path.insert(0, os.path.dirname(__file__))
from bldkit import *

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
PREVIEW = None
if '--preview' in ARGS:
    i = ARGS.index('--preview'); PREVIEW = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]
ROOT = ARGS[0]
ONLY = ARGS[1:]
OUT = os.path.join(ROOT, 'Assets/Sidney/CoffeeShop/Models')

WALNUT = wood('#5E3A22'); WALNUT_D = wood('#46291A'); WALNUT_L = wood('#7A4D2E'); HONEY = wood('#B07A45')
CREAM = hexc('#F1E4CC'); CREAM_UP = hexc('#EFE2CB')
CARAMEL = hexc('#A8602F')
BRASS = hexc('#D2A04A')
IRON = hexc('#2E2925')
CERAMIC = hexc('#F6F0E4')
GLOWC = hexc('#FFE3B0')


def Rx(a):
    return Matrix.Rotation(a, 4, 'X')


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


def picture(kb, x0, x1, z0, z1, y, mat):
    """A textured quad facing +Y (UV 0..1, u to the viewer's right): paintings, the menu, the chalkboard."""
    kb.face([(x0, y, z0), (x0, y, z1), (x1, y, z1), (x1, y, z0)], mat, (1, 1, 1, 1), uvs=[(1, 0), (1, 1), (0, 1), (0, 0)] if PIC_FLIP else [(0, 0), (0, 1), (1, 1), (1, 0)], out=(0, 1, 0))


PIC_FLIP = True             # Blender x is Unity x, and the viewer of a +Y face has +x on their left


def ring(kb, c, r, z, rr, mat, col, n=16, a0=0.0, a1=2 * math.pi, axis='z'):
    """A rod bent round a circle (a hoop) or an arc of one."""
    pts = []
    for k in range(n + 1):
        a = a0 + (a1 - a0) * k / n
        if axis == 'z':
            pts.append((c[0] + math.cos(a) * r, c[1] + math.sin(a) * r, z))
        else:       # an arc standing in the x/z plane at y = c[1]
            pts.append((c[0] + math.cos(a) * r[0], c[1], z + math.sin(a) * r[1]))
    for a, b in zip(pts[:-1], pts[1:]):
        kb.rod(a, b, rr, mat, col, n=6)


def torus(kb, c, R, r, mat, col, nu=16, nv=8, colfn=None, half=None):
    """A ring doughnut lying flat (its own faces; colfn(theta, phi) can colour the glaze)."""
    def P(u, v):
        return (c[0] + (R + r * math.cos(v)) * math.cos(u), c[1] + (R + r * math.cos(v)) * math.sin(u), c[2] + r * math.sin(v))
    for i in range(nu):
        for j in range(nv):
            u0 = 2 * math.pi * i / nu; u1 = 2 * math.pi * (i + 1) / nu
            v0 = 2 * math.pi * j / nv; v1 = 2 * math.pi * (j + 1) / nv
            vm = (v0 + v1) / 2
            cc = colfn(vm) if colfn else col
            out = (math.cos((u0 + u1) / 2) * math.cos(vm), math.sin((u0 + u1) / 2) * math.cos(vm), math.sin(vm))
            kb.face([P(u0, v0), P(u1, v0), P(u1, v1), P(u0, v1)], mat, cc, smooth=True, out=out)


# ====================================================================== seating
def chair():
    """Bentwood cafe chair: walnut hoops and legs, a cream cushion (seat top 0.50)."""
    kb = KB()
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rod((sx * 0.175, sy * 0.175, 0.0), (sx * 0.15, sy * 0.15, 0.44), 0.019, 'M_Wood', WALNUT, n=8)
    ring(kb, (0, 0), 0.165, 0.2, 0.012, 'M_Wood', WALNUT, n=20)
    kb.rcyl((0, 0, 0.43), 0.215, 0.035, 'M_Wood', WALNUT, n=24)
    kb.rcyl((0, 0.01, 0.462), 0.2, 0.04, 'M_Upholstery', CREAM_UP, n=24)
    kb.sphere((0, 0.01, 0.497), 0.19, 'M_Upholstery', CREAM_UP, subdiv=2, scale=(1, 1, 0.06))
    # the back: two uprights rising from the back legs into a hoop, a smaller hoop inside, leaning back a little
    with kb.at(T(0, -0.17, 0.44) @ Rx(-0.12)):
        ring(kb, (0, 0), (0.17, 0.42), 0.0, 0.02, 'M_Wood', WALNUT, n=14, a0=0, a1=math.pi, axis='x')
        ring(kb, (0, 0), (0.1, 0.27), 0.04, 0.013, 'M_Wood', WALNUT, n=12, a0=0, a1=math.pi, axis='x')
        kb.rod((-0.1, 0, 0.04), (0.1, 0, 0.04), 0.013, 'M_Wood', WALNUT, n=6)
    o = kb.obj('cafe_chair')
    return o, dict(seat_top=0.5, sit=[[0, 0.02]])


def armchair():
    """Cream tub armchair on tapered walnut legs (seat top 0.47)."""
    kb = KB()
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.22, sy * 0.2, 0.0), 0.016, 0.17, 'M_Wood', WALNUT, n=8, r2=0.026)
    kb.rbox((0, 0, 0.27), (0.64, 0.6, 0.22), 'M_Upholstery', CREAM_UP, r=0.08, segs=3)
    kb.rbox((0, 0.04, 0.42), (0.5, 0.48, 0.12), 'M_Upholstery', shade(CREAM_UP, 0.03), r=0.05, segs=3)
    # the tub: padded segments round the back and the arms, highest at the back
    n = 13
    for k in range(n):
        a = math.radians(-20 + 220 * k / (n - 1)) + math.pi       # from the right arm round the back to the left arm
        x, y = math.cos(a) * 0.29, math.sin(a) * 0.27 - 0.01
        back = max(0.0, -math.sin(a))                              # 1 at the middle of the back
        h = 0.34 + 0.26 * back ** 0.7
        kb.rbox((x, y, 0.36 + h / 2), (0.14, 0.13, h), 'M_Upholstery', shade(CREAM_UP, -0.02 + 0.03 * back), r=0.06, segs=2, rot=a + math.pi / 2)
    kb.rbox((0, -0.2, 0.62), (0.44, 0.1, 0.32), 'M_Upholstery', shade(CREAM_UP, 0.02), r=0.05, segs=2)
    o = kb.obj('cafe_armchair')
    return o, dict(seat_top=0.47, sit=[[0, 0.05]])


def sofa():
    """Caramel leather sofa, rolled arms, cream and amber cushions, a knitted throw over the right arm (seat 0.48)."""
    kb = KB()
    L = 2.1
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * (L / 2 - 0.12), sy * 0.3, 0.0), 0.022, 0.1, 'M_Wood', WALNUT_D, n=8, r2=0.03)
    kb.rbox((0, 0, 0.24), (L, 0.82, 0.28), 'M_Upholstery', CARAMEL, r=0.07, segs=2)
    kb.rbox((0, -0.33, 0.6), (L, 0.18, 0.6), 'M_Upholstery', shade(CARAMEL, -0.06), r=0.07, segs=2)
    for sx in (-1, 1):
        kb.rbox((sx * 0.45, 0.06, 0.42), (0.88, 0.64, 0.14), 'M_Upholstery', shade(CARAMEL, 0.04), r=0.06, segs=3)
        with kb.at(T(sx * 0.45, -0.22, 0.72) @ Rx(-0.2)):
            kb.rbox((0, 0, 0), (0.86, 0.18, 0.4), 'M_Upholstery', shade(CARAMEL, 0.02), r=0.07, segs=3)
        # rolled arms
        kb.rbox((sx * (L / 2 - 0.1), 0, 0.42), (0.2, 0.82, 0.36), 'M_Upholstery', shade(CARAMEL, -0.03), r=0.06, segs=2)
        kb.rcyl((sx * (L / 2 - 0.1), -0.41, 0.62), 0.13, 0.82, 'M_Upholstery', CARAMEL, n=14, axis='y')
    # tufting buttons on the back
    for k in range(6):
        for j in range(2):
            kb.sphere((-0.8 + k * 0.32, -0.32, 0.6 + j * 0.16), 0.018, 'M_Upholstery', shade(CARAMEL, -0.25), subdiv=1)
    # cushions: two cream, one amber, leaning on the back and the arm
    for (x, col, rz) in ((-0.68, hexc('#F3E7D3'), 0.25), (-0.32, hexc('#C9772F'), -0.1), (0.62, hexc('#F3E7D3'), -0.3)):
        with kb.at(T(x, -0.12, 0.66) @ Rz(rz) @ Rx(-0.35)):
            kb.rbox((0, 0, 0), (0.4, 0.13, 0.36), 'M_Upholstery', col, r=0.06, segs=3)
    # the knitted throw over the right arm and the seat edge
    throw = hexc('#F2E6D2')
    kb.rbox((L / 2 - 0.1, 0.02, 0.78), (0.3, 0.6, 0.05), 'M_Rug', throw, r=0.02, segs=1)
    kb.rbox((L / 2 + 0.02, 0.02, 0.55), (0.05, 0.6, 0.48), 'M_Rug', throw, r=0.02, segs=1)
    kb.rbox((L / 2 - 0.3, 0.02, 0.5), (0.36, 0.6, 0.05), 'M_Rug', shade(throw, -0.03), r=0.02, segs=1)
    o = kb.obj('cafe_sofa')
    return o, dict(seat_top=0.48, sit=[[-0.45, 0.08], [0.4, 0.08]])


def bistro_chair():
    """Rattan bistro chair for the street: honey bamboo frame, woven seat and rounded back (seat 0.47)."""
    kb = KB()
    frame = wood('#B98450'); weave = hexc('#D9B27A')
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rod((sx * 0.19, sy * 0.19, 0.0), (sx * 0.18, sy * 0.18, 0.44), 0.02, 'M_Wood', frame, n=8)
    ring(kb, (0, 0), 0.2, 0.18, 0.012, 'M_Wood', frame, n=20)
    kb.rbox((0, 0, 0.45), (0.44, 0.42, 0.05), 'M_Wicker', weave, r=0.02, segs=1)
    kb.rbox((0, 0.01, 0.48), (0.4, 0.38, 0.03), 'M_Upholstery', hexc('#F4E9D6'), r=0.01, segs=1)
    with kb.at(T(0, -0.19, 0.46) @ Rx(-0.15)):
        ring(kb, (0, 0), (0.2, 0.44), 0.0, 0.02, 'M_Wood', frame, n=14, a0=0, a1=math.pi, axis='x')
        for k in range(7):
            x = -0.15 + k * 0.05
            h = math.sqrt(max(0, 1 - (x / 0.2) ** 2)) * 0.42
            kb.fbox((x, 0, h / 2 + 0.02), (0.035, 0.012, h), 'M_Wicker', weave)
    o = kb.obj('cafe_bistro_chair')
    return o, dict(seat_top=0.49, sit=[[0, 0.02]])


# ====================================================================== tables
def table_round():
    kb = KB()
    kb.rcyl((0, 0, 0.0), 0.25, 0.03, 'M_PaintedMetal', IRON, n=20)
    kb.sphere((0, 0, 0.03), 0.18, 'M_PaintedMetal', IRON, subdiv=2, scale=(1, 1, 0.22))
    kb.rcyl((0, 0, 0.05), 0.032, 0.66, 'M_PaintedMetal', IRON, n=10)
    kb.rcyl((0, 0, 0.66), 0.09, 0.04, 'M_PaintedMetal', IRON, n=12)
    kb.rcyl((0, 0, 0.7), 0.41, 0.045, 'M_Wood', HONEY, n=32)
    kb.rcyl((0, 0, 0.69), 0.4, 0.015, 'M_Wood', shade(HONEY, -0.2), n=32)
    o = kb.obj('cafe_table_round')
    return o, dict(top=0.745)


def table_square():
    kb = KB()
    kb.rbox((0, 0, 0.015), (0.5, 0.5, 0.03), 'M_PaintedMetal', IRON, r=0.01, segs=1)
    kb.rcyl((0, 0, 0.03), 0.032, 0.66, 'M_PaintedMetal', IRON, n=10)
    kb.rbox((0, 0, 0.7), (0.32, 0.32, 0.03), 'M_PaintedMetal', IRON, r=0.01, segs=1)
    kb.rbox((0, 0, 0.7225), (0.74, 0.74, 0.045), 'M_Wood', HONEY, r=0.015, segs=2)
    o = kb.obj('cafe_table_square')
    return o, dict(top=0.745)


def coffee_table():
    kb = KB()
    for k in range(3):
        a = k * 2 * math.pi / 3 + 0.5
        kb.rod((math.cos(a) * 0.3, math.sin(a) * 0.3, 0.0), (math.cos(a) * 0.26, math.sin(a) * 0.26, 0.41), 0.022, 'M_Wood', WALNUT, n=8)
    kb.rcyl((0, 0, 0.13), 0.33, 0.025, 'M_Wood', WALNUT, n=28)
    kb.rcyl((0, 0, 0.405), 0.43, 0.045, 'M_Wood', WALNUT_L, n=32)
    o = kb.obj('cafe_coffee_table')
    return o, dict(top=0.45)


def bistro_table():
    kb = KB()
    for k in range(3):
        a = k * 2 * math.pi / 3
        kb.rod((0, 0, 0.1), (math.cos(a) * 0.24, math.sin(a) * 0.24, 0.0), 0.016, 'M_PaintedMetal', IRON, n=6)
    kb.rcyl((0, 0, 0.0), 0.03, 0.7, 'M_PaintedMetal', IRON, n=10)
    kb.rcyl((0, 0, 0.7), 0.335, 0.035, 'M_Stone', through('M_Stone', '#EFE8DC'), n=28)
    kb.rcyl((0, 0, 0.69), 0.34, 0.012, 'M_Metal', BRASS, n=28)
    o = kb.obj('cafe_bistro_table')
    return o, dict(top=0.735)


# ====================================================================== the counter and the pastry case
def counter():
    """The coffee bar: a panelled walnut front, a honey-oak top (1.05 m), shelves of cups on the barista's side,
    stacks of cups, jars, syrups, a register and a little bell on top."""
    rng = random.Random(4)
    kb = KB()
    L, D, Hh = 4.0, 0.7, 1.05
    kb.rbox((0, 0, 0.06), (L - 0.06, D - 0.1, 0.12), 'M_Wood', WALNUT_D, r=0.02, segs=1)                     # toe kick
    kb.rbox((0, 0, 0.54), (L, D, 0.9), 'M_Wood', WALNUT, r=0.03, segs=1)
    n = 5
    pw = (L - 0.3) / n
    for k in range(n):
        x = -L / 2 + 0.15 + (k + 0.5) * pw
        kb.rbox((x, D / 2 + 0.01, 0.56), (pw - 0.16, 0.04, 0.62), 'M_Wood', WALNUT_L, r=0.02, segs=1)
        kb.rbox((x, D / 2 + 0.025, 0.56), (pw - 0.32, 0.03, 0.46), 'M_Wood', shade(WALNUT_L, -0.06), r=0.02, segs=1)
    kb.rbox((0, D / 2 + 0.02, 0.96), (L, 0.06, 0.06), 'M_Wood', WALNUT_D, r=0.02, segs=1)                        # top moulding
    kb.rbox((0, 0.02, Hh - 0.03), (L + 0.08, D + 0.12, 0.06), 'M_Wood', HONEY, r=0.02, segs=2)
    # the barista's side: two shelves of cups and jars
    for z in (0.35, 0.68):
        kb.rbox((0, -D / 2 - 0.0, z), (L - 0.2, 0.04, 0.03), 'M_Wood', WALNUT_L, r=0.01, segs=1)
        for x in [-L / 2 + 0.3 + k * 0.22 for k in range(17)]:
            if rng.random() < 0.25: continue
            if rng.random() < 0.6:
                for j in range(rng.randint(1, 3)):
                    kb.rcyl((x, -D / 2 + 0.12, z + 0.015 + j * 0.075), 0.04, 0.07, 'M_Ceramic', CERAMIC, n=10, r2=0.048)
            else:
                kb.rcyl((x, -D / 2 + 0.12, z + 0.015), 0.055, 0.17, 'M_GlassClear', (1, 1, 1, 1), n=10)
                kb.rcyl((x, -D / 2 + 0.12, z + 0.02), 0.05, 0.12, 'M_Paint', hexc(rng.choice(['#5A3420', '#7A4A2B', '#C99A5E'])), n=10)
    # on top: cup stacks at the machine's end, a tip jar, syrups, a little bell, the register (the ordering point) at the
    # other end (x < 0: the end nearest the pastry case once the room is laid out)
    top = Hh
    for (x, k) in ((1.88, 4), (1.75, 3), (1.62, 4)):
        for j in range(k):
            kb.rcyl((x, -0.12, top + j * 0.072), 0.04, 0.07, 'M_Ceramic', CERAMIC, n=12, r2=0.047)
    for (x, c) in ((-1.05, '#8C3A2A'), (-1.13, '#C98A2E'), (-1.21, '#3E6B3A'), (-1.29, '#7A2F4F')):
        kb.rcyl((x, -0.2, top), 0.032, 0.2, 'M_Paint', hexc(c), n=10)
        kb.rcyl((x, -0.2, top + 0.2), 0.012, 0.06, 'M_Paint', hexc('#2B2B2B'), n=6)
        kb.rcyl((x, -0.2, top + 0.26), 0.022, 0.02, 'M_Metal', hexc('#C9CCD1'), n=8)
    kb.rcyl((-0.95, 0.15, top), 0.06, 0.13, 'M_GlassClear', (1, 1, 1, 1), n=12)
    for j in range(5):
        kb.rcyl((-0.95 + rng.uniform(-0.03, 0.03), 0.15 + rng.uniform(-0.03, 0.03), top + 0.01 + j * 0.012), 0.012, 0.004, 'M_Metal', BRASS, n=8)
    # register
    rx = -1.62
    kb.rbox((rx, -0.05, top + 0.06), (0.36, 0.34, 0.12), 'M_Paint', hexc('#3A2A20'), r=0.02, segs=1)
    with kb.at(T(rx, 0.02, top + 0.14) @ Rx(0.5)):
        kb.rbox((0, 0, 0), (0.3, 0.18, 0.06), 'M_Paint', hexc('#4A3528'), r=0.02, segs=1)
        for i in range(3):
            for j in range(3):
                kb.rbox((-0.08 + i * 0.08, -0.04 + j * 0.045, 0.035), (0.05, 0.03, 0.015), 'M_Paint', CERAMIC, r=0.005, segs=1)
    kb.rbox((rx, -0.17, top + 0.24), (0.26, 0.04, 0.16), 'M_Paint', hexc('#2B2522'), r=0.02, segs=1)
    kb.rbox((rx, -0.145, top + 0.24), (0.2, 0.01, 0.1), 'M_CafeGlow', hexc('#CFE7C8'), r=0.002, segs=1)
    kb.rcyl((rx + 0.32, 0.18, top), 0.05, 0.015, 'M_Metal', BRASS, n=12)
    kb.sphere((rx + 0.32, 0.18, top + 0.04), 0.04, 'M_Metal', BRASS, subdiv=2, scale=(1, 1, 0.8))
    o = kb.obj('cafe_counter')
    return o, dict(L=L, D=D, top=Hh, register=[rx, -0.05])


def croissant(kb, c, s=1.0, rot=0.0):
    col = hexc('#D9953F')
    with kb.at(T(c) @ Rz(rot)):
        for k in range(5):
            a = math.radians(-60 + 30 * k)
            r = (0.03 if k in (0, 4) else 0.04 if k in (1, 3) else 0.046) * s
            kb.sphere((math.sin(a) * 0.07 * s, math.cos(a) * 0.035 * s - 0.03 * s, r * 0.8), r, 'M_Paint', shade(col, 0.04 * (k % 2)), subdiv=2, scale=(1.05, 1.0, 0.85))


def donut(kb, c, glaze):
    dough = hexc('#D9A05B'); g = hexc(glaze)
    torus(kb, (c[0], c[1], c[2] + 0.022), 0.04, 0.022, 'M_Paint', dough, nu=14, nv=8, colfn=lambda v: g if math.sin(v) > -0.1 else dough)
    rng = random.Random(int(c[0] * 1000 + c[1] * 100))
    for k in range(6):
        a = rng.uniform(0, 6.28)
        kb.fbox((c[0] + math.cos(a) * 0.04, c[1] + math.sin(a) * 0.04, c[2] + 0.045), (0.012, 0.004, 0.004),
                'M_Paint', hexc(rng.choice(['#FFFFFF', '#F7D046', '#7FC8E8', '#F2849E'])), rot=rng.uniform(0, 3))


def cupcake(kb, c, liner, frost, top='#D8402F'):
    kb.rcyl(c, 0.032, 0.045, 'M_Paint', hexc(liner), n=12, r2=0.04)
    kb.sphere((c[0], c[1], c[2] + 0.06), 0.042, 'M_Paint', hexc(frost), subdiv=2, scale=(1, 1, 0.75))
    kb.sphere((c[0], c[1], c[2] + 0.09), 0.026, 'M_Paint', shade(hexc(frost), 0.04), subdiv=2, scale=(1, 1, 0.8))
    kb.sphere((c[0], c[1], c[2] + 0.115), 0.013, 'M_Paint', hexc(top), subdiv=1)


def tart(kb, c):
    kb.rcyl(c, 0.05, 0.025, 'M_Paint', hexc('#D9A05B'), n=14)
    kb.rcyl((c[0], c[1], c[2] + 0.02), 0.043, 0.01, 'M_Paint', hexc('#F4E3B0'), n=14)
    for k in range(5):
        a = k * 1.26
        kb.sphere((c[0] + math.cos(a) * 0.022, c[1] + math.sin(a) * 0.022, c[2] + 0.034), 0.012, 'M_Paint', hexc(['#D8402F', '#3B3B8E', '#F29A2E'][k % 3]), subdiv=1)


def cake_slice(kb, c, rot):
    with kb.at(T(c) @ Rz(rot)):
        for (z0, h, col) in ((0, 0.025, '#5A3420'), (0.025, 0.012, '#F3E6D0'), (0.037, 0.025, '#5A3420'), (0.062, 0.012, '#3E2418')):
            kb.prism([(0, 0, z0), (0.09, -0.035, z0), (0.09, 0.035, z0)], (0, 0, h), 'M_Paint', hexc(col))


def pastry_case():
    """The curved glass display: a panelled walnut cabinet, glass over two lit shelves of croissants, doughnuts,
    cupcakes, fruit tarts and cake slices (the Meshy muffins go on the upper shelf in the game)."""
    kb = KB()
    L, D = 2.8, 0.76
    base = 0.92
    kb.rbox((0, 0, 0.06), (L - 0.06, D - 0.1, 0.12), 'M_Wood', WALNUT_D, r=0.02, segs=1)
    kb.rbox((0, 0, base / 2 + 0.05), (L, D, base - 0.1), 'M_Wood', WALNUT, r=0.03, segs=1)
    for k in range(3):
        x = -L / 2 + (k + 0.5) * L / 3
        kb.rbox((x, D / 2 + 0.01, 0.5), (L / 3 - 0.18, 0.04, 0.56), 'M_Wood', WALNUT_L, r=0.02, segs=1)
        kb.rbox((x, D / 2 + 0.025, 0.5), (L / 3 - 0.34, 0.03, 0.4), 'M_Wood', shade(WALNUT_L, -0.06), r=0.02, segs=1)
    kb.rbox((0, 0.02, base), (L + 0.06, D + 0.08, 0.05), 'M_Wood', HONEY, r=0.02, segs=1)
    # the case: cream floor, walnut end frames, curved front glass, flat top glass, a lit strip under the top
    top = 1.42; fy0, fy1 = D / 2 - 0.02, 0.0
    kb.rbox((0, 0, base + 0.035), (L - 0.12, D - 0.06, 0.02), 'M_Paint', hexc('#F4ECDC'), r=0.005, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (L / 2 - 0.04), 0, (base + top) / 2 + 0.02), (0.06, D - 0.02, top - base), 'M_Wood', WALNUT, r=0.015, segs=1)
    kb.rbox((0, -D / 2 + 0.04, (base + top) / 2 + 0.02), (L - 0.1, 0.05, top - base), 'M_Wood', WALNUT_D, r=0.01, segs=1)   # back doors
    kb.rbox((0, -D / 2 + 0.17, top + 0.02), (L - 0.06, 0.3, 0.04), 'M_Wood', WALNUT, r=0.01, segs=1)
    n = 8
    pts = []
    for k in range(n + 1):
        a = math.pi / 2 * k / n
        pts.append((fy1 + (fy0 - fy1) * math.cos(a), base + 0.05 + (top - base - 0.05) * math.sin(a)))
    for (y0, z0), (y1, z1) in zip(pts[:-1], pts[1:]):
        kb.face([(-L / 2 + 0.07, y0, z0), (L / 2 - 0.07, y0, z0), (L / 2 - 0.07, y1, z1), (-L / 2 + 0.07, y1, z1)], 'M_GlassClear', (1, 1, 1, 1), out=(0, 1, 1))
    kb.face([(-L / 2 + 0.07, fy1, top), (L / 2 - 0.07, fy1, top), (L / 2 - 0.07, -D / 2 + 0.02, top), (-L / 2 + 0.07, -D / 2 + 0.02, top)], 'M_GlassClear', (1, 1, 1, 1), out=(0, 0, 1))
    kb.rbox((0, fy0 - 0.005, base + 0.06), (L - 0.1, 0.03, 0.03), 'M_Metal', BRASS, r=0.01, segs=1)
    kb.rbox((0, -0.18, top - 0.03), (L - 0.2, 0.05, 0.015), 'M_CafeGlow', GLOWC, r=0.005, segs=1)
    # the glass shelf
    sz = 1.17
    kb.rbox((0, -0.12, sz), (L - 0.14, 0.44, 0.012), 'M_GlassClear', (1, 1, 1, 1), r=0.003, segs=1)
    for sx in (-1, 1):
        kb.rod((sx * (L / 2 - 0.12), -0.12, base + 0.05), (sx * (L / 2 - 0.12), -0.12, sz), 0.01, 'M_Metal', BRASS, n=6)
    # the lower shelf: croissants, doughnuts, cupcakes, tarts, cake slices on white trays
    fz = base + 0.045
    trays = [(-1.0, 'croissant'), (-0.35, 'donut'), (0.3, 'cupcake'), (0.95, 'tart')]
    for (x, kind) in trays:
        kb.rbox((x, 0.02, fz + 0.005), (0.56, 0.42, 0.012), 'M_Ceramic', CERAMIC, r=0.004, segs=1)
        for i in range(3):
            for j in range(2):
                p = (x - 0.17 + i * 0.17, -0.07 + j * 0.17, fz + 0.012)
                if kind == 'croissant': croissant(kb, p, 0.95, 0.4 * (i - 1))
                elif kind == 'donut': donut(kb, p, ['#F2A0B5', '#5A3420', '#F7EBD8'][(i + j) % 3])
                elif kind == 'cupcake': cupcake(kb, p, ['#F2C1CF', '#F7E2B8'][(i + j) % 2], ['#FBEFF2', '#F2B5C8', '#F6E2B3'][(i + 2 * j) % 3])
                else: tart(kb, p)
    # the upper shelf: cake slices on the left (the game puts the Meshy muffins on the right)
    for k in range(4):
        cake_slice(kb, (-1.15 + k * 0.2, -0.12, sz + 0.008), 0.3 + k * 0.4)
    o = kb.obj('cafe_pastry_case')
    return o, dict(L=L, D=D, top=top, shelf=[sz + 0.008, -0.12], floor=fz)


def cloche():
    """The glass dome over the cookie stand."""
    kb = KB()
    kb.sphere((0, 0, 0), 0.14, 'M_GlassClear', (1, 1, 1, 1), subdiv=3, scale=(1, 1, 1.05))
    kb.sphere((0, 0, 0.16), 0.025, 'M_GlassClear', (1, 1, 1, 1), subdiv=2)
    kb.rcyl((0, 0, 0.142), 0.02, 0.02, 'M_GlassClear', (1, 1, 1, 1), n=10)
    o = kb.obj('cafe_cloche')
    # keep only the top half of the sphere (the dome sits on the plate)
    import bmesh as _bm
    bm = _bm.new(); bm.from_mesh(o.data)
    dead = [f for f in bm.faces if f.calc_center_median().z < -0.005]
    _bm.ops.delete(bm, geom=dead, context='FACES')
    bm.to_mesh(o.data); bm.free()
    return o, dict()


# ====================================================================== lights and walls
def pendant():
    """Brass dome pendant (pivot: the ceiling point; it hangs 1.05 m).  A lit diffuser closes the shade."""
    kb = KB()
    kb.rcyl((0, 0, -0.03), 0.07, 0.03, 'M_Metal', BRASS, n=14)
    kb.rod((0, 0, -0.03), (0, 0, -0.82), 0.008, 'M_PaintedMetal', IRON, n=5)
    kb.rcyl((0, 0, -0.86), 0.025, 0.06, 'M_Metal', BRASS, n=10)
    kb.rcyl((0, 0, -1.05), 0.27, 0.2, 'M_Metal', BRASS, n=28, r2=0.07, caps=False)
    kb.rcyl((0, 0, -0.87), 0.07, 0.03, 'M_Metal', BRASS, n=16)
    kb.rcyl((0, 0, -1.06), 0.275, 0.02, 'M_Metal', shade(BRASS, -0.1), n=28)
    kb.rcyl((0, 0, -1.045), 0.255, 0.006, 'M_CafeGlow', GLOWC, n=28)
    kb.sphere((0, 0, -1.0), 0.07, 'M_CafeGlow', GLOWC, subdiv=2)
    o = kb.obj('cafe_pendant')
    return o, dict(drop=1.06)


def sconce():
    """Brass wall sconce with a glowing glass lantern (pivot on the wall, faces +Y)."""
    kb = KB()
    kb.rcyl((0, 0.0, 0.0), 0.07, 0.02, 'M_Metal', BRASS, n=14, axis='y')
    kb.rod((0, 0.02, 0.0), (0, 0.14, 0.05), 0.012, 'M_Metal', BRASS, n=6)
    kb.rod((0, 0.14, 0.05), (0, 0.17, 0.08), 0.012, 'M_Metal', BRASS, n=6)
    kb.rcyl((0, 0.17, 0.08), 0.05, 0.02, 'M_Metal', BRASS, n=10)
    kb.rbox((0, 0.17, 0.17), (0.1, 0.1, 0.16), 'M_CafeGlow', GLOWC, r=0.02, segs=1)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rod((sx * 0.055, 0.17 + sy * 0.055, 0.09), (sx * 0.055, 0.17 + sy * 0.055, 0.25), 0.006, 'M_Metal', BRASS, n=4)
    kb.prism([(-0.07, 0.1, 0.25), (0.07, 0.1, 0.25), (0.07, 0.24, 0.25), (-0.07, 0.24, 0.25)], (0, 0, 0.02), 'M_Metal', BRASS)
    kb.prism([(-0.06, 0.11, 0.27), (0.06, 0.11, 0.27), (0, 0.17, 0.34)], (0, 0.12, 0), 'M_Metal', BRASS)
    o = kb.obj('cafe_sconce')
    return o, dict(light=[0, 0.17, 0.17])


def frame():
    """A picture frame (0.72 x 0.92, walnut with a gold lip); the game hangs the painting in it at y 0.035."""
    kb = KB()
    w, h, t = 0.72, 0.92, 0.07
    for (x, z, sw, sh) in ((0, h / 2 - t / 2, w, t), (0, -h / 2 + t / 2, w, t), (-w / 2 + t / 2, 0, t, h), (w / 2 - t / 2, 0, t, h)):
        kb.rbox((x, 0.025, z), (sw, 0.05, sh), 'M_Wood', WALNUT, r=0.015, segs=1)
    for (x, z, sw, sh) in ((0, h / 2 - t - 0.008, w - 2 * t, 0.016), (0, -h / 2 + t + 0.008, w - 2 * t, 0.016), (-w / 2 + t + 0.008, 0, 0.016, h - 2 * t), (w / 2 - t - 0.008, 0, 0.016, h - 2 * t)):
        kb.rbox((x, 0.035, z), (sw, 0.02, sh), 'M_Metal', BRASS, r=0.005, segs=1)
    kb.fbox((0, 0.01, 0), (w - 0.06, 0.02, h - 0.06), 'M_Paint', hexc('#3B2418'))
    picture(kb, -w / 2 + t, w / 2 - t, -h / 2 + t, h / 2 - t, 0.0205, 'M_CafePainting')
    o = kb.obj('cafe_frame')
    return o, dict(w=w - 2 * t - 0.03, h=h - 2 * t - 0.03, y=0.036)


def menu_board():
    """The arched menu board over the counter: walnut frame, gold bead, a dark board (the game mounts the menu on it),
    a gold cup in the arch.  Pivot: the middle of its back on the wall."""
    kb = KB()
    w, h = 2.6, 1.2                      # the rectangle; the arch rises above it in the middle
    aw, ah = 0.8, 0.36
    def outline(grow):
        pts = [(-w / 2 - grow, -h / 2 - grow), (w / 2 + grow, -h / 2 - grow), (w / 2 + grow, h / 2 + grow)]
        pts += [(aw + grow, h / 2 + grow)]
        pts += [(math.cos(math.pi * k / 12) * (aw + grow), h / 2 + grow + math.sin(math.pi * k / 12) * (ah + grow)) for k in range(1, 12)]
        pts += [(-aw - grow, h / 2 + grow), (-w / 2 - grow, h / 2 + grow)]
        return pts
    def slab(grow, y0, dy, mat, col):
        # the outline is not convex (the arch on top): a rectangle and a half-disc
        r = [(-w / 2 - grow, -h / 2 - grow), (w / 2 + grow, -h / 2 - grow), (w / 2 + grow, h / 2 + grow), (-w / 2 - grow, h / 2 + grow)]
        kb.prism([(x, y0, z) for x, z in r], (0, dy, 0), mat, col)
        a = [(math.cos(math.pi * k / 14) * (aw + grow), h / 2 + grow - 0.001 + math.sin(math.pi * k / 14) * (ah + grow)) for k in range(15)]
        kb.prism([(x, y0, z) for x, z in a], (0, dy, 0), mat, col)
    slab(0.12, 0.0, 0.05, 'M_Wood', WALNUT)
    slab(0.04, 0.05, 0.012, 'M_Metal', BRASS)
    slab(0.0, 0.062, 0.006, 'M_CafeChalk', hexc('#2F2A26'))
    picture(kb, -w / 2 + 0.03, w / 2 - 0.03, -h / 2 + 0.03, h / 2 - 0.03, 0.0685, 'M_CafeMenu')
    # the cup
    cz = h / 2 + 0.05; y = 0.07
    kb.rcyl((0, y + 0.03, cz), 0.16, 0.02, 'M_Metal', BRASS, n=18)
    kb.rcyl((0, y + 0.03, cz + 0.02), 0.08, 0.13, 'M_Metal', BRASS, n=16, r2=0.11)
    ring(kb, (0.13, y + 0.03), (0.04, 0.045), cz + 0.09, 0.011, 'M_Metal', BRASS, n=8, a0=-math.pi / 2, a1=math.pi / 2, axis='x')
    for j, sx in enumerate((-0.04, 0.04)):
        prev = None
        for k in range(5):
            p = (sx + math.sin(k * 1.2 + j) * 0.02, y + 0.03, cz + 0.18 + k * 0.035)
            if prev: kb.rod(prev, p, 0.008, 'M_Metal', BRASS, n=4)
            prev = p
    o = kb.obj('cafe_menu_board')
    return o, dict(w=w, h=h, y=0.07)


def plant_tall(seed=3):
    """A fiddle-leaf fig in a cream ceramic pot, about 1.35 m."""
    rng = random.Random(seed)
    kb = KB()
    kb.rcyl((0, 0, 0), 0.15, 0.36, 'M_Ceramic', hexc('#F2EBDD'), n=18, r2=0.2)
    kb.rcyl((0, 0, 0.34), 0.205, 0.04, 'M_Ceramic', hexc('#EAE1D0'), n=18)
    kb.rcyl((0, 0, 0.33), 0.185, 0.04, 'M_Paint', hexc('#4A3324'), n=16)
    kb.rod((0, 0, 0.35), (0.02, 0.01, 1.1), 0.02, 'M_Wood', wood('#6B4A33'), n=6)
    greens = ['#4F8F3E', '#5FA34A', '#3F7A35', '#6BAE52']
    for k in range(22):
        z = 0.55 + 0.75 * (k / 21) ** 0.9
        a = k * 2.4 + rng.uniform(-0.3, 0.3)
        r = 0.08 + 0.18 * (1 - abs(z - 0.95) / 0.5) * rng.uniform(0.8, 1.1)
        p = (math.cos(a) * r, math.sin(a) * r, z)
        kb.rod((0.01, 0.0, z - 0.05), p, 0.006, 'M_Wood', wood('#6B4A33'), n=4)
        with kb.at(T(p) @ Rz(a) @ Ry(-0.5 + rng.uniform(-0.2, 0.2))):
            kb.sphere((0.08, 0, 0), 0.1, 'M_LeafBlob', hexc(rng.choice(greens)), subdiv=2, scale=(1.0, 0.62, 0.12))
    o = kb.obj('cafe_plant_tall')
    return o, dict()


def plant_small(seed=5):
    """A little potted plant for the counter and the shelves (~0.4 m)."""
    rng = random.Random(seed)
    kb = KB()
    kb.rcyl((0, 0, 0), 0.075, 0.13, 'M_Ceramic', hexc('#F2EBDD'), n=14, r2=0.09)
    kb.rcyl((0, 0, 0.12), 0.085, 0.02, 'M_Paint', hexc('#4A3324'), n=12)
    for k in range(11):
        a = k * 2.4; t = rng.uniform(0.3, 1.0)
        tip = (math.cos(a) * 0.12 * t, math.sin(a) * 0.12 * t, 0.16 + 0.2 * (1 - t * 0.5))
        kb.rod((0, 0, 0.13), tip, 0.004, 'M_Wood', wood('#5E7A3A'), n=4)
        with kb.at(T(tip) @ Rz(a) @ Ry(-0.7)):
            kb.sphere((0.04, 0, 0), 0.05, 'M_LeafBlob', hexc(rng.choice(['#4F8F3E', '#5FA34A', '#6BAE52'])), subdiv=2, scale=(1.0, 0.55, 0.12))
    o = kb.obj('cafe_plant_small')
    return o, dict()


def planter():
    """The terracotta planter by the door (the Meshy hydrangea stands in it in the game); rim at 0.56 m."""
    kb = KB()
    terra = hexc('#C9773F')
    kb.rcyl((0, 0, 0), 0.3, 0.5, 'M_Paint', terra, n=24, r2=0.4)
    kb.rcyl((0, 0, 0.48), 0.43, 0.08, 'M_Paint', shade(terra, 0.06), n=24)
    kb.rcyl((0, 0, 0.0), 0.31, 0.04, 'M_Paint', shade(terra, -0.12), n=24)
    kb.rcyl((0, 0, 0.5), 0.39, 0.03, 'M_Paint', hexc('#4A3324'), n=20)
    o = kb.obj('cafe_planter')
    return o, dict(rim=0.56)


def aframe():
    """Chalkboard A-frame for the pavement (the game mounts the chalk drawing on the front board at y 0.012)."""
    kb = KB()
    oak = wood('#B47A43')
    tilt = 0.2
    hinge = 1.12
    for side in (1, -1):
        # each leaf turns about the hinge at the top, so the feet splay apart
        with kb.at(T(0, 0, hinge) @ Rx(side * tilt) @ T(0, side * 0.03, -hinge)):
            for sx in (-1, 1):
                kb.rbox((sx * 0.31, 0, 0.56), (0.05, 0.04, 1.12), 'M_Wood', oak, r=0.012, segs=1)
            kb.rbox((0, 0, 1.09), (0.67, 0.045, 0.06), 'M_Wood', oak, r=0.012, segs=1)
            kb.rbox((0, 0, 0.22), (0.67, 0.045, 0.05), 'M_Wood', oak, r=0.012, segs=1)
            kb.fbox((0, 0, 0.65), (0.57, 0.02, 0.8), 'M_CafeChalk', hexc('#2F2A26'))
            if side > 0:
                picture(kb, -0.28, 0.28, 0.26, 1.04, 0.0105, 'M_CafeAFrame')
    o = kb.obj('cafe_aframe')
    return o, dict(tilt=tilt)


def wall_shelf():
    """A walnut wall shelf on brass brackets: bean jars, white cups, a little plant (pivot on the wall at the shelf)."""
    rng = random.Random(9)
    kb = KB()
    L = 1.5
    kb.rbox((0, 0.13, 0), (L, 0.26, 0.04), 'M_Wood', WALNUT_L, r=0.01, segs=1)
    for sx in (-1, 1):
        kb.prism([(sx * (L / 2 - 0.2), 0.0, -0.02), (sx * (L / 2 - 0.2), 0.2, -0.02), (sx * (L / 2 - 0.2), 0.0, -0.2)], (0.02, 0, 0), 'M_Metal', BRASS)
    x = -L / 2 + 0.12
    while x < L / 2 - 0.12:
        if rng.random() < 0.5:
            kb.rcyl((x, 0.13, 0.02), 0.055, 0.2, 'M_GlassClear', (1, 1, 1, 1), n=12)
            kb.rcyl((x, 0.13, 0.025), 0.05, 0.14, 'M_Paint', hexc(rng.choice(['#4A2C1A', '#5A3420', '#6B3F24'])), n=12)
            kb.rcyl((x, 0.13, 0.22), 0.058, 0.025, 'M_Wood', WALNUT, n=12)
            x += 0.15
        else:
            for j in range(rng.randint(2, 3)):
                kb.rcyl((x, 0.13, 0.02 + j * 0.075), 0.04, 0.07, 'M_Ceramic', CERAMIC, n=12, r2=0.048)
            x += 0.13
    o = kb.obj('cafe_wall_shelf')
    return o, dict()


# ====================================================================== the room
ROOM = dict(hw=5.9, hd=4.9, h=3.9, door=1.0, door_h=2.8, bays=[(-5.6, -1.85), (1.85, 5.6)], wz=(0.62, 3.0),
            panel=(-3.9, 3.45))       # the walnut boards behind the counter and the pastry case


def room():
    """The room shell: plank floor, walnut wainscot with raised panels and a chair rail under cream plaster, the
    panelled walnut wall behind the counter, a beamed ceiling with recessed lights, the front wall with the door and two
    windows where the facade has its display windows (WIN-3).  Origin: the middle of the floor; +Y is the street side."""
    rng = random.Random(21)
    kb = KB()
    R = ROOM; hw, hd, h = R['hw'], R['hd'], R['h']; t = 0.14
    planks = [wood(c) for c in ('#B8804B', '#AD7442', '#C28A55', '#A86D3D', '#B5794A', '#BD8550')]
    # floor: planks running from the door to the counter, staggered joints
    kb.fbox((0, 0, -0.06), (2 * hw, 2 * hd, 0.06), 'M_Wood', WALNUT_D)
    pw = 0.2
    x = -hw
    while x < hw - 0.01:
        y = -hd + rng.uniform(0, 1.2)
        kb.fbox((x + pw / 2, (-hd + y) / 2, -0.015), (pw - 0.01, y + hd - 0.01, 0.03), 'M_Wood', rng.choice(planks), skip=('-z',))
        while y < hd:
            ln = min(hd - y, rng.uniform(1.3, 2.6))
            kb.fbox((x + pw / 2, y + ln / 2, -0.015), (pw - 0.01, ln - 0.01, 0.03), 'M_Wood', shade(rng.choice(planks), rng.uniform(-0.04, 0.04)), skip=('-z',))
            y += ln
        x += pw
    plaster = through('M_Plaster', '#F3E5CB')
    def wall_run(P, q, u0, u1, panels=True, full=False):
        """A wall (u along it, its inner face): plaster, wainscot with raised panels, chair rail, skirting, crown."""
        L = u1 - u0
        if L < 0.02: return
        uc = (u0 + u1) / 2
        with kb.at(P(uc) @ q):
            kb.fbox((0, -t / 2, h / 2), (L, t, h), 'M_Plaster', plaster, skip=('-y',))
            top = h - 0.25 if full else 1.12
            kb.fbox((0, 0.012, top / 2), (L, 0.024, top), 'M_Wood', WALNUT, skip=('-y',))
            if panels:
                if full:
                    # vertical boards with a moulding every 0.6 m (the counter wall in the concept)
                    k = 0; u = -L / 2 + 0.3
                    while u < L / 2 - 0.05:
                        kb.fbox((u, 0.03, top / 2), (0.04, 0.02, top - 0.1), 'M_Wood', WALNUT_D, skip=('-y',))
                        u += 0.6
                else:
                    n = max(1, int((L - 0.1) / 0.85))
                    pwid = (L - 0.1) / n
                    for k in range(n):
                        u = -L / 2 + 0.05 + (k + 0.5) * pwid
                        kb.rbox((u, 0.03, 0.6), (pwid - 0.18, 0.02, 0.62), 'M_Wood', WALNUT_L, r=0.01, segs=1)
            kb.rbox((0, 0.04, top + 0.02), (L, 0.06, 0.07), 'M_Wood', WALNUT_D, r=0.015, segs=1)      # rail / top moulding
            kb.rbox((0, 0.035, 0.07), (L, 0.05, 0.14), 'M_Wood', WALNUT_D, r=0.01, segs=1)             # skirting
            kb.rbox((0, 0.05, h - 0.09), (L, 0.09, 0.18), 'M_Trim', through('M_Trim', '#F7EEDC'), r=0.02, segs=1)   # crown
    # side walls (inner faces at x = -hw / +hw), the back wall (y = -hd): panelled walnut behind the counter
    wall_run(lambda u: T(-hw, u, 0), Rz(-math.pi / 2), -hd, hd)
    wall_run(lambda u: T(hw, u, 0), Rz(math.pi / 2), -hd, hd)
    p0, p1 = R['panel']
    wall_run(lambda u: T(u, -hd, 0), I4, -hw, p0)
    wall_run(lambda u: T(u, -hd, 0), I4, p0, p1, full=True)
    wall_run(lambda u: T(u, -hd, 0), I4, p1, hw)
    for x in (p0, p1):
        kb.rbox((x, -hd + 0.06, (h - 0.25) / 2), (0.12, 0.12, h - 0.25), 'M_Wood', WALNUT_D, r=0.02, segs=1)
    # pilasters on the side walls
    for sx in (-1, 1):
        for y in (-1.6, 1.6):
            kb.rbox((sx * (hw - 0.05), y, h / 2), (0.1, 0.3, h), 'M_Wood', WALNUT, r=0.02, segs=1)
    # front wall (y = +hd, facing back into the room): broken round the door and the two windows
    fq = Rz(math.pi)
    d, dh = R['door'], R['door_h']
    (b0, b1), (b2, b3) = R['bays']
    wz0, wz1 = R['wz']
    for (u0, u1) in ((-hw, b0), (b1, -d), (d, b2), (b3, hw)):
        wall_run(lambda u: T(u, hd, 0), fq, u0, u1, panels=(u1 - u0) > 0.9)
    def patch(u0, u1, z0, z1, wood_):
        kb.fbox(((u0 + u1) / 2, hd + t / 2, (z0 + z1) / 2), (u1 - u0, t, z1 - z0), 'M_Wood' if wood_ else 'M_Plaster', WALNUT if wood_ else plaster)
    for (a, b) in ((b0, b1), (b2, b3)):
        patch(a, b, 0, wz0, True); patch(a, b, wz1, h, False)
        kb.rbox(((a + b) / 2, hd - 0.05, h - 0.09), (b - a, 0.09, 0.18), 'M_Trim', through('M_Trim', '#F7EEDC'), r=0.02, segs=1)
    patch(-d, d, dh + 0.05, h, False)
    kb.rbox((0, hd - 0.05, h - 0.09), (2 * d, 0.09, 0.18), 'M_Trim', through('M_Trim', '#F7EEDC'), r=0.02, segs=1)
    # windows from inside: walnut casing, a deep sill, the grid; the game puts the street view behind them
    for (a, b) in ((b0, b1), (b2, b3)):
        cx, ww = (a + b) / 2, b - a
        kb.rbox((cx, hd - 0.13, wz0 - 0.03), (ww + 0.3, 0.3, 0.06), 'M_Wood', HONEY, r=0.015, segs=1)
        kb.rbox((cx, hd - 0.03, wz1 + 0.08), (ww + 0.3, 0.08, 0.16), 'M_Wood', WALNUT, r=0.015, segs=1)
        for sx in (a - 0.07, b + 0.07):
            kb.rbox((sx, hd - 0.03, (wz0 + wz1) / 2), (0.14, 0.08, wz1 - wz0 + 0.1), 'M_Wood', WALNUT, r=0.015, segs=1)
        for k in (1, 2):
            kb.fbox((a + k * ww / 3, hd + 0.01, (wz0 + wz1) / 2), (0.06, 0.06, wz1 - wz0), 'M_Wood', WALNUT_D)
        for zz in (wz0 + (wz1 - wz0) * 0.36, wz1 - 0.62):
            kb.fbox((cx, hd + 0.01, zz), (ww, 0.06, 0.06), 'M_Wood', WALNUT_D)
    # the door from inside: walnut leaves with glass, an arched head, brass pulls
    r = d * 0.95
    for s in (-1, 1):
        x = s * d / 2
        kb.rbox((x, hd - 0.02, (dh - 0.5) / 2), (d - 0.04, 0.06, dh - 0.5), 'M_Wood', wood('#5A3420'), r=0.015, segs=1)
        kb.rod((x - s * 0.36, hd - 0.1, 0.95), (x - s * 0.36, hd - 0.1, 1.55), 0.022, 'M_Metal', BRASS, n=6)
        kb.rbox((x, hd - 0.055, 0.5), (d * 0.7, 0.02, 0.6), 'M_Wood', wood('#6B4630'), r=0.01, segs=1)
    for s in (-1, 1):
        kb.rbox((s * (d + 0.09), hd - 0.04, dh / 2), (0.18, 0.1, dh), 'M_Trim', through('M_Trim', '#F5E8D0'), r=0.02, segs=1)
    kb.rbox((0, hd - 0.04, dh + 0.06), (2 * d + 0.36, 0.1, 0.14), 'M_Trim', through('M_Trim', '#F5E8D0'), r=0.02, segs=1)
    kb.rbox((0, hd - 0.04, dh - 0.25), (2 * d, 0.08, 0.5), 'M_Wood', wood('#5A3420'), r=0.01, segs=1)
    # ceiling: cream plaster, a grid of walnut beams, recessed lights in the bays
    kb.fbox((0, 0, h + 0.06), (2 * hw + 2 * t, 2 * hd + 2 * t, 0.12), 'M_Plaster', through('M_Plaster', '#F6EBD6'), skip=('+z',))
    xs = [-hw + k * (2 * hw) / 4 for k in range(1, 4)]
    ys = [-hd + k * (2 * hd) / 3 for k in range(1, 3)]
    for x in xs:
        kb.rbox((x, 0, h - 0.11), (0.2, 2 * hd, 0.22), 'M_Wood', WALNUT, r=0.02, segs=1)
    for y in ys:
        kb.rbox((0, y, h - 0.09), (2 * hw, 0.18, 0.18), 'M_Wood', shade(WALNUT, 0.05), r=0.02, segs=1)
    lights = []
    gx = [-hw] + xs + [hw]; gy = [-hd] + ys + [hd]
    for i in range(4):
        for j in range(3):
            cx, cy = (gx[i] + gx[i + 1]) / 2, (gy[j] + gy[j + 1]) / 2
            kb.rcyl((cx, cy, h - 0.012), 0.075, 0.012, 'M_Metal', BRASS, n=14)
            kb.rcyl((cx, cy, h - 0.016), 0.055, 0.006, 'M_CafeGlow', GLOWC, n=14)
            lights.append([round(cx, 3), round(cy, 3)])
    o = kb.obj('cafe_room')
    return o, dict(R, downlights=lights)


JOBS = [('cafe_room', room), ('cafe_chair', chair), ('cafe_armchair', armchair), ('cafe_sofa', sofa),
        ('cafe_bistro_chair', bistro_chair), ('cafe_table_round', table_round), ('cafe_table_square', table_square),
        ('cafe_coffee_table', coffee_table), ('cafe_bistro_table', bistro_table), ('cafe_counter', counter),
        ('cafe_pastry_case', pastry_case), ('cafe_cloche', cloche), ('cafe_pendant', pendant), ('cafe_sconce', sconce),
        ('cafe_frame', frame), ('cafe_menu_board', menu_board), ('cafe_plant_tall', plant_tall), ('cafe_plant_small', plant_small),
        ('cafe_planter', planter), ('cafe_aframe', aframe), ('cafe_wall_shelf', wall_shelf)]


if __name__ == '__main__':
    reset()
    path = os.path.join(OUT, 'cafe_furniture.json')
    report = json.load(open(path)) if os.path.exists(path) else {}
    shots = []
    for name, fn in JOBS:
        if ONLY and name not in ONLY:
            continue
        clear_scene()
        o, info = fn()
        mn = [min((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
        mx = [max((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
        info['size'] = [round(mx[i] - mn[i], 3) for i in range(3)]
        info['min'] = [round(v, 3) for v in mn]
        info['tris'] = sum(len(p.vertices) - 2 for p in o.data.polygons)
        info['materials'] = [m.name for m in o.data.materials]
        export([o], os.path.join(OUT, name + '.fbx'))
        report[name] = info
        print('CAFEFURN', name, info['tris'], info['size'])
        if PREVIEW and name != 'cafe_room':
            from render_lib import render
            render(os.path.join(os.path.abspath(PREVIEW), name + '.png'), [o], w=480, h=400, elev=0.35, side=0.5, ground=False, samples=10, dist=1.25, yd=1.0, sun_az=160)
    with open(path, 'w') as f:
        json.dump(report, f, indent=1, sort_keys=True)
    print('CAFEFURN done', len(report))
