"""Garden seating and garden tables (design folders Garden/Grd seating, Garden/Grd tables) - modeller gar_b."""
import math, random
from dept_items.common import *

def tint(mat, h):
    """Vertex colour for a textured material (M_Wood / M_Wicker) that keeps the hue of h: like wood()/through() but
    scaled down instead of clipped when h is brighter than the texture can show."""
    c = hexc(h); m = MULT.get(mat, (1, 1, 1))
    r = [c[i] / m[i] for i in range(3)]
    k = max(1.0, max(r))
    return (r[0] / k, r[1] / k, r[2] / k, 1)


def wood(h):
    return tint('M_Wood', h)


IRON = through('M_PaintedMetal', '#323135')
IRON_L = through('M_PaintedMetal', '#46454A')


# ------------------------------------------------------------------ local helpers
def V3(p):
    return Vector(p)


def beam(kb, a, b, w, d, mat, colr, r=0.02, segs=2):
    """A soft square beam from a to b (w across local x, d across local y; local y leans to world up)."""
    a, b = Vector(a), Vector(b)
    dv = b - a
    rot = dv.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    with kb.at(T((a + b) / 2) @ rot):
        kb.rbox((0, 0, 0), (w, d, dv.length), mat, colr, r=r, segs=segs)


def loft(kb, secs, mat, colr, n=16, p=4.0, caps=True):
    """Rounded-rectangle sections stacked along z: secs = [(cx, cy, z, hx, hy), ...] bottom to top (legs, posts)."""
    bm = bmesh.new()
    rings = []
    for cx, cy, z, hx, hy in secs:
        ring_ = []
        for k in range(n):
            a = 2 * math.pi * (k + 0.5) / n
            c, s = math.cos(a), math.sin(a)
            x = hx * math.copysign(abs(c) ** (2 / p), c)
            y = hy * math.copysign(abs(s) ** (2 / p), s)
            ring_.append(bm.verts.new((cx + x, cy + y, z)))
        rings.append(ring_)
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for k in range(n):
            k2 = (k + 1) % n
            bm.faces.new([r0[k], r0[k2], r1[k2], r1[k]])
    if caps:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, True)


def stadium(c, d, e, hl, hw, n=3):
    """Closed outline of a chain link: centre c, long axis d, short axis e (unit vectors)."""
    out = []
    for k in range(n + 1):
        a = math.pi * k / n
        out.append(c + d * (hl - hw) + e * (hw * math.cos(a)) + d * (hw * math.sin(a)))
    for k in range(n + 1):
        a = math.pi + math.pi * k / n
        out.append(c - d * (hl - hw) + e * (hw * math.cos(a)) + d * (hw * math.sin(a)))
    out.append(out[0])
    return out


def chain(kb, a, b, pitch, hw, wire, mat, colr):
    """A chain of alternating links from a to b."""
    a, b = Vector(a), Vector(b)
    d = (b - a); L = d.length; d.normalize()
    u = d.cross(Vector((0, 0, 1)))
    if u.length < 1e-3:
        u = Vector((1, 0, 0))
    u.normalize(); v = d.cross(u).normalized()
    cnt = max(1, int(round(L / pitch)))
    step = L / cnt
    for k in range(cnt):
        c = a + d * (step * (k + 0.5))
        e = u if k % 2 else v
        pts = stadium(c, d, e, step * 0.5 + hw * 0.55, hw)
        tube(kb, [tuple(p) for p in pts], wire, mat, colr, sides=4, caps=False)


def soft_tex(kb, c, w, h, d, tex, tilt=0.0, rotz=0.0, puff=0.6, u_rep=1.0):
    """A plump cushion like common.cushion() but wearing a texture (stripes) mapped across its front."""
    def deform(p):
        x, y, z = p
        ex, ez = abs(x) / (w / 2), abs(z) / (h / 2)
        k = 1 - puff * 0.55 * (1 - (1 - ex) * (1 - ez)) ** 1.5
        return (x * (1 - 0.08 * ez * ez), y * max(0.25, k), z * (1 - 0.08 * ex * ex))
    bm, _ = toylib.rbox((w / 2, d / 2, h / 2), n1=2.6, n2=2.6, deform=deform)
    for f in bm.faces:
        f.smooth = True
    m = T(c) @ Rz(rotz) @ Rx(-tilt)
    inv = (kb.M @ m).inverted()
    def uvf(co):
        q = inv @ co
        return ((q.x / w + 0.5) * u_rep, q.z / h + 0.5)
    kb.merge(bm, tex_mat(tex), (1, 1, 1, 1), m, smooth=True, uvfn=uvf)


def throw(kb, path, across, width, thick, colr, ribs=8, fringe=True, mat='M_Upholstery'):
    """Chunky knit throw: rib tubes along path (offset along `across`), tassels at the end."""
    pts = [Vector(p) for p in path]
    ac = Vector(across).normalized()
    for i in range(ribs):
        off = ac * ((i - (ribs - 1) / 2) * width / ribs)
        tube(kb, [tuple(p + off) for p in pts], thick * 0.62, mat, shade(colr, (-0.05 if i % 2 else 0.03)), sides=6)
    if fringe:
        end = pts[-1]; dd = (pts[-1] - pts[-2]).normalized()
        for i in range(ribs):
            off = ac * ((i - (ribs - 1) / 2) * width / ribs)
            p = end + off + dd * thick * 1.6
            kb.sphere(tuple(p), thick * 0.55, mat, shade(colr, -0.02), subdiv=1, scale=(1, 1, 1.7))


def seg_tube(kb, pts, r, mat, colr, seg=0.07, sides=8, tone=0.04):
    """A thick cane tube made of short capped pieces (the bound / segmented rattan rim look)."""
    P = [Vector(p) for p in pts]
    # resample by arc length
    L = [0.0]
    for a, b in zip(P[:-1], P[1:]):
        L.append(L[-1] + (b - a).length)
    tot = L[-1]
    def at(s):
        for i in range(len(P) - 1):
            if L[i + 1] >= s:
                t = (s - L[i]) / max(1e-6, L[i + 1] - L[i])
                return P[i].lerp(P[i + 1], t)
        return P[-1]
    cnt = max(1, int(round(tot / seg)))
    for k in range(cnt):
        s0, s1 = tot * k / cnt, tot * (k + 1) / cnt
        q = [at(s0 + (s1 - s0) * t) for t in (0.0, 0.5, 1.0)]
        tube(kb, [tuple(p) for p in q], r, mat, shade(colr, tone if k % 2 else 0.0), sides=sides, caps=True)


