"""The Star Theater on Beacon Avenue: the building and everything in its hall (Blender 5.2), after the two approved concept
pictures (ArtSource/StarTheater/Concepts/exterior.jpg, interior.jpg).

    blender -b --factory-startup -P Tools/art_scripts/art/make_theater.py -- <repo root> [id ...] [--preview <dir>] [--scene <dir>]

--preview renders each piece, --scene the whole front and the whole hall put together as SidneyTheater.cs puts them.

Conventions (bldkit): Z up, metres, fronts face +Y (Unity +Z), the pivot is the middle of the footprint on the floor.
· theater_building: origin at the middle of the front wall on the ground, the body behind it (y < 0); the viewer in front
  has +X on the left, so plans are drawn in u = the viewer's right (x = -u).
· theater_hall, theater_hall_front, theater_hall_ceiling, theater_stage and theater_halfwalls: the hall's own space, origin
  at the middle of its floor, +Y towards the door; HALL below is the plan SidneyTheaterRoom.cs also reads (theater.json).
Colours live in the vertex colours; the theater's own materials (Assets/Sidney/StarTheater/Materials) are M_TheaterGlow
(bulbs, always lit), M_TheaterWarm (softly lit back walls), M_TheaterMonitor and M_TheaterPic_<name> (the pictures of
make_theater_textures.py).  Writes Assets/Sidney/StarTheater/Models/<id>.fbx and theater.json (sizes, plan).
"""
import sys, os, math, random, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from theaterkit import *

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
def flag(name):
    global ARGS
    if name in ARGS:
        i = ARGS.index(name); v = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]; return v
PREVIEW = flag('--preview'); SCENE = flag('--scene')
ROOT = os.path.abspath(ARGS[0]); ONLY = ARGS[1:]
OUT = os.path.join(ROOT, 'Assets/Sidney/StarTheater/Models')
TEX = os.path.join(ROOT, 'Assets/Sidney/StarTheater/Textures')
BOLD = os.path.join(ROOT, 'Assets/Sidney/Resources/Fonts/Nunito-ExtraBold.ttf')

# ================================================================== the building
BW, BD = 21.6, 19.5              # overall width, depth
MAINW, MAIN_H, WING_H = 6.4, 7.7, 5.35
WY = -0.5                        # the wings' front wall
STEP = 0.3                       # the floor of the entrance over the pavement
FLOOR = STEP


def pic(kb, x0, x1, z0, z1, y, name):
    kb.face([(x1, y, z0), (x0, y, z0), (x0, y, z1), (x1, y, z1)], 'M_TheaterPic_' + name, (1, 1, 1, 1), uvs=None, out=(0, 1, 0))
    f = list(kb.bm.faces)[-1]
    inv = kb.M.inverted()
    for l in f.loops:
        p = inv @ l.vert.co
        l[kb.uv].uv = ((x1 - p.x) / (x1 - x0), (p.z - z0) / (z1 - z0))


def frame(kb, cx, cz, w, h, y, t=0.14, d=0.12, col=GOLD):
    """A soft gold frame round an opening w x h."""
    rim(kb, rrect(cx, cz, w + 2 * t, h + 2 * t, 0.07, 3), t, y, y + d, 'M_Paint', col)


def wall_lantern(kb, x, z, y):
    kb.rbox((x, y + 0.03, z + 0.1), (0.16, 0.06, 0.5), 'M_Paint', IRON, r=0.03)
    kb.rod((x, y + 0.04, z + 0.42), (x, y + 0.3, z + 0.52), 0.03, 'M_Paint', IRON, n=6)
    kb.rcyl((x, y + 0.3, z - 0.28), 0.13, 0.5, 'M_TheaterGlow', GLOWC, n=6, r2=0.18)
    for k in range(6):
        a = math.pi / 3 * k
        kb.rod((x + math.cos(a) * 0.135, y + 0.3 + math.sin(a) * 0.135, z - 0.28), (x + math.cos(a) * 0.185, y + 0.3 + math.sin(a) * 0.185, z + 0.22), 0.018, 'M_Paint', IRON, n=4)
    kb.rcyl((x, y + 0.3, z - 0.34), 0.1, 0.07, 'M_Paint', IRON, n=6, r2=0.16)
    kb.rcyl((x, y + 0.3, z + 0.2), 0.24, 0.05, 'M_Paint', IRON, n=6)
    kb.rcyl((x, y + 0.3, z + 0.25), 0.22, 0.2, 'M_Paint', IRON, n=6, r2=0.05)
    kb.sphere((x, y + 0.3, z + 0.48), 0.05, 'M_Paint', IRON, subdiv=1)


def bulb(kb, p, r=0.07):
    kb.sphere(p, r, 'M_TheaterGlow', GLOWC, subdiv=1)


def canopy_line(off=0.0, n=40, w=5.55, d=2.15, y0=0.0):
    """The marquee's edge seen from above, wall to wall: a rounded front (a superellipse)."""
    pts = []
    for k in range(n + 1):
        a = math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        pts.append((math.copysign(abs(c) ** 0.62, c) * (w + off), y0 + (s ** 0.72 if s > 0 else 0) * (d + off)))
    return pts


def curved_band(kb, off0, off1, z0, z1, mat, col, bottom=False, top=False, inner=-0.4):
    a, b = canopy_line(off0), canopy_line(off1)
    for i in range(len(a) - 1):
        m = ((a[i][0] + a[i + 1][0]) / 2, (a[i][1] + a[i + 1][1]) / 2)
        o = (a[i + 1][1] - a[i][1], -(a[i + 1][0] - a[i][0]), 0)
        if o[0] * m[0] + o[1] * m[1] < 0:
            o = (-o[0], -o[1], 0)
        kb.face([(a[i][0], a[i][1], z0), (a[i + 1][0], a[i + 1][1], z0), (b[i + 1][0], b[i + 1][1], z1), (b[i][0], b[i][1], z1)], mat, col, out=o, smooth=True)
    for want, line, z, o in ((bottom, a, z0, -1), (top, b, z1, 1)):
        if want:
            ins = canopy_line(inner)
            for i in range(len(line) - 1):
                kb.face([(line[i][0], line[i][1], z), (line[i + 1][0], line[i + 1][1], z), (ins[i + 1][0], ins[i + 1][1], z), (ins[i][0], ins[i][1], z)], mat, shade(col, -0.05 if o > 0 else -0.15), out=(0, 0, o))


