"""Bedroom items, part A (design folder furnituredesigns/Bedroom Furniture & Decoration): the four hero beds, bedroom
appliances (dehumidifier, wall TV + floating console, reed diffusers, ceiling fan) and decor (oval rug, lit wooden arch,
ornate gold mirror, leafy plant on a stand).  Quilt prints are textures from tex_bed_a.py."""
import math, random
from dept_items.common import *


# ====================================================================== local helpers
def rrect(cx, cy, w, h, r, n=4, corners=(1, 1, 1, 1)):
    """Rounded rectangle outline (counter-clockwise) centred at (cx, cy); corners = (bl, br, tr, tl) flags."""
    x0, x1, y0, y1 = cx - w / 2, cx + w / 2, cy - h / 2, cy + h / 2
    out = []
    for k, (ox, oy, a0, on) in enumerate(((x0 + r, y0 + r, math.pi, corners[0]), (x1 - r, y0 + r, 1.5 * math.pi, corners[1]),
                                          (x1 - r, y1 - r, 0.0, corners[2]), (x0 + r, y1 - r, 0.5 * math.pi, corners[3]))):
        if on:
            for i in range(n + 1):
                a = a0 + 0.5 * math.pi * i / n
                out.append((ox + math.cos(a) * r, oy + math.sin(a) * r))
        else:
            out.append(((x0, x1)[k in (1, 2)], (y0, y1)[k in (2, 3)]))
    return out


def prism_xz(kb, outline, y0, y1, mat, colr, r=0.02, segs=2):
    """A convex (x, z) outline extruded from y0 to y1 (headboards, panels, mirror backs)."""
    kb.prism([(x, y0, z) for x, z in outline], (0, y1 - y0, 0), mat, colr, r=r, segs=segs)


def prism_xy(kb, outline, z0, z1, mat, colr, r=0.02, segs=2):
    """A convex (x, y) outline extruded from z0 to z1 (platforms, shelves, tops)."""
    kb.prism([(x, y, z0) for x, y in outline], (0, 0, z1 - z0), mat, colr, r=r, segs=segs)


def closed(pts):
    return list(pts) + [pts[0]]


def padded_panel(kb, x0, x1, zb, top_fn, y, bump, mat, colr, nu=24, nv=14, facing=1):
    """A padded panel standing in the x/z plane at y (facing +Y, or -Y with facing=-1) from x0 to x1, bottom zb, its top
    edge following top_fn(x) (camelback / scallop / arch outlines).  bump(x, z, u, v) pushes it out (tufting, channels)."""
    tmp = bmesh.new()
    grid = []
    for i in range(nu + 1):
        u = i / nu; x = x0 + (x1 - x0) * u
        zt = top_fn(x)
        row = []
        for j in range(nv + 1):
            v = j / nv; z = zb + (zt - zb) * v
            dy = bump(x, z, u, v) if bump else 0.0
            row.append(tmp.verts.new((x, y + facing * dy, z)))
        grid.append(row)
    for i in range(nu):
        for j in range(nv):
            q = [grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]]       # normal -Y in this order
            tmp.faces.new(q[::-1] if facing > 0 else q)
    put(kb, tmp, mat, colr, True)


def edge_fade(u, v, eu=0.08, ev=0.1):
    """0 at the panel's border, 1 inside (keeps padding flush with the frame tube)."""
    a = min(1.0, min(u, 1 - u) / eu); b = min(1.0, min(v, 1 - v) / ev)
    return (a * b) ** 0.6


def outline_pts(x0, x1, zb, top_fn, n=40):
    """Points of a panel outline: up the left side, along top_fn, down the right side."""
    pts = [(x0, zb)]
    for i in range(n + 1):
        x = x0 + (x1 - x0) * i / n
        pts.append((x, top_fn(x)))
    pts.append((x1, zb))
    return pts


def quilt_shell(kb, c, half, mat, colr=(1, 1, 1, 1), n1=7.0, n2=5.0, uv_m=None, flare=0.035, res=(15, 17, 7)):
    """A quilt / duvet draped over a mattress: the upper half of a soft box (top at c.z + half.z, sides hanging straight
    down to c.z, open underneath), its sides flaring out a little at the hem.  With uv_m (repeats per metre) the UVs
    unfold continuously from the top down the sides and the foot, so a printed texture runs over the edges like fabric."""
    def lat(n):
        vals = [math.sin(0.5 * math.pi * (i / (n - 1) * 2 - 1)) for i in range(n)]
        return [round(v, 5) for v in vals]
    nz = res[2]
    zs = [round(-0.2 + 1.2 * (i / (nz - 1)), 5) for i in range(nz)]
    zs = sorted(set([0.0] + [z for z in zs if z > 0.001] + [-0.2]))
    hx, hy, hz = half

    def deform(p):
        t = max(0.0, 1 - p[2] / hz)
        k = 1 + flare * t * t
        return (p[0] * k, p[1] * (1 + flare * 0.6 * t * t) if p[1] > 0 else p[1], p[2])
    bm, _ = toylib.rbox(half, n1=n1, n2=n2, xs=lat(res[0]), ys=lat(res[1]), zs=zs, deform=deform)
    dead = [f for f in bm.faces if f.calc_center_median().z < -0.001]
    bmesh.ops.delete(bm, geom=dead, context='FACES_ONLY')
    for f in bm.faces:
        f.smooth = True
    uvfn = None
    if uv_m:
        def uvfn(co):
            x, y, z = co.x - c[0], co.y - c[1], co.z - c[2]
            d = max(0.0, hz - z)
            ax = (abs(x) / hx) ** 8; ay = (abs(y) / hy) ** 8; s = ax + ay + 1e-9
            if ay < 1e-6 and ax < 1e-6:
                s = 1.0
            u = x + math.copysign(d * ax / s, x); v = y + math.copysign(d * ay / s, y)
            return (-u * uv_m, -v * uv_m)
    kb.merge(bm, mat, colr, T(c), smooth=True, uvfn=uvfn)


def shell_hem(kb, c, half, colr, r=0.018, n1=7.0, flare=0.035, n=56, mat='M_Upholstery', back=True):
    """A piped hem round the bottom edge of a quilt_shell (coral border, cream binding)."""
    hx, hy = half[0] * (1 + flare), half[1]
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        ca, sa = math.cos(a), math.sin(a)
        x = hx * math.copysign(abs(ca) ** (2 / n1), ca)
        y = hy * math.copysign(abs(sa) ** (2 / n1), sa)
        if y > 0:
            y *= 1 + flare * 0.6
        pts.append((c[0] + x, c[1] + y, c[2] + r * 0.4))
    if back:
        tube(kb, closed(pts), r, mat, colr, sides=6, caps=False)
    else:
        i0 = min(range(n), key=lambda i: pts[i][0] if pts[i][1] < c[1] else 9)
        seq = [p for p in pts if p[1] > c[1] - half[1] * 0.85]
        seq.sort(key=lambda p: math.atan2(p[1] - c[1], p[0] - c[0]))
        tube(kb, seq, r, mat, colr, sides=6, caps=True)


def drape_path(xh, ztop, rc=0.07, zl=None, zr=None, n_c=4, n_top=7):
    """Centre line (x, z) of a throw lying across a bed top of half width xh at height ztop, hanging down the left side
    to zl and/or the right side to zr (None = it ends on the top at that side)."""
    pts = []
    if zl is not None:
        pts += [(-xh, zl), (-xh, (zl + ztop - rc) / 2), (-xh, ztop - rc)]
        pts += [(-xh + rc - math.cos(0.5 * math.pi * i / n_c) * rc, ztop - rc + math.sin(0.5 * math.pi * i / n_c) * rc) for i in range(1, n_c)]
    x0 = -xh + rc if zl is not None else -xh * 0.55
    x1 = xh - rc if zr is not None else xh * 0.55
    pts += [(x0 + (x1 - x0) * i / (n_top - 1), ztop) for i in range(n_top)]
    if zr is not None:
        pts += [(xh - rc + math.sin(0.5 * math.pi * i / n_c) * rc, ztop - rc + math.cos(0.5 * math.pi * i / n_c) * rc) for i in range(1, n_c)]
        pts += [(xh, ztop - rc), (xh, (zr + ztop - rc) / 2), (xh, zr)]
    return pts


