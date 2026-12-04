"""Mystery Club props (the missing brass compass case): modelled by script, one FBX per prop (Blender 5.x).

    blender -b --factory-startup -P Tools/art_scripts/art/make_mystery_club.py -- <repo root>
            [--out <dir>] [--preview <dir>] [--art <dir>] [id ...]

  --out      where the FBX files go (default <repo root>/Assets/Sidney/Resources/MysteryClub/Models)
  --preview  also render <dir>/<id>.png (900 x 700, 3/4 view) and <dir>/contact_sheet.png (all props)
  --art      also render the transparent 2D UI pictures (compass.png, compass_open.png, crate.png, crate_open.png,
             parcel.png, display_case.png, display_case_full.png; magnifier.png is spare) from the same models
  id ...     build only these props

Props (id = file name).  Children are separate objects parented to the prop's root, anchors are empties:
  mys_display_case     museum case: plinth, velvet cushion, brass frame.   Glass (M_GlassClear), Anchor_Compass
  mys_compass          brass pocket compass, diameter 0.12, lying flat.    Needle (spins about Z), Lid (origin on the
                       hinge, hinge axis = local X, exported closed; open = Blender rotation_euler.x < 0)
  mys_packing_table    the library's packing table with its wrapping things
  mys_recycling_basket round slatted paper basket heaped with crumpled paper
  mys_hand_truck       red two-wheeled hand truck with three parcels (parcels on +Y)
  mys_dispatch_stand   harbour dispatch counter + pigeonholes + blank teal sign.  Anchor_Sign
  mys_crate            shipping crate, open top.                           Lid, Straw, Anchor_Label, Anchor_Item
  mys_parcel           the compass's parcel: kraft, twine, label with the blue wave
  mys_club_sign        pavement A-board, blank chalkboards.                Anchor_Sign
  mys_magnifier        chunky toy magnifying glass (floating marker).      Lens (M_GlassClear)

Conventions (cozylib): Z up, metres, front faces +Y (Unity +Z), origin at the bottom centre of the footprint
(the magnifier: at its centre).  Colour is vertex colour only (layer "Col"); every opaque face uses the material
M_Paint, real glass M_GlassClear.
"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
from mathutils import Vector, Matrix
from cozylib import MB, shade, export, clear_scene, reset
from cozynature import loft, tbox, C, mix, clamp
import toylib

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []


def _opt(name):
    global ARGS
    if name in ARGS:
        i = ARGS.index(name); v = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]
        return os.path.abspath(v)
    return None


OUT, PREVIEW, ART = _opt('--out'), _opt('--preview'), _opt('--art')
ROOT = os.path.abspath(ARGS[0]) if ARGS else os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
IDS = ARGS[1:]
OUT = OUT or os.path.join(ROOT, 'Assets', 'Sidney', 'Resources', 'MysteryClub', 'Models')

PAINT, GLASS = 'M_Paint', 'M_GlassClear'
WOOD, WOOD_L, WOOD_D = '#9C6B44', '#C08F5E', '#6B4630'
BRASS, BRASS_D, BRASS_L = '#C9973A', '#8E6420', '#F0CF7A'
KRAFT, KRAFT_D, KRAFT_L = '#C99D68', '#A87D4C', '#D8B682'
CREAM, NAVY, BLUE, VELVET, RED = '#FBF3E2', '#2F4A6B', '#3E6FA8', '#8E2F3A', '#C8544B'
BOARD, TEAL, STRAW = '#2F4A3E', '#2E6F7E', '#E8C66A'
STEEL, RUBBER, TWINE, INK = '#B9C0C6', '#34373C', '#EAD8AE', '#5B6470'
TAU = math.tau
I4 = Matrix.Identity(4)


def T(x, y=0.0, z=0.0):
    return Matrix.Translation((x, y, z))


def RX(a): return Matrix.Rotation(a, 4, 'X')
def RY(a): return Matrix.Rotation(a, 4, 'Y')
def RZ(a): return Matrix.Rotation(a, 4, 'Z')
def D(deg): return math.radians(deg)


# a frame "as the viewer reads it" on a front (+Y) face: local x = viewer's right, y = up, z = towards the viewer
FRONT = RZ(math.pi) @ RX(math.pi / 2)

# ------------------------------------------------------------------------------------------------ colour
_ground = [None]


def ground(z1=0.3, k=0.16, z0=0.0):
    """Props that stand on the ground get a little darker towards it (baked into the colour)."""
    _ground[0] = (z0, z1, k)


def no_ground():
    _ground[0] = None


def vc(base, lo=-0.12, hi=0.06):
    """Vertex colour function: the base colour, a touch lighter on faces that look up, darker near the ground."""
    base = C(base)
    g = _ground[0]
    a, b = shade(base, lo), shade(base, hi)

    def f(co, n):
        c = mix(a, b, clamp(n.z * 0.5 + 0.5))
        if g:
            t = clamp((co.z - g[0]) / (g[1] - g[0]))
            c = shade(c, -g[2] * (1 - t) * (1 - t))
        return (c[0], c[1], c[2], 1.0)
    return f


def tone(c, rng, a=0.06):
    return shade(C(c), rng.uniform(-a, a))


# ------------------------------------------------------------------------------------------------ shapes
def box(mb, c, s, color, bevel=0.008, segs=1, M=None, rot=None, mat=PAINT):
    m = (I4 if M is None else M) @ T(*c)
    if rot is not None:
        m = m @ rot
    tbox(mb, m, s, mat, C(color), bevel=bevel, segs=segs, colfn=vc(color))


def rev(mb, prof, color, n=16, M=None, mat=PAINT, colfn=None, sharp=40, close_bottom=True, close_top=True, smooth=True):
    """Surface of revolution about local Z.  prof: [(r, z), ...] walked so that the surface's outside is on the
    right-hand side (up the outside, inwards over the top, down the inside).  r = 0 makes a pole."""
    bm = bmesh.new()
    rows = []
    for r, z in prof:
        if r <= 1e-7:
            rows.append([bm.verts.new((0, 0, z))])
        else:
            rows.append([bm.verts.new((math.cos(k / n * TAU) * r, math.sin(k / n * TAU) * r, z)) for k in range(n)])
    for A, B in zip(rows[:-1], rows[1:]):
        if len(A) == 1 and len(B) == 1:
            continue
        for k in range(n):
            k2 = (k + 1) % n
            if len(A) == 1:
                vs = [A[0], B[k2], B[k]]
            elif len(B) == 1:
                vs = [A[k], A[k2], B[0]]
            else:
                vs = [A[k], A[k2], B[k2], B[k]]
            try:
                bm.faces.new(vs)
            except ValueError:
                pass
    if close_bottom and len(rows[0]) > 1:
        bm.faces.new(list(reversed(rows[0])))
    if close_top and len(rows[-1]) > 1:
        bm.faces.new(rows[-1])
    bm.normal_update()
    if sharp is not None:
        lim = math.radians(sharp)
        es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > lim]
        if es:
            bmesh.ops.split_edges(bm, edges=es)
    mb.merge(bm, mat, C(color), M, smooth=smooth, colfn=colfn or vc(color))


def cyl(mb, c, r, h, color, n=12, axis='Z', M=None, bev=0.0, centered=False, colfn=None, r2=None):
    """Capped cylinder starting at c and running h along +axis (or centred on c)."""
    m = (I4 if M is None else M) @ T(*c) @ {'Z': I4, 'Y': RX(-math.pi / 2), 'X': RY(math.pi / 2)}[axis]
    z0 = -h / 2 if centered else 0.0
    r2 = r if r2 is None else r2
    if bev > 0:
        prof = [(r - bev, z0), (r, z0 + bev), (r2, z0 + h - bev), (r2 - bev, z0 + h)]
    else:
        prof = [(r, z0), (r2, z0 + h)]
    rev(mb, prof, color, n=n, M=m, colfn=colfn, sharp=40 if bev <= 0 else 60)


def torus(mb, R, r, color, M=None, n=20, m=8, arc=None, colfn=None, squash=1.0):
    """Ring in the local XY plane.  arc=(a0, a1) makes an open piece."""
    bm = bmesh.new()
    a0, a1 = arc if arc else (0.0, TAU)
    cnt = n if arc is None else n + 1
    rings = []
    for i in range(cnt):
        a = a0 + (a1 - a0) * i / n
        rings.append([bm.verts.new((math.cos(a) * (R + r * math.cos(j / m * TAU)), math.sin(a) * (R + r * math.cos(j / m * TAU)),
                                    r * squash * math.sin(j / m * TAU))) for j in range(m)])
    for i in range(n):
        A, B = rings[i], rings[(i + 1) % cnt]
        for j in range(m):
            j2 = (j + 1) % m
            bm.faces.new([A[j], B[j], B[j2], A[j2]])
    mb.merge(bm, PAINT, C(color), M, smooth=True, colfn=colfn or vc(color))


def tube(mb, pts, r, color, n=6, M=None, cap0=True, cap1=True):
    if M is not None:
        pts = [M @ Vector(p) for p in pts]
    radii = r if isinstance(r, (list, tuple)) else [r] * len(pts)
    loft(mb, pts, radii, PAINT, C(color), n=n, cap0=cap0, cap1=cap1, colfn=vc(color))


def quad(mb, pts, color, M=None, out=(0, 0, 1), mat=PAINT):
    M = I4 if M is None else M
    o = M.to_3x3() @ Vector(out)
    c = C(color)
    mb.face([tuple(M @ Vector(p)) for p in pts], mat, c, out=tuple(o))


def ribbon(mb, pts, w, h, color, M=None, closed=False, side=-0.18):
    """A flat strip of width w along a 2D polyline in the local XY plane, standing h proud (z 0..h): inlays, stripes."""
    P = [Vector((p[0], p[1])) for p in pts]
    n = len(P)
    L, R = [], []
    for i in range(n):
        a = P[(i - 1) % n] if closed else P[max(0, i - 1)]
        b = P[(i + 1) % n] if closed else P[min(n - 1, i + 1)]
        t = (b - a).normalized()
        nr = Vector((-t.y, t.x))
        L.append(P[i] + nr * w / 2); R.append(P[i] - nr * w / 2)
    top, dark = C(color), shade(C(color), side)
    cnt = n if closed else n - 1
    for i in range(cnt):
        j = (i + 1) % n
        quad(mb, [(*R[i], h), (*R[j], h), (*L[j], h), (*L[i], h)], top, M, out=(0, 0, 1))
        mid = (L[i] + L[j]) / 2 - (R[i] + R[j]) / 2
        quad(mb, [(*L[i], h), (*L[j], h), (*L[j], 0), (*L[i], 0)], dark, M, out=(mid.x, mid.y, 0))
        quad(mb, [(*R[i], 0), (*R[j], 0), (*R[j], h), (*R[i], h)], dark, M, out=(-mid.x, -mid.y, 0))
    if not closed:
        for i, s in ((0, -1), (n - 1, 1)):
            t = (P[1] - P[0]) if i == 0 else (P[-1] - P[-2])
            quad(mb, [(*L[i], h), (*R[i], h), (*R[i], 0), (*L[i], 0)], dark, M, out=(s * t.x, s * t.y, 0))


def wave(length, amp, periods, n=28, y0=0.0, phase=0.0):
    return [(-length / 2 + length * i / n, y0 + amp * math.sin(phase + TAU * periods * i / n)) for i in range(n + 1)]


def circle(r, n=32):
    return [(math.cos(k / n * TAU) * r, math.sin(k / n * TAU) * r) for k in range(n)]


def ball(mb, c, r, color, M=None, subdiv=2, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=r)
    m = (I4 if M is None else M) @ T(*c) @ Matrix.Diagonal((*scale, 1))
    mb.merge(bm, PAINT, C(color), m, smooth=True, colfn=vc(color))


def paper_ball(mb, c, r, color, rng, M=None):
    """Crumpled paper: a jittered, faceted little ball."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=r)
    for v in bm.verts:
        v.co *= 1 + rng.uniform(-0.22, 0.14)
    m = (I4 if M is None else M) @ T(*c) @ RZ(rng.uniform(0, TAU)) @ RX(rng.uniform(0, TAU))
    mb.merge(bm, PAINT, C(color), m, smooth=False, colfn=vc(color, lo=-0.2, hi=0.03))