def on_canopy(t, off=0.0):
    """A point and its outward direction at t (0..1) along the marquee's length (even steps)."""
    L = canopy_line(off, 200); acc = [0]
    for a, b in zip(L, L[1:]):
        acc.append(acc[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    want = t * acc[-1]
    for i in range(len(L) - 1):
        if acc[i + 1] >= want:
            k = (want - acc[i]) / max(1e-6, acc[i + 1] - acc[i])
            a, b = L[i], L[i + 1]
            d = Vector((b[1] - a[1], -(b[0] - a[0]), 0)).normalized()
            p = Vector((a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, 0))
            if d.dot(p) < 0:
                d = -d
            return p, d
    return Vector((L[-1][0], L[-1][1], 0)), Vector((0, 1, 0))


def fin(kb, x0, x1, z0, z1, yb, yf, rl, rr):
    """One red fin of the tower with a gold rim; rl / rr the radius of its upper corners (x0 side, x1 side)."""
    H = math.pi / 2
    o = [(x0, z0), (x1, z0)]
    o += arc(x1 - rr, z1 - rr, rr, 0, H, 8) if rr > 0 else [(x1, z1)]
    o += arc(x0 + rl, z1 - rl, rl, H, 2 * H, 8) if rl > 0 else [(x0, z1)]
    slab(kb, o, yb, yf, 'M_Paint', FASCIA, side=GOLD_D)
    rim(kb, o, 0.17, yf - 0.06, yf + 0.13, 'M_Paint', GOLD)
    return o


def building():
    kb = KB(); rng = random.Random(7)
    hw = BW / 2
    # ---------------------------------------------------------------- the body: main block and wings
    B = lambda x0, x1, y0, y1, z0, z1, col, mat='M_Paint': kb.fbox(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (x1 - x0, y1 - y0, z1 - z0), mat, col, skip=('-z',))
    wall = shade(RED, -0.24)
    # (behind the front walls; the front of each bay is drawn below, round its openings)
    B(-MAINW, MAINW, -BD, -1.6, 0, MAIN_H, wall)
    for s in (-1, 1):
        a, b = sorted((s * MAINW, s * hw))
        B(a, b, -BD, WY - 1.0, 0, WING_H, wall)
        B(a, b, WY - 1.0, WY - 0.02, WING_H - 0.9, WING_H, wall)
        kb.fbox((s * (hw - 0.05), WY - 0.5, WING_H / 2), (0.1, 1.0, WING_H), 'M_Paint', wall)
    B(-MAINW, MAINW, -1.6, -0.02, 4.1, MAIN_H, wall)
    # roofs
    kb.fbox((0, -BD / 2, MAIN_H - 0.02), (2 * MAINW - 0.2, BD - 0.2, 0.06), 'M_RoofFlat', hexc('#DCD6CC'))
    for s in (-1, 1):
        kb.fbox((s * (MAINW + hw) / 2, (WY - BD) / 2, WING_H - 0.02), (hw - MAINW - 0.1, BD + WY - 0.2, 0.06), 'M_RoofFlat', hexc('#DCD6CC'))
    # side and back walls: bricks over a slate base, cream pilasters
    for s in (-1, 1):
        with kb.at(T(s * hw, 0, 0) @ Rz(-s * math.pi / 2)):
            # local x runs along the wall: for the +x wall (rotated -90) local x = world -y ... both read front to back
            lo, hi = (-WY, BD) if s > 0 else (-BD, WY)
            a, b = min(lo, hi), max(lo, hi)
            bricks(kb, a, b, 1.05, WING_H, 0.0, rng)
            kb.rbox(((a + b) / 2, 0.05, 0.5), (b - a, 0.14, 1.06), 'M_Paint', SLATE, r=0.03)
            for k in range(5):
                px = a + 0.35 + k * (b - a - 0.7) / 4
                kb.rbox((px, 0.07, WING_H / 2), (0.62, 0.18, WING_H), 'M_Paint', CREAM, r=0.04)
                kb.rbox((px, 0.09, 0.45), (0.74, 0.24, 0.9), 'M_Paint', CREAM_D, r=0.04)
            for k, nm in enumerate(('Camera', 'Ballerina', 'Masks', 'Camera')):
                px = a + 0.35 + (k + 0.5) * (b - a - 0.7) / 4
                if nm == 'Camera':
                    frame(kb, px, 3.1, 2.7, 1.52, 0.02); pic(kb, px - 1.35, px + 1.35, 2.34, 3.86, 0.05, 'Camera')
                else:
                    frame(kb, px, 3.05, 1.25, 2.0, 0.02); pic(kb, px - 0.625, px + 0.625, 2.05, 4.05, 0.05, nm)
        with kb.at(T(s * MAINW, 0, 0) @ Rz(-s * math.pi / 2)):
            lo, hi = (0, BD) if s > 0 else (-BD, 0)
            bricks(kb, min(lo, hi), max(lo, hi), WING_H, MAIN_H, 0.0, rng)
    with kb.at(T(0, -BD, 0) @ Rz(math.pi)):
        bricks(kb, -hw, hw, 1.05, WING_H, 0.0, rng); bricks(kb, -MAINW, MAINW, WING_H, MAIN_H, 0.0, rng)
        kb.rbox((0, 0.05, 0.5), (BW, 0.14, 1.06), 'M_Paint', SLATE, r=0.03)
        for px in (-hw + 0.35, -MAINW, -2.2, 2.2, MAINW, hw - 0.35):
            kb.rbox((px, 0.07, WING_H / 2), (0.62, 0.18, WING_H), 'M_Paint', CREAM, r=0.04)
        # the stage door
        kb.rbox((0, 0.06, 1.45), (2.3, 0.14, 2.9), 'M_Paint', CREAM, r=0.03)
        for s in (-1, 1):
            kb.rbox((s * 0.5, 0.13, 1.3), (0.96, 0.08, 2.56), 'M_Paint', DOORWOOD, r=0.03)
            kb.rod((s * 0.14, 0.22, 1.0), (s * 0.14, 0.22, 1.5), 0.03, 'M_Paint', GOLD)
        kb.rbox((0, 0.35, 3.1), (2.7, 0.7, 0.12), 'M_Paint', CREAM_D, r=0.04)
        star(kb, 0, 4.2, 0.02, 0.5, 0.16)
    # ---------------------------------------------------------------- cornices
    for s in (-1, 1):
        a, b = sorted((s * MAINW, s * hw))
        cornice(kb, a, b, -BD, WY, WING_H, 0.62, sides=(0, 1) if s > 0 else (1, 0))
        kb.fbox(((a + b) / 2, -BD - 0.05, WING_H + 0.31), (b - a, 0.3, 0.6), 'M_Paint', CREAM)
        # a planter's greenery looking over the parapet (the concept's roof bushes)
        for k in range(5):
            kb.blob((s * (hw - 0.6 - k * 0.42), WY - 0.75, WING_H + 0.72 + 0.12 * math.sin(k * 2.1)), 0.36, shade(hexc('#5FA043'), rng.uniform(-0.08, 0.1)), subdiv=1)
        # recess the roof: a dark lid just under the cornice's top
        kb.fbox(((a + b) / 2, (WY - BD) / 2, WING_H + 0.45), (b - a - 0.5, BD + WY - 0.5, 0.02), 'M_RoofFlat', hexc('#CFC8BC'))
    cornice(kb, -MAINW, MAINW, -BD, 0, MAIN_H, 0.72)
    kb.fbox((0, -BD - 0.05, MAIN_H + 0.36), (2 * MAINW, 0.3, 0.7), 'M_Paint', CREAM)
    # ---------------------------------------------------------------- the main front: brick over the marquee, bulbs
    bricks(kb, -MAINW, MAINW, 4.1, MAIN_H, 0.0, rng)
    for s in (-1, 1):
        for i in range(3):
            for j in range(2):
                bulb(kb, (s * (4.82 + i * 0.52), 0.06, 6.85 + j * 0.42), 0.075)
    # ---------------------------------------------------------------- the tower: stepped fins
    for i, (u0, u1, top, yf) in enumerate(((3.3, 4.35, 8.95, 0.5), (2.35, 3.42, 9.9, 0.68), (1.38, 2.48, 10.8, 0.86))):
        for s in (-1, 1):
            x0, x1 = (u0, u1) if s > 0 else (-u1, -u0)
            fin(kb, x0, x1, 5.6, top, -0.7, yf, 0 if s > 0 else 0.62, 0.62 if s > 0 else 0)
            if i > 0:
                cx = s * (u0 + u1) / 2 + s * 0.02
                kb.rbox((cx, yf + 0.05, (6.55 + top - 0.72) / 2), (0.13, 0.1, top - 0.72 - 6.55), 'M_TheaterGlow', GLOWC, r=0.04)
    fin(kb, -1.45, 1.45, 5.6, 12.1, -0.7, 1.08, 1.15, 1.15)
    star(kb, 0, 10.95, 1.08, 0.72, 0.24)
    text(kb, 'THE', 0, 9.78, 1.08, 0.44, 'M_TheaterLetter', hexc('#FFF1D2'), 0.1, font=BOLD, side=hexc('#C99A58'))
    text(kb, 'STAR', 0, 9.0, 1.08, 0.62, 'M_TheaterLetter', hexc('#FFF1D2'), 0.1, width=1.95, font=BOLD, side=hexc('#C99A58'))
    text(kb, 'THEATER', 0, 8.17, 1.08, 0.52, 'M_TheaterLetter', hexc('#FFF1D2'), 0.1, width=2.18, font=BOLD, side=hexc('#C99A58'))
    # ---------------------------------------------------------------- the marquee
    z = 3.98
    curved_band(kb, 0.02, 0.16, z, z + 0.14, 'M_Paint', GOLD, bottom=True, inner=-0.5)
    curved_band(kb, 0.16, 0.16, z + 0.14, z + 0.2, 'M_Paint', GOLD, top=True)
    curved_band(kb, 0.02, 0.02, z + 0.2, z + 0.52, 'M_Paint', hexc('#F7DFA6'))
    curved_band(kb, 0.18, 0.18, z + 0.52, z + 0.68, 'M_Paint', GOLD, bottom=True, top=True)
    curved_band(kb, -0.05, -0.05, z + 0.68, z + 1.95, 'M_Paint', FASCIA)
    curved_band(kb, 0.1, 0.1, z + 1.95, z + 2.15, 'M_Paint', GOLD, bottom=True, top=True, inner=-1.2)
    N = 30
    for k in range(N):
        p, d = on_canopy((k + 0.5) / N, 0.05)
        bulb(kb, (p.x, p.y, z + 0.36), 0.085)
    # soffit (cream, five warm downlights) and the marquee's top
    sof = canopy_line(-0.42)
    kb.face([(x, y, z + 0.03) for x, y in sof], 'M_Paint', hexc('#F2D9A8'), out=(0, 0, -1))
    kb.face([(x, y, z + 2.1) for x, y in canopy_line(-0.05)], 'M_Paint', CREAM_D, out=(0, 0, 1))
    for u in (-3.6, -1.8, 0, 1.8, 3.6):
        kb.rcyl((u, 1.15, z - 0.02), 0.34, 0.05, 'M_Paint', GOLD, n=20)
        kb.rcyl((u, 1.15, z - 0.035), 0.27, 0.03, 'M_TheaterGlow', GLOWC, n=20)
    # the bulbs scattered over its rounded ends
    for s in (-1, 1):
        for c in range(6):
            for r in range(3):
                t = 0.055 + c * 0.043 + (0.021 if r % 2 else 0)
                p, d = on_canopy(t if s > 0 else 1 - t, -0.05)
                bulb(kb, (p.x + d.x * 0.03, p.y + d.y * 0.03, z + 0.93 + r * 0.38), 0.07)
    # the raised centre panel: film reel, strip and two stars
    H = math.pi / 2
    pan = [(-2.75, z + 0.62), (2.75, z + 0.62), (2.75, z + 2.28), (1.75, z + 2.28)] + arc(0, z + 1.95, 1.62, 0.32, math.pi - 0.32, 16, rz=1.02) + [(-1.75, z + 2.28), (-2.75, z + 2.28)]
    yp = 2.18
    slab(kb, pan, 0.6, yp, 'M_Paint', FASCIA, side=GOLD_D)
    rim(kb, pan, 0.16, yp - 0.05, yp + 0.12, 'M_Paint', GOLD)
    reel(kb, 0.42, z + 1.62, yp, 0.68, 0.1)
    filmstrip(kb, [(-0.05 - 0.27 * k, z + 1.12 + 0.36 * math.sin(k * 0.62)) for k in range(7)], 0.36, yp, 0.05)
    for s in (-1, 1):
        star(kb, s * 2.0, z + 1.42, yp, 0.36, 0.13)
    # ---------------------------------------------------------------- the ground floor of the main block
    PIN, POUT = 4.35, MAINW
    ybk = -0.35                                                     # the entrance wall
    for s in (-1, 1):
        a, b = sorted((s * PIN, s * POUT)); c = (a + b) / 2
        kb.rbox((c, -0.65, 2.05), (b - a, 1.6, 4.1), 'M_Paint', CREAM, r=0.05)
        kb.rbox((c, -0.6, 3.78), (b - a + 0.26, 1.86, 0.36), 'M_Paint', CREAM, r=0.05); kb.rbox((c, -0.6, 3.52), (b - a + 0.12, 1.74, 0.16), 'M_Paint', CREAM_D, r=0.04)
        kb.rbox((c, -0.6, 0.55), (b - a + 0.14, 1.74, 1.1), 'M_Paint', SLATE, r=0.04)
        for zz in (0.36, 0.73):
            kb.fbox((c, 0.273, zz), (b - a + 0.1, 0.012, 0.025), 'M_Paint', SLATE_D)
        wall_lantern(kb, s * 5.4, 2.72, 0.15)
        # the slate bay with its poster
        a, b = sorted((s * 2.85, s * PIN)); c = (a + b) / 2
        kb.fbox((c, ybk - 0.1, 2.05), (b - a, 0.2, 4.1), 'M_Paint', SLATE)
        kb.fbox((c, ybk + 0.07, 0.62), (b - a, 0.14, 1.0), 'M_Paint', SLATE_D)
        kb.rbox((c, ybk + 0.08, 1.18), (b - a, 0.2, 0.14), 'M_Paint', GOLD, r=0.03)
        frame(kb, c, 2.55, 1.1, 1.76, ybk, 0.13, 0.13)
        pic(kb, c - 0.55, c + 0.55, 1.67, 3.43, ybk + 0.05, 'Ballerina' if s > 0 else 'Masks')
    # the door case and four glass doors, softly lit behind (WIN-2: a shallow foyer, never a room)
    for s in (-1, 1):
        kb.rbox((s * 2.7, ybk + 0.1, (FLOOR + 3.6) / 2), (0.32, 0.42, 3.6 - FLOOR), 'M_Paint', CREAM, r=0.04)
        kb.rbox((s * 2.7, ybk + 0.14, FLOOR + 0.35), (0.4, 0.5, 0.7), 'M_Paint', CREAM_D, r=0.04)
    kb.rbox((0, ybk + 0.12, 3.68), (6.1, 0.56, 0.24), 'M_Paint', CREAM, r=0.05); kb.rbox((0, ybk + 0.1, 3.5), (5.7, 0.46, 0.16), 'M_Paint', CREAM_D, r=0.04)
    kb.fbox((0, ybk - 0.05, 3.9), (5.7, 0.2, 0.4), 'M_Paint', SLATE)
    x0, x1, zt = -2.54, 2.54, 3.44
    back = ybk - 0.95
    kb.face([(x0, back, FLOOR), (x1, back, FLOOR), (x1, back, zt), (x0, back, zt)], 'M_TheaterWarm', hexc('#F3B45C'), out=(0, 1, 0))
    kb.fbox((0, ybk - 0.5, FLOOR + 0.01), (5.1, 1.0, 0.02), 'M_Paint', hexc('#A8323A'))
    kb.face([(x0, ybk, zt), (x1, ybk, zt), (x1, back, zt), (x0, back, zt)], 'M_TheaterWarm', hexc('#FFD590'), out=(0, 0, -1))
    for s in (-1, 1):
        kb.face([(s * 2.54, ybk, FLOOR), (s * 2.54, back, FLOOR), (s * 2.54, back, zt), (s * 2.54, ybk, zt)], 'M_TheaterWarm', hexc('#E09A4C'), out=(-s, 0, 0))
    kb.rbox((0, back + 0.25, FLOOR + 0.5), (3.0, 0.4, 1.0), 'M_TheaterWarm', hexc('#C77F3C'), r=0.03); kb.rbox((0, back + 0.27, FLOOR + 1.03), (3.1, 0.5, 0.07), 'M_TheaterWarm', hexc('#F6CF8E'), r=0.02)
    for k, u in enumerate((-1.9, -0.65, 0.65, 1.9)):
        bulb(kb, (u, back + 0.3, 3.18), 0.09)
        w = 1.24
        # leaf
        for sx in (-1, 1):
            kb.rbox((u + sx * (w / 2 - 0.06), ybk + 0.02, (FLOOR + zt) / 2), (0.13, 0.12, zt - FLOOR), 'M_Paint', DOORWOOD, r=0.02, segs=1)
        for zz, hh in ((zt - 0.06, 0.13), (2.78, 0.1), (1.18, 0.11), (FLOOR + 0.2, 0.42)):
            kb.rbox((u, ybk + 0.02, zz), (w, 0.11, hh), 'M_Paint', DOORWOOD, r=0.02, segs=1)
        kb.fbox((u, ybk + 0.085, FLOOR + 0.2), (w - 0.36, 0.02, 0.24), 'M_Paint', DOORWOOD_D)
        kb.fbox((u, ybk - 0.02, 2.0), (w - 0.1, 0.012, 3.0), 'M_GlassClear', (1, 1, 1, 1))
        if k in (1, 2):
            star(kb, u, 2.0, ybk + 0.0, 0.27, 0.04, 'M_TheaterGlow', hexc('#FFD873'))
            hx = u + (0.45 if u < 0 else -0.45)
            kb.rbox((hx, ybk + 0.17, 1.55), (0.12, 0.09, 0.62), 'M_Paint', GOLD, r=0.045, segs=3)
        else:
            star(kb, u - math.copysign(0.18, u) * -1 * -1, 2.02, back + 0.1, 0.13, 0.03, 'M_TheaterGlow', hexc('#FFD873'))
            s = 1 if u > 0 else -1
            def drape(a, t, s=s, u=u):
                tie = 1.75; zc = 2.72 - t * (2.72 - 0.72)
                k2 = abs(zc - tie); wd = 0.34 + 0.62 * min(1, (k2 / 0.95)) ** 1.6 * (1.0 if zc > tie else 0.35)
                x = s * 2.48 - s * a * wd
                return (x, ybk - 0.2 + 0.05 * math.sin(a * 5 * 2 * math.pi), zc)
            cloth(kb, drape, 40, 14, 'M_TheaterWarm', folds(hexc('#C2373B'), 5))
            kb.rbox((s * 2.32, ybk - 0.13, 1.75), (0.42, 0.14, 0.09), 'M_Paint', GOLD, r=0.03)
    # ---------------------------------------------------------------- the left wing (u < 0: x > 0): the film picture, the display
    xa, xb = MAINW, hw; c = (xa + xb) / 2 + 0.02
    dw, dz0, dz1 = 3.3, 1.12, 2.62
    bricks(kb, xa, xb, 1.05, WING_H, WY, rng, holes=((c - dw / 2, c + dw / 2, dz0, dz1),))
    frame(kb, c, 3.92, 3.3, 1.86, WY, 0.16, 0.14); pic(kb, c - 1.65, c + 1.65, 2.99, 4.85, WY + 0.05, 'Camera')
    frame(kb, c, (dz0 + dz1) / 2, dw, dz1 - dz0, WY, 0.16, 0.14)
    kb.rbox((c, WY + 0.02, (dz0 + dz1) / 2), (0.08, 0.1, dz1 - dz0), 'M_Paint', hexc('#4A3A36'), r=0.02)
    yb = WY - 0.85
    kb.face([(c - dw / 2, yb, dz0), (c + dw / 2, yb, dz0), (c + dw / 2, yb, dz1), (c - dw / 2, yb, dz1)], 'M_TheaterWarm', hexc('#8A5F4C'), out=(0, 1, 0))
    kb.face([(c - dw / 2, yb, dz0), (c + dw / 2, yb, dz0), (c + dw / 2, WY, dz0), (c - dw / 2, WY, dz0)], 'M_TheaterWarm', hexc('#A8754F'), out=(0, 0, 1))
    kb.face([(c - dw / 2, yb, dz1), (c + dw / 2, yb, dz1), (c + dw / 2, WY, dz1), (c - dw / 2, WY, dz1)], 'M_TheaterWarm', hexc('#C99A66'), out=(0, 0, -1))
    for s in (-1, 1):
        kb.face([(c + s * dw / 2, yb, dz0), (c + s * dw / 2, WY, dz0), (c + s * dw / 2, WY, dz1), (c + s * dw / 2, yb, dz1)], 'M_TheaterWarm', hexc('#7A5243'), out=(-s, 0, 0))
        kb.rcyl((c + s * 0.8, yb + 0.45, dz1 - 0.04), 0.13, 0.04, 'M_TheaterGlow', GLOWC, n=14)
    # ---------------------------------------------------------------- the right wing: the ticket booth
    xa, xb = -hw, -MAINW; c = (xa + xb) / 2 - 0.02
    ww, wz0, wz1 = 2.5, 1.32, 3.3
    bricks(kb, xa, xb, 1.05, WING_H, WY, rng, holes=((c - 1.6, c + 1.6, 0, 4.0),))
    fy = WY + 0.36
    # cream case with an arched-corner opening
    op = [(c - ww / 2, wz0), (c + ww / 2, wz0)] + arc(c + ww / 2 - 0.45, wz1 - 0.45, 0.45, 0, H, 6) + arc(c - ww / 2 + 0.45, wz1 - 0.45, 0.45, H, 2 * H, 6)
    for s in (-1, 1):
        kb.rbox((c + s * (ww / 2 + 0.17), (WY - 0.4 + fy) / 2, 2.1), (0.36, fy - WY + 0.4, 4.2), 'M_Paint', CREAM, r=0.05)
        ox = s * (ww / 2 - 0.45)
        cor = [(c + s * ww / 2, wz1 + 0.02), (c + s * ww / 2, wz1 - 0.45)] + [(c + ox + s * math.cos(H * k / 6) * 0.45, wz1 - 0.45 + math.sin(H * k / 6) * 0.45) for k in range(1, 7)] + [(c + ox, wz1 + 0.02)]
        slab(kb, cor, WY - 0.2, fy - 0.02, 'M_Paint', DOORWOOD)
    kb.rbox((c, (WY - 0.4 + fy) / 2, 3.78), (ww + 0.6, fy - WY + 0.4, 0.96), 'M_Paint', CREAM, r=0.05)
    rim(kb, op, 0.1, WY + 0.1, fy - 0.03, 'M_Paint', DOORWOOD)
    for x in (-ww / 6, ww / 6):
        kb.fbox((c + x, WY + 0.18, (wz0 + wz1) / 2), (0.07, 0.07, wz1 - wz0), 'M_Paint', DOORWOOD)
    kb.fbox((c, WY + 0.18, 2.62), (ww, 0.07, 0.07), 'M_Paint', DOORWOOD)
    kb.rbox((c, fy - 0.35, 0.72), (ww + 0.5, 0.86, 1.1), 'M_Paint', DOORWOOD, r=0.04); kb.rbox((c, fy + 0.085, 0.74), (ww, 0.02, 0.62), 'M_Paint', shade(DOORWOOD, 0.1), r=0.01)
    kb.rbox((c, fy - 0.2, 1.29), (ww + 1.0, 1.3, 0.12), 'M_Paint', hexc('#B4713A'), r=0.04); kb.rbox((c, fy - 0.3, 0.17), (ww + 0.8, 1.1, 0.34), 'M_Paint', CREAM, r=0.05)
    yb = WY - 0.9
    kb.face([(c - 1.6, yb, 0.9), (c + 1.6, yb, 0.9), (c + 1.6, yb, 4), (c - 1.6, yb, 4)], 'M_TheaterWarm', hexc('#F2AE52'), out=(0, 1, 0))
    for s in (-1, 1):
        kb.face([(c + s * 1.3, yb, 1), (c + s * 1.3, WY, 1), (c + s * 1.3, WY, 3.5), (c + s * 1.3, yb, 3.5)], 'M_TheaterWarm', hexc('#D98F42'), out=(-s, 0, 0))
    kb.rcyl((c, yb + 0.35, 3.05), 0.26, 0.06, 'M_TheaterGlow', GLOWC, n=18)
    # behind the glass: a till, a notice, a menu card, tickets, flowers
    kb.rbox((c, yb + 0.03, 2.25), (0.4, 0.04, 0.34), 'M_Paint', CREAM, r=0.02); star(kb, c, 2.25, yb + 0.05, 0.11, 0.03)
    kb.rbox((c - 0.02, WY - 0.05, 1.5), (0.52, 0.4, 0.3), 'M_Paint', hexc('#4A3A36'), r=0.04); kb.rbox((c - 0.02, WY + 0.02, 1.72), (0.36, 0.06, 0.2), 'M_Paint', hexc('#5B4A44'), r=0.02)
    with kb.at(T(c + 0.95, WY + 0.32, 1.36) @ Rx(-0.2)):
        kb.fbox((0, 0, 0.17), (0.32, 0.02, 0.36), 'M_Paint', hexc('#FBF6EA'))
        for k in range(4):
            kb.fbox((0, 0.012, 0.27 - k * 0.06), (0.22, 0.004, 0.018), 'M_Paint', RED if k == 0 else hexc('#B9A996'))
    kb.rcyl((c - 0.95, WY + 0.25, 1.35), 0.1, 0.18, 'M_Paint', hexc('#FBF6EA'), n=12, r2=0.13)
    kb.blob((c - 0.95, WY + 0.25, 1.62), 0.17, hexc('#5FA043'), subdiv=1)
    flowers_on(kb, [(c - 0.95 + math.cos(a) * 0.13, WY + 0.27 + math.sin(a) * 0.12, 1.7 + 0.07 * math.sin(a * 3)) for a in [k * 0.9 for k in range(7)]], rng, r=0.075, cols=['#F59AB5', '#F7B6CB'])
    # the awning, its valance and the TICKETS sign
    awn_y = fy - 0.02
    with kb.at(T(0, awn_y, 0)):
        n, aw, zt2, dp, drop = 8, 3.5, 4.28, 1.05, 0.62
        for i in range(n):
            col = hexc('#C93A3C') if i % 2 == 0 else hexc('#FBF1E2')
            xa2 = c - aw / 2 + i * aw / n; xb2 = xa2 + aw / n; k0 = 0.92
            prof = [(0, zt2), (dp * 0.4, zt2 - drop * 0.18), (dp * 0.75, zt2 - drop * 0.52), (dp, zt2 - drop)]
            sq = lambda x, t: c + (x - c) * (k0 + (1.06 - k0) * t)
            for a in range(3):
                (y1, q1), (y2, q2) = prof[a], prof[a + 1]; t1, t2 = y1 / dp, y2 / dp
                q = [(sq(xa2, t1), y1, q1), (sq(xb2, t1), y1, q1), (sq(xb2, t2), y2, q2), (sq(xa2, t2), y2, q2)]
                kb.face(q, 'M_Paint', col, out=(0, 0.5, 1), smooth=True); kb.face(q, 'M_Paint', shade(col, -0.3), out=(0, -0.5, -1))
            xa3, xb3 = sq(xa2, 1), sq(xb2, 1); r = (xb3 - xa3) / 2; m = (xa3 + xb3) / 2
            pts = [(m + r, zt2 - drop), (m - r, zt2 - drop)] + [(m - math.cos(math.pi * k / 7) * r, zt2 - drop - 0.12 - math.sin(math.pi * k / 7) * r * 0.75) for k in range(8)]
            slab(kb, pts, dp - 0.03, dp + 0.02, 'M_Paint', col, back=True)
        for s in (-1, 1):
            q = [(sq(c + s * aw / 2, y / dp), y, zz) for y, zz in prof] + [(sq(c + s * aw / 2, 0), 0, zt2 - drop)]
            kb.face(q, 'M_Paint', hexc('#C93A3C'), out=(s, 0, 0)); kb.face(q, 'M_Paint', hexc('#8E2A2C'), out=(-s, 0, 0))
    sy = fy + 0.12
    o = rrect(c, 4.72, 2.75, 0.86, 0.4, 7)
    slab(kb, o, WY, sy, 'M_TheaterLetter', hexc('#FBEFD6'), side=GOLD_D); rim(kb, o, 0.11, sy - 0.04, sy + 0.08, 'M_Paint', GOLD)
    text(kb, 'TICKETS', c, 4.72, sy, 0.42, 'M_Paint', hexc('#8C2024'), 0.05, width=2.05, font=BOLD)
    # the wings' slate bases
    for s in (-1, 1):
        a, b = sorted((s * MAINW, s * (hw + 0.06)))
        parts = [(a, b)] if s > 0 else [(a, -hw + 0.55), (b - 0.62, b)]
        for p, q in parts:
            kb.rbox(((p + q) / 2, WY + 0.03, 0.53), (q - p, 0.2, 1.06), 'M_Paint', SLATE, r=0.03)
    o = finish(kb, 'theater_building')
    return o, dict(w=BW, d=BD, main=MAINW, main_h=MAIN_H, wing_h=WING_H, wing_y=WY, step=STEP, display=[round((MAINW + hw) / 2 + 0.02, 3), dz0, round(WY - 0.42, 3)], booth=[round(c, 3), round(fy, 3)], door_y=ybk, canopy=[5.7, 2.35, z])


def steps():
    """The two curved steps up to the doors."""
    kb = KB()
    for w, d, z0, z1, col in ((6.0, 2.45, 0, 0.15, hexc('#EADCC4')), (4.35, 1.85, 0.15, 0.3, hexc('#F4E8D2'))):
        n = 36
        def ln(off):
            return [(math.copysign(abs(math.cos(math.pi * k / n)) ** 0.7, math.cos(math.pi * k / n)) * (w + off), 0.0 + max(0, math.sin(math.pi * k / n)) ** 0.75 * (d + off)) for k in range(n + 1)]
        a, b = ln(0), ln(-0.05)
        for i in range(n):
            m = Vector((a[i][0] + a[i + 1][0], a[i][1] + a[i + 1][1], 0))
            kb.face([(*a[i], z0), (*a[i + 1], z0), (*a[i + 1], z1 - 0.04), (*a[i], z1 - 0.04)], 'M_Paint', shade(col, -0.1), out=m, smooth=True)
            kb.face([(*a[i], z1 - 0.04), (*a[i + 1], z1 - 0.04), (*b[i + 1], z1), (*b[i], z1)], 'M_Paint', shade(col, 0.1), out=(m.x, m.y, 3), smooth=True)
        kb.face([(x, y, z1) for x, y in b], 'M_Paint', col, out=(0, 0, 1))
    kb.fbox((0, -0.35, 0.15), (5.4, 0.8, 0.3), 'M_Paint', hexc('#F4E8D2'))
    return finish(kb, 'theater_steps'), {}


def topiary():
    kb = KB(); rng = random.Random(3)
    prof = [(0.30, 0), (0.34, 0.06), (0.32, 0.1), (0.45, 0.5), (0.47, 0.66), (0.53, 0.68), (0.53, 0.8), (0.47, 0.8)]
    for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
        if abs(z1 - z0) < 1e-4:
            kb.rcyl((0, 0, z0 - 0.005), max(r0, r1), 0.01, 'M_Paint', CREAM, n=24)
        else:
            kb.rcyl((0, 0, z0), r0, z1 - z0, 'M_Paint', CREAM, n=24, r2=r1, caps=False)
    kb.rcyl((0, 0, 0.74), 0.47, 0.02, 'M_Paint', hexc('#6B4A32'), n=20)
    kb.sphere((0, 0, 1.22), 0.5, 'M_LeafBlob', hexc('#5E9A35'), subdiv=2)
    for k in range(70):
        z = 1 - 2 * (k + 0.5) / 70; r = math.sqrt(1 - z * z); a = k * 2.39996
        if z < -0.75: continue
        kb.sphere((math.cos(a) * r * 0.5, math.sin(a) * r * 0.5, 1.22 + z * 0.5), 0.12, 'M_LeafBlob', shade(hexc('#7DB83E'), rng.uniform(-0.22, 0.12)), subdiv=1, scale=(1, 1, 0.8))
    with kb.at(T(0, 0.36, 0.36) @ Rx(-0.28)):
        star(kb, 0, 0.0, 0.0, 0.15, 0.09)
    return finish(kb, 'theater_topiary'), {}


# ================================================================== the hall
# (floor centre, +Y towards the door; x > 0 is on the left as you come in facing the stage)
HALL = dict(hw=10.4, hd=7.3, h=7.7,
            stage_top=0.792, screen=[0.0, 3.42, -6.662, 8.36, 4.7025],          # centre x, centre z, y, width, height (16:9)
            rows=[-2.0, -0.8, 0.4, 1.6], seat_pitch=0.95, block=1.5, seats=5, seat_top=0.52,
            halfwall=3.1, gate=1.35, door_w=2.6)
PEACH = hexc('#F5DCC2'); PEACH_L = hexc('#FAE8D2'); WAIN = hexc('#7C4728'); WAIN_D = hexc('#633620'); BEAM = hexc('#8A5230'); BEAM_D = hexc('#6E3E24')
HGOLD = hexc('#E9B04C'); PILL = hexc('#F4DDBB'); SEAT = hexc('#B5203A'); SEAT_D = hexc('#951A30'); SEAT_L = hexc('#C93550')
CARPET = hexc('#B02A3B'); CARPET_D = hexc('#8F2232'); TILE = hexc('#E6CAA8'); OAKW = hexc('#C08443'); STAGEW = hexc('#DDA25F'); CURT = hexc('#BE1E30')
PLANT = hexc('#6DBB3C')


def q_up(kb, x0, x1, y0, y1, z, col, mat='M_Paint'):
    kb.face([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], mat, col, out=(0, 0, 1))


def carpet(kb, x0, x1, y0, y1, z=0.012):
    q_up(kb, x0, x1, y0, y1, z, CARPET)
    for a, b, zz, c in ((0.12, 0.2, 0.004, HGOLD),):
        for p in (((x0 + a), (x0 + b), y0 + a, y1 - a), ((x1 - b), (x1 - a), y0 + a, y1 - a), (x0 + a, x1 - a, y0 + a, y0 + b), (x0 + a, x1 - a, y1 - b, y1 - a)):
            q_up(kb, *p, z + zz, c)
    for a, b in ((x0, x0 + 0.05), (x1 - 0.05, x1)):
        q_up(kb, a, b, y0, y1, z + 0.002, CARPET_D)


def wainscot(kb, L, h=1.55, d=0.06):
    """Dark panelling along a +Y wall from x = -L/2 to L/2."""
    kb.fbox((0, d / 2, h / 2), (L, d, h), 'M_Paint', WAIN, skip=('-y',))
    kb.rbox((0, d + 0.04, h), (L, 0.16, 0.1), 'M_Paint', shade(WAIN, 0.16), r=0.03); kb.rbox((0, d + 0.02, 0.1), (L, 0.1, 0.2), 'M_Paint', WAIN_D, r=0.02)
    n = max(1, int(round(L / 0.62)))
    for k in range(1, n):
        kb.fbox((-L / 2 + k * L / n, d + 0.004, h / 2 + 0.05), (0.03, 0.012, h - 0.3), 'M_Paint', WAIN_D, skip=('-y',))


def pilaster(kb, z1, w=0.72, d=0.34):
    kb.rbox((0, d / 2, 0.85), (w + 0.12, d + 0.1, 1.7), 'M_Paint', BEAM, r=0.03); kb.rbox((0, d / 2, 1.72), (w + 0.2, d + 0.18, 0.18), 'M_Paint', HGOLD, r=0.04)
    kb.rbox((0, d / 2, (1.75 + z1) / 2), (w, d, z1 - 1.75), 'M_Paint', PILL, r=0.05)
    kb.rbox((0, d / 2, z1 - 0.05), (w + 0.16, d + 0.16, 0.34), 'M_Paint', HGOLD, r=0.05); kb.rbox((0, d / 2, z1 + 0.15), (w + 0.28, d + 0.28, 0.12), 'M_Paint', shade(HGOLD, 0.18), r=0.04)


ARCH_Z = 5.35
PIL_Y = (-3.35, 0.75, 4.6)          # the side pilasters and their arches


def hall():
    """What always stays: floor, carpets, the back and side walls with their pilasters and the springing of the arches."""
    H = HALL; hw, hd, h = H['hw'], H['hd'], H['h']; kb = KB(); rng = random.Random(5)
    # ---- floor: warm tiles
    kb.fbox((0, 0, -0.06), (2 * hw, 2 * hd, 0.1), 'M_Paint', shade(TILE, -0.16))
    ts = 0.9; nx, ny = int(math.ceil(2 * hw / ts)), int(math.ceil(2 * hd / ts))
    for i in range(nx):
        for j in range(ny):
            a, b = -hw + i * ts + 0.012, min(hw, -hw + (i + 1) * ts) - 0.012; c, d = -hd + j * ts + 0.012, min(hd, -hd + (j + 1) * ts) - 0.012
            if b > a and d > c: q_up(kb, a, b, c, d, 0.0, shade(TILE, rng.uniform(-0.045, 0.04)))
    # ---- the centre carpet (stage to the gate, and on to the door), the side carpets with their lit kerbs
    carpet(kb, -1.05, 1.05, -3.7, H['halfwall'] - 0.3); carpet(kb, -1.25, 1.25, H['halfwall'] + 0.3, hd - 0.15)
    for s in (-1, 1):
        a, b = sorted((s * 6.55, s * 8.5))
        carpet(kb, a, b, -3.7, H['halfwall'] - 0.3)
        kb.rbox((s * 8.78, -0.5, 0.1), (0.5, 6.4, 0.24), 'M_Paint', PEACH_L, r=0.05)
        for k in range(7):
            kb.rbox((s * 8.78, -3.3 + k * 0.93, 0.225), (0.2, 0.36, 0.03), 'M_TheaterGlow', GLOWC, r=0.012, segs=1)
    # ---- walls
    kb.fbox((0, -hd - 0.06, h / 2), (2 * hw + 0.24, 0.12, h), 'M_Paint', PEACH)
    for s in (-1, 1):
        kb.fbox((s * (hw + 0.06), 0, h / 2), (0.12, 2 * hd, h), 'M_Paint', PEACH)
        with kb.at(T(s * hw, 0, 0) @ Rz(s * math.pi / 2)):
            wainscot(kb, 2 * hd)
            kb.rbox((0, 0.05, 5.28), (2 * hd, 0.1, 0.12), 'M_Paint', BEAM, r=0.03)
            for y in PIL_Y:
                with kb.at(T((s * y), 0, 0)):
                    pilaster(kb, ARCH_Z)
        # the springing of the arches: a brown corbel curving out from each pilaster up to the (cut) ceiling
        for y in PIL_Y:
            sx, z0, w = 1.45, ARCH_Z + 0.21, 0.5; X = lambda k: s * (hw - k)
            cur = [(0.36 + (sx - 0.36) * (1 - math.cos(math.pi / 2 * k / 12)), z0 + (h - z0) * math.sin(math.pi / 2 * k / 12)) for k in range(13)]
            for yy, o in ((y - w / 2, -1), (y + w / 2, 1)):
                for (a0, b0), (a1, b1) in zip(cur, cur[1:]):
                    kb.face([(X(0), yy, b0), (X(a0), yy, b0), (X(a1), yy, b1), (X(0), yy, b1)], 'M_Paint', BEAM, out=(0, o, 0))
            for (a0, b0), (a1, b1) in zip(cur, cur[1:]):
                kb.face([(X(a0), y - w / 2, b0), (X(a1), y - w / 2, b1), (X(a1), y + w / 2, b1), (X(a0), y + w / 2, b0)], 'M_Paint', shade(BEAM, 0.12), out=(-s, 0, -0.6), smooth=True)
            q_up(kb, min(X(0), X(sx)), max(X(0), X(sx)), y - w / 2, y + w / 2, h, BEAM_D)
    with kb.at(T(0, -hd, 0)):
        for s in (-1, 1):
            with kb.at(T(s * 9.1, 0, 0)):
                wainscot(kb, 2.6)
    return finish(kb, 'theater_hall'), {}


def hall_front():
    """The door wall seen from inside (the fixed view takes it away)."""
    H = HALL; hw, hd, h = H['hw'], H['hd'], H['h']; kb = KB(); dw = H['door_w'] / 2 + 0.15
    with kb.at(T(0, hd, 0) @ Rz(math.pi)):
        for s in (-1, 1):
            a, b = sorted((s * dw, s * (hw + 0.12))); kb.fbox(((a + b) / 2, -0.06, h / 2), (b - a, 0.12, h), 'M_Paint', PEACH)
            with kb.at(T((a + b) / 2, 0, 0)):
                wainscot(kb, b - a)
        kb.fbox((0, -0.06, (3.0 + h) / 2), (2 * dw, 0.12, h - 3.0), 'M_Paint', PEACH)
        kb.rbox((0, 0.05, 3.08), (2 * dw + 0.4, 0.2, 0.24), 'M_Paint', PILL, r=0.04)
        star(kb, 0, 3.75, 0.0, 0.4, 0.12)
        for s in (-1, 1):
            kb.rbox((s * (dw + 0.06), 0.05, 1.5), (0.24, 0.2, 3.0), 'M_Paint', PILL, r=0.04)
            x = s * dw / 2
            kb.rbox((x, 0.0, 1.48), (dw - 0.04, 0.1, 2.94), 'M_Paint', DOORWOOD, r=0.02)
            kb.rbox((x, 0.055, 1.9), (dw - 0.4, 0.03, 1.8), 'M_TheaterWarm', hexc('#FFE2AE'), r=0.02)
            star(kb, x, 1.95, 0.07, 0.2, 0.03, col=HGOLD)
            kb.rod((s * 0.16, 0.14, 1.0), (s * 0.16, 0.14, 1.6), 0.035, 'M_Paint', HGOLD)
    return finish(kb, 'theater_hall_front'), {}


def hall_ceiling():
    H = HALL; hw, hd, h = H['hw'], H['hd'], H['h']; kb = KB()
    kb.fbox((0, 0, h + 0.75), (2 * hw + 0.24, 2 * hd + 0.24, 0.12), 'M_Paint', PEACH_L)
    for s in (-1, 1):
        kb.fbox((s * (hw + 0.06), 0, h + 0.35), (0.12, 2 * hd, 0.72), 'M_Paint', PEACH); kb.fbox((0, s * (hd + 0.06), h + 0.35), (2 * hw + 0.24, 0.12, 0.72), 'M_Paint', PEACH)
    for y in PIL_Y:
        kb.rbox((0, y, h + 0.02), (2 * (hw - 2.6), 0.46, 0.44), 'M_Paint', BEAM, r=0.05)
    for x in (-4.6, 0, 4.6):
        kb.rbox((x, 0.6, h + 0.35), (0.36, 2 * hd - 1.6, 0.4), 'M_Paint', BEAM_D, r=0.05)
    return finish(kb, 'theater_hall_ceiling'), {}


def stage_front(x, off=0.0):
    """The curved front edge of the stage (y at x)."""
    H = HALL; t = min(1.0, abs(x) / 7.35)          # (in the stage's own drawing scale, see SK)
    return -H['hd'] + 1.75 + 1.35 * math.sqrt(max(0.0, 1 - t * t)) ** 0.9 + off


SK = 1.1          # the stage is drawn at 1 : 1.1 round the middle of the back wall


def stage():
    H = HALL; hd = H['hd']; top = H['stage_top'] / SK; kb = KB(); kb.M = T(0, -hd, 0) @ S(SK, SK, SK) @ T(0, hd, 0); hx = 7.35; rng = random.Random(9)
    n = 48; xs = [-hx + 2 * hx * k / n for k in range(n + 1)]
    yb = -hd
    # ---- the platform: planks, a rounded nosing, panelled front
    pw = 0.42; m = int(math.ceil((hd - 3.9) / pw)) + 8
    for i in range(n):
        x0, x1 = xs[i], xs[i + 1]
        fy0, fy1 = stage_front(x0), stage_front(x1)
        kb.face([(x0, yb, top), (x1, yb, top), (x1, fy1, top), (x0, fy0, top)], 'M_Paint', STAGEW if (i // 2) % 2 else shade(STAGEW, -0.05), out=(0, 0, 1))
        o = Vector((-(fy1 - fy0), x1 - x0, 0))
        for (o0, z0), (o1, z1), c in (((0.0, top), (0.09, top - 0.03), shade(STAGEW, 0.12)), ((0.09, top - 0.03), (0.09, top - 0.13), shade(STAGEW, -0.12)), ((0.09, top - 0.13), (0.0, top - 0.16), BEAM_D), ((0.0, top - 0.16), (0.0, 0.0), WAIN)):
            kb.face([(x0, fy0 + o0, z0), (x1, fy1 + o0, z0), (x1, fy1 + o1, z1), (x0, fy0 + o1, z1)], 'M_Paint', c, out=(o.x, o.y, 0.4 if z1 > top - 0.05 else 0), smooth=True)
    for s in (-1, 1):
        kb.fbox((s * (hx - 0.05), (yb + stage_front(hx)) / 2, top / 2), (0.1, stage_front(hx) - yb, top), 'M_Paint', WAIN)
    for k in range(1, 12):
        x = -hx + 2 * hx * k / 12; d = (stage_front(x + 0.05) - stage_front(x - 0.05)) / 0.1
        with kb.at(T(x, stage_front(x), 0) @ Rz(math.atan(d))):
            kb.rbox((0, 0.02, 0.29), (0.12, 0.07, 0.58), 'M_Paint', WAIN_D, r=0.02)
    # ---- six footlights
    for x in (-3.9, -2.45, -1.15, 1.15, 2.45, 3.9):
        y = stage_front(x) - 0.3
        kb.rcyl((x, y, top), 0.15, 0.05, 'M_Paint', HGOLD, n=16); kb.rcyl((x, y, top + 0.05), 0.09, 0.05, 'M_Paint', shade(HGOLD, -0.1), n=14)
        kb.sphere((x, y, top + 0.23), 0.155, 'M_TheaterGlobe', GLOWC, subdiv=3)
    # ---- the red backcloth behind the screen
    cloth(kb, lambda s, t: (-5.4 + 10.8 * s, yb + 0.22 + 0.07 * math.sin(s * 30 * 2 * math.pi), 5.75 - t * (5.75 - top)), 240, 1, 'M_Paint', folds(hexc('#8E1626'), 30, 0.36, 0.0))
    # ---- the screen's frame (the screen itself is the game's own quad)
    sx, sz, sy, sw, sh = [v / SK for v in H['screen']]; sy = -hd + (H['screen'][2] + hd) / SK
    kb.rbox((sx, sy - 0.12, sz), (sw + 0.34, 0.2, sh + 0.34), 'M_Paint', hexc('#4B4A55'), r=0.08, segs=3)
    rim(kb, rrect(sx, sz, sw + 0.5, sh + 0.5, 0.18, 5), 0.14, sy - 0.1, sy + 0.1, 'M_Paint', hexc('#B98A45'))
    rim(kb, rrect(sx, sz, sw + 0.24, sh + 0.24, 0.08, 4), 0.13, sy - 0.1, sy + 0.05, 'M_Paint', hexc('#5C5B68'))
    for a in (-1, 1):
        for b in (-1, 1):
            kb.rbox((sx + a * (sw / 2 + 0.17), sy + 0.03, sz + b * (sh / 2 + 0.17)), (0.34, 0.2, 0.34), 'M_Paint', HGOLD, r=0.06)
    kb.rbox((0, sy - 0.1, (top + sz - sh / 2 - 0.2) / 2), (6.4, 0.3, sz - sh / 2 - 0.2 - top), 'M_Paint', shade(WAIN, -0.1), r=0.03)
    # ---- the proscenium: cream piers and a stepped arch, gold rims
    yf = yb + 1.55; ydp = 0.7
    IX, OX = 5.35, 6.75; zs = 4.75
    inner = [(IX, top), (IX, zs)]; outer = [(OX, top), (OX, zs)]
    k1 = 12
    for k in range(1, k1 + 1):
        a = math.pi / 2 * k / k1
        inner.append((IX - 1.5 * (1 - math.cos(a)), zs + 1.25 * math.sin(a))); outer.append((OX - 1.75 * (1 - math.cos(a)), zs + 1.75 * math.sin(a)))
    # (the raised middle of the arch)
    inner += [(3.4, 6.0), (3.0, 6.0), (2.0, 6.0), (0.0, 6.0)]; outer += [(3.75, 6.5), (3.2, 6.82), (2.2, 6.98), (0.0, 7.02)]
    for s in (-1, 1):
        I = [(s * x, z) for x, z in inner]; O = [(s * x, z) for x, z in outer]
        for i in range(len(I) - 1):
            q = [I[i], I[i + 1], O[i + 1], O[i]]
            kb.face([(x, yf, z) for x, z in q], 'M_Paint', hexc('#D9B394'), out=(0, 1, 0))
            for L, o, c in ((I, -1, PILL), (O, 1, PEACH_L)):
                nn = Vector((-(L[i + 1][1] - L[i][1]), 0, L[i + 1][0] - L[i][0])); mid = Vector((L[i][0], 0, L[i][1] - 3))
                if nn.dot(Vector((s * 1.0, 0, 0.6))) * o < 0: nn = -nn
                kb.face([(L[i][0], yf - ydp, L[i][1]), (L[i + 1][0], yf - ydp, L[i + 1][1]), (L[i + 1][0], yf, L[i + 1][1]), (L[i][0], yf, L[i][1])], 'M_Paint', c, out=nn, smooth=True)
        turn = 1 if s > 0 else -1
        def edge(L, w, side):      # a cream rim along an edge line, grown to the given side
            pts = L if (s > 0) == (side > 0) else L[::-1]
            rim(kb, pts, w, yf - 0.02, yf + 0.13, 'M_Paint', PILL, closed=False)
        edge(I, 0.26, -1); edge(O, 0.24, 1)
        rim(kb, (O if s > 0 else O[::-1]), 0.07, yf + 0.06, yf + 0.17, 'M_Paint', HGOLD, closed=False)
        # the pier: panel, base, gold cap at the springing
        cx = s * (IX + OX) / 2; w = OX - IX
        kb.rbox((cx, yf - 0.28, top + 0.22), (w + 0.2, 0.95, 0.46), 'M_Paint', PILL, r=0.05); kb.rbox((cx, yf - 0.28, top + 0.5), (w + 0.1, 0.88, 0.1), 'M_Paint', HGOLD, r=0.03)
        kb.rbox((cx, yf - 0.28, zs - 0.12), (w + 0.16, 0.92, 0.2), 'M_Paint', HGOLD, r=0.05); kb.rbox((cx, yf - 0.28, zs + 0.06), (w + 0.3, 1.02, 0.18), 'M_Paint', PILL, r=0.05)
        # laurel leaves beside the medallion
        for k in range(4):
            for q in (-1, 1):
                px, pz = s * (1.22 + k * 0.27), 6.42 - k * 0.02 + q * 0.1
                ang = s * (0.0) + q * s * 0.6
                L = [(px + (math.cos(ang) * a * 0.2 - math.sin(ang) * b * 0.075) * 1, pz + (math.sin(ang) * a * 0.2 + math.cos(ang) * b * 0.075)) for a, b in ((-1, 0), (-0.3, 1), (0.5, 0.8), (1, 0), (0.5, -0.8), (-0.3, -1))]
                slab(kb, L, yf, yf + 0.06, 'M_Paint', HGOLD)
    # the medallion with its star
    cz = 6.5; c = arc(0, cz, 0.92, 0, 2 * math.pi, 40)[:-1]
    slab(kb, c, yf - 0.2, yf + 0.16, 'M_Paint', hexc('#E3BE9A'), side=PILL); rim(kb, c, 0.2, yf + 0.1, yf + 0.36, 'M_Paint', HGOLD)
    star(kb, 0, cz - 0.02, yf + 0.16, 0.62, 0.2, col=shade(HGOLD, 0.1))
    # ---- the tied side curtains
    yc = yb + 0.72
    for s in (-1, 1):
        def side(a, t, s=s):
            z = 5.92 - t * (5.92 - top - 0.02); tie = 2.35
            u = (z - tie) / (5.92 - tie) if z > tie else (tie - z) / (tie - top)
            w = 0.72 + (0.72 * u ** 1.5 if z > tie else 0.42 * math.sin(min(1, u * 1.25) * math.pi / 2))
            f = 0.10 + 0.04 * u
            return (s * (5.62 - a * w), yc + f * math.sin(a * 7 * 2 * math.pi) + (0.10 * (1 - u) if z > tie else 0.08), z)
        cloth(kb, side, 84, 26, 'M_Paint', folds(CURT, 7, 0.42, 0.06))
        E_ = [side(1.0, t / 26) for t in range(27)]
        for a, b in zip(E_, E_[1:]):
            kb.rod((a[0], a[1] + 0.03, a[2]), (b[0], b[1] + 0.03, b[2]), 0.032, 'M_Paint', HGOLD, n=6)
        kb.rbox((s * 5.27, yc + 0.15, 2.37), (0.86, 0.34, 0.15), 'M_Paint', HGOLD, r=0.06)
        for k, (dx, L) in enumerate(((-0.13, 0.62), (0.14, 0.78))):
            x = s * (5.08 + dx); zt = 2.32
            kb.rod((x, yc + 0.34, zt), (x, yc + 0.36, zt - L), 0.028, 'M_Paint', shade(HGOLD, -0.08), n=6)
            kb.sphere((x, yc + 0.36, zt - L), 0.085, 'M_Paint', HGOLD, subdiv=2); kb.rcyl((x, yc + 0.36, zt - L - 0.42), 0.115, 0.36, 'M_Paint', HGOLD, n=12, r2=0.07)
    # ---- the valance: five swags with a gold hem
    for cx, w, dr, y in ((-4.1, 2.8, 0.62, 0.0), (4.1, 2.8, 0.62, 0.0), (-2.15, 2.3, 0.36, 0.06), (2.15, 2.3, 0.36, 0.06), (0.0, 2.9, 0.44, 0.12)):
        yy = yb + 1.0 + y; ztop = 6.12
        def sw(a, t, cx=cx, w=w, dr=dr, yy=yy):
            g = math.sin(math.pi * a) ** 0.8 if 0 < a < 1 else 0.0
            return (cx + (a - 0.5) * w * (1 - 0.10 * t * (1 - g)), yy + 0.05 + 0.055 * math.sin(t * 4.5 * 2 * math.pi) * (0.3 + 0.7 * g) + 0.1 * g * t, ztop - (0.16 + dr * g) * t)
        def cc(a, t):
            return shade(CURT, -0.30 + 0.36 * (0.5 + 0.5 * math.sin(t * 4.5 * 2 * math.pi)) - 0.1 * abs(a - 0.5))
        cloth(kb, sw, 24, 22, 'M_Paint', cc)
        E_ = [sw(k / 24, 1.0) for k in range(25)]
        for a, b in zip(E_, E_[1:]):
            kb.rod((a[0], a[1] + 0.02, a[2]), (b[0], b[1] + 0.02, b[2]), 0.045, 'M_Paint', HGOLD, n=6)
    # the pelmet: fills the arch over the swags
    kb.fbox((0, yb + 0.95, 6.2), (7.0, 0.1, 0.5), 'M_Paint', hexc('#7E1424'))
    return finish(kb, 'theater_stage'), dict(proscenium_y=round(-hd + (yf + hd) * SK, 3), opening=round(IX * SK, 3), outer=round(OX * SK, 3), half=round(hx * SK, 3), front=[[round(x * SK, 3), round(-hd + (stage_front(x) + hd) * SK, 3)] for x in [-hx + 2 * hx * k / 16 for k in range(17)]])


def seat_at(kb, x):
    st = HALL['seat_top']
    kb.rbox((x, 0.06, st - 0.09), (0.78, 0.66, 0.2), 'M_Paint', SEAT, r=0.085, segs=3)
    kb.rbox((x, 0.03, st - 0.23), (0.7, 0.54, 0.1), 'M_Paint', SEAT_D, r=0.03)
    # the back: a soft, rounded pad leaning back a little
    with kb.at(T(x, -0.3, st - 0.12) @ Rx(0.13)):
        o = [(-0.39, 0), (0.39, 0), (0.41, 0.5)] + arc(0.21, 0.62, 0.2, 0.0, math.pi / 2, 5) + arc(-0.21, 0.62, 0.2, math.pi / 2, math.pi, 5) + [(-0.41, 0.5)]
        tmp = bmesh.new(); vs = [tmp.verts.new((p[0], -0.1, p[1])) for p in o]; ws = [tmp.verts.new((p[0], 0.09, p[1])) for p in o]
        tmp.faces.new(vs); tmp.faces.new(ws[::-1])
        for i in range(len(o)): tmp.faces.new([vs[i], ws[i], ws[(i + 1) % len(o)], vs[(i + 1) % len(o)]])
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces); kb._soften(tmp, 0.06, 2)
        kb.merge(tmp, 'M_Paint', SEAT, None, keep=True, colfn=lambda c, n: SEAT_L if n.z > 0.6 else SEAT)


def arm_at(kb, x, lamp=0):
    kb.rbox((x, 0.0, 0.33), (0.1, 0.5, 0.66), 'M_Paint', shade(OAKW, -0.3), r=0.025)
    kb.rbox((x, 0.02, 0.7), (0.15, 0.62, 0.09), 'M_Paint', OAKW, r=0.035, segs=2)
    if lamp:
        kb.rbox((x + lamp * 0.05, -0.08, 0.33), (0.13, 0.56, 0.64), 'M_Paint', OAKW, r=0.03)
        kb.rcyl((x + lamp * 0.12, 0.02, 0.42), 0.075, 0.05, 'M_Paint', HGOLD, n=12, axis=Ry(lamp * math.pi / 2)); kb.sphere((x + lamp * 0.22, 0.02, 0.42), 0.09, 'M_TheaterGlobe', GLOWC, subdiv=2)


def row(side):
    """Five seats and their arms; the lamp at the centre aisle's end.  Faces the stage: +Y is where you look."""
    kb = KB(); n, p = HALL['seats'], HALL['seat_pitch']; w = n * p
    for k in range(n):
        seat_at(kb, -w / 2 + (k + 0.5) * p)
    for k in range(n + 1):
        arm_at(kb, -w / 2 + k * p, lamp=side if (k == 0 and side < 0) or (k == n and side > 0) else 0)
    return finish(kb, 'theater_row_' + ('l' if side < 0 else 'r')), dict(seats=n, pitch=p, top=HALL['seat_top'])


def halfwalls():
    """The low cream walls between the foyer and the seats, rounded where the gate is."""
    H = HALL; kb = KB(); y = H['halfwall']; hh = 1.3; hw = H['hw']; g = H['gate']
    for s in (-1, 1):
        o = [(s * hw, 0), (s * (g + 0.28), 0), (s * (g + 0.28), hh - 0.35)] + [(s * (g + 0.28 + 0.35 * (1 - math.cos(math.pi / 2 * k / 6))), hh - 0.35 + 0.35 * math.sin(math.pi / 2 * k / 6)) for k in range(1, 7)] + [(s * hw, hh)]
        slab(kb, o, y - 0.13, y + 0.13, 'M_Paint', PEACH_L, back=True)
        # the capping
        L = o[2:]
        for a, b in zip(L, L[1:]):
            kb.prism([(a[0], y - 0.19, a[1]), (b[0], y - 0.19, b[1]), (b[0], y + 0.19, b[1]), (a[0], y + 0.19, a[1])], ((b[1] - a[1]) * 0, 0, 0.08), 'M_Paint', CREAM)
        for f in (-1, 1):
            kb.rbox((s * (hw + g + 0.3) / 2, y + f * 0.15, 0.24), (hw - g - 0.3, 0.06, 0.48), 'M_Paint', WAIN, r=0.02)
        kb.rbox((s * (g + 0.13), y, 0.52), (0.26, 0.36, 1.04), 'M_Paint', hexc('#5A5560'), r=0.05)
    return finish(kb, 'theater_halfwalls'), dict(top=hh)


def gate():
    """One leaf of the low double doors, hinged at x = 0 and reaching to +X."""
    kb = KB(); w = HALL['gate'] - 0.02; h = 0.98
    kb.rbox((w / 2, 0, h / 2 + 0.06), (w, 0.09, h), 'M_Paint', DOORWOOD, r=0.03)
    for y in (-1, 1):
        for z in (0.36, 0.76):
            kb.rbox((w / 2 - 0.04, y * 0.045, z), (w - 0.42, 0.03, 0.31), 'M_Paint', PEACH_L, r=0.012, segs=1)
        kb.rod((w - 0.12, y * 0.09, 0.42), (w - 0.12, y * 0.09, 0.72), 0.032, 'M_Paint', HGOLD, n=8)
    return finish(kb, 'theater_gate'), {}


def sconce():
    kb = KB()
    kb.rcyl((0, 0, 0), 0.2, 0.05, 'M_Paint', HGOLD, n=20, axis='y'); kb.rcyl((0, 0.04, 0), 0.13, 0.05, 'M_Paint', shade(HGOLD, 0.15), n=18, axis='y')
    P_ = [(0, 0.08 + 0.34 * math.sin(a), -0.0 - 0.17 * math.sin(a * 1.0) + 0.30 * (1 - math.cos(a)) / 2 * 1.6) for a in [math.pi * 0.62 * k / 9 for k in range(10)]]
    for a, b in zip(P_, P_[1:]):
        kb.rod(a, b, 0.05, 'M_Paint', HGOLD, n=8)
    e = P_[-1]
    kb.rcyl((e[0], e[1], e[2] - 0.02), 0.08, 0.1, 'M_Paint', HGOLD, n=14, r2=0.15); kb.sphere((e[0], e[1], e[2] + 0.28), 0.25, 'M_TheaterGlobe', GLOWC, subdiv=3)
    return finish(kb, 'theater_sconce'), dict(globe=[0, round(e[1], 3), round(e[2] + 0.28, 3)])


def banner(kind):
    kb = KB(); w, h = 1.25, 3.0
    kb.rod((-w / 2 - 0.2, 0.1, 0), (w / 2 + 0.2, 0.1, 0), 0.045, 'M_Paint', DOORWOOD, n=8)
    for s in (-1, 1):
        kb.sphere((s * (w / 2 + 0.23), 0.1, 0), 0.085, 'M_Paint', HGOLD, subdiv=2); kb.rcyl((s * (w / 2 - 0.1), 0, 0), 0.05, 0.12, 'M_Paint', HGOLD, n=10, axis='y')
    o = [(-w / 2, 0.02), (-w / 2, -h), (0, -h + 0.55), (w / 2, -h), (w / 2, 0.02)]
    slab(kb, o, 0.07, 0.1, 'M_Paint', hexc('#A01B30')); rim(kb, o, 0.13, 0.08, 0.125, 'M_Paint', HGOLD, round_=False)
    if kind == 'star':
        star(kb, 0, -1.25, 0.1, 0.38, 0.09, col=shade(HGOLD, 0.12))
    else:
        mask(kb, 0, -1.22, 0.1, 0.78, shade(HGOLD, 0.12), hexc('#7E1424'), True)
    return finish(kb, 'theater_banner_' + kind), {}


def plant():
    kb = KB(); rng = random.Random(4); WHITE = hexc('#FBF3E6')
    kb.rcyl((0, 0, 0), 0.24, 0.62, 'M_Paint', WHITE, n=22, r2=0.34); kb.rcyl((0, 0, 0.6), 0.37, 0.11, 'M_Paint', WHITE, n=22); kb.rcyl((0, 0, 0.66), 0.33, 0.055, 'M_Paint', hexc('#5B3B26'), n=18)
    for k in range(4):
        a = k * 1.7; kb.rod((0.04 * math.cos(a), 0.04 * math.sin(a), 0.66), (0.09 * math.cos(a), 0.09 * math.sin(a), 1.1), 0.028, 'M_LeafBlob', hexc('#4C7F2C'), n=5)
    for ring, (nn, z, tilt, L, W) in enumerate(((6, 0.82, 0.25, 0.62, 0.5), (6, 0.98, 0.7, 0.62, 0.52), (4, 1.08, 1.1, 0.6, 0.5), (1, 1.1, 1.5, 0.62, 0.46))):
        for k in range(nn):
            leaf(kb, (0, 0, z), k * 2 * math.pi / nn + ring * 0.55, tilt + rng.uniform(-0.08, 0.08), L, W, shade(PLANT, rng.uniform(-0.12, 0.16)))
    return finish(kb, 'theater_plant'), {}


def popcorn():
    """The popcorn bucket, a stand-in for the pictures here: the game's is the Meshy one (make_theater_popcorn.py), 0.62 m high."""
    kb = KB(); rng = random.Random(2); n = 28
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n; c = hexc('#D02F36') if (i // 2) % 2 == 0 else hexc('#FFF3DE')
        p = lambda a, r, z: (math.cos(a) * r, math.sin(a) * r, z)
        kb.face([p(a0, 0.155, 0), p(a1, 0.155, 0), p(a1, 0.215, 0.4), p(a0, 0.215, 0.4)], 'M_Paint', c, out=(math.cos(a0), math.sin(a0), 0), smooth=True)
        sc = 0.025
        kb.face([p(a0, 0.215, 0.4), p(a1, 0.215, 0.4), p(a1, 0.219, 0.4 + (sc if i % 2 == 0 else 0)), p(a0, 0.219, 0.4 + (sc if i % 2 else 0))], 'M_Paint', c, out=(math.cos(a0), math.sin(a0), 0))
    for k in range(95):
        r = 0.2 * math.sqrt(rng.random()); a = rng.random() * 6.283; z = 0.41 + 0.16 * (1 - (r / 0.21) ** 2) + rng.uniform(-0.02, 0.02)
        c = shade(hexc(rng.choice(['#FFF1C4', '#FFE9A8', '#FFF7DE', '#FBD978'])), 0)
        for j in range(2):
            kb.sphere((math.cos(a) * r + rng.uniform(-0.016, 0.016), math.sin(a) * r + rng.uniform(-0.016, 0.016), z + rng.uniform(-0.01, 0.014)), rng.uniform(0.026, 0.036), 'M_Paint', c, subdiv=1)
    return finish(kb, 'theater_popcorn'), {}


def display_reel():
    """The film reel on its stand in the display window, with a curl of film and a little popcorn box."""
    kb = KB()
    kb.rbox((0, 0, 0.05), (1.0, 0.36, 0.1), 'M_Paint', hexc('#C9853F'), r=0.03)
    reel(kb, 0, 0.58, 0.0, 0.46, 0.1, col=hexc('#E4B66A'), hole=hexc('#5B3A2C'))
    filmstrip(kb, [(-0.35 - 0.1 * k, 0.17 + 0.05 * math.sin(k * 1.3)) for k in range(5)], 0.14, 0.02, 0.03, col=hexc('#D9A050'), hole=hexc('#5B3A2C'))
    return finish(kb, 'theater_reel'), {}


def jars():
    """Three glass candy jars after the team's picture (ArtSource/StarTheater/Images, "Trio de frascos"): blue and white twists,
    pink sugar hearts in the round one in front, yellow swirls; cream lids with a knob, a bow and a heart tag."""
    kb = KB(); rng = random.Random(6); white = hexc('#FFF6EA'); lidc = hexc('#F8E3C4')
    def shell(c, prof, mat, col, n=20):
        for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
            for i in range(n):
                a, b = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n; m = (a + b) / 2
                q = [(c[0] + math.cos(t) * r, c[1] + math.sin(t) * r, c[2] + z) for t, r, z in ((a, r0, z0), (b, r0, z0), (b, r1, z1), (a, r1, z1)) if r > 1e-4 or t == a]
                if len(q) > 2: kb.face(q, mat, col, out=(math.cos(m) * (z1 - z0), math.sin(m) * (z1 - z0), r0 - r1 + 1e-6), smooth=True)
    def twist(M, r, L, c0, c1):
        n, m = 8, 7
        with kb.at(M):
            for j in range(m):
                z0, z1 = -L / 2 + L * j / m, -L / 2 + L * (j + 1) / m; e = lambda z: r * math.sqrt(max(0.05, 1 - (abs(z) / (L / 2)) ** 6))
                for i in range(n):
                    a, b = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n; q = 0.55 * j
                    kb.face([(math.cos(a + q) * e(z0), math.sin(a + q) * e(z0), z0), (math.cos(b + q) * e(z0), math.sin(b + q) * e(z0), z0), (math.cos(b + q + .55) * e(z1), math.sin(b + q + .55) * e(z1), z1), (math.cos(a + q + .55) * e(z1), math.sin(a + q + .55) * e(z1), z1)], 'M_Paint', c0 if (i // 2) % 2 else c1, out=(math.cos((a + b) / 2 + q + .27), math.sin((a + b) / 2 + q + .27), 0), smooth=True)
    def swirl(M, r, c0, c1):
        n = 14; rings = [(1.0, 0.0), (0.86, 0.3), (0.5, 0.5), (0.0, 0.56)]
        with kb.at(M):
            for f in (-1, 1):
                for j, ((r0, y0), (r1, y1)) in enumerate(zip(rings, rings[1:])):
                    for i in range(n):
                        a, b = 2 * math.pi * i / n + j * .32, 2 * math.pi * (i + 1) / n + j * .32; q = [(math.cos(a) * r0 * r, f * y0 * r, math.sin(a) * r0 * r), (math.cos(b) * r0 * r, f * y0 * r, math.sin(b) * r0 * r), (math.cos(b + .32) * r1 * r, f * y1 * r, math.sin(b + .32) * r1 * r), (math.cos(a + .32) * r1 * r, f * y1 * r, math.sin(a + .32) * r1 * r)]
                        kb.face(q[:3] if r1 == 0 else q, 'M_Paint', c0 if (i // 2) % 2 else c1, out=(math.cos((a + b) / 2) * (1 - j * .3), f * (0.4 + j * .5), math.sin((a + b) / 2) * (1 - j * .3)), smooth=True)
    def heart(M, r, c, t=0.45):
        P = [(0.062 * 16 * math.sin(a) ** 3, 0.062 * (13 * math.cos(a) - 5 * math.cos(2 * a) - 2 * math.cos(3 * a) - math.cos(4 * a))) for a in [2 * math.pi * k / 16 for k in range(16)]]
        with kb.at(M):
            for f in (-1, 1):
                for k in range(16):
                    (x0, z0), (x1, z1) = P[k], P[(k + 1) % 16]; mid = ((x0 + x1) / 2, (z0 + z1) / 2)
                    kb.face([(x0 * r, 0, z0 * r), (x1 * r, 0, z1 * r), (x1 * .7 * r, f * t * r, z1 * .7 * r), (x0 * .7 * r, f * t * r, z0 * .7 * r)], 'M_Paint', c, out=(mid[0], f * .6, mid[1]), smooth=True)
                    kb.face([(x0 * .7 * r, f * t * r, z0 * .7 * r), (x1 * .7 * r, f * t * r, z1 * .7 * r), (0, f * t * 1.25 * r, 0)], 'M_Paint', c, out=(0, f, 0), smooth=True)
    def lid(c, r, z, col, y):
        x, yy = c; kb.rcyl((x, yy, z), r * 1.04, 0.035, 'M_Paint', col, n=20); kb.rcyl((x, yy, z + 0.03), r * 1.1, 0.035, 'M_Paint', lidc, n=20); kb.rcyl((x, yy, z + 0.06), r * 1.06, 0.045, 'M_Paint', shade(lidc, 0.06), n=20, r2=r * 0.45); kb.sphere((x, yy, z + 0.135), r * 0.3, 'M_Paint', shade(lidc, 0.1), subdiv=2)
        f = yy + r * 1.06
        for s in (-1, 1):
            kb.sphere((x + s * 0.05, f, z + 0.018), 0.034, 'M_Paint', col, subdiv=1); kb.rod((x, f, z), (x + s * 0.05, f, z - 0.075), 0.013, 'M_Paint', shade(col, -0.08), n=5)
        kb.sphere((x, f + 0.012, z + 0.015), 0.019, 'M_Paint', shade(col, -0.1), subdiv=1)
        kb.rcyl((x, f + 0.02, z - 0.055), 0.036, 0.012, 'M_Paint', white, n=12, axis='y'); heart(T(x, f + 0.035, z - 0.056), 0.018, col, 0.2)
    def fill(c, prof, step, put):          # candies in layers against the glass, a few in the middle on top
        z = prof[0][1] + step * 0.55; top = prof[-1][1]
        while z < top:
            R = 0
            for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
                if z0 <= z <= z1: R = r0 + (r1 - r0) * (z - z0) / max(1e-6, z1 - z0)
            n = max(4, int(2 * math.pi * (R - step * .5) / (step * .98))); o = rng.random() * 6.28
            for i in range(n): a = o + 2 * math.pi * i / n; put((c[0] + math.cos(a) * (R - step * .52), c[1] + math.sin(a) * (R - step * .52), z + rng.uniform(-.1, .1) * step), a)
            z += step * 0.8
        for i in range(5): a = i * 1.26; put((c[0] + math.cos(a) * step * .6, c[1] + math.sin(a) * step * .6, top - step * .1), a)
    blue, pink, yel = hexc('#6FC0EA'), hexc('#F0688F'), hexc('#F9BE2E')
    tall = [(0.135, 0.015), (0.16, 0.05), (0.165, 0.2), (0.155, 0.3), (0.12, 0.355)]; round_ = [(0.1, 0.015), (0.15, 0.05), (0.18, 0.13), (0.165, 0.22), (0.115, 0.275)]
    inner = lambda P: [(r - 0.012, z + (0.01 if k == 0 else -0.012)) for k, (r, z) in enumerate(P)]; tilt = lambda p, a, x, y: T(*p) @ Rz(a - math.pi / 2) @ Ry(y) @ Rx(x)
    A, B, C = (0.24, -0.06), (-0.2, -0.06), (0.03, 0.13)
    fill(A, inner(tall), 0.074, lambda p, a: twist(tilt(p, a, rng.uniform(-.3, .3), math.pi / 2 + rng.uniform(-.6, .6)), 0.032, 0.125, blue, white))
    fill(B, inner(tall), 0.088, lambda p, a: swirl(tilt(p, a, rng.uniform(-.3, .3), rng.random() * 6), 0.047, yel, white))
    fill(C, inner(round_), 0.082, lambda p, a: heart(tilt(p, a, rng.uniform(-.3, .3), rng.uniform(-.7, .7)), 0.045, rng.choice([pink, pink, shade(pink, 0.12), hexc('#FBE3C2')])))
    for c, P, col in ((A, tall, blue), (B, tall, yel), (C, round_, pink)):
        shell((*c, 0), [(0.0, 0.0), (P[0][0], 0.0)] + P, 'M_GlassClear', (1, 1, 1, 1)); lid(c, P[-1][0], P[-1][1], col, 0)
    return finish(kb, 'theater_jars'), {}


def snackbar():
    """The snack counter: a wooden counter under a striped awning, a warm back panel, the pastry case.  Front faces +Y."""
    kb = KB(); w = 5.0; d = 0.95; ct = 0.92; rng = random.Random(8)
    kb.rbox((0, 0, ct / 2), (w, d, ct), 'M_Paint', WAIN, r=0.03); kb.rbox((0, 0.03, ct + 0.035), (w + 0.16, d + 0.18, 0.09), 'M_Paint', OAKW, r=0.035)
    kb.rbox((0, d / 2 + 0.0, 0.08), (w + 0.06, 0.1, 0.16), 'M_Paint', WAIN_D, r=0.02)
    for k in range(4):
        kb.rbox((-w / 2 + (k + 0.5) * w / 4, d / 2 + 0.012, 0.5), (w / 4 - 0.22, 0.03, 0.52), 'M_Paint', shade(WAIN, 0.1), r=0.012, segs=1)
    # posts, back panel, awning over the left four fifths
    ax0, ax1 = -w / 2 + 1.35, w / 2          # (the viewer's left is +x)
    for x in (ax0 + 0.06, ax1 - 0.06):
        kb.rbox((x, -d / 2 + 0.08, 1.45), (0.12, 0.12, 1.1), 'M_Paint', WAIN, r=0.02)
    kb.fbox(((ax0 + ax1) / 2, -d / 2 + 0.05, 1.45), (ax1 - ax0, 0.05, 1.0), 'M_TheaterWarm', hexc('#A8683C'))
    kb.rbox(((ax0 + ax1) / 2, -d / 2 + 0.16, 1.93), (ax1 - ax0 - 0.3, 0.06, 0.05), 'M_TheaterGlow', GLOWC, r=0.02)
    n = 9; W = ax1 - ax0 + 0.3; x0 = ax0 - 0.15; zt = 2.28; dp = 0.92; dr = 0.36; yb = -d / 2 + 0.02
    for i in range(n):
        c = hexc('#CC2F3C') if i % 2 == 0 else hexc('#FBF1E2'); a, b = x0 + i * W / n, x0 + (i + 1) * W / n
        prof = [(0, zt), (dp * 0.45, zt - dr * 0.22), (dp * 0.8, zt - dr * 0.6), (dp, zt - dr)]
        for (y1, z1), (y2, z2) in zip(prof, prof[1:]):
            q = [(a, yb + y1, z1), (b, yb + y1, z1), (b, yb + y2, z2), (a, yb + y2, z2)]
            kb.face(q, 'M_Paint', c, out=(0, 0.5, 1), smooth=True); kb.face(q, 'M_Paint', shade(c, -0.3), out=(0, -0.5, -1))
        r = (b - a) / 2; m = (a + b) / 2
        slab(kb, [(b, zt - dr), (a, zt - dr)] + [(m - math.cos(math.pi * k / 7) * r, zt - dr - 0.08 - math.sin(math.pi * k / 7) * r * 0.7) for k in range(8)], yb + dp - 0.02, yb + dp + 0.02, 'M_Paint', c, back=True)
    for s, x in ((-1, x0), (1, x0 + W)):
        kb.face([(x, yb, zt), (x, yb + dp * 0.45, zt - dr * 0.22), (x, yb + dp * 0.8, zt - dr * 0.6), (x, yb + dp, zt - dr), (x, yb, zt - dr)], 'M_Paint', hexc('#CC2F3C'), out=(s, 0, 0))
    # the pastry case on the right
    cx, cw = -w / 2 + 0.68, 1.12; z0 = ct + 0.08
    kb.rbox((cx, -0.02, z0 + 0.46), (cw, 0.62, 0.92), 'M_Paint', hexc('#8A3A2A'), r=0.05)
    for z in (z0 + 0.1, z0 + 0.5):
        kb.fbox((cx, 0.292, z + 0.15), (cw - 0.2, 0.012, 0.3), 'M_TheaterWarm', hexc('#FFD58A'))
        for k in range(4):
            x = cx - 0.34 + k * 0.225
            kb.sphere((x, 0.32, z + 0.075), 0.095, 'M_Paint', hexc(rng.choice(['#E8A04A', '#F2BE6A', '#D98A3A'])), subdiv=2, scale=(1.1, 0.7, 0.75))
            kb.sphere((x, 0.335, z + 0.12), 0.06, 'M_Paint', hexc(rng.choice(['#FBE3B0', '#F6A5B5', '#FFF1D2'])), subdiv=2, scale=(1.2, 0.7, 0.6))
        kb.rbox((cx, 0.31, z - 0.02), (cw - 0.12, 0.1, 0.05), 'M_Paint', OAKW, r=0.015)
    return finish(kb, 'theater_snackbar'), dict(counter=round(ct + 0.08, 3), jars=[1.75, 0.05], popcorn=[0.35, 0.08], w=w, d=d)


def aframe():
    kb = KB()
    for s in (1, -1):
        with kb.at(T(0, s * 0.26, 0) @ Rx(s * 0.17)):
            if s > 0:
                kb.fbox((0, 0, 0.86), (0.84, 0.03, 1.36), 'M_Paint', hexc('#37393C'))
                mask(kb, 0, 1.28, 0.016, 0.38, HGOLD, hexc('#37393C'), True, 0.02)
            for x in (-1, 1): kb.rbox((x * 0.46, 0, 0.78), (0.1, 0.07, 1.56), 'M_Paint', OAKW, r=0.02)
            for z in (0.16, 1.55): kb.rbox((0, 0, z), (1.0, 0.075, 0.1), 'M_Paint', OAKW, r=0.02)
    return finish(kb, 'theater_aframe'), {}


def desk():
    """The projection desk: a wooden booth with three monitors and the yellow control panel.  Front faces +Y."""
    kb = KB(); w, d, ct = 4.6, 0.95, 0.86; WD = hexc('#9A5F38'); W2 = hexc('#7D5B4C')
    kb.rbox((0, 0, ct / 2), (w, d, ct), 'M_Paint', WAIN, r=0.03); kb.rbox((0, 0.03, ct + 0.03), (w + 0.05, d + 0.16, 0.09), 'M_Paint', OAKW, r=0.03)
    for k in range(3):
        kb.rbox((-w / 2 + (k + 0.5) * w / 3, d / 2 + 0.012, 0.46), (w / 3 - 0.24, 0.03, 0.5), 'M_Paint', shade(WAIN, 0.1), r=0.012, segs=1)
    kb.fbox((0, -d / 2 + 0.04, 1.35), (w, 0.08, 0.95), 'M_Paint', W2)
    for s in (-1, 1): kb.rbox((s * (w / 2 - 0.06), -0.02, 0.98), (0.14, d, 1.96), 'M_Paint', shade(W2, 0.08), r=0.03)
    kb.rbox((0, -0.02, 1.95), (w + 0.12, d + 0.08, 0.14), 'M_Paint', shade(W2, 0.12), r=0.04)
    DK = hexc('#3B3D46')
    for k, (x, sc, z) in enumerate(((1.4, 1.0, 0.0), (0.2, 1.0, 0.0), (-1.15, 0.86, 0.12))):          # (the viewer's left first)
        z0 = ct + 0.07 + z
        with kb.at(T(x, 0.0, z0) @ S(sc, sc, sc)):
            kb.rbox((0, 0, 0.02), (0.44, 0.26, 0.04), 'M_Paint', DK, r=0.015); kb.rbox((0, -0.03, 0.12), (0.09, 0.06, 0.2), 'M_Paint', DK, r=0.01)
            kb.rbox((0, 0, 0.5), (0.98, 0.07, 0.6), 'M_Paint', DK, r=0.03)
            kb.fbox((0, 0.037, 0.51), (0.9, 0.004, 0.51), 'M_TheaterMonitor' if k else 'M_Paint', hexc('#4C86C9') if k else hexc('#4A5260'))
            if k:
                for j in range(4):
                    kb.fbox((0.22, 0.041, 0.66 - j * 0.07), (0.32 - 0.06 * (j % 2), 0.003, 0.024), 'M_TheaterMonitor', hexc('#CFE4FA'))
                kb.fbox((-0.2, 0.041, 0.52), (0.3, 0.003, 0.3), 'M_TheaterMonitor', hexc('#8DBBEA'))
                star(kb, -0.2, 0.52, 0.042, 0.09, 0.006, 'M_TheaterMonitor', hexc('#FFE7A8'))
    with kb.at(T(-1.15, 0.26, ct + 0.07) @ Rx(-0.32)):
        kb.rbox((0, 0, 0.09), (1.2, 0.5, 0.1), 'M_Paint', hexc('#E7A93F'), r=0.03)
        for k in range(5): kb.rcyl((-0.42 + k * 0.16, 0.08, 0.14), 0.035, 0.05, 'M_Paint', hexc('#5B3A2C'), n=10)
        for k in range(3): kb.rbox((0.15 + k * 0.14, -0.06, 0.15), (0.05, 0.22, 0.03), 'M_Paint', CREAM, r=0.008, segs=1)
        kb.rbox((-0.22, -0.1, 0.145), (0.5, 0.12, 0.02), 'M_Paint', hexc('#FFF1D2'), r=0.008, segs=1)
    return finish(kb, 'theater_desk'), dict(w=w, d=d)


def poster(name):
    """A framed picture 5:8, 1.5 m high, hung by the middle of its back."""
    kb = KB(); h = 1.55; w = h * 5 / 8
    kb.fbox((0, 0.02, 0), (w + 0.1, 0.04, h + 0.1), 'M_Paint', hexc('#5E331C')); rim(kb, rrect(0, 0, w + 0.24, h + 0.24, 0.05, 2), 0.13, 0.0, 0.09, 'M_Paint', hexc('#8A5230'))
    pic(kb, -w / 2, w / 2, -h / 2, h / 2, 0.045, name)
    return finish(kb, 'theater_poster_' + name.lower()), {}


JOBS = [('theater_building', building), ('theater_steps', steps), ('theater_topiary', topiary), ('theater_hall', hall), ('theater_hall_front', hall_front),
        ('theater_hall_ceiling', hall_ceiling), ('theater_stage', stage), ('theater_row_l', lambda: row(-1)), ('theater_row_r', lambda: row(1)),
        ('theater_halfwalls', halfwalls), ('theater_gate', gate), ('theater_sconce', sconce), ('theater_banner_star', lambda: banner('star')),
        ('theater_banner_masks', lambda: banner('masks')), ('theater_plant', plant), ('theater_reel', display_reel),
        ('theater_jars', jars), ('theater_snackbar', snackbar), ('theater_aframe', aframe), ('theater_desk', desk)] + \
       [('theater_poster_' + n.lower(), (lambda n=n: poster(n))) for n in ('Ballerina', 'Masks', 'Inside1', 'Inside2')]


# ================================================================== pictures for review
def preview_mats():
    for m in bpy.data.materials:
        nt = m.node_tree; b = nt.nodes.get('Principled BSDF')
        if not b: continue
        if m.name.startswith('M_TheaterPic_') or m.name == 'M_TheaterScreen':
            p = os.path.join(TEX, 'T_TheaterPic_' + m.name[13:] + '.png') if m.name != 'M_TheaterScreen' else os.path.join(ROOT, 'Assets/Sidney/Resources/StarTheater/Idle.png')
            if os.path.exists(p):
                t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(p, check_existing=True)
                nt.links.new(t.outputs[0], b.inputs['Base Color']); nt.links.new(t.outputs[0], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = 0.6 if 'Screen' in m.name else 0.25
        elif m.name in ('M_TheaterGlow', 'M_TheaterGlobe', 'M_TheaterWarm', 'M_TheaterMonitor', 'M_TheaterLetter'):
            a = [n for n in nt.nodes if n.type == 'VERTEX_COLOR'][0]
            nt.links.new(a.outputs[0], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = {'M_TheaterGlow': 2.2, 'M_TheaterGlobe': 1.6, 'M_TheaterWarm': 0.5, 'M_TheaterMonitor': 0.6, 'M_TheaterLetter': 0.35}[m.name]
        elif m.name == 'M_GlassClear':
            b.inputs['Alpha'].default_value = 0.08


def shoot(path, cam_at, look, fov, w=1280, h=720, samples=24, world=(0.62, 0.8, 1), strength=0.9, sun=3.0):
    sc = bpy.context.scene; preview_mats()
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 3
    sc.render.resolution_x, sc.render.resolution_y = w, h; sc.view_settings.view_transform = 'Standard'
    wd = bpy.data.worlds.new('w'); sc.world = wd; wd.use_nodes = True; bg = wd.node_tree.nodes['Background']; bg.inputs[0].default_value = (*world, 1); bg.inputs[1].default_value = strength
    if sun:
        o = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(o); o.rotation_euler = (math.radians(48), 0, math.radians(150)); o.data.energy = sun; o.data.angle = 0.1
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = cam_at; d = Vector(look) - Vector(cam_at); cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    cam.data.sensor_fit = 'VERTICAL'; cam.data.angle = math.radians(fov); cam.data.clip_end = 400
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)


def place(fn, x=0, y=0, z=0, rz=0.0, sc=1.0):
    o, info = fn(); o.location = (x, y, z); o.rotation_euler = (0, 0, rz); o.scale = (sc,) * 3
    return o, info


def scene_front(path):
    clear_scene(); o, info = building(); steps()
    for s in (-1, 1): place(topiary, s * 5.35, 0.95)
    d = info['display']; place(display_reel, d[0] + 0.85, d[2] - 0.05, d[1]); place(popcorn, d[0] - 0.85, d[2], d[1], 0, 2.0)
    kb = KB(); kb.fbox((0, 5, -0.05), (60, 60, 0.1), 'M_Paint', hexc('#C9C0BC')); kb.obj('ground')
    shoot(os.path.join(path, 'front.png'), (0, 23, 3.4), (0, 0, 5.0), 34)
    shoot(os.path.join(path, 'front_side.png'), (17, 15, 4.0), (1, -3, 4.2), 42, w=960, h=600)


def scene_hall(path):
    clear_scene(); H = HALL
    hall(); stage(); _, hwinfo = halfwalls()
    kb = KB(); sx, sz, sy, sw, sh = H['screen']
    kb.face([(sx + sw / 2, sy, sz - sh / 2), (sx - sw / 2, sy, sz - sh / 2), (sx - sw / 2, sy, sz + sh / 2), (sx + sw / 2, sy, sz + sh / 2)], 'M_TheaterScreen', (1, 1, 1, 1), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)]); kb.obj('screen')
    w = H['seats'] * H['seat_pitch']
    for y in H['rows']:
        for s in (-1, 1): place(lambda s=s: row(s), s * (H['block'] + w / 2), y, 0, math.pi)
    for s in (-1, 1):
        o, _ = place(gate, s * H['gate'], H['halfwall'], 0, 0 if s < 0 else math.pi)
        for y in PIL_Y: place(sconce, s * (H['hw'] - 0.34), y, 4.55, s * math.pi / 2)
        place(lambda s=s: banner('star' if s > 0 else 'masks'), s * 9.0, -H['hd'], 5.75)
        place(lambda s=s: poster('Ballerina' if s > 0 else 'Masks'), s * H['hw'], -1.3, 2.98, s * math.pi / 2, 1.2); place(lambda s=s: poster('Inside1' if s > 0 else 'Inside2'), s * H['hw'], 2.7, 2.98, s * math.pi / 2, 1.2)
        place(plant, s * 9.2, -5.2, 0, 0, 1.3); place(plant, s * 2.5, H['halfwall'] + 0.65, 0, 0, 1.0)
    y = H['halfwall'] + 0.15 + 0.5
    place(snackbar, 7.2, y); place(jars, 7.2 + 1.75, y + 0.05, 1.0); place(popcorn, 7.2 + 0.35, y + 0.08, 1.0, 0, 1.25); place(aframe, 3.75, y + 0.2); place(desk, -6.4, y)
    rot = 22; p = math.radians(rot); L = Vector((0, -0.3, 2.55)); D = 30
    shoot(os.path.join(path, 'hall.png'), (0, L.y + D * math.cos(p), L.z + D * math.sin(p)), tuple(L), 29, world=(1.0, 0.86, 0.72), strength=0.75, sun=1.4)


if __name__ == '__main__':
    reset()
    path = os.path.join(OUT, 'theater.json'); os.makedirs(OUT, exist_ok=True)
    if SCENE:
        os.makedirs(SCENE, exist_ok=True)
        if not ONLY or 'front' in ONLY: scene_front(os.path.abspath(SCENE))
        if not ONLY or 'hall' in ONLY: scene_hall(os.path.abspath(SCENE))
        sys.exit(0)
    report = json.load(open(path)) if os.path.exists(path) else {}
    for name, fn in JOBS:
        if ONLY and name not in ONLY: continue
        clear_scene(); o, info = fn()
        co = [o.matrix_world @ v.co for v in o.data.vertices]; mn = [min(c[i] for c in co) for i in range(3)]; mx = [max(c[i] for c in co) for i in range(3)]
        info['size'] = [round(mx[i] - mn[i], 3) for i in range(3)]; info['min'] = [round(v, 3) for v in mn]
        info['tris'] = sum(len(p.vertices) - 2 for p in o.data.polygons); info['materials'] = [m.name for m in o.data.materials]
        if PREVIEW:
            c = [(a + b) / 2 for a, b in zip(mn, mx)]; r = max(info['size']); os.makedirs(PREVIEW, exist_ok=True)
            shoot(os.path.join(os.path.abspath(PREVIEW), name + '.png'), (c[0] + r * 0.9, c[1] + r * 2.0, c[2] + r * 0.8), c, 32, 480, 420, 12)
        else:
            export([o], os.path.join(OUT, name + '.fbx')); report[name] = info
        print('THEATER', name, info['tris'], info['size'], info['materials'], flush=True)
    if not PREVIEW:
        report['hall'] = dict(HALL, pilasters=list(PIL_Y))
        json.dump(report, open(path, 'w'), indent=1, sort_keys=True)