def knit_across(kb, path, yc, width, colr, ribs=8, mat='M_Upholstery', fringe=(False, False), braid=True,
                tassels=(False, False), tassel_col=None, along='x'):
    """A chunky knit throw lying across the bed (along x), following path [(x, z), ...]; ribs run along it side by side
    in y.  fringe=(start, end) adds a hanging fringe at the start / end of the path; tassels=(start, end) big tassels."""
    rr = width / ribs * 0.62
    for i in range(ribs):
        oy = (i - (ribs - 1) / 2) * width / ribs
        pts = []
        for k, (x, z) in enumerate(path):
            w = 0.0
            if braid:
                w = rr * 0.18 * math.sin(k * 1.7 + i * 1.3)
            pts.append((x, yc + oy + w, z + (rr * 0.25 if i % 2 else 0)))
        if along == 'y':
            pts = [(q[1], q[0], q[2]) for q in pts]
        tube(kb, pts, rr, mat, shade(colr, -0.05 if i % 2 else 0.04), sides=6)
    for which, (fr, ts) in enumerate(zip(fringe, tassels)):
        if not (fr or ts):
            continue
        (xa, za), (xb, zb) = (path[0], path[1]) if which == 0 else (path[-1], path[-2])
        d = Vector((xa - xb, 0, za - zb)).normalized()
        if fr:
            cnt = ribs * 2
            for i in range(cnt):
                oy = (i - (cnt - 1) / 2) * width / cnt
                a = Vector((xa, yc + oy, za)) + d * rr * 0.5
                if along == 'y':
                    a = Vector((a.y, a.x, a.z))
                b = a + (Vector((d.y, d.x, d.z)) if along == 'y' else d) * 0.1
                kb.rod(tuple(a), tuple(b), rr * 0.38, mat, shade(colr, -0.03), n=5)
                kb.sphere(tuple(b), rr * 0.42, mat, shade(colr, -0.03), subdiv=1)
        if ts:
            tc = tassel_col or colr
            for i in range(4):
                oy = (i - 1.5) * width / 4.2
                a = Vector((xa, yc + oy, za)) + d * rr * 0.6
                kb.sphere(tuple(a), rr * 0.75, mat, tc, subdiv=1)
                lathe(kb, [(-0.11, 0), (-0.11, rr * 0.9), (-0.06, rr * 0.7), (-0.01, rr * 0.45), (0, 0)], mat, tc, segs=8,
                      c=tuple(a - Vector((0, 0, rr * 0.4))))


def pillow(kb, c, w, h, d, mat, colr, tilt=0.0, n=4.2, puff=0.75, flange=None):
    """A bed pillow / cushion standing up and leaning back by tilt: boxier than common.cushion (a rounded rectangle seen
    from the front) with pinched, thin edges; flange = colour of a flat piped border round it (pillow shams)."""
    def deform(p):
        x, y, z = p
        ex, ez = abs(x) / (w / 2), abs(z) / (h / 2)
        k = 1 - puff * 0.6 * (1 - (1 - ex ** 3) * (1 - ez ** 3)) ** 1.2
        return (x * (1 - 0.05 * ez * ez), y * max(0.18, k), z * (1 - 0.06 * ex * ex))
    with kb.at(T(c) @ Rx(-tilt)):
        soft(kb, (0, 0, 0), (w / 2, d / 2, h / 2), mat, colr, n, n, deform)
        if flange is not None:
            pts = rrect(0, 0, w * 0.97, h * 0.95, min(w, h) * 0.12, n=3)
            tube(kb, closed([(x, 0, z) for x, z in pts]), d * 0.09, mat, flange, sides=5, caps=False)


def bun_foot(kb, x, y, colr, mat='M_Wood', h=0.11, r=0.075, segs=12):
    lathe(kb, [(0, 0), (0, r * 0.7), (h * 0.18, r * 0.95), (h * 0.55, r), (h * 0.85, r * 0.8), (h, r * 0.62), (h, 0)],
          mat, colr, segs=segs, c=(x, y, 0))


def spiral(c, r0, r1, a0, turns, n=14, y=0.0, sx=1):
    """Points of a flat scroll spiral in the x/z plane at y (sx=-1 mirrors it)."""
    pts = []
    for i in range(n + 1):
        t = i / n
        a = a0 + turns * 2 * math.pi * t
        r = r0 + (r1 - r0) * t
        pts.append((c[0] + sx * math.cos(a) * r, y, c[1] + math.sin(a) * r))
    return pts


# ====================================================================== beds
@item('dept_bed_blue_floral_bed')
def blue_floral_bed(kb):
    """Cama con flores azules: a honey-wood platform bed with a round-cornered wood headboard framing a cream padded
    panel, floating round shelves either side (vase of eucalyptus / books and a toy sailboat), cream pillows, a blue
    cushion, a hydrangea quilt (print texture) and a blue braided knit throw with a fringe hanging off the left side."""
    honey = wood('#D79B5C'); honey_l = wood('#E3AD6E'); honey_d = wood('#B97F45')
    cream = col('#EFE3C8'); sheet = col('#F3EAD6'); blue = col('#7088A8')
    yb = -1.125
    # platform: a thick rounded wood tray with a recessed plinth
    prism_xy(kb, rrect(0, 0, 1.70, 2.10, 0.15), 0.0, 0.07, 'M_Wood', honey_d, r=0.02)
    prism_xy(kb, rrect(0, 0, 1.92, 2.25, 0.22, n=5), 0.06, 0.26, 'M_Wood', honey, r=0.05, segs=3)
    # headboard: wood back + cream padded panel + rounded wood rim
    hb = rrect(0, 0.72, 2.02, 1.10, 0.40, n=6, corners=(0, 0, 1, 1))
    prism_xz(kb, hb, yb, yb + 0.12, 'M_Wood', honey, r=0.03)
    pan = rrect(0, 0.76, 1.78, 0.92, 0.30, n=6, corners=(0, 0, 1, 1))
    prism_xz(kb, pan, yb + 0.10, yb + 0.165, 'M_Upholstery', cream, r=0.03, segs=3)
    rim = rrect(0, 0.76, 1.86, 0.98, 0.33, n=6, corners=(0, 0, 1, 1))
    loop = [(-0.93, 0.27)] + rim[2:][::-1] + [(0.93, 0.27)]          # up the left side, over the top, down the right
    tube(kb, [(x, yb + 0.125, z) for x, z in loop], 0.045, 'M_Wood', honey_l, sides=8)
    # mattress, quilt and the cream turn-down
    kb.rbox((0, -0.01, 0.39), (1.56, 1.96, 0.26), 'M_Upholstery', sheet, r=0.07, segs=3)
    quilt_shell(kb, (0, 0.33, 0.31), (0.81, 0.66, 0.235), tex_mat('T_DeptItem_bed_a_hydrangea'), uv_m=1.0)
    soft(kb, (0, -0.33, 0.535), (0.83, 0.075, 0.05), 'M_Upholstery', sheet, 4, 3)
    # pillows
    for sx in (-1, 1):
        pillow(kb, (sx * 0.38, -0.86, 0.74), 0.70, 0.46, 0.18, 'M_Upholstery', cream, tilt=0.28, flange=shade(cream, 0.04))
    pillow(kb, (0, -0.66, 0.68), 0.64, 0.32, 0.14, 'M_Upholstery', blue, tilt=0.22, flange=shade(blue, 0.08))
    # blue braided throw across the bed, the fringe hanging off the left side
    path = drape_path(0.86, 0.585, rc=0.06, zl=0.47, zr=0.27)
    knit_across(kb, path, 0.30, 0.56, blue, ribs=9, fringe=(False, True))
    # floating round shelves and their things
    for sx in (-1, 1):
        prism_xy(kb, rrect(sx * 0.985, -0.86, 0.27, 0.30, 0.12, corners=((1, 1, 1, 1))), 0.44, 0.50, 'M_Wood', honey_l, r=0.02)
        kb.rbox((sx * 0.985, -0.99, 0.38), (0.2, 0.06, 0.14), 'M_Wood', honey_d, r=0.02)
    # viewer's left (+x): cream vase with eucalyptus
    vx, vy = 0.985, -0.85
    lathe(kb, [(0, 0), (0, 0.04), (0.03, 0.058), (0.08, 0.052), (0.115, 0.024), (0.135, 0.026), (0.135, 0)], 'M_Ceramic',
          col('#EADFC6'), segs=14, c=(vx, vy, 0.5))
    rng = random.Random(4)
    for k, (dx, dz) in enumerate(((-0.12, 0.26), (0.0, 0.32), (0.13, 0.24), (-0.05, 0.2))):
        a = Vector((vx, vy, 0.62)); b = Vector((vx + dx, vy + rng.uniform(-0.03, 0.04), 0.62 + dz))
        kb.rod(tuple(a), tuple(b), 0.004, 'M_LeafBlob', col('#6D7F55'), n=4)
        for i in range(5):
            t = 0.35 + 0.65 * i / 4
            p = a.lerp(b, t)
            for s in (-1, 1):
                kb.sphere((p.x + s * 0.022, p.y, p.z + 0.006), 0.019, 'M_LeafBlob', col('#86A47C') if i % 2 else col('#77956E'),
                          subdiv=1, scale=(1, 0.4, 0.85))
    # viewer's right (-x): two books and a little sailboat
    bx, by = -0.985, -0.85
    kb.rbox((bx, by, 0.515), (0.17, 0.13, 0.03), 'M_Paper', col('#7E95AE'), r=0.004, segs=1)
    kb.rbox((bx + 0.005, by, 0.545), (0.15, 0.12, 0.03), 'M_Paper', col('#E8DCC2'), r=0.004, segs=1)
    kb.sphere((bx, by, 0.585), 0.06, 'M_Wood', wood('#C8873F'), subdiv=2, scale=(1.1, 0.35, 0.4))
    kb.rod((bx, by, 0.58), (bx, by, 0.76), 0.004, 'M_Wood', honey_d, n=5)
    kb.prism([(bx + 0.005, by - 0.004, 0.6), (bx + 0.06, by - 0.004, 0.6), (bx + 0.005, by - 0.004, 0.75)], (0, 0.008, 0),
             'M_Canvas', col('#F2E9D8'))
    kb.prism([(bx - 0.005, by - 0.004, 0.62), (bx - 0.005, by - 0.004, 0.72), (bx - 0.045, by - 0.004, 0.62)], (0, 0.008, 0),
             'M_Canvas', col('#F2E9D8'))
    return dict(use='bed', seats=[[-0.4, -0.1, 0.56], [0.4, -0.1, 0.56]])


