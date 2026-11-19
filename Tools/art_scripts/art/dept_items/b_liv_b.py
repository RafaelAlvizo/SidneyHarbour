"""Living room items, part B (design folder furnituredesigns/livingroom: LR Storage, LR Tables, LR seating)."""
import math, random
from dept_items.common import *


# ------------------------------------------------------------------ local helpers
def wicker(h):
    """Vertex colour that comes out as h on the M_Wicker weave."""
    return through('M_Wicker', h)


def leg(kb, bot, top, rb, rt, mat, colr, n=10):
    """A tapered round leg from bot (radius rb) to top (radius rt), any direction (splayed legs)."""
    a, b = Vector(bot), Vector(top)
    d = b - a
    rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    kb.rcyl(tuple(a), rb, d.length, mat, colr, n=n, r2=rt, axis=rot)


def rrect(w, d, r, n=3):
    """Closed rounded-rectangle outline (2D, centred), first point repeated at the end."""
    r = min(r, w / 2 - 1e-4, d / 2 - 1e-4)
    pts = []
    for sx, sy, a0 in ((1, 1, 0.0), (-1, 1, math.pi / 2), (-1, -1, math.pi), (1, -1, 1.5 * math.pi)):
        cx, cy = sx * (w / 2 - r), sy * (d / 2 - r)
        for k in range(n + 1):
            a = a0 + (math.pi / 2) * k / n
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    pts.append(pts[0])
    return pts


def piping_xy(kb, c, w, d, r, pr, colr, mat='M_Upholstery'):
    """A piping cord round a horizontal rounded rectangle (seat cushion seams) at height c[2]."""
    pts = [(c[0] + x, c[1] + y, c[2]) for x, y in rrect(w, d, r)]
    tube(kb, pts, pr, mat, colr, sides=5, caps=False)


def piping_xz(kb, c, w, h, r, pr, colr, mat='M_Upholstery'):
    """A piping cord round a vertical rounded rectangle facing +Y (arm fronts) at y = c[1]."""
    pts = [(c[0] + x, c[1], c[2] + z) for x, z in rrect(w, h, r)]
    tube(kb, pts, pr, mat, colr, sides=5, caps=False)


def seat_cushion(kb, c, w, d, h, colr, r=0.05, pipe=True, pipe_col=None):
    """A box seat cushion with soft edges and piping round the top (and bottom) seams."""
    kb.rbox(c, (w, d, h), 'M_Upholstery', colr, r=r, segs=3)
    if pipe:
        pc = pipe_col or shade(colr, -0.05)
        piping_xy(kb, (c[0], c[1], c[2] + h / 2 - r * 0.9), w + 0.004, d + 0.004, r * 1.05, 0.008, pc)
        piping_xy(kb, (c[0], c[1], c[2] - h / 2 + r * 0.9), w + 0.004, d + 0.004, r * 1.05, 0.008, pc)


def pillow(kb, c, w, h, d, colr, pipe_col=None, tilt=0.3, rz=0.0, pipe=0.010, n=4.0, pinch=0.09):
    """A square throw pillow: plump in the middle, thin at the edges, pointy corners and slightly concave sides, with a
    piped seam; leaning back by tilt (radians) and turned by rz."""
    pc = pipe_col or shade(colr, -0.10)

    def pinch_xz(x, z):
        ex, ez = min(1.0, abs(x) / (w / 2)), min(1.0, abs(z) / (h / 2))
        return x * (1 - pinch * (1 - ez * ez)), z * (1 - pinch * (1 - ex * ex)), max(ex, ez)

    def deform(p):
        x, y, z = p
        x2, z2, e = pinch_xz(x, z)
        return (x2, y * max(0.16, 1 - 0.82 * e ** 3), z2)

    with kb.at(T(c) @ Rz(rz) @ Rx(-tilt)):
        soft(kb, (0, 0, 0), (w / 2, d / 2, h / 2), 'M_Upholstery', colr, n, n, deform)
        if pipe:
            pts = []
            m = 32
            for k in range(m + 1):
                t = 2 * math.pi * k / m
                ct, st = math.cos(t), math.sin(t)
                x = w / 2 * math.copysign(abs(ct) ** (2 / n), ct)
                z = h / 2 * math.copysign(abs(st) ** (2 / n), st)
                x2, z2, _ = pinch_xz(x, z)
                pts.append((x2, 0, z2))
            tube(kb, pts, pipe, 'M_Upholstery', pc, sides=5, caps=False)


def mirrored(fn):
    """Build fn mirrored left/right (the references are drawn for a viewer in front, who has +x on their LEFT)."""
    def run(kb):
        n0 = len(kb.bm.faces)
        with kb.at(S(-1, 1, 1)):
            meta = fn(kb)
        bmesh.ops.reverse_faces(kb.bm, faces=list(kb.bm.faces)[n0:])
        return meta
    run.__name__ = fn.__name__
    run.__doc__ = fn.__doc__
    return run


def book(kb, c, w, d, h, cover, pages=None, rz=0.0):
    """A closed book lying flat: cover box with the cream page block showing on the front and sides."""
    pages = pages or col('#F4E9D2')
    with kb.at(T(c) @ Rz(rz)):
        kb.rbox((0, 0, 0), (w, d, h), 'M_Paper', cover, r=0.004, segs=1)
        kb.rbox((0.004, 0.004, 0), (w - 0.006, d - 0.004, h * 0.72), 'M_Paper', pages, r=0.002, segs=1)


