"""Stitching room items, part A (design folder Stitching Room): appliances, decor, lighting, two seats."""
import math, random
from dept_items.common import *


# ================================================================== local helpers
def recentre(kb):
    """Floor / any items: move the finished mesh so the footprint is centred on the origin and the lowest point is z=0."""
    vs = kb.bm.verts
    xs = [v.co.x for v in vs]; ys = [v.co.y for v in vs]; zs = [v.co.z for v in vs]
    d = Vector((-(min(xs) + max(xs)) / 2, -(min(ys) + max(ys)) / 2, -min(zs)))
    for v in vs:
        v.co += d
    return d


def mirror_x(kb):
    """The references are modelled with image-right = +x, but a viewer in front of a +Y face has +x on their LEFT:
    mirror the finished mesh (x -> -x, faces flipped) and un-mirror the textured faces' U so pictures still read."""
    tx = {i for i, m in enumerate(kb.mats) if m.startswith('TX_')}
    for v in kb.bm.verts:
        v.co.x = -v.co.x
    for f in kb.bm.faces:
        f.normal_flip()
        if f.material_index in tx:
            for l in f.loops:
                l[kb.uv].uv.x = 1 - l[kb.uv].uv.x


def rrect(hw, hh, r, n=3, c=(0.0, 0.0)):
    """Rounded rectangle outline (counter-clockwise) of half size hw x hh, corner radius r, centred at c."""
    r = min(r, hw * 0.999, hh * 0.999)
    out = []
    for (sx, sy, a0) in ((1, 1, 0.0), (-1, 1, math.pi / 2), (-1, -1, math.pi), (1, -1, 1.5 * math.pi)):
        cx, cy = c[0] + sx * (hw - r), c[1] + sy * (hh - r)
        for k in range(n + 1):
            a = a0 + (math.pi / 2) * k / n
            out.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    return out


def sect(c, a1, a2, h1, h2, n=12, p=4.0):
    """Superellipse cross-section ring around c in the plane of axes a1, a2 (half sizes h1, h2)."""
    c, a1, a2 = Vector(c), Vector(a1), Vector(a2)
    pts = []
    for k in range(n):
        t = 2 * math.pi * k / n
        ct, st = math.cos(t), math.sin(t)
        x = h1 * math.copysign(abs(ct) ** (2 / p), ct)
        y = h2 * math.copysign(abs(st) ** (2 / p), st)
        pts.append(c + a1 * x + a2 * y)
    return pts


def _finish(kb, bm, mats, colr, caps, colfn=None, recalc=True):
    for f in caps:
        f.smooth = False
        for e in f.edges:
            e.smooth = False
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    kb.merge(bm, mats, colr, None, keep=True, colfn=colfn)


def loft(kb, rings, mat, colr, caps=(True, True), colfn=None):
    """Skin a list of rings (same point count) into a tube, optionally capped flat."""
    bm = bmesh.new()
    R = [[bm.verts.new(Vector(p)) for p in r] for r in rings]
    n = len(R[0])
    for i in range(len(R) - 1):
        for j in range(n):
            f = bm.faces.new([R[i][j], R[i][(j + 1) % n], R[i + 1][(j + 1) % n], R[i + 1][j]])
            f.smooth = True
    cf = []
    cen = [sum((v.co for v in r), Vector()) / len(r) for r in R]
    if caps[0]:
        cf.append((bm.faces.new(R[0]), cen[0] - cen[1]))
    if caps[1]:
        cf.append((bm.faces.new(R[-1]), cen[-1] - cen[-2]))
    for f in bm.faces:
        f.smooth = f.smooth
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f, want in cf:
        f.normal_update()
        if f.normal.dot(want) < 0:
            f.normal_flip()
    _finish(kb, bm, mat, colr, [f for f, _ in cf], colfn, recalc=False)


def sweep_prof(kb, path, axis, prof, mat, colr, closed=False, centre=None, colfn=None):
    """Sweep a 2D profile [(a, b), ...] along a path lying in a plane: a runs along the in-plane normal (outwards
    from `centre`), b along `axis` (the plane's normal).  Frames, arches, tub-chair shells, runners."""
    P = [Vector(p) for p in path]; A = Vector(axis).normalized(); n = len(P)
    N = []
    for i in range(n):
        if closed:
            t = P[(i + 1) % n] - P[i - 1]
        else:
            t = P[min(i + 1, n - 1)] - P[max(i - 1, 0)]
        N.append(t.cross(A).normalized())
    if centre is not None:
        c = Vector(centre)
        if sum(N[i].dot(P[i] - c) for i in range(n)) < 0:
            N = [-x for x in N]
    rings = [[P[i] + N[i] * a + A * b for (a, b) in prof] for i in range(n)]
    if closed:
        rings.append(rings[0])
        bm = bmesh.new()
        R = [[bm.verts.new(p) for p in r] for r in rings[:-1]]
        R.append(R[0])
        m = len(prof)
        for i in range(n):
            for j in range(m):
                f = bm.faces.new([R[i][j], R[i][(j + 1) % m], R[i + 1][(j + 1) % m], R[i + 1][j]])
                f.smooth = True
        _finish(kb, bm, mat, colr, [], colfn)
    else:
        loft(kb, rings, mat, colr, colfn=colfn)


def disc_picture(kb, c, r, y, tex, n=32):
    """A round textured disc facing +Y (embroidery in a hoop): the texture's inscribed circle, upright, not mirrored."""
    m = tex_mat(tex)
    pts, uvs = [], []
    for k in range(n):
        a = -2 * math.pi * k / n
        dx, dz = math.cos(a) * r, math.sin(a) * r
        pts.append((c[0] + dx, y, c[1] + dz))
        uvs.append((0.5 - dx / (2 * r), 0.5 + dz / (2 * r)))
    return kb.face(pts, m, (1, 1, 1, 1), uvs=uvs, out=(0, 1, 0))


def poly_picture(kb, outline, y, tex, box=None):
    """A textured flat polygon (convex outline [(x, z), ...] counter-clockwise) facing +Y, planar UVs over box."""
    m = tex_mat(tex)
    xs = [p[0] for p in outline]; zs = [p[1] for p in outline]
    x0, x1, z0, z1 = box or (min(xs), max(xs), min(zs), max(zs))
    pts = [(x, y, z) for x, z in reversed(outline)]
    uvs = [((x1 - x) / (x1 - x0), (z - z0) / (z1 - z0)) for x, z in reversed(outline)]
    return kb.face(pts, m, (1, 1, 1, 1), uvs=uvs)