def wrap(kb, p, d, r, h, mat, colr, n=10):
    """A cane binding: a short fat cylinder round a tube at p along direction d."""
    d = Vector(d).normalized()
    rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    kb.rcyl(tuple(Vector(p) - d * h / 2), r, h, mat, colr, n=n, axis=rot)


def scroll(c, r0, r1, turns, a0=0.0, n=14, plane='yz', sgn=1):
    """A flat spiral (cast-iron scroll / curl)."""
    out = []
    for k in range(n + 1):
        t = k / n
        a = a0 + sgn * 2 * math.pi * turns * t
        r = r0 + (r1 - r0) * t
        u, v = math.cos(a) * r, math.sin(a) * r
        if plane == 'yz':
            out.append((c[0], c[1] + u, c[2] + v))
        else:
            out.append((c[0] + u, c[1], c[2] + v))
    return out


def lace_disc(kb, c, R, z, tex='T_DeptItem_gar_b_lace', n=28):
    """A flat round lace panel facing up (picture_top, but round)."""
    pts, uvs = [], []
    for k in range(n):
        a = 2 * math.pi * k / n
        x, y = math.cos(a), math.sin(a)
        pts.append((c[0] + x * R, c[1] + y * R, z))
        uvs.append((0.5 - x * 0.5, 0.5 - y * 0.5))
    kb.face(pts, tex_mat(tex), (1, 1, 1, 1), uvs=uvs, out=(0, 0, 1))


# ================================================================== porch swing
@item('dept_gar_porch_swing')
def porch_swing(kb):
    """Columpio de madera con cojines y manta.png: a honey-wood slatted swing seat on four chunky chains, two blue
    striped pillows and a cream one, a cream knit throw over the right arm - hung from a matching wooden A-frame stand
    so it stands on its own."""
    W = wood('#D68A45'); Wd = wood('#BE7536'); Wl = wood('#E09A55')
    bolt = hexc('#B8873A')
    sz = 0.34                                   # bottom of the swing seat frame
    # ---- seat
    kb.rbox((0, 0.25, sz + 0.09), (1.30, 0.085, 0.10), 'M_Wood', W, r=0.035, segs=2)          # front rail (rounded)
    kb.rbox((0, 0.26, sz + 0.0), (1.26, 0.06, 0.07), 'M_Wood', Wd, r=0.025, segs=2)           # lower apron
    for i in range(4):
        y = 0.16 - i * 0.105
        kb.rbox((0, y, sz + 0.12), (1.24, 0.09, 0.035), 'M_Wood', W if i % 2 == 0 else Wl, r=0.012, segs=2)
    for sx in (-1, 1):
        kb.rbox((sx * 0.655, -0.02, sz + 0.07), (0.08, 0.58, 0.11), 'M_Wood', Wd, r=0.03, segs=2)  # side rails
    kb.rbox((0, -0.29, sz + 0.07), (1.26, 0.06, 0.08), 'M_Wood', Wd, r=0.025, segs=2)         # back rail
    # ---- back (reclined)
    with kb.at(T((0, -0.29, sz + 0.10)) @ Rx(0.2)):
        for sx in (-1, 1):
            kb.rbox((sx * 0.625, 0, 0.30), (0.075, 0.07, 0.62), 'M_Wood', Wd, r=0.03, segs=2)
        for i in range(5):
            z = 0.17 + i * 0.085
            kb.rbox((0, 0.0, z), (1.20, 0.035, 0.06), 'M_Wood', W if i % 2 else Wl, r=0.014, segs=2)
        kb.rbox((0, 0.005, 0.63), (1.40, 0.08, 0.10), 'M_Wood', W, r=0.035, segs=2)            # chunky top rail
        for sx in (-1, 1):
            kb.sphere((sx * 0.66, 0.045, 0.63), 0.013, 'M_Metal', bolt, subdiv=1, scale=(1, 0.6, 1))
    # ---- arms
    for sx in (-1, 1):
        x = sx * 0.69
        kb.rbox((x, 0.25, sz + 0.20), (0.09, 0.085, 0.36), 'M_Wood', W, r=0.03, segs=2)          # front post
        kb.rbox((x, -0.01, sz + 0.39), (0.13, 0.64, 0.075), 'M_Wood', Wl, r=0.03, segs=2)         # armrest
        kb.rbox((x, 0.27, sz + 0.39), (0.14, 0.07, 0.09), 'M_Wood', W, r=0.035, segs=2)           # rounded arm end
        for p in ((x + sx * 0.0, 0.31, sz + 0.39), (x, 0.297, sz + 0.27), (x, 0.297, sz + 0.10), (x * 0.955, 0.297, sz + 0.09)):
            kb.sphere(p, 0.013, 'M_Metal', bolt, subdiv=1, scale=(1, 0.6, 1))
        kb.sphere((sx * 0.705, -0.02, sz + 0.07), 0.013, 'M_Metal', bolt, subdiv=1, scale=(0.6, 1, 1))
    kb.sphere((-0.6, 0.297, sz + 0.09), 0.013, 'M_Metal', bolt, subdiv=1, scale=(1, 0.6, 1))
    kb.sphere((0.6, 0.297, sz + 0.09), 0.013, 'M_Metal', bolt, subdiv=1, scale=(1, 0.6, 1))
    # ---- pillows and throw
    st = 'T_DeptItem_gar_b_stripe_blue'
    soft_tex(kb, (0.40, -0.15, sz + 0.37), 0.42, 0.40, 0.16, st, tilt=0.26, rotz=-0.08)
    cushion(kb, (0.03, -0.10, sz + 0.35), 0.38, 0.37, 0.16, 'M_Upholstery', col('#F1D9B0'), tilt=0.18)
    soft_tex(kb, (-0.36, -0.16, sz + 0.37), 0.42, 0.40, 0.16, st, tilt=0.28, rotz=0.12)
    knit = col('#EFD6A6')
    sw = sz + 0.155
    throw(kb, [(-0.36, -0.02, sw + 0.03), (-0.33, 0.10, sw + 0.04), (-0.33, 0.24, sw + 0.035), (-0.34, 0.31, sw - 0.02),
               (-0.35, 0.335, sw - 0.12), (-0.36, 0.335, sw - 0.26)], (1, 0, 0), 0.44, 0.034, knit, ribs=9)
    throw(kb, [(-0.52, -0.10, sw + 0.06), (-0.60, -0.04, sz + 0.44), (-0.70, -0.03, sz + 0.462), (-0.77, -0.03, sz + 0.44),
               (-0.79, -0.03, sz + 0.30), (-0.79, -0.03, sz + 0.15)], (0, 1, 0), 0.36, 0.034, knit, ribs=7)
    # ---- the A-frame stand
    top = 2.17
    for sx in (-1, 1):
        x = sx * 0.93
        for sy in (-1, 1):
            beam(kb, (x, sy * 0.80, 0.0), (x, sy * 0.05, top - 0.02), 0.09, 0.10, 'M_Wood', W, r=0.03)
        kb.rbox((x, 0, 0.045), (0.10, 1.72, 0.09), 'M_Wood', Wd, r=0.03, segs=2)                # floor skid
        kb.rbox((x, 0, 0.95), (0.08, 0.95, 0.08), 'M_Wood', Wd, r=0.025, segs=2)                # cross tie
        kb.rbox((x, 0, top - 0.05), (0.10, 0.30, 0.16), 'M_Wood', W, r=0.03, segs=2)            # apex block
        for p in ((x + sx * 0.055, 0, top - 0.05), (x + sx * 0.045, 0, 0.95)):
            kb.sphere(p, 0.016, 'M_Metal', bolt, subdiv=1, scale=(0.6, 1, 1))
        for sy in (-1, 1):                                                                          # knee braces
            beam(kb, (x - sx * 0.02, sy * 0.30, top - 0.38), (x - sx * 0.30, 0, top - 0.02), 0.06, 0.06, 'M_Wood', Wd, r=0.02)
    kb.rbox((0, 0, top + 0.02), (2.04, 0.13, 0.13), 'M_Wood', Wl, r=0.04, segs=2)                  # top beam
    # ---- chains (two per side, meeting at an eye under the beam)
    chc = hexc('#D49A4A')
    back_top_y = -0.29 - math.sin(0.2) * 0.63
    back_top_z = sz + 0.10 + math.cos(0.2) * 0.63 + 0.05
    for sx in (-1, 1):
        x = sx * 0.69
        eye = (x, -0.03, top - 0.09)
        ring(kb, (x, -0.03, top - 0.06), 0.03, 0.009, 'M_Metal', STEEL_D, n=10, plane='yz', sides=5)
        chain(kb, (x, 0.27, sz + 0.44), eye, 0.085, 0.022, 0.0075, 'M_Metal', chc)
        chain(kb, (x, back_top_y + 0.02, back_top_z), eye, 0.085, 0.022, 0.0075, 'M_Metal', chc)
    return dict(use='seat', seats=[[-0.30, 0.02, sz + 0.155], [0.30, 0.02, sz + 0.155]])


