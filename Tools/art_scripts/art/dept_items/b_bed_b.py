"""Bedroom items, set B (design folder Bedroom Furniture & Decoration: Lighting, Seating, Storage, Tables)."""
import math, random
from dept_items.common import *

PI = math.pi
I4 = Matrix.Identity(4)
G = 'M_Metal'


# ====================================================================== local helpers
def ell(kb, c, half, mat, colr, rot=None, segs=8, rings=4):
    """A low-poly ellipsoid (half-sizes along the local axes of rot); the cheap blob for carvings, petals, puffs."""
    prof = [(-1.0, 0.0)]
    for k in range(1, rings):
        a = -PI / 2 + PI * k / rings
        prof.append((math.sin(a), math.cos(a)))
    prof.append((1.0, 0.0))
    with kb.at(T(c) @ (rot if rot is not None else I4) @ S(*half)):
        lathe(kb, prof, mat, colr, segs=segs)


def dot(kb, p, r, mat=G, colr=GOLD):
    ell(kb, p, (r, r, r), mat, colr, segs=6, rings=4)


def basis(o, xd, zd):
    """Matrix with local x along xd, local z along (zd made perpendicular to xd), at o."""
    x = Vector(xd).normalized(); z = Vector(zd)
    z = (z - x * z.dot(x)).normalized(); y = z.cross(x)
    m = Matrix.Identity(4)
    for i in range(3):
        m[i][0], m[i][1], m[i][2], m[i][3] = x[i], y[i], z[i], o[i]
    return m


def chaikin(pts, it=2, closed=False):
    P = [Vector(p) for p in pts]
    for _ in range(it):
        Q = [] if closed else [P[0]]
        n = len(P)
        for i in (range(n) if closed else range(n - 1)):
            a, b = P[i], P[(i + 1) % n]
            Q.append(a.lerp(b, 0.25)); Q.append(a.lerp(b, 0.75))
        if not closed:
            Q.append(P[-1])
        P = Q
    return [tuple(p) for p in P]


def spiral(cx, cz, R, turns=1.2, a0=0.0, sgn=1, n=12, shrink=0.8):
    """2D (x, z) points of a volute: from radius R at angle a0 curling inwards round (cx, cz)."""
    out = []
    for k in range(n + 1):
        t = k / n
        a = a0 + sgn * 2 * PI * turns * t; r = R * (1 - shrink * t)
        out.append((cx + math.cos(a) * r, cz + math.sin(a) * r))
    return out


def relief(kb, pts, y, rr, colr=GOLD, mat=G, sides=5, bead=True, smooth=1):
    """A raised carved line (scroll, moulding) on a +Y facing front at y; pts are (x, z)."""
    P = [(x, y, z) for x, z in pts]
    if smooth:
        P = chaikin(P, smooth)
    tube(kb, P, rr, mat, colr, sides=sides)
    if bead:
        dot(kb, P[-1], rr * 1.35, mat, colr)


def loop(kb, pts, y, rr, colr, mat='M_Paint', sides=6, it=2):
    """A closed raised moulding through (x, z) points on a +Y front."""
    P = chaikin([(x, y, z) for x, z in pts], it, closed=True)
    tube(kb, P + [P[0], P[1]], rr, mat, colr, sides=sides, caps=False)


def rleaf(kb, x, y, z, ang, L, W, colr=GOLD, mat=G, t=0.008):
    """A carved leaf lying on a +Y front, from (x, z) pointing at angle ang (0 = +x, pi/2 = up)."""
    ell(kb, (x + math.cos(ang) * L / 2, y, z + math.sin(ang) * L / 2), (L / 2, t, W / 2), mat, colr, rot=Ry(-ang), segs=6, rings=4)


def flower3(kb, r, pc, cc=GOLD, n=5, pm=G, cm=G, a0=PI / 2, thick=0.12, width=0.33, segs=6, rings=4):
    """A flower in the local xy plane facing +z (call inside kb.at())."""
    for k in range(n):
        a = a0 + 2 * PI * k / n
        ell(kb, (math.cos(a) * r * 0.52, math.sin(a) * r * 0.52, 0), (r * 0.5, r * width, r * thick), pm, pc, rot=Rz(a), segs=segs, rings=rings)
    ell(kb, (0, 0, r * thick), (r * 0.26, r * 0.26, r * 0.2), cm, cc, segs=6, rings=4)


def rflower(kb, x, y, z, r, pc=GOLD, cc=GOLD_D, n=5, pm=G, cm=G):
    """A carved flower on a +Y front."""
    with kb.at(T(x, y, z) @ Rx(-PI / 2)):
        flower3(kb, r, pc, cc, n, pm, cm)


def spray(kb, x, y, z, side, colr=GOLD, mat=G, L=0.07, n=3, ang0=0.15, step=0.32, W=None):
    """A carved spray of leaves fanning out to one side (side +1 = +x, -1 = -x) from (x, z)."""
    for k in range(n):
        a = ang0 + step * k
        a = a if side > 0 else PI - a
        rleaf(kb, x, y, z, a, L * (1 - 0.12 * k), W or L * 0.42, colr, mat)


def tleg(kb, bot, top, rb, rt, mat, colr, n=10):
    """A tapered round leg from bot to top (splayed legs)."""
    d = Vector(top) - Vector(bot)
    rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    kb.rcyl(tuple(bot), rb, d.length, mat, colr, n=n, r2=rt, axis=rot)


def throw(kb, pts, across, width, thick, colr, ribs=7, mat='M_Upholstery', fringe=True):
    """A chunky knit throw: ribs running along the smoothed path pts, spread along `across`, with a tassel fringe."""
    P = [Vector(p) for p in chaikin(pts, 2)]
    a = Vector(across).normalized()
    for i in range(ribs):
        off = (i - (ribs - 1) / 2) * width / ribs
        tube(kb, [tuple(p + a * off) for p in P], max(thick * 0.62, width / ribs * 0.62), mat, shade(colr, (-0.05 if i % 2 else 0.03)), sides=6)
    if fringe:
        end = P[-1]; d = (P[-1] - P[-2]).normalized()
        for i in range(ribs * 2):
            off = (i - (ribs * 2 - 1) / 2) * width / (ribs * 2)
            b = end + a * off
            kb.rod(tuple(b), tuple(b + d * thick * 2.6), thick * 0.2, mat, shade(colr, -0.04), n=4)


def tex_pillow(kb, c, w, h, d, texname, tilt=0.0, rz=0.0, puff=0.6, n=2.6):
    """A plump pillow whose front shows a texture (UVs projected from the front)."""
    m = tex_mat(texname)
    def deform(p):
        x, y, z = p
        ex, ez = abs(x) / (w / 2), abs(z) / (h / 2)
        k = 1 - puff * 0.55 * (1 - (1 - ex) * (1 - ez)) ** 1.5
        return (x * (1 - 0.08 * ez * ez), y * max(0.25, k), z * (1 - 0.08 * ex * ex))
    bm, _ = toylib.rbox((w / 2, d / 2, h / 2), n1=n, n2=n, deform=deform)
    for f in bm.faces:
        f.smooth = True
    M = T(c) @ Rz(rz) @ Rx(tilt)
    inv = (kb.M @ M).inverted()
    def uvfn(co):
        l = inv @ co
        return (min(1, max(0, (w / 2 - l.x) / w)), min(1, max(0, (l.z + h / 2) / h)))
    kb.merge(bm, m, (1, 1, 1, 1), M, smooth=True, uvfn=uvfn)


def recentre(kb):
    """Move everything so the footprint is centred on the origin and the lowest point is on the floor."""
    vs = kb.bm.verts
    xs = [v.co.x for v in vs]; ys = [v.co.y for v in vs]; zs = [v.co.z for v in vs]
    d = Vector((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs)))
    for v in vs:
        v.co += d
    return d