def blossom_cluster(kb, c, r, petal, centre, rng, count=7, petals=5):
    """A hydrangea-like head of small flowers round a ball."""
    kb.sphere(c, r * 0.8, 'M_Paint', shade(petal, -0.08), subdiv=1)
    for k in range(count):
        z = rng.uniform(-0.2, 1.0); a = rng.uniform(0, 2 * math.pi) if k else 0.0
        rr = math.sqrt(max(0, 1 - z * z))
        nrm = Vector((math.cos(a) * rr, math.sin(a) * rr + 0.35, z)).normalized()
        p = Vector(c) + nrm * r * 0.78
        flower(kb, tuple(p), r * 0.62, petal, centre, petals=petals, normal=tuple(nrm))


def leaves_round(kb, base, rng, count, length, width, colr, up=0.6, spread=1.0, ymix=0.4):
    """A ring of leaves sprouting outward from base (round a vase mouth)."""
    for k in range(count):
        a = 2 * math.pi * k / count + rng.uniform(-0.2, 0.2)
        d = (math.cos(a) * spread, math.sin(a) * spread * ymix + 0.25, up + rng.uniform(-0.15, 0.2))
        leaf(kb, base, d, length * rng.uniform(0.85, 1.1), width, shade(colr, rng.uniform(-0.08, 0.06)), curl=0.25)


