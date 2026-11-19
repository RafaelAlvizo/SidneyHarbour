"""Garden items, part A (design folder furnituredesigns/Garden): decor, plants, trees and fountains.

Organic pieces built from lathes (urns, bowls, pedestals), soft blobs (foliage, blossoms, curls), small leaves and
lofted tubes (trunks, branches, vines)."""
import math, random
from dept_items.common import *


# ------------------------------------------------------------------ local helpers
def stone(h):
    return through('M_Stone', h)


def recenter(kb):
    """Footprint centred on the origin, lowest point on z = 0 (keeps asymmetric organic pieces on the pivot)."""
    vs = kb.bm.verts
    if not len(vs):
        return
    xs = [v.co.x for v in vs]; ys = [v.co.y for v in vs]; zs = [v.co.z for v in vs]
    dx, dy, dz = -(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs)
    for v in vs:
        v.co.x += dx; v.co.y += dy; v.co.z += dz


def loft(kb, pts, radii, mat, colr, sides=8, caps=True, smooth=True):
    """A tube through pts whose radius changes along it (tapered trunks, branches, arms, vines)."""
    P = [Vector(p) for p in pts]
    n = len(P)
    if n < 2:
        return
    if not isinstance(radii, (list, tuple)):
        radii = [radii] * n
    tans = []
    for i in range(n):
        t = (P[min(i + 1, n - 1)] - P[max(i - 1, 0)])
        tans.append(t.normalized() if t.length > 1e-7 else Vector((0, 0, 1)))
    up = Vector((0, 0, 1)) if abs(tans[0].z) < 0.9 else Vector((1, 0, 0))
    nrm = tans[0].cross(up).normalized()
    bm = bmesh.new()
    rings = []
    for i in range(n):
        if i:
            ax = tans[i - 1].cross(tans[i])
            if ax.length > 1e-7:
                nrm = Matrix.Rotation(tans[i - 1].angle(tans[i]), 3, ax.normalized()) @ nrm
        b = tans[i].cross(nrm)
        rings.append([bm.verts.new(P[i] + (nrm * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * radii[i])
                      for k in range(sides)])
    for i in range(n - 1):
        for k in range(sides):
            k2 = (k + 1) % sides
            bm.faces.new([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])
    if caps:
        for ring, tip in ((rings[0], P[0] - tans[0] * radii[0] * 0.6), (rings[-1], P[-1] + tans[-1] * radii[-1] * 0.6)):
            c = bm.verts.new(tip)
            for k in range(sides):
                bm.faces.new([ring[k], ring[(k + 1) % sides], c])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, smooth)


def mlathe(kb, profile, mat, colr, segs=24, c=(0, 0, 0), fn=None, sy=1.0, smooth=True, colfn=None):
    """lathe() whose vertices can be modulated: fn(z, r, a) -> (r, z) (scallops, gadroons, rough stone, hems)."""
    bm, _ = toylib.lathe([(z, r) for z, r in profile], segs=segs, axis='Z')
    for v in bm.verts:
        r = math.hypot(v.co.x, v.co.y)
        a = math.atan2(v.co.y, v.co.x)
        z = v.co.z
        if fn and r > 1e-6:
            r, z = fn(z, r, a)
        v.co.x = r * math.cos(a); v.co.y = r * math.sin(a) * sy; v.co.z = z
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, smooth, colfn, T(c))


def nz(x, y, z, s=0.0):
    """Cheap smooth pseudo-noise in [-1, 1]."""
    return (math.sin(x * 9.1 + s) * math.sin(y * 7.7 + 1.3 * s + 0.4) + math.sin(z * 8.3 + 2.1 * s) * math.sin((x + y) * 5.3 - s)) * 0.5


def sprig(kb, base, direction, length, width, colr, mat='M_LeafBlob', lift=0.25):
    """A cheap single-sided leaf (6 triangles) from base along direction, its face turned up/out."""
    d = Vector(direction).normalized()
    side = d.cross(Vector((0, 0, 1)))
    if side.length < 1e-3:
        side = d.cross(Vector((1, 0, 0)))
    side.normalize()
    up = side.cross(d).normalized()
    if up.z < 0:
        up = -up; side = -side
    b = Vector(base)
    tip = b + d * length
    m1 = b + d * length * 0.38; m2 = b + d * length * 0.75
    ctr = b + d * length * 0.5 + up * width * lift
    pts = [b, m1 + side * width * 0.5, m2 + side * width * 0.38, tip, m2 - side * width * 0.38, m1 - side * width * 0.5]
    for k in range(6):
        p, q = pts[k], pts[(k + 1) % 6]
        f = kb.face([tuple(p), tuple(q), tuple(ctr)], mat, colr, smooth=True)
        if f is not None:
            n = (q - p).cross(ctr - p)
            if n.dot(up) < 0:
                f.normal_flip()


def blossom(kb, c, r, petal_col, centre_col, normal=(0, 0, 1), petals=5):
    """A five-petal blossom (flower() with flatter petals) facing `normal`."""
    flower(kb, c, r, petal_col, centre_col, petals=petals, normal=normal)


def daisy_patch(kb, c, rng, count=3, r=0.03, leaves=6, leaf_len=0.12, spread=0.08, petal='#FBF6EA'):
    """A little clump of leaves with white daisies (bases of statues, bird baths, trees)."""
    for k in range(leaves):
        a = rng.uniform(0, 2 * math.pi)
        d = (math.cos(a), math.sin(a), rng.uniform(0.5, 1.3))
        leaf(kb, (c[0] + math.cos(a) * 0.01, c[1] + math.sin(a) * 0.01, c[2]), d, leaf_len * rng.uniform(0.75, 1.15),
             leaf_len * 0.45, shade(col('#7FBF45'), rng.uniform(-0.08, 0.06)), curl=0.3)
    for k in range(count):
        a = rng.uniform(0, 2 * math.pi); rr = rng.uniform(0, spread)
        p = (c[0] + math.cos(a) * rr, c[1] + math.sin(a) * rr, c[2] + rng.uniform(0.04, 0.09))
        flower(kb, p, r, col(petal), col('#F2C230'), petals=6, normal=(math.cos(a) * 0.4, 0.5 + math.sin(a) * 0.3, 1))