def pothos(kb, pot_c, rng, leafc=None, n_up=9, vines=(), pot_r=0.06, pot_h=0.09, potc=None, ls=1.0):
    """A pot of heart-leaf pothos; vines = list of polylines (trailing stems) that get leaves along them."""
    leafc = leafc or col('#8CC24A')
    x, y, z = pot_c
    potc = potc or col('#F1DCC0')
    lathe(kb, [(0, 0), (0, pot_r * 0.75), (pot_h * 0.85, pot_r), (pot_h, pot_r * 1.06), (pot_h, pot_r * 0.92), (pot_h * 0.8, 0)],
          'M_Ceramic', potc, segs=14, c=(x, y, z))
    lathe(kb, [(pot_h * 0.8, 0), (pot_h * 0.8, pot_r * 0.93), (pot_h * 0.86, 0)], 'M_Paint', col('#5B4030'), segs=12, c=(x, y, z))
    top = Vector((x, y, z + pot_h * 0.85))
    for k in range(n_up):
        a = 2 * PI * k / n_up + rng.uniform(-0.3, 0.3)
        el = rng.uniform(0.35, 1.1)
        d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
        L = rng.uniform(0.07, 0.1) * ls
        base = top + d * rng.uniform(0.01, 0.05) * ls
        leaf(kb, tuple(base), tuple(d), L, L * 0.75, shade(leafc, rng.uniform(-0.08, 0.06)), curl=0.25)
    for path in vines:
        P = chaikin(path, 2)
        tube(kb, P, 0.004, 'M_LeafBlob', shade(leafc, -0.15), sides=4)
        for i in range(2, len(P), 2):
            p = Vector(P[i]); q = Vector(P[min(i + 1, len(P) - 1)])
            side = 1 if (i // 2) % 2 else -1
            d = ((q - p).normalized() + Vector((side * 0.8, 0.6, 0))).normalized()
            L = rng.uniform(0.045, 0.06) * ls
            leaf(kb, tuple(p), tuple(d), L, L * 0.8, shade(leafc, rng.uniform(-0.05, 0.08)), curl=0.2)


# ====================================================================== lighting
def ginkgo_leaf(kb, base, d, nrm, L, colr, spread=0.95, cup=0.4, thick=0.006, nr=2, na=10, mat='M_Lampshade'):
    """A fan-shaped ginkgo leaf: a smooth, cupped, two-sided fan with a notch in the middle of its softly lobed
    rim, from base along d, its face towards nrm."""
    d = Vector(d).normalized()
    kb.rod(tuple(base), tuple(Vector(base) + d * 0.035), 0.004, G, GOLD, n=5)
    M = basis(Vector(base) + d * 0.028, d, nrm)
    def P(i, j, top):
        t = i / nr; a = -spread + 2 * spread * j / na
        rim = L * (1 - 0.22 * math.exp(-(a / 0.13) ** 2)) * (1 - 0.05 * abs(math.sin(a * 5)))
        r = 0.012 + (rim - 0.012) * t
        x, y = math.cos(a) * r, math.sin(a) * r
        z = cup * y * y / L + 0.12 * x * x / L + (thick / 2 if top else -thick / 2)
        return M @ Vector((x, y, z))
    up = M.to_3x3() @ Vector((0, 0, 1))
    for i in range(nr):
        for j in range(na):
            q = [P(i, j, True), P(i + 1, j, True), P(i + 1, j + 1, True), P(i, j + 1, True)]
            kb.face([tuple(v) for v in q], mat, colr, smooth=True, out=tuple(up))
            q = [P(i, j, False), P(i, j + 1, False), P(i + 1, j + 1, False), P(i + 1, j, False)]
            kb.face([tuple(v) for v in q], mat, colr, smooth=True, out=tuple(-up))


@item('dept_bed_ginkgo_ceiling_lamp')
def ginkgo_ceiling_lamp(kb):
    """Lámpara Canopy de Ginkgo Dorado: a gold canopy and hub with fine gold stems, four tiers of glowing cream
    ginkgo leaves fanning out and down in a wide, dense bouquet, and little gold buds."""
    rng = random.Random(11)
    leafc = col('#FBF0DC')
    kb.rcyl((0, 0, -0.03), 0.11, 0.03, G, GOLD, n=24)
    lathe(kb, [(-0.08, 0.0), (-0.075, 0.045), (-0.055, 0.07), (-0.03, 0.08)], G, GOLD, segs=16)
    #          count phase  R     zb     L     droop twist
    tiers = [(12, 0.0, 0.17, -0.09, 0.19, 0.25, 0.85), (11, 0.5, 0.14, -0.12, 0.18, 0.55, 0.75),
             (9, 0.2, 0.1, -0.14, 0.16, 0.85, 0.5), (5, 0.7, 0.04, -0.17, 0.14, 1.3, 0.6)]
    for ti, (cnt, ph, R, zb, L, droop, tw) in enumerate(tiers):
        for k in range(cnt):
            a = 2 * PI * (k + ph) / cnt + rng.uniform(-0.18, 0.18)
            o = Vector((math.cos(a), math.sin(a), 0)); t = Vector((-math.sin(a), math.cos(a), 0))
            dr = droop + rng.uniform(-0.15, 0.15)
            d = (o * math.cos(dr) + Vector((0, 0, -math.sin(dr)))).normalized()
            n = Matrix.Rotation((1 if k % 2 else -1) * tw * rng.uniform(0.6, 1.0), 3, d) @ t.cross(d)
            B = Vector((o.x * R, o.y * R, zb + rng.uniform(-0.015, 0.015)))
            hub = Vector((o.x * 0.05, o.y * 0.05, -0.065))
            mid = hub.lerp(B, 0.5) + Vector((0, 0, 0.015))
            tube(kb, chaikin([tuple(hub), tuple(mid), tuple(B)], 1), 0.0045, G, GOLD, sides=5)
            glow = ti >= 2 or k % 4 == 1          # the inner leaves (and some outer ones) glow like the lit porcelain
            ginkgo_leaf(kb, B, d, n, L * rng.uniform(0.88, 1.12), col('#FFEFD2') if glow else leafc, mat='M_LampGlow' if glow else 'M_Lampshade')
    for k in range(9):                      # gold buds on short twigs
        a = 2 * PI * (k + 0.3) / 9
        o = Vector((math.cos(a), math.sin(a), 0))
        hub = Vector((o.x * 0.06, o.y * 0.06, -0.07))
        tip = hub + o * rng.uniform(0.08, 0.13) + Vector((0, 0, rng.uniform(-0.04, 0.0)))
        tube(kb, [tuple(hub), tuple(tip)], 0.003, G, GOLD, sides=4)
        ell(kb, tuple(tip), (0.011, 0.011, 0.016), G, GOLD, rot=basis(Vector((0, 0, 0)), o, (0, 0, 1)) @ Ry(PI / 2), segs=6)
    bulb(kb, (0, 0, -0.1), 0.035)


@item('dept_bed_globe_floor_lamp')
def globe_floor_lamp(kb):
    """Lámpara dorada de globos luminosos: a round gold base, a slim gold pole and nine glowing opal globes on short
    arms spiralling up it, one on the very top."""
    glow = col('#FFEBC8')
    lathe(kb, [(0, 0), (0, 0.18), (0.012, 0.186), (0.036, 0.184), (0.046, 0.17), (0.048, 0.03), (0.05, 0)], G, GOLD, segs=28)
    kb.rcyl((0, 0, 0.045), 0.024, 0.022, G, GOLD, n=12)
    kb.rcyl((0, 0, 0.05), 0.013, 1.53, G, GOLD, n=10)
    kb.rcyl((0, 0, 1.575), 0.019, 0.014, G, GOLD, n=12)
    kb.sphere((0, 0, 1.652), 0.068, 'M_LampGlow', glow, subdiv=2)
    for (z, dx, dy, off) in ((1.43, 0, 1, 0.08), (1.25, -1, 0, 0.1), (1.07, 0, 1, 0.08), (0.9, 1, 0, 0.1),
                             (0.725, -1, 0, 0.1), (0.545, 0, 1, 0.08), (0.395, 1, 0, 0.092), (0.26, -0.6, -0.8, 0.085)):
        d = Vector((dx, dy, 0)).normalized()
        kb.rod((0, 0, z), tuple(d * (off - 0.05) + Vector((0, 0, z))), 0.009, G, GOLD, n=6)
        kb.rod(tuple(d * (off - 0.065) + Vector((0, 0, z))), tuple(d * (off - 0.05) + Vector((0, 0, z))), 0.016, G, GOLD, n=10)
        kb.sphere(tuple(d * off + Vector((0, 0, z))), 0.062, 'M_LampGlow', glow, subdiv=2)


@item('dept_bed_floral_ceiling_lamp')
def floral_ceiling_lamp(kb):
    """Lámpara floral dorada de luz cálida: a gold canopy and short rod holding a glowing drum ringed by two rows of
    big frosted five-petal flowers with gold bead centres, a glowing bowl below with a scalloped petal fringe and a
    gold finial."""
    petal = col('#FCEACB')
    lathe(kb, [(-0.045, 0.0), (-0.045, 0.11), (-0.04, 0.125), (-0.01, 0.13), (0.0, 0.13), (0.0, 0.0)], G, GOLD, segs=24)
    kb.rcyl((0, 0, -0.07), 0.026, 0.026, G, GOLD, n=12)
    kb.rcyl((0, 0, -0.2), 0.016, 0.135, G, GOLD, n=10)
    kb.rcyl((0, 0, -0.355), 0.25, 0.14, 'M_LampGlow', GLOW, n=24)
    kb.rcyl((0, 0, -0.218), 0.27, 0.016, G, GOLD, n=28)
    ring(kb, (0, 0, -0.21), 0.276, 0.012, G, GOLD, n=28, sides=6)
    ring(kb, (0, 0, -0.35), 0.262, 0.01, G, GOLD, n=28, sides=6)
    lathe(kb, [(-0.398, 0), (-0.394, 0.17), (-0.385, 0.25), (-0.37, 0.285), (-0.358, 0.29), (-0.352, 0.0)], 'M_LampGlow', col('#FFF0D2'), segs=28)
    ring(kb, (0, 0, -0.362), 0.288, 0.008, G, GOLD, n=28, sides=6)
    lathe(kb, [(-0.425, 0), (-0.424, 0.013), (-0.414, 0.022), (-0.404, 0.014), (-0.397, 0)], G, GOLD, segs=10)
    for k in range(16):                 # scalloped petal fringe under the bowl
        a = 2 * PI * (k + 0.5) / 16
        ell(kb, (math.cos(a) * 0.282, math.sin(a) * 0.282, -0.392), (0.05, 0.014, 0.036), 'M_Lampshade', petal, rot=Rz(a + PI / 2) @ Rx(-0.35), segs=8)
    for row, (cnt, ph, R, z, tilt, r) in enumerate(((8, 0.0, 0.275, -0.235, -0.15, 0.108), (8, 0.5, 0.295, -0.322, -0.35, 0.104))):
        for k in range(cnt):
            a = 2 * PI * (k + ph) / cnt
            n = Vector((math.cos(a), math.sin(a), tilt)).normalized()
            c = (math.cos(a) * R, math.sin(a) * R, z)
            with kb.at(toylib.look_matrix(n, c) @ Rz(k * 0.7)):
                flower3(kb, r, petal, GOLD, 5, 'M_Lampshade', G, thick=0.1, width=0.42, segs=12, rings=3)


@item('dept_bed_ornate_table_lamp')
def ornate_table_lamp(kb):
    """Lámparas ornamentales sobre fondo malva (one of the pair): a pale wood block base on gold bun feet, a cream
    baluster urn of pierced scrollwork glowing from inside, a gold neck, a tapered burlap shade with grey-mauve
    trim bands and panel strips, and a gold acorn finial."""
    cream = col('#F2DDB8'); creaml = col('#F7E7C9'); trim = col('#A0939A')
    for sx in (-1, 1):
        for sy in (-1, 1):
            ell(kb, (sx * 0.075, sy * 0.075, 0.012), (0.017, 0.017, 0.012), G, GOLD, segs=8)
    kb.rbox((0, 0, 0.0485), (0.19, 0.19, 0.073), 'M_Paint', col('#EED3A6'), r=0.012, segs=2)
    kb.rbox((0, 0, 0.095), (0.15, 0.15, 0.02), 'M_Paint', creaml, r=0.006, segs=1)
    prof = [(0.105, 0.0), (0.105, 0.058), (0.118, 0.06), (0.128, 0.05), (0.15, 0.054), (0.185, 0.066), (0.215, 0.069),
            (0.245, 0.062), (0.27, 0.048), (0.29, 0.04), (0.3, 0.0)]
    lathe(kb, prof, 'M_LampGlow', col('#FFD68E'), segs=16)
    def ur(z):
        for (z0, r0), (z1, r1) in zip(prof[1:-2], prof[2:-1]):
            if z0 <= z <= z1:
                return r0 + (r1 - r0) * (z - z0) / max(1e-6, z1 - z0)
        return prof[-2][1]
    lathe(kb, [(0.103, 0), (0.103, 0.064), (0.112, 0.067), (0.125, 0.056), (0.13, 0.0)], 'M_Paint', cream, segs=16)
    lathe(kb, [(0.268, 0), (0.268, 0.052), (0.285, 0.046), (0.3, 0.046), (0.31, 0.044), (0.31, 0)], 'M_Paint', cream, segs=16)
    # pierced scrollwork wrapped round the urn
    for k in range(6):
        th = 2 * PI * k / 6
        for (zc, sg, R, ph) in ((0.152, 1, 0.021, 0.0), (0.2, -1, 0.024, 0.5), (0.248, 1, 0.02, 0.0)):
            pts2 = [(-0.028 * sg, zc - 0.03)] + spiral(0, zc, R, 1.15, -PI / 2, sg, 11, 0.75)
            pts2 = [(u + ph * 0.06, v) for u, v in pts2]
            P = []
            for (u, v) in pts2:
                rz = ur(v) + 0.004
                P.append((math.cos(th + u / rz) * rz, math.sin(th + u / rz) * rz, v))
            tube(kb, P, 0.0068, 'M_Paint', cream, sides=4)
        for zz in (0.135, 0.258):
            rz = ur(zz) + 0.004
            dot(kb, (math.cos(th + 0.5) * rz, math.sin(th + 0.5) * rz, zz), 0.008, 'M_Paint', cream)
    lathe(kb, [(0.31, 0), (0.31, 0.044), (0.318, 0.044), (0.33, 0.03), (0.345, 0.028), (0.352, 0.04), (0.36, 0.04), (0.365, 0)],
          'M_Paint', creaml, segs=16)
    kb.rcyl((0, 0, 0.36), 0.016, 0.035, G, GOLD, n=10)
    # the shade
    zb, zt, rb, rt = 0.375, 0.598, 0.168, 0.117
    shp = [(zb, rb), (zt, rt)]
    lathe(kb, shp, 'M_Lampshade', col('#EBC994'), segs=12, phase=PI / 12)
    lathe(kb, [(zt - 0.002, rt - 0.004), (zb + 0.002, rb - 0.004)], 'M_Lampshade', col('#F3D7A6'), segs=12, phase=PI / 12)
    for (z0, z1, r0, r1) in ((zb - 0.003, zb + 0.022, rb + 0.004, rb - 0.007), (zt - 0.022, zt + 0.003, rt + 0.011, rt + 0.002)):
        lathe(kb, [(z0, r0 - 0.006), (z0, r0), (z1, r1), (z1, r1 - 0.006)], 'M_Canvas', trim, segs=12, phase=PI / 12)
    for k in range(6):
        a = 2 * PI * k / 6 + PI / 12
        kb.rod((math.cos(a) * (rb + 0.003), math.sin(a) * (rb + 0.003), zb + 0.01), (math.cos(a) * (rt + 0.004), math.sin(a) * (rt + 0.004), zt - 0.01),
               0.0065, 'M_Canvas', trim, n=5)
    kb.rcyl((0, 0, 0.37), 0.004, zt - 0.37, G, GOLD, n=6)
    ring(kb, (0, 0, zt - 0.004), rt - 0.006, 0.003, G, GOLD, n=12, sides=4)
    kb.rcyl((0, 0, zt), 0.014, 0.008, G, GOLD, n=10)
    lathe(kb, [(zt + 0.006, 0), (zt + 0.008, 0.012), (zt + 0.02, 0.016), (zt + 0.032, 0.012), (zt + 0.042, 0)], G, GOLD, segs=10)


# ====================================================================== seating
@item('dept_bed_cabriole_bench')
def cabriole_bench(kb):
    """Banco acolchado con patas cabriolé: a long cream button-tufted seat with piping, on a honey-wood frame whose
    aprons dip in a soft curve, and four curvy cabriole legs."""
    honey = col('#DFA466'); up = col('#EEDCC0')
    L, D = 1.2, 0.42
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg_cabriole(kb, sx * 0.54, sy * 0.16, 0.36, 0.036, 'M_Paint', honey, out=(sx, sy), sides=8)
            kb.rbox((sx * 0.545, sy * 0.165, 0.335), (0.075, 0.075, 0.08), 'M_Paint', honey, r=0.015, segs=1)
    for sy in (-1, 1):
        kb.rbox((0, sy * 0.185, 0.34), (1.02, 0.03, 0.065), 'M_Paint', honey, r=0.01, segs=1)
        poly = [(-0.5, sy * 0.185 - 0.012, 0.31)]
        for k in range(11):
            t = k / 10
            poly.append((0.5 - t, sy * 0.185 - 0.012, 0.309 - 0.035 * math.sin(PI * t)))
        kb.prism(poly, (0, 0.024, 0), 'M_Paint', honey)
        tube(kb, [(-0.5 + t / 10, sy * 0.195, 0.309 - 0.035 * math.sin(PI * t / 10)) for t in range(11)], 0.008, 'M_Paint', shade(honey, -0.06), sides=5)
    for sx in (-1, 1):
        kb.rbox((sx * 0.552, 0, 0.34), (0.03, 0.27, 0.065), 'M_Paint', honey, r=0.01, segs=1)
    kb.rbox((0, 0, 0.378), (L, D, 0.022), 'M_Paint', honey, r=0.008, segs=1)
    kb.rbox((0, 0, 0.405), (L - 0.03, D - 0.03, 0.04), 'M_Upholstery', shade(up, -0.04), r=0.015, segs=1)
    piping = [(-L / 2 + 0.03, -D / 2 + 0.01), (L / 2 - 0.03, -D / 2 + 0.01), (L / 2 - 0.01, -D / 2 + 0.03), (L / 2 - 0.01, D / 2 - 0.03),
              (L / 2 - 0.03, D / 2 - 0.01), (-L / 2 + 0.03, D / 2 - 0.01), (-L / 2 + 0.01, D / 2 - 0.03), (-L / 2 + 0.01, -D / 2 + 0.03)]
    P = [(x, y, 0.392) for x, y in piping]
    tube(kb, P + [P[0]], 0.008, 'M_Upholstery', shade(up, -0.07), sides=5, caps=False)
    kb.rbox((0, 0, 0.432), (L - 0.05, D - 0.05, 0.05), 'M_Upholstery', shade(up, -0.05), r=0.02, segs=1)
    # the tufted puffs, in a diamond pattern (two staggered rows)
    for (y, cnt, ph) in ((0.095, 7, 0.0), (-0.095, 6, 0.5)):
        for k in range(cnt):
            x = -0.48 + (k + ph) * 0.16
            ell(kb, (x, y * 0.9, 0.437), (0.1, 0.118, 0.045), 'M_Upholstery', up, segs=10, rings=5)
    for (y, cnt, ph) in ((0.0, 8, -0.5),):
        for k in range(cnt):
            x = -0.48 + (k + ph) * 0.16
            if abs(x) < 0.56:
                dot(kb, (x, y, 0.458), 0.012, 'M_Upholstery', shade(up, -0.2))
    d = recentre(kb)
    return dict(use='seat', seats=[[-0.28 + d.x, 0.02 + d.y, 0.47 + d.z], [0.28 + d.x, 0.02 + d.y, 0.47 + d.z]])


@item('dept_bed_blue_armchair_ottoman')
def blue_armchair_ottoman(kb):
    """Butaca Azul con Otomán y Manta Tejida: a denim-blue wingless armchair with a rolled head cushion, a back
    cushion, rolled arms, a cream leaf-print pillow and a cream cable-knit throw over its left arm, on splayed honey
    legs; its matching four-puff ottoman stands in front to the right."""
    blue = col('#6F88AA'); blue_d = shade(blue, -0.06); legc = col('#C98546')
    # ---- the armchair (centred at the origin, recentred at the end)
    for sx in (-1, 1):
        for sy in (-1, 1):
            tleg(kb, (sx * 0.32, sy * 0.3 + 0.02, 0.0), (sx * 0.27, sy * 0.26 + 0.02, 0.2), 0.02, 0.03, 'M_Paint', legc)
    kb.rbox((0, 0.0, 0.29), (0.76, 0.76, 0.2), 'M_Upholstery', blue_d, r=0.06, segs=2)
    soft(kb, (0, 0.06, 0.43), (0.25, 0.31, 0.075), 'M_Upholstery', blue, 3.0, 3.0)
    for sx in (-1, 1):
        kb.rbox((sx * 0.31, 0.0, 0.44), (0.15, 0.74, 0.44), 'M_Upholstery', blue, r=0.07, segs=3)
        kb.rcyl((sx * 0.315, 0.33, 0.585), 0.085, 0.05, 'M_Upholstery', shade(blue, 0.02), n=14, axis='y')
    with kb.at(T(0, -0.31, 0.3) @ Rx(0.12)):
        kb.rbox((0, 0, 0.36), (0.76, 0.16, 0.72), 'M_Upholstery', blue_d, r=0.07, segs=3)
        soft(kb, (0, 0.04, 0.66), (0.39, 0.12, 0.11), 'M_Upholstery', blue, 3.0, 3.0)
        soft(kb, (0, 0.1, 0.38), (0.25, 0.08, 0.18), 'M_Upholstery', blue, 3.0, 3.0)
    tex_pillow(kb, (-0.06, -0.05, 0.64), 0.44, 0.38, 0.12, 'T_DeptItem_bed_b_leaf_pillow', tilt=0.22, rz=-0.08, puff=0.3, n=4.0)
    throw(kb, [(0.28, -0.22, 0.62), (0.31, -0.02, 0.7), (0.33, 0.26, 0.71), (0.36, 0.43, 0.63), (0.38, 0.47, 0.45), (0.39, 0.48, 0.26)],
          (1, 0, 0), 0.3, 0.04, col('#E8D6B4'), ribs=8)
    # ---- the ottoman, in front to the right (viewer's right = -x)
    ox, oy = -0.42, 0.62
    for sx in (-1, 1):
        for sy in (-1, 1):
            tleg(kb, (ox + sx * 0.25, oy + sy * 0.19, 0.0), (ox + sx * 0.21, oy + sy * 0.15, 0.2), 0.018, 0.028, 'M_Paint', legc)
    kb.rbox((ox, oy, 0.28), (0.56, 0.44, 0.17), 'M_Upholstery', blue_d, r=0.05, segs=2)
    kb.rbox((ox, oy, 0.36), (0.54, 0.42, 0.06), 'M_Upholstery', blue_d, r=0.03, segs=2)
    for i in (-1, 1):
        for j in (-1, 1):
            ell(kb, (ox + i * 0.132, oy + j * 0.1, 0.375), (0.15, 0.12, 0.05), 'M_Upholstery', blue, segs=12, rings=6)
    d = recentre(kb)
    return dict(use='seat', seats=[[d.x, 0.05 + d.y, 0.47 + d.z]])


@item('dept_bed_ivory_chaise')
def ivory_chaise(kb):
    """Chaise Marfil con Manta Tejida: an armless ivory slipper chair with a deep button-tufted seat and a tall tufted
    back that rolls over into a scroll at the top, on tapered dark walnut legs, a cream cable-knit throw draped over
    the seat and down its side."""
    iv = col('#F2DFB9'); iv_d = shade(iv, -0.08); walnut = wood('#5C3A24')
    for sx in (-1, 1):
        for sy in (-1, 1):
            tleg(kb, (sx * 0.25, sy * 0.27 + 0.0, 0.0), (sx * 0.23, sy * 0.25, 0.24), 0.028, 0.04, 'M_Wood', walnut, n=8)
    soft(kb, (0, 0.04, 0.34), (0.31, 0.34, 0.13), 'M_Upholstery', iv, 3.2, 3.0)
    for (x, y) in ((-0.085, 0.0), (0.085, 0.0), (-0.085, 0.18), (0.085, 0.18)):
        dot(kb, (x, y, 0.462), 0.015, 'M_Upholstery', iv_d)
    with kb.at(T(0, -0.25, 0.4) @ Rx(0.22)):
        soft(kb, (0, 0, 0.29), (0.3, 0.085, 0.3), 'M_Upholstery', iv, 3.2, 3.2)
        kb.rcyl((-0.3, -0.05, 0.57), 0.085, 0.6, 'M_Upholstery', shade(iv, 0.02), n=16, axis='x')
        for sx in (-1, 1):
            ring(kb, (sx * 0.302, -0.05, 0.57), 0.05, 0.013, 'M_Upholstery', iv_d, n=14, plane='yz', sides=5)
            dot(kb, (sx * 0.305, -0.05, 0.57), 0.02, 'M_Upholstery', shade(iv, 0.02))
        for i in range(3):
            for j in range(3 + (i % 2)):
                x = (j - (2 + (i % 2)) / 2) * 0.15
                dot(kb, (x, 0.08, 0.14 + i * 0.13), 0.015, 'M_Upholstery', iv_d)
    throw(kb, [(0.14, 0.04, 0.49), (-0.05, 0.08, 0.495), (-0.24, 0.1, 0.49), (-0.33, 0.12, 0.41), (-0.36, 0.13, 0.22), (-0.37, 0.13, 0.08)],
          (0, 1, 0), 0.34, 0.04, col('#F3DDB0'), ribs=8)
    d = recentre(kb)
    return dict(use='seat', seats=[[d.x, 0.05 + d.y, 0.47 + d.z]])


# ====================================================================== storage
def wave_loop(cx, xh, z0, z1, rc, top_w=0.0, bot_w=0.0, n=8):
    """(x, z) outline of a panel moulding: a rounded rectangle whose top / bottom edges bow by top_w / bot_w."""
    pts = []
    for k in range(n + 1):                                   # bottom edge, left to right
        t = k / n
        pts.append((cx - xh + rc + (2 * xh - 2 * rc) * t, z0 + bot_w * math.sin(PI * t)))
    pts.append((cx + xh, z0 + rc)); pts.append((cx + xh, z1 - rc))
    for k in range(n + 1):                                   # top edge, right to left
        t = k / n
        pts.append((cx + xh - rc - (2 * xh - 2 * rc) * t, z1 + top_w * math.sin(PI * t)))
    pts.append((cx - xh, z1 - rc)); pts.append((cx - xh, z0 + rc))
    return pts


@item('dept_bed_chocolate_wardrobe')
def chocolate_wardrobe(kb):
    """Armario de Chocolate con Flores: a warm chocolate armoire - two doors with curvy raised panel mouldings,
    carved golden flowers and leaf sprays, gold baluster pulls and hinges, a scrolled arched crown with volutes and a
    carved flower, and a scalloped base on bun feet."""
    W, D = 1.1, 0.58
    wd = wood('#A65E36'); wl = wood('#BA7044'); wdd = wood('#8E4C2B')
    fy = (D - 0.04) / 2
    for sx in (-1, 1):
        for sy in (-1, 1):
            ell(kb, (sx * 0.49, sy * 0.22, 0.065), (0.065, 0.065, 0.065), 'M_Wood', wd, segs=10, rings=5)
        ell(kb, (sx * 0.5, 0.26, 0.04), (0.05, 0.05, 0.04), 'M_Wood', wl, segs=8)
    kb.rbox((0, 0, 0.21), (W - 0.04, D - 0.04, 0.16), 'M_Wood', wd, r=0.02, segs=2)
    poly = [(-0.42, fy - 0.03, 0.13)]
    for k in range(11):
        t = k / 10
        poly.append((0.42 - 0.84 * t, fy - 0.03, 0.13 - 0.05 * math.sin(PI * t)))
    kb.prism(poly, (0, 0.035, 0), 'M_Wood', wd)
    tube(kb, [(-0.42 + 0.084 * k, fy + 0.008, 0.13 - 0.05 * math.sin(PI * k / 10)) for k in range(11)], 0.012, 'M_Wood', wl, sides=6)
    rflower(kb, 0, fy + 0.006, 0.2, 0.05)
    for s in (-1, 1):
        spray(kb, s * 0.035, fy + 0.004, 0.2, s, L=0.075, n=3, ang0=-0.25, step=0.3)
    kb.rbox((0, 0, 0.315), (W + 0.03, D + 0.03, 0.05), 'M_Wood', wl, r=0.02, segs=2)
    kb.rbox((0, -0.01, 1.06), (W - 0.06, D - 0.06, 1.44), 'M_Wood', wd, r=0.02, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.06), fy - 0.01, 1.06), (0.07, 0.03, 1.44), 'M_Wood', wl, r=0.012, segs=1)
        for z in (0.62, 1.52):
            kb.rbox((sx * (W / 2 - 0.035), fy + 0.008, z), (0.018, 0.02, 0.075), G, GOLD, r=0.006, segs=1)
    dy = fy + 0.0125
    for sx in (-1, 1):
        cx = sx * 0.217
        kb.rbox((cx, fy, 1.05), (0.425, 0.025, 1.36), 'M_Wood', shade(wd, 0.02), r=0.012, segs=1)
        kb.rbox((cx, fy + 0.008, 1.24), (0.29, 0.02, 0.48), 'M_Wood', wdd, r=0.01, segs=1)
        kb.rbox((cx, fy + 0.008, 0.6), (0.29, 0.02, 0.33), 'M_Wood', wdd, r=0.01, segs=1)
        loop(kb, wave_loop(cx, 0.15, 1.0, 1.5, 0.05, top_w=-0.035, bot_w=0.05), dy + 0.006, 0.017, wl, 'M_Wood', it=1)
        loop(kb, wave_loop(cx, 0.15, 0.42, 0.78, 0.05, top_w=0.05, bot_w=0.02), dy + 0.006, 0.017, wl, 'M_Wood', it=1)
        # carved gold leaf spray above the upper panel, flower spray between the panels
        for k in range(5):
            a = PI / 2 + (k - 2) * 0.42
            rleaf(kb, cx, dy + 0.012, 1.575, a, 0.095 - 0.012 * abs(k - 2), 0.04)
        rflower(kb, cx - sx * 0.02, dy + 0.014, 0.88, 0.058)
        spray(kb, cx - sx * 0.06, dy + 0.012, 0.88, -sx, L=0.075, n=2, ang0=0.0, step=0.45)
        spray(kb, cx + sx * 0.03, dy + 0.012, 0.88, sx, L=0.085, n=3, ang0=-0.2, step=0.45)
        # gold baluster pull
        px = sx * 0.05
        ell(kb, (px, dy + 0.03, 0.97), (0.016, 0.016, 0.055), G, GOLD, segs=8)
        dot(kb, (px, dy + 0.03, 1.03), 0.016); dot(kb, (px, dy + 0.03, 0.91), 0.016)
        kb.rod((px, dy, 1.03), (px, dy + 0.03, 1.03), 0.007, G, GOLD); kb.rod((px, dy, 0.91), (px, dy + 0.03, 0.91), 0.007, G, GOLD)
    # top and cornice
    kb.rbox((0, 0, 1.8), (W + 0.02, D + 0.0, 0.05), 'M_Wood', wl, r=0.015, segs=1)
    kb.rbox((0, 0, 1.86), (W + 0.12, D + 0.06, 0.07), 'M_Wood', wd, r=0.03, segs=2)
    kb.rod((-(W + 0.1) / 2, (D + 0.06) / 2 - 0.01, 1.86), ((W + 0.1) / 2, (D + 0.06) / 2 - 0.01, 1.86), 0.03, 'M_Wood', wl, n=10)
    # the arched crown
    cy = 0.2
    poly = [(-0.46, cy, 1.89), (0.46, cy, 1.89)]
    for k in range(13):
        x = 0.46 - 0.92 * k / 12
        poly.append((x, cy, 1.96 + 0.15 * math.cos(PI / 2 * x / 0.46)))
    kb.prism(poly, (0, 0.06, 0), 'M_Wood', wd, r=0.012, segs=1)
    tube(kb, [(0.48 - 0.96 * k / 14, cy + 0.04, 1.965 + 0.15 * math.cos(PI / 2 * min(1, abs(0.48 - 0.96 * k / 14) / 0.46))) for k in range(15)],
         0.028, 'M_Wood', wl, sides=8)
    for sx in (-1, 1):
        wing = [(sx * 0.62, 1.91), (sx * 0.56, 1.93), (sx * 0.46, 1.965), (sx * 0.35, 2.03)]
        wing += spiral(sx * 0.22, 2.07, 0.06, 1.1, PI if sx > 0 else 0.0, -sx, 12, 0.7)[0:]
        relief(kb, [(x, z) for x, z in wing], cy + 0.07, 0.028, wl, 'M_Wood', sides=8, bead=False)
        dot(kb, (sx * 0.22, cy + 0.1, 2.07), 0.025, 'M_Wood', wl)
    rflower(kb, 0, cy + 0.075, 1.99, 0.058)
    for s in (-1, 1):
        spray(kb, s * 0.05, cy + 0.07, 1.98, s, L=0.085, n=4, ang0=-0.3, step=0.22)
    return dict(use='wardrobe')