def arch_panel(kb, frame, a, lo, hi, t, colr, n=12):
    """The arched cross piece of a sculpted wooden base: solid between lo(u) and hi(u) for u in [-a, a], thickness t
    along local y.  Front / back faces flat, the arch surfaces smooth."""
    us = [a * math.sin(-math.pi / 2 + math.pi * k / n) for k in range(n + 1)]
    L = [lo(u) for u in us]; H = [hi(u) for u in us]
    with kb.at(frame):
        for sgn in (1, -1):
            y = sgn * t / 2
            for k in range(n):
                kb.face([(us[k], y, L[k]), (us[k + 1], y, L[k + 1]), (us[k + 1], y, H[k + 1]), (us[k], y, H[k])],
                        'M_Wood', colr, out=(0, sgn, 0))
        for zs, o in ((L, -1), (H, 1)):
            bm = bmesh.new()
            vf = [bm.verts.new((u, t / 2, z)) for u, z in zip(us, zs)]
            vb = [bm.verts.new((u, -t / 2, z)) for u, z in zip(us, zs)]
            fs = [bm.faces.new([vf[k], vf[k + 1], vb[k + 1], vb[k]]) for k in range(n)]
            bm.normal_update()
            if fs[n // 2].normal.z * o < 0:
                bmesh.ops.reverse_faces(bm, faces=fs)
            put(kb, bm, 'M_Wood', colr, True)


# ------------------------------------------------------------------ storage
@item('dept_liv_rattan_credenza')
@mirrored
def rattan_credenza(kb):
    """Credenza moderna de madera y ratan.png: a long honey-walnut credenza, two cane doors and three cane drawers in
    wood frames, gold bar pulls, tapered legs joined by gold stretcher rods."""
    s = 1.6 / 1558.0
    X = lambda px: (px - 886) * s
    Z = lambda py: (810 - py) * s
    body = wood('#C57A38'); frame = wood('#B96B2C'); top = wood('#CF8743'); cane = wicker('#E9B866')
    W, D = 1.6, 0.45
    zb, zt = Z(598), Z(175)                                         # body bottom / top
    kb.rbox((0, 0, (zb + zt) / 2), (W - 0.02, D - 0.02, zt - zb), 'M_Wood', body, r=0.02, segs=2)
    kb.rbox((0, 0.004, zt + 0.028), (W, D, 0.056), 'M_Wood', top, r=0.022, segs=3)
    fy = (D - 0.02) / 2                                             # carcass front

    def cane_front(x0, x1, z0, z1, fw=0.03):
        cx, cz, w, h = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
        kb.rbox((cx, fy + 0.006, cz), (w - 0.03, 0.012, h - 0.03), 'M_Wicker', cane, r=0.004, segs=1)
        for (bx, bz, bw, bh) in ((cx, z0 + fw / 2, w, fw), (cx, z1 - fw / 2, w, fw),
                                 (x0 + fw / 2, cz, fw, h), (x1 - fw / 2, cz, fw, h)):
            kb.rbox((bx, fy + 0.014, bz), (bw, 0.028, bh), 'M_Wood', frame, r=0.007, segs=1)

    cane_front(X(125), X(630), Z(595), Z(178))
    cane_front(X(637), X(1123), Z(595), Z(178))
    for (a, b) in ((178, 302), (316, 440), (456, 582)):
        cane_front(X(1130), X(1655), Z(b), Z(a))
    # gold pulls
    kb.rod((X(633), fy + 0.05, Z(445)), (X(633), fy + 0.05, Z(323)), 0.009, 'M_Metal', GOLD, n=8)
    for zz in (Z(445), Z(323)):
        kb.rod((X(633), fy + 0.02, zz), (X(633), fy + 0.05, zz), 0.006, 'M_Metal', GOLD, n=6)
    for py in (316, 456):
        z = Z(py) - 0.002
        kb.rod((X(1338), fy + 0.045, z), (X(1455), fy + 0.045, z), 0.008, 'M_Metal', GOLD, n=8)
        for xx in (X(1345), X(1448)):
            kb.rod((xx, fy + 0.02, z), (xx, fy + 0.045, z), 0.005, 'M_Metal', GOLD, n=6)
    # tapered splayed legs + gold stretchers
    lx, ly = 0.70, 0.16
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg(kb, (sx * (lx + 0.02), sy * (ly + 0.025), 0.0), (sx * lx, sy * ly, zb + 0.01), 0.019, 0.027, 'M_Wood', body)
    zr = 0.105
    def lp(sx, sy):
        k = (zb - zr) / zb
        return (sx * (lx + 0.02 * (1 - k)), sy * (ly + 0.025 * (1 - k)))
    for sy in (-1, 1):
        a, b = lp(-1, sy), lp(1, sy)
        kb.rod((a[0], a[1], zr), (b[0], b[1], zr), 0.009, 'M_Metal', GOLD, n=8)
    for sx in (-1, 1):
        a, b = lp(sx, -1), lp(sx, 1)
        kb.rod((a[0], a[1], zr), (b[0], b[1], zr), 0.009, 'M_Metal', GOLD, n=8)
    return dict(surfaceTop=round(zt + 0.056, 3), surfaceRect=[-0.77, -0.2, 0.77, 0.2])


@item('dept_liv_stepped_shelf')
@mirrored
def stepped_shelf(kb):
    """Estanteria escalonada de madera calida.png: four staggered floating shelves, each step joined by a square front
    divider and a back panel, warm honey wood, hung from z 0.9 to 1.9 m."""
    s = 0.001163
    X = lambda px: (px - 659) * s
    shelf = wood('#C9773A'); panel = wood('#B4652E'); post = wood('#CF8243')
    D, t = 0.22, 0.05
    bottoms = [1.83, 1.519, 1.217, 0.90]
    spans = [(65, 1140), (65, 1018), (235, 1253), (72, 1233)]
    for (a, b), z0 in zip(spans, bottoms):
        x0, x1 = X(a), X(b)
        kb.rbox(((x0 + x1) / 2, D / 2, z0 + t / 2), (x1 - x0, D, t), 'M_Wood', shelf, r=0.014, segs=2)
    steps = [(253, 300, 558), (460, 505, 750), (708, 748, 968)]
    for i, (p0, p1, p2) in enumerate(steps):
        zlo, zhi = bottoms[i + 1] + t, bottoms[i]
        h = zhi - zlo
        x0, x1, x2 = X(p0), X(p1), X(p2)
        kb.rbox(((x0 + x1) / 2, D / 2 - 0.005, zlo + h / 2), (x1 - x0, D - 0.01, h + 0.004), 'M_Wood', post, r=0.008, segs=2)
        kb.rbox(((x1 + x2) / 2, 0.009, zlo + h / 2), (x2 - x1 + 0.004, 0.018, h + 0.004), 'M_Wood', panel, r=0.004, segs=1)
    return dict(surfaceTop=round(bottoms[-1] + t, 3), surfaceRect=[-0.05, 0.02, 0.66, 0.21])


@item('dept_liv_walnut_tv_stand')
@mirrored
def walnut_tv_stand(kb):
    """Mueble de TV de nogal vacio.png: a low rounded walnut box with three open cubbies, the right one taller under a
    raised top board that runs back over the lower top on a block support."""
    wal = wood('#A85B2D'); wal_d = wood('#934C24'); wal_l = wood('#B3653A')
    L, D, t = 1.6, 0.42, 0.04
    zf = 0.015
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.72, sy * 0.15, 0), 0.03, zf + 0.005, 'M_Wood', wal_d, n=10)
    zl, zh = 0.36, 0.56                                            # lower top / tall section height
    xd1, xd2 = -0.16, 0.34                                         # dividers (left edges)
    kb.rbox((0, 0, zf + t / 2), (L, D, t), 'M_Wood', wal, r=0.018, segs=2)                       # bottom board
    kb.rbox((-L / 2 + t / 2, 0, (zf + zl) / 2), (t, D, zl - zf), 'M_Wood', wal, r=0.018, segs=2)  # left end
    kb.rbox(((-L / 2 + xd2 + t) / 2, 0, zl - t / 2), (xd2 + t + L / 2, D, t), 'M_Wood', wal_l, r=0.02, segs=3)  # lower top
    for xd in (xd1, xd2):
        kb.rbox((xd + t / 2, 0, (zf + zl) / 2), (t, D - 0.01, zl - zf - 0.01), 'M_Wood', wal, r=0.008, segs=1)
    kb.rbox((L / 2 - t / 2, 0, (zf + zh) / 2), (t, D, zh - zf), 'M_Wood', wal, r=0.018, segs=2)   # right end, tall
    kb.rbox((0, -D / 2 + 0.01, (zf + zl) / 2), (L - 0.02, 0.02, zl - zf - 0.01), 'M_Wood', wal_d, r=0.004, segs=1)  # back
    kb.rbox(((xd2 + L / 2) / 2, -D / 2 + 0.01, (zl + zh) / 2), (L / 2 - xd2, 0.02, zh - zl + 0.01), 'M_Wood', wal_d, r=0.004, segs=1)
    # raised top board and its support block
    ux0, ux1, uy0, uy1 = -0.36, L / 2, -D / 2, 0.11
    kb.rbox(((ux0 + ux1) / 2, (uy0 + uy1) / 2, zh + t / 2), (ux1 - ux0, uy1 - uy0, t), 'M_Wood', wal_l, r=0.02, segs=3)
    kb.rbox((-0.1, -0.06, (zl + zh) / 2), (0.15, 0.13, zh - zl + 0.01), 'M_Wood', wal, r=0.01, segs=2)
    return dict(surfaceTop=round(zh + t, 3), surfaceRect=[-ux1 + 0.02, uy0 + 0.02, -ux0 - 0.02, uy1 - 0.02])