@item('dept_bed_sage_luxury_bed')
def sage_luxury_bed(kb):
    """Cama de lujo con detalles en verde salvia: a walnut camelback headboard (double moulding) with a diamond-tufted
    cream panel, walnut rails on turned bun feet, a puffy cream comforter, cream / sage / burnt-orange cushions and an
    olive cable-knit throw with cream tassels hanging both sides."""
    walnut = wood('#6E3B22'); walnut_l = wood('#83492B'); walnut_d = wood('#58301C')
    cream = col('#F1DDBA'); cream_l = col('#F5E6C9'); sage = col('#8C9459'); orange = col('#C8653A')
    yb = -1.13
    W = 0.94

    def top(x):
        t = abs(x) / W
        pts = [(0, 1.60), (0.22, 1.56), (0.45, 1.40), (0.62, 1.42), (0.78, 1.38), (0.92, 1.22), (1.0, 1.02)]
        for (t0, z0), (t1, z1) in zip(pts[:-1], pts[1:]):
            if t <= t1:
                s = (t - t0) / (t1 - t0)
                s = s * s * (3 - 2 * s)
                return z0 + (z1 - z0) * s
        return pts[-1][1]
    zb = 0.32
    # back board (flat walnut) and the tufted cream panel in front
    padded_panel(kb, -W, W, zb, top, yb, None, 'M_Wood', walnut_d, nu=26, nv=4, facing=-1)
    ti = lambda x: top(x / 0.94 * W) - 0.075
    Wi = W - 0.07
    btn = []
    for row, (z, cols) in enumerate(((0.92, 5), (1.13, 4), (1.34, 3))):
        for i in range(cols):
            btn.append(((i - (cols - 1) / 2) * 0.34, z))

    def tuft(x, z, u, v):
        d = min(math.hypot(x - bx, (z - bz) * 1.15) for bx, bz in btn)
        return 0.012 + 0.055 * min(1.0, d / 0.17) ** 0.7 * edge_fade(u, v, 0.06, 0.08)
    padded_panel(kb, -Wi, Wi, zb, lambda x: top(x * W / Wi) - 0.07, yb + 0.05, tuft, 'M_Upholstery', cream, nu=30, nv=18)
    for bx, bz in btn:
        if bz < top(bx) - 0.12:
            kb.sphere((bx, yb + 0.067, bz), 0.018, 'M_Upholstery', shade(cream, -0.06), subdiv=1)
    # the double moulding round the camelback outline
    o = outline_pts(-W, W, zb, top, n=40)
    tube(kb, [(x, yb + 0.04, z) for x, z in o], 0.055, 'M_Wood', walnut, sides=8)
    oi = outline_pts(-Wi, Wi, zb, lambda x: top(x * W / Wi) - 0.07, n=40)
    tube(kb, [(x, yb + 0.06, z) for x, z in oi], 0.022, 'M_Wood', walnut_l, sides=6)
    # rails and feet
    L0, L1 = yb + 0.04, 1.09
    for sx in (-1, 1):
        kb.rbox((sx * 0.85, (L0 + L1) / 2, 0.26), (0.07, L1 - L0, 0.15), 'M_Wood', walnut, r=0.025)
        bun_foot(kb, sx * 0.83, L1 - 0.06, walnut_l, h=0.2, r=0.075)
        bun_foot(kb, sx * 0.83, yb + 0.1, walnut_l, h=0.2, r=0.07)
    kb.rbox((0, L1 - 0.035, 0.26), (1.77, 0.07, 0.16), 'M_Wood', walnut, r=0.03)
    kb.rbox((0, L1 - 0.0, 0.26), (1.7, 0.02, 0.04), 'M_Wood', walnut_l, r=0.008)
    # mattress + puffy comforter
    kb.rbox((0, -0.04, 0.37), (1.5, 1.86, 0.12), 'M_Upholstery', cream_l, r=0.04)
    quilt_shell(kb, (0, -0.0, 0.33), (0.88, 1.06, 0.30), 'M_Upholstery', cream, n1=5, n2=3.2, flare=0.03)
    soft(kb, (0, -0.38, 0.625), (0.86, 0.11, 0.045), 'M_Upholstery', cream_l, 4, 3)
    # cushions: two big cream, two sage, one burnt-orange lumbar
    for sx in (-1, 1):
        pillow(kb, (sx * 0.42, -0.86, 0.86), 0.78, 0.52, 0.2, 'M_Upholstery', cream_l, tilt=0.25, flange=cream)
        pillow(kb, (sx * 0.31, -0.72, 0.81), 0.44, 0.38, 0.14, 'M_Upholstery', sage, tilt=0.2, flange=shade(sage, -0.06))
    pillow(kb, (0, -0.6, 0.77), 0.46, 0.30, 0.13, 'M_Upholstery', orange, tilt=0.15)
    # olive knit throw with cream tassels both ends
    path = drape_path(0.93, 0.665, rc=0.07, zl=0.4, zr=0.4)
    knit_across(kb, path, 0.3, 0.5, sage, ribs=7, tassels=(True, True), tassel_col=col('#EBD7B2'))
    return dict(use='bed', seats=[[-0.4, -0.1, 0.63], [0.4, -0.1, 0.63]])