@item('dept_bed_blue_ornate_chest')
def blue_ornate_chest(kb):
    """Cofre azul ornamentado con detalles dorados: a slate-blue blanket chest with a padded-looking lid, gold trim
    bands, three raised front panels each carved with a golden pineapple among scrolls and leaves, a gold keyhole
    hasp in the middle, gold drop handles on the ends and shaped bracket feet edged in gold."""
    W, D = 1.0, 0.46
    blue = col('#5F80A6'); blue_l = col('#6A8DB5'); blue_d = shade(blue, -0.07)
    for sx in (-1, 1):
        x = sx * 0.39
        poly = [(x - 0.09, -0.19, 0.105), (x + 0.09, -0.19, 0.105), (x + 0.065, -0.19, 0.0), (x - 0.065, -0.19, 0.0)]
        kb.prism(poly, (0, 0.38, 0), 'M_Paint', blue_d, r=0.008, segs=1)
        relief(kb, [(x - 0.09, 0.1), (x - 0.068, 0.012), (x + 0.068, 0.012), (x + 0.09, 0.1)], 0.193, 0.006, bead=False, smooth=0)
    kb.rbox((0, 0, 0.1125), (W + 0.03, D + 0.03, 0.025), G, GOLD, r=0.008, segs=1)
    kb.rbox((0, 0, 0.28), (W, D, 0.31), 'M_Paint', blue, r=0.02, segs=2)
    kb.rbox((0, 0, 0.45), (W + 0.04, D + 0.04, 0.03), G, GOLD, r=0.01, segs=1)
    kb.rbox((0, 0, 0.485), (W + 0.0, D + 0.0, 0.05), 'M_Paint', shade(blue, 0.04), r=0.024, segs=2)
    fy = D / 2
    for k, px in enumerate((-0.32, 0.0, 0.32)):
        kb.rbox((px, fy + 0.006, 0.28), (0.29, 0.012, 0.26), 'M_Paint', blue_d, r=0.006, segs=1)
        kb.rbox((px, fy + 0.012, 0.28), (0.262, 0.01, 0.232), 'M_Paint', blue_l, r=0.006, segs=1)
        y = fy + 0.017
        # pineapple with a diamond lattice
        ell(kb, (px, y + 0.004, 0.235), (0.044, 0.022, 0.058), G, GOLD, segs=10, rings=5)
        for j in (-1, 0, 1):
            for z in (0.215, 0.24, 0.265):
                if j == 0 or z == 0.24:
                    dot(kb, (px + j * 0.02, y + 0.022, z), 0.007, G, GOLD_D)
        crown = [(PI / 2 - 0.45, 0.06), (PI / 2 + 0.45, 0.06), (PI / 2 - 0.95, 0.055), (PI / 2 + 0.95, 0.055)]
        if k != 1:
            crown += [(PI / 2, 0.085)]
        for a, Lf in crown:
            rleaf(kb, px, y, 0.29, a, Lf, 0.024)
        for s_ in (-1, 1):
            # big lower scroll curling up, upper scroll curling down, and leaves
            relief(kb, [(px + s_ * 0.03, 0.19), (px + s_ * 0.075, 0.185)] + spiral(px + s_ * 0.1, 0.22, 0.038, 1.0, -PI / 2, s_, 10, 0.7), y, 0.009)
            relief(kb, [(px + s_ * 0.03, 0.3), (px + s_ * 0.07, 0.345)] + spiral(px + s_ * 0.095, 0.322, 0.03, 1.0, PI / 2 + s_ * 0.4, -s_, 10, 0.7), y, 0.008)
            rleaf(kb, px + s_ * 0.035, y, 0.26, PI / 2 + s_ * (-1.0), 0.06, 0.022)
            rleaf(kb, px + s_ * 0.05, y, 0.17, PI / 2 - s_ * 1.9, 0.05, 0.02)
            rleaf(kb, px + s_ * 0.06, y, 0.355, PI / 2 - s_ * 0.6, 0.045, 0.018)
        if k == 1:      # keyhole hasp
            kb.rbox((0, fy + 0.03, 0.425), (0.035, 0.014, 0.04), G, GOLD, r=0.006, segs=1)
            ell(kb, (0, fy + 0.03, 0.375), (0.036, 0.016, 0.036), G, GOLD, segs=12, rings=5)
            ell(kb, (0, fy + 0.046, 0.381), (0.008, 0.004, 0.008), 'M_Paint', BLACK, segs=6)
            kb.rbox((0, fy + 0.046, 0.366), (0.008, 0.004, 0.018), 'M_Paint', BLACK, r=0.002, segs=1)
    for sx in (-1, 1):
        xo = sx * W / 2; x2 = sx * (W / 2 + 0.045)
        P = chaikin([(xo, -0.07, 0.37), (x2, -0.07, 0.33), (x2, -0.06, 0.28), (x2, 0.06, 0.28), (x2, 0.07, 0.33), (xo, 0.07, 0.37)], 2)
        tube(kb, P, 0.011, G, GOLD, sides=8)
        for yy in (-0.07, 0.07):
            ell(kb, (xo + sx * 0.008, yy, 0.37), (0.012, 0.02, 0.02), G, GOLD, segs=8)
    return dict(surfaceTop=0.51, surfaceRect=[-0.46, -0.2, 0.46, 0.2])