def sheet(mb, M, w, h, color, rng, torn=True, lines=0, t=0.0008):
    """A sheet of paper standing in the local XZ plane (bottom centre at the origin), both sides, torn top edge."""
    k = 6
    xs = [-w / 2 + w * i / k for i in range(k + 1)]
    zs = [h - (rng.uniform(0.0, 0.035) if torn else 0.0) for _ in xs]
    c = C(color)
    for sy in (1, -1):
        col = c if sy > 0 else shade(c, -0.06)
        for i in range(k):
            quad(mb, [(xs[i], sy * t / 2, 0), (xs[i + 1], sy * t / 2, 0), (xs[i + 1], sy * t / 2, zs[i + 1]), (xs[i], sy * t / 2, zs[i])],
                 col, M, out=(0, sy, 0))
    for j in range(lines):
        z = h * (0.62 - 0.14 * j)
        quad(mb, [(-w * 0.34, t / 2 + 0.0012, z), (w * (0.3 - 0.1 * (j % 2)), t / 2 + 0.0012, z), (w * (0.3 - 0.1 * (j % 2)), t / 2 + 0.0012, z + h * 0.035),
                  (-w * 0.34, t / 2 + 0.0012, z + h * 0.035)], shade(C(INK), 0.35), M, out=(0, 1, 0))


def slip(mb, M, w, d, rng, stripe=BLUE, lines=2, t=0.003, color=CREAM, wavy=False):
    """A paper slip / label lying flat (local XY, origin at its centre bottom): cream card, coloured header stripe, lines."""
    box(mb, (0, 0, t / 2), (w, d, t), color, bevel=0, M=M)
    z = t + 0.0008
    if wavy:
        ribbon(mb, wave(w * 0.78, d * 0.07, 2.0, n=20, y0=d * 0.2), d * 0.1, 0.0012, stripe, M @ T(0, 0, t))
    elif stripe:
        quad(mb, [(-w * 0.42, d * 0.24, z), (w * 0.42, d * 0.24, z), (w * 0.42, d * 0.4, z), (-w * 0.42, d * 0.4, z)], stripe, M)
    for j in range(lines):
        y = d * (0.02 - 0.17 * j)
        x1 = w * (0.36 - 0.14 * (j % 2))
        quad(mb, [(-w * 0.38, y - d * 0.03, z), (x1, y - d * 0.03, z), (x1, y + d * 0.03, z), (-w * 0.38, y + d * 0.03, z)], shade(C(INK), 0.45), M)


def wrap_loop(mb, M, s, color, along='X', off=0.0, e=0.003, r=0.0035, n=5, z0=0.004):
    """Twine over a box of size s (origin bottom centre): up one side, over the top, down the other.
    along='X': the loop lies in the XZ plane at y = off;  along='Y': in the YZ plane at x = off."""
    sx, sy, sz = s
    a = (sx if along == 'X' else sy) / 2 + e
    zt = sz + e
    k = 0.012
    path = [(-a, z0), (-a, zt - k), (-a + k * 0.3, zt - k * 0.3), (-a + k, zt), (a - k, zt), (a - k * 0.3, zt - k * 0.3), (a, zt - k), (a, z0)]
    pts = [(u, off, z) if along == 'X' else (off, u, z) for u, z in path]
    tube(mb, pts, r, color, n=n, M=M, cap0=False, cap1=False)


def carton(mb, M, s, color, tape=True, band=None, twine=None, label=False):
    """Closed cardboard parcel, origin at its bottom centre."""
    sx, sy, sz = s
    box(mb, (0, 0, sz / 2), s, color, bevel=0.009, segs=1, M=M)
    if tape:
        tc = shade(C(color), 0.22)
        box(mb, (0, 0, sz), (sx + 0.003, 0.05, 0.004), tc, bevel=0, M=M)
        for sg in (-1, 1):
            box(mb, (sg * sx / 2, 0, sz - 0.035), (0.004, 0.05, 0.07), tc, bevel=0, M=M)
    if band:
        box(mb, (0, 0, sz * 0.5), (sx + 0.006, sy + 0.006, min(0.07, sz * 0.3)), band, bevel=0.002, M=M)
    if twine:
        wrap_loop(mb, M, s, twine, 'X')
        wrap_loop(mb, M, s, twine, 'Y')
        ball(mb, (0, 0, sz + 0.006), 0.009, twine, M=M, subdiv=1)
        for sg in (-1, 1):
            torus(mb, 0.016, 0.003, twine, M=M @ T(sg * 0.017, 0.004, sz + 0.008) @ RX(D(20)), n=8, m=4)
    if label:
        m = M @ T(0, sy / 2, sz * 0.5) @ FRONT
        box(mb, (0, 0, 0.002), (min(0.16, sx * 0.5), min(0.1, sz * 0.5), 0.004), CREAM, bevel=0, M=m)
        w, h = min(0.16, sx * 0.5), min(0.1, sz * 0.5)
        quad(mb, [(-w / 2, h * 0.18, 0.0048), (w / 2, h * 0.18, 0.0048), (w / 2, h / 2, 0.0048), (-w / 2, h / 2, 0.0048)], BLUE, m)
        for j in range(2):
            y = -h * (0.08 + 0.2 * j)
            quad(mb, [(-w * 0.38, y - h * 0.035, 0.0048), (w * (0.3 - 0.12 * j), y - h * 0.035, 0.0048), (w * (0.3 - 0.12 * j), y + h * 0.035, 0.0048),
                      (-w * 0.38, y + h * 0.035, 0.0048)], shade(C(INK), 0.4), m)


def carton_open(mb, M, s, color, rng, band=None, fl=0.12):
    """Open cardboard box with its four flaps folded out; origin at its bottom centre."""
    sx, sy, sz = s
    t = 0.008
    dark = shade(C(color), -0.2)
    box(mb, (0, 0, t / 2), (sx, sy, t), dark, bevel=0, M=M)
    for sg in (-1, 1):
        box(mb, (0, sg * (sy / 2 - t / 2), sz / 2), (sx, t, sz), color, bevel=0.002, M=M)
        box(mb, (sg * (sx / 2 - t / 2), 0, sz / 2), (t, sy - 2 * t, sz), color, bevel=0.002, M=M)
        # darker inside faces
        y = sg * (sy / 2 - t - 0.0006)
        quad(mb, [(-sx / 2 + t, y, t), (sx / 2 - t, y, t), (sx / 2 - t, y, sz - 0.002), (-sx / 2 + t, y, sz - 0.002)], dark, M, out=(0, -sg, 0))
        x = sg * (sx / 2 - t - 0.0006)
        quad(mb, [(x, -sy / 2 + t, t), (x, sy / 2 - t, t), (x, sy / 2 - t, sz - 0.002), (x, -sy / 2 + t, sz - 0.002)], dark, M, out=(-sg, 0, 0))
    flaps = ((T(0, sy / 2, sz), sx, D(18)), (T(0, -sy / 2, sz) @ RZ(math.pi), sx, D(32)),
             (T(sx / 2, 0, sz) @ RZ(-math.pi / 2), sy, D(48)), (T(-sx / 2, 0, sz) @ RZ(math.pi / 2), sy, D(40)))
    for m, w, a in flaps:
        box(mb, (0, fl / 2, 0), (w - 0.006, fl, t * 0.8), shade(C(color), 0.05), bevel=0.002, M=M @ m @ RX(a))
    if band:
        bh = min(0.07, sz * 0.32)
        for sg in (-1, 1):
            box(mb, (0, sg * (sy / 2 + 0.0015), sz * 0.45), (sx + 0.006, 0.003, bh), band, bevel=0, M=M)
            box(mb, (sg * (sx / 2 + 0.0015), 0, sz * 0.45), (0.003, sy + 0.006, bh), band, bevel=0, M=M)
        ribbon(mb, wave(sx * 0.8, bh * 0.16, 3.0, n=24), bh * 0.2, 0.0012, shade(C(band), 0.55), M @ T(0, sy / 2 + 0.003, sz * 0.45) @ FRONT)
    for k in range(4):
        paper_ball(mb, (rng.uniform(-sx * 0.25, sx * 0.25), rng.uniform(-sy * 0.22, sy * 0.22), sz * 0.62 + rng.uniform(0, 0.03)), min(sx, sy) * 0.24,
                   (CREAM, '#F1E6CE', '#EDE3CF')[k % 3], rng, M=M)


def rubber_stamp(mb, M):
    """Wooden office stamp standing on its rubber; origin at the bottom centre."""
    box(mb, (0, 0, 0.004), (0.066, 0.04, 0.008), NAVY, bevel=0.002, M=M)
    box(mb, (0, 0, 0.02), (0.06, 0.036, 0.024), WOOD, bevel=0.006, segs=2, M=M)
    rev(mb, [(0.012, 0.03), (0.01, 0.045), (0.016, 0.06), (0.021, 0.074), (0.018, 0.088), (0.0, 0.093)], WOOD_L, n=12, M=M, sharp=None)


def anchor(name, root, loc):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.empty_display_type = 'PLAIN_AXES'; e.empty_display_size = 0.05
    e.parent = root; e.location = loc
    return e


def child(mb, name, root, loc):
    o = mb.obj(name, root)
    o.location = loc
    return o