# ------------------------------------------------------------------ 49 statue
@item('dept_gar_flower_statue')
def flower_statue(kb):
    """Estatua de piedra con ramo de flores: a chibi stone girl in a draped gown hugging a stone bouquet, on a plinth."""
    ST = stone('#B2AEA9'); STL = stone('#BAB6B1'); DK = stone('#55514D'); MID = stone('#85817C')
    M = 'M_Stone'
    kb.rbox((0, 0, 0.06), (0.36, 0.30, 0.12), M, shade(ST, -0.04), r=0.018, segs=2)          # plinth
    # gown: a long skirt with soft folds and a rippling hem
    def skirt(z, r, a):
        f = max(0.0, (0.62 - z) / 0.5)
        r = r * (1 + 0.07 * f * math.sin(7 * a + 1.3) + 0.03 * f * math.sin(13 * a))
        if z < 0.15:
            z += 0.012 * math.sin(9 * a)
        return r, z
    mlathe(kb, [(0.12, 0), (0.122, 0.135), (0.135, 0.15), (0.17, 0.142), (0.3, 0.125), (0.45, 0.108),
                (0.58, 0.088), (0.66, 0.078), (0.661, 0)], M, ST, segs=36, sy=0.78, fn=skirt)
    # draped over-tunic with a slanting hem
    def tunic(z, r, a):
        if z < 0.5:
            z += 0.07 * math.sin(a + 0.6) + 0.012 * math.sin(6 * a)
        return r * (1 + 0.05 * math.sin(5 * a)), z
    mlathe(kb, [(0.44, 0.0), (0.44, 0.112), (0.47, 0.118), (0.56, 0.104), (0.64, 0.088), (0.67, 0.08), (0.671, 0)],
           M, shade(ST, 0.02), segs=30, sy=0.8, fn=tunic)
    for sx in (-1, 1):                                                                        # toes under the hem
        kb.sphere((sx * 0.045, 0.105, 0.135), 0.032, M, ST, subdiv=2, scale=(1, 1.3, 0.6))
    # body
    soft(kb, (0, 0, 0.745), (0.084, 0.064, 0.1), M, ST, 2.4, 2.4)
    tube(kb, [(0.085, 0.035, 0.81), (0.04, 0.062, 0.785), (0, 0.068, 0.775), (-0.04, 0.062, 0.785), (-0.085, 0.035, 0.81)],
         0.011, M, shade(ST, 0.03), sides=6)                                                   # neckline drape
    kb.sphere((0, 0.072, 0.778), 0.013, M, STL, subdiv=2)                                      # brooch
    for sx in (-1, 1):
        kb.sphere((sx * 0.095, 0.0, 0.795), 0.042, M, ST, subdiv=2, scale=(1, 0.95, 0.85))     # puffed sleeves
        kb.sphere((sx * 0.1, 0.03, 0.81), 0.011, M, STL, subdiv=1)
    kb.rcyl((0, 0, 0.80), 0.028, 0.08, M, ST, n=10)                                           # neck
    # head (big and round) with a gentle face
    hc = Vector((0, 0.005, 0.965)); hr = 0.112; hs = (1, 0.94, 1.04)
    kb.sphere(tuple(hc), hr, M, ST, subdiv=3, scale=hs)

    def fy(x, z, out=0.0):
        dz = (z - hc.z) / hs[2]
        return hc.y + hs[1] * math.sqrt(max(0, (hr + out) ** 2 - x * x - dz * dz))
    for sx in (-1, 1):
        x = sx * 0.04
        kb.sphere((x, fy(x, 0.958) - 0.006, 0.958), 0.019, M, DK, subdiv=2, scale=(0.85, 0.45, 1.1))     # eyes
        kb.sphere((x - sx * 0.006, fy(x, 0.965) - 0.002, 0.965), 0.0055, M, STL, subdiv=1)              # eye glint
        tube(kb, [(sx * 0.022, fy(sx * 0.022, 0.993, 0.001), 0.993), (sx * 0.04, fy(sx * 0.04, 0.999, 0.001), 0.999),
                  (sx * 0.06, fy(sx * 0.06, 0.993, 0.001), 0.993)], 0.0035, M, MID, sides=4)              # brows
        kb.sphere((sx * 0.062, fy(sx * 0.062, 0.93) - 0.004, 0.93), 0.016, M, shade(ST, 0.03), subdiv=1, scale=(1, 0.4, 0.7))
    kb.sphere((0, fy(0, 0.942), 0.942), 0.009, M, ST, subdiv=1)                                 # nose
    tube(kb, [(x, fy(x, z, 0.0005), z) for x, z in ((-0.018, 0.917), (-0.008, 0.911), (0.0, 0.910), (0.008, 0.911), (0.018, 0.917))],
         0.0032, M, MID, sides=4)                                                                # smile
    # curly hair: a puffy updo of curls, a fringe swoop and a ringlet over her shoulder
    rng = random.Random(49)
    curls = [(0, -0.02, 1.075), (0.058, -0.005, 1.065), (-0.058, -0.005, 1.065), (0.098, -0.02, 1.0), (-0.098, -0.02, 1.0),
             (0.104, -0.035, 0.93), (-0.104, -0.035, 0.93), (0, -0.085, 1.0), (0.055, -0.08, 1.04), (-0.055, -0.08, 1.04),
             (0.07, -0.075, 0.94), (-0.07, -0.075, 0.94), (0, -0.06, 1.1), (0.04, -0.03, 1.115), (-0.04, -0.03, 1.115),
             (0.085, 0.02, 1.04), (-0.085, 0.02, 1.04), (0.0, -0.07, 0.9)]
    for p in curls:
        kb.sphere(p, 0.046 * rng.uniform(0.9, 1.1), M, shade(ST, rng.uniform(-0.04, 0.02)), subdiv=2)
        q = Vector(p) + (Vector(p) - hc).normalized() * 0.04
        ring(kb, tuple(q), 0.016, 0.006, M, shade(ST, -0.05), n=8, plane='xy', sides=4)         # curl swirl
    tube(kb, [(0.08, 0.075, 1.02), (0.03, 0.095, 1.045), (-0.02, 0.098, 1.05), (-0.065, 0.08, 1.035)], 0.022, M, ST, sides=8)
    hel = [(-0.1 - 0.012 * math.cos(t * 1.4), 0.02 + 0.012 * math.sin(t * 1.4), 0.92 - t * 0.016) for t in range(9)]
    tube(kb, hel, 0.013, M, ST, sides=6)
    # arms: her right arm cradles the bouquet, her left arm crosses the waist
    loft(kb, [(0.098, 0.0, 0.80), (0.125, 0.02, 0.73), (0.122, 0.05, 0.665), (0.095, 0.09, 0.68), (0.065, 0.108, 0.71)],
         [0.034, 0.03, 0.028, 0.025, 0.023], M, ST, sides=8)
    kb.sphere((0.055, 0.112, 0.715), 0.03, M, ST, subdiv=2, scale=(1.05, 0.8, 1.1))
    loft(kb, [(-0.098, 0.0, 0.80), (-0.122, 0.03, 0.71), (-0.1, 0.07, 0.64), (-0.05, 0.103, 0.625), (-0.005, 0.112, 0.63)],
         [0.034, 0.03, 0.028, 0.025, 0.023], M, ST, sides=8)
    kb.sphere((0.015, 0.113, 0.635), 0.03, M, ST, subdiv=2, scale=(1.15, 0.8, 0.9))
    # sash sweeping across the hip into a curl
    loft(kb, [(0.07, 0.085, 0.6), (0.0, 0.1, 0.588), (-0.06, 0.098, 0.565), (-0.09, 0.09, 0.52), (-0.094, 0.092, 0.47),
              (-0.085, 0.1, 0.44)], [0.016, 0.02, 0.022, 0.02, 0.017, 0.014], M, shade(ST, 0.02), sides=8)
    ring(kb, (-0.078, 0.108, 0.438), 0.016, 0.008, M, shade(ST, 0.02), n=10, plane='yz', sides=5)
    # bouquet: a stone posy leaning out of her arm
    BQ = STL
    base = Vector((0.06, 0.112, 0.67)); top = Vector((0.15, 0.09, 0.85))
    ax = (top - base).normalized()
    with kb.at(toylib.look_matrix(ax, base)):
        lathe(kb, [(0, 0), (0.0, 0.016), (0.08, 0.022), (0.16, 0.04), (0.161, 0)], M, shade(BQ, -0.04), segs=10)
    fc = top + ax * 0.02
    heads = [(0, 0, 0.03), (0.05, 0.02, 0.0), (-0.045, 0.03, 0.0), (0.02, -0.04, 0.005), (-0.025, -0.035, -0.01),
             (0.045, -0.02, -0.035), (-0.05, 0.0, -0.04), (0.0, 0.05, -0.02)]
    for h in heads:
        p = fc + Vector(h)
        nrm = (Vector(h) + ax * 0.04 + Vector((0, 0.025, 0))).normalized()
        flower(kb, tuple(p), 0.042, BQ, shade(BQ, -0.06), petals=5, normal=tuple(nrm))
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        d = Vector((math.cos(a), math.sin(a) * 0.6 + 0.3, -0.35))
        leaf(kb, tuple(fc + d.normalized() * 0.04 + Vector((0, 0, -0.03))), tuple(d), 0.07, 0.04, shade(BQ, -0.03), mat=M, curl=0.2)
    recenter(kb)