@item('dept_bed_ivory_nightstand')
def ivory_nightstand(kb):
    """Mesita de Noche Marfil con Volutas Doradas: a carved ivory two-drawer nightstand - a moulded top, drawer
    fronts with raised scroll-cornered frames and gold bow handles, scroll corbels with gold crescents on the front
    corners, a carved flower apron and curvy scroll-footed legs."""
    iv = col('#F3E4C6'); iv_l = shade(iv, 0.04); iv_d = shade(iv, -0.06)
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg_cabriole(kb, sx * 0.245, sy * 0.165, 0.24, 0.038, 'M_Paint', iv, out=(sx, sy), sides=8)
    for sx in (-1, 1):
        relief(kb, spiral(sx * 0.27, 0.075, 0.03, 1.1, PI / 2, -sx, 10, 0.7), 0.205, 0.012, iv_l, 'M_Paint', bead=True)
    kb.rbox((0, 0, 0.405), (0.54, 0.4, 0.37), 'M_Paint', iv, r=0.015, segs=1)
    poly = [(-0.21, 0.18, 0.221)]
    for k in range(11):
        t = k / 10
        poly.append((0.21 - 0.42 * t, 0.18, 0.221 - 0.05 * math.sin(PI * t)))
    kb.prism(poly, (0, 0.022, 0), 'M_Paint', iv)
    rflower(kb, 0, 0.205, 0.2, 0.042, iv_l, GOLD, pm='M_Paint', cm=G)
    for s in (-1, 1):
        relief(kb, [(s * 0.035, 0.19), (s * 0.08, 0.2)] + spiral(s * 0.11, 0.19, 0.022, 1.0, PI / 2, -s, 9, 0.7), 0.203, 0.008, iv_l, 'M_Paint')
        spray(kb, s * 0.03, 0.204, 0.205, s, iv_l, 'M_Paint', L=0.05, n=2, ang0=0.3, step=0.5)
    # front corner corbels with scrolls and gold crescents
    for sx in (-1, 1):
        x = sx * 0.255
        kb.rbox((x, 0.19, 0.41), (0.06, 0.04, 0.37), 'M_Paint', iv, r=0.015, segs=1)
        relief(kb, spiral(x, 0.52, 0.03, 1.1, PI / 2, sx, 10, 0.7), 0.215, 0.011, iv_l, 'M_Paint')
        relief(kb, [(x, 0.47), (x + sx * 0.01, 0.42), (x, 0.36)], 0.212, 0.012, iv_l, 'M_Paint', bead=False)
        relief(kb, [(x - 0.028, 0.5), (x - 0.01, 0.487), (x + 0.01, 0.487), (x + 0.028, 0.5)], 0.224, 0.007, GOLD, G, bead=False)
        relief(kb, spiral(x, 0.29, 0.026, 1.0, -PI / 2, -sx, 9, 0.7), 0.214, 0.01, iv_l, 'M_Paint')
    kb.rbox((0, 0.0, 0.6), (0.6, 0.44, 0.022), 'M_Paint', iv_d, r=0.008, segs=1)
    kb.rbox((0, 0.0, 0.618), (0.63, 0.46, 0.03), 'M_Paint', iv, r=0.012, segs=2)
    kb.rbox((0, 0.0, 0.645), (0.645, 0.475, 0.03), 'M_Paint', iv_l, r=0.014, segs=2)
    for zc in (0.3, 0.485):
        kb.rbox((0, 0.205, zc), (0.4, 0.02, 0.165), 'M_Paint', iv_l, r=0.008, segs=1)
        y = 0.217
        loop(kb, [(-0.13, zc - 0.05), (0.13, zc - 0.05), (0.13, zc + 0.05), (-0.13, zc + 0.05)], y, 0.006, iv, 'M_Paint')
        for s in (-1, 1):
            relief(kb, [(s * 0.13, zc + 0.05), (s * 0.15, zc + 0.03)] + spiral(s * 0.148, zc + 0.0, 0.025, 1.0, PI / 2, -s, 8, 0.7), y, 0.008, iv, 'M_Paint')
            dot(kb, (s * 0.06, y + 0.012, zc + 0.005), 0.011)
        P = chaikin([(-0.06, y + 0.012, zc + 0.005), (-0.03, y + 0.022, zc - 0.006), (0.03, y + 0.022, zc - 0.006), (0.06, y + 0.012, zc + 0.005)], 2)
        tube(kb, P, 0.008, G, GOLD, sides=6)
    d = recentre(kb)
    return dict(surfaceTop=0.66 + d.z, surfaceRect=[-0.28, -0.2, 0.28, 0.2])