# ================================================================================================ props
def mys_display_case():
    ground(0.3, 0.2)
    mb = MB()
    # plinth: skirt, body with framed panels, top moulding
    box(mb, (0, 0, 0.06), (0.65, 0.65, 0.12), WOOD_D, bevel=0.02, segs=2)
    box(mb, (0, 0, 0.14), (0.59, 0.59, 0.05), WOOD, bevel=0.014, segs=2)
    box(mb, (0, 0, 0.485), (0.55, 0.55, 0.66), WOOD, bevel=0.014, segs=2)
    for k in range(4):
        R = RZ(k * math.pi / 2)
        box(mb, (0, 0.275, 0.47), (0.43, 0.014, 0.52), WOOD_L, bevel=0.006, M=R)
        box(mb, (0, 0.282, 0.47), (0.35, 0.01, 0.44), shade(C(WOOD), 0.06), bevel=0.004, M=R)
    box(mb, (0, 0, 0.83), (0.59, 0.59, 0.05), WOOD, bevel=0.014, segs=2)
    box(mb, (0, 0, 0.875), (0.66, 0.66, 0.05), WOOD_D, bevel=0.018, segs=2)
    # brass placard on the front
    box(mb, (0, 0.29, 0.6), (0.22, 0.008, 0.078), BRASS, bevel=0.003)
    box(mb, (0, 0.2945, 0.613), (0.15, 0.003, 0.012), BRASS_D, bevel=0)
    box(mb, (0, 0.2945, 0.588), (0.1, 0.003, 0.009), BRASS_D, bevel=0)
    for sx in (-1, 1):
        for sz in (-1, 1):
            ball(mb, (sx * 0.097, 0.294, 0.6 + sz * 0.027), 0.005, BRASS_L, subdiv=1)
    # deck under the glass, brass base rail, posts, top frame, finials
    no_ground()
    box(mb, (0, 0, 0.906), (0.59, 0.59, 0.014), '#EFE3CB', bevel=0.003)
    for k in range(4):
        R = RZ(k * math.pi / 2)
        box(mb, (0, 0.3, 0.92), (0.634, 0.034, 0.04), BRASS, bevel=0.008, segs=2, M=R)
        box(mb, (0, 0.3, 1.372), (0.634, 0.034, 0.034), BRASS, bevel=0.008, segs=2, M=R)
        box(mb, (0.3, 0.3, 1.146), (0.022, 0.022, 0.43), BRASS, bevel=0.005, M=R)
        rev(mb, [(0.012, 1.386), (0.02, 1.392), (0.014, 1.4), (0.027, 1.418), (0.02, 1.44), (0.0, 1.448)], BRASS_L, n=10, M=R @ T(0.3, 0.3, 0), sharp=None)
    # velvet cushion with brass corner buttons
    bm, _ = toylib.rbox((0.17, 0.17, 0.039), n1=5.0, n2=2.2, center=(0, 0, 0.951))
    mb.merge(bm, PAINT, C(VELVET), smooth=True, colfn=vc(VELVET, lo=-0.22, hi=0.1))
    pts = [(0.16 * math.copysign(abs(math.cos(a)) ** 0.4, math.cos(a)), 0.16 * math.copysign(abs(math.sin(a)) ** 0.4, math.sin(a)), 0.951)
           for a in [k / 40 * TAU for k in range(41)]]
    tube(mb, pts, 0.0045, BRASS, n=5, cap0=False, cap1=False)
    for sx in (-1, 1):
        for sy in (-1, 1):
            ball(mb, (sx * 0.152, sy * 0.152, 0.951), 0.012, BRASS_L, subdiv=1)
    # exhibition card on a little brass stand (viewer's right of the cushion)
    m = T(-0.228, 0.115, 0.913)
    box(mb, (0, 0, 0.005), (0.07, 0.04, 0.01), BRASS, bevel=0.003, M=m)
    mc = m @ T(0, 0.004, 0.012) @ RX(D(-22))
    box(mb, (0, 0, 0.036), (0.1, 0.005, 0.072), CREAM, bevel=0.0015, M=mc)
    for j, w in enumerate((0.066, 0.05, 0.058)):
        box(mb, (0.005 * j, 0.003, 0.052 - j * 0.014), (w, 0.0012, 0.005), NAVY if j == 0 else shade(C(INK), 0.3), bevel=0, M=mc)
    root = mb.obj('mys_display_case')
    # glass cover: 0.6 x 0.6 x 0.42, five panes, its own object
    g = MB()
    h, z1 = 0.3, 0.42
    white = (1, 1, 1, 1)
    g.face([(-h, h, 0), (h, h, 0), (h, h, z1), (-h, h, z1)], GLASS, white, out=(0, 1, 0))
    g.face([(-h, -h, 0), (h, -h, 0), (h, -h, z1), (-h, -h, z1)], GLASS, white, out=(0, -1, 0))
    g.face([(h, -h, 0), (h, h, 0), (h, h, z1), (h, -h, z1)], GLASS, white, out=(1, 0, 0))
    g.face([(-h, -h, 0), (-h, h, 0), (-h, h, z1), (-h, -h, z1)], GLASS, white, out=(-1, 0, 0))
    g.face([(-h, -h, z1), (h, -h, z1), (h, h, z1), (-h, h, z1)], GLASS, white, out=(0, 0, 1))
    child(g, 'Glass', root, (0, 0, 0.94))
    anchor('Anchor_Compass', root, (0, 0, 0.99))
    return root


COMPASS_HINGE = (0.0, 0.0625, 0.0222)
COMPASS_DIAL_Z = 0.015


def mys_compass():
    no_ground()
    mb = MB()
    zd = COMPASS_DIAL_Z
    brass, light, dark, cream = C(BRASS), C(BRASS_L), C(BRASS_D), C('#FBF1DA')

    def body_col(co, n):
        r = math.hypot(co.x, co.y)
        if abs(co.z - zd) < 1e-5 and n.z > 0.7:
            return cream
        if co.z > 0.0203 and n.z > 0.3:
            return light
        if r < 0.0535 and n.z < 0.3 and co.z > zd - 1e-5:
            return shade(dark, 0.1)                                   # inner wall around the dial
        c = mix(shade(brass, -0.2), shade(brass, 0.1), clamp(n.z * 0.5 + 0.5))
        return (c[0], c[1], c[2], 1.0)
    rev(mb, [(0.0, 0.0), (0.048, 0.0), (0.056, 0.0025), (0.06, 0.008), (0.06, 0.018), (0.0585, 0.0205), (0.0565, 0.022), (0.0545, 0.022),
             (0.053, 0.0205), (0.053, zd), (0.0, zd)], BRASS, n=40, colfn=body_col, sharp=35)
    # a dark groove round the case
    rev(mb, [(0.0604, 0.0118), (0.0604, 0.0136)], BRASS_D, n=40, close_bottom=False, close_top=False)
    # dial: ring line, ticks, compass rose, north mark
    z = zd + 0.0006
    ribbon(mb, circle(0.0478, 40), 0.0012, 0.0006, NAVY, T(0, 0, zd), closed=True)
    for k in range(32):
        a = k / 32 * TAU
        major = k % 4 == 0
        r0, r1, w = (0.0375 if major else 0.0415), 0.0465, (0.0022 if major else 0.0012)
        u = Vector((math.cos(a), math.sin(a), 0)); v = Vector((-math.sin(a), math.cos(a), 0))
        if k == 8:                                                    # north (+Y, towards the hinge): a red arrow head
            p = [u * 0.0365 + v * 0.0042, u * 0.0365 - v * 0.0042, u * 0.0462]
            mb.face([(q.x, q.y, z) for q in p], PAINT, C('#D2453B'), out=(0, 0, 1))
            continue
        p = [u * r0 - v * w / 2, u * r1 - v * w / 2, u * r1 + v * w / 2, u * r0 + v * w / 2]
        mb.face([(q.x, q.y, z) for q in p], PAINT, C(NAVY) if major else shade(C(NAVY), 0.25), out=(0, 0, 1))
    z = zd + 0.0012
    for k in range(4):                                                # short diagonal points first, long cardinal points on top
        a = (k + 0.5) / 4 * TAU
        for sg, col in ((1, '#E3C98A'), (-1, '#CDAE6A')):
            b = a + sg * math.pi / 4
            mb.face([(0, 0, z), (math.cos(a) * 0.024, math.sin(a) * 0.024, z), (math.cos(b) * 0.0075, math.sin(b) * 0.0075, z)], PAINT, C(col), out=(0, 0, 1))
    z = zd + 0.0018
    for k in range(4):
        a = k / 4 * TAU
        for sg, col in ((1, '#86A9BF'), (-1, '#C3D5DE')):          # pale, so the needle stands out
            b = a + sg * math.pi / 4
            mb.face([(0, 0, z), (math.cos(a) * 0.035, math.sin(a) * 0.035, z), (math.cos(b) * 0.0085, math.sin(b) * 0.0085, z)], PAINT, C(col), out=(0, 0, 1))
    # hinge bracket + the two outer knuckles (+Y), stem and bow ring (-Y)
    hx, hy, hz = COMPASS_HINGE
    box(mb, (0, 0.0605, 0.0155), (0.058, 0.007, 0.012), BRASS, bevel=0.002)
    for sg in (-1, 1):
        cyl(mb, (sg * 0.02, hy, hz), 0.0036, 0.014, BRASS_L, n=10, axis='X', centered=True, bev=0.0008)
    rev(mb, [(0.0075, 0.0), (0.0075, 0.005), (0.006, 0.006), (0.006, 0.008), (0.009, 0.009), (0.009, 0.015), (0.0065, 0.017), (0.0, 0.0172)], BRASS,
        n=14, M=T(0, -0.057, 0.011) @ RX(math.pi / 2), close_bottom=False, sharp=35)
    torus(mb, 0.0135, 0.0028, BRASS_L, M=T(0, -0.0862, 0.011), n=24, m=8)
    root = mb.obj('mys_compass')

    # needle: red north half (+Y), navy south half, brass pivot cap; origin at the dial centre, spins about Z
    nb = MB()
    L, w, h0, h1 = 0.04, 0.0062, 0.0, 0.0022
    for sy, col in ((1, '#D2453B'), (-1, NAVY)):
        tip = (0, sy * L, h0 + 0.0006)
        for sx in (-1, 1):
            c = shade(C(col), 0.12 if sx * sy > 0 else -0.1)
            nb.face([(0, 0, h1), (sx * w, 0, h0 + 0.0004), tip], PAINT, c, out=(sx * 0.3, 0, 1))
            nb.face([(0, 0, h0), (sx * w, 0, h0 + 0.0004), tip], PAINT, shade(C(col), -0.25), out=(0, 0, -1))
    rev(nb, [(0.0058, 0.0012), (0.0058, 0.0026), (0.004, 0.0038), (0.0, 0.0042)], BRASS_L, n=12, sharp=None)
    child(nb, 'Needle', root, (0, 0, zd + 0.0028))

    # lid: origin on the hinge, hinge axis = local X; the disc's centre is at local (0, -hy, 0)
    lb = MB()
    cy = -hy

    def lid_col(co, n):
        if n.z < -0.3:
            return shade(light, -0.04)                                # inside of the lid: bright polished brass
        c = mix(shade(brass, -0.16), shade(brass, 0.12), clamp(n.z * 0.5 + 0.5))
        return (c[0], c[1], c[2], 1.0)
    ml = T(0, cy, 0)
    rev(lb, [(0.0, 0.0016), (0.0515, 0.0016), (0.054, 0.0), (0.0594, 0.0), (0.06, 0.0008), (0.06, 0.004), (0.0575, 0.006), (0.05, 0.0066),
             (0.0, 0.0068)], BRASS, n=40, M=ml, colfn=lid_col, sharp=35)
    wave_c = shade(C(BRASS_D), -0.22)
    zt = 0.0062
    # the engraved WAVE: two stacked wavy lines, dark brass inlay standing a hair proud, inside an engraved circle
    for y0 in (0.0125, -0.0125):
        ribbon(lb, wave(0.074, 0.0062, 2.0, n=32, y0=y0), 0.0062, 0.0014, wave_c, ml @ T(0, 0, zt))
    ribbon(lb, circle(0.0462, 40), 0.002, 0.0011, shade(C(BRASS_D), -0.05), ml @ T(0, 0, zt), closed=True)
    # inside: an engraved ring (faces down when closed)
    ribbon(lb, circle(0.043, 40), 0.0016, 0.0006, BRASS, ml @ T(0, 0, 0.0016) @ RX(math.pi), closed=True)
    cyl(lb, (0, 0, 0), 0.0036, 0.024, BRASS_L, n=10, axis='X', centered=True, bev=0.0008)
    box(lb, (0, -0.0025, 0.002), (0.022, 0.005, 0.004), BRASS, bevel=0.001)
    # little thumb lip opposite the hinge
    box(lb, (0, 2 * cy - 0.0002, 0.0026), (0.016, 0.004, 0.0034), BRASS_L, bevel=0.0012)
    child(lb, 'Lid', root, COMPASS_HINGE)
    return root