# ------------------------------------------------------------------ 50 candle lantern
@item('dept_gar_candle_lantern')
def candle_lantern(kb):
    """Pareja de faroles ornamentales luminosos (one of the pair): a verdigris hexagonal lantern with gold-rubbed
    edges, arched glass panes, carved bands, leaf finials, a domed strap crown and three glowing candles."""
    G = col('#5E7856'); GD = col('#4A6143'); AU = col('#B99A57'); PM = 'M_PaintedMetal'
    R = 0.17
    hexz = lambda z0, z1, r: lathe(kb, [(z0, 0), (z0, r), (z1, r), (z1, 0)], PM, G, segs=6, smooth=False)
    verts = [(math.cos(math.pi / 3 * k), math.sin(math.pi / 3 * k)) for k in range(6)]
    for vx, vy in verts:                                                                      # ball feet
        kb.sphere((vx * R * 0.8, vy * R * 0.8, 0.02), 0.021, PM, GD, subdiv=2)
    lathe(kb, [(0.035, 0), (0.035, R + 0.012), (0.06, R + 0.012), (0.066, R + 0.004), (0.066, 0)], PM, G, segs=6, smooth=False)
    hexz(0.066, 0.14, R)                                                                      # lower carved band
    lathe(kb, [(0.14, 0), (0.14, R + 0.008), (0.152, R + 0.008), (0.152, 0)], PM, G, segs=6, smooth=False)
    hexz(0.49, 0.575, R)                                                                      # upper carved band
    lathe(kb, [(0.575, 0), (0.575, R + 0.016), (0.6, R + 0.016), (0.61, R + 0.006), (0.61, 0)], PM, G, segs=6, smooth=False)
    for z in (0.066, 0.14, 0.152, 0.49, 0.575, 0.6):                                          # gold-rubbed edges
        ring(kb, (0, 0, z), R + (0.016 if z == 0.6 else 0.009 if z != 0.066 else 0.013), 0.0045, 'M_Metal', AU, n=6, sides=4)
    # glass and the corner posts
    lathe(kb, [(0.152, R - 0.018), (0.49, R - 0.018)], 'M_GlassClear', col('#FBF4E2'), segs=6, smooth=False)
    for vx, vy in verts:
        kb.rod((vx * R, vy * R, 0.15), (vx * R, vy * R, 0.495), 0.012, PM, G, n=6)
    ap = R * math.cos(math.pi / 6)
    for k in range(6):
        th = math.pi / 6 + math.pi / 3 * k                                                    # face normal angle
        with kb.at(Rz(th - math.pi / 2)):
            hw = R / 2 - 0.012
            # arched pane top + side mullions
            tube(kb, arc_pts((0, ap - 0.008, 0.40), (hw, 0.07), 0, math.pi, 10, 'xz'), 0.007, PM, G, sides=5, caps=False)
            for sx in (-1, 1):
                kb.rod((sx * hw, ap - 0.008, 0.16), (sx * hw, ap - 0.008, 0.40), 0.007, PM, G, n=5)
            kb.prism([(-hw, ap - 0.012, 0.47), (hw, ap - 0.012, 0.47), (hw, ap - 0.012, 0.42), (0, ap - 0.012, 0.472)],
                     (0, 0.008, 0), PM, G)
            # carved band ornaments: a rosette between scrolls (top), a leaf fan between scrolls (bottom)
            y = ap + 0.004
            flower(kb, (0, y, 0.532), 0.03, shade(G, 0.06), AU, petals=6, normal=(0, 1, 0))
            for sx in (-1, 1):
                tube(kb, [(sx * (0.025 + 0.025 * (1 - math.cos(t * 0.8))), y, 0.532 + 0.022 * math.sin(t * 0.8) * (1 - t / 9))
                          for t in range(9)], 0.0045, PM, shade(G, 0.08), sides=4)
                kb.sphere((sx * 0.06, y, 0.53), 0.011, PM, shade(G, 0.06), subdiv=1, scale=(1, 0.5, 1))
                tube(kb, [(sx * (0.01 + 0.012 * t), y, 0.09 + 0.03 * math.sin(t * 0.5)) for t in range(6)], 0.005, PM, shade(G, 0.08), sides=4)
            kb.sphere((0, y, 0.11), 0.016, PM, shade(G, 0.08), subdiv=1, scale=(0.6, 0.5, 1.4))
    # crown: leaf finials on the corners, strap arches up to a cap, a hanging ring
    for vx, vy in verts:
        p = (vx * (R + 0.004), vy * (R + 0.004), 0.61)
        lathe(kb, [(0, 0), (0.0, 0.012), (0.02, 0.02), (0.05, 0.016), (0.075, 0.0)], PM, G, segs=6, c=p)
        for s in (-1, 1):
            tvec = Vector((-vy * s, vx * s, 0.9)).normalized()
            kb.sphere((p[0] + tvec.x * 0.02, p[1] + tvec.y * 0.02, 0.645), 0.013, PM, shade(G, 0.04), subdiv=1, scale=(1, 1, 2.0))
        kb.sphere((p[0], p[1], 0.69), 0.006, 'M_Metal', AU, subdiv=1)
    for vx, vy in verts:
        pts = []
        for i in range(9):
            t = i / 8; a = t * math.pi / 2
            rr = (R - 0.01) * math.cos(a) + 0.035 * math.sin(a)
            pts.append((vx * rr, vy * rr, 0.6 + 0.19 * math.sin(a)))
        tube(kb, pts, 0.009, PM, G, sides=5)
    ring(kb, (0, 0, 0.785), 0.04, 0.008, PM, G, n=12, sides=5)
    lathe(kb, [(0.77, 0), (0.77, 0.05), (0.79, 0.048), (0.81, 0.03), (0.835, 0.02), (0.85, 0.016), (0.865, 0.018), (0.88, 0)],
          PM, G, segs=12)
    ring(kb, (0, 0, 0.925), 0.042, 0.007, PM, G, n=16, plane='xz', sides=6)                 # hanging ring
    # three glowing candles
    for (x, y, r, h) in ((0.0, -0.035, 0.05, 0.21), (0.055, 0.04, 0.042, 0.135), (-0.06, 0.045, 0.038, 0.085)):
        kb.rcyl((x, y, 0.152), r, h, 'M_LampGlow', col('#FFF0C4'), n=12)
        kb.rod((x, y, 0.152 + h), (x, y, 0.152 + h + 0.012), 0.002, PM, BLACK, n=4)
        kb.sphere((x, y, 0.152 + h + 0.03), 0.012, 'M_FireGlow', col('#FFC94A'), subdiv=2, scale=(0.8, 0.8, 1.9))
    recenter(kb)


# ------------------------------------------------------------------ 51 hydrangea urn
def hydrangea_head(kb, c, r, petal, rng, count=13, centre=None):
    """A domed hydrangea head of little four-petal florets."""
    kb.sphere(c, r * 0.85, 'M_Paint', shade(petal, -0.1), subdiv=2, scale=(1, 1, 0.8))
    cv = Vector(c)
    golden = math.pi * (3 - math.sqrt(5))
    for k in range(count):
        zz = 1 - (k + 0.5) / count * 1.25
        rr = math.sqrt(max(0, 1 - zz * zz)); a = golden * k
        n = Vector((math.cos(a) * rr, math.sin(a) * rr, zz * 0.85 + 0.1)).normalized()
        flower(kb, tuple(cv + Vector((n.x * r, n.y * r, n.z * r * 0.8))), r * 0.48, shade(petal, rng.uniform(-0.04, 0.04)),
               centre or col('#EBCB66'), petals=4, normal=tuple(n), cup=0.1)


@item('dept_gar_hydrangea_urn')
def hydrangea_urn(kb):
    """Urna barroca con hortensias exuberantes: a cream stone pedestal urn with gadrooned belly, scroll handles and a
    carved front, spilling cream and pink hydrangeas, broad leaves and trailing vines."""
    SC = stone('#CDBFAA'); M = 'M_Stone'
    rng = random.Random(51)

    def urn(z, r, a):
        if 0.29 < z < 0.5:                                              # gadroons on the belly
            w = math.sin(math.pi * (z - 0.29) / 0.21)
            r *= 1 + 0.05 * w * abs(math.cos(6 * a))
        elif 0.08 < z < 0.2:                                            # fluted foot
            r *= 1 - 0.07 * abs(math.sin(8 * a))
        return r, z
    mlathe(kb, [(0, 0), (0, 0.18), (0.045, 0.18), (0.06, 0.168), (0.075, 0.16), (0.085, 0.14), (0.15, 0.1), (0.2, 0.088),
                (0.21, 0.098), (0.225, 0.098), (0.235, 0.082), (0.255, 0.09), (0.27, 0.09), (0.29, 0.1), (0.33, 0.165),
                (0.4, 0.198), (0.47, 0.198), (0.56, 0.176), (0.61, 0.182), (0.64, 0.208), (0.66, 0.226), (0.69, 0.226),
                (0.705, 0.214), (0.705, 0.19), (0.66, 0.185), (0.66, 0)], M, SC, segs=40, fn=urn)
    kb.sphere((0, 0, 0.655), 0.18, 'M_Paint', col('#5A4030'), subdiv=2, scale=(1, 1, 0.12))     # soil
    # carved ornament: scroll handles on the sides and a fleur on front and back
    for side in (0, 1, 2, 3):
        a = side * math.pi / 2
        with kb.at(Rz(a)):
            # local front is +x
            pts = [(0.2 + 0.03 * math.sin(t * 0.55), 0.0, 0.62 - t * 0.03) for t in range(9)]
            if side in (0, 2):
                tube(kb, [(0.205, 0, 0.6), (0.235, 0, 0.58), (0.245, 0, 0.53), (0.22, 0, 0.47), (0.2, 0, 0.44), (0.215, 0, 0.415),
                          (0.232, 0, 0.42)], 0.016, M, shade(SC, 0.03), sides=6)
                kb.sphere((0.232, 0, 0.6), 0.024, M, shade(SC, 0.03), subdiv=1)
                kb.sphere((0.225, 0, 0.42), 0.02, M, shade(SC, 0.03), subdiv=1)
            else:
                for s in (-1, 1):
                    tube(kb, [(0.185 + 0.015 * math.sin(t * 0.4), s * (0.02 + 0.035 * math.sin(t * 0.45)), 0.6 - t * 0.012) for t in range(8)],
                         0.011, M, shade(SC, 0.03), sides=5)
                kb.sphere((0.2, 0, 0.53), 0.028, M, shade(SC, 0.04), subdiv=2, scale=(0.5, 0.8, 1.3))
                for s in (-1, 1):
                    kb.sphere((0.198, s * 0.025, 0.515), 0.02, M, shade(SC, 0.04), subdiv=1, scale=(0.5, 1.1, 0.8))
                kb.sphere((0.21, 0, 0.465), 0.025, M, shade(SC, 0.04), subdiv=1, scale=(0.5, 1.0, 0.9))
    # foliage and blooms
    LG = col('#7FBF45'); LGD = col('#5E9E37')
    for k in range(24):
        a = 2 * math.pi * k / 24 + rng.uniform(-0.1, 0.1)
        d = (math.cos(a), math.sin(a), rng.uniform(0.1, 0.7))
        leaf(kb, (math.cos(a) * 0.1, math.sin(a) * 0.1, 0.68 + 0.04 * (k % 2)), d, rng.uniform(0.15, 0.22), 0.11, shade(LG, rng.uniform(-0.1, 0.05)), curl=0.35)
    for k in range(8):
        a = rng.uniform(0, 2 * math.pi)
        leaf(kb, (math.cos(a) * 0.05, math.sin(a) * 0.05, 0.72), (math.cos(a), math.sin(a), rng.uniform(0.9, 1.6)), 0.17, 0.1,
             shade(LGD, rng.uniform(-0.05, 0.08)), curl=0.3)
    for (x, y, z, r, cc) in ((0.08, -0.03, 0.85, 0.13, '#F4E8C4'), (-0.05, 0.1, 0.78, 0.12, '#F6ECCB'),
                             (-0.18, -0.05, 0.8, 0.09, '#F2A0AE'), (0.22, 0.03, 0.76, 0.085, '#F0A2B0'),
                             (-0.04, -0.16, 0.79, 0.08, '#F2A6B3')):
        kb.rod((x * 0.3, y * 0.3, 0.66), (x, y, z - r * 0.5), 0.008, 'M_LeafBlob', LGD, n=5)
        hydrangea_head(kb, (x, y, z), r, col(cc), rng, count=14 if r > 0.1 else 10, centre=col('#EDD68E') if r > 0.1 else col('#E07F92'))
    # trailing vines over the rim, down both sides
    for (a, drop) in ((0.15, 0.27), (-0.35, 0.2), (math.pi - 0.1, 0.24), (math.pi + 0.4, 0.18), (math.pi / 2 + 0.3, 0.12), (-math.pi / 2 - 0.2, 0.14)):
        ca, sa = math.cos(a), math.sin(a)
        pts = [(ca * 0.2, sa * 0.2, 0.7), (ca * 0.235, sa * 0.235, 0.71)]
        for i in range(1, 7):
            t = i / 6
            pts.append((ca * (0.245 + 0.03 * t) + 0.012 * math.sin(i * 2.1), sa * (0.245 + 0.03 * t), 0.7 - drop * t))
        tube(kb, pts, 0.004, 'M_LeafBlob', LGD, sides=4)
        for i, p in enumerate(pts[1:]):
            for s in (-1, 1):
                d = (-sa * s + ca * 0.6, ca * s + sa * 0.6, -0.4)
                sprig(kb, p, d, 0.04, 0.032, shade(col('#A9D45A'), rng.uniform(-0.08, 0.05)), lift=0.15)
    recenter(kb)