# ====================================================================== tables
@item('dept_bed_sage_vintage_desk')
def sage_vintage_desk(kb):
    """Escritorio vintage verde salvia y dorado: a sage writing desk with a caramel top, two drawers in each side
    pedestal with gold knobs, a curved centre drawer carved with a gold flower, curvy cabriole legs, and on top a
    cream book rack with three books, a gold desk lamp, a pencil cup, a leather pad and a trailing pothos."""
    rng = random.Random(4)
    sage = col('#ABB682'); sage_d = shade(sage, -0.07); top = wood('#B96D40')
    W, D, H = 1.22, 0.58, 0.76
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg_cabriole(kb, sx * 0.54, sy * 0.22, 0.44, 0.036, 'M_Paint', sage, out=(sx, sy), sides=8)
    kb.rbox((0, -0.005, 0.657), (1.16, 0.53, 0.1), 'M_Paint', sage, r=0.012, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * 0.42, -0.005, 0.53), (0.33, 0.53, 0.18), 'M_Paint', sage, r=0.012, segs=1)
        poly = [(sx * 0.42 - 0.16, 0.255, 0.442)]
        for k in range(9):
            t = k / 8
            poly.append((sx * 0.42 + 0.16 - 0.32 * t, 0.255, 0.442 - 0.03 * math.sin(PI * t)))
        kb.prism(poly, (0, 0.02, 0), 'M_Paint', sage)
        for zc in (0.65, 0.525):
            kb.rbox((sx * 0.42, 0.27, zc), (0.28, 0.02, 0.105), 'M_Paint', shade(sage, 0.03), r=0.01, segs=1)
            kb.rbox((sx * 0.42, 0.276, zc), (0.25, 0.012, 0.08), 'M_Paint', sage_d, r=0.008, segs=1)
            ell(kb, (sx * 0.42, 0.29, zc), (0.022, 0.018, 0.022), G, GOLD, segs=10, rings=5)
    kb.rbox((0, 0.27, 0.665), (0.5, 0.02, 0.075), 'M_Paint', shade(sage, 0.03), r=0.01, segs=1)
    poly = [(-0.25, 0.262, 0.63)]
    for k in range(11):
        t = k / 10
        poly.append((0.25 - 0.5 * t, 0.262, 0.63 - 0.035 * math.sin(PI * t)))
    kb.prism(poly, (0, 0.016, 0), 'M_Paint', shade(sage, 0.03))
    rflower(kb, 0, 0.285, 0.655, 0.04, GOLD, GOLD_D)
    for s in (-1, 1):
        spray(kb, s * 0.035, 0.283, 0.652, s, col('#F1D9B5'), 'M_Paint', L=0.05, n=2, ang0=-0.2, step=0.45)
    kb.rbox((0, 0, H - 0.026), (W, D, 0.04), 'M_Wood', top, r=0.016, segs=2)
    kb.rbox((0, 0, H - 0.05), (W - 0.03, D - 0.02, 0.02), 'M_Wood', shade(top, -0.06), r=0.008, segs=1)
    z0 = H - 0.006
    # book rack with three books (viewer's left = +x)
    bx, by = 0.42, -0.1
    kb.rbox((bx, by, z0 + 0.012), (0.3, 0.13, 0.024), 'M_Paint', col('#F3E2C7'), r=0.008, segs=1)
    for s in (-1, 1):
        kb.rbox((bx + s * 0.13, by, z0 + 0.07), (0.03, 0.11, 0.12), 'M_Paint', col('#F3E2C7'), r=0.012, segs=2)
    for k, (c, hh) in enumerate((('#5D7D9B', 0.21), ('#8A4F36', 0.215), ('#BC7244', 0.205))):
        x = bx + 0.075 - k * 0.055
        kb.rbox((x, by, z0 + 0.024 + hh / 2), (0.048, 0.15, hh), 'M_Paper', col(c), r=0.006, segs=1)
        kb.rbox((x, by + 0.076, z0 + 0.024 + hh * 0.7), (0.05, 0.004, 0.01), 'M_Paper', col('#E8C77E'), r=0.001, segs=1)
    # gold desk lamp
    lx, ly = 0.21, -0.14
    kb.rcyl((lx, ly, z0), 0.06, 0.02, G, GOLD, n=16)
    kb.rcyl((lx, ly, z0 + 0.02), 0.025, 0.02, G, GOLD, n=10)
    tube(kb, chaikin([(lx, ly, z0 + 0.04), (lx, ly, z0 + 0.2), (lx - 0.01, ly + 0.01, z0 + 0.3), (lx - 0.06, ly + 0.03, z0 + 0.38)], 1), 0.012, G, GOLD, sides=8)
    dot(kb, (lx, ly, z0 + 0.2), 0.02); dot(kb, (lx - 0.01, ly + 0.01, z0 + 0.3), 0.017)
    sc = Vector((lx - 0.13, ly + 0.07, z0 + 0.36))
    with kb.at(toylib.look_matrix((0.45, -0.25, 0.85), sc)):
        lathe(kb, [(0.0, 0.1), (0.035, 0.088), (0.07, 0.06), (0.095, 0.03), (0.105, 0.0)], 'M_Paint', col('#F3DDBB'), segs=16)
        lathe(kb, [(0.1, 0.0), (0.07, 0.055), (0.035, 0.083), (0.003, 0.095), (0.003, 0.0)], 'M_LampGlow', GLOW, segs=16)
        kb.sphere((0, 0, 0.03), 0.032, 'M_LampGlow', col('#FFF6E0'), subdiv=1)
    # pencil cup
    kb.rcyl((0.07, -0.05, z0), 0.042, 0.11, 'M_Ceramic', col('#F3E2C7'), n=14)
    for k, (dx, c) in enumerate(((-0.015, '#E9B84A'), (0.0, '#5B6670'), (0.017, '#E9B84A'))):
        a = (0.07 + dx, -0.05, z0 + 0.05); b = (0.07 + dx * 2.2, -0.05 + dx * 0.4, z0 + 0.17)
        kb.rod(a, b, 0.006, 'M_Paint', col(c), n=6)
        kb.rod(b, tuple(Vector(b) + (Vector(b) - Vector(a)).normalized() * 0.018), 0.004, 'M_Paint', col('#2E2A28'), n=5)
    # leather desk pad
    kb.rbox((-0.07, 0.07, z0 + 0.005), (0.4, 0.2, 0.01), 'M_Paint', col('#B8673C'), r=0.004, segs=1)
    # trailing pothos on the right end (viewer's right = -x)
    pothos(kb, (-0.42, -0.08, z0), rng, n_up=16, pot_r=0.085, pot_h=0.11, ls=1.75,
           vines=[[(-0.48, -0.06, z0 + 0.08), (-0.56, 0.05, z0 + 0.03), (-0.6, 0.2, z0 + 0.005), (-0.62, 0.27, z0 - 0.06), (-0.615, 0.3, z0 - 0.17)]])
    d = recentre(kb)
    return dict(surfaceTop=H, surfaceRect=[-0.3 + d.x, -0.2 + d.y, 0.3 + d.x, 0.22 + d.y])