# ================================================================== cast-iron patio table
@item('dept_gar_black_patio_table')
def black_patio_table(kb):
    """Mesa de patio negra.png: a round cast-iron bistro side table - lace top in a rolled rim, a lattice apron,
    three scrolled cabriole legs on ball feet and a small round lace shelf."""
    H, R = 0.70, 0.30
    # top
    kb.rcyl((0, 0, H - 0.035), R, 0.02, 'M_PaintedMetal', IRON, n=32)
    lace_disc(kb, (0, 0), R - 0.01, H - 0.012)
    torus(kb, (0, 0, H - 0.012), R, 0.02, 'M_PaintedMetal', IRON_L, nu=36, nv=8)
    kb.rcyl((0, 0, H - 0.05), R - 0.02, 0.02, 'M_PaintedMetal', IRON, n=28)
    # lattice apron
    az0, az1, ar = H - 0.12, H - 0.055, R - 0.035
    ring(kb, (0, 0, az0), ar, 0.011, 'M_PaintedMetal', IRON, n=28, sides=5)
    ring(kb, (0, 0, az1), ar, 0.008, 'M_PaintedMetal', IRON, n=28, sides=5)
    for ph in (0.0, 1.0):
        zz = []
        N = 22
        for k in range(N * 2 + 1):
            a = 2 * math.pi * k / (N * 2)
            z = az0 if (k + ph) % 2 == 0 else az1
            zz.append((math.cos(a) * ar, math.sin(a) * ar, z))
        tube(kb, zz, 0.006, 'M_PaintedMetal', IRON, sides=4, caps=False)
    # legs
    for k in range(3):
        a = math.pi / 2 + 2 * math.pi * k / 3
        c, s = math.cos(a), math.sin(a)
        def P(r, z):
            return (c * r, s * r, z)
        prof = [(0.24, az0 + 0.02), (0.265, H - 0.17), (0.255, H - 0.25), (0.215, 0.36), (0.205, 0.27), (0.225, 0.18),
                (0.27, 0.11), (0.30, 0.08)]
        pts = [P(r, z) for r, z in prof]
        tube(kb, pts, 0.03, 'M_PaintedMetal', IRON, sides=8)
        sc2 = scroll((0, 0, 0), 0.032, 0.008, 1.0, a0=math.pi, n=10, plane='xz')
        with kb.at(T(P(0.30, 0.105)) @ Rz(a - math.pi / 2)):
            tube(kb, [(0, -p[0], p[2]) for p in sc2], 0.012, 'M_PaintedMetal', IRON_L, sides=5)                  # foot curl
        kb.sphere(P(0.235, az0 - 0.03), 0.04, 'M_PaintedMetal', IRON_L, subdiv=2, scale=(1, 1, 1.5))          # acanthus capital
        for j in range(3):
            kb.sphere(P(0.235 + 0.02 * math.cos(j * 2.1), az0 - 0.06 + 0.02 * j), 0.018, 'M_PaintedMetal', IRON, subdiv=1)
        torus(kb, P(0.212, 0.33), 0.03, 0.012, 'M_PaintedMetal', IRON_L, nu=12, nv=6, plane='xy')                # collar knob
        # outer scroll curls
        sc = scroll((0, 0, 0), 0.035, 0.008, 1.1, a0=0.5, n=12, plane='xz')
        with kb.at(T(P(0.245, 0.47)) @ Rz(a - math.pi / 2)):
            tube(kb, [(p[0] * 0 + 0, p[0], p[2]) for p in sc], 0.008, 'M_PaintedMetal', IRON_L, sides=5)
        kb.sphere(P(0.30, 0.07), 0.038, 'M_PaintedMetal', IRON_L, subdiv=2)                                      # ball foot
        kb.sphere(P(0.30, 0.022), 0.027, 'M_PaintedMetal', IRON, subdiv=1, scale=(1, 1, 0.8))
        # shelf strut
        kb.rod(P(0.205, 0.26), P(0.13, 0.26), 0.012, 'M_PaintedMetal', IRON)
    # lower lace shelf
    kb.rcyl((0, 0, 0.245), 0.14, 0.014, 'M_PaintedMetal', IRON, n=24)
    lace_disc(kb, (0, 0), 0.13, 0.262, n=20)
    torus(kb, (0, 0, 0.26), 0.14, 0.013, 'M_PaintedMetal', IRON_L, nu=24, nv=6)
    rt = R - 0.03
    return dict(surfaceTop=H, surfaceRect=[-rt * 0.75, -rt * 0.75, rt * 0.75, rt * 0.75])