# ------------------------------------------------------------------ 52 round topiary
@item('dept_gar_round_topiary')
def round_topiary(kb):
    """Arbusto ornamental esférico: a clipped boxwood ball of little paired leaves, lime on top, deeper green below,
    a few brown stems at its feet in a tuft of grass."""
    rng = random.Random(52)
    c = Vector((0, 0, 0.47)); R = 0.38
    kb.sphere(tuple(c), R * 0.93, 'M_LeafBlob', col('#3F7A2E'), subdiv=3)
    for k in range(4):                                                              # trunk stems
        a = 2 * math.pi * k / 4 + 0.4
        loft(kb, [(0, 0, 0.0), (math.cos(a) * 0.05, math.sin(a) * 0.05, 0.08), (math.cos(a) * 0.12, math.sin(a) * 0.12, 0.17)],
             [0.022, 0.017, 0.012], 'M_Bark', col('#7A5232'), sides=6)
    def tint(n):
        t = max(0, min(1, 0.5 + 0.45 * n.z + 0.25 * n.x))
        return Vector(col('#3E7F2A')[:3]).lerp(Vector(col('#C4DD3C')[:3]), t ** 1.3)
    golden = math.pi * (3 - math.sqrt(5))
    N = 250
    for k in range(N):
        zz = 1 - 2 * (k + 0.5) / N
        if zz < -0.75:
            continue
        rr = math.sqrt(1 - zz * zz); a = golden * k
        n = Vector((math.cos(a) * rr, math.sin(a) * rr, zz))
        p = c + n * R * 0.93
        cc = tint(n)
        kb.sphere(tuple(p), 0.045, 'M_LeafBlob', (*shade(cc, -0.12)[:3], 1), subdiv=1, scale=(1, 1, 1))
        # a sprig: two leaves splayed in a V out of the surface
        tng = n.cross(Vector((0, 0, 1)))
        if tng.length < 0.1:
            tng = Vector((1, 0, 0))
        tng.normalize()
        up = n.cross(tng)
        tw = rng.uniform(-0.6, 0.6)
        axis = (up * math.cos(tw) + tng * math.sin(tw))
        for s in (-1, 1):
            side = axis.cross(n).normalized() * s
            d = (axis * 0.8 + side * 0.5 + n * 0.35).normalized()
            sprig(kb, tuple(p + n * 0.03), tuple(d), 0.068, 0.046, (*shade(cc, rng.uniform(-0.04, 0.08))[:3], 1), lift=0.2)
    # grass tuft at the feet
    kb.sphere((0, 0, 0.0), 0.27, 'M_LeafBlob', col('#7DB93C'), subdiv=3, scale=(1, 1, 0.05))
    for k in range(26):
        a = 2 * math.pi * k / 26 + rng.uniform(-0.1, 0.1)
        rr = rng.uniform(0.14, 0.26)
        sprig(kb, (math.cos(a) * rr, math.sin(a) * rr, 0.0), (math.cos(a) * 0.5, math.sin(a) * 0.5, 1), rng.uniform(0.05, 0.08), 0.03,
              shade(col('#86C33E'), rng.uniform(-0.08, 0.06)), lift=0.1)
    recenter(kb)


# ------------------------------------------------------------------ 53 dwarf cypress
@item('dept_gar_dwarf_cypress')
def dwarf_cypress(kb):
    """Ciprés enano sobre jardín florido: a slim columnar cypress of feathery green sprays on a patch of soil with
    pebbles, broad leaves and little white flowers."""
    rng = random.Random(53)
    H = 1.75
    def prof(z):
        if z < 0.45:
            return 0.19 + 0.06 * math.sin(z / 0.45 * math.pi / 2)
        return max(0.02, 0.25 * (1 - ((z - 0.45) / (H - 0.45)) ** 1.25))
    lathe(kb, [(0.06, 0)] + [(z, prof(z) * 0.82) for z in [0.08 + 0.12 * i for i in range(14)]] + [(H - 0.04, 0)],
          'M_LeafBlob', col('#2F5E20'), segs=12)
    loft(kb, [(0, 0, 0.0), (0, 0, 0.2)], [0.04, 0.035], 'M_Bark', col('#6E4A2C'), sides=6)
    def tint(z, n):
        t = max(0, min(1, 0.35 + 0.4 * z / H + 0.25 * n.x + 0.1 * n.y))
        return Vector(col('#356B24')[:3]).lerp(Vector(col('#B2D843')[:3]), t)
    golden = math.pi * (3 - math.sqrt(5))
    N = 140
    for k in range(N):
        z = 0.1 + (H - 0.2) * (k + 0.5) / N
        a = golden * k
        n = Vector((math.cos(a), math.sin(a), 0))
        r = prof(z)
        p = Vector((n.x * r * 0.8, n.y * r * 0.8, z))
        cc = tint(z, n)
        kb.sphere(tuple(p), 0.03 + 0.015 * r / 0.25, 'M_LeafBlob', (*shade(cc, -0.2)[:3], 1), subdiv=1, scale=(1, 1, 1.6))
        # a feathery frond: a midrib with three pairs of leaflets, pointing up and a little out
        d = (n * 0.5 + Vector((0, 0, 1))).normalized()
        L = 0.17 if z < H - 0.35 else 0.11
        base = p + n * 0.01 - d * L * 0.15
        sprig(kb, tuple(base), tuple(d), L, 0.04, (*shade(cc, 0.1)[:3], 1), lift=0.25)
        side = d.cross(n).normalized()
        tw = rng.uniform(-0.5, 0.5)
        side = (side * math.cos(tw) + n * math.sin(tw)).normalized()
        for j, sgn in ((0.22, 1), (0.22, -1), (0.45, 1), (0.45, -1), (0.66, 1), (0.66, -1)):
            b2 = base + d * L * j
            sprig(kb, tuple(b2), tuple((d * 0.75 + side * sgn * 0.62 + n * 0.3).normalized()), L * (0.5 - 0.15 * j), 0.032,
                  (*shade(cc, rng.uniform(-0.05, 0.07))[:3], 1), lift=0.25)
    # soil patch, pebbles, leaves and daisies
    kb.sphere((0, 0, 0.0), 0.3, 'M_Paint', col('#B48B5E'), subdiv=2, scale=(1, 0.9, 0.06))
    for (x, y, s) in ((0.2, 0.12, 0.06), (0.26, 0.04, 0.045), (-0.22, 0.13, 0.05), (0.13, 0.2, 0.035), (-0.1, -0.2, 0.05)):
        kb.sphere((x, y, s * 0.4), s, 'M_Rock', col('#C9BCA8'), subdiv=2, scale=(1.3, 1.0, 0.75), jitter=0.06, rng=rng)
    for (x, y) in ((0.16, 0.18), (-0.16, 0.16), (0.22, -0.08), (-0.2, -0.1), (0.0, 0.24)):
        daisy_patch(kb, (x, y, 0.01), rng, count=1 if abs(x) > 0.18 else 2, r=0.026, leaves=4, leaf_len=0.11, spread=0.03)
    recenter(kb)