# ------------------------------------------------------------------ tables
@item('dept_liv_console_table')
@mirrored
def console_table(kb):
    """Consola de madera con flores y lampara calida.png: a honey-wood console with three drawers (brass cup pulls)
    and a low shelf, dressed with a vase of cream flowers, two books under a lidded rattan box and a ball lamp."""
    rng = random.Random(104)
    s = 1.3 / 1130.0
    X = lambda px: (px - 725) * s
    Z = lambda py: (1000 - py) * s
    honey = wood('#E3A052'); honey_l = wood('#EAAC60'); honey_d = wood('#D69246')
    W, D = 1.3, 0.38
    ztop = Z(395)
    kb.rbox((0, 0, ztop - 0.026), (W, D, 0.052), 'M_Wood', honey_l, r=0.02, segs=3)
    lx, ly, lw = X(209), 0.135, 0.07
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * -lx, sy * ly, (ztop - 0.05) / 2), (lw, lw, ztop - 0.05), 'M_Wood', honey, r=0.012, segs=2)
    # apron + drawers
    za0, za1 = Z(598), ztop - 0.05
    kb.rbox((0, 0, (za0 + za1) / 2), (2 * -lx, 2 * ly + 0.02, za1 - za0), 'M_Wood', honey_d, r=0.01, segs=2)
    fy = ly + 0.01
    for cx in (X(396), X(723), X(1051)):
        kb.rbox((cx, fy + 0.008, (Z(578) + Z(467)) / 2), (0.345, 0.016, Z(467) - Z(578)), 'M_Wood', honey, r=0.008, segs=2)
        with kb.at(T(cx, fy + 0.02, (Z(578) + Z(467)) / 2 + 0.005)):
            kb.sphere((0, 0, 0), 0.034, 'M_Metal', BRASS, subdiv=2, scale=(1, 0.42, 0.55))
            kb.rbox((0, 0.0, 0.012), (0.072, 0.012, 0.012), 'M_Metal', shade(BRASS, -0.15), r=0.005, segs=1)
    # low shelf
    kb.rbox((0, 0, 0.14), (2 * -lx - 0.02, 2 * ly + 0.02, 0.05), 'M_Wood', honey_l, r=0.012, segs=2)
    # --- vase of cream flowers (left)
    vx, vy = X(390), -0.01
    lathe(kb, [(0, 0.0), (0.0, 0.055), (0.02, 0.085), (0.07, 0.102), (0.12, 0.09), (0.155, 0.06), (0.165, 0.048),
               (0.165, 0.0)], 'M_Ceramic', col('#F2DDBC'), segs=16, c=(vx, vy, ztop))
    base = (vx, vy, ztop + 0.16)
    for d in ((-0.6, 0.1, 0.5), (-0.7, 0.3, 0.1), (0.7, 0.2, 0.3), (0.6, 0.1, 0.7), (-0.2, 0.5, 0.4), (0.3, 0.6, 0.15),
              (-0.4, -0.3, 0.6), (0.4, -0.3, 0.6)):
        leaf(kb, base, d, 0.15, 0.07, shade(col('#8FB043'), rng.uniform(-0.08, 0.06)), curl=0.25)
    for (px, pz, r) in ((395, 120, 0.065), (500, 190, 0.058), (322, 232, 0.056), (450, 105, 0.05)):
        cx = vx + (X(px) - X(390))
        kb.rod((vx, vy, ztop + 0.14), (cx, vy, Z(pz)), 0.006, 'M_LeafBlob', LEAF_D, n=5)
        blossom_cluster(kb, (cx, vy + 0.02, Z(pz)), r, col('#F6EBCB'), col('#E8C77A'), rng, count=6)
    # --- books and the lidded rattan box
    bx = X(658)
    book(kb, (bx, -0.01, ztop + 0.022), 0.30, 0.21, 0.044, col('#EADBB9'), col('#F7EEDB'))
    book(kb, (bx - 0.005, -0.012, ztop + 0.044 + 0.019), 0.255, 0.18, 0.038, col('#9AA25E'), col('#F4E8CC'), rz=0.02)
    zb = ztop + 0.082
    cane = wicker('#E39A4A')
    lathe(kb, [(0, 0.0), (0, 0.075), (0.008, 0.088), (0.06, 0.09), (0.065, 0.0)], 'M_Wicker', cane, segs=16, c=(bx, -0.01, zb))
    for zz in (0.018, 0.038):
        ring(kb, (bx, -0.01, zb + zz), 0.091, 0.006, 'M_Wicker', shade(cane, -0.06), n=16, sides=5)
    lathe(kb, [(0.06, 0.0), (0.06, 0.096), (0.075, 0.094), (0.095, 0.07), (0.105, 0.03), (0.108, 0.0)], 'M_Wicker',
          shade(cane, 0.04), segs=16, c=(bx, -0.01, zb))
    kb.sphere((bx, -0.01, zb + 0.118), 0.02, 'M_Wicker', shade(cane, -0.04), subdiv=1, scale=(1, 1, 0.8))
    # --- ball lamp (right)
    lx2 = X(1068)
    kb.sphere((lx2, -0.01, ztop + 0.098), 0.104, 'M_Ceramic', col('#F4E2C4'), subdiv=3, scale=(1, 1, 0.95))
    kb.rcyl((lx2, -0.01, ztop + 0.19), 0.03, 0.03, 'M_Paint', col('#F0A23A'), n=12)
    kb.rod((lx2, -0.01, ztop + 0.2), (lx2, -0.01, Z(250) + 0.03), 0.008, 'M_Metal', GOLD, n=6)
    zs0, zs1, rb, rt = Z(250), Z(70), 0.168, 0.097
    lathe(kb, [(zs0, rb), (zs1, rt), (zs1 - 0.004, rt - 0.007), (zs0 + 0.002, rb - 0.007)], 'M_Lampshade',
          col('#F9CB80'), segs=20, c=(lx2, -0.01, 0))
    bulb(kb, (lx2, -0.01, zs0 + 0.05), 0.035)
    return dict(surfaceTop=round(ztop, 3), surfaceRect=[-0.62, -0.17, 0.62, 0.17])