# ================================================================== cast-iron patio chair
def sunflower(kb, c, r, colr, petals=13):
    """A cast-iron sunflower lying in the local x/z plane, facing +y."""
    with kb.at(T(c)):
        for k in range(petals):
            a = 2 * math.pi * k / petals
            with kb.at(Ry(-a)):
                kb.sphere((r * 0.66, 0, 0), r * 0.36, 'M_PaintedMetal', colr, subdiv=1, scale=(1, 0.28, 0.42))
        kb.sphere((0, 0.008, 0), r * 0.42, 'M_PaintedMetal', shade(colr, 0.04), subdiv=2, scale=(1, 0.55, 1))
        for k in range(8):
            a = 2 * math.pi * k / 8
            kb.sphere((math.cos(a) * r * 0.24, r * 0.2, math.sin(a) * r * 0.24), r * 0.07, 'M_PaintedMetal', colr, subdiv=0)


def iron_leaf(kb, c, ang, L, w, colr):
    with kb.at(T(c) @ Ry(-ang)):
        kb.sphere((L * 0.5, 0, 0), 1.0, 'M_PaintedMetal', colr, subdiv=2, scale=(L * 0.5, 0.012, w * 0.5))
        kb.rod((0.0, 0.01, 0), (L * 0.9, 0.01, 0), 0.004, 'M_PaintedMetal', shade(colr, 0.06), n=4)


@item('dept_gar_black_patio_chair')
def black_patio_chair(kb):
    """Silla de patio negra.png: a cast-iron armchair - round lace seat, a hoop back filled with three sunflowers and
    leaves, scrolled arms and four legs on ball feet with an X stretcher."""
    sh = 0.45; sr = 0.24; scy = 0.02
    # seat
    lathe(kb, [(sh - 0.075, 0), (sh - 0.075, sr - 0.03), (sh - 0.06, sr - 0.005), (sh - 0.03, sr + 0.005), (sh - 0.01, sr), (sh - 0.01, 0)],
          'M_PaintedMetal', IRON, segs=32, c=(0, scy, 0))
    lace_disc(kb, (0, scy), sr - 0.012, sh - 0.004)
    torus(kb, (0, scy, sh - 0.006), sr, 0.016, 'M_PaintedMetal', IRON_L, nu=36, nv=8)
    # legs
    legs = []
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        c, s = math.cos(a), math.sin(a)
        def P(r, z):
            return (c * r, scy + s * r, z)
        prof = [(0.17, sh - 0.08), (0.18, 0.30), (0.20, 0.18), (0.225, 0.09), (0.24, 0.05)]
        tube(kb, [P(r, z) for r, z in prof], 0.024, 'M_PaintedMetal', IRON, sides=8)
        kb.sphere(P(0.175, sh - 0.13), 0.042, 'M_PaintedMetal', IRON_L, subdiv=2, scale=(1, 1, 1.5))
        torus(kb, P(0.195, 0.22), 0.026, 0.011, 'M_PaintedMetal', IRON_L, nu=12, nv=6)
        kb.sphere(P(0.245, 0.036), 0.036, 'M_PaintedMetal', IRON_L, subdiv=2)
        legs.append(P(0.195, 0.22))
    for i in range(2):
        kb.rod(legs[i], legs[i + 2], 0.010, 'M_PaintedMetal', IRON, n=6)
    kb.sphere((0, scy, 0.22), 0.02, 'M_PaintedMetal', IRON_L, subdiv=1, scale=(1, 1, 0.5))
    # hoop back (tilted back)
    hr = 0.235
    with kb.at(T((0, -0.21, sh + 0.33)) @ Rx(0.14)):
        ring(kb, (0, 0, 0), hr, 0.019, 'M_PaintedMetal', IRON_L, n=40, plane='xz', sides=8)
        # stems, three sunflowers and leaves (as in the picture: two flowers on the viewer's left, one on the right)
        tube(kb, [(0.0, 0, -hr), (0.0, 0, -0.12), (0.02, 0, -0.02), (0.075, 0, 0.08)], 0.009, 'M_PaintedMetal', IRON, sides=5)
        tube(kb, [(0.005, 0, -0.07), (-0.05, 0, 0.0), (-0.095, 0, 0.07)], 0.008, 'M_PaintedMetal', IRON, sides=5)
        tube(kb, [(0.0, 0, -0.13), (0.06, 0, -0.10), (0.10, 0, -0.07)], 0.008, 'M_PaintedMetal', IRON, sides=5)
        tube(kb, [(0.02, 0, -0.02), (0.0, 0, 0.10), (-0.02, 0, 0.17)], 0.006, 'M_PaintedMetal', IRON, sides=5)
        sunflower(kb, (0.075, 0.0, 0.095), 0.088, IRON_L)
        sunflower(kb, (-0.10, 0.0, 0.075), 0.076, IRON_L)
        sunflower(kb, (0.11, 0.0, -0.065), 0.076, IRON_L)
        iron_leaf(kb, (-0.03, 0.0, -0.07), 2.55, 0.20, 0.075, IRON_L)
        iron_leaf(kb, (0.0, 0.0, -0.155), 0.30, 0.19, 0.065, IRON_L)
        iron_leaf(kb, (-0.01, 0.0, -0.15), 2.86, 0.17, 0.06, IRON_L)
        iron_leaf(kb, (-0.015, 0.0, 0.15), 1.95, 0.09, 0.04, IRON_L)
        # little spokes holding the flowers to the hoop
        for a in (0.4, 2.6, 3.6, 5.4):
            kb.rod((math.cos(a) * hr * 0.6, 0, math.sin(a) * hr * 0.6), (math.cos(a) * hr, 0, math.sin(a) * hr), 0.006, 'M_PaintedMetal', IRON)
        # bottom struts down to the seat with little curls
        for sx in (-1, 1):
            tube(kb, [(sx * 0.07, 0, -hr + 0.01), (sx * 0.10, 0.01, -hr - 0.07), (sx * 0.13, 0.02, -hr - 0.12)], 0.013,
                 'M_PaintedMetal', IRON, sides=6)
            sc = scroll((0, 0, 0), 0.03, 0.006, 1.0, a0=math.pi * (0 if sx > 0 else 1), n=10, plane='xz', sgn=sx)
            tube(kb, [(p[0] + sx * 0.12, 0.015, p[2] - hr - 0.08) for p in sc], 0.006, 'M_PaintedMetal', IRON, sides=4)
    # arms
    for sx in (-1, 1):
        x = sx * 0.235
        arm = [(sx * 0.20, -0.17, sh + 0.26), (sx * 0.25, -0.08, sh + 0.25), (sx * 0.265, 0.06, sh + 0.24),
               (sx * 0.265, 0.14, sh + 0.24)]
        for k in range(1, 12):                                  # the rolled scroll at the front of the arm
            th = math.radians(k * 27)
            rr = 0.052 * (1 - 0.055 * k)
            arm.append((sx * 0.262, 0.14 + rr * math.sin(th), sh + 0.188 + rr * math.cos(th)))
        tube(kb, arm, 0.024, 'M_PaintedMetal', IRON_L, sides=8)
        kb.rod((sx * 0.252, 0.165, sh + 0.14), (sx * 0.24, 0.17, sh - 0.01), 0.014, 'M_PaintedMetal', IRON)
        kb.rod((sx * 0.20, -0.17, sh + 0.25), (sx * 0.19, -0.13, sh - 0.01), 0.014, 'M_PaintedMetal', IRON)
        # C / S scrolls filling the space under the arm, touching the arm and the seat rim
        for cy, cz, r0, sg, a0 in ((0.07, sh + 0.115, 0.07, 1, math.pi * 0.5), (-0.07, sh + 0.12, 0.065, -1, math.pi * 0.5),
                                    (0.0, sh + 0.05, 0.045, 1, -math.pi * 0.5)):
            sc = scroll((x + sx * 0.01, cy, cz), r0, 0.01, 1.2, a0=a0, n=16, plane='yz', sgn=sg)
            tube(kb, sc, 0.009, 'M_PaintedMetal', IRON, sides=5)
            kb.sphere(sc[-1], 0.014, 'M_PaintedMetal', IRON_L, subdiv=1)
    return dict(use='seat', seats=[[0, scy, sh]])