def torus_c(kb, c, R, r, mat, colr, nu=24, nv=8, plane='xy', colfn=None, Rfn=None):
    """Torus with an optional per-vertex colour function (striped coil rope, yarn)."""
    def P(u, v):
        RR = Rfn(u) if Rfn else R
        x = (RR + r * math.cos(v)) * math.cos(u); y = (RR + r * math.cos(v)) * math.sin(u); z = r * math.sin(v)
        if plane == 'xz':
            x, y, z = x, z, y
        return (c[0] + x, c[1] + y, c[2] + z)
    bm = bmesh.new()
    vs = [[bm.verts.new(P(2 * math.pi * i / nu, 2 * math.pi * j / nv)) for j in range(nv)] for i in range(nu)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new([vs[i][j], vs[(i + 1) % nu][j], vs[(i + 1) % nu][(j + 1) % nv], vs[i][(j + 1) % nv]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, True, colfn)


def pillow(kb, c, w, h, d, mat, colr, tilt=0.0):
    """A squarish throw pillow standing up, leaning back by tilt, thinner towards its seams."""
    def deform(p):
        x, y, z = p
        ex, ez = abs(x) / (w / 2), abs(z) / (h / 2)
        k = 1 - 0.5 * (max(ex, ez) ** 3)
        return (x, y * max(0.3, k), z)
    with kb.at(T(c) @ Rx(-tilt)):
        soft(kb, (0, 0, 0), (w / 2, d / 2, h / 2), mat, colr, 4.5, 4.5, deform)


def yarn_ball(kb, c, r, colr, rng, segs=12, rings=7):
    """A ball of yarn: a low sphere whose vertex colours carry wound strands."""
    ax = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.3, 1))).normalized()
    ax2 = ax.cross(Vector((0.3, 0.2, 1))).normalized()
    cc = Vector(c)

    def colfn(co, n):
        d = (Vector(co) - cc)
        a = math.atan2(d.dot(ax2), d.dot(ax))
        b = d.dot(ax.cross(ax2)) / r
        k = 0.5 + 0.5 * math.sin(a * 9 + b * 4)
        return shade(colr, -0.12 * k + 0.04)
    prof = [(-r, 0)] + [(-r * math.cos(math.pi * k / rings), r * math.sin(math.pi * k / rings)) for k in range(1, rings)] + [(r, 0)]
    lathe(kb, prof, 'M_Upholstery', colr, segs=segs, c=(c[0], c[1], c[2]), colfn=colfn)