@item('dept_liv_book_side_table')
def book_side_table(kb):
    """Mesa auxiliar de madera con libros y jarron verde.png: two stacked square tops on a spacer block, four splayed
    tapered walnut legs, two books with a round cream vase and a little green plant."""
    rng = random.Random(105)
    top = wood('#C97B3C'); top_d = wood('#B56B31'); legc = wood('#8C4B2A')
    S, t = 0.50, 0.045
    z1 = 0.43                                                       # lower board underside
    kb.rbox((0, 0, z1 + t / 2), (S, S, t), 'M_Wood', top, r=0.018, segs=3)
    kb.rbox((0, 0, z1 + t + 0.02), (0.28, 0.28, 0.042), 'M_Wood', top_d, r=0.006, segs=1)
    z2 = z1 + t + 0.04
    kb.rbox((0, 0, z2 + t / 2), (S, S, t), 'M_Wood', top, r=0.018, segs=3)
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg(kb, (sx * 0.25, sy * 0.25, 0.0), (sx * 0.15, sy * 0.15, z1 + 0.005), 0.019, 0.028, 'M_Wood', legc, n=10)
            kb.sphere((sx * 0.25, sy * 0.25, 0.014), 0.019, 'M_Wood', legc, subdiv=1, scale=(1, 1, 0.75))
    ztop = z2 + t
    book(kb, (-0.01, 0.01, ztop + 0.024), 0.30, 0.22, 0.048, col('#B4B17C'), col('#F2E5C9'), rz=-0.04)
    book(kb, (-0.025, 0.0, ztop + 0.048 + 0.016), 0.24, 0.18, 0.032, col('#A3A56C'), col('#EFE3C4'), rz=-0.08)
    zv = ztop + 0.08
    lathe(kb, [(0, 0.0), (0.0, 0.05), (0.02, 0.078), (0.065, 0.088), (0.11, 0.07), (0.135, 0.045), (0.15, 0.04),
               (0.155, 0.046), (0.155, 0.0)], 'M_Ceramic', col('#F1DFBF'), segs=16, c=(0, 0, zv))
    base = (0, 0, zv + 0.15)
    greens = col('#93BF3C')
    for (dx, dy, h) in ((-0.11, 0.02, 0.15), (0.12, 0.0, 0.14), (0.0, -0.04, 0.2), (0.04, 0.07, 0.12), (-0.05, -0.08, 0.16)):
        tip = (dx, dy, zv + 0.15 + h)
        kb.rod(base, tip, 0.005, 'M_LeafBlob', LEAF_D, n=4)
        for k, f in enumerate((0.4, 0.7)):
            p = (dx * f, dy * f, zv + 0.15 + h * f)
            for side in (-1, 1):
                d = (side * 0.8 + dx * 4, side * 0.3 + dy * 4, 0.5)
                leaf(kb, p, d, 0.08 + 0.012 * k, 0.05, shade(greens, rng.uniform(-0.08, 0.06)), curl=0.2)
        leaf(kb, tip, (dx * 3, dy * 3 + 0.1, 1), 0.08, 0.048, greens, curl=0.15)
    return dict(surfaceTop=round(ztop, 3), surfaceRect=[-0.23, -0.23, 0.23, 0.23])


@item('dept_liv_round_side_table')
def round_side_table(kb):
    """Mesa auxiliar redonda de madera calida.png: a cream round top on a sculpted walnut base - four flat legs boxed
    into a square, each face an H with a U arch above and a round arch below."""
    wal = wood('#7B4528'); wal_d = wood('#6E3D22')
    H, R = 0.60, 0.24
    lathe(kb, [(0, 0.0), (0, R - 0.012), (0.004, R - 0.002), (0.016, R), (0.034, R), (0.044, R - 0.006),
               (0.048, R - 0.018), (0.048, 0.0)], 'M_Paint', col('#F1DFC3'), segs=32, c=(0, 0, H - 0.048))
    kb.rcyl((0, 0, H - 0.066), R - 0.016, 0.02, 'M_Wood', wal_d, n=24)
    zt = H - 0.066
    a, lw, t, half = 0.09, 0.075, 0.032, 0.165
    lo = lambda u: 0.15 + 0.10 * math.sqrt(max(0.0, 1 - (u / a) ** 2))
    hi = lambda u: 0.46 - 0.15 * math.sqrt(max(0.0, 1 - (u / a) ** 2))
    for k in range(4):
        rz = k * math.pi / 2
        with kb.at(Rz(rz) @ T(0, half - t / 2, 0)):
            for sx in (-1, 1):
                kb.rbox((sx * (a + lw / 2 - 0.004), 0, zt / 2), (lw, t, zt), 'M_Wood', wal, r=0.012, segs=2)
            arch_panel(kb, Matrix.Identity(4), a + 0.002, lo, hi, t - 0.002, wal, n=12)
    return dict(surfaceTop=H, surfaceRect=[-0.16, -0.16, 0.16, 0.16])