# ================================================================== rattan nest chair
@item('dept_gar_rattan_nest_chair')
def rattan_nest_chair(kb):
    """Sillon nido de ratan acogedor.png: a round rattan 'nest' - a barrel of cane hoops with bound cross ribs on a
    splayed four-leg base, cream seat, back and side cushions, a navy striped pillow and a mustard lumbar pillow."""
    cane = wood('#DDA35E'); cane_d = wood('#C98D4A'); bind = wood('#BF8344')
    zc, R0, ylim = 0.94, 0.58, 0.80
    ys = [0.30, 0.215, 0.13, 0.045, -0.04, -0.125, -0.21, -0.29]
    def rad(y):
        return R0 * math.sqrt(max(0.05, 1 - (y / ylim) ** 2))
    for j, y in enumerate(ys):
        r = rad(y)
        ring(kb, (0, y, zc), r, 0.030 if j == 0 else (0.022 if j == len(ys) - 1 else 0.015), 'M_Wood',
             cane if j == 0 else (cane_d if j % 2 else cane), n=40 if j == 0 else 32, plane='xz', sides=8 if j == 0 else 6)
    # cross binders (rows of bound ribs running front to back)
    for deg in (0, 22, 45, 68, 90, 112, 135, 158, 180, 200, 340):
        a = math.radians(deg)
        pts = [(math.cos(a) * rad(y), y, zc + math.sin(a) * rad(y)) for y in [ys[0] - 0.02] + ys[1:] + [ys[-1] - 0.02]]
        tube(kb, pts, 0.013, 'M_Wood', cane_d, sides=5)
        for y in ys[::2]:
            p = (math.cos(a) * rad(y), y, zc + math.sin(a) * rad(y))
            t = (-math.sin(a), 0, math.cos(a))
            wrap(kb, p, t, 0.036 if y == ys[0] else 0.019, 0.04, 'M_Wood', bind, n=10)
    # base: four splayed legs, stretcher loop, arched rails under the hoop
    hb = zc - rad(0.0)
    feet = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            top = (sx * 0.24, sy * 0.17, hb + 0.04)
            ft = (sx * 0.36, sy * 0.28, 0.0)
            kb.rod(ft, top, 0.026, 'M_Wood', cane, n=10)
            wrap(kb, Vector(ft).lerp(Vector(top), 0.05), Vector(top) - Vector(ft), 0.03, 0.04, 'M_Wood', bind)
            feet.append(Vector(ft))
    t = 0.32
    sk = [Vector(f).lerp(Vector((f.x * 0.67, f.y * 0.61, hb + 0.04)), t) for f in feet]
    loop = [sk[0], sk[1], sk[3], sk[2], sk[0]]
    tube(kb, [tuple(p) for p in loop], 0.018, 'M_Wood', cane, sides=6, caps=False)
    for p in sk:
        wrap(kb, p, (0, 0, 1), 0.03, 0.035, 'M_Wood', bind)
    for sy in (-1, 1):
        y = sy * 0.17
        tube(kb, [(-0.25, y, hb + 0.03), (-0.12, y, hb - 0.03), (0.12, y, hb - 0.03), (0.25, y, hb + 0.03)], 0.018, 'M_Wood', cane, sides=6)
    # seat deck and cushions
    cr = col('#F2E3C6'); cr_d = col('#EAD7B4')
    soft(kb, (0, 0.03, hb + 0.14), (0.42, 0.29, 0.085), 'M_Upholstery', cr, n1=2.6, n2=3.2)
    with kb.at(T((0, -0.21, hb + 0.47)) @ Rx(0.10)):
        soft(kb, (0, 0, 0), (0.30, 0.09, 0.25), 'M_Upholstery', cr_d, n1=3.4, n2=3.4)
    for sx in (-1, 1):
        with kb.at(T((sx * 0.40, 0.02, hb + 0.34)) @ Rz(sx * 0.2)):
            soft(kb, (0, 0, 0), (0.07, 0.20, 0.13), 'M_Upholstery', cr, n1=3.0, n2=3.0)
    soft_tex(kb, (0.08, -0.08, hb + 0.42), 0.34, 0.28, 0.12, 'T_DeptItem_gar_b_stripe_navy', tilt=0.22, rotz=-0.05)
    with kb.at(T((-0.05, 0.03, hb + 0.33)) @ Rx(-0.18)):
        soft(kb, (0, 0, 0), (0.16, 0.04, 0.095), 'M_Upholstery', col('#DDAA45'), n1=3.6, n2=3.0)
        ring(kb, (0, 0, 0), (0.158, 0.093), 0.008, 'M_Upholstery', col('#EBC877'), n=28, plane='xz', sides=5)
    return dict(use='seat', seats=[[0, 0.03, hb + 0.20]])