# ------------------------------------------------------------------ 54 tulip pot
def tulip(kb, c, d, r, colr, bud=False):
    """A tulip cup (three petal tips) on a stem direction d."""
    h = r * (2.4 if bud else 2.0)
    m = toylib.look_matrix(d, c)
    def petals(z, rr, a):
        if z > h * 0.75:
            z += h * 0.12 * max(0, math.cos(3 * a)) ** 2
            rr *= 1 + 0.12 * max(0, math.cos(3 * a + math.pi))
        return rr, z
    prof = [(0, 0), (0.0, r * 0.35), (h * 0.18, r * 0.85), (h * 0.5, r), (h * 0.8, r * (0.72 if bud else 0.9)),
            (h * 0.94, r * (0.3 if bud else 0.78))]
    if not bud:
        prof += [(h * 0.9, r * 0.6), (h * 0.55, r * 0.5), (h * 0.5, 0)]
    else:
        prof += [(h * 0.95, 0)]
    with kb.at(m):
        mlathe(kb, prof, 'M_Paint', colr, segs=12, fn=petals)
        if not bud:
            kb.sphere((0, 0, h * 0.62), r * 0.22, 'M_Paint', col('#F28B1F'), subdiv=1)


@item('dept_gar_tulip_pot')
def tulip_pot(kb):
    """Maceta de tulipanes con enredaderas: a banded terracotta pot crowded with magenta, plum, pink and orange tulips,
    broad blue-green leaves and lime ivy trailing over the rim."""
    rng = random.Random(54)
    TC = col('#DCA983'); RIM = col('#E08F55')
    def pot(z, r, a):
        return r * (1 + 0.012 * nz(math.cos(a), math.sin(a), z, 3)), z
    mlathe(kb, [(0, 0), (0, 0.15), (0.03, 0.152), (0.04, 0.16), (0.05, 0.163), (0.06, 0.16), (0.075, 0.161), (0.085, 0.168),
                (0.095, 0.163), (0.3, 0.188), (0.315, 0.196), (0.33, 0.192), (0.345, 0.2), (0.35, 0.215), (0.36, 0.228),
                (0.39, 0.23), (0.4, 0.222), (0.4, 0.2), (0.36, 0.19), (0.36, 0)], 'M_Paint', TC, segs=36, fn=pot,
           colfn=lambda co, n: RIM if co.z > 0.343 else TC)
    kb.sphere((0, 0, 0.365), 0.19, 'M_Paint', col('#4E3628'), subdiv=2, scale=(1, 1, 0.1))
    LG = col('#7FAE4F'); LGD = col('#5F8F3E')
    # broad leaves arching out over the rim
    for k in range(13):
        a = 2 * math.pi * k / 13 + rng.uniform(-0.15, 0.15)
        d = (math.cos(a), math.sin(a), rng.uniform(0.7, 1.4))
        leaf(kb, (math.cos(a) * 0.08, math.sin(a) * 0.08, 0.37), d, rng.uniform(0.24, 0.32), 0.12,
             shade(LG, rng.uniform(-0.08, 0.06)), curl=0.45)
    for k in range(7):
        a = rng.uniform(0, 2 * math.pi)
        leaf(kb, (math.cos(a) * 0.05, math.sin(a) * 0.05, 0.37), (math.cos(a) * 0.3, math.sin(a) * 0.3, 1), rng.uniform(0.2, 0.26), 0.1,
             shade(LGD, rng.uniform(-0.05, 0.08)), curl=0.25)
    # tulips (x, y, head z, colour) - taller at the back, magenta / plum / pink / orange, a few green buds
    TUL = [(0.02, -0.06, 0.66, '#C21E7E'), (-0.1, -0.1, 0.63, '#7E2459'), (0.12, -0.1, 0.62, '#F07C1E'),
           (-0.2, -0.04, 0.6, '#F49AB2'), (0.2, -0.02, 0.6, '#C21E7E'), (0.24, 0.08, 0.53, '#F5A0B6'),
           (-0.23, 0.08, 0.52, '#C21E7E'), (-0.08, 0.04, 0.58, '#C42382'), (0.08, 0.05, 0.57, '#7A2155'),
           (-0.16, 0.14, 0.5, '#F49AB2'), (0.15, 0.14, 0.5, '#F49AB2'), (0.0, 0.15, 0.5, '#B81D78'),
           (-0.04, -0.15, 0.62, '#F07C1E'), (0.17, -0.15, 0.58, '#7E2459'), (-0.15, -0.16, 0.57, '#C21E7E')]
    for (x, y, z, cc) in TUL:
        top = Vector((x, y, z)); base = Vector((x * 0.35, y * 0.35, 0.37))
        d = (top - base).normalized()
        loft(kb, [tuple(base), tuple(base.lerp(top, 0.5) + Vector((0, 0, 0.01))), tuple(top)], 0.007, 'M_LeafBlob', LGD, sides=5, caps=False)
        tulip(kb, tuple(top), tuple(d), 0.05 if cc != '#7E2459' else 0.044, col(cc))
    for (x, y, z) in ((0.1, -0.02, 0.66), (-0.2, 0.0, 0.6), (0.27, -0.06, 0.56)):
        top = Vector((x, y, z)); base = Vector((x * 0.35, y * 0.35, 0.37))
        kb.rod(tuple(base), tuple(top), 0.006, 'M_LeafBlob', LGD, n=5)
        tulip(kb, tuple(top), tuple((top - base).normalized()), 0.028, col('#A9CC5C'), bud=True)
    # ivy trailing down both sides
    IV = col('#A8D24E')
    for (a, drop) in ((0.0, 0.3), (0.45, 0.22), (-0.4, 0.25), (math.pi, 0.32), (math.pi - 0.45, 0.2), (math.pi + 0.45, 0.26), (math.pi / 2 + 0.6, 0.12)):
        ca, sa = math.cos(a), math.sin(a)
        pts = [(ca * 0.2, sa * 0.2, 0.39), (ca * 0.235, sa * 0.235, 0.405), (ca * 0.245, sa * 0.245, 0.37)]
        for i in range(1, 7):
            t = i / 6
            rr = 0.235 - 0.04 * t + 0.008
            pts.append((ca * rr + 0.01 * math.sin(i * 1.9), sa * rr, 0.37 - drop * t))
        tube(kb, pts, 0.004, 'M_LeafBlob', col('#7DAA3A'), sides=4)
        for i, p in enumerate(pts[1:]):
            for s in (-1, 1):
                d = (-sa * s + ca * 0.7, ca * s + sa * 0.7, -0.5)
                sprig(kb, p, d, 0.055, 0.05, shade(IV, rng.uniform(-0.08, 0.05)), lift=0.2)
    recenter(kb)


# ------------------------------------------------------------------ 55 cherry blossom tree
def cheap_blossom(kb, c, r, petal, centre, normal):
    """A flat, slightly cupped five-lobed blossom (20 triangles) facing `normal` - for big flowering crowns."""
    with kb.at(toylib.look_matrix(normal, c)):
        rim = []
        for i in range(15):
            a = 2 * math.pi * i / 15
            rr = r * (0.55 + 0.45 * abs(math.cos(2.5 * a)) ** 0.7)
            rim.append((math.cos(a) * rr, math.sin(a) * rr, 0.28 * r * (rr / r) ** 2))
        for i in range(15):
            kb.face([(0, 0, 0), rim[i], rim[(i + 1) % 15]], 'M_Paint', petal, smooth=True)
        cr = [(math.cos(2 * math.pi * i / 5) * r * 0.24, math.sin(2 * math.pi * i / 5) * r * 0.24, r * 0.1) for i in range(5)]
        for i in range(5):
            kb.face([(0, 0, r * 0.2), cr[i], cr[(i + 1) % 5]], 'M_Paint', centre, smooth=True)