@item('dept_liv_candle_coffee_table')
@mirrored
def candle_coffee_table(kb):
    """Mesa de Cafe Acogedora con Velas y Flores.png: a chunky honey farmhouse coffee table, plank top with breadboard
    ends, X-braced ends and a low shelf; a striped vase of flowers, a tray of glowing candles, and a rattan basket of
    books and a folded striped blanket below."""
    rng = random.Random(107)
    honey = wood('#E0A35C'); honey_l = wood('#E8AE68'); honey_d = wood('#D2944E')
    W, D, H, tt = 1.1, 0.62, 0.46, 0.075
    zt0 = H - tt
    for k, y in enumerate((-0.2, 0.0, 0.2)):
        kb.rbox((0, y, zt0 + tt / 2), (W - 0.22, 0.205, tt), 'M_Wood', shade(honey_l, 0.02 * (k - 1)), r=0.025, segs=2)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.06), 0, zt0 + tt / 2), (0.12, D, tt), 'M_Wood', honey_l, r=0.03, segs=3)
    lx, ly, lw = W / 2 - 0.09, D / 2 - 0.08, 0.095
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * lx, sy * ly, zt0 / 2), (lw, lw, zt0 + 0.002), 'M_Wood', honey, r=0.018, segs=2)
    # aprons under the top
    for sy in (-1, 1):
        kb.rbox((0, sy * ly, zt0 - 0.025), (2 * lx, 0.05, 0.05), 'M_Wood', honey_d, r=0.01, segs=1)
    # X braces on both ends
    zs = 0.14
    for sx in (-1, 1):
        dz, dy = (zt0 - 0.05) - (zs + 0.03), 2 * ly
        ang = math.atan2(dz, dy)
        ln = math.hypot(dz, dy) + 0.04
        zc = (zt0 - 0.05 + zs + 0.03) / 2
        for sg in (-1, 1):
            with kb.at(T(sx * lx, 0, zc) @ Rx(sg * ang)):
                kb.rbox((0, 0, 0), (0.045, ln, 0.055), 'M_Wood', honey_d, r=0.01, segs=2)
        kb.rcyl((sx * (lx + 0.022), 0, zc), 0.016, 0.012, 'M_Wood', wood('#B97A3A'), n=10, axis='x')
    # lower shelf
    kb.rbox((0, 0, zs - 0.025), (2 * lx + lw, 2 * ly + 0.02, 0.05), 'M_Wood', honey_l, r=0.015, segs=2)
    # --- striped vase with flowers
    vx, vy = -0.2, -0.05
    lathe(kb, [(0, 0.0), (0.0, 0.06), (0.02, 0.085), (0.075, 0.095), (0.12, 0.078), (0.15, 0.052), (0.16, 0.05),
               (0.16, 0.0)], 'M_Ceramic', col('#F4E6CC'), segs=16, c=(vx, vy, H))
    lathe(kb, [(0.03, 0.091), (0.033, 0.0935), (0.055, 0.0975), (0.058, 0.096)], 'M_Ceramic', col('#7E98B6'), segs=16, c=(vx, vy, H))
    base = (vx, vy, H + 0.15)
    leaves_round(kb, base, rng, 8, 0.12, 0.06, col('#7DB548'), up=0.4)
    for (dx, dy, dz, c, cc) in ((-0.07, 0.03, 0.10, '#FFFFFF', '#E9D7A6'), (0.07, 0.04, 0.09, '#F7B52A', '#E58A1C'),
                                (-0.02, -0.02, 0.17, '#F7B52A', '#E58A1C'), (0.04, -0.03, 0.16, '#FBF3E4', '#E9D7A6'),
                                (-0.1, -0.01, 0.15, '#F7B52A', '#E58A1C'), (0.11, -0.02, 0.13, '#FBF3E4', '#E9D7A6')):
        p = (vx + dx, vy + dy, H + 0.15 + dz)
        kb.rod(base, p, 0.005, 'M_LeafBlob', LEAF_D, n=4)
        nrm = (dx * 4, 0.6 + dy * 4, 1.0)
        flower(kb, p, 0.05, col(c), col(cc), petals=6, normal=nrm, cup=0.6)
        flower(kb, tuple(Vector(p) + Vector(nrm).normalized() * 0.012), 0.032, shade(col(c), -0.05), col(cc), petals=5, normal=nrm, cup=0.6)
    # --- tray with candles
    tx, ty = 0.2, -0.05
    tray = col('#E3D2B8')
    lathe(kb, [(0, 0.0), (0, 0.16), (0.004, 0.172), (0.035, 0.176), (0.038, 0.166), (0.012, 0.158), (0.012, 0.0)],
          'M_Ceramic', tray, segs=24, c=(tx, ty, H))
    for sx in (-1, 1):
        pts = arc_pts((tx + sx * 0.165, ty, H + 0.03), (0.06, 0.05), 0, math.pi, 8, plane='yz')
        tube(kb, pts, 0.01, 'M_Wood', wood('#9A5A2E'), sides=6)
        for sy in (-1, 1):
            kb.sphere((tx + sx * 0.175, ty + sy * 0.06, H + 0.022), 0.011, 'M_Wood', wood('#9A5A2E'), subdiv=1)
    wax = col('#F7ECD3')
    for (cx, cy, r, h) in ((0.04, -0.04, 0.052, 0.17), (-0.06, 0.0, 0.045, 0.11), (0.02, 0.07, 0.04, 0.06)):
        p = (tx + cx, ty + cy, H + 0.012)
        kb.rcyl(p, r, h, 'M_Paint', wax, n=14)
        kb.rcyl((p[0], p[1], p[2] + h - 0.006), r - 0.008, 0.008, 'M_Paint', shade(wax, -0.06), n=12)
        kb.rod((p[0], p[1], p[2] + h), (p[0], p[1], p[2] + h + 0.012), 0.002, 'M_Paint', BLACK, n=4)
        kb.sphere((p[0], p[1], p[2] + h + 0.028), 0.011, 'M_FireGlow', col('#FFD27A'), subdiv=1, scale=(1, 1, 1.8))
    # --- rattan basket on the shelf with books and a folded striped blanket
    zb = zs
    bw, bd, bh = 0.6, 0.34, 0.15
    cane = wicker('#E2A55A')
    kb.rbox((0, 0, zb + bh / 2), (bw, bd, bh), 'M_Wicker', cane, r=0.02, segs=2)
    piping_xy(kb, (0, 0, zb + bh), bw, bd, 0.02, 0.012, shade(cane, -0.04), mat='M_Wicker')
    for sx in (-1, 1):
        kb.rbox((sx * (bw / 2 + 0.002), 0, zb + bh - 0.04), (0.006, 0.08, 0.025), 'M_Wicker', shade(cane, -0.4), r=0.002, segs=1)
    book(kb, (-0.14, 0.0, zb + bh + 0.002), 0.27, 0.2, 0.05, col('#EEDFC2'), col('#F8F0DF'))
    book(kb, (-0.13, -0.005, zb + bh + 0.05 + 0.02), 0.26, 0.19, 0.045, col('#4E6788'), col('#F3E8D2'))
    for k in range(3):
        z = zb + bh - 0.01 + k * 0.045
        kb.rbox((0.15, 0.0, z), (0.25 - k * 0.01, 0.26, 0.05), 'M_Upholstery', col('#F1E4CC'), r=0.022, segs=2)
        for dx in (-0.06, 0.05):
            kb.rbox((0.15 + dx, 0.0, z), (0.035, 0.265, 0.054), 'M_Upholstery', col('#7F97B8'), r=0.02, segs=2)
    return dict(surfaceTop=H, surfaceRect=[-0.52, -0.29, 0.52, 0.29])