@item('dept_bed_rococo_vanity')
def rococo_vanity(kb):
    """Tocador Rococó Rosa con Espejo Ornado: a blush-pink rococo vanity with cream and gold trim - two pedestal
    doors carved with gold rose sprays, a centre drawer with a gold rosette, turned legs with gold cuffs; a tall
    curvy pink mirror frame with a gold scroll crest and a rose medallion; roses in a cream vase, a perfume bottle on
    a gold tray, a jewellery box and an atomiser on top, and a round tufted pink stool on cream cabriole legs."""
    rng = random.Random(9)
    pink = col('#F2AEA4'); pink_l = col('#F6C3B8'); cream = col('#F5E2C6'); W, D = 1.1, 0.48
    # turned legs with gold cuffs and feet
    for sx in (-1, 1):
        for sy in (-1, 1):
            c = (sx * 0.49, sy * 0.19, 0)
            lathe(kb, [(0, 0), (0, 0.022), (0.01, 0.027), (0.042, 0.024), (0.046, 0)], G, GOLD, segs=8, c=c)
            lathe(kb, [(0.042, 0), (0.042, 0.022), (0.08, 0.026), (0.15, 0.033), (0.19, 0.028), (0.205, 0.023), (0.22, 0.03),
                       (0.262, 0.034), (0.29, 0.03), (0.29, 0)], 'M_Paint', pink, segs=8, c=c)
            ring(kb, (c[0], c[1], 0.21), 0.026, 0.007, G, GOLD, n=10, sides=4)
    # pedestals
    fy = D / 2
    for sx in (-1, 1):
        x = sx * 0.37
        kb.rbox((x, 0, 0.305), (0.38, D + 0.02, 0.04), 'M_Paint', cream, r=0.015, segs=1)
        kb.rbox((x, 0, 0.5), (0.34, D, 0.36), 'M_Paint', pink, r=0.015, segs=1)
        kb.rbox((x, fy + 0.006, 0.495), (0.3, 0.014, 0.31), 'M_Paint', pink_l, r=0.008, segs=1)
        loop(kb, [(x - 0.13, 0.36), (x + 0.13, 0.36), (x + 0.13, 0.63), (x - 0.13, 0.63)], fy + 0.014, 0.005, GOLD, G)
        ox = x + sx * 0.055                     # the carved spray on the outer half
        relief(kb, [(ox, 0.39), (ox, 0.6)], fy + 0.016, 0.005, bead=False, smooth=0)
        rflower(kb, ox, fy + 0.02, 0.585, 0.034, GOLD, GOLD_D)
        rflower(kb, ox, fy + 0.02, 0.415, 0.03, GOLD, GOLD_D)
        for z in (0.46, 0.53):
            rleaf(kb, ox, fy + 0.016, z, PI / 2 - 0.9, 0.035, 0.016); rleaf(kb, ox, fy + 0.016, z, PI / 2 + 0.9, 0.035, 0.016)
        ell(kb, (x - sx * 0.08, fy + 0.03, 0.5), (0.02, 0.016, 0.02), G, GOLD, segs=10, rings=5)
    # centre drawer
    kb.rbox((0, 0.0, 0.645), (0.42, D - 0.02, 0.09), 'M_Paint', pink, r=0.01, segs=1)
    kb.rbox((0, fy - 0.0, 0.648), (0.38, 0.014, 0.07), 'M_Paint', pink_l, r=0.006, segs=1)
    tube(kb, [(-0.21 + 0.042 * k, fy + 0.0, 0.602 - 0.02 * math.sin(PI * k / 10)) for k in range(11)], 0.01, 'M_Paint', cream, sides=6)
    rflower(kb, 0, fy + 0.012, 0.65, 0.03, GOLD, GOLD_D)
    for s in (-1, 1):
        spray(kb, s * 0.025, fy + 0.01, 0.648, s, L=0.045, n=2, ang0=-0.25, step=0.45)
    # the top, with a gold edge and a cream band
    kb.rbox((0, 0, 0.695), (W + 0.03, D + 0.03, 0.03), 'M_Paint', cream, r=0.012, segs=1)
    kb.rbox((0, 0, 0.725), (W + 0.06, D + 0.05, 0.035), 'M_Paint', pink, r=0.016, segs=2)
    kb.rod((-(W + 0.05) / 2, (D + 0.05) / 2 + 0.001, 0.71), ((W + 0.05) / 2, (D + 0.05) / 2 + 0.001, 0.71), 0.005, G, GOLD, n=6)
    zt = 0.7425
    # the mirror
    my = -0.17
    kb.rbox((0, my, zt + 0.025), (0.66, 0.08, 0.05), 'M_Paint', pink, r=0.015, segs=1)
    half = [(0.0, 0.8), (0.27, 0.8), (0.33, 0.85), (0.345, 0.97), (0.33, 1.12), (0.345, 1.27), (0.32, 1.39), (0.24, 1.45), (0.13, 1.47), (0.05, 1.51), (0.0, 1.53)]
    half = [(x, 0.8 + (z - 0.8) * 1.28) for x, z in half]
    outline = half + [(-x, z) for x, z in reversed(half[1:-1])]
    out = chaikin(outline, 2, closed=True)
    cz = 1.27
    inner = [(x * 0.9, cz + (z - cz) * 0.92) for x, z in out]
    loop(kb, outline, my, 0.042, pink, 'M_Paint', sides=6)
    loop(kb, [(x * 0.9, cz + (z - cz) * 0.92) for x, z in outline], my + 0.02, 0.012, cream, 'M_Paint', sides=4)
    kb.face([(x, my + 0.005, z) for x, z in inner[::-1]], 'M_Mirror', col('#DDE3EA'), out=(0, 1, 0))
    kb.face([(x * 1.02, my - 0.02, cz + (z - cz) * 1.0) for x, z in out], 'M_Paint', shade(pink, -0.05), out=(0, -1, 0))
    # crest: gold scrolls round a pink rose medallion, scrolls at the shoulders
    ell(kb, (0, my + 0.02, 1.780), (0.05, 0.02, 0.062), 'M_Paint', pink_l, segs=12, rings=5)
    ring(kb, (0, my + 0.025, 1.780), (0.052, 0.064), 0.008, G, GOLD, n=16, plane='xz', sides=5)
    rflower(kb, 0, my + 0.04, 1.780, 0.03, col('#E98E92'), col('#D9737A'), pm='M_Paint', cm='M_Paint')
    for s in (-1, 1):
        relief(kb, [(s * 0.04, 1.740), (s * 0.1, 1.720)] + spiral(s * 0.12, 1.755, 0.035, 1.1, -PI / 2, s, 10, 0.7), my + 0.035, 0.009)
        relief(kb, [(s * 0.05, 1.820), (s * 0.08, 1.840)] + spiral(s * 0.08, 1.810, 0.022, 1.0, PI / 2, -s, 9, 0.7), my + 0.03, 0.007)
        relief(kb, spiral(s * 0.31, 1.620, 0.035, 1.1, 0.0 if s > 0 else PI, s, 10, 0.7), my + 0.04, 0.009)
        rleaf(kb, s * 0.17, my + 0.04, 1.710, PI / 2 - s * 1.2, 0.05, 0.02)
    dot(kb, (0, my + 0.03, 1.855), 0.014)
    # roses in a cream vase (viewer's left = +x)
    vx, vy = 0.42, -0.06
    lathe(kb, [(0, 0), (0, 0.035), (0.02, 0.042), (0.06, 0.05), (0.1, 0.04), (0.12, 0.028), (0.135, 0.038), (0.14, 0.03), (0.13, 0)],
          'M_Ceramic', col('#F5E8D4'), segs=12, c=(vx, vy, zt))
    for k in range(8):
        a = 2 * PI * k / 8 + rng.uniform(-0.2, 0.2)
        d = Vector((math.cos(a), math.sin(a), 0.4)).normalized()
        leaf(kb, (vx, vy, zt + 0.17), tuple(d), 0.1, 0.045, shade(LEAF, rng.uniform(-0.08, 0.05)), curl=0.2)
    for (dx, dy, dz, r, c) in ((0.04, 0.0, 0.29, 0.048, '#F3A2A6'), (-0.045, 0.02, 0.26, 0.044, '#F3A2A6'), (0.0, 0.01, 0.33, 0.04, '#F6B5B4'),
                               (0.09, 0.02, 0.24, 0.03, '#F7E9CF'), (-0.09, -0.01, 0.22, 0.03, '#F7E9CF'), (0.02, 0.05, 0.22, 0.028, '#F7E9CF'),
                               (-0.02, -0.04, 0.35, 0.026, '#F7E9CF')):
        p = (vx + dx, vy + dy, zt + dz)
        kb.rod((vx, vy, zt + 0.12), p, 0.004, 'M_LeafBlob', LEAF_D, n=4)
        ell(kb, p, (r, r, r * 0.85), 'M_Paint', col(c), segs=8, rings=4)
        ell(kb, (p[0], p[1] + r * 0.2, p[2] + r * 0.45), (r * 0.6, r * 0.6, r * 0.45), 'M_Paint', shade(col(c), -0.06), segs=8)
    # perfume bottle on a gold tray
    tx = 0.25
    lathe(kb, [(0, 0), (0, 0.075), (0.006, 0.08), (0.016, 0.082), (0.016, 0.07), (0.008, 0.0)], G, GOLD, segs=16, c=(tx, -0.04, zt))
    ring(kb, (tx, -0.04, zt + 0.019), 0.066, 0.006, 'M_Ceramic', col('#FBF4EA'), n=16, sides=4)
    lathe(kb, [(0, 0), (0, 0.03), (0.035, 0.045), (0.065, 0.035), (0.08, 0.012), (0.085, 0)], 'M_Ceramic', col('#F2B7BB'), segs=8, c=(tx, -0.04, zt + 0.008))
    kb.rcyl((tx, -0.04, zt + 0.088), 0.014, 0.018, G, GOLD, n=10)
    kb.sphere((tx, -0.04, zt + 0.125), 0.024, 'M_GlassClear', col('#F4F0F4'), subdiv=1)
    # jewellery box and atomiser (viewer's right = -x)
    jx = -0.29
    kb.rbox((jx, -0.04, zt + 0.035), (0.17, 0.12, 0.07), 'M_Paint', pink_l, r=0.02, segs=2)
    kb.rbox((jx, -0.04, zt + 0.073), (0.18, 0.13, 0.012), G, GOLD, r=0.005, segs=1)
    kb.rbox((jx, -0.04, zt + 0.095), (0.17, 0.12, 0.035), 'M_Paint', pink_l, r=0.016, segs=2)
    dot(kb, (jx, -0.04, zt + 0.122), 0.012)
    rflower(kb, jx, 0.022, zt + 0.04, 0.022, GOLD, GOLD_D)
    ax = -0.44
    lathe(kb, [(0, 0), (0, 0.035), (0.04, 0.045), (0.085, 0.035), (0.1, 0.01), (0.105, 0)], 'M_Ceramic', col('#E9B8CC'), segs=8, c=(ax, -0.08, zt))
    kb.rcyl((ax, -0.08, zt + 0.1), 0.013, 0.025, G, GOLD, n=10)
    kb.rod((ax, -0.08, zt + 0.118), (ax - 0.05, -0.08, zt + 0.13), 0.005, G, GOLD, n=5)
    ell(kb, (ax - 0.075, -0.08, zt + 0.135), (0.032, 0.025, 0.025), 'M_Paint', col('#F0A8B6'), segs=10, rings=5)
    # the tufted stool in front
    sy0 = 0.42
    for sx in (-1, 1):
        for sy in (-1, 1):
            with kb.at(T(0, 0, 0.022)):
                leg_cabriole(kb, sx * 0.15, sy0 + sy * 0.15, 0.3, 0.024, 'M_Paint', cream, out=(sx, sy), sides=8)
            kb.rcyl((sx * 0.156, sy0 + sy * 0.156, 0.0), 0.024, 0.026, G, GOLD, n=10)
    kb.rcyl((0, sy0, 0.29), 0.205, 0.075, 'M_Paint', cream, n=20)
    rflower(kb, 0, sy0 + 0.207, 0.33, 0.025, GOLD, GOLD_D)
    for s in (-1, 1):
        spray(kb, s * 0.02, sy0 + 0.205, 0.33, s, L=0.04, n=2, ang0=-0.2, step=0.5)
    lathe(kb, [(0.36, 0), (0.36, 0.21), (0.375, 0.222), (0.41, 0.222), (0.445, 0.205), (0.47, 0.16), (0.484, 0.09), (0.49, 0)],
          'M_Upholstery', col('#EFA0A0'), segs=16, c=(0, sy0, 0))
    for k in range(7):
        a = 2 * PI * k / 7
        dot(kb, (math.cos(a) * 0.13, sy0 + math.sin(a) * 0.13, 0.476), 0.01, 'M_Upholstery', col('#D9878A'))
    dot(kb, (0, sy0, 0.492), 0.01, 'M_Upholstery', col('#D9878A'))
    d = recentre(kb)
    return dict(surfaceTop=zt, surfaceRect=[-0.18 + d.x, -0.1 + d.y, 0.18 + d.x, 0.2 + d.y])