@item('dept_bed_coral_flower_bed')
def coral_flower_bed(kb):
    """Cama de madera con flores coral: a dark wood spindle bed - four square posts with ball finials and bun feet, an
    arched planked headboard and a low footboard - with a cream turn-down blanket, cream and burnt-orange pillows and a
    quilted coral-flower bedspread (print texture) with a coral binding."""
    wd = wood('#6A3E24'); wl = wood('#7E4A2C'); wdd = wood('#55301C')
    cream = col('#F4E4C4'); orange = col('#D07A45'); coral = col('#EB9470')
    X, Y = 0.76, 1.04
    # posts: head posts tall, foot posts low; round bun feet and ball finials
    for sy, h in ((-1, 1.22), (1, 0.70)):
        for sx in (-1, 1):
            x, y = sx * X, sy * Y
            bun_foot(kb, x, y, wl, h=0.09, r=0.07)
            kb.rbox((x, y, 0.09 + (h - 0.09) / 2), (0.1, 0.1, h - 0.09), 'M_Wood', wd, r=0.02)
            lathe(kb, [(0, 0), (0, 0.066), (0.03, 0.066), (0.045, 0.05), (0.05, 0)], 'M_Wood', wl, segs=12, c=(x, y, h))
            kb.sphere((x, y, h + 0.1), 0.068, 'M_Wood', wl, subdiv=2)
    # arched headboard: vertical planks under an arched top rail
    def arch(x):
        t = x / (X - 0.05)
        return 0.98 + 0.26 * math.sqrt(max(0.0, 1 - t * t))
    n = 8; x0, x1 = -X + 0.05, X - 0.05; pw = (x1 - x0) / n
    for i in range(n):
        cx = x0 + pw * (i + 0.5)
        zt = min(arch(cx - pw / 2), arch(cx + pw / 2)) - 0.02
        kb.rbox((cx, -Y, (0.42 + zt) / 2), (pw - 0.012, 0.045, zt - 0.42), 'M_Wood', wd if i % 2 else shade(wd, 0.05), r=0.008, segs=1)
    kb.rbox((0, -Y - 0.012, 0.6), (2 * X - 0.1, 0.03, 0.36), 'M_Wood', wdd, r=0.006, segs=1)
    pts = [(x, -Y, arch(x)) for x in [x0 + (x1 - x0) * i / 20 for i in range(21)]]
    tube(kb, [(x0 - 0.02, -Y, 0.98)] + pts + [(x1 + 0.02, -Y, 0.98)], 0.045, 'M_Wood', wl, sides=8)
    kb.rbox((0, -Y, 0.44), (2 * X - 0.06, 0.07, 0.08), 'M_Wood', wd, r=0.02)
    # footboard and side rails
    kb.rbox((0, Y, 0.38), (2 * X - 0.06, 0.06, 0.2), 'M_Wood', wd, r=0.02)
    kb.rbox((0, Y + 0.02, 0.5), (2 * X - 0.04, 0.05, 0.05), 'M_Wood', wl, r=0.02)
    kb.rbox((0, Y, 0.26), (2 * X - 0.06, 0.05, 0.05), 'M_Wood', wl, r=0.015)
    for sx in (-1, 1):
        kb.rbox((sx * X, 0, 0.3), (0.06, 2 * Y - 0.06, 0.14), 'M_Wood', wd, r=0.02)
    # mattress, cream blanket, quilt
    kb.rbox((0, 0, 0.44), (1.42, 1.98, 0.22), 'M_Upholstery', cream, r=0.06, segs=3)
    quilt_shell(kb, (0, 0.24, 0.33), (0.73, 0.76, 0.25), tex_mat('T_DeptItem_bed_a_coralquilt'), uv_m=0.95, flare=0.03)
    shell_hem(kb, (0, 0.24, 0.33), (0.73, 0.76), coral, r=0.022, flare=0.03)
    soft(kb, (0, -0.55, 0.575), (0.75, 0.13, 0.055), 'M_Quilt', cream, 4, 3)
    # pillows
    for sx in (-1, 1):
        pillow(kb, (sx * 0.34, -0.86, 0.78), 0.64, 0.44, 0.18, 'M_Quilt', col('#F3E2C0'), tilt=0.25)
    pillow(kb, (0, -0.68, 0.73), 0.50, 0.33, 0.13, 'M_Upholstery', orange, tilt=0.18)
    return dict(use='bed', seats=[[-0.35, -0.1, 0.58], [0.35, -0.1, 0.58]])


@item('dept_bed_pink_scallop_bed')
def pink_scallop_bed(kb):
    """Imagen 13 nov (pink scalloped bed): a dusty-pink channel-tufted headboard with a scalloped shell outline and a fat
    cream piping, a pink upholstered base with cream piping on cream bun feet, a cream duvet, a tan channel-quilted band,
    a cream fringed throw over the front-right corner, cream pillows and pink cushions with cream flower embroidery."""
    pink = col('#C9776B'); pink_d = shade(pink, -0.08); cream = col('#F3DDB8'); cream_l = col('#F6E7CC')
    tan = col('#D79A68'); yb = -1.12
    W = 0.96
    lobes = [(-0.80, 0.18, 1.06, 0.16), (-0.54, 0.16, 1.30, 0.17), (-0.27, 0.15, 1.46, 0.16), (0.0, 0.15, 1.53, 0.15),
             (0.27, 0.15, 1.46, 0.16), (0.54, 0.16, 1.30, 0.17), (0.80, 0.18, 1.06, 0.16)]

    def top(x):
        best = 0.9
        for xc, hw, zc, hk in lobes:
            t = (x - xc) / hw
            if abs(t) < 1:
                best = max(best, zc + hk * math.sqrt(1 - t * t))
        return best
    zb = 0.36
    padded_panel(kb, -W, W, zb, top, yb, None, 'M_Upholstery', pink_d, nu=42, nv=4, facing=-1)
    edges = [-W] + [(lobes[i][0] + lobes[i + 1][0]) / 2 for i in range(len(lobes) - 1)] + [W]

    def channel(x, z, u, v):
        for a, b in zip(edges[:-1], edges[1:]):
            if a <= x <= b:
                s = (x - a) / (b - a)
                break
        return 0.015 + 0.06 * math.sin(math.pi * s) ** 0.6 * edge_fade(u, v, 0.03, 0.06)
    Wi = W - 0.05
    padded_panel(kb, -Wi, Wi, zb, lambda x: top(x * W / Wi) - 0.06, yb + 0.05, channel, 'M_Upholstery', pink,
                 nu=56, nv=16)
    for x, z in ((-0.4, 1.3), (0.0, 1.38), (0.4, 1.3)):
        kb.sphere((x, yb + 0.07, z), 0.02, 'M_Upholstery', cream, subdiv=1)
    o = outline_pts(-W, W, zb, top, n=70)
    tube(kb, [(x, yb + 0.04, z) for x, z in o], 0.05, 'M_Upholstery', cream, sides=8)
    # upholstered base with piping, cream bun feet
    for sx in (-1, 1):
        for y in (-0.92, 0.94):
            bun_foot(kb, sx * 0.8, y, cream, mat='M_Paint', h=0.1, r=0.07)
    kb.rbox((0, -0.0, 0.24), (1.92, 2.08, 0.28), 'M_Upholstery', pink, r=0.09, segs=3)
    base_top = [(x, y) for x, y in rrect(0, 0.0, 1.86, 2.02, 0.09)]
    tube(kb, closed([(x, y, 0.385) for x, y in base_top]), 0.016, 'M_Upholstery', cream, sides=6, caps=False)
    # duvet, tan quilted band, turn-down
    kb.rbox((0, -0.04, 0.43), (1.66, 1.86, 0.12), 'M_Upholstery', cream_l, r=0.04)
    quilt_shell(kb, (0, 0.02, 0.38), (0.90, 1.04, 0.255), 'M_Upholstery', cream, n1=5, n2=3.2, flare=0.025)
    soft(kb, (0, -0.4, 0.635), (0.86, 0.1, 0.04), 'M_Upholstery', cream_l, 4, 3)
    path = drape_path(0.93, 0.66, rc=0.07, zl=0.42, zr=0.42)
    for k, yc in enumerate((-0.08, 0.03, 0.14, 0.25)):
        tube(kb, [(x, yc, z + 0.01 * math.sin(k + x * 3)) for x, z in path], 0.055, 'M_Quilt', shade(tan, 0.04 if k % 2 else -0.03), sides=8)
    # cream fringed throw over the front-right corner
    yf, zt_, rc = 1.1, 0.69, 0.07
    tp = [(0.1, zt_), (0.4, zt_), (0.7, zt_ + 0.005), (yf - rc, zt_)]
    tp += [(yf - rc + math.sin(0.5 * math.pi * i / 4) * rc, zt_ - rc + math.cos(0.5 * math.pi * i / 4) * rc) for i in range(1, 4)]
    tp += [(yf, zt_ - rc), (yf + 0.01, 0.5), (yf + 0.02, 0.4)]
    knit_across(kb, tp, -0.5, 0.46, col('#F1E0BF'), ribs=7, fringe=(False, True), braid=False, along='y')
    knit_across(kb, [(0.12, zt_ + 0.03), (0.2, zt_ + 0.05), (0.3, zt_ + 0.03)], -0.5, 0.46, col('#EAD6B0'), ribs=7, braid=False, along='y')
    # pillows: cream, then pink with cream embroidered flowers
    for sx in (-1, 1):
        pillow(kb, (sx * 0.42, -0.86, 0.88), 0.76, 0.52, 0.2, 'M_Upholstery', cream, tilt=0.25, flange=cream_l)
        cx, cy, cz, tilt = sx * 0.36, -0.7, 0.81, 0.2
        pillow(kb, (cx, cy, cz), 0.52, 0.36, 0.14, 'M_Upholstery', pink, tilt=tilt, flange=cream)
        with kb.at(T((cx, cy, cz)) @ Rx(-tilt)):
            fy = 0.068
            kb.rod((-0.12, fy, -0.05), (0.1, fy, 0.03), 0.006, 'M_Upholstery', col('#D9B98A'), n=4)
            for lx, lz in ((-0.07, -0.05), (-0.02, 0.0), (0.05, -0.02), (0.1, 0.06), (-0.1, -0.01)):
                kb.sphere((lx, fy, lz), 0.022, 'M_Upholstery', col('#A9A774'), subdiv=1, scale=(1.4, 0.35, 0.7))
            for fx, fz, fr in ((-0.03, 0.04, 0.032), (0.07, 0.0, 0.025)):
                flower(kb, (fx, fy, fz), fr * 1.3, cream, col('#E6B46E'), petals=5, mat='M_Upholstery', normal=(0, 1, 0))
    return dict(use='bed', seats=[[-0.4, -0.1, 0.64], [0.4, -0.1, 0.64]])