# ------------------------------------------------------------------ seating
@item('dept_liv_yellow_armchair')
def yellow_armchair(kb):
    """Dos sillones amarillos acolchados.png (one of the pair): a sunny yellow button-tufted wingback armchair, rounded
    track arms and a piped seat cushion on splayed tapered walnut legs."""
    Y = col('#F2B11E'); Y_d = shade(Y, -0.07); Y_l = shade(Y, 0.05)
    legc = wood('#8B4A26')
    zb = 0.17
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg(kb, (sx * 0.345, sy * 0.33, 0.0), (sx * 0.29, sy * 0.28, zb + 0.02), 0.017, 0.028, 'M_Wood', legc, n=10)
    W, D = 0.78, 0.80
    kb.rbox((0, 0, zb + 0.11), (W - 0.04, D - 0.04, 0.22), 'M_Upholstery', Y_d, r=0.06, segs=2)       # base
    # arms: thick, well rounded, with a rolled top
    aw = 0.16
    for sx in (-1, 1):
        ax = sx * (W / 2 - aw / 2)
        kb.rbox((ax, 0.0, zb + 0.22), (aw, D, 0.44), 'M_Upholstery', Y, r=0.075, segs=3)
        kb.rcyl((ax, -D / 2 + 0.02, zb + 0.4), aw / 2, D - 0.04, 'M_Upholstery', Y, n=14, axis='y')
        kb.sphere((ax, D / 2 - 0.02, zb + 0.4), aw / 2, 'M_Upholstery', Y, subdiv=2, scale=(1, 0.35, 1))
    # back and wings
    kb.rbox((0, -D / 2 + 0.1, 0.62), (W - 0.2, 0.2, 0.62), 'M_Upholstery', Y, r=0.07, segs=3)
    for sx in (-1, 1):
        with kb.at(T(sx * 0.31, -D / 2 + 0.13, 0.66) @ Rz(sx * 0.18)):
            kb.rbox((0, 0, 0), (0.15, 0.24, 0.52), 'M_Upholstery', Y_l, r=0.07, segs=3)
    # inner back face + tufting
    yb = -D / 2 + 0.2
    kb.rbox((0, yb, 0.66), (0.48, 0.06, 0.46), 'M_Upholstery', Y_l, r=0.03, segs=2)
    for zz, xs in ((0.79, (-0.13, 0.0, 0.13)), (0.66, (-0.12, 0.01, 0.13))):
        for xx in xs:
            kb.sphere((xx, yb + 0.03, zz), 0.016, 'M_Upholstery', Y_d, subdiv=1, scale=(1, 0.7, 1))
    # seat cushion
    seat_cushion(kb, (0, 0.05, zb + 0.275), W - 2 * aw + 0.01, D - 0.28, 0.13, Y_l, r=0.045, pipe_col=Y_d)
    return dict(use='seat', seats=[[0, 0.06, round(zb + 0.34, 3)]])