@item('dept_bed_round_mirror_vanity')
def round_mirror_vanity(kb):
    """Tocador encantador con espejo dorado: a modern blush-and-walnut vanity - a desk with two drawers on slim
    tapered walnut legs with gold caps, a stepped-down two-drawer cabinet at its right end, a round gold mirror on a
    gold stand, a ribbed lidded jar, a pothos on two books, and a padded blush stool."""
    rng = random.Random(5)
    blush = col('#EBC7AC'); walnut = wood('#5E3B2A'); H = 0.76
    def gleg(x, y, z1, rb=0.02, rt=0.027, cap=0.05, splay=(0.0, 0.0)):
        tleg(kb, (x + splay[0], y + splay[1], cap), (x, y, z1), rb, rt, 'M_Wood', walnut, n=10)
        tleg(kb, (x + splay[0] * 1.08, y + splay[1] * 1.08, 0.0), (x + splay[0], y + splay[1], cap), 0.018, 0.02, G, GOLD, n=10)
    # desk (viewer's left = +x)
    dx0, dx1 = -0.3, 0.75
    dc = (dx0 + dx1) / 2; dw = dx1 - dx0
    for sy in (-1, 1):
        gleg(dx1 - 0.08, sy * 0.15, 0.62, splay=(0.03, sy * 0.02))
    kb.rbox((dc, 0, 0.675), (dw - 0.02, 0.43, 0.12), 'M_Paint', blush, r=0.025, segs=2)
    for k in range(2):
        x = dx1 - 0.02 - (k + 0.5) * (dw - 0.04) / 2
        kb.rbox((x, 0.216, 0.675), ((dw - 0.04) / 2 - 0.008, 0.006, 0.106), 'M_Paint', shade(blush, 0.03), r=0.01, segs=1)
    kb.rbox((dc, 0, H - 0.015), (dw, 0.46, 0.03), 'M_Wood', walnut, r=0.012, segs=1)
    # the stepped cabinet (viewer's right = -x)
    cx0, cx1 = -0.75, -0.06
    cc = (cx0 + cx1) / 2; cw = cx1 - cx0
    for sx in (cx0 + 0.07, cx1 - 0.06):
        for sy in (-1, 1):
            gleg(sx, sy * 0.16, 0.1, rb=0.018, rt=0.024, cap=0.04)
    kb.rbox((cc, 0, 0.345), (cw, 0.43, 0.49), 'M_Paint', walnut, r=0.012, segs=1)
    for zc in (0.215, 0.46):
        kb.rbox((cc, 0.214, zc), (cw - 0.01, 0.01, 0.235), 'M_Paint', blush, r=0.03, segs=2)
    kb.rbox((cc, 0, 0.6), (cw + 0.02, 0.45, 0.025), 'M_Wood', walnut, r=0.01, segs=1)
    # round gold mirror on its stand
    mx, my, mr = 0.2, -0.1, 0.25
    mz = H + 0.03 + mr
    kb.rbox((mx, my, H + 0.01), (0.3, 0.09, 0.02), G, GOLD, r=0.006, segs=1)
    kb.rbox((mx, my, H + 0.027), (0.22, 0.05, 0.016), G, GOLD, r=0.005, segs=1)
    torus(kb, (mx, my, mz), mr, 0.018, G, GOLD, nu=36, nv=8, plane='xz')
    circ = [(mx + math.cos(2 * PI * k / 32) * (mr - 0.01), mz + math.sin(2 * PI * k / 32) * (mr - 0.01)) for k in range(32)]
    kb.face([(x, my + 0.002, z) for x, z in circ], 'M_Mirror', col('#DDE3EA'), out=(0, 1, 0))
    kb.face([(x, my - 0.006, z) for x, z in circ], G, GOLD_D, out=(0, -1, 0))
    # ribbed lidded jar
    jx = -0.12
    lathe(kb, [(0, 0), (0, 0.04), (0.01, 0.048), (0.05, 0.05), (0.065, 0.045), (0.065, 0)], 'M_Ceramic', col('#F1D5BC'), segs=16, c=(jx, -0.05, H))
    for k in range(10):
        a = 2 * PI * k / 10
        kb.rod((jx + math.cos(a) * 0.049, -0.05 + math.sin(a) * 0.049, H + 0.008), (jx + math.cos(a) * 0.049, -0.05 + math.sin(a) * 0.049, H + 0.058), 0.004, 'M_Ceramic', col('#E8C6A8'), n=4)
    lathe(kb, [(0.065, 0), (0.065, 0.05), (0.075, 0.046), (0.083, 0.02), (0.085, 0)], 'M_Ceramic', col('#F1D5BC'), segs=16, c=(jx, -0.05, H))
    dot(kb, (jx, -0.05, H + 0.092), 0.01)
    # pothos on two green books on the cabinet
    px, py, z0 = -0.47, -0.05, 0.6125
    kb.rbox((px, py, z0 + 0.016), (0.2, 0.15, 0.032), 'M_Paper', col('#9DA65E'), r=0.004, segs=1)
    kb.rbox((px + 0.004, py, z0 + 0.044), (0.19, 0.14, 0.024), 'M_Paper', col('#B5BC74'), r=0.004, segs=1)
    kb.rbox((px + 0.01, py + 0.005, z0 + 0.044), (0.185, 0.13, 0.016), 'M_Paper', col('#F5EEDC'), r=0.002, segs=1)
    pothos(kb, (px, py, z0 + 0.056), rng, leafc=col('#9CC43C'), n_up=13, pot_r=0.07, pot_h=0.1, potc=col('#F2D6BC'), ls=1.4,
           vines=[[(-0.53, -0.02, z0 + 0.13), (-0.6, 0.08, z0 + 0.09), (-0.62, 0.2, z0 + 0.03), (-0.63, 0.24, z0 - 0.05), (-0.63, 0.245, z0 - 0.15)]])
    # padded stool
    sx0, sy0 = 0.28, 0.42
    for i in (-1, 1):
        for j in (-1, 1):
            gleg(sx0 + i * 0.19, sy0 + j * 0.12, 0.36, rb=0.017, rt=0.022, cap=0.04)
    kb.rbox((sx0, sy0, 0.36), (0.44, 0.3, 0.04), 'M_Wood', walnut, r=0.01, segs=1)
    soft(kb, (sx0, sy0, 0.42), (0.25, 0.18, 0.06), 'M_Upholstery', col('#F1DCCB'), 4.0, 3.0)
    d = recentre(kb)
    return dict(surfaceTop=H, surfaceRect=[0.0 + d.x, -0.12 + d.y, 0.7 + d.x, 0.18 + d.y])