@item('dept_gar_cherry_blossom_tree')
def cherry_blossom_tree(kb):
    """Árbol de cerezos en flor: a small cherry tree - a stout flared trunk forking into curving limbs under a broad,
    clumpy crown of pink blossom clusters with a few fresh leaves; fallen petals and grass at its foot."""
    rng = random.Random(55)
    BK = col('#8A5A3A')
    # trunk with a flared, rooty base
    loft(kb, [(0, 0, 0.0), (0.0, 0, 0.12), (0.02, 0.0, 0.45), (-0.02, 0.01, 0.8), (0.0, 0.0, 1.0)],
         [0.21, 0.15, 0.125, 0.115, 0.1], 'M_Bark', BK, sides=12, caps=False)
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        loft(kb, [(math.cos(a) * 0.05, math.sin(a) * 0.05, 0.25), (math.cos(a) * 0.17, math.sin(a) * 0.17, 0.05),
                  (math.cos(a) * 0.27, math.sin(a) * 0.27, 0.0)], [0.065, 0.05, 0.022], 'M_Bark', shade(BK, -0.03), sides=6)
    # limbs and twigs fanning up and out to the crown
    ends = []
    for (a, el, L, z0) in ((0.2, 0.5, 0.95, 0.92), (2.3, 0.45, 0.95, 0.95), (4.2, 0.55, 0.85, 0.98), (1.3, 0.85, 0.8, 1.0),
                           (3.3, 0.8, 0.8, 1.0), (5.4, 0.6, 0.85, 0.93)):
        d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el) * 0.85, math.sin(el)))
        p0 = Vector((0, 0, z0)); p2 = p0 + d * L
        p1 = p0 + d * L * 0.5 + Vector((0, 0, 0.07))
        loft(kb, [tuple(p0), tuple(p1), tuple(p2)], [0.08, 0.055, 0.028], 'M_Bark', BK, sides=7)
        ends.append(p2)
        for sg in (-1, 1):
            t = Vector((-d.y, d.x, 0)).normalized() * sg
            q = p1 + (d * 0.4 + t * 0.6 + Vector((0, 0, 0.4))).normalized() * 0.42
            loft(kb, [tuple(p1), tuple(q)], [0.035, 0.014], 'M_Bark', BK, sides=5)
    # crown: a clumpy cloud of pink lumps, its outer surface densely covered with blossoms and a few leaves
    PINK = [col('#EC6AA3'), col('#F07DB0'), col('#F48FBB'), col('#E85C99'), col('#F8B9D4'), col('#FBD3E3')]
    CEN = col('#F5B94A')
    cc = Vector((0, 0, 1.74))
    lumps = [(Vector((0, 0, 1.8)), Vector((0.78, 0.66, 0.46))), (Vector((0.55, 0, 1.62)), Vector((0.45, 0.38, 0.34))),
             (Vector((-0.55, 0, 1.62)), Vector((0.45, 0.38, 0.34))), (Vector((0, 0.42, 1.66)), Vector((0.42, 0.38, 0.34))),
             (Vector((0, -0.42, 1.66)), Vector((0.42, 0.38, 0.34))), (Vector((0.25, 0.15, 2.04)), Vector((0.4, 0.33, 0.3))),
             (Vector((-0.3, -0.15, 2.02)), Vector((0.4, 0.33, 0.3)))]
    golden = math.pi * (3 - math.sqrt(5))
    half = Vector((0.86, 0.72, 0.45))
    for k in range(16):
        zz = 1 - 1.55 * (k + 0.5) / 16
        rr = math.sqrt(max(0, 1 - zz * zz)); a = golden * k
        n = Vector((math.cos(a) * rr, math.sin(a) * rr, zz))
        lumps.append((Vector((cc.x + n.x * half.x, cc.y + n.y * half.y, cc.z + n.z * half.z)), Vector((0.3, 0.3, 0.25))))
    for e in ends:
        n = Vector((e.x, e.y, 0.3)).normalized()
        lumps.append((e + n * 0.08, Vector((0.26, 0.26, 0.22))))
    for (c, r) in lumps:
        kb.sphere(tuple(c), 1.0, 'M_Paint', shade(PINK[0], -0.04), subdiv=2, scale=tuple(r * 0.93))
    def inside(p, skip):
        for j, (c, r) in enumerate(lumps):
            if j != skip:
                q = p - c
                if (q.x / r.x) ** 2 + (q.y / r.y) ** 2 + (q.z / r.z) ** 2 < 0.9:
                    return True
        return False
    areas = [r.x * r.y + r.y * r.z + r.x * r.z for c, r in lumps]
    placed = 0; tries = 0
    while placed < 430 and tries < 6000:
        tries += 1
        j = rng.choices(range(len(lumps)), weights=areas)[0]
        c, r = lumps[j]
        v = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
        if v.z < -0.75:
            continue
        p = Vector((c.x + v.x * r.x, c.y + v.y * r.y, c.z + v.z * r.z))
        if inside(p, j):
            continue
        n = Vector((v.x / r.x, v.y / r.y, v.z / r.z)).normalized()
        placed += 1
        if placed % 9 == 0:
            t = n.cross(Vector((0, 0, 1)))
            t = t.normalized() if t.length > 0.1 else Vector((1, 0, 0))
            sprig(kb, tuple(p), tuple((t + n * 0.5).normalized()), 0.1, 0.055, shade(col('#8CBB4C'), rng.uniform(-0.06, 0.06)), lift=0.2)
            continue
        pc = PINK[rng.choices(range(6), weights=[4, 4, 3, 3, 1.5, 1])[0]]
        cheap_blossom(kb, tuple(p + n * 0.012), rng.uniform(0.095, 0.12), pc, CEN, tuple(n))
    # grass and fallen petals at the foot
    for k in range(16):
        a = 2 * math.pi * k / 16 + rng.uniform(-0.2, 0.2); rr = rng.uniform(0.2, 0.34)
        sprig(kb, (math.cos(a) * rr, math.sin(a) * rr, 0.0), (math.cos(a) * 0.5, math.sin(a) * 0.5, 1), rng.uniform(0.08, 0.12), 0.045,
              shade(col('#7FB646'), rng.uniform(-0.06, 0.06)), lift=0.1)
    for k in range(10):
        a = rng.uniform(0, 2 * math.pi); rr = rng.uniform(0.28, 0.55)
        kb.sphere((math.cos(a) * rr, math.sin(a) * rr, 0.004), 0.025, 'M_Paint', rng.choice(PINK), subdiv=1, scale=(1.3, 1, 0.25))
    recenter(kb)


# ------------------------------------------------------------------ 56 cascade fountain
def rough_bowl(kb, c, r, depth, spout_a, colr, rng, seed=0.0):
    """A rough hewn stone bowl with a notch (spout) at angle spout_a; returns (spout point, water z)."""
    def f(z, rr, a):
        n = nz(math.cos(a) * 2, math.sin(a) * 2, z * 3, seed)
        rr *= 1 + 0.05 * n
        if spout_a is None:
            return rr, z
        da = math.atan2(math.sin(a - spout_a), math.cos(a - spout_a))
        if z > depth * 0.8:
            z -= 0.035 * math.exp(-(da / 0.3) ** 2)
            rr *= 1 + 0.12 * math.exp(-(da / 0.25) ** 2)
        return rr, z
    prof = [(0, 0), (0, r * 0.45), (depth * 0.25, r * 0.82), (depth * 0.6, r), (depth * 0.9, r * 0.97), (depth * 1.0, r * 0.9),
            (depth * 1.02, r * 0.8), (depth * 0.96, r * 0.7), (depth * 0.6, r * 0.66), (depth * 0.45, 0)]
    mlathe(kb, prof, 'M_Rock', colr, segs=20, c=c, fn=f)
    wz = c[2] + depth * 0.82
    lathe(kb, [(wz, 0), (wz, r * 0.72)], 'M_WaterStill', col('#F0D07A'), segs=16)
    if spout_a is None:
        return None, wz
    sp = Vector((c[0] + math.cos(spout_a) * r * 1.08, c[1] + math.sin(spout_a) * r * 1.08, c[2] + depth - 0.03))
    return sp, wz


def water_fall(kb, p0, p1, w, colr=None):
    """A falling sheet of water from p0 (spout lip) arcing down to p1 (a pool), double sided, plus a glowing splash."""
    colr = colr or col('#F6E7B0')
    p0 = Vector(p0); p1 = Vector(p1)
    hd = Vector((p1.x - p0.x, p1.y - p0.y, 0))
    side = hd.cross(Vector((0, 0, 1)))
    side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
    n = 7
    pts = []
    for i in range(n + 1):
        t = i / n
        pts.append(Vector((p0.x + (p1.x - p0.x) * math.sin(t * math.pi / 2), p0.y + (p1.y - p0.y) * math.sin(t * math.pi / 2),
                           p0.z + (p1.z - p0.z) * t * t)))
    for i in range(n):
        a, b = pts[i], pts[i + 1]
        wa = w * (1 - 0.25 * i / n); wb = w * (1 - 0.25 * (i + 1) / n)
        q = [a - side * wa / 2, a + side * wa / 2, b + side * wb / 2, b - side * wb / 2]
        kb.face([tuple(v) for v in q], 'M_WaterStill', colr, smooth=True)
        kb.face([tuple(v) for v in reversed(q)], 'M_WaterStill', colr, smooth=True)
    kb.sphere(tuple(p1 + Vector((0, 0, 0.004))), w * 0.45, 'M_LampGlow', col('#FFE6A0'), subdiv=2, scale=(1.3, 1.3, 0.35))