def mys_packing_table():
    ground(0.3, 0.16)
    rng = random.Random(11)
    mb = MB()
    W, Dp, H = 1.4, 0.72, 0.78
    FRAME = '#7E5538'
    # top: five planks, slightly different tones
    for i in range(5):
        y = -Dp / 2 + Dp / 5 * (i + 0.5)
        box(mb, (0, y, H - 0.025), (W, Dp / 5 - 0.003, 0.05), tone('#A9764B', rng, 0.07), bevel=0.01, segs=2)
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(mb, (sx * 0.645, sy * 0.305, 0.365), (0.085, 0.085, 0.73), FRAME, bevel=0.014, segs=2)
        box(mb, (sx * 0.645, 0, 0.675), (0.035, 0.54, 0.1), shade(C(FRAME), -0.06))
        box(mb, (sx * 0.645, 0, 0.2), (0.035, 0.54, 0.06), shade(C(FRAME), -0.06))
    for sy in (-1, 1):
        box(mb, (0, sy * 0.31, 0.675), (1.22, 0.035, 0.1), shade(C(FRAME), -0.06))
    # a drawer in the front apron
    box(mb, (0, 0.33, 0.675), (0.46, 0.012, 0.078), WOOD_L, bevel=0.004)
    cyl(mb, (0, 0.336, 0.675), 0.016, 0.016, BRASS, n=10, axis='Y', bev=0.004)
    # lower shelf: three slats
    for i in range(3):
        y = -0.27 + 0.18 * (i + 0.5)
        box(mb, (0, y, 0.225), (1.24, 0.174, 0.028), tone(WOOD, rng, 0.06), bevel=0.008)
    no_ground()
    z = H
    # --- roll of kraft paper on its holder (viewer's left end)
    rx = 0.49
    box(mb, (rx, 0, z + 0.011), (0.2, 0.58, 0.022), WOOD_L, bevel=0.006)
    for sy in (-1, 1):
        box(mb, (rx, sy * 0.265, z + 0.1), (0.1, 0.028, 0.17), WOOD_L, bevel=0.01, segs=2)
    cyl(mb, (rx, -0.285, z + 0.15), 0.013, 0.57, WOOD_D, n=8, axis='Y')
    kc, kd = C(KRAFT), C(WOOD_D)

    def roll_col(co, n):
        if abs(n.y) > 0.6:
            r = math.hypot(co.x - rx, co.z - (z + 0.15))
            return shade(kd, 0.1) if r < 0.03 else shade(kc, -0.1 if r < 0.06 else -0.02)
        return vc(KRAFT)(co, n)
    rev(mb, [(0.0, 0.0), (0.024, 0.0), (0.034, 0.0), (0.055, 0.0), (0.066, 0.0), (0.078, 0.0), (0.078, 0.46), (0.066, 0.46), (0.055, 0.46), (0.034, 0.46),
             (0.024, 0.46), (0.0, 0.46)], KRAFT, n=20, M=T(rx, -0.23, z + 0.15) @ RX(-math.pi / 2), colfn=roll_col)
    # the loose end pulled out along the table
    path = [(rx + 0.01, z + 0.229), (rx - 0.045, z + 0.215), (rx - 0.085, z + 0.17), (rx - 0.105, z + 0.1), (rx - 0.125, z + 0.035), (rx - 0.16, z + 0.008),
            (rx - 0.23, z + 0.004), (rx - 0.31, z + 0.004)]
    for (xa, za), (xb, zb) in zip(path[:-1], path[1:]):
        nr = Vector((zb - za, 0, xa - xb)).normalized()               # the side of the paper that faces up / away from the roll
        for sg in (1, -1):
            o = nr * (0.0008 * sg)
            quad(mb, [(xa + o.x, -0.2, za + o.z), (xa + o.x, 0.2, za + o.z), (xb + o.x, 0.2, zb + o.z), (xb + o.x, -0.2, zb + o.z)],
                 shade(kc, 0.06 if sg > 0 else -0.1), out=tuple(nr * sg))
    # --- ball of twine
    bx, by = 0.04, -0.2
    ball(mb, (bx, by, z + 0.056), 0.056, '#DDBE8A')
    for k, (ax, az) in enumerate(((0.3, 0.0), (1.2, 0.9), (1.9, 2.0), (0.9, 2.9), (1.5, 4.1))):
        torus(mb, 0.0535, 0.0045, shade(C('#DDBE8A'), -0.14 + 0.05 * (k % 2)), M=T(bx, by, z + 0.056) @ RZ(az) @ RX(ax), n=16, m=4)
    tube(mb, [(bx - 0.04, by + 0.03, z + 0.02), (bx - 0.075, by + 0.06, z + 0.004), (bx - 0.11, by + 0.05, z + 0.004), (bx - 0.14, by + 0.075, z + 0.004)],
         0.004, '#DDBE8A', n=5)
    # --- tape dispenser
    m = T(-0.45, 0.26, z) @ RZ(D(-8))
    box(mb, (0, 0, 0.022), (0.17, 0.06, 0.044), TEAL, bevel=0.012, segs=2, M=m)
    box(mb, (0.03, 0, 0.05), (0.1, 0.06, 0.03), TEAL, bevel=0.01, segs=2, M=m)
    rev(mb, [(0.0, 0.0), (0.043, 0.0), (0.043, 0.034), (0.0, 0.034)], '#EBD9AE', n=16, M=m @ T(0.035, -0.017, 0.066) @ RX(-math.pi / 2))
    cyl(mb, (0.035, -0.019, 0.066), 0.017, 0.038, RUBBER, n=10, axis='Y', M=m)
    box(mb, (-0.078, 0, 0.05), (0.012, 0.05, 0.02), STEEL, bevel=0.002, M=m)
    # --- ink pad (open tin, navy pad) and the rubber stamp beside it
    m = T(-0.13, 0.235, z) @ RZ(D(6))
    box(mb, (0, 0, 0.01), (0.14, 0.095, 0.02), '#22364F', bevel=0.005, M=m)
    box(mb, (0, 0, 0.0215), (0.118, 0.074, 0.005), BLUE, bevel=0.002, M=m)
    ml = m @ T(0.035, -0.085, 0) @ RZ(D(-16))                         # its lid lies beside it
    box(mb, (0, 0, 0.005), (0.14, 0.095, 0.01), '#22364F', bevel=0.004, M=ml)
    box(mb, (0, 0, 0.0105), (0.1, 0.06, 0.002), CREAM, bevel=0, M=ml)
    box(mb, (0, 0.008, 0.012), (0.07, 0.012, 0.0015), BLUE, bevel=0, M=ml)
    rubber_stamp(mb, T(0.02, 0.25, z) @ RZ(D(-14)))
    # --- open cardboard box with the blue wave band
    carton_open(mb, T(-0.44, -0.07, z) @ RZ(D(7)), (0.34, 0.27, 0.2), KRAFT, rng, band=BLUE, fl=0.115)
    # --- loose labels fanned out
    for k, (dx, dy, a) in enumerate(((-0.07, 0.0, -26), (-0.025, 0.012, -9), (0.022, 0.012, 8), (0.07, -0.004, 25))):
        slip(mb, T(-0.14 + dx, -0.02 + dy, z + 0.0005 + k * 0.0034) @ RZ(D(a)), 0.085, 0.125, rng, stripe=BLUE if k != 2 else '#7FB7C9', lines=2)
    # --- two closed boxes on the shelf
    zs = 0.239
    carton(mb, T(-0.3, 0.0, zs) @ RZ(D(-5)), (0.44, 0.34, 0.27), KRAFT)
    carton(mb, T(0.3, 0.02, zs) @ RZ(D(6)), (0.36, 0.3, 0.2), KRAFT_D, label=True)
    return mb.obj('mys_packing_table')