# ====================================================================== appliances
@item('dept_bed_dehumidifier')
def dehumidifier(kb):
    """Deshumidificador: a cream rounded cabinet on four dark casters, a coral front panel with the glowing humidity ring
    (texture + glow ring), a louvred grey vent and a control strip with round buttons on top."""
    body = col('#F2E8DC'); coral = col('#E59A88'); grey = col('#CFC7BE'); dark = col('#3A3634')
    w, d, z0, h = 0.34, 0.25, 0.065, 0.50
    zt = z0 + h
    kb.rbox((0, 0, z0 + h / 2), (w, d, h), 'M_Paint', body, r=0.05, segs=3)
    pw, ph = w - 0.05, h - 0.075
    pz = z0 + 0.03 + ph / 2
    kb.rbox((0, d / 2 - 0.004, pz), (pw, 0.014, ph), 'M_Paint', coral, r=0.028, segs=3)
    dz = pz + ph / 2 - 0.105
    rd = 0.06
    m = tex_mat('T_DeptItem_bed_a_humidity')
    for i in range(24):
        a0, a1 = 2 * math.pi * i / 24, 2 * math.pi * (i + 1) / 24
        pts = [(0, d / 2 + 0.0035, dz), (math.cos(a1) * rd, d / 2 + 0.0035, dz + math.sin(a1) * rd),
               (math.cos(a0) * rd, d / 2 + 0.0035, dz + math.sin(a0) * rd)]          # wound to face +Y (no flip)
        uv = lambda p: (0.5 - p[0] / rd * 0.455, 0.5 + (p[2] - dz) / rd * 0.455)
        kb.face(pts, m, (1, 1, 1, 1), uvs=[uv(p) for p in pts])
    ring(kb, (0, d / 2 + 0.004, dz), rd, 0.0028, 'M_LampGlow', col('#FFEBD6'), n=24, plane='xz', sides=4)
    # top: louvred vent (front) and control strip with buttons (back)
    kb.rbox((0, 0.035, zt - 0.002), (0.23, 0.075, 0.008), 'M_Paint', shade(grey, -0.35), r=0.003, segs=1)
    for i in range(4):
        kb.rbox((0, 0.008 + i * 0.018, zt + 0.003), (0.22, 0.01, 0.008), 'M_Paint', grey, r=0.003, segs=1)
    kb.rbox((0, -0.045, zt + 0.0005), (0.23, 0.045, 0.006), 'M_Paint', grey, r=0.003, segs=1)
    for x in (-0.08, -0.027, 0.027, 0.08):
        kb.rcyl((x, -0.045, zt + 0.003), 0.011, 0.005, 'M_Paint', col('#FBF7F1'), n=10)
        kb.rcyl((x, -0.045, zt + 0.0075), 0.0045, 0.0015, 'M_Paint', dark, n=6)
    for x, c in ((-0.054, '#F3D36A'), (0.0, '#BFE8B0'), (0.054, '#F3D36A')):
        kb.sphere((x, -0.045, zt + 0.004), 0.0035, 'M_LampGlow', col(c), subdiv=1)
    # casters
    for sx in (-1, 1):
        for sy in (-1, 1):
            x, y = sx * (w / 2 - 0.05), sy * (d / 2 - 0.05)
            kb.rcyl((x, y, z0 - 0.022), 0.012, 0.022, 'M_Paint', dark, n=8)
            kb.rcyl((x - 0.012, y, 0.03), 0.03, 0.024, 'M_Paint', dark, n=12, axis='x')
    return {}


@item('dept_bed_tv_console')
def tv_console(kb):
    """Televisor y consola: a slim dark wall TV (glossy black screen in a rounded espresso frame) above a long floating
    peach-cream console with fluted ends, two flat drawer fronts and an open centre niche lit warm from inside."""
    peach = col('#F2D3AE'); peach_d = shade(peach, -0.06); frame = col('#3A2E2A'); screen = col('#161314')
    W, D, H, zc = 1.92, 0.36, 0.22, 0.35
    zt = zc + H
    nw, nd = 0.84, 0.22                     # niche width and depth
    side = (W - nw) / 2
    for sx in (-1, 1):
        kb.rbox((sx * (nw / 2 + side / 2), D / 2, zc + H / 2), (side, D, H), 'M_Paint', peach, r=0.03, segs=3)
    kb.rbox((0, D / 2, zt - 0.025), (nw + 0.06, D, 0.05), 'M_Paint', peach, r=0.015, segs=2)
    kb.rbox((0, D / 2, zc + 0.02), (nw + 0.06, D, 0.04), 'M_Paint', peach, r=0.015, segs=2)
    kb.rbox((0, (D - nd) / 2, zc + H / 2), (nw + 0.02, D - nd, H - 0.06), 'M_Paint', peach_d, r=0.005, segs=1)
    kb.rbox((0, D / 2 + 0.004, zt - 0.008), (W + 0.02, D + 0.008, 0.026), 'M_Paint', shade(peach, 0.03), r=0.012, segs=2)
    # the lit niche: glowing back wall, warm-lit floor, LED strip under the top
    yb = D - nd
    kb.face([(-nw / 2, yb + 0.002, zc + 0.04), (nw / 2, yb + 0.002, zc + 0.04), (nw / 2, yb + 0.002, zt - 0.05),
             (-nw / 2, yb + 0.002, zt - 0.05)], 'M_LampGlow', col('#EE9A45'), out=(0, 1, 0))
    kb.face([(-nw / 2, yb, zc + 0.041), (nw / 2, yb, zc + 0.041), (nw / 2, D, zc + 0.041), (-nw / 2, D, zc + 0.041)],
            'M_LampGlow', col('#F4B061'), out=(0, 0, 1))
    kb.rbox((0, D - 0.03, zt - 0.056), (nw - 0.02, 0.016, 0.008), 'M_LampGlow', col('#FFE3A8'), r=0.002, segs=1)
    fy = D + 0.002
    for sx in (-1, 1):
        for i in range(7):
            x = sx * (W / 2 - 0.028 - i * 0.02)
            kb.rcyl((x, fy - 0.006, zc + 0.03), 0.0105, H - 0.07, 'M_Paint', peach_d if i % 2 else peach, n=8)
        kb.rbox((sx * 0.6, fy - 0.003, zc + H / 2 - 0.004), (0.36, 0.012, H - 0.05), 'M_Paint', shade(peach, 0.02), r=0.006, segs=1)
    # TV
    tw, th, tz = 1.12, 0.60, zt + 0.17
    kb.rbox((0, 0.02, tz + th / 2), (tw, 0.04, th), 'M_Paint', frame, r=0.025, segs=3)
    kb.rbox((0, 0.041, tz + th / 2 + 0.005), (tw - 0.04, 0.004, th - 0.045), 'M_Paint', screen, r=0.006, segs=1)
    kb.rbox((0, 0.042, tz + 0.008), (0.06, 0.004, 0.006), 'M_Metal', STEEL_D, r=0.001, segs=1)
    return dict(surfaceTop=zt, surfaceRect=[-W / 2 + 0.05, 0.03, W / 2 - 0.05, D - 0.02])