@item('dept_gar_cascade_fountain')
def cascade_fountain(kb):
    """Fuente de piedra con cascadas luminosas: five rough stone bowls stacked zig-zag against tall standing stones,
    warm glowing water spilling from bowl to bowl, mossy patches, boulders, purple and white flowers at the base."""
    rng = random.Random(56)
    RK = col('#9A8169'); RKD = col('#85705C'); MOSS = col('#7FA83A')
    rock = lambda c, h, colr: soft(kb, c, h, 'M_Rock', colr, 2.3, 2.3,
                                   deform=lambda p, s=rng.random() * 9: (p[0] * (1 + 0.07 * nz(p[0] * 3, p[1] * 3, p[2] * 3, s)), p[1],
                                                                         p[2] * (1 + 0.04 * nz(p[1] * 4, p[2] * 4, p[0] * 4, s))))
    # standing stones at the back
    rock((-0.33, -0.27, 0.62), (0.1, 0.08, 0.62), RKD)
    rock((-0.12, -0.29, 1.0), (0.13, 0.09, 0.17), RK)
    rock((0.06, -0.31, 1.06), (0.14, 0.09, 0.2), RKD)
    rock((0.23, -0.27, 0.98), (0.1, 0.08, 0.12), RK)
    rock((-0.05, -0.27, 0.48), (0.27, 0.09, 0.48), RKD)
    rock((0.24, -0.22, 0.25), (0.12, 0.1, 0.25), RK)
    # bowls bottom to top: (x, y, z bottom, radius, depth)
    B = [(0.05, 0.1, 0.0, 0.3, 0.36), (-0.12, 0.02, 0.39, 0.21, 0.16), (0.06, -0.03, 0.6, 0.21, 0.16),
         (-0.15, -0.07, 0.74, 0.17, 0.14), (-0.02, -0.11, 0.87, 0.22, 0.16)]
    pools = []
    for i, (x, y, z, r, d) in enumerate(B):
        if i:
            xl, yl = B[i - 1][0], B[i - 1][1]
            sa = math.atan2((yl - y) + 0.18, xl - x)
            rock((x + 0.02, y - r * 0.55, z - 0.06), (r * 0.6, r * 0.45, 0.1), RKD)          # support behind
        else:
            sa = None
        sp, wz = rough_bowl(kb, (x, y, z), r, d, sa, shade(RK, 0.025 * (i % 2)), rng, seed=i * 1.7)
        pools.append((x, y, wz, r, sp, sa))
        for k in range(2):                                                                     # moss
            a = rng.uniform(math.radians(30), math.radians(150))
            kb.sphere((x + math.cos(a) * r * 0.97, y + math.sin(a) * r * 0.97, z + d * rng.uniform(0.35, 0.7)), 0.035, 'M_LeafBlob',
                      MOSS, subdiv=1, scale=(1.4, 0.6, 0.6))
        for k in range(4):                                                                     # bubbles
            a = rng.uniform(0, 2 * math.pi); rr = rng.uniform(0, r * 0.55)
            kb.sphere((x + math.cos(a) * rr, y + math.sin(a) * rr, wz), 0.011, 'M_WaterStill', col('#FFF4D0'), subdiv=1, scale=(1, 1, 0.5))
    # each bowl spills into the one below
    for i in range(1, len(B)):
        x, y, wz, r, sp, sa = pools[i]
        xl, yl, wl, rl, _, _ = pools[i - 1]
        e = Vector((sp.x + math.cos(sa) * 0.06, sp.y + math.sin(sa) * 0.06, 0))
        v = Vector((e.x - xl, e.y - yl, 0))
        if v.length > rl * 0.6:
            v = v.normalized() * rl * 0.6
        water_fall(kb, sp, (xl + v.x, yl + v.y, wl), 0.075)
    # boulders and flowers at the foot
    for (x, y, s) in ((0.27, 0.33, 0.09), (0.14, 0.38, 0.06), (-0.12, 0.36, 0.085), (0.35, 0.18, 0.06)):
        kb.sphere((x, y, s * 0.55), s, 'M_Rock', shade(RK, 0.05), subdiv=2, scale=(1.3, 1.0, 0.8), jitter=0.06, rng=rng)
    LG = col('#7FBF45')
    for k in range(10):
        a = math.radians(rng.uniform(40, 220))
        leaf(kb, (0.33, 0.06, 0.02), (math.cos(a), math.sin(a) * 0.6 + 0.3, rng.uniform(0.5, 1.4)), rng.uniform(0.14, 0.21), 0.09,
             shade(LG, rng.uniform(-0.08, 0.06)), curl=0.3)
    for p in ((0.37, 0.06, 0.32), (0.39, 0.16, 0.16), (0.32, -0.02, 0.44)):
        hydrangea_head(kb, p, 0.06, col('#A97FE0'), rng, count=7, centre=col('#E6C8F5'))
    for k in range(10):
        a = math.radians(rng.uniform(-60, 120))
        leaf(kb, (-0.3, 0.14, 0.02), (math.cos(a), math.sin(a) * 0.6 + 0.3, rng.uniform(0.4, 1.2)), rng.uniform(0.14, 0.21), 0.09,
             shade(LG, rng.uniform(-0.08, 0.06)), curl=0.3)
    for p in ((-0.25, 0.25, 0.14), (-0.34, 0.2, 0.2), (-0.33, 0.29, 0.08)):
        flower(kb, p, 0.045, col('#FBF4E4'), col('#F2C230'), petals=5, normal=(-0.3, 1, 0.6))
    recenter(kb)


# ------------------------------------------------------------------ 57 three-tier fountain
def scallop_bowl(kb, z_rim, r, depth, lobes, colr, foot_r):
    """A shallow fountain bowl with a wavy scalloped rim and a ribbed underside; returns the water height."""
    def f(z, rr, a):
        w = math.cos(lobes * a)
        if z > z_rim - depth * 0.35:
            k = (z - (z_rim - depth * 0.35)) / (depth * 0.35)
            rr *= 1 + 0.035 * w * k
            z += 0.035 * w * k
        else:
            rr *= 1 + 0.03 * abs(math.cos(lobes * a)) * (rr / r)
        return rr, z
    prof = [(z_rim - depth, 0), (z_rim - depth, foot_r), (z_rim - depth * 0.75, r * 0.5), (z_rim - depth * 0.4, r * 0.86),
            (z_rim - depth * 0.12, r * 0.98), (z_rim, r), (z_rim + 0.022, r * 0.965), (z_rim + 0.006, r * 0.89), (z_rim - 0.05, r * 0.86),
            (z_rim - 0.06, 0)]
    mlathe(kb, prof, 'M_Stone', colr, segs=lobes * 6, fn=f)
    wz = z_rim - 0.03
    lathe(kb, [(wz, 0), (wz, r * 0.9)], 'M_WaterStill', col('#A8D3DA'), segs=lobes * 2)
    return wz


def gadroon_knop(kb, z0, z1, r, colr, lobes=10):
    """A bulbous lobed pedestal knop."""
    def f(z, rr, a):
        return rr * (1 + 0.08 * abs(math.cos(lobes * a / 2))), z
    h = z1 - z0
    mlathe(kb, [(z0, 0), (z0, r * 0.7), (z0 + h * 0.2, r * 0.92), (z0 + h * 0.5, r), (z0 + h * 0.8, r * 0.85), (z1, r * 0.55), (z1, 0)],
           'M_Stone', colr, segs=lobes * 2, fn=f)