# ================================================================== picnic bench / trestle tables
def plank_top(kb, L, D, H, t, n, W, Wl, r=0.03):
    """A thick slab top with a rounded outer edge, read as n planks: subtly alternating plank tones on top and thin
    dark joints between them."""
    kb.rbox((0, 0, H - t / 2 - 0.003), (L, D, t - 0.006), 'M_Wood', W, r=r, segs=3)
    pw = D / n
    for i in range(n):
        y = -D / 2 + pw * (i + 0.5)
        kb.rbox((0, y, H - 0.006), (L - 2 * r * 0.8, pw - 0.012, 0.012), 'M_Wood', Wl if i % 2 else W, r=0.004, segs=1)
    for i in range(1, n):
        y = -D / 2 + pw * i
        kb.rbox((0, y, H - 0.008), (L - 0.02, 0.008, 0.012), 'M_Wood', shade(W, -0.35), r=0.002, segs=1)

def trestle_leg(kb, x, z0, z1, hy, W, wtop=0.10, wmid=0.055, wbot=0.08, lean=0.0):
    """A waisted trestle leg (rounded-rect sections) from z0 to z1 at x."""
    secs = []
    N = 9
    for k in range(N + 1):
        t = k / N
        z = z0 + (z1 - z0) * t
        w = wbot + (wmid - wbot) * (1 - (1 - min(1, t / 0.5)) ** 2) if t < 0.5 else wmid + (wtop - wmid) * ((t - 0.5) / 0.5) ** 2
        secs.append((x + lean * (t - 0.5), 0, z, w, hy))
    loft(kb, secs, 'M_Wood', W, n=16, p=5.0)


@item('dept_gar_picnic_bench')
def picnic_bench(kb):
    """Banco de Madera del Picnic Set.png: a chunky two-plank honey-wood bench, brass rivets along the front edge,
    waisted trestle legs on stepped feet and a long stretcher."""
    W = wood('#DA8C46'); Wl = wood('#E39A55'); Wd = wood('#C47A3A')
    L, D, H = 1.50, 0.40, 0.45
    t = 0.075
    plank_top(kb, L, D, H, t, 2, W, Wl, r=0.03)
    for k in range(5):
        x = -0.62 + k * 0.31
        kb.sphere((x, D / 2 + 0.002, H - t / 2), 0.016, 'M_Metal', BRASS, subdiv=2, scale=(1, 0.5, 1))
    for sx in (-1, 1):
        x = sx * 0.58
        kb.rbox((x, 0, H - t - 0.02), (0.20, D - 0.08, 0.04), 'M_Wood', Wd, r=0.012, segs=2)   # cleat
        trestle_leg(kb, x, 0.075, H - t - 0.03, 0.11, W, wtop=0.12, wmid=0.045, wbot=0.09)
        kb.rbox((x, 0, 0.022), (0.27, D - 0.02, 0.044), 'M_Wood', Wd, r=0.015, segs=2)
        kb.rbox((x, 0, 0.06), (0.22, D - 0.07, 0.04), 'M_Wood', W, r=0.014, segs=2)
        for sy in (-1, 1):
            kb.rbox((x + sx * 0.0, sy * 0.122, 0.25), (0.05, 0.006, 0.20), 'M_Wood', Wd, r=0.002, segs=1)  # groove
    kb.rbox((0, 0, 0.22), (1.10, 0.075, 0.095), 'M_Wood', W, r=0.02, segs=2)
    return dict(use='seat', seats=[[-0.45, 0, H], [0, 0, H], [0.45, 0, H]],
                surfaceTop=H, surfaceRect=[-0.7, -0.17, 0.7, 0.17])


@item('dept_gar_riveted_wood_table')
def riveted_wood_table(kb):
    """Mesa de Madera con Remaches Dorados.png: a four-plank honey-wood trestle table with a row of brass rivets on the
    front edge, waisted legs, stepped feet and a stretcher with through-tenons.  Built at dining height (0.74 m), so
    its legs are a little taller than the squat reference proportions."""
    W = wood('#D8873F'); Wl = wood('#E29750'); Wd = wood('#C27536')
    L, D, H, t = 1.50, 0.78, 0.74, 0.08
    plank_top(kb, L, D, H, t, 4, W, Wl, r=0.03)
    for k in range(6):
        x = -0.68 + k * 0.272
        kb.sphere((x, D / 2 + 0.002, H - t / 2), 0.019, 'M_Metal', BRASS, subdiv=2, scale=(1, 0.5, 1))
    for sx in (-1, 1):
        x = sx * 0.56
        kb.rbox((x, 0, H - t - 0.03), (0.16, D - 0.10, 0.06), 'M_Wood', Wd, r=0.015, segs=2)
        trestle_leg(kb, x, 0.09, H - t - 0.05, 0.14, W, wtop=0.13, wmid=0.06, wbot=0.10)
        kb.rbox((x, 0, 0.025), (0.30, 0.56, 0.05), 'M_Wood', Wd, r=0.016, segs=2)
        kb.rbox((x, 0, 0.07), (0.25, 0.48, 0.045), 'M_Wood', W, r=0.015, segs=2)
        kb.rbox((x + sx * 0.10, 0, 0.36), (0.06, 0.11, 0.15), 'M_Wood', Wd, r=0.015, segs=2)    # through-tenon block
        for sy in (-1, 1):
            kb.rbox((x, sy * 0.152, 0.38), (0.05, 0.006, 0.36), 'M_Wood', Wd, r=0.002, segs=1)
    kb.rbox((0, 0, 0.36), (1.12, 0.085, 0.12), 'M_Wood', W, r=0.022, segs=2)
    return dict(surfaceTop=H, surfaceRect=[-0.72, -0.37, 0.72, 0.37])