# ================================================================== appliances
@item('dept_sew_sewing_machine')
def sewing_machine(kb):
    """Maquina de coser con flores y tela.png: a cream portable machine on a sage base, sage handwheel, two dials, a
    coral spool on top, painted blue flower and a floral fabric remnant draped over the front-left of the bed."""
    s = 0.00043
    X = lambda px: (px - 790) * s
    Z = lambda pz: (915 - pz) * s
    cream = col('#F6DFB9'); cream_l = col('#FAE8C8'); sage = col('#A2AC8B'); steel = col('#C9C0AE'); gold = col('#C8A866')

    def B(px0, px1, pz0, pz1, y0, y1, mat, c, r):
        kb.rbox(((X(px0) + X(px1)) / 2, (y0 + y1) / 2, (Z(pz0) + Z(pz1)) / 2),
                (X(px1) - X(px0), y1 - y0, Z(pz0) - Z(pz1)), mat, c, r=r, segs=2)
    # feet + sage base + cream bed
    for fx in (365, 1110):
        for fy in (-0.07, 0.07):
            kb.rcyl((X(fx), fy, 0), 0.016, 0.012, 'M_Paint', col('#E2CFAB'), n=10)
    B(330, 1228, 825, 893, -0.10, 0.10, 'M_Paint', sage, 0.012)
    B(340, 1222, 640, 830, -0.093, 0.093, 'M_Paint', cream, 0.03)
    B(500, 925, 590, 650, -0.065, 0.088, 'M_Paint', cream_l, 0.014)                 # free-arm platform
    kb.rbox((X(552), 0.04, Z(590) + 0.002), (0.034, 0.05, 0.006), 'M_Metal', gold, r=0.002)   # needle plates
    kb.rbox((X(598), 0.04, Z(590) + 0.002), (0.034, 0.05, 0.006), 'M_Metal', steel, r=0.002)
    kb.rbox((X(867), 0.093, Z(800)), (0.016, 0.006, 0.010), 'M_Paint', col('#8A7458'), r=0.002)   # little slot
    # column, arm and head
    B(935, 1222, 140, 650, -0.075, 0.075, 'M_Paint', cream, 0.04)
    B(350, 1222, 140, 335, -0.07, 0.07, 'M_Paint', cream, 0.04)
    B(350, 515, 140, 485, -0.075, 0.075, 'M_Paint', cream, 0.035)
    for (fx, fz) in ((935, 335), (515, 335)):                                       # soft inner fillets
        with kb.at(T((X(fx), 0, Z(fz))) @ Ry(math.pi / 4)):
            kb.rbox((0, 0, 0), (0.045, 0.13, 0.045), 'M_Paint', cream, r=0.015)
    B(476, 494, 170, 455, 0.068, 0.0775, 'M_Metal', col('#B9893F'), 0.004)              # take-up slot
    bulb(kb, (X(478), 0.035, Z(486)), 0.012)
    # needle bar + presser foot
    kb.rcyl((X(478), 0.035, Z(600)), 0.0055, Z(485) - Z(600), 'M_Metal', steel, n=8)
    kb.rbox((X(478), 0.04, Z(600)), (0.032, 0.034, 0.008), 'M_Metal', gold, r=0.003)
    kb.rcyl((X(478), 0.035, Z(560)), 0.009, 0.012, 'M_Metal', gold, n=8)
    # top: bobbin winder, carry handle, spool pin + coral spool, small pin
    kb.rcyl((X(515), 0, Z(140)), 0.007, 0.018, 'M_Metal', steel, n=8)
    kb.rcyl((X(515), 0, Z(140) + 0.018), 0.017, 0.009, 'M_Metal', steel, n=14)
    kb.rbox((X(640), -0.01, Z(140) + 0.005), (0.032, 0.022, 0.012), 'M_Metal', steel, r=0.005)
    sx, sz = X(1032), Z(140)
    kb.rcyl((sx, 0, sz), 0.026, 0.006, 'M_Paint', cream_l, n=16)
    kb.rcyl((sx, 0, sz + 0.006), 0.021, 0.046, 'M_Upholstery', col('#EC8676'), n=16)
    kb.rcyl((sx, 0, sz + 0.052), 0.023, 0.006, 'M_Paint', cream_l, n=16)
    kb.rcyl((sx, 0, sz + 0.058), 0.010, 0.004, 'M_Metal', gold, n=10)
    kb.rcyl((X(1133), 0.0, sz), 0.0075, 0.026, 'M_Paint', cream_l, n=8)
    # handwheel on the right side
    kb.rcyl((X(1222) - 0.005, 0, Z(338)), 0.050, 0.032, 'M_Paint', sage, n=20, axis='x')
    kb.rcyl((X(1222) + 0.026, 0, Z(338)), 0.030, 0.008, 'M_Paint', shade(sage, -0.08), n=16, axis='x')
    # dials with tick marks
    for (dx, dz, r) in ((1100, 380, 0.034), (1112, 537, 0.024)):
        c = (X(dx), 0.075, Z(dz))
        kb.rcyl(c, r, 0.014, 'M_Paint', cream_l, n=18, axis='y')
        kb.rcyl((c[0], c[1] + 0.014, c[2]), r * 0.7, 0.004, 'M_Paint', shade(cream_l, -0.03), n=16, axis='y')
        for k in range(8):
            a = 2 * math.pi * k / 8
            kb.fbox((c[0] + math.cos(a) * r * 0.8, c[1] + 0.0145, c[2] + math.sin(a) * r * 0.8), (0.003, 0.002, 0.003),
                    'M_Paint', col('#BCA27C'))
    for bx in (1060, 1160):
        kb.sphere((X(bx), 0.092, Z(625)), 0.007, 'M_Metal', steel, subdiv=1, scale=(1, 0.6, 1))
    # head controls
    kb.rbox((X(466), 0.084, Z(280)), (0.013, 0.008, 0.040), 'M_Metal', steel, r=0.005)
    kb.rbox((X(626), 0.072, Z(252)), (0.030, 0.008, 0.013), 'M_Metal', steel, r=0.005)
    for (bx, bz) in ((545, 298), (553, 392)):
        kb.sphere((X(bx), 0.082, Z(bz)), 0.0065, 'M_Metal', steel, subdiv=1, scale=(1, 0.6, 1))
    # painted flower spray on the arm front
    fy = 0.071
    tube(kb, [(X(935), fy, Z(245)), (X(1000), fy, Z(240)), (X(1060), fy, Z(240)), (X(1120), fy, Z(232)), (X(1160), fy, Z(228))],
         0.002, 'M_Paint', col('#8E9E62'), sides=4, caps=False)
    for (lx, lz, a) in ((950, 245, 0.3), (985, 232, -0.4), (1000, 250, 0.5), (1125, 222, 0.5), (1145, 240, -0.3)):
        with kb.at(T((X(lx), fy, Z(lz))) @ Ry(a)):
            kb.sphere((0, 0, 0), 0.011, 'M_Paint', col('#8FA567'), subdiv=1, scale=(1, 0.3, 0.45))
    flower(kb, (X(1060), fy + 0.002, Z(240)), 0.024, col('#8DB1CC'), col('#E7B85A'), normal=(0, 1, 0))
    # floral fabric remnant draped over the front-left of the bed (textured both ways round on the front)
    ztop = Z(640) + 0.004
    path = [(-0.04, ztop), (0.03, ztop + 0.002), (0.075, ztop), (0.094, ztop - 0.012), (0.101, ztop - 0.04),
            (0.104, 0.07), (0.108, 0.045), (0.113, 0.025), (0.12, 0.008), (0.138, 0.003), (0.16, 0.006)]
    xs = [-0.25 + 0.145 * k / 8 for k in range(9)]
    L = [0.0]
    for a, b in zip(path[:-1], path[1:]):
        L.append(L[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    G = []
    for i, (py, pz) in enumerate(path):
        row = []
        hang = min(1.0, max(0.0, (ztop - pz) / 0.08))
        for x in xs:
            wave = 0.008 * math.sin((x + 0.23) * 95) * hang
            droop = max(0.0, -0.188 - x) * 2.2 * (1 - hang) if pz > ztop - 0.02 else 0.0
            row.append((x, py + wave, pz - droop))
        G.append(row)
    tm = tex_mat('T_DeptItem_sew_machine_fabric')
    back = col('#F1DEC0')
    for i in range(len(G) - 1):
        for j in range(len(xs) - 1):
            q = [G[i][j], G[i][j + 1], G[i + 1][j + 1], G[i + 1][j]]
            u = lambda jj: 1 - (xs[jj] - xs[0]) / (xs[-1] - xs[0])
            v = lambda ii: 1 - L[ii] / L[-1]
            kb.face(q, tm, (1, 1, 1, 1), uvs=[(u(j), v(i)), (u(j + 1), v(i)), (u(j + 1), v(i + 1)), (u(j), v(i + 1))], smooth=True)
            kb.face(list(reversed(q)), 'M_Upholstery', back, smooth=True)
    mirror_x(kb)
    recentre(kb)
    return dict(use='sewing')


@item('dept_sew_steam_iron')
def steam_iron(kb):
    """Plancha de vapor en soporte acoplable.png: a slate-blue and cream steam iron standing on its heel in a cream dock,
    a cream braided cord coiled beside it under a blue strap, with its plug."""
    s = 0.00034
    cream = col('#EFE2CC'); dock = col('#E9D9C1'); blue = col('#5E7494'); tank = col('#7489A8'); steel = col('#D2C8B8')
    # dock: tray, front lip, cradle wall
    kb.rbox((-0.008, 0, 0.0135), (0.222, 0.13, 0.027), 'M_Paint', dock, r=0.011)
    kb.rbox((-0.104, 0, 0.026), (0.026, 0.13, 0.052), 'M_Paint', dock, r=0.011)
    kb.rbox((0.117, 0, 0.046), (0.032, 0.13, 0.092), 'M_Paint', dock, r=0.013)
    # the iron, in its own frame: local x = height above the sole (u), local z = heel -> nose (v), local y = width
    L = 0.262
    hw = lambda v: max(0.004, 0.056 * max(0.0, 1 - max(0.0, (v - 0.3 * L) / (0.7 * L)) ** 1.8) ** 0.6)
    hb = lambda v: 0.017 + 0.092 * (1 - v / L) ** 0.85
    ht = lambda v: 0.012 + 0.152 * (1 - v / L) ** 0.95
    vs = [L * (k / 13) ** 0.85 for k in range(14)]
    with kb.at(T((0.099, 0, 0.027)) @ Rz(math.pi)):
        loft(kb, [sect((0.0055, 0, v), (1, 0, 0), (0, 1, 0), 0.0055, hw(v), 12, 6) for v in vs], 'M_Metal', steel)
        loft(kb, [sect(((0.011 + hb(v)) / 2, 0, v), (1, 0, 0), (0, 1, 0), (hb(v) - 0.011) / 2, hw(v) - 0.003, 14, 3.4)
                  for v in vs], 'M_Paint', cream)
        tv = [0.02 + (0.68 * L - 0.02) * k / 7 for k in range(8)]
        loft(kb, [sect(((hb(v) - 0.008 + ht(v)) / 2, 0, v), (1, 0, 0), (0, 1, 0), (ht(v) - hb(v) + 0.008) / 2, 0.042, 12, 3.0)
                  for v in tv], 'M_Paint', tank)
        # heel: cream plate + blue rear block, then the arched handle up to the nose
        kb.rbox((0.075, 0, 0.018), (0.12, 0.104, 0.036), 'M_Paint', cream, r=0.014)
        kb.rbox((0.152, 0, 0.042), (0.06, 0.06, 0.06), 'M_Paint', blue, r=0.02)
        hp = [(0.15, 0.03), (0.175, 0.06), (0.184, 0.095), (0.178, 0.13), (0.158, 0.165), (0.128, 0.197), (0.093, 0.222),
              (0.058, 0.24), (0.03, 0.25)]
        with kb.at(S(1, 1.7, 1)):
            tube(kb, [(u, 0, v) for u, v in hp], 0.0145, 'M_Paint', blue, sides=10)
        for (u, v, a) in ((0.165, 0.158, -0.75), (0.124, 0.2, -1.0)):
            with kb.at(T((u + 0.012, 0, v)) @ Ry(a)):
                kb.rbox((0, 0, 0), (0.014, 0.034, 0.03), 'M_Paint', col('#E8DCC8'), r=0.007)
        # temperature dial on the tank
        dv = 0.115; du = ht(dv)
        kb.rcyl((du - 0.004, 0, dv), 0.027, 0.006, 'M_Paint', shade(blue, -0.1), n=16, axis='x')
        kb.rcyl((du + 0.002, 0, dv), 0.024, 0.02, 'M_Paint', col('#F1E5D1'), n=18, axis='x')
        # painted flower on the visible side (local -y = world +y)
        sy = -(hw(0.11) - 0.004)
        tube(kb, [(0.022, sy, 0.085), (0.026, sy, 0.11), (0.03, sy, 0.135), (0.036, sy, 0.16)], 0.0018, 'M_Paint',
             col('#86A05C'), sides=4, caps=False)
        for (u, v, a) in ((0.02, 0.095, 0.5), (0.036, 0.13, -0.5), (0.028, 0.15, 0.6), (0.04, 0.165, -0.2)):
            with kb.at(T((u, sy, v)) @ Rx(0) @ Ry(a)):
                kb.sphere((0, 0, 0), 0.009, 'M_Paint', col('#8AA663'), subdiv=1, scale=(0.45, 0.3, 1))
        flower(kb, (0.024, sy - 0.002, 0.1), 0.02, col('#7F98BE'), col('#E7C46A'), normal=(0, -1, 0))
    # coiled cord beside the cradle, blue strap, plug
    rope = col('#EDE2CB')
    for (dx, dy, rz, sc) in ((-0.004, -0.018, 0.08, 1.0), (0.004, 0.0, -0.05, 0.95), (0.0, 0.018, 0.02, 1.02)):
        with kb.at(T((0.152 + dx, dy, 0.152)) @ Ry(rz)):
            ring(kb, (0, 0, 0), (0.017 * sc, 0.078 * sc), 0.0055, 'M_Upholstery', rope, n=18, plane='xz', sides=6)
    kb.rbox((0.15, 0.0, 0.15), (0.056, 0.064, 0.024), 'M_Upholstery', col('#6F86A6'), r=0.009)
    kb.rcyl((0.15, 0.032, 0.15), 0.008, 0.004, 'M_Paint', col('#E9DCC6'), n=10, axis='y')
    tube(kb, [(0.158, 0.012, 0.075), (0.163, 0.02, 0.05), (0.165, 0.024, 0.04)], 0.005, 'M_Upholstery', rope, sides=6)
    kb.rbox((0.165, 0.024, 0.027), (0.02, 0.018, 0.026), 'M_Paint', col('#E9DCC6'), r=0.006)
    for px in (-0.005, 0.005):
        kb.rod((0.165 + px, 0.024, 0.014), (0.165 + px, 0.024, 0.0), 0.0018, 'M_Metal', GOLD, n=6)
    mirror_x(kb)
    recentre(kb)
    return {}


@item('dept_sew_ironing_board')
def ironing_board(kb):
    """Tabla de planchar floral plegada.png: an ironing board folded flat and stood upright, leaning back a little:
    blue-and-white floral cover on the front, grey metal board behind, cream X legs with blue caps, an iron rest."""
    s = 0.00105
    X = lambda px: (px - 482) * s
    Z = lambda pz: (1490 - pz) * s
    hw, zb, zt, zn = 0.168, Z(1188), Z(180), 1.06
    out = []
    for k in range(4):                                   # rounded bottom corners
        a = math.pi + (math.pi / 2) * k / 3
        out.append((-hw + 0.05 + math.cos(a) * 0.05, zb + 0.05 + math.sin(a) * 0.05))
    for k in range(4):
        a = 1.5 * math.pi + (math.pi / 2) * k / 3
        out.append((hw - 0.05 + math.cos(a) * 0.05, zb + 0.05 + math.sin(a) * 0.05))
    for k in range(15):                                  # elliptical nose
        a = math.pi * k / 14
        out.append((hw * math.cos(a), zn + (zt - zn) * math.sin(a) ** 0.9))
    blue = col('#5D7394'); leg = col('#ECD9C3'); grey = col('#6F6E78')
    with kb.at(Rx(0.07)):
        kb.prism([(x, 0.0, z) for x, z in out], (0, 0.042, 0), 'M_Upholstery', col('#F3E7D4'), r=0.014, segs=2)
        poly_picture(kb, [(x * 0.955, zb + 0.008 + (z - zb) * 0.985) for x, z in out], 0.0425, 'T_DeptItem_sew_board_floral')
        kb.prism([(x * 1.02, -0.016, zb - 0.01 + (z - zb) * 1.012) for x, z in out], (0, 0.016, 0), 'M_PaintedMetal', grey,
                 r=0.006, segs=1)
        # X legs behind the board, crossbars, the stem with its cap
        la = ((X(375), -0.032, Z(65)), (X(645), -0.032, 0.018))
        lb = ((X(655), -0.052, Z(40)), (X(380), -0.052, 0.018))
        for a, b in (la, lb):
            kb.rod(a, b, 0.012, 'M_PaintedMetal', leg, n=8)
            for e, d in ((a, Vector(a) - Vector(b)), (b, Vector(b) - Vector(a))):
                d = d.normalized()
                kb.rod(tuple(Vector(e) - d * 0.01), tuple(Vector(e) + d * 0.02), 0.016, 'M_Paint', blue, n=10)
                kb.sphere(tuple(Vector(e) + d * 0.02), 0.016, 'M_Paint', blue, subdiv=1)

        def at_z(seg, z):
            a, b = Vector(seg[0]), Vector(seg[1])
            return tuple(a.lerp(b, (a.z - z) / (a.z - b.z)))
        for z in (Z(148), Z(1442)):
            kb.rod(at_z(la, z), at_z(lb, z), 0.011, 'M_PaintedMetal', leg, n=8)
        kb.rod((X(540), -0.02, zt - 0.1), (X(540), -0.02, Z(62)), 0.016, 'M_PaintedMetal', col('#5F6573'), n=8)
        kb.sphere((X(540), -0.02, Z(62)), 0.017, 'M_Paint', blue, subdiv=1, scale=(1, 1, 0.8))
        # iron rest at the bottom end
        rx, rz = X(482), Z(1215)
        tube(kb, [(rx - 0.075, 0.03, zb + 0.06), (rx - 0.075, 0.03, rz - 0.13), (rx + 0.075, 0.03, rz - 0.13),
                  (rx + 0.075, 0.03, zb + 0.06)], 0.009, 'M_PaintedMetal', leg, sides=8)
        kb.rbox((rx, 0.05, rz - 0.01), (0.125, 0.02, 0.24), 'M_Paint', col('#F1E2CF'), r=0.016)
        for k in range(4):
            kb.rbox((rx, 0.06, rz + 0.04 - k * 0.035), (0.075, 0.006, 0.012), 'M_Paint', col('#D9C6AE'), r=0.004)
    mirror_x(kb)
    recentre(kb)
    return {}


# ================================================================== decor
@item('dept_sew_embroidery_hoops')
def embroidery_hoops(kb):
    """Aros de bordado con koala y aves.png: three wooden embroidery hoops hung overlapping on the wall - a koala in a
    flowering gum (back), a superb fairy-wren (left) and a kookaburra (front right) - each with its brass screw clamp."""
    s = 0.00041
    X = lambda px: (px - 645) * s
    Z = lambda pz: 1.5 + (575 - pz) * s
    wood_l = wood('#DE9A52'); wood_o = wood('#D4893F')
    hoops = [(689, 368, 276, 'T_DeptItem_sew_hoop_koala', 110),
             (372, 725, 272, 'T_DeptItem_sew_hoop_wren', 104),
             (913, 803, 280, 'T_DeptItem_sew_hoop_kookaburra', 90)]
    for layer, (cx, cy, cr, tex, ang) in enumerate(hoops):
        x, z, r = X(cx), Z(cy), cr * s
        y0 = layer * 0.021
        kb.rcyl((x, y0, z), r + 0.004, 0.004, 'M_Canvas', col('#EDE3D1'), n=28, axis='y')          # backing
        disc_picture(kb, (x, z), r + 0.002, y0 + 0.010, tex, n=36)
        with kb.at(T((x, y0 + 0.0105, z)) @ S(1, 1.45, 1)):
            torus(kb, (0, 0, 0), r + 0.0045, 0.0046, 'M_Wood', wood_l, nu=40, nv=6, plane='xz')
            torus(kb, (0, 0, 0), r + 0.0118, 0.0046, 'M_Wood', wood_o, nu=40, nv=6, plane='xz')
        # brass screw clamp on top of the outer hoop
        a = math.radians(ang)
        ux, uz = math.cos(a), math.sin(a)
        rr = r + 0.0165
        bx, bz = x + ux * rr, z + uz * rr
        with kb.at(T((bx, y0 + 0.0105, bz)) @ Ry(-(a - math.pi / 2))):
            for sx in (-0.007, 0.007):
                kb.rbox((sx, 0, 0.004), (0.006, 0.014, 0.018), 'M_Metal', BRASS, r=0.002)
            kb.rcyl((-0.028, 0, 0.013), 0.0048, 0.056, 'M_Metal', GOLD, n=10, axis='x')
            kb.rcyl((-0.03, 0, 0.013), 0.0068, 0.009, 'M_Metal', GOLD_D, n=10, axis='x')
            kb.rcyl((0.022, 0, 0.013), 0.0068, 0.009, 'M_Metal', GOLD_D, n=10, axis='x')
    mirror_x(kb)
    return {}


@item('dept_sew_floral_cross_stitch')
def floral_cross_stitch(kb):
    """Bordado floral en tonos pastel.png: a square cross-stitch of pink wild roses on a pale blue pattern in a single
    deep, rounded cream frame, hung on the wall."""
    a, fw, depth, zc = 0.205, 0.026, 0.046, 1.45
    rc = fw / 2 + 0.003                                    # centre-line corner radius (inner corner nearly square)
    hc = a - fw / 2
    path = []
    for (sx, sz, a0) in ((1, 1, 0.0), (-1, 1, math.pi / 2), (-1, -1, math.pi), (1, -1, 1.5 * math.pi)):
        cx, cz = sx * (hc - rc), sz * (hc - rc)
        for k in range(5):
            t = a0 + (math.pi / 2) * k / 4
            path.append((cx + math.cos(t) * rc, 0, zc + cz + math.sin(t) * rc))
    prof = [(p[0], p[1] + depth / 2) for p in rrect(fw / 2, depth / 2, 0.0065, n=3)]
    sweep_prof(kb, path, (0, 1, 0), prof, 'M_Paint', col('#F1E9DB'), closed=True, centre=(0, 0, zc))
    inner = hc - fw / 2
    kb.rbox((0, 0.008, zc), (2 * inner + 0.01, 0.014, 2 * inner + 0.01), 'M_Canvas', col('#EEE6D8'), r=0.002, segs=1)
    picture(kb, -inner - 0.002, inner + 0.002, zc - inner - 0.002, zc + inner + 0.002, 0.0152, 'T_DeptItem_sew_cross_stitch')
    return {}


@item('dept_sew_yarn_basket')
def yarn_basket(kb):
    """Canasta colorida de hilos y ovillos.png: a coiled rope basket wrapped in bright stripes, holding an orange spool,
    a twine ball, a red ball and hanks of pink, yellow and brown yarn, with yarn balls piled around it."""
    rng = random.Random(7)
    pal = [col(h) for h in ('#2FB3B8', '#D93A3A', '#F07A2A', '#E8C13A', '#2E5E4A', '#E88AA6', '#7A3C7A', '#9AAE3A',
                            '#8E2A3A', '#3A8FC8')]
    wrap = col('#F2E6CC')
    ncoil, rt = 13, 0.0128
    kb.rcyl((0, 0, 0.004), 0.13, 0.012, 'M_Upholstery', col('#B5503A'), n=16)
    for k in range(ncoil):
        t = k / (ncoil - 1)
        R = 0.142 + 0.022 * math.sin(math.pi * min(1, t * 1.1)) - 0.012 * t
        zc = rt + k * 2 * rt * 0.9
        seq = [rng.randrange(len(pal)) for _ in range(6)]
        ph = rng.uniform(0, 2 * math.pi)

        def colfn(co, n, seq=seq, ph=ph):
            a = (math.atan2(co[1], co[0]) + ph) % (2 * math.pi)
            f = a / (2 * math.pi) * 30
            if (f % 5) < 0.9:
                return wrap
            return pal[seq[int(f // 5) % 6]]
        torus_c(kb, (0, 0, zc), R, rt, 'M_Upholstery', wrap, nu=28, nv=5, colfn=colfn)
    top = rt + (ncoil - 1) * 2 * rt * 0.9
    # contents
    yarn_ball(kb, (-0.01, -0.06, top + 0.045), 0.075, col('#D8432E'), rng)
    yarn_ball(kb, (0.06, 0.0, top + 0.035), 0.095, col('#C69457'), rng)
    with kb.at(T((-0.055, 0.03, top - 0.06)) @ toylib.look_matrix((-0.45, 0.25, 1), (0, 0, 0))):
        kb.rcyl((0, 0, 0), 0.055, 0.14, 'M_Upholstery', col('#F37B1D'), n=14)
        kb.rcyl((0, 0, 0.135), 0.025, 0.035, 'M_Wood', wood('#B98552'), n=10)
    for (hx, hy, hz, hc, lean) in ((0.07, -0.08, 0.13, '#E58FAA', 0.25), (0.11, -0.03, 0.12, '#E9B92F', 0.5),
                                   (0.15, -0.07, 0.11, '#7A4A22', 0.6), (0.14, 0.02, 0.08, '#E8BE3A', 0.75)):
        c = col(hc)
        for j in range(3):
            with kb.at(T((hx + j * 0.012, hy + (j - 1) * 0.012, top + hz)) @ Ry(lean + j * 0.08)):
                ring(kb, (0, 0, 0), (0.024, 0.075), 0.0065, 'M_Upholstery', shade(c, -0.05 * j), n=12, plane='xz', sides=5)
    # balls around the basket
    for (x, y, r, h) in ((-0.205, -0.115, 0.08, '#A9C3A6'), (-0.175, -0.12, 0.07, '#F1E4CA'), (-0.265, 0.01, 0.075, '#20B5C4'),
                         (-0.2, 0.13, 0.08, '#8CC43A'), (0.21, -0.1, 0.07, '#61799F'), (0.25, 0.07, 0.08, '#F28A24')):
        z = r if h != '#F1E4CA' else 0.22
        yarn_ball(kb, (x, y, z), r, col(h), rng)
    tube(kb, [(-0.2, 0.2, 0.03), (-0.18, 0.23, 0.008), (-0.12, 0.25, 0.006), (-0.06, 0.24, 0.006), (-0.03, 0.27, 0.006)],
         0.0055, 'M_Upholstery', col('#8CC43A'), sides=5)
    mirror_x(kb)
    recentre(kb)
    return {}


@item('dept_sew_thread_rack')
def thread_rack(kb):
    """Organizador de hilos arcoiris mini.png: a honey-wood rack with two sections of angled pegs holding thread spools
    in rainbow order, cream label strips under each row."""
    W, H, D = 0.26, 0.64, 0.036
    s = 0.000722
    X = lambda px: (px - 512) * s
    Z = lambda pz: (1215 - pz) * s
    fr = wood('#D38C46'); panel = wood('#ECCB9E'); cream = col('#F3E6CF')
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.013), 0, H / 2), (0.026, D, H), 'M_Wood', fr, r=0.006)
    for zc in (0.016, Z(782), H - 0.016):
        kb.rbox((0, 0.002, zc), (W + 0.006, D + 0.004, 0.032), 'M_Wood', fr, r=0.007)
    kb.rbox((0, -D / 2 + 0.005, H / 2), (W - 0.03, 0.008, H - 0.02), 'M_Wood', panel, r=0.002, segs=1)
    rows = [(375, ['#3E2A2C', '#3A2E33', '#4A3236', '#463240', '#6E4A6A']),
            (432, ['#B27AB8', '#C482C0', '#D47EB8', '#E07EB0', '#C779C2', '#E07A9E']),
            (488, ['#E2302C', '#E8352E', '#EE3A2E', '#E33532', '#F0412E', '#E8404A']),
            (545, ['#F28A1E', '#F5A21E', '#F5B51E', '#F2C21E', '#F2CC20', '#EED42A']),
            (600, ['#B49A2A', '#BFC02A', '#A6C82E', '#8EC232', '#7DBE34', '#5AAE3A']),
            (655, ['#3F9A3E', '#2E9A4A', '#38A84A', '#2EA060', '#22A070', '#1E9A78']),
            (712, ['#2AA6C8', '#36B0D6', '#86CCE0', '#6CC4DA', '#52C2D8', '#7ED2E2']),
            (800, ['#F07A78', '#F4804E', '#F4903A', '#F7A43A', '#F59A2E', '#F7B23A']),
            (855, ['#F5A01E', '#F6BC28', '#F6CC2A', '#F2D836', '#F2DC48', '#EEDC5A']),
            (910, ['#EEC81E', '#C8D436', '#B6D44A', '#A6D04A', '#9ACD5A', '#8ECB4E']),
            (965, ['#6E9A3A', '#4E8E3E', '#2E9A4A', '#24A050', '#1E9A40', '#1E8E3A']),
            (1020, ['#2E6EC8', '#2E5EBE', '#3A7AD0', '#2E86D0', '#2E8ED6', '#3A9ADE']),
            (1075, ['#2E64C0', '#5E5EC8', '#B48ADE', '#8E4AC0', '#7A3AB4', '#8A3AA8']),
            (1130, ['#F09AA6', '#F0848E', '#E83E5A', '#D8304A', '#E85878', '#E8608E'])]
    cols = [405, 456, 510, 560, 608, 655]
    pitch = math.radians(58)
    d = Vector((0, math.cos(pitch), math.sin(pitch)))
    L, r = 0.037, 0.0118
    for (pz, cs) in rows:
        zb = Z(pz) - 0.038
        kb.rbox((0, -0.006, zb - 0.004), (W - 0.05, 0.016, 0.006), 'M_Paint', cream, r=0.002, segs=1)
        kb.rod((W / 2 - 0.004, -0.004, zb + 0.004), (W / 2 + 0.006, 0.022, zb + 0.04), 0.0035, 'M_Wood', fr, n=5)
        xs = cols if len(cs) == 6 else [418, 474, 528, 582, 636]
        for px, h in zip(xs, cs):
            base = Vector((X(px), -0.012, zb))
            kb.rod(tuple(base - d * 0.004), tuple(base + d * 0.012), 0.003, 'M_Wood', fr, n=4)
            c = col(h)

            def colfn(co, n, base=base, c=c):
                v = Vector(co) - base
                t = v.dot(d); nd = Vector(n).dot(d)
                if nd > 0.5:
                    rad = (v - d * t).length
                    return col('#7A5A40') if rad < 0.0042 else cream
                if nd < -0.15 and t > 0.02:
                    return cream
                return c
            prof = [(0.0, r), (L - 0.005, r), (L, r * 1.15), (L, 0.004), (L - 0.003, 0.0)]
            with kb.at(T(tuple(base)) @ toylib.look_matrix(d, (0, 0, 0))):
                lathe(kb, prof, 'M_Paint', c, segs=7, colfn=colfn)
    mirror_x(kb)
    recentre(kb)
    return {}


# ================================================================== lighting
@item('dept_sew_led_desk_lamp')
def led_desk_lamp(kb):
    """Lampara LED de escritorio acogedora.png: a champagne-cream desk lamp - round weighted base, a stem bending up to
    an elbow joint, a twin-bar upper arm and a round LED head with a warm glowing face."""
    s = 0.00041
    X = lambda px: (px - 560) * s
    Z = lambda pz: (1240 - pz) * s
    cream = col('#EEE3D4'); trim = col('#C9B497'); joint = col('#E3D3BC')
    bx = X(680)

    def bcol(co, n):
        return trim if co[2] < 0.013 else cream
    lathe(kb, [(0, 0), (0, 0.098), (0.012, 0.1), (0.014, 0.104), (0.034, 0.105), (0.041, 0.1), (0.043, 0.0)], 'M_Paint', cream,
          segs=28, c=(bx, 0, 0), colfn=bcol)
    sx, sy = X(800), -0.02
    kb.rcyl((sx, sy, 0.04), 0.021, 0.022, 'M_Paint', joint, n=14)
    ex, ez = X(805), Z(640)
    stem = [(sx, sy, 0.055), (sx, sy, 0.16), (sx - 0.006, sy, 0.21), (ex - 0.004, sy, ez - 0.02), (ex, sy, ez)]
    tube(kb, stem, 0.0165, 'M_Paint', cream, sides=12)
    kb.rcyl((sx - 0.019, sy, Z(990)), 0.008, 0.012, 'M_Paint', joint, n=10, axis='x')          # switch
    kb.rcyl((ex - 0.024, sy, ez), 0.024, 0.048, 'M_Paint', cream, n=16, axis='x')             # elbow
    for k in (-1, 1):
        kb.rcyl((ex + k * 0.024 - (0.004 if k > 0 else 0), sy, ez), 0.016, 0.004, 'M_Paint', joint, n=14, axis='x')
    hx, hz = X(525), Z(330)
    kb.rod((ex, sy, ez), (hx, sy, hz), 0.013, 'M_Paint', cream, n=10)
    kb.rod((ex - 0.004, sy + 0.0, ez + 0.03), (hx + 0.01, sy, hz + 0.022), 0.0065, 'M_Paint', cream, n=8)
    kb.rcyl((hx - 0.02, sy, hz), 0.02, 0.04, 'M_Paint', cream, n=14, axis='x')
    kb.rcyl((hx + 0.02, sy, hz), 0.013, 0.004, 'M_Paint', joint, n=12, axis='x')
    # round head, tilted up toward the front, glowing face
    nrm = Vector((0.0, 0.34, 0.94)).normalized()
    hc = (X(312), 0.02, Z(248))
    with kb.at(toylib.look_matrix(nrm, hc)):
        lathe(kb, [(-0.012, 0), (-0.012, 0.1), (-0.008, 0.112), (0.004, 0.114), (0.011, 0.108), (0.012, 0.095), (0.006, 0.093),
                   (0.006, 0.0)], 'M_Paint', cream, segs=28)
        kb.rcyl((0, 0, 0.004), 0.093, 0.004, 'M_LampGlow', col('#FFE9BE'), n=28)
    kb.rod((hx - 0.03, sy, hz), (hc[0] + 0.1, hc[1] - 0.01, hc[2] - 0.01), 0.012, 'M_Paint', cream, n=8)
    mirror_x(kb)
    recentre(kb)
    return {}


@item('dept_sew_pink_arch_lamp')
def pink_arch_lamp(kb):
    """Lampara arco rosa de luz calida.png: a soft pink rainbow-arch lamp on two square feet, a warm LED strip glowing
    along its inner face."""
    pink = col('#EFA4A2'); salmon = col('#F2A592'); glow = col('#FFE7BC')
    Rc, Rz_, base_h, leg = 0.19, 0.165, 0.022, 0.035
    zc = base_h + leg
    path = [(-Rc, 0, base_h - 0.004)] + arc_pts((0, 0, zc), (Rc, Rz_), math.pi, 0, 22, 'xz') + [(Rc, 0, base_h - 0.004)]
    path = [path[0], (-Rc, 0, zc - leg * 0.5)] + path[1:-1] + [(Rc, 0, zc - leg * 0.5), path[-1]]
    prof = rrect(0.017, 0.036, 0.009, n=3)
    sweep_prof(kb, path, (0, 1, 0), prof, 'M_Paint', pink, centre=(0, 0, zc))
    gp = [(p[0] - 0.0155, p[1]) for p in rrect(0.004, 0.026, 0.003, n=2)]
    sweep_prof(kb, path[1:-1], (0, 1, 0), gp, 'M_LampGlow', glow, centre=(0, 0, zc))
    for sx in (-1, 1):
        kb.rbox((sx * Rc, 0, base_h / 2), (0.1, 0.11, base_h), 'M_Paint', salmon, r=0.01)
    recentre(kb)
    return {}


@item('dept_sew_pleated_floor_lamp')
def pleated_floor_lamp(kb):
    """Lampara de pie dorada con pantalla plisada.png: a gold round base, a warm wooden stem with gold rings, a gold
    gooseneck arching over to a scalloped pleated cream shade with a glowing bulb."""
    s = 1.55 / 1630
    X = lambda px: (px - 410) * s
    Z = lambda pz: (1660 - pz) * s
    lathe(kb, [(0, 0), (0, 0.14), (0.04, 0.14), (0.05, 0.133), (0.053, 0.11), (0.054, 0.0)], 'M_Metal', GOLD, segs=28)
    kb.rcyl((0, 0, 0.05), 0.024, 0.03, 'M_Metal', GOLD, n=14)
    st = wood('#B5622C')
    kb.rcyl((0, 0, 0.078), 0.02, Z(925) - 0.078, 'M_Wood', st, n=12)
    kb.rcyl((0, 0, Z(925)), 0.024, 0.02, 'M_Metal', GOLD, n=14)
    kb.rcyl((0, 0, Z(905)), 0.02, Z(525) - Z(905), 'M_Wood', st, n=12)
    lathe(kb, [(Z(525), 0.023), (Z(510), 0.023), (Z(495), 0.013), (Z(490), 0.0)], 'M_Metal', GOLD, segs=14)
    neck = [(410, 500), (405, 450), (390, 400), (362, 330), (338, 262), (336, 200), (356, 135), (410, 85), (480, 58), (545, 58),
            (585, 80), (605, 108)]
    tube(kb, [(X(px), 0, Z(pz)) for px, pz in neck], 0.012, 'M_Metal', GOLD, sides=10)
    cx, top = X(607), Z(118)
    kb.sphere((cx, 0, top + 0.005), 0.026, 'M_Metal', GOLD, subdiv=2, scale=(1, 1, 0.7))
    # pleated shade (thin wall, pleated radius, scalloped hem)
    p, segs = 20, 80
    h, r0, r1, t = Z(118) - Z(368), 0.078, 0.175, 0.006
    bm, _ = toylib.lathe([(top - 0.004, r0), (top - h * 0.5, (r0 + r1) / 2), (top - h, r1), (top - h, r1 - t), (top - h * 0.5, (r0 + r1) / 2 - t),
                          (top - 0.004, r0 - t)], segs=segs, axis='Z')
    for v in bm.verts:
        a = math.atan2(v.co.y, v.co.x)
        k = abs(math.cos(p * a / 2))
        rr = math.hypot(v.co.x, v.co.y)
        f = 1 + 0.045 * (k - 0.5) * (rr / r1)
        v.co.x *= f; v.co.y *= f
        if v.co.z < top - h * 0.9:
            v.co.z -= 0.014 * k ** 0.6
    put(kb, bm, 'M_Lampshade', col('#F7EADB'), True, None, T((cx, 0, 0)))
    bulb(kb, (cx, 0, top - h * 0.62), 0.042)
    kb.rcyl((cx, 0, top - h * 0.45), 0.018, h * 0.45, 'M_Metal', GOLD, n=10)
    mirror_x(kb)
    recentre(kb)
    return {}


# ================================================================== seating
@item('dept_sew_floral_bench')
def floral_bench(kb):
    """Banca tapizada con cojines florales.png: a long cream bouclé-cushioned bench on splayed honey-wood legs with end
    rails and a slatted shelf, a cable-knit pillow and an appliqued floral pillow at the left end."""
    W, D, Hs = 1.15, 0.40, 0.46
    wd = wood('#D58C42'); wd_d = wood('#C27A36')
    soft(kb, (0, 0, Hs - 0.065), (W / 2, D / 2, 0.066), 'M_Upholstery', col('#F5DDBB'), 8.0, 3.2)
    ztop = Hs - 0.125
    for sx in (-1, 1):
        for sy in (-1, 1):
            xt, xb = sx * 0.44, sx * 0.51
            ang = math.atan2(xb - xt, ztop)
            with kb.at(T(((xt + xb) / 2, sy * 0.135, ztop / 2)) @ Ry(-ang)):
                kb.rbox((0, 0, 0), (0.058, 0.052, ztop / math.cos(ang) + 0.01), 'M_Wood', wd, r=0.01)
            for zr in (0.205, 0.13):
                xr = sx * (0.44 + 0.07 * (1 - zr / ztop))
                kb.rcyl((xr, sy * 0.164, zr), 0.0085, 0.004, 'M_Metal', BRASS, n=10, axis='y' if sy > 0 else 'y')
        for zr, hgt in ((0.205, 0.042), (0.13, 0.036)):
            xr = sx * (0.44 + 0.07 * (1 - zr / ztop))
            kb.rbox((xr, 0, zr), (0.04, 0.32, hgt), 'M_Wood', wd_d, r=0.008)
    for sy in (-1, 1):
        kb.rbox((0, sy * 0.15, 0.15), (0.92, 0.04, 0.05), 'M_Wood', wd, r=0.01)
    for sy in (-0.085, 0.0, 0.085):
        kb.rbox((0, sy, 0.186), (0.93, 0.07, 0.022), 'M_Wood', wd_d if sy == 0 else wd, r=0.008)
    # cable-knit pillow (back) and floral pillow (front)
    knit = col('#F2DDBC')
    kc, kt, kd = (-0.36, -0.085, Hs + 0.17), 0.2, 0.13
    pillow(kb, kc, 0.40, 0.34, kd, 'M_Upholstery', knit, tilt=kt)
    with kb.at(T(kc) @ Rx(-kt)):
        for cxl in (-0.1, 0.0, 0.1):
            for j in range(7):
                zz = -0.126 + j * 0.042
                ex, ez = abs(cxl) / 0.2, abs(zz) / 0.17
                k = 1 - 0.5 * (max(ex, ez) ** 3)
                with kb.at(T((cxl, kd / 2 * max(0.3, k) * 0.86, zz)) @ Ry(0.65 if j % 2 else -0.65)):
                    kb.sphere((0, 0, 0), 0.026, 'M_Upholstery', shade(knit, 0.04), subdiv=1, scale=(1.0, 0.5, 1.4))
    fc, ft, fd = (-0.1, 0.01, Hs + 0.135), 0.28, 0.11
    pillow(kb, fc, 0.34, 0.27, fd, 'M_Upholstery', col('#EAC08E'), tilt=ft)
    with kb.at(T(fc) @ Rx(-ft)):
        fy = fd / 2 * 0.98
        tube(kb, [(-0.075, fy - 0.01, -0.09), (-0.04, fy, -0.04), (-0.01, fy + 0.002, 0.0), (0.02, fy, 0.045), (0.04, fy - 0.004, 0.07)],
             0.003, 'M_Paint', col('#8D9660'), sides=4, caps=False)
        for (lx, lz, a) in ((-0.06, -0.06, 0.6), (-0.025, -0.06, -0.8), (-0.05, 0.0, 0.9), (0.0, -0.02, -0.7), (0.06, 0.035, -0.6),
                            (0.03, 0.09, 0.4), (0.055, -0.04, 0.4)):
            with kb.at(T((lx, fy, lz)) @ Ry(a)):
                kb.sphere((0, 0, 0), 0.016, 'M_Paint', col('#93A06A'), subdiv=1, scale=(0.5, 0.35, 1))
        flower(kb, (0.025, fy + 0.004, 0.055), 0.04, col('#E06D44'), col('#F2D29A'), normal=(0, 1, 0))
        flower(kb, (-0.035, fy + 0.004, -0.015), 0.034, col('#E06D44'), col('#F2D29A'), normal=(0, 1, 0))
        kb.sphere((0.07, fy, -0.075), 0.013, 'M_Paint', col('#E06D44'), subdiv=1, scale=(1, 0.5, 1.2))
    mirror_x(kb)
    d = recentre(kb)
    return dict(use='seat', seats=[[round(-x + d.x, 3), round(y + d.y, 3), Hs] for x, y in ((0.02, 0.03), (0.36, 0.03))])


@item('dept_sew_cream_tub_chair')
def cream_tub_chair(kb):
    """Silla Tub Crema con Base Oscura.png: a counter-height tub chair - a cream linen horseshoe back and arms over a
    plump seat - on a dark walnut frame with a front footrest and a U-shaped floor runner behind."""
    cream = col('#F3DDBD'); fr = wood('#6B4129')
    Rb, Hs = 0.25, 0.665
    # U-shaped floor runner joining the two front legs round the back
    run = [(-Rb, 0.22, 0), (-Rb, 0.0, 0)] + arc_pts((0, 0, 0), Rb, math.pi, 2 * math.pi, 14, 'xy')[1:-1] + [(Rb, 0.0, 0), (Rb, 0.22, 0)]
    sweep_prof(kb, run, (0, 0, 1), [(p[0], p[1] + 0.0175) for p in rrect(0.0175, 0.0175, 0.006, n=2)], 'M_Wood', fr, centre=(0, 0.1, 0))
    for (lx, ly, z0) in ((-Rb, 0.22, 0.0), (Rb, 0.22, 0.0), (-Rb * 0.707, -Rb * 0.707, 0.03), (Rb * 0.707, -Rb * 0.707, 0.03)):
        kb.rbox((lx, ly, (z0 + 0.58) / 2), (0.036, 0.036, 0.58 - z0), 'M_Wood', fr, r=0.008)
    kb.rbox((0, 0.22, 0.27), (2 * Rb, 0.034, 0.034), 'M_Wood', fr, r=0.008)
    kb.rbox((0, 0.212, 0.578), (0.49, 0.032, 0.036), 'M_Wood', fr, r=0.008)
    kb.rbox((0, 0.0, 0.58), (0.46, 0.44, 0.03), 'M_Wood', fr, r=0.008)
    # tub shell: horseshoe back + arms
    shell = [(-0.245, 0.24, 0), (-0.245, 0.0, 0)] + arc_pts((0, 0, 0), 0.245, math.pi, 2 * math.pi, 16, 'xy')[1:-1] + [(0.245, 0.0, 0), (0.245, 0.24, 0)]
    prof = [(p[0], p[1] + 0.765) for p in rrect(0.045, 0.16, 0.04, n=3)]
    sweep_prof(kb, shell, (0, 0, 1), prof, 'M_Upholstery', cream, centre=(0, 0.1, 0))
    sweep_prof(kb, shell, (0, 0, 1), [(p[0], p[1] + 0.582) for p in rrect(0.046, 0.022, 0.006, n=2)], 'M_Wood', fr,
               centre=(0, 0.1, 0))
    soft(kb, (0, 0.04, 0.64), (0.205, 0.235, 0.05), 'M_Upholstery', shade(cream, 0.02), 6.0, 3.0)
    d = recentre(kb)
    return dict(use='seat', seats=[[round(d.x, 3), round(0.04 + d.y, 3), Hs]])