@item('dept_gar_three_tier_fountain')
def three_tier_fountain(kb):
    """Fuente de tres niveles Sidney Harbour: a sandstone fountain - three scalloped bowls on lobed pedestals topped with
    a pinecone finial, standing in a round coped basin; water trickles from each scallop into the pool below."""
    SS = stone('#C99568'); SSL = stone('#D2A275'); SSD = stone('#B9845A')
    R = 0.8
    # basin: plinth step, wall with block joints, coping
    def blocks(co, n):
        a = math.atan2(co.y, co.x)
        return shade(SS, -0.03 if int((a + math.pi) / (2 * math.pi) * 12) % 2 else 0.0)
    lathe(kb, [(0, 0), (0, R + 0.04), (0.08, R + 0.04), (0.09, R + 0.02), (0.09, 0)], 'M_Stone', SSD, segs=48)
    lathe(kb, [(0.09, R), (0.33, R), (0.33, 0)], 'M_Stone', SS, segs=48, colfn=blocks)
    lathe(kb, [(0.32, R + 0.03), (0.37, R + 0.035), (0.4, R + 0.02), (0.405, R - 0.04), (0.39, R - 0.1), (0.37, R - 0.11), (0.3, R - 0.11)],
          'M_Stone', SSL, segs=48)
    for k in range(12):                                                                      # coping joints
        a = 2 * math.pi * k / 12
        kb.rbox((math.cos(a) * (R - 0.035), math.sin(a) * (R - 0.035), 0.37), (0.15, 0.012, 0.075), 'M_Stone', SSD, r=0.004, segs=1, rot=a)
    lathe(kb, [(0.3, 0), (0.3, R - 0.105)], 'M_WaterStill', col('#9ECFD8'), segs=40)
    # lower pedestal
    lathe(kb, [(0.1, 0), (0.1, 0.22), (0.2, 0.22), (0.22, 0.2), (0.24, 0.2), (0.24, 0)], 'M_Stone', SSD, segs=24)
    gadroon_knop(kb, 0.24, 0.6, 0.21, SS, lobes=10)
    lathe(kb, [(0.58, 0), (0.58, 0.11), (0.7, 0.095), (0.8, 0.11), (0.88, 0.16), (0.9, 0.16), (0.9, 0)], 'M_Stone', SS, segs=20)
    w1 = scallop_bowl(kb, 1.16, 0.56, 0.3, 14, SS, 0.17)
    # middle tier
    lathe(kb, [(1.1, 0), (1.1, 0.12), (1.15, 0.12), (1.17, 0.1), (1.19, 0.1), (1.19, 0)], 'M_Stone', SSD, segs=20)
    gadroon_knop(kb, 1.19, 1.38, 0.13, SS, lobes=10)
    lathe(kb, [(1.37, 0), (1.37, 0.08), (1.42, 0.07), (1.46, 0.1), (1.47, 0)], 'M_Stone', SS, segs=16)
    w2 = scallop_bowl(kb, 1.6, 0.39, 0.2, 12, SS, 0.1)
    # top tier
    lathe(kb, [(1.56, 0), (1.56, 0.075), (1.6, 0.07), (1.61, 0)], 'M_Stone', SSD, segs=16)
    gadroon_knop(kb, 1.6, 1.74, 0.085, SS, lobes=8)
    lathe(kb, [(1.73, 0), (1.73, 0.05), (1.78, 0.05), (1.8, 0.07), (1.81, 0)], 'M_Stone', SS, segs=14)
    w3 = scallop_bowl(kb, 1.93, 0.27, 0.15, 10, SS, 0.07)
    # finial: collar, ring and pinecone
    lathe(kb, [(1.89, 0), (1.89, 0.045), (1.97, 0.04), (1.98, 0.065), (2.0, 0.07), (2.02, 0.05), (2.03, 0)], 'M_Stone', SS, segs=14)
    lathe(kb, [(2.02, 0), (2.02, 0.04), (2.07, 0.07), (2.14, 0.072), (2.2, 0.055), (2.26, 0.028), (2.3, 0.0)], 'M_Stone', SSL, segs=14)
    for i in range(5):                                                                       # pinecone scales
        z = 2.05 + i * 0.045
        rr = [0.065, 0.073, 0.068, 0.052, 0.034][i]
        for k in range(8):
            a = 2 * math.pi * (k + 0.5 * (i % 2)) / 8
            kb.sphere((math.cos(a) * rr, math.sin(a) * rr, z), 0.022 if i < 4 else 0.016, 'M_Stone', shade(SSL, -0.02 * (i % 2)), subdiv=1,
                      scale=(1, 1, 0.75))
    # trickles from the scallop tips into the pool below
    GL = col('#E6F4F6')
    for (z_rim, r, lobes, wz_below, n_drip, ph) in ((1.16, 0.56, 14, 0.3, 5, 0), (1.6, 0.39, 12, w1, 4, 0.5), (1.93, 0.27, 10, w2, 4, 0.2)):
        for j in range(n_drip):
            k = round(lobes * (j / n_drip + ph / lobes)) % lobes
            a = 2 * math.pi * k / lobes + 0.0
            x, y = math.cos(a) * r * 1.03, math.sin(a) * r * 1.03
            z0 = z_rim + 0.01
            kb.rod((x, y, z0), (x, y, wz_below + 0.01), 0.007, 'M_GlassClear', GL, n=5)
            kb.sphere((x, y, (z0 + wz_below) / 2), 0.009, 'M_GlassClear', GL, subdiv=1, scale=(1, 1, 2.0))
            torus(kb, (x, y, wz_below + 0.003), 0.03, 0.004, 'M_WaterStill', col('#E4F3F6'), nu=10, nv=4)
    recenter(kb)


# ------------------------------------------------------------------ 58 bird bath
def stone_bird(kb, c, yaw, s, colr):
    """A chubby little stone bird sitting down, facing yaw."""
    M = 'M_Stone'
    with kb.at(T(c) @ Rz(yaw) @ S(s)):
        kb.sphere((0, 0, 0.05), 0.055, M, colr, subdiv=2, scale=(1.15, 1, 0.9))           # body (local front +x)
        kb.sphere((0.035, 0, 0.1), 0.04, M, colr, subdiv=2)                                 # head
        with kb.at(T((0.072, 0, 0.098)) @ Ry(math.pi / 2)):
            lathe(kb, [(0, 0), (0, 0.011), (0.02, 0)], M, shade(colr, -0.15), segs=6)       # beak
        for sy in (-1, 1):
            kb.sphere((-0.005, sy * 0.05, 0.055), 0.03, M, shade(colr, 0.03), subdiv=1, scale=(1.4, 0.45, 0.85))   # wings
            tube(kb, [(0.055, sy * 0.022, 0.108), (0.06, sy * 0.026, 0.104), (0.065, sy * 0.022, 0.108)], 0.0028, M,
                 shade(colr, -0.3), sides=4)                                                  # closed happy eyes
        kb.sphere((-0.065, 0, 0.07), 0.025, M, colr, subdiv=1, scale=(1.2, 0.8, 0.45))       # tail


@item('dept_gar_bird_bath')
def bird_bath(kb):
    """Fuente de aves de piedra y flores: a warm sandstone bird bath - square plinth with a little plaque, ringed
    column base, tapering column, wide shallow bowl of water with two chubby stone birds on the rim, daisies at the foot."""
    SS = stone('#CDAE8A'); SSD = stone('#B99A76'); M = 'M_Stone'
    rng = random.Random(58)
    kb.rbox((0, 0, 0.07), (0.38, 0.38, 0.14), M, SS, r=0.02, segs=2)
    kb.rbox((0, 0.19, 0.075), (0.07, 0.012, 0.05), M, SSD, r=0.006, segs=1)                       # plaque
    lathe(kb, [(0.14, 0), (0.14, 0.15), (0.165, 0.15), (0.175, 0.14), (0.2, 0.138), (0.21, 0.125), (0.225, 0.118), (0.235, 0.105),
               (0.24, 0.1), (0.58, 0.078), (0.6, 0.085), (0.62, 0.095), (0.635, 0.1), (0.655, 0.09), (0.67, 0.08), (0.67, 0)],
          M, SS, segs=24)
    lathe(kb, [(0.66, 0), (0.66, 0.11), (0.7, 0.18), (0.75, 0.25), (0.8, 0.29), (0.835, 0.3), (0.85, 0.295), (0.852, 0.268),
               (0.82, 0.255), (0.81, 0)], M, SS, segs=36)
    lathe(kb, [(0.83, 0), (0.83, 0.258)], 'M_WaterStill', col('#A9C9CF'), segs=24)
    for r in (0.07, 0.13, 0.19):                                                                      # ripples
        torus(kb, (-0.03, 0.02, 0.832), r, 0.0035, 'M_WaterStill', col('#C8E0E4'), nu=20, nv=4)
    stone_bird(kb, (0.2, -0.12, 0.835), math.radians(160), 1.05, SS)
    stone_bird(kb, (0.06, -0.2, 0.84), math.radians(205), 1.2, SS)
    # leaves and daisies hugging the base
    for (x, y) in ((0.24, 0.1), (-0.24, 0.1), (0.22, -0.14), (-0.22, -0.12)):
        for k in range(9):
            a = math.atan2(y, x) + rng.uniform(-1.1, 1.1)
            leaf(kb, (x * 0.95, y * 0.95, 0.0), (math.cos(a), math.sin(a), rng.uniform(0.6, 1.6)), rng.uniform(0.16, 0.24), 0.1,
                 shade(col('#86C24A'), rng.uniform(-0.1, 0.05)), curl=0.3)
        for k in range(2):
            flower(kb, (x * 1.05 + rng.uniform(-0.04, 0.04), y + 0.05 + rng.uniform(-0.02, 0.03), rng.uniform(0.09, 0.17)), 0.03,
                   col('#FBF6EA'), col('#F2C230'), petals=6, normal=(x, 0.8, 0.8))
    recenter(kb)