@item('dept_bed_diffuser_trio')
def diffuser_trio(kb):
    """Trio de difusores: a cream oval ceramic tray with loop handles, little ball feet, a scalloped sage rim line and a
    painted sprig, holding three reed diffusers - a round clear bottle with a gold collar (left), a tall clear one with a
    cream sola flower, and an amber one (right) - each with a fan of reeds."""
    cream = col('#F2E4C8'); sage = col('#93A273'); reed = col('#E6C38C'); reed_d = col('#D6AA6E')
    sy = 0.45; RT = 0.245
    with kb.at(S(1, sy, 1)):
        lathe(kb, [(0.012, 0), (0.012, RT - 0.03), (0.016, RT - 0.015), (0.04, RT - 0.002), (0.048, RT - 0.006), (0.046, RT - 0.02),
                   (0.026, RT - 0.03), (0.026, 0)], 'M_Ceramic', cream, segs=32)
        pts = [(math.cos(a) * (RT - 0.003), math.sin(a) * (RT - 0.003), 0.032 + 0.004 * math.cos(a * 14)) for a in [2 * math.pi * i / 64 for i in range(64)]]
        tube(kb, closed(pts), 0.0035, 'M_Paint', sage, sides=4, caps=False)
    for sx in (-1, 1):
        ring(kb, (sx * (RT + 0.022), 0, 0.044), (0.034, 0.026), 0.009, 'M_Ceramic', cream, n=12, plane='xz', sides=6)
        for yy in (-1, 1):
            kb.sphere((sx * 0.16, yy * 0.055, 0.008), 0.014, 'M_Ceramic', cream, subdiv=1)
    fy = (RT - 0.004) * sy + 0.004
    for s in (-1, 1):
        for i in range(4):
            kb.sphere((s * (0.035 + i * 0.022), fy, 0.024 + 0.003 * (i % 2)), 0.008, 'M_Paint', sage, subdiv=1, scale=(1.5, 0.35, 0.7))
    flower(kb, (0, fy + 0.002, 0.024), 0.016, col('#D98E4E'), col('#E7B060'), petals=4, normal=(0, 1, 0))
    z0 = 0.026
    rng = random.Random(9)
    rnd = [(0, 0), (0, 0.05), (0.008, 0.06), (0.05, 0.063), (0.085, 0.052), (0.105, 0.03), (0.112, 0.022), (0.135, 0.022), (0.135, 0)]
    rnd_l = [(0.004, 0), (0.004, 0.054), (0.012, 0.058), (0.06, 0.058), (0.068, 0.056), (0.068, 0)]
    tall = [(0, 0), (0, 0.046), (0.006, 0.05), (0.1, 0.05), (0.118, 0.036), (0.124, 0.022), (0.145, 0.022), (0.145, 0)]
    tall_l = [(0.004, 0), (0.004, 0.042), (0.01, 0.046), (0.085, 0.046), (0.085, 0)]
    specs = [(0.148, rnd, rnd_l, col('#F4E6B4'), col('#EFC95E'), GOLD), (0.0, tall, tall_l, col('#F3EDD6'), col('#F1DC98'), None),
             (-0.148, rnd, rnd_l, col('#C47A3A'), col('#A9561F'), None)]
    for x, prof, liq, glass, liquid, collar in specs:
        lathe(kb, prof, 'M_GlassClear', glass, segs=18, c=(x, 0, z0))
        lathe(kb, liq, 'M_Paint', liquid, segs=16, c=(x, 0, z0))
        top = z0 + prof[-2][0]
        if collar is not None:
            kb.rcyl((x, 0, top - 0.024), 0.026, 0.03, 'M_Metal', collar, n=16)
        else:
            kb.rcyl((x, 0, top - 0.008), 0.026, 0.01, 'M_GlassClear', shade(glass, -0.05), n=16)
        nre = 8 if prof is rnd else 6
        for k in range(nre):
            a = -0.5 + k / (nre - 1)
            tip = (x + a * 0.16 + rng.uniform(-0.01, 0.01), rng.uniform(-0.035, 0.035), top + rng.uniform(0.19, 0.24))
            base = (x + a * 0.014, 0.0, z0 + 0.012)
            kb.rod(base, tip, 0.0042, 'M_Paint', reed if k % 2 else reed_d, n=5)
        if prof is tall:
            fz = top + 0.15
            for k in range(3):
                kb.rod((x, 0, top), (x + (k - 1) * 0.008, 0, fz), 0.003, 'M_Paint', reed, n=4)
            for layer, (rr, zz, n_) in enumerate(((0.046, 0.0, 12), (0.033, 0.012, 10), (0.019, 0.024, 7))):
                for k in range(n_):
                    a = 2 * math.pi * (k + layer * 0.5) / n_
                    kb.sphere((x + math.cos(a) * rr * 0.6, math.sin(a) * rr * 0.6, fz + zz), rr * 0.5, 'M_Paint',
                              shade(col('#F4E4C0'), -0.03 * layer), subdiv=1, scale=(1, 1, 0.45))
            kb.sphere((x, 0, fz + 0.03), 0.011, 'M_Paint', col('#EED9A8'), subdiv=1)
    return {}


@item('dept_bed_ceiling_fan')
def ceiling_fan(kb):
    """Ventilador de techo: an oil-rubbed bronze canopy, downrod and motor housing, five wood blades on bronze irons, and
    a cream rattan bowl light kit with a warm bulb, a bronze finial and two pull chains."""
    bronze = col('#5B4532'); bronze_l = col('#73583F'); blade = wood('#B87947'); blade_l = wood('#C98A55')
    rattan = col('#EEDCB8')
    lathe(kb, [(0, 0), (0, 0.07), (-0.02, 0.075), (-0.06, 0.06), (-0.075, 0.03), (-0.08, 0)], 'M_Metal', bronze, segs=18)
    kb.rcyl((0, 0, -0.19), 0.016, 0.12, 'M_Metal', bronze_l, n=10)
    lathe(kb, [(-0.17, 0), (-0.17, 0.05), (-0.185, 0.13), (-0.2, 0.16), (-0.24, 0.17), (-0.265, 0.165), (-0.28, 0.14),
               (-0.3, 0.1), (-0.31, 0)], 'M_Metal', bronze, segs=24)
    for i in range(14):
        a = 2 * math.pi * i / 14
        kb.rbox((math.cos(a) * 0.168, math.sin(a) * 0.168, -0.235), (0.012, 0.03, 0.02), 'M_Metal', shade(bronze, -0.35), r=0.003, segs=1, rot=a)
    # blades on irons, slightly pitched
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        with kb.at(Rz(a)):
            kb.rbox((0.2, 0, -0.268), (0.16, 0.05, 0.016), 'M_Metal', bronze_l, r=0.006, segs=1)
            kb.rbox((0.27, 0, -0.278), (0.1, 0.075, 0.014), 'M_Metal', bronze, r=0.006, segs=1)
            with kb.at(T((0.48, 0, -0.29)) @ Rx(0.12)):
                prism_xy(kb, rrect(0, 0, 0.46, 0.165, 0.07, corners=(0, 1, 1, 0)), -0.007, 0.007, 'M_Wood',
                         blade if i % 2 else blade_l, r=0.005, segs=1)
    # light kit: bronze cap, rattan bowl cage, bulb, finial, pull chains
    lathe(kb, [(-0.30, 0.09), (-0.32, 0.1), (-0.335, 0.09), (-0.34, 0)], 'M_Metal', bronze_l, segs=16)
    c = (0, 0, -0.43); R = 0.155
    prof = [(R * 1.0, 0.09), (R * 0.98, 0.06), (R * 0.9, 0.02), (R * 0.75, -0.02), (R * 0.5, -0.048), (R * 0.22, -0.06)]
    for k in range(20):
        a = 2 * math.pi * k / 20
        tube(kb, [(math.cos(a) * r, math.sin(a) * r, c[2] + z) for r, z in prof], 0.0055, 'M_Paint', rattan, sides=4)
    for r, z in ((R * 1.0, 0.09), (R * 0.95, 0.04), (R * 0.85, 0.0), (R * 0.62, -0.035), (R * 0.25, -0.058)):
        ring(kb, (0, 0, c[2] + z), r + 0.004, 0.006 if z in (0.09, -0.058) else 0.004, 'M_Paint', shade(rattan, -0.05), n=24, sides=4)
    bulb(kb, (0, 0, -0.42), 0.055)
    kb.rcyl((0, 0, -0.39), 0.028, 0.05, 'M_Metal', bronze_l, n=10)
    lathe(kb, [(-0.485, 0), (-0.485, 0.03), (-0.495, 0.025), (-0.505, 0.012), (-0.515, 0)], 'M_Metal', bronze_l, segs=12)
    for sx in (-1, 1):
        x = sx * 0.08
        kb.rod((x, 0.02, -0.46), (x, 0.02, -0.55), 0.002, 'M_Metal', bronze_l, n=4)
        lathe(kb, [(-0.58, 0), (-0.575, 0.009), (-0.56, 0.011), (-0.55, 0.004), (-0.548, 0)], 'M_Metal', bronze, segs=8, c=(x, 0.02, 0))
    return {}