def mys_recycling_basket():
    ground(0.25, 0.18)
    rng = random.Random(4)
    mb = MB()
    r0, r1, H = 0.195, 0.248, 0.43
    dark = '#2C6170'
    # liner (seen between the slats and down the inside), bottom
    rev(mb, [(0.0, 0.0), (r0 - 0.004, 0.0), (r0 - 0.004, 0.03), (r1 - 0.012, H - 0.01), (r1 - 0.026, H - 0.01), (r1 - 0.045, H - 0.1), (0.0, H - 0.1)], dark, n=24)
    rev(mb, [(r0 + 0.004, 0.0), (r0 + 0.01, 0.006), (r0 + 0.01, 0.03), (r0 + 0.004, 0.036)], '#3D7C8E', n=24, close_bottom=False, close_top=False)
    # slats
    n = 18
    tilt = math.atan2(r1 - r0, H)
    for k in range(n):
        a = k / n * TAU + 0.1
        col = ('#4F8FA0', '#5B9DAF')[k % 2]
        m = RZ(a) @ T((r0 + r1) / 2 - 0.003, 0, H / 2 + 0.012) @ RY(tilt)
        box(mb, (0, 0, 0), (0.016, 0.068, H - 0.03), shade(C(col), (-0.07 if k % 2 == 0 else 0.05) + rng.uniform(-0.02, 0.02)), bevel=0.007, segs=2, M=m)
    # hoops and the rounded rim
    for zh in (0.1, 0.32):
        rr = r0 + (r1 - r0) * zh / H + 0.008
        rev(mb, [(rr, zh - 0.013), (rr + 0.006, zh - 0.008), (rr + 0.006, zh + 0.008), (rr, zh + 0.013)], '#356E7E', n=24, close_bottom=False, close_top=False, sharp=None)
    torus(mb, r1 - 0.004, 0.017, WOOD_L, M=T(0, 0, H), n=24, m=8)
    # a cream tag on the front with a little paper-sheet picture
    no_ground()
    rf = r0 + (r1 - r0) * 0.22 / H + 0.012
    m = T(0, rf + 0.004, 0.215) @ RX(-tilt) @ FRONT
    rev(mb, [(0.0, -0.012), (0.062, -0.012), (0.062, 0.006), (0.056, 0.009), (0.0, 0.009)], CREAM, n=16, M=m)
    quad(mb, [(-0.022, -0.03, 0.0102), (0.022, -0.03, 0.0102), (0.022, 0.018, 0.0102), (-0.022, 0.03, 0.0102)], '#4F8FA0', m)
    quad(mb, [(-0.022, 0.03, 0.0102), (0.022, 0.018, 0.0102), (0.01, 0.03, 0.0102)], '#4F8FA0', m)
    quad(mb, [(0.01, 0.03, 0.0108), (0.022, 0.018, 0.0108), (0.01, 0.018, 0.0108)], '#2C6170', m)
    for j in range(3):
        y = 0.008 - j * 0.012
        quad(mb, [(-0.014, y - 0.002, 0.0108), (0.014 - 0.006 * (j == 2), y - 0.002, 0.0108), (0.014 - 0.006 * (j == 2), y + 0.002, 0.0108), (-0.014, y + 0.002, 0.0108)], CREAM, m)
    # the heap: a mound, crumpled balls, torn sheets sticking out
    papers = [CREAM, '#F4EAD3', '#EFE6D2', '#FBF3E2', '#CFE3EE', '#F3EBD8', '#F6D9D3', '#F7EDB9', '#FBF3E2', '#EDE4CF']
    rev(mb, [(0.2, H - 0.03), (0.17, H + 0.01), (0.1, H + 0.04), (0.0, H + 0.05)], '#F1E7D2', n=14, close_bottom=False, sharp=None)
    spots = [(0.0, 0.0)] + [(0.085 * math.cos(a), 0.085 * math.sin(a)) for a in [k / 6 * TAU + 0.3 for k in range(6)]] + \
            [(0.165 * math.cos(a), 0.165 * math.sin(a)) for a in [k / 11 * TAU for k in range(11)]]
    for i, (x, y) in enumerate(spots):
        d = math.hypot(x, y)
        r = rng.uniform(0.05, 0.066) if d < 0.12 else rng.uniform(0.042, 0.054)
        zc = H + 0.055 * (1 - (d / 0.17) ** 2) + (0.012 if d < 0.12 else 0.0) + rng.uniform(-0.008, 0.008)
        paper_ball(mb, (x + rng.uniform(-0.012, 0.012), y + rng.uniform(-0.012, 0.012), zc), r, papers[i % len(papers)], rng)
    for (x, y, az, lean, w, h, col, ln) in ((0.09, -0.07, 0.5, 14, 0.15, 0.2, CREAM, 3), (-0.1, -0.02, -0.7, -18, 0.13, 0.19, '#CFE3EE', 0),
                                            (-0.02, -0.12, 0.15, 24, 0.12, 0.16, '#F7EDB9', 2), (0.03, 0.1, 2.9, 16, 0.14, 0.17, '#F4EAD3', 2)):
        sheet(mb, T(x, y, H - 0.06) @ RZ(az) @ RX(D(lean)), w, h, col, rng, lines=ln)
    return mb.obj('mys_recycling_basket')


def mys_hand_truck():
    ground(0.3, 0.14)
    rng = random.Random(21)
    mb = MB()
    M = T(0, -0.06, 0)                                                # so the footprint is centred on the origin
    fx = 0.17
    # frame: one tube up the left rail, back over the top as the handle, down the right rail
    side = [(fx, 0, 0.03), (fx, 0, 0.55), (fx, 0, 1.02), (fx, -0.012, 1.1), (fx - 0.004, -0.045, 1.175), (fx - 0.03, -0.085, 1.225), (fx - 0.08, -0.1, 1.243)]
    path = side + [(0, -0.1, 1.25)] + [(-x, y, z) for x, y, z in reversed(side)]
    tube(mb, path, 0.018, RED, n=8, M=M)
    tube(mb, [(-0.085, -0.1, 1.247), (0, -0.1, 1.251), (0.085, -0.1, 1.247)], 0.023, RUBBER, n=8, M=M)
    for zb in (0.3, 0.6, 0.9):
        tube(mb, [(-fx, 0, zb), (fx, 0, zb)], 0.014, RED, n=6, M=M, cap0=False, cap1=False)
    box(mb, (0, -0.004, 0.6), (0.05, 0.01, 0.62), shade(C(RED), -0.06), bevel=0.003, M=M)
    # toe plate with its back lip
    box(mb, (0, 0.125, 0.012), (0.4, 0.27, 0.014), STEEL, bevel=0.005, M=M)
    box(mb, (0, 0.0, 0.07), (0.33, 0.014, 0.12), STEEL, bevel=0.005, M=M)
    # axle, brackets, wheels
    ay, az, wr = -0.075, 0.11, 0.11
    cyl(mb, (-0.22, ay, az), 0.012, 0.44, '#6A7077', n=8, axis='X', M=M)
    for sx in (-1, 1):
        tube(mb, [(sx * fx, 0, 0.26), (sx * fx, ay, az)], 0.015, RED, n=6, M=M)
        tube(mb, [(sx * fx, 0, 0.04), (sx * fx, ay, az)], 0.015, RED, n=6, M=M)
        mw = M @ T(sx * 0.218, ay, az) @ RY(sx * math.pi / 2)
        rev(mb, [(0.0, -0.022), (0.06, -0.026), (0.092, -0.027), (0.106, -0.018), (wr, 0.0), (0.106, 0.018), (0.092, 0.027), (0.06, 0.026), (0.06, 0.02), (0.0, 0.02)],
            RUBBER, n=18, M=mw, sharp=50)
        rev(mb, [(0.062, 0.018), (0.062, 0.028), (0.05, 0.033), (0.0, 0.033)], '#E3E5E6', n=14, M=mw, close_bottom=False, sharp=50)
        rev(mb, [(0.024, 0.033), (0.021, 0.041), (0.0, 0.043)], RED, n=10, M=mw, close_bottom=False, sharp=None)
    # three stacked parcels on the plate, leaning on the frame
    no_ground()
    z = 0.019
    carton(mb, M @ T(0.0, 0.155, z) @ RZ(D(2)), (0.38, 0.26, 0.33), KRAFT)
    z += 0.33
    carton(mb, M @ T(-0.012, 0.145, z) @ RZ(D(-5)), (0.33, 0.235, 0.26), KRAFT_D, tape=False, label=True)
    z += 0.26
    carton(mb, M @ T(0.018, 0.13, z) @ RZ(D(8)), (0.255, 0.19, 0.17), KRAFT_L, tape=False, twine=TWINE)
    return mb.obj('mys_hand_truck')