@item('dept_liv_sectional_sofa')
def sectional_sofa(kb):
    """Sofa Seccional Con Cojines Terracota y Salvia.png: a cream U-shaped sectional, a two-seat middle with four plump
    back cushions and a storage chaise at each end (loop pull, bun feet), flared low arms, sage and terracotta pillows."""
    cream = col('#F2DFC0'); cream_l = col('#F6E7CD'); cream_d = col('#E7D0AB')
    sage = col('#8E9B4E'); terra = col('#DA7A3C')
    bun = wood('#6E4026')
    L, D = 3.0, 1.6
    yb0, yb1 = -D / 2, -D / 2 + 0.24                               # back frame depth
    cw = 0.95                                                      # chaise width
    mx = L / 2 - cw                                                # middle half width (0.55)
    # back frame
    kb.rbox((0, (yb0 + yb1) / 2, 0.36), (L - 0.12, yb1 - yb0, 0.62), 'M_Upholstery', cream_d, r=0.07, segs=2)
    # middle base on bun feet
    kb.rbox((0, (yb1 + 0.2) / 2, 0.21), (2 * mx + 0.02, 0.2 - yb1, 0.26), 'M_Upholstery', cream, r=0.05, segs=2)
    for sx in (-1, 1):
        kb.sphere((sx * (mx - 0.08), 0.12, 0.034), 0.045, 'M_Wood', bun, subdiv=2, scale=(1, 1, 0.75))
    for sx in (-1, 1):
        seat_cushion(kb, (sx * mx / 2, (yb1 + 0.22) / 2 + 0.005, 0.40), mx - 0.01, 0.22 - yb1, 0.15, cream_l, r=0.06, pipe_col=cream_d)
    # chaises
    for sx in (-1, 1):
        cx = sx * (L / 2 - cw / 2)
        cy0, cy1 = yb1 - 0.02, D / 2
        kb.rbox((cx, (cy0 + cy1) / 2, 0.2), (cw - 0.02, cy1 - cy0, 0.3), 'M_Upholstery', cream, r=0.06, segs=2)
        seat_cushion(kb, (cx, (cy0 + cy1) / 2, 0.40), cw + 0.01, cy1 - cy0 + 0.02, 0.13, cream_l, r=0.06, pipe_col=cream_d)
        # loop pull on the storage front
        pts = arc_pts((cx, D / 2 + 0.01, 0.30), (0.035, 0.045), math.pi, 2 * math.pi, 8, plane='xz')
        tube(kb, pts, 0.009, 'M_Upholstery', cream_d, sides=6)
        for ex in (-1, 1):
            for ey in (-1, 1):
                kb.sphere((cx + ex * (cw / 2 - 0.1), (cy0 + cy1) / 2 + ey * ((cy1 - cy0) / 2 - 0.1), 0.034), 0.045,
                          'M_Wood', bun, subdiv=2, scale=(1, 1, 0.75))
        # flared low arm along the outer back corner
        with kb.at(T(sx * (L / 2 - 0.1), -0.5, 0.5) @ Ry(sx * 0.2)):
            soft(kb, (0, 0, 0), (0.08, 0.3, 0.25), 'M_Upholstery', cream, 3.5, 3.0)
    # four back cushions
    bw = 0.56
    for k in range(4):
        x = (k - 1.5) * (bw + 0.01)
        with kb.at(T(x, yb1 + 0.04, 0.72) @ Rx(-0.14)):
            soft(kb, (0, 0, 0), (bw / 2, 0.14, 0.28), 'M_Upholstery', shade(cream_l, 0.01 * (k % 2)), 4.5, 3.5)
    # pillows (left: sage, terracotta, sage; right mirrored)
    for (x, c, rz) in ((-1.05, sage, 0.18), (-0.8, terra, 0.08), (-0.42, sage, -0.12),
                       (0.45, sage, 0.12), (0.83, terra, -0.08), (1.08, sage, -0.18)):
        pillow(kb, (x, yb1 + 0.29 + (0.05 if c is terra else 0.0), 0.71), 0.46, 0.44, 0.18, c, tilt=0.22, rz=rz, pipe=0.013)
    return dict(use='seat', seats=[[-0.27, -0.15, 0.47], [0.27, -0.15, 0.47], [-1.0, -0.15, 0.47], [1.0, -0.15, 0.47]])


@item('dept_liv_orange_sofa')
@mirrored
def orange_sofa(kb):
    """Sofa naranja con dos patas y cojines.png: a rounded orange two-seat sofa on a honey-wood plinth with round legs,
    chunky low arms, two big back and seat cushions, a taupe and a cream pillow on the left and a cable-knit one right."""
    O = col('#E8892E'); O_d = shade(O, -0.08); O_l = shade(O, 0.05)
    rail = wood('#E8A160')
    W, D = 1.9, 0.86
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.82, sy * 0.3, 0), 0.036, 0.13, 'M_Wood', rail, n=12)
    kb.rbox((0, 0, 0.16), (W - 0.06, D - 0.04, 0.07), 'M_Wood', rail, r=0.03, segs=3)
    kb.rbox((0, -D / 2 + 0.11, 0.42), (W - 0.3, 0.2, 0.46), 'M_Upholstery', O_d, r=0.06, segs=2)   # back frame
    kb.rbox((0, 0.0, 0.25), (W - 0.36, D - 0.06, 0.12), 'M_Upholstery', O_d, r=0.04, segs=2)        # deck
    aw = 0.2
    for sx in (-1, 1):
        ax = sx * (W / 2 - aw / 2)
        kb.rbox((ax, 0.0, 0.42), (aw, D, 0.5), 'M_Upholstery', O, r=0.09, segs=3)
    inner = W / 2 - aw
    for sx in (-1, 1):
        seat_cushion(kb, (sx * inner / 2, 0.06, 0.34), inner - 0.012, D - 0.26, 0.17, O_l, r=0.06, pipe_col=O_d)
        with kb.at(T(sx * inner / 2, -D / 2 + 0.24, 0.6) @ Rx(-0.14)):
            soft(kb, (0, 0, 0), (inner / 2 - 0.006, 0.09, 0.2), 'M_Upholstery', O, 5.0, 4.0)
    # pillows
    pillow(kb, (-0.6, -0.14, 0.66), 0.47, 0.43, 0.16, col('#C8A086'), pipe_col=col('#B58E73'), tilt=0.3, rz=0.15, pipe=0.012)
    pillow(kb, (-0.4, -0.03, 0.6), 0.42, 0.34, 0.15, col('#F6DCB4'), pipe_col=col('#E7C796'), tilt=0.26, rz=-0.1, pipe=0.012)
    kx, ky, kz, ktilt, krz = 0.56, -0.1, 0.62, 0.28, -0.16
    kw, kh, kd = 0.45, 0.35, 0.16
    knit = col('#F2D3A7')
    pillow(kb, (kx, ky, kz), kw, kh, kd, knit, pipe_col=col('#E2BE8C'), tilt=ktilt, rz=krz, pipe=0.012)
    with kb.at(T(kx, ky, kz) @ Rz(krz) @ Rx(-ktilt)):
        for i in range(6):
            x = (i - 2.5) * 0.06
            pts = []
            for k in range(11):
                z = -0.13 + 0.26 * k / 10
                ex, ez = abs(x) / (kw / 2), abs(z) / (kh / 2)
                e = max(ex, ez)
                ys = kd / 2 * max(0.0, 1 - ex ** 4 - ez ** 4) ** 0.25 * max(0.16, 1 - 0.82 * e ** 3)
                pts.append((x + 0.01 * math.sin(k * 1.9), ys + 0.002, z))
            tube(kb, pts, 0.012, 'M_Upholstery', shade(knit, -0.05), sides=5)
    return dict(use='seat', seats=[[-0.4, 0.06, 0.43], [0.4, 0.06, 0.43]])