# ====================================================================== decor
@item('dept_bed_ivory_oval_rug')
def ivory_oval_rug(kb):
    """Alfombra ovalada: a soft, fluffy ivory oval rug with a plump rolled edge (woolly M_Rug)."""
    ivory = col('#F2E6D2')
    R = 0.95
    with kb.at(S(1, 0.66, 1)):
        lathe(kb, [(0, 0), (0, R * 0.97), (0.006, R * 0.995), (0.018, R), (0.028, R * 0.99), (0.036, R * 0.965),
                   (0.04, R * 0.92), (0.038, R * 0.6), (0.04, 0)], 'M_Upholstery', ivory, segs=48)
    rng = random.Random(3)
    for i in range(70):
        a = 2 * math.pi * i / 70 + rng.uniform(-0.02, 0.02)
        kb.sphere((math.cos(a) * R * 0.955, math.sin(a) * R * 0.66 * 0.955, 0.026), 0.02, 'M_Upholstery', shade(ivory, rng.uniform(-0.04, 0.02)),
                  subdiv=1, scale=(1, 1, 0.7))
    return {}


@item('dept_bed_lit_wood_arch')
def lit_wood_arch(kb):
    """Arco de madera con iluminacion calida: a thin (12 cm) arched feature panel that stands against a wall - a cream
    arch frame, a warm LED strip glowing round its inner edge, and light-oak vertical slats over a dark backing."""
    cream = col('#F3E6D4'); oak = wood('#DCAE74'); back = wood('#5E3B22'); glow = col('#FFD58A')
    Wo, Ho, so = 0.94, 2.1, 0.86          # outer half width, top, vertical radius of the arch
    Wi, Hi = 0.80, 1.98
    si = so - 0.08

    def curve(hw, top, sr, n_arc=28):
        zs = top - sr
        pts = [(-hw, 0.0), (-hw, zs * 0.5)]
        pts += [(-hw, zs)] + [(math.cos(math.pi - math.pi * i / n_arc) * hw, zs + math.sin(math.pi * i / n_arc) * sr) for i in range(1, n_arc)] + [(hw, zs)]
        pts += [(hw, zs * 0.5), (hw, 0.0)]
        return pts
    y0, y1 = -0.06, 0.06

    def band(A, B, ya, yb, mat, colr, soften=0.0):
        tmp = bmesh.new()
        fa = [tmp.verts.new((x, yb, z)) for x, z in A]; fb = [tmp.verts.new((x, yb, z)) for x, z in B]
        ba = [tmp.verts.new((x, ya, z)) for x, z in A]; bb = [tmp.verts.new((x, ya, z)) for x, z in B]
        for i in range(len(A) - 1):
            for q in ((fa[i], fa[i + 1], fb[i + 1], fb[i]), (ba[i + 1], ba[i], bb[i], bb[i + 1]),
                      (ba[i], ba[i + 1], fa[i + 1], fa[i]), (bb[i + 1], bb[i], fb[i], fb[i + 1])):
                tmp.faces.new(q)
        for k in (0, -1):
            try:
                tmp.faces.new((fa[k], fb[k], bb[k], ba[k]))
            except ValueError:
                pass
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
        KB._soften(tmp, soften, 1)
        kb.merge(tmp, mat, colr, None, keep=True)
    A = curve(Wo, Ho, so); B = curve(Wi, Hi, si)
    band(A, B, y0, y1, 'M_Paint', cream)
    # LED strip on the inner edge
    G = curve(Wi - 0.022, Hi - 0.022, si - 0.022)
    band(B, G, y0 + 0.04, y0 + 0.07, 'M_LampGlow', glow)
    # dark backing (convex arch outline) and the slats
    inner = curve(Wi - 0.01, Hi - 0.01, si - 0.01)
    prism_xz(kb, inner[1:-1] + [(Wi - 0.01, 0.0), (-(Wi - 0.01), 0.0)], y0, y0 + 0.02, 'M_Wood', back, r=0.0)
    zs = Hi - si
    hw = Wi - 0.022

    def h_at(x):
        t = min(1.0, abs(x) / hw)
        return zs + math.sqrt(max(0.0, 1 - t * t)) * (si - 0.022)
    n = 25; pitch = 2 * hw / n
    for i in range(n):
        cx = -hw + pitch * (i + 0.5)
        sw = pitch * 0.66
        ht = min(h_at(cx - sw / 2), h_at(cx + sw / 2)) - 0.004
        kb.rbox((cx, y0 + 0.037, ht / 2), (sw, 0.034, ht), 'M_Wood', oak if i % 2 else shade(oak, 0.04), r=0.006, segs=1)
    return {}