def mys_dispatch_stand():
    ground(0.35, 0.18)
    rng = random.Random(8)
    mb = MB()
    ZT = 1.0
    # ---- counter: plank front and sides, navy kick board, thick top; the back (-Y) is open with one shelf
    n = 9
    pw = 1.24 / n
    for i in range(n):
        box(mb, (-0.62 + pw * (i + 0.5), 0.272, 0.475), (pw - 0.004, 0.032, 0.95), tone(WOOD, rng, 0.07), bevel=0.007)
    for sx in (-1, 1):
        for j in range(4):
            box(mb, (sx * 0.634, -0.3 + 0.14 * (j + 0.5), 0.475), (0.032, 0.136, 0.95), tone(WOOD, rng, 0.07), bevel=0.007)
        box(mb, (sx * 0.632, 0.268, 0.475), (0.07, 0.07, 0.95), WOOD_D, bevel=0.012, segs=2)
        box(mb, (sx * 0.655, -0.02, 0.06), (0.02, 0.58, 0.12), NAVY, bevel=0.005)
    box(mb, (0, 0.298, 0.06), (1.33, 0.022, 0.12), NAVY, bevel=0.005)
    box(mb, (0, 0.292, 0.915), (1.2, 0.014, 0.05), NAVY, bevel=0.004)
    box(mb, (0, -0.02, 0.5), (1.24, 0.5, 0.028), WOOD_L, bevel=0.006)
    box(mb, (0, -0.285, 0.91), (1.24, 0.035, 0.07), WOOD_D, bevel=0.006)
    no_ground()
    box(mb, (0, 0.005, ZT - 0.026), (1.37, 0.67, 0.052), WOOD_L, bevel=0.014, segs=2)
    # life ring on the front
    lm = T(0, 0.292, 0.5) @ RX(math.pi / 2)
    for k in range(8):
        a0 = k / 8 * TAU + TAU / 16
        torus(mb, 0.15, 0.04, RED if k % 2 else '#F6EEDD', M=lm, n=4, m=8, arc=(a0, a0 + TAU / 8), squash=0.8)
    # ---- pigeonhole cabinet along the back edge: two towers and a top row, with a service window between
    yc, dp = -0.215, 0.23
    z0, zm, z1, z2 = ZT, 1.16, 1.32, 1.485
    t = 0.022

    def bv(x, a, b):
        box(mb, (x, yc, (a + b) / 2), (t, dp, b - a), WOOD, bevel=0.005)

    def bh(xa, xb, zz, th=t, d=dp, col=WOOD):
        box(mb, ((xa + xb) / 2, yc + (d - dp) / 2, zz), (xb - xa, d, th), col, bevel=0.005)
    for sx in (-1, 1):
        bv(sx * 0.622, z0, z2)
        bv(sx * 0.462, z0, z1)
        bv(sx * 0.302, z0, z1)
        bh(min(sx * 0.302, sx * 0.622), max(sx * 0.302, sx * 0.622), zm)
        box(mb, (sx * 0.462, yc - dp / 2 + 0.006, (z0 + z1) / 2), (0.34, 0.012, z1 - z0), WOOD_D, bevel=0)
    bh(-0.633, 0.633, z1)
    xs_top = [-0.622 + 1.244 * i / 5 for i in range(6)]
    for x in xs_top[1:-1]:
        bv(x, z1, z2)
    box(mb, (0, yc - dp / 2 + 0.006, (z1 + z2) / 2), (1.26, 0.012, z2 - z1), WOOD_D, bevel=0)
    bh(-0.655, 0.655, z2, th=0.03, d=dp + 0.03, col=WOOD_D)
    yf = yc + dp / 2                                                  # front of the cabinet

    def rolls(x, zb, k, w):
        """k rolled papers lying front-to-back in a cubby whose floor centre is (x, zb)."""
        r = 0.023
        places = [(-r, r), (r, r), (0, r * 2.72)][:k] if w < 0.2 else [(-2 * r, r), (0, r), (2 * r, r), (-r, r * 2.72)][:k]
        for i, (dx, dz) in enumerate(places):
            col = (CREAM, '#F1E6CE', '#EADFC6', CREAM)[i % 4]
            y0 = yf - dp + 0.02 + rng.uniform(0, 0.012)
            cyl(mb, (x + dx, y0, zb + dz), r, dp - 0.012, col, n=9, axis='Y')
            rev(mb, [(r + 0.002, 0.0), (r + 0.002, 0.016)], (BLUE, RED, TEAL)[(i + int(x * 10)) % 3], n=9, M=T(x + dx, y0 + dp * 0.55, zb + dz) @ RX(-math.pi / 2),
                close_bottom=False, close_top=False)

    def letters(x, zb, k):
        for i in range(k):
            m = T(x - 0.035 + i * 0.022, yc + 0.012, zb) @ RY(D(-14 + 5 * i))
            box(mb, (0, 0, 0.05), (0.006, dp - 0.04, 0.1), (CREAM, '#F1E6CE', '#CFE3EE')[i % 3], bevel=0.001, M=m)

    def small_parcel(x, zb, col, w=0.11):
        carton(mb, T(x, yc + 0.02, zb) @ RZ(D(rng.uniform(-6, 6))), (w, 0.17, 0.085), col, tape=True)
    zb0, zb1, zb2 = z0 + 0.0, zm + t / 2, z1 + t / 2
    xa, xb = 0.382, 0.542                                             # tower cubby centres (|x|)
    rolls(xa, zb1, 3, 0.14); letters(xb, zb1, 4); small_parcel(xa, zb0, KRAFT); rolls(xb, zb0, 2, 0.14)
    letters(-xa, zb1, 3); rolls(-xb, zb1, 3, 0.14); rolls(-xa, zb0, 2, 0.14); small_parcel(-xb, zb0, KRAFT_D)
    tops = [(xs_top[i] + xs_top[i + 1]) / 2 for i in range(5)]
    rolls(tops[0], zb2, 4, 0.22); small_parcel(tops[1], zb2, KRAFT_L, 0.16); letters(tops[2] + 0.03, zb2, 5); rolls(tops[3], zb2, 3, 0.22)
    small_parcel(tops[4], zb2, KRAFT, 0.15)
    # ---- teal sign board across the top (blank: the game writes on it)
    sw, sh, sz_ = 1.15, 0.26, z2 + 0.015 + 0.13
    sy = yf - 0.03
    box(mb, (0, sy, sz_), (sw - 0.02, 0.04, sh - 0.02), TEAL, bevel=0.004)
    fr = '#E6C98F'
    for sg in (-1, 1):
        box(mb, (0, sy + 0.004, sz_ + sg * (sh / 2 - 0.014)), (sw, 0.052, 0.028), fr, bevel=0.007, segs=2)
        box(mb, (sg * (sw / 2 - 0.014), sy + 0.004, sz_), (0.028, 0.052, sh), fr, bevel=0.007, segs=2)
    # ---- on the counter: brass bell, tray with four slips, ink stamp, a parcel
    m = T(0.44, 0.13, ZT)
    rev(mb, [(0.06, 0.0), (0.06, 0.008), (0.054, 0.013), (0.0, 0.013)], WOOD_D, n=16, M=m, close_bottom=False)
    rev(mb, [(0.052, 0.013), (0.052, 0.02), (0.046, 0.04), (0.03, 0.056), (0.012, 0.063), (0.0, 0.064)], BRASS, n=18, M=m, close_bottom=False, sharp=None)
    cyl(mb, (0, 0, 0.062), 0.007, 0.014, BRASS_D, n=8, M=m)
    ball(mb, (0, 0, 0.08), 0.011, BRASS_L, M=m, subdiv=1)
    m = T(0.0, 0.14, ZT) @ RZ(D(-3))
    tw, td = 0.37, 0.21
    box(mb, (0, 0, 0.006), (tw, td, 0.012), WOOD_L, bevel=0.003, M=m)
    for sg in (-1, 1):
        box(mb, (0, sg * (td / 2 - 0.008), 0.02), (tw, 0.016, 0.04), WOOD, bevel=0.005, M=m)
        box(mb, (sg * (tw / 2 - 0.008), 0, 0.02), (0.016, td - 0.02, 0.04), WOOD, bevel=0.005, M=m)
    for k in range(4):
        slip(mb, m @ T(-0.126 + k * 0.084, 0.0, 0.0125 + 0.001 * (k % 2)) @ RZ(D((-5, 3, -2, 6)[k])), 0.07, 0.15, rng, stripe=BLUE, lines=3)
    rubber_stamp(mb, T(0.27, 0.2, ZT) @ RZ(D(18)))
    carton(mb, T(-0.44, 0.12, ZT) @ RZ(D(14)), (0.21, 0.16, 0.115), KRAFT, tape=False, twine=TWINE)
    root = mb.obj('mys_dispatch_stand')
    anchor('Anchor_Sign', root, (0, sy + 0.021, sz_))
    return root


CRATE_LID_HOME = (0.0, 0.0, 0.625)


def mys_crate():
    ground(0.25, 0.16)
    rng = random.Random(15)
    mb = MB()
    W, Dp, H = 0.8, 0.6, 0.6
    # dark core (what shows between the slats) and the inner floor 0.12 below the rim
    box(mb, (0, 0, 0.245), (W - 0.07, Dp - 0.07, 0.45), '#4A3020', bevel=0)
    box(mb, (0, 0, 0.474), (W - 0.06, Dp - 0.06, 0.012), shade(C(WOOD_L), -0.1), bevel=0)
    # slats: four boards on each side
    sh, gap = 0.134, 0.0133
    for k in range(4):
        zc = 0.02 + sh / 2 + k * (sh + gap)
        for sy in (-1, 1):
            box(mb, (0, sy * (Dp / 2 - 0.0205), zc), (W - 0.03, 0.025, sh), tone(WOOD_L, rng, 0.08), bevel=0.006)
        for sx in (-1, 1):
            box(mb, (sx * (W / 2 - 0.0205), 0, zc), (0.025, Dp - 0.03, sh), tone(WOOD_L, rng, 0.08), bevel=0.006)
    # corner posts, bottom runners, end battens (the rope handles hang from those)
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(mb, (sx * (W / 2 - 0.035), sy * (Dp / 2 - 0.035), H / 2), (0.07, 0.07, H), WOOD_D, bevel=0.012, segs=2)
        box(mb, (sx * (W / 2 - 0.004), 0, 0.3), (0.022, 0.1, 0.54), WOOD_D, bevel=0.006)
        box(mb, (sx * 0.22, -(Dp / 2 - 0.004), 0.3), (0.085, 0.022, 0.54), WOOD_D, bevel=0.006)   # two battens on the back
        # rope handle
        x0 = sx * (W / 2 + 0.008)
        pts = [(x0, -0.1, 0.42), (x0 + sx * 0.016, -0.095, 0.4), (x0 + sx * 0.034, -0.06, 0.35), (x0 + sx * 0.04, 0.0, 0.33), (x0 + sx * 0.034, 0.06, 0.35),
               (x0 + sx * 0.016, 0.095, 0.4), (x0, 0.1, 0.42)]
        tube(mb, pts, 0.013, '#DDBE8A', n=6)
        for sy in (-1, 1):
            ball(mb, (x0 + sx * 0.004, sy * 0.1, 0.424), 0.02, '#CFAE78', subdiv=1)
            box(mb, (sx * (W / 2 - 0.003), sy * 0.1, 0.424), (0.028, 0.06, 0.06), WOOD, bevel=0.01)
    for sy in (-1, 1):
        box(mb, (0, sy * 0.19, 0.012), (W - 0.02, 0.07, 0.024), WOOD_D, bevel=0.006)
    # blank label plate on the front, held by four brass tacks
    no_ground()
    yl = Dp / 2 - 0.008 + 0.006
    box(mb, (0, yl - 0.005, 0.31), (0.5, 0.01, 0.22), '#F7EDD6', bevel=0.003)
    for sx in (-1, 1):
        for sz in (-1, 1):
            ball(mb, (sx * 0.232, yl, 0.31 + sz * 0.092), 0.008, BRASS, subdiv=1, scale=(1, 0.6, 1))
    root = mb.obj('mys_crate')
    anchor('Anchor_Label', root, (0, yl + 0.002, 0.31))

    # lid: five planks on two cross battens, origin at its centre
    lb = MB()
    for i in range(5):
        y = -0.32 + 0.128 * (i + 0.5)
        box(lb, (0, y, -0.01), (0.84, 0.125, 0.03), tone(WOOD_L, rng, 0.08), bevel=0.007)
    for sx in (-1, 1):
        box(lb, (sx * 0.27, 0, 0.014), (0.1, 0.62, 0.022), WOOD_D, bevel=0.006)
        for i in range(5):
            ball(lb, (sx * 0.27, -0.32 + 0.128 * (i + 0.5), 0.025), 0.008, '#3A3F45', subdiv=1, scale=(1, 1, 0.5))
    child(lb, 'Lid', root, CRATE_LID_HOME)

    # straw: a mound with loose strands, filling the inside to just below the rim; origin at its centre
    sb = MB()
    hx, hy = 0.366, 0.266                                             # the inside of the crate
    zc, zbot = 0.53, -0.042

    def surf(x, y):
        e = max(abs(x) / hx, abs(y) / hy)
        return 0.027 + 0.009 * math.sin(x * 15 + 0.8) * math.cos(y * 19 + 0.3) + 0.005 * math.sin(x * 37 + y * 29) - 0.016 * clamp((e - 0.75) / 0.25) ** 2
    base = shade(C(STRAW), -0.16)
    nx, ny = 10, 8
    bm = bmesh.new()
    grid = [[bm.verts.new((-hx + 2 * hx * i / nx, -hy + 2 * hy * j / ny, surf(-hx + 2 * hx * i / nx, -hy + 2 * hy * j / ny))) for j in range(ny + 1)] for i in range(nx + 1)]
    for i in range(nx):
        for j in range(ny):
            bm.faces.new([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]])
    rim = [grid[i][0] for i in range(nx + 1)] + [grid[nx][j] for j in range(1, ny + 1)] + [grid[i][ny] for i in range(nx - 1, -1, -1)] + [grid[0][j] for j in range(ny - 1, 0, -1)]
    low = [bm.verts.new((v.co.x, v.co.y, zbot)) for v in rim]
    for k in range(len(rim)):
        k2 = (k + 1) % len(rim)
        bm.faces.new([rim[k2], rim[k], low[k], low[k2]])
    bm.faces.new(low)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    sb.merge(bm, PAINT, base, smooth=True,
             colfn=lambda co, n: shade(base, 0.1 * math.sin(co.x * 53 + co.y * 41) + 0.07 * math.sin(co.x * 23 - co.y * 67) - (0.12 if n.z < 0.3 else 0.0)))
    cols = [STRAW, '#F2DC9A', '#D9B455', '#E8C66A', '#F6E7B4', '#CFA94E', '#EBD083']
    for i in range(175):
        x, y = rng.uniform(-hx * 0.93, hx * 0.93), rng.uniform(-hy * 0.92, hy * 0.92)
        a = rng.uniform(0, TAU)
        L = rng.uniform(0.1, 0.24)
        bend = rng.uniform(-0.05, 0.05)
        lift = rng.uniform(0.003, 0.02)
        pts = []
        for tt in (0.0, 0.33, 0.67, 1.0):
            u = (tt - 0.5) * L
            v = bend * math.sin(tt * math.pi)
            px = clamp(x + math.cos(a) * u - math.sin(a) * v, -hx + 0.01, hx - 0.01)
            py = clamp(y + math.sin(a) * u + math.cos(a) * v, -hy + 0.01, hy - 0.01)
            pts.append((px, py, min(surf(px, py) + 0.003 + lift * math.sin(tt * math.pi), 0.06)))
        r = rng.uniform(0.004, 0.0062)
        tube(sb, pts, [r * 0.75, r, r, r * 0.75], shade(C(cols[i % len(cols)]), rng.uniform(-0.07, 0.07)), n=3, cap0=False, cap1=False)
    child(sb, 'Straw', root, (0, 0, zc))
    anchor('Anchor_Item', root, (0, 0, zc + 0.045))
    return root