@item('dept_gar_wood_dining_table')
def wood_dining_table(kb):
    """Mesa de comedor de madera estilizada.png: a five-plank warm honey trestle dining table - a thick rounded top,
    curved legs with diagonal braces forming an X at each end, a long stretcher and rounded feet."""
    W = wood('#E2A262'); Wl = wood('#E9AE70'); Wd = wood('#CF8F50')
    L, D, H, t = 1.60, 0.86, 0.75, 0.085
    plank_top(kb, L, D, H, t, 5, W, Wl, r=0.035)
    for sx in (-1, 1):
        x = sx * 0.60
        kb.rbox((x, 0, H - t - 0.03), (0.15, D - 0.12, 0.06), 'M_Wood', Wd, r=0.015, segs=2)
        secs = []
        for k in range(10):
            tt = k / 9
            z = 0.08 + (H - t - 0.06 - 0.08) * tt
            w = 0.065 + 0.045 * ((2 * tt - 1) ** 2)
            cx = x + sx * (0.03 * (tt ** 1.6) - 0.01)
            secs.append((cx, 0, z, w, 0.10))
        loft(kb, secs, 'M_Wood', W, n=16, p=5.0)
        # diagonal brace from under the top (inner) down to the foot
        beam(kb, (x - sx * 0.30, 0, H - t - 0.04), (x - sx * 0.01, 0, 0.11), 0.16, 0.10, 'M_Wood', Wl, r=0.03)
        kb.rbox((x, 0, 0.045), (0.24, 0.66, 0.09), 'M_Wood', Wd, r=0.04, segs=3)
    kb.rbox((0, 0, 0.37), (1.10, 0.08, 0.10), 'M_Wood', W, r=0.022, segs=2)
    return dict(surfaceTop=H, surfaceRect=[-0.76, -0.41, 0.76, 0.41])


# ================================================================== rattan side table
@item('dept_gar_rattan_side_table')
def rattan_side_table(kb):
    """Mesa auxiliar de ratan con vidrio.png: a bulging rattan drum of interlocking oval loops held by hoops and cane
    bindings, with a round glass top in a rolled rim."""
    cane = wood('#EDB66E'); cane_d = wood('#DCA25C'); bind = wood('#C98E4C')
    H, Rb = 0.48, 0.265
    def R(z):
        return Rb + 0.03 * math.sin(math.pi * min(1, max(0, z / H)))
    zt = H - 0.025
    # hoops
    torus(kb, (0, 0, zt), R(zt) - 0.005, 0.024, 'M_Wood', cane, nu=36, nv=8)
    torus(kb, (0, 0, 0.022), R(0.022), 0.022, 'M_Wood', cane, nu=36, nv=8)
    for z in (0.20, 0.30):
        ring(kb, (0, 0, z), R(z) + 0.012, 0.014, 'M_Wood', cane_d, n=32, sides=6)
    # loops
    N = 9
    hw = math.pi / N * 0.98
    for row, (z0, z1, ph, off) in enumerate(((0.10, zt - 0.005, 0.0, 0.0), (0.022, 0.37, 0.5, 0.006))):
        zc, hh = (z0 + z1) / 2, (z1 - z0) / 2
        for k in range(N):
            ac = 2 * math.pi * (k + ph) / N
            pts = []
            M = 16
            for i in range(M + 1):
                tt = 2 * math.pi * i / M
                a = ac + hw * math.cos(tt)
                z = zc + hh * math.sin(tt)
                r = R(z) + off
                pts.append((math.cos(a) * r, math.sin(a) * r, z))
            tube(kb, pts, 0.0125, 'M_Wood', cane if row == 0 else cane_d, sides=5, caps=False)
            # bindings where neighbouring loops touch, and on the hoops
            if row == 0:
                ab = ac + math.pi / N
                for z in (0.25,):
                    p = (math.cos(ab) * (R(z) + 0.01), math.sin(ab) * (R(z) + 0.01), z)
                    wrap(kb, p, (0, 0, 1), 0.02, 0.032, 'M_Wood', bind, n=10)
                p = (math.cos(ac) * (R(0.03) + 0.01), math.sin(ac) * (R(0.03) + 0.01), 0.04)
                wrap(kb, p, (-math.sin(ac), math.cos(ac), 0), 0.028, 0.032, 'M_Wood', bind, n=10)
            else:
                p = (math.cos(ac) * (R(zt) + 0.008), math.sin(ac) * (R(zt) + 0.008), zt - 0.03)
                wrap(kb, p, (-math.sin(ac), math.cos(ac), 0), 0.028, 0.032, 'M_Wood', bind, n=10)
    # glass top
    kb.rcyl((0, 0, zt - 0.002), R(zt) - 0.02, 0.012, 'M_GlassClear', (0.78, 0.88, 0.84, 1), n=32)
    return dict(surfaceTop=zt + 0.012, surfaceRect=[-0.17, -0.17, 0.17, 0.17])