@item('dept_bed_ornate_gold_mirror')
def ornate_gold_mirror(kb):
    """Espejo dorado ornamentado: a tall wall mirror in a rounded gold moulding frame with a carved fan-and-scroll crest,
    scroll volutes at the shoulders and feet, little carved leaf / cross ornaments up the sides and a recessed bottom
    rail with three leaves."""
    gold = GOLD; gold_d = shade(GOLD_D, -0.1); gold_l = shade(GOLD, 0.12)
    w, z0, z1 = 0.72, 0.42, 1.92
    hw = w / 2
    outer = rrect(0, (z0 + z1) / 2, w, z1 - z0, 0.24, n=8, corners=(0, 0, 1, 1))
    prism_xz(kb, outer, 0.0, 0.025, 'M_Metal', gold_d, r=0.008)
    glass = rrect(0, (z0 + z1) / 2 + 0.02, w - 0.12, z1 - z0 - 0.16, 0.19, n=8, corners=(0, 0, 1, 1))
    prism_xz(kb, glass, 0.02, 0.03, 'M_Mirror', col('#E9ECEE'), r=0.0)
    # mouldings: a fat outer roll and a thin inner bead
    fr = rrect(0, (z0 + z1) / 2, w - 0.05, z1 - z0 - 0.05, 0.22, n=8, corners=(0, 0, 1, 1))
    tube(kb, [(x, 0.03, z) for x, z in closed(fr)], 0.033, 'M_Metal', gold, sides=8, caps=False)
    ib = rrect(0, (z0 + z1) / 2 + 0.02, w - 0.11, z1 - z0 - 0.15, 0.19, n=8, corners=(0, 0, 1, 1))
    tube(kb, [(x, 0.035, z) for x, z in closed(ib)], 0.011, 'M_Metal', gold_l, sides=6, caps=False)
    # bottom rail: recessed band with three leaves
    kb.rbox((0, 0.03, z0 + 0.055), (w - 0.14, 0.012, 0.05), 'M_Metal', gold_d, r=0.004, segs=1)
    def leaf3(x, z, s=1.0, up=True):
        for dx, a in ((-0.022, 0.6), (0.022, -0.6), (0, 0)):
            kb.sphere((x + dx * s, 0.045, z + (0.016 if dx == 0 else 0) * s * (1 if up else -1)), 0.022 * s, 'M_Metal', gold_l,
                      subdiv=1, scale=(0.7 if dx else 0.55, 0.45, 1.15))
    for x in (-0.12, 0, 0.12):
        leaf3(x, z0 + 0.05, 0.9)
    # side ornaments: leaf pair (upper), cross (middle), heart leaf (lower)
    sx_ = hw - 0.025
    for sx in (-1, 1):
        x = sx * sx_
        leaf3(x, z1 - 0.38, 0.85)
        for a in (0.7, -0.7):
            kb.sphere((x, 0.045, (z0 + z1) / 2), 0.022, 'M_Metal', gold_l, subdiv=1, scale=(0.45, 0.5, 1.3))
        kb.sphere((x + 0.014, 0.045, (z0 + z1) / 2 + 0.01), 0.016, 'M_Metal', gold_l, subdiv=1, scale=(0.5, 0.5, 1.1))
        kb.sphere((x - 0.014, 0.045, (z0 + z1) / 2 - 0.01), 0.016, 'M_Metal', gold_l, subdiv=1, scale=(0.5, 0.5, 1.1))
        leaf3(x, z0 + 0.3, 0.85, up=False)
        # shoulder volute and the curl rising from it
        tube(kb, spiral((x + sx * 0.0, z1 - 0.24), 0.07, 0.015, -0.3, 1.1, n=16, y=0.04, sx=sx), 0.016, 'M_Metal', gold, sides=6)
        kb.sphere((x + sx * 0.005, 0.045, z1 - 0.24), 0.028, 'M_Metal', gold_l, subdiv=1)
        tube(kb, [(x + sx * 0.02, 0.035, z1 - 0.15), (x + sx * 0.035, 0.035, z1 - 0.08), (x + sx * 0.0, 0.035, z1 - 0.03),
                  (x - sx * 0.05, 0.035, z1 - 0.01)], 0.016, 'M_Metal', gold, sides=6)
        # foot scrolls
        tube(kb, spiral((x + sx * 0.01, z0 + 0.1), 0.075, 0.016, 1.2, 1.1, n=16, y=0.04, sx=sx), 0.017, 'M_Metal', gold, sides=6)
        kb.sphere((x + sx * 0.012, 0.045, z0 + 0.1), 0.02, 'M_Metal', gold_l, subdiv=1)
        tube(kb, [(x, 0.035, z0 + 0.04), (x + sx * 0.035, 0.035, z0 + 0.015), (x + sx * 0.03, 0.035, z0 - 0.01)], 0.015, 'M_Metal', gold, sides=6)
    # crest: a fan of lobes over a pair of C-scrolls
    cz = z1 + 0.005
    with kb.at(T((0, 0, cz)) @ S(1.3, 1.0, 1.7) @ T((0, 0, -cz))):
        for k in range(7):
            a = math.radians(30 + 120 * k / 6)
            L = 0.075 if k in (0, 6) else (0.11 if k == 3 else 0.095)
            p = (math.cos(a) * L * 0.55, 0.04, cz + 0.03 + math.sin(a) * L * 0.55)
            with kb.at(T(p) @ Ry(-(a - math.pi / 2))):
                kb.sphere((0, 0, 0), L * 0.42, 'M_Metal', gold_l if k % 2 else gold, subdiv=1, scale=(0.42, 0.5, 1.0))
        kb.sphere((0, 0.05, cz + 0.035), 0.03, 'M_Metal', gold, subdiv=2, scale=(1, 0.7, 0.9))
        for sx in (-1, 1):
            tube(kb, spiral((sx * 0.1, cz + 0.02), 0.045, 0.01, math.pi * 0.95, -1.0, n=16, y=0.04, sx=sx), 0.012, 'M_Metal', gold, sides=6)
            tube(kb, [(sx * 0.06, 0.035, cz - 0.01), (sx * 0.15, 0.035, cz - 0.0), (sx * 0.22, 0.035, cz - 0.03), (sx * 0.26, 0.035, cz - 0.07)],
                 0.013, 'M_Metal', gold, sides=6)
            kb.sphere((sx * 0.1, 0.045, cz + 0.02), 0.016, 'M_Metal', gold_l, subdiv=1)
        kb.rbox((0, 0.02, cz - 0.01), (0.36, 0.03, 0.05), 'M_Metal', gold_d, r=0.012, segs=2)
    return {}


@item('dept_bed_leafy_plant_stand')
def leafy_plant_stand(kb):
    """Planta frondosa en maceta elevada: a rubber-plant style tree (brown trunk, side branches, glossy oval leaves)
    in a dark cylinder pot held by a slim black metal stand with four legs and an X brace."""
    iron = col('#2F2A28'); pot = col('#3E3633'); bark = col('#8A5530')
    greens = [col('#5DA33F'), col('#4E9136'), col('#6DB34A'), col('#7CBD52')]
    rng = random.Random(11)
    # stand
    R = 0.15
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        x, y = math.cos(a) * R, math.sin(a) * R
        kb.rod((x, y, 0.0), (x, y, 0.47), 0.008, 'M_PaintedMetal', iron, n=6)
    ring(kb, (0, 0, 0.36), R, 0.007, 'M_PaintedMetal', iron, n=20, sides=5)
    for k in range(2):
        a = math.pi / 4 + k * math.pi / 2
        kb.rod((math.cos(a) * R, math.sin(a) * R, 0.1), (-math.cos(a) * R, -math.sin(a) * R, 0.1), 0.007, 'M_PaintedMetal', iron, n=5)
    # pot + soil
    lathe(kb, [(0.32, 0), (0.32, 0.135), (0.33, 0.143), (0.62, 0.146), (0.625, 0.14), (0.6, 0.132), (0.6, 0)], 'M_PaintedMetal', pot, segs=22)
    lathe(kb, [(0.6, 0.134), (0.605, 0)], 'M_Paint', col('#4A3424'), segs=16)
    # trunk and branches
    trunk = [(0, 0, 0.6), (0.01, 0.0, 0.85), (-0.01, 0.01, 1.1), (0.0, 0.0, 1.35), (0.01, -0.01, 1.58), (0.0, 0.0, 1.78)]
    for (a, b, r) in zip(trunk[:-1], trunk[1:], (0.022, 0.019, 0.016, 0.012, 0.008)):
        kb.rod(a, b, r, 'M_Bark', bark, n=6)
    tips = []
    for k in range(14):
        z = 0.74 + 0.92 * k / 13
        a = k * 2.39996
        L = 0.40 - 0.2 * (k / 13)
        p0 = Vector((0, 0, z))
        d = Vector((math.cos(a), math.sin(a) * 0.85, 0.5)).normalized()
        p1 = p0 + d * L
        kb.rod(tuple(p0), tuple(p1), 0.009, 'M_Bark', bark, n=5)
        tips.append((p0, p1, d))

    def put_leaf(base, d, size):
        d = Vector(d).normalized()
        L, Wd = 0.21 * size, 0.13 * size
        c = Vector(base) + d * L * 0.5
        with kb.at(toylib.look_matrix(d, c)):
            kb.sphere((0, 0, 0), 1.0, 'M_LeafBlob', rng.choice(greens), subdiv=2, scale=(Wd / 2, 0.013, L / 2))
    for p0, p1, d in tips:
        for i in range(6):
            t = 0.3 + 0.7 * i / 5
            b = p0.lerp(p1, t)
            side = Vector((-d.y, d.x, 0)).normalized() * (1 if i % 2 else -1)
            dd = (d * 0.5 + side * 0.8 + Vector((0, 0, 0.2 + rng.uniform(-0.25, 0.25)))).normalized()
            put_leaf(b, dd, rng.uniform(0.85, 1.1))
        put_leaf(p1, (d + Vector((0, 0, 0.4))).normalized(), 1.05)
    for i in range(20):
        z = 0.66 + 1.1 * i / 19
        a = i * 2.1
        b = Vector((0, 0, z))
        dd = Vector((math.cos(a), math.sin(a) * 0.85, 0.35 + 0.4 * rng.random())).normalized()
        put_leaf(b, dd, rng.uniform(0.8, 1.0) * (1.0 - 0.2 * (z - 0.66)))
    for i in range(6):
        a = i * 2 * math.pi / 6
        put_leaf(Vector((0, 0, 1.76)), Vector((math.cos(a) * 0.45, math.sin(a) * 0.45, 1)).normalized(), 0.85)
    return {}