def mys_parcel():
    no_ground()
    mb = MB()
    s = (0.22, 0.16, 0.12)
    sx, sy, sz = s
    box(mb, (0, 0, sz / 2), s, KRAFT, bevel=0.011, segs=2)
    # wrapping-paper folds on the two ends
    fold = shade(C(KRAFT), -0.12)
    for sg in (-1, 1):
        x = sg * (sx / 2 + 0.0008)
        hh, hw = sz / 2 - 0.014, sy / 2 - 0.014
        for (a, b, c_) in (((-hw, hh), (hw, hh), (0, 0.004)), ((-hw, -hh), (hw, -hh), (0, -0.004))):
            mb.face([(x, a[0], sz / 2 + a[1]), (x, b[0], sz / 2 + b[1]), (x, c_[0], sz / 2 + c_[1])], PAINT, fold, out=(sg, 0, 0))
    # twine tied in a cross (off centre, so the label has room), with a bow
    tx, ty = -0.05, -0.032
    wrap_loop(mb, I4, s, TWINE, 'X', off=ty, r=0.0032, n=6)
    wrap_loop(mb, I4, s, TWINE, 'Y', off=tx, r=0.0032, n=6)
    zt = sz + 0.006
    ball(mb, (tx, ty, zt), 0.0075, TWINE, subdiv=1)
    for sg in (-1, 1):
        torus(mb, 0.014, 0.0027, TWINE, M=T(tx, ty, zt) @ RZ(D(35)) @ T(sg * 0.016, 0, 0.003) @ RY(sg * D(-18)), n=10, m=5)
        tube(mb, [(tx, ty, zt), (tx + sg * 0.012, ty - 0.018, sz + 0.004), (tx + sg * 0.02, ty - 0.036, sz + 0.0035)], 0.0027, TWINE, n=5)
    # cream label with the blue wavy stripe
    lw, ld = 0.118, 0.074
    m = T(0.04, 0.03, sz) @ RZ(D(-4))
    box(mb, (0, 0, 0.0012), (lw, ld, 0.0024), CREAM, bevel=0, M=m)
    ribbon(mb, wave(lw * 0.82, 0.0062, 2.0, n=28, y0=0.012), 0.0072, 0.0012, BLUE, m @ T(0, 0, 0.0024))
    for j, w in enumerate((0.07, 0.05)):
        y = -0.012 - j * 0.012
        quad(mb, [(-lw * 0.4, y - 0.002, 0.0032), (-lw * 0.4 + w, y - 0.002, 0.0032), (-lw * 0.4 + w, y + 0.002, 0.0032), (-lw * 0.4, y + 0.002, 0.0032)],
             shade(C(INK), 0.4), m)
    return mb.obj('mys_parcel')


def mys_club_sign():
    ground(0.3, 0.16)
    mb = MB()
    Wd, top, half = 0.66, 0.95, 0.21
    lean = math.atan2(half - 0.02, top)
    L = math.hypot(top, half - 0.02) - 0.008
    front = None
    for s in (1, -1):
        M = T(0, s * (half + 0.02) / 2, top / 2) @ RX(s * lean)
        for x in (-Wd / 2 + 0.032, Wd / 2 - 0.032):
            box(mb, (x, 0, 0), (0.064, 0.042, L), WOOD_L, bevel=0.012, segs=2, M=M)
        box(mb, (0, 0, L / 2 - 0.036), (Wd - 0.064, 0.042, 0.072), WOOD_L, bevel=0.012, segs=2, M=M)
        box(mb, (0, 0, -L / 2 + 0.165), (Wd - 0.064, 0.042, 0.064), WOOD_L, bevel=0.012, segs=2, M=M)
        zb0, zb1 = -L / 2 + 0.19, L / 2 - 0.065
        box(mb, (0, 0, (zb0 + zb1) / 2), (Wd - 0.1, 0.022, zb1 - zb0), BOARD, bevel=0, M=M)
        # chalk ledge with two sticks of chalk
        box(mb, (0, s * 0.03, -L / 2 + 0.178), (0.3, 0.03, 0.014), WOOD, bevel=0.004, M=M)
        for cx, col in ((-0.05, '#FFFFFF'), (0.04, '#F6C5CF')):
            cyl(mb, (cx - 0.025, s * 0.032, -L / 2 + 0.191), 0.006, 0.05, col, n=6, axis='X', M=M)
        if s > 0:
            front = M @ Vector((0, 0.0115, (zb0 + zb1) / 2))
    box(mb, (0, 0, top + 0.004), (Wd + 0.03, 0.1, 0.036), WOOD, bevel=0.012, segs=2)
    for sx in (-1, 1):                                                # the stays that keep the board open
        tube(mb, [(sx * (Wd / 2 - 0.004), -0.13, 0.38), (sx * (Wd / 2 - 0.004), 0.13, 0.38)], 0.007, '#3A3F45', n=5)
    # brass magnifying-glass ornament on the top bar
    no_ground()
    m = T(0.012, 0, top + 0.022) @ RY(D(26))
    cyl(mb, (0, 0, -0.004), 0.011, 0.05, BRASS_D, n=10, M=m, bev=0.003)
    rev(mb, [(0.014, 0.04), (0.016, 0.046), (0.012, 0.052)], BRASS_L, n=10, M=m, close_bottom=False, close_top=False, sharp=None)
    mr = m @ T(0, 0, 0.052 + 0.058) @ RX(math.pi / 2)
    torus(mb, 0.05, 0.011, BRASS, M=mr, n=22, m=8)
    rev(mb, [(0.0, -0.004), (0.03, -0.003), (0.045, 0.0), (0.03, 0.003), (0.0, 0.004)], '#CFEAF0', n=18, M=mr, sharp=None)
    root = mb.obj('mys_club_sign')
    anchor('Anchor_Sign', root, tuple(front))
    return root


MAG_TILT = 28.0        # degrees: the handle points to the viewer's lower right


def mys_magnifier():
    no_ground()
    mb = MB()
    M = RY(D(MAG_TILT))
    zl = 0.087                                                        # lens centre above the model's centre
    R, r = 0.08, 0.017
    mr = M @ T(0, 0, zl) @ RX(math.pi / 2)
    torus(mb, R, r, BRASS, M=mr, n=30, m=10, squash=1.15)
    torus(mb, R, 0.006, BRASS_L, M=mr @ T(0, 0, -0.017), n=30, m=5)   # a bright bead round the front of the rim
    torus(mb, R, 0.006, BRASS_L, M=mr @ T(0, 0, 0.017), n=30, m=5)
    # ferrule and handle
    zt = zl - R - r + 0.004
    rev(mb, [(0.0, zt - 0.052), (0.021, zt - 0.052), (0.024, zt - 0.045), (0.024, zt - 0.036), (0.019, zt - 0.03), (0.018, zt - 0.012), (0.022, zt - 0.006),
             (0.022, zt + 0.004), (0.0, zt + 0.004)], BRASS, n=16, M=M, sharp=50)
    zh = zt - 0.05
    rev(mb, [(0.0, zh - 0.106), (0.012, zh - 0.104), (0.021, zh - 0.096), (0.026, zh - 0.08), (0.028, zh - 0.055), (0.025, zh - 0.025), (0.02, zh), (0.0, zh)],
        WOOD_D, n=16, M=M, sharp=None, colfn=vc(WOOD_D, lo=-0.12, hi=0.16))
    rev(mb, [(0.0, zh - 0.112), (0.01, zh - 0.111), (0.014, zh - 0.104), (0.012, zh - 0.098)], BRASS_L, n=12, M=M, close_top=False, sharp=None)
    root = mb.obj('mys_magnifier')
    lb = MB()
    rev(lb, [(0.0, -0.009), (0.035, -0.0075), (0.06, -0.004), (0.07, 0.0), (0.06, 0.004), (0.035, 0.0075), (0.0, 0.009)], (1, 1, 1, 1), n=24, mat=GLASS,
        M=RX(math.pi / 2), sharp=None, colfn=lambda co, n: (1, 1, 1, 1))
    lens = child(lb, 'Lens', root, tuple(M @ Vector((0, 0, zl))))
    bpy.context.view_layer.update()
    mn, mx = bounds(root)                                             # origin at the centre of the whole thing
    c = (mn + mx) / 2
    root.data.transform(Matrix.Translation(-c))
    lens.location = Vector(lens.location) - c
    return root


BUILD = {'mys_display_case': mys_display_case, 'mys_compass': mys_compass, 'mys_packing_table': mys_packing_table,
         'mys_recycling_basket': mys_recycling_basket, 'mys_hand_truck': mys_hand_truck, 'mys_dispatch_stand': mys_dispatch_stand,
         'mys_crate': mys_crate, 'mys_parcel': mys_parcel, 'mys_club_sign': mys_club_sign, 'mys_magnifier': mys_magnifier}


# ================================================================================================ rendering
def family(root):
    return [root] + list(root.children_recursive)


def world_points(root):
    pts = []
    for o in family(root):
        if o.type == 'MESH' and not o.hide_render:
            mw = o.matrix_world
            pts.extend(mw @ v.co for v in o.data.vertices)
    return pts


def bounds(root):
    pts = world_points(root)
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx


def tris(root):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in family(root) if o.type == 'MESH')