# ================================================================== wicker armchair
def weave_wall(kb, path, h_of, zb, thick, flare, colA, colB, rows=18, cell=0.06, inner=True):
    """A basket-woven wall along a plan path [(x, y), ...] from zb up to h_of(i): outer face built from little woven
    cells (alternating raised horizontal / flat vertical tones), a plain inner face and a top."""
    P0 = [Vector((p[0], p[1], 0)) for p in path]
    L0 = [0.0]
    for a, b in zip(P0[:-1], P0[1:]):
        L0.append(L0[-1] + (b - a).length)
    cnt = max(2, int(round(L0[-1] / (cell * 0.5))))
    P = []
    for k in range(cnt + 1):
        sl = L0[-1] * k / cnt
        for i in range(len(P0) - 1):
            if L0[i + 1] >= sl - 1e-9:
                t = (sl - L0[i]) / max(1e-9, L0[i + 1] - L0[i])
                P.append(P0[i].lerp(P0[i + 1], t)); break
    n = len(P)
    HV = [h_of(p.x, p.y) for p in P]
    N = []
    for i in range(n):
        t = (P[min(n - 1, i + 1)] - P[max(0, i - 1)]).normalized()
        N.append(Vector((t.y, -t.x, 0)))
    # arc-length columns
    S = [0.0]
    for a, b in zip(P[:-1], P[1:]):
        S.append(S[-1] + (b - a).length)
    def outer(i, v):
        z = zb + (HV[i] - zb) * v
        return P[i] + N[i] * (thick / 2 + flare * (1 - v) ** 2) + Vector((0, 0, z))
    def inn(i, v):
        z = zb + (HV[i] - zb) * v
        return P[i] - N[i] * (thick / 2) + Vector((0, 0, z))
    mat = 'M_Wicker'
    for i in range(n - 1):
        col_k = int((S[i] + S[i + 1]) / 2 / cell)
        for j in range(rows):
            v0, v1 = j / rows, (j + 1) / rows
            horiz = (col_k + j // 2) % 2 == 0
            a0, a1 = outer(i, v0), outer(i + 1, v0)
            b0, b1 = outer(i, v1), outer(i + 1, v1)
            if horiz:
                vm = (v0 + v1) / 2
                m0 = outer(i, vm) + N[i] * 0.007; m1 = outer(i + 1, vm) + N[i + 1] * 0.007
                kb.face([tuple(a0), tuple(a1), tuple(m1), tuple(m0)], mat, shade(colA, -0.05), smooth=True, out=tuple(N[i]))
                kb.face([tuple(m0), tuple(m1), tuple(b1), tuple(b0)], mat, colA, smooth=True, out=tuple(N[i]))
            else:
                kb.face([tuple(a0), tuple(a1), tuple(b1), tuple(b0)], mat, colB if i % 2 else shade(colB, -0.07), smooth=False, out=tuple(N[i]))
        if inner:
            for j in range(rows):
                v0, v1 = j / rows, (j + 1) / rows
                horiz = (col_k + j // 2) % 2 == 0
                c = (colA if j % 2 else shade(colA, -0.06)) if horiz else (colB if i % 2 else shade(colB, -0.07))
                kb.face([tuple(inn(i, v0)), tuple(inn(i + 1, v0)), tuple(inn(i + 1, v1)), tuple(inn(i, v1))], mat, c,
                        out=tuple(-N[i]))
        kb.face([tuple(outer(i, 1)), tuple(outer(i + 1, 1)), tuple(inn(i + 1, 1)), tuple(inn(i, 1))], mat, colA, out=(0, 0, 1))


@item('dept_gar_wicker_armchair')
def wicker_armchair(kb):
    """Sillon de mimbre acogedor.png: a honey wicker tub armchair - a tall rounded back sweeping down into the arms,
    chunky basket weave, thick segmented cane rims, a cream seat cushion and four short round legs."""
    wA = tint('M_Wicker', '#E2A55A'); wB = tint('M_Wicker', '#C98B45')
    rim = wood('#E8AE62'); leg = wood('#E3A660')
    zb = 0.12
    # plan path: front-left -> round the back -> front-right
    path = [(-0.31, 0.25), (-0.31, 0.17), (-0.31, 0.09)]
    for k in range(1, 16):
        a = math.pi + math.pi * k / 16
        path.append((0.31 * math.cos(a), 0.05 + 0.31 * math.sin(a)))
    path = path[:2] + [(-0.31, 0.05)] + path[3:] + [(0.31, 0.05), (0.31, 0.17), (0.31, 0.25)]
    def h_xy(x, y):
        b = min(1.0, max(0.0, (0.05 - y) / 0.31))
        h = 0.62 + 0.34 * math.sin(b * math.pi / 2) ** 1.6
        if y > 0.05:
            h -= 0.03 * (y - 0.05) / 0.20
        return h
    def h_of(i):
        return h_xy(*path[i])
    weave_wall(kb, path, h_xy, zb, 0.07, 0.035, wA, wB, rows=16, cell=0.075)
    # front panel under the seat
    fp = [(-0.30, 0.25), (-0.15, 0.255), (0.0, 0.26), (0.15, 0.255), (0.30, 0.25)]
    weave_wall(kb, fp, lambda x, y: 0.37, zb, 0.05, 0.02, wA, wB, rows=6, cell=0.065, inner=False)
    kb.rbox((0, 0.02, 0.36), (0.58, 0.46, 0.04), 'M_Wicker', wB, r=0.01, segs=1)
    # rims: along the top edge and down the front of each arm; round the base; across the seat front
    top = []
    for i, (x, y) in enumerate(path):
        n = Vector((0, 0, 0))
        top.append((x, y, h_of(i) + 0.012))
    left_front = [(path[0][0], path[0][1] + 0.01, zb + 0.02), (path[0][0], path[0][1] + 0.015, h_of(0) - 0.08)]
    right_front = [(path[-1][0], path[-1][1] + 0.015, h_of(len(path) - 1) - 0.08), (path[-1][0], path[-1][1] + 0.01, zb + 0.02)]
    seg_tube(kb, left_front + top + right_front, 0.042, 'M_Wood', rim, seg=0.075, sides=8)
    base = [(x * 1.12, (y - 0.05) * 1.12 + 0.05, zb) for (x, y) in path[2:-2]]
    base = [(-0.345, 0.27, zb), (-0.345, 0.05, zb)] + base + [(0.345, 0.05, zb), (0.345, 0.27, zb), (0.0, 0.29, zb), (-0.345, 0.27, zb)]
    seg_tube(kb, base, 0.034, 'M_Wood', rim, seg=0.08, sides=8)
    seg_tube(kb, [(-0.28, 0.27, 0.385), (0.0, 0.285, 0.385), (0.28, 0.27, 0.385)], 0.03, 'M_Wood', rim, seg=0.08, sides=8)
    # legs
    for sx in (-1, 1):
        for sy, yy in ((1, 0.22), (-1, -0.18)):
            lathe(kb, [(0.0, 0), (0.0, 0.022), (0.012, 0.034), (zb, 0.038)], 'M_Wood', leg, segs=12, c=(sx * 0.27, yy, 0))
    # seat cushion
    soft(kb, (0, 0.03, 0.445), (0.27, 0.25, 0.055), 'M_Upholstery', col('#F0DEC2'), n1=4.0, n2=3.0)
    return dict(use='seat', seats=[[0, 0.03, 0.47]])