def glass_preview(alpha):
    """Cycles stand-in for the game's clear glass: a pale blue film, noise-free in the transparent pictures."""
    m = bpy.data.materials.get(GLASS)
    if not m:
        return
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    add = nt.nodes.new('ShaderNodeAddShader')
    tr = nt.nodes.new('ShaderNodeBsdfTransparent')
    em = nt.nodes.new('ShaderNodeEmission')
    tr.inputs['Color'].default_value = (1 - alpha, 1 - alpha, 1 - alpha, 1)
    em.inputs['Color'].default_value = (0.62, 0.84, 1.0, 1)
    em.inputs['Strength'].default_value = alpha
    nt.links.new(tr.outputs[0], add.inputs[0]); nt.links.new(em.outputs[0], add.inputs[1])
    nt.links.new(add.outputs[0], out.inputs['Surface'])


def shoot(path, root, w, h, view, lens=70, margin=1.1, transparent=False, samples=48, amb=0.6, key=1.8, fill=0.5, glass=0.16):
    """Render root (and its children) from direction `view` (the camera sits that way from the prop), framed tightly."""
    sc = bpy.context.scene
    glass_preview(glass)
    bpy.context.view_layer.update()
    pts = world_points(root)
    mn, mx = bounds(root)
    ctr = (mn + mx) / 2
    temp = []
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = samples
    try:
        sc.cycles.use_denoising = True
    except Exception:
        pass
    sc.render.resolution_x = w; sc.render.resolution_y = h; sc.render.resolution_percentage = 100
    sc.render.film_transparent = transparent
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA' if transparent else 'RGB'
    sc.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.get('mys_world') or bpy.data.worlds.new('mys_world')
    sc.world = world; world.use_nodes = True
    bg = world.node_tree.nodes['Background']
    bg.inputs[0].default_value = (1, 1, 1, 1) if transparent else (0.9, 0.95, 1.0, 1)
    bg.inputs[1].default_value = amb
    d = Vector(view).normalized()
    cam = bpy.data.objects.new('mys_cam', bpy.data.cameras.new('mys_cam')); sc.collection.objects.link(cam); sc.camera = cam; temp.append(cam)
    cam.data.lens = lens
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    cam.location = ctr + d * 5
    bpy.context.view_layer.update()
    co, _ = cam.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), [c for p in pts for c in p])
    dist = max(1e-3, (Vector(co) - ctr).dot(d))
    cam.location = Vector(co) + d * dist * (margin - 1)
    cam.data.clip_start = dist * 0.05; cam.data.clip_end = dist * 20 + 60
    az = math.atan2(d.y, d.x) if abs(d.z) < 0.98 else -math.pi / 2
    for name, daz, el, energy, ang in (('key', 42, 52, key, 22), ('fill', -65, 24, fill, 40)):
        a = az + math.radians(daz); e = math.radians(el)
        Ld = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        sun = bpy.data.objects.new('mys_' + name, bpy.data.lights.new('mys_' + name, 'SUN')); sc.collection.objects.link(sun); temp.append(sun)
        sun.rotation_euler = (-Ld).to_track_quat('-Z', 'Y').to_euler(); sun.data.energy = energy; sun.data.angle = math.radians(ang)
    if not transparent:
        me = bpy.data.meshes.new('mys_ground'); s = 60
        me.from_pydata([(-s, -s, mn.z), (s, -s, mn.z), (s, s, mn.z), (-s, s, mn.z)], [], [(0, 1, 2, 3)])
        g = bpy.data.objects.new('mys_ground', me); sc.collection.objects.link(g); temp.append(g)
        gm = bpy.data.materials.get('mys_ground') or bpy.data.materials.new('mys_ground')
        gm.use_nodes = True
        gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.62, 0.66, 0.6, 1)
        gm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
        me.materials.append(gm)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    for o in temp:
        dat = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        if isinstance(dat, bpy.types.Mesh):
            bpy.data.meshes.remove(dat)
        elif isinstance(dat, bpy.types.Camera):
            bpy.data.cameras.remove(dat)
        elif isinstance(dat, bpy.types.Light):
            bpy.data.lights.remove(dat)
    print('MYS rendered', path, flush=True)


def kid(root, name):
    return next(o for o in root.children if o.name.split('.')[0] == name)


def pose_crate_lid(root, mode):
    lid = kid(root, 'Lid')
    lid.hide_render = mode == 'off'
    if mode == 'aside':          # leaning against the back of the crate, so the straw shows
        lid.location = (0.06, -0.42, 0.36); lid.rotation_euler = (D(68), 0, D(-4))
    else:
        lid.location = CRATE_LID_HOME; lid.rotation_euler = (0, 0, 0)


def pose_compass(root, open_deg, needle_deg=0.0):
    kid(root, 'Lid').rotation_euler = (D(-open_deg), 0, 0)
    kid(root, 'Needle').rotation_euler = (0, 0, D(needle_deg))


VIEW = {'mys_compass': (0.45, -0.75, 1.0), 'mys_parcel': (0.6, 1.0, 0.8), 'mys_magnifier': (0.35, 1.0, 0.15), 'mys_crate': (0.62, 1.0, 0.62),
        'mys_recycling_basket': (0.5, 1.0, 0.7), 'mys_packing_table': (0.55, 1.0, 0.6)}


def preview(pid, root):
    if pid == 'mys_crate':
        pose_crate_lid(root, 'aside')
    shoot(os.path.join(PREVIEW, pid + '.png'), root, 900, 700, VIEW.get(pid, (0.6, 1.0, 0.45)), lens=60, margin=1.12, samples=40)
    if pid == 'mys_crate':
        pose_crate_lid(root, 'on')


SOFT = dict(amb=0.56, key=1.55, fill=0.45)      # the UI pictures: close to the vertex colours, no hard shadows
WARM = dict(amb=0.8, key=2.1, fill=0.6)         # the wooden things: as bright as the town's sun makes them


def art(pid, root):
    A = lambda n: os.path.join(ART, n)
    if pid == 'mys_compass':
        pose_compass(root, 0)
        shoot(A('compass.png'), root, 640, 640, (0.0, -0.3, 1.0), lens=110, margin=1.06, transparent=True, samples=64, **SOFT)
        pose_compass(root, 110, -32)
        shoot(A('compass_open.png'), root, 640, 640, (0.3, -1.0, 1.05), lens=110, margin=1.06, transparent=True, samples=64, **SOFT)
        pose_compass(root, 0)
    elif pid == 'mys_crate':
        # (a little from above, so the lid shows; the label plate stays square to the viewer: the game writes on it)
        pose_crate_lid(root, 'on')
        shoot(A('crate.png'), root, 640, 560, (0.0, 1.0, 0.2), lens=140, margin=1.05, transparent=True, samples=64, **WARM)
        pose_crate_lid(root, 'off')
        shoot(A('crate_open.png'), root, 640, 560, (0.0, 1.0, 0.6), lens=110, margin=1.05, transparent=True, samples=64, **WARM)
        pose_crate_lid(root, 'on')
    elif pid == 'mys_display_case':
        # the case as the library shows it: empty (the case's first screen), and with the compass home again
        view = (0.42, 1.0, 0.3)
        shoot(A('display_case.png'), root, 600, 800, view, lens=100, margin=1.04, transparent=True, samples=64, glass=0.12, **WARM)
        comp = mys_compass()
        comp.parent = root; comp.location = (0, 0, 0.99); comp.scale = (1.7, 1.7, 1.7); comp.rotation_euler = (0, 0, D(-18))
        pose_compass(comp, 108, -28)
        shoot(A('display_case_full.png'), root, 600, 800, view, lens=100, margin=1.04, transparent=True, samples=64, glass=0.12, **WARM)
        for o in family(comp):
            me = o.data
            bpy.data.objects.remove(o, do_unlink=True)
            if isinstance(me, bpy.types.Mesh):
                bpy.data.meshes.remove(me)
    elif pid == 'mys_parcel':
        shoot(A('parcel.png'), root, 512, 512, (0.62, 1.0, 0.85), lens=100, margin=1.06, transparent=True, samples=64, **SOFT)
    elif pid == 'mys_magnifier':
        shoot(A('magnifier.png'), root, 384, 384, (0.0, 1.0, 0.0), lens=120, margin=1.06, transparent=True, samples=96, glass=0.3, **SOFT)


def contact_sheet(folder, ids, cols=4, tw=450, th=350):
    """All the previews on one sheet (reads the PNGs back, so a partial rebuild keeps the whole sheet)."""
    import numpy as np
    tiles = []
    for pid in ids:
        f = os.path.join(folder, pid + '.png')
        if not os.path.exists(f):
            continue
        img = bpy.data.images.load(f, check_existing=False)
        w, h = img.size
        a = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        a = a.reshape(h, w, 4)
        fy, fx = max(1, h // th), max(1, w // tw)
        a = a[:th * fy, :tw * fx].reshape(th, fy, tw, fx, 4).mean(axis=(1, 3))
        tiles.append(a)
        bpy.data.images.remove(img)
    if not tiles:
        return
    rows = (len(tiles) + cols - 1) // cols
    gap = 8
    Wp, Hp = cols * tw + (cols + 1) * gap, rows * th + (rows + 1) * gap
    sheet_px = np.ones((Hp, Wp, 4), dtype=np.float32)
    sheet_px[:, :, :3] = (0.16, 0.2, 0.24)
    for i, a in enumerate(tiles):
        r, c = divmod(i, cols)
        y0 = Hp - (r + 1) * (th + gap)
        x0 = gap + c * (tw + gap)
        sheet_px[y0:y0 + th, x0:x0 + tw] = a
    out = bpy.data.images.new('mys_sheet', Wp, Hp, alpha=False)
    out.pixels.foreach_set(sheet_px.ravel())
    out.filepath_raw = os.path.join(folder, 'contact_sheet.png'); out.file_format = 'PNG'
    out.save()
    bpy.data.images.remove(out)
    print('MYS contact sheet', os.path.join(folder, 'contact_sheet.png'), flush=True)


def main():
    reset()
    unknown = [i for i in IDS if i not in BUILD]
    if unknown:
        raise SystemExit('unknown prop id(s): ' + ', '.join(unknown) + '   (known: ' + ', '.join(BUILD) + ')')
    for pid, fn in BUILD.items():
        if IDS and pid not in IDS:
            continue
        clear_scene()
        root = fn()
        bpy.context.view_layer.update()
        mn, mx = bounds(root)
        kids = ', '.join('%s[%s]' % (o.name, o.type.lower()) for o in root.children_recursive)
        print('MYS %-22s tris %5d  size %.3f x %.3f x %.3f  min (%.3f %.3f %.3f)  max (%.3f %.3f %.3f)  children: %s' % (
            pid, tris(root), *(mx - mn), *mn, *mx, kids or '-'), flush=True)
        export([root], os.path.join(OUT, pid + '.fbx'))
        if PREVIEW:
            preview(pid, root)
        if ART:
            art(pid, root)
    if PREVIEW:
        contact_sheet(PREVIEW, list(BUILD))
    print('MYS done', flush=True)


if __name__ == '__main__':
    main()
