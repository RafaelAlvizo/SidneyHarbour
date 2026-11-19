"""Living room items, part A (design folder furnituredesigns/livingroom): fireplace, crystal fan, tribal rug, floral
wreath, botanical panels, spiral-pot plant, six-cube ceiling lamp, tripod floor lamp, lantern table lamp.

Remember: a viewer in front of an item (at +Y) has +X on their LEFT, so things on the left of a reference image go
to +x here."""
import math, random
from dept_items.common import *


# ------------------------------------------------------------------ local helpers
def beam(kb, a, b, w, d, mat, colr, r=0.008, segs=2, roll=0.0):
    """A soft square-section stick from a to b (w across, d deep)."""
    a, b = Vector(a), Vector(b)
    v = b - a
    q = v.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    with kb.at(T(tuple((a + b) / 2)) @ q @ Rz(roll)):
        kb.rbox((0, 0, 0), (w, d, v.length), mat, colr, r=r, segs=segs)


def teardrop(kb, c, r, h, mat, colr, segs=8, down=False, smooth=True, flat=1.0):
    """A flame / crystal drop: round belly at the bottom, point at the top (or hanging, point up, with down=True)."""
    prof = [(0, 0), (0.08 * h, 0.75 * r), (0.25 * h, r), (0.45 * h, 0.85 * r), (0.7 * h, 0.45 * r), (h, 0)]
    if down:
        prof = [(-z, rr) for z, rr in reversed(prof)]
    with kb.at(T(c) @ S(1, flat, 1)):
        lathe(kb, prof, mat, colr, segs=segs, smooth=smooth)


def blade_leaf(kb, base, d, length, width, colr, side_hint=(0, 1, 0), cup=0.18, droop=0.12, n=8, mat='M_LeafBlob',
               rib=None, tip_round=0.55):
    """A broad oval leaf (two-sided, cupped along the midrib, drooping tip).  The blade faces side_hint x d."""
    d = Vector(d).normalized()
    side = d.cross(Vector(side_hint))
    if side.length < 1e-3:
        side = d.cross(Vector((1, 0, 0)))
    side.normalize()
    nrm = side.cross(d).normalized()
    b = Vector(base)
    cols = (-1.0, -0.5, 0.0, 0.5, 1.0)
    rows = []
    for k in range(n + 1):
        t = k / n
        w = width * 0.5 * (math.sin(math.pi * min(1.0, t)) ** tip_round) * (1 - 0.15 * t)
        p = b + d * (length * t) - nrm * (droop * length * t * t)
        rows.append([p + side * (w * j) + nrm * (cup * w * j * j) for j in cols])
    rc = rib or shade(colr, 0.12)
    for k in range(n):
        for j in range(4):
            pts = [rows[k][j], rows[k + 1][j], rows[k + 1][j + 1], rows[k][j + 1]]
            c = colr
            kb.face([tuple(p) for p in pts], mat, shade(c, 0.04 if j in (1, 2) else 0.0), smooth=True)
            kb.face([tuple(p) for p in reversed(pts)], mat, shade(c, -0.14), smooth=True)
    # midrib
    kb.rod(tuple(rows[0][2] + nrm * 0.002), tuple(rows[n - 1][2] + nrm * 0.002), max(0.002, width * 0.025), mat, rc, n=4)


def drum_shade(kb, z0, z1, r, colr, glow_r=None, thick=0.008, segs=24):
    """An open drum lamp shade (outer and inner wall) with a glowing diffuser just inside the bottom."""
    lathe(kb, [(z0, r), (z1, r), (z1, r - thick), (z0, r - thick)], 'M_Lampshade', colr, segs=segs)
    gr = glow_r or (r - thick - 0.004)
    kb.rcyl((0, 0, z0 + 0.012), gr, 0.004, 'M_LampGlow', GLOW, n=segs)


# ------------------------------------------------------------------ fireplace
def _courses(rng, u0, u1, z0, z1, hmin=0.10, hmax=0.17, wmin=0.14, wmax=0.30, split=0.18):
    """Random-coursed rubble: rectangles (u0, u1, z0, z1) filling the area, staggered row to row."""
    rects = []
    z = z0
    while z < z1 - 0.01:
        h = rng.uniform(hmin, hmax)
        if z1 - (z + h) < hmin * 0.75:
            h = z1 - z
        u = u0
        first = True
        while u < u1 - 0.01:
            w = rng.uniform(wmin, wmax)
            if first:
                w *= rng.uniform(0.45, 1.0)
                first = False
            if u1 - (u + w) < wmin * 0.55:
                w = u1 - u
            if h > 0.12 and w > 0.16 and rng.random() < split:
                k = rng.uniform(0.4, 0.6)
                rects += [(u, u + w * k, z, z + h * 0.5), (u, u + w * k, z + h * 0.5, z + h), (u + w * k, u + w, z, z + h)]
            else:
                rects.append((u, u + w, z, z + h))
            u += w
        z += h
    return rects


# target colours after the M_Stone tint (kept inside its range, so no channel clamps and the variation survives)
STONES = ['#C9AC84', '#BFA27E', '#B39C86', '#A39486', '#CBB396', '#B8956C', '#AE9C8C', '#C8AE8E', '#958A80', '#C4A67E']


@item('dept_liv_stone_fireplace')
def stone_fireplace(kb):
    """Chimenea de piedra acogedora.png: a chunky fieldstone chimney breast with a rough-hewn wooden mantel, a
    vase with a sprig, a framed landscape and two candles on it, a black-framed firebox with a brick back, logs on an
    iron grate and a fire, and a raised slab hearth."""
    rng = random.Random(92)
    W, yb, yf, H = 1.26, -0.32, 0.17, 2.12           # chimney width, back, stone front face, top of the stones
    hz = 0.17                                         # hearth top / firebox floor
    fx, fz = 0.40, 0.86                               # firebox opening half-width (outer frame) and top
    mz0, mz1 = 0.99, 1.17                             # mantel beam
    gap = 0.016

    def stone_c():
        c = hexc(rng.choice(STONES))
        c = shade(c, rng.uniform(-0.05, 0.04))
        m = MULT['M_Stone']
        return (min(1, c[0] / m[0]), min(1, c[1] / m[1]), min(1, c[2] / m[2]), 1)

    # mortar core (dark, recessed between the stones)
    mortar = through('M_Stone', '#6E6258')
    by = yb + 0.12                                    # firebox back wall
    cf = yf - 0.05                                    # core front
    kb.rbox((0, (yb + by) / 2, H / 2), (W - 0.05, by - yb, H), 'M_Stone', mortar, r=0.02, segs=1)
    bxx = fx - 0.07
    for sx in (-1, 1):
        kb.fbox((sx * (bxx + W / 2 - 0.025) / 2, (by + cf) / 2, fz / 2), (W / 2 - 0.025 - bxx, cf - by, fz), 'M_Stone', mortar)
    kb.fbox((0, (by + cf) / 2, (fz - 0.07 + H) / 2), (W - 0.05, cf - by, H - fz + 0.07), 'M_Stone', mortar)

    def front(rects, segs=2):
        for (u0, u1, z0, z1) in rects:
            dep = 0.075 + rng.uniform(-0.01, 0.012)
            w, h = u1 - u0 - gap, z1 - z0 - gap
            if w < 0.03 or h < 0.03:
                continue
            sh = h * rng.uniform(0.86, 1.0)
            zc = (z0 + z1) / 2 + rng.uniform(-1, 1) * (h - sh) / 2
            w *= rng.uniform(0.92, 1.0)
            kb.rbox(((u0 + u1) / 2, yf - 0.075 + dep / 2, zc), (w, dep, sh), 'M_Stone', stone_c(),
                    r=min(0.032, w * 0.3, h * 0.3), segs=segs if w * sh > 0.03 else 1)

    # front: the two pillars beside the firebox, the course over it, and the breast above the mantel
    front(_courses(rng, fx, W / 2, hz, fz, wmin=0.12, wmax=0.22, hmin=0.14, hmax=0.22, split=0.1))
    front(_courses(rng, -W / 2, -fx, hz, fz, wmin=0.12, wmax=0.22, hmin=0.14, hmax=0.22, split=0.1))
    front(_courses(rng, -W / 2, W / 2, fz, mz0, hmin=0.13, hmax=0.13, wmin=0.18, wmax=0.3))
    front(_courses(rng, -W / 2, W / 2, mz1, H, hmin=0.12, hmax=0.2, wmin=0.17, wmax=0.33, split=0.12))
    # the two sides (seen at an angle), cheaper stones
    for sx in (-1, 1):
        for (u0, u1, z0, z1) in _courses(rng, yb + 0.02, yf - 0.075, 0.0, H, hmin=0.14, hmax=0.2, wmin=0.16, wmax=0.3, split=0.0):
            dep = 0.07 + rng.uniform(-0.01, 0.012)
            w, h = u1 - u0 - gap, z1 - z0 - gap
            if w < 0.03 or h < 0.03:
                continue
            kb.rbox((sx * (W / 2 - 0.07 + dep / 2), (u0 + u1) / 2, (z0 + z1) / 2), (dep, w, h), 'M_Stone', stone_c(),
                    r=min(0.03, w * 0.3, h * 0.3), segs=1)

    # raised slab hearth in front
    x = -0.76
    widths = [0.24, 0.36, 0.32, 0.36, 0.24]
    for k, w in enumerate(widths):
        kb.rbox((x + w / 2, (yf - 0.10 + 0.32) / 2, hz / 2), (w - gap, 0.32 - (yf - 0.10), hz), 'M_Stone', stone_c(), r=0.035, segs=2)
        x += w
    # firebox: iron frame, brick back and cheeks, floor
    iron = col('#3A3230')
    kb.rbox((0, yf - 0.03, fz - 0.035), (2 * fx, 0.06, 0.07), 'M_PaintedMetal', iron, r=0.01, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (fx - 0.035), yf - 0.03, (hz + fz) / 2), (0.07, 0.06, fz - hz), 'M_PaintedMetal', iron, r=0.01, segs=1)
    bx = bxx
    kb.fbox((0, (by + yf) / 2, hz - 0.01), (2 * bx, yf - by, 0.02), 'M_Paint', col('#3A2A24'))
    kb.fbox((0, (by + yf) / 2 - 0.02, fz - 0.07), (2 * bx, yf - by, 0.02), 'M_Paint', col('#4A2E24'))
    for sx in (-1, 1):
        kb.fbox((sx * (bx + 0.005), (by + yf) / 2 - 0.02, (hz + fz) / 2), (0.01, yf - by, fz - hz), 'M_Paint', col('#9C4E30'))
    bh, z, row = 0.055, hz, 0
    while z < fz - 0.07 - 0.01:
        off = 0.07 if row % 2 else 0.0
        x = -bx - off
        while x < bx:
            x0, x1 = max(x, -bx), min(x + 0.14, bx)
            glow = max(0.0, 1 - (z - hz) / 0.45)
            c = shade(hexc('#B65A36'), 0.16 * glow + rng.uniform(-0.04, 0.04))
            kb.fbox(((x0 + x1) / 2, by + 0.01, z + bh / 2), (x1 - x0 - 0.008, 0.02, bh - 0.008), 'M_Paint', c)
            x += 0.14
        z += bh
        row += 1
    kb.fbox((0, by - 0.002, (hz + fz) / 2), (2 * bx, 0.004, fz - hz), 'M_Paint', col('#5A2E20'))
    # grate, logs, embers and flames
    gy = (by + yf) / 2 - 0.01
    for z0 in (hz + 0.035, hz + 0.09):
        kb.rod((-0.25, gy + 0.07, z0), (0.25, gy + 0.07, z0), 0.009, 'M_PaintedMetal', iron, n=6)
    kb.rod((-0.25, gy - 0.07, hz + 0.035), (0.25, gy - 0.07, hz + 0.035), 0.009, 'M_PaintedMetal', iron, n=6)
    for sx in (-1, 1):
        kb.rod((sx * 0.26, gy + 0.07, hz), (sx * 0.26, gy + 0.07, hz + 0.17), 0.011, 'M_PaintedMetal', iron, n=6)
        kb.sphere((sx * 0.26, gy + 0.07, hz + 0.185), 0.022, 'M_PaintedMetal', iron, subdiv=2)
        for yy in (gy - 0.07, gy + 0.07):
            kb.rod((sx * 0.22, yy, hz), (sx * 0.22, yy, hz + 0.04), 0.008, 'M_PaintedMetal', iron, n=4)
    for k in range(9):
        kb.sphere((rng.uniform(-0.2, 0.2), gy + rng.uniform(-0.05, 0.05), hz + 0.015), 0.018, 'M_FireGlow',
                  col(rng.choice(['#FF7A2A', '#FFA43A', '#E85A22'])), subdiv=1, scale=(1.2, 1, 0.6))
    bark, endc = wood('#7A4A2C'), wood('#D7AE7C')
    logs = [((0.21, gy - 0.02, hz + 0.13), (-0.08, gy + 0.03, hz + 0.13), 0.045),
            ((0.04, gy - 0.05, hz + 0.135), (-0.22, gy + 0.0, hz + 0.135), 0.043),
            ((0.12, gy - 0.0, hz + 0.2), (-0.12, gy - 0.03, hz + 0.21), 0.04)]
    for a, b, r in logs:
        kb.rod(a, b, r, 'M_Wood', bark, n=10)
        d = (Vector(b) - Vector(a)).normalized()
        for p, s in ((a, -1), (b, 1)):
            kb.rod(tuple(Vector(p) + d * s * 0.002), tuple(Vector(p) + d * s * 0.006), r * 0.85, 'M_Wood', endc, n=10)
    for (x, z, r, h, c) in ((0.0, hz + 0.12, 0.07, 0.36, '#FF9A2E'), (-0.1, hz + 0.12, 0.05, 0.25, '#FF8A2A'),
                            (0.1, hz + 0.12, 0.05, 0.27, '#FF8A2A'), (0.17, hz + 0.12, 0.035, 0.17, '#FF7A26'),
                            (-0.17, hz + 0.12, 0.035, 0.16, '#FF7A26')):
        teardrop(kb, (x, gy - 0.01, z), r, h, 'M_FireGlow', col(c), segs=8, flat=0.55)
        teardrop(kb, (x, gy + 0.015, z + 0.01), r * 0.6, h * 0.7, 'M_FireGlow', col('#FFD866'), segs=8, flat=0.55)

    # mantel beam (rough-hewn, with a split and two knots) and the top cap
    mw = wood('#A9693C')
    my0, my1 = yf - 0.12, yf + 0.10
    kb.rbox((0, (my0 + my1) / 2, (mz0 + mz1) / 2), (1.36, my1 - my0, mz1 - mz0), 'M_Wood', mw, r=0.035, segs=3)
    kb.rbox((0.12, my1 + 0.001, (mz0 + mz1) / 2 + 0.03), (0.006, 0.006, 0.07), 'M_Wood', wood('#6E3F22'), r=0.002, segs=1)
    for (x, z) in ((0.42, mz0 + 0.07), (-0.3, mz0 + 0.1)):
        kb.sphere((x, my1, z), 0.012, 'M_Wood', wood('#6E3F22'), subdiv=1, scale=(1.3, 0.3, 1))
    for z in (mz0 + 0.05, mz0 + 0.12):
        kb.rbox((0.0, my1 + 0.001, z), (1.1, 0.004, 0.004), 'M_Wood', wood('#8F5530'), r=0.001, segs=1)
    kb.rbox((0, (yb + yf + 0.09) / 2, H + 0.065), (1.38, yf + 0.09 - yb, 0.13), 'M_Wood', mw, r=0.035, segs=3)

    # mantel props (viewer's left = +x): vase with a sprig, a framed picture, candles
    top, py = mz1, yf + 0.035
    vx = 0.40
    lathe(kb, [(0, 0), (0, 0.045), (0.02, 0.07), (0.07, 0.082), (0.12, 0.066), (0.15, 0.04), (0.165, 0.032),
               (0.175, 0.034), (0.175, 0.0)], 'M_Ceramic', col('#EFE5D3'), segs=14, c=(vx, py, top))
    stem = col('#5B8A3C')
    for k, (dx, dz, dy) in enumerate(((0.10, 0.27, 0.0), (-0.08, 0.22, 0.02), (0.02, 0.30, -0.02), (0.13, 0.17, 0.03), (-0.1, 0.13, -0.01))):
        a = Vector((vx, py, top + 0.16)); b = a + Vector((dx, dy, dz))
        kb.rod(tuple(a), tuple(b), 0.005, 'M_LeafBlob', stem, n=4)
        for j, t in enumerate((0.5, 0.75, 1.0)):
            p = a.lerp(b, t)
            sd = 0 if t == 1.0 else (1 if (j + k) % 2 else -1)
            dd = (b - a).normalized() + Vector((0.7 * sd, 0, 0.2))
            blade_leaf(kb, tuple(p), tuple(dd), 0.065, 0.045, col('#5E9E45'), n=3, droop=0.05, cup=0.1)
    # framed picture leaning on the stones
    with kb.at(T(0.02, yf + 0.03, top) @ Rx(0.1)):
        fw, fh, fd, b = 0.26, 0.29, 0.025, 0.028
        fc = wood('#A9693C')
        for (cx, cz, sx, sz) in ((0, b / 2, fw, b), (0, fh - b / 2, fw, b), (-fw / 2 + b / 2, fh / 2, b, fh), (fw / 2 - b / 2, fh / 2, b, fh)):
            kb.rbox((cx, 0, cz), (sx, fd, sz), 'M_Wood', fc, r=0.007, segs=2)
        kb.fbox((0, -0.004, fh / 2), (fw - b, 0.012, fh - b), 'M_Paint', col('#EFE4D0'))
        picture(kb, -fw / 2 + b, fw / 2 - b, b, fh - b, 0.0025, 'T_DeptItem_liv_a_mantel_picture')
    # two candles on wooden dishes
    for (x, h, r) in ((-0.30, 0.09, 0.036), (-0.42, 0.15, 0.045)):
        kb.rcyl((x, py, top), r + 0.018, 0.02, 'M_Wood', wood('#8C5230'), n=14)
        kb.rcyl((x, py, top + 0.02), r, h, 'M_Paint', col('#F6EBD2'), n=14)
        kb.rod((x, py, top + 0.02 + h), (x, py, top + 0.03 + h), 0.003, 'M_Paint', BLACK, n=4)
        teardrop(kb, (x, py, top + 0.028 + h), 0.012, 0.045, 'M_FireGlow', col('#FFC24A'), segs=8)
    return {}


# ------------------------------------------------------------------ crystal ceiling fan
@item('dept_liv_crystal_ceiling_fan')
def crystal_ceiling_fan(kb):
    """Ventilador con candelabro de cristal.png: an oil-rubbed bronze fan with a fluted motor, five walnut blades on
    scrolled irons, and a crystal-draped light bowl with three warm bulbs and a crystal drop."""
    rng = random.Random(93)
    bz, bz_l, gold = col('#3B2A22'), col('#5B4232'), col('#8A6844')
    lathe(kb, [(-0.075, 0), (-0.072, 0.04), (-0.062, 0.062), (-0.05, 0.075), (-0.03, 0.082), (-0.012, 0.09), (0, 0.09), (0, 0)],
          'M_PaintedMetal', bz, segs=20)
    kb.rcyl((0, 0, -0.17), 0.017, 0.10, 'M_PaintedMetal', bz, n=10)
    # fluted motor housing
    lathe(kb, [(-0.30, 0), (-0.30, 0.13), (-0.295, 0.135), (-0.19, 0.135), (-0.178, 0.12), (-0.17, 0.08), (-0.17, 0)],
          'M_PaintedMetal', bz, segs=24)
    for k in range(20):
        a = 2 * math.pi * k / 20
        kb.rod((math.cos(a) * 0.134, math.sin(a) * 0.134, -0.285), (math.cos(a) * 0.134, math.sin(a) * 0.134, -0.2), 0.006,
               'M_PaintedMetal', bz_l, n=4)
    lathe(kb, [(-0.325, 0), (-0.325, 0.12), (-0.315, 0.15), (-0.30, 0.15), (-0.30, 0)], 'M_PaintedMetal', bz_l, segs=24)
    # blades on scrolled irons
    blade = wood('#6E3B27')
    for k in range(5):
        a = 2 * math.pi * k / 5 + math.radians(18)
        with kb.at(Rz(a)):
            pts = [(0.13, 0, -0.312), (0.17, 0.035, -0.318), (0.21, 0.02, -0.318), (0.23, -0.02, -0.312), (0.27, -0.03, -0.306)]
            tube(kb, pts, 0.011, 'M_PaintedMetal', gold, sides=6)
            kb.rbox((0.27, -0.01, -0.302), (0.08, 0.07, 0.012), 'M_PaintedMetal', bz, r=0.005, segs=1)
            with kb.at(T(0.0, 0.0, -0.295) @ Rx(0.12)):
                L, w0, w1 = 0.33, 0.12, 0.15
                out = []
                for i in range(9):            # rounded paddle outline (convex)
                    t = i / 8
                    out.append((0.24 + L * t, -(w0 + (w1 - w0) * t) / 2))
                for i in range(1, 8):
                    ang = -math.pi / 2 + math.pi * i / 8
                    out.append((0.24 + L + math.cos(ang) * w1 * 0.32, math.sin(ang) * w1 / 2))
                for i in range(8, -1, -1):
                    t = i / 8
                    out.append((0.24 + L * t, (w0 + (w1 - w0) * t) / 2))
                kb.prism([(x, y, 0) for x, y in out], (0, 0, 0.012), 'M_Wood', blade, r=0.004, segs=1)
    # crystal light bowl
    lathe(kb, [(-0.405, 0), (-0.40, 0.04), (-0.375, 0.09), (-0.34, 0.13), (-0.325, 0.14), (-0.325, 0)], 'M_PaintedMetal', bz, segs=16)
    ring(kb, (0, 0, -0.335), 0.20, 0.005, 'M_PaintedMetal', gold, n=28, sides=5)
    ring(kb, (0, 0, -0.40), 0.15, 0.004, 'M_PaintedMetal', gold, n=24, sides=5)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.5
        p = (math.cos(a) * 0.09, math.sin(a) * 0.09, -0.37)
        kb.rcyl((p[0], p[1], -0.345), 0.012, 0.02, 'M_PaintedMetal', gold, n=8)
        bulb(kb, p, 0.03)
    bulb(kb, (0, 0, -0.355), 0.026)
    glass = col('#FFF0D8')
    n1 = 14
    for k in range(n1):
        a = 2 * math.pi * k / n1
        teardrop(kb, (math.cos(a) * 0.20, math.sin(a) * 0.20, -0.34), 0.022, 0.055, 'M_GlassClear', glass, segs=6, down=True, smooth=False)
        a2 = a + math.pi / n1
        teardrop(kb, (math.cos(a2) * 0.15, math.sin(a2) * 0.15, -0.405), 0.019, 0.05, 'M_GlassClear', glass, segs=6, down=True, smooth=False)
        # a sagging bead swag to the next crystal
        for i in range(1, 6):
            t = i / 6
            aa = a + 2 * math.pi / n1 * t
            sag = math.sin(math.pi * t) * 0.035
            kb.sphere((math.cos(aa) * (0.205 - sag * 0.3), math.sin(aa) * (0.205 - sag * 0.3), -0.35 - sag), 0.0085, 'M_GlassClear', glass, subdiv=1)
        for i in range(1, 5):
            t = i / 5
            aa = a2 + 2 * math.pi / n1 * t
            sag = math.sin(math.pi * t) * 0.025
            kb.sphere((math.cos(aa) * 0.152, math.sin(aa) * 0.152, -0.41 - sag), 0.0075, 'M_GlassClear', glass, subdiv=1)
    # finial, bead chain and the big drop
    lathe(kb, [(-0.425, 0), (-0.42, 0.012), (-0.405, 0.022), (-0.398, 0.018), (-0.398, 0)], 'M_PaintedMetal', bz_l, segs=10)
    for i in range(3):
        kb.sphere((0, 0, -0.435 - i * 0.014), 0.007, 'M_GlassClear', glass, subdiv=1)
    teardrop(kb, (0, 0, -0.465), 0.022, 0.05, 'M_GlassClear', glass, segs=8, down=True, smooth=False)
    return {}


# ------------------------------------------------------------------ tribal rug
@item('dept_liv_cream_tribal_rug')
def cream_tribal_rug(kb):
    """Alfombra Tribal Crema Texturizada.png: a 2.0 x 1.4 m cream wool rug with woven tribal bands (the reference
    pattern, rectified, on top) and a rope-whipped edge."""
    W, D, t = 2.0, 1.4, 0.013
    kb.rbox((0, 0, t / 2), (W, D, t), 'M_Rug', col('#EBD5B0'), r=0.005, segs=1)
    picture_top(kb, -W / 2 + 0.025, W / 2 - 0.025, -D / 2 + 0.025, D / 2 - 0.025, t + 0.0008, 'T_DeptItem_liv_a_rug')
    # rope border: a rounded-rectangle loop
    rr, inset, cr = 0.0085, 0.014, 0.05
    hx, hy = W / 2 - inset, D / 2 - inset
    pts = []
    for (cx, cy, a0) in ((hx - cr, hy - cr, 0), (-hx + cr, hy - cr, 90), (-hx + cr, -hy + cr, 180), (hx - cr, -hy + cr, 270)):
        for i in range(5):
            a = math.radians(a0 + 90 * i / 4)
            pts.append((cx + math.cos(a) * cr, cy + math.sin(a) * cr, 0.0115))
    pts.append(pts[0])
    tube(kb, pts, rr, 'M_Rug', col('#E9CFA2'), sides=6, caps=False)
    return {}


# ------------------------------------------------------------------ floral wreath
def bloom(kb, c, R, petal, inner=None, inner_k=0.55, n=5, stamens=9, fleck=None, rng=None, rot=0.0, centre=GOLD):
    """A sculpted flower facing +Y at c: a ring of round petals, an optional smaller inner ring, gold stamens."""
    m = toylib.look_matrix((0, 1, 0), c)
    rng = rng or random.Random(1)
    with kb.at(m @ Rz(rot)):
        layers = [(R, petal, 0.0)]
        if inner is not None:
            layers.append((R * inner_k, inner, math.pi / n))
        for li, (rad, pc, ph) in enumerate(layers):
            for k in range(n):
                a = 2 * math.pi * k / n + ph
                with kb.at(Rz(a) @ T(rad * 0.55, 0, li * 0.012 + 0.004 * (k % 2)) @ Ry(-0.15)):
                    kb.sphere((0, 0, 0), rad * 0.5, 'M_Ceramic', shade(pc, rng.uniform(-0.04, 0.03)), subdiv=2, scale=(1.0, 0.78, 0.2))
                    if fleck is not None and li == 0:
                        for f in range(1):
                            kb.sphere((rad * rng.uniform(0.0, 0.3), rad * rng.uniform(-0.2, 0.2), rad * 0.1), rad * 0.06, 'M_Metal',
                                      fleck, subdiv=1, scale=(1.8, 0.8, 0.3))
        zc = 0.012 * len(layers) + 0.01
        kb.sphere((0, 0, zc), R * 0.1, 'M_Metal', centre, subdiv=1, scale=(1, 1, 0.7))
        for k in range(stamens):
            a = 2 * math.pi * k / stamens + 0.3
            tip = (math.cos(a) * R * 0.32, math.sin(a) * R * 0.32, zc + R * 0.12)
            kb.rod((0, 0, zc), tip, 0.0022, 'M_Metal', GOLD, n=4)
            kb.sphere(tip, R * 0.045, 'M_Metal', GOLD, subdiv=1)


@item('dept_liv_gold_floral_wreath')
def gold_floral_wreath(kb):
    """Corona floral dorada en tonos pastel.png: a thin gold ring hung on the wall with sculpted cream, champagne,
    plum and mauve blossoms with gold stamens and gold leaves spilling across it."""
    rng = random.Random(95)
    s, cx, cy, zc = 0.00072, 785, 490, 1.55

    def P(px, py, y=0.035):
        return (-(px - cx) * s, y, zc - (py - cy) * s)

    kb.rbox((0, 0.008, zc + 0.27), (0.04, 0.016, 0.02), 'M_Metal', GOLD_D, r=0.004, segs=1)     # wall hanger
    torus(kb, (0, 0.018, zc), 375 * s, 0.0075, 'M_Metal', GOLD, nu=40, nv=6, plane='xz')
    # gold leaves (base -> tip in image pixels)
    for (b, t, w) in (((700, 330), (670, 120), 0.06), ((330, 590), (225, 690), 0.055), ((830, 520), (1020, 470), 0.05),
                      ((990, 650), (1150, 690), 0.05), ((750, 690), (740, 870), 0.055), ((1040, 590), (990, 640), 0.0)):
        if w <= 0:
            continue
        a, e = Vector(P(*b, y=0.03)), Vector(P(*t, y=0.03))
        blade_leaf(kb, tuple(a), tuple(e - a), (e - a).length * 1.1, w * 1.6, GOLD, side_hint=(0, 1, 0), mat='M_Metal',
                   droop=-0.06, cup=0.25, n=6, tip_round=0.8)
    champ, cream, plum, mauve, gold_p = col('#E6CB8C'), col('#F0E2CC'), col('#4D3F55'), col('#C996B3'), col('#EEC772')
    bloom(kb, P(240, 410, 0.04), 165 * s, champ, gold_p, 0.55, n=5, stamens=10, rng=rng, rot=0.3)
    bloom(kb, P(580, 510, 0.05), 245 * s, cream, col('#E9C987'), 0.55, n=5, stamens=8, fleck=GOLD, rng=rng, rot=-0.2)
    bloom(kb, P(910, 290, 0.04), 190 * s, champ, plum, 0.6, n=5, stamens=10, fleck=GOLD, rng=rng, rot=0.6)
    bloom(kb, P(870, 670, 0.045), 125 * s, mauve, gold_p, 0.42, n=5, stamens=7, rng=rng, rot=0.1)
    bloom(kb, P(1150, 490, 0.04), 135 * s, cream, gold_p, 0.6, n=5, stamens=8, fleck=GOLD, rng=rng, rot=-0.4)
    bloom(kb, P(1355, 440, 0.035), 120 * s, mauve, gold_p, 0.45, n=5, stamens=7, rng=rng, rot=0.5)
    return {}


# ------------------------------------------------------------------ botanical panels
@item('dept_liv_botanical_panels')
def botanical_panels(kb):
    """Paneles de madera con hojas botánicas.png: a set of three portrait wall panels in dark walnut frames; the carved,
    multi-tone wood relief with leaf silhouettes is the reference art (one atlas texture)."""
    w, h, zc, gapx = 0.40, 0.60, 1.5, 0.045
    fr, bar, dep = wood('#4B2B21'), 0.026, 0.045
    tex = tex_mat('T_DeptItem_liv_a_panels')
    for k in range(3):
        xc = (1 - k) * (w + gapx)               # image left panel at +x (the viewer's left)
        kb.rbox((xc, 0.01, zc), (w - 0.01, 0.02, h - 0.01), 'M_Wood', wood('#D9A86A'), r=0.004, segs=1)
        for (cx, cz, sx, sz) in ((xc, zc - h / 2 + bar / 2, w, bar), (xc, zc + h / 2 - bar / 2, w, bar),
                                 (xc - w / 2 + bar / 2, zc, bar, h), (xc + w / 2 - bar / 2, zc, bar, h)):
            kb.rbox((cx, dep / 2, cz), (sx, dep, sz), 'M_Wood', fr, r=0.008, segs=2)
        x0, x1, z0, z1, y = xc - w / 2 + bar, xc + w / 2 - bar, zc - h / 2 + bar, zc + h / 2 - bar, 0.03
        u0, u1 = k * 341 / 1024, (k + 1) * 341 / 1024
        kb.face([(x1, y, z0), (x0, y, z0), (x0, y, z1), (x1, y, z1)], tex, (1, 1, 1, 1),
                uvs=[(u0, 0), (u1, 0), (u1, 1), (u0, 1)], out=(0, 1, 0))
    return {}


# ------------------------------------------------------------------ plant in a spiral pot
@item('dept_liv_spiral_pot_plant')
def spiral_pot_plant(kb):
    """Planta tropical en maceta espiral.png: a bird-of-paradise style plant with big glossy oval leaves on long
    stalks, in a round cream pot with swirling ribs and a pebble top."""
    rng = random.Random(97)
    # pot: lathe, then twist ribs into the belly
    prof = [(0, 0), (0, 0.13), (0.015, 0.155), (0.05, 0.18), (0.09, 0.197), (0.13, 0.206), (0.17, 0.208), (0.21, 0.205),
            (0.25, 0.198), (0.29, 0.188), (0.32, 0.18), (0.345, 0.175), (0.36, 0.17), (0.365, 0.162), (0.36, 0.152),
            (0.33, 0.15), (0.33, 0)]
    bm, _ = toylib.lathe(prof, segs=72, axis='Z')
    for v in bm.verts:
        r = math.hypot(v.co.x, v.co.y)
        if r > 0.165 and 0.012 < v.co.z < 0.35:
            th = math.atan2(v.co.y, v.co.x)
            ph = 12 * th + v.co.z * 34
            rib = 0.5 + 0.5 * math.cos(ph)
            fade = min(1.0, (v.co.z - 0.012) / 0.05, (0.35 - v.co.z) / 0.04)
            k = 1 + 0.055 * fade * (rib ** 3 - 0.3)
            v.co.x *= k; v.co.y *= k
    put(kb, bm, 'M_Ceramic', col('#F1E2CF'))
    kb.rcyl((0, 0, 0.30), 0.151, 0.035, 'M_Paint', col('#6B5040'), n=24)
    for k in range(22):
        a = rng.uniform(0, 2 * math.pi); r = 0.13 * math.sqrt(rng.uniform(0.05, 1))
        kb.sphere((math.cos(a) * r, math.sin(a) * r, 0.338), 0.022, 'M_Ceramic',
                  col(rng.choice(['#D9CBB4', '#C8B9A2', '#E6DAC6', '#B5A38C'])), subdiv=1, scale=(1, 0.85, 0.65))
    # leaves: (stalk foot x, y), blade base (px), blade tip (px), width (m), y depth of the blade
    s, cx, fy = 0.00081, 485, 1395

    def P(px, py, y):
        return Vector((-(px - cx) * s, y, (fy - py) * s))

    green, green_d, stalk = col('#86BE4C'), col('#73AD40'), col('#A2C95C')
    leaves = [((590, 300), (690, 60 + 240), 0.13, -0.10, 0.02),         # back leaf behind the centre (half hidden)
              ((535, 560), (520, 50), 0.22, -0.02, 0.0),
              ((470, 580), (150, 345), 0.17, -0.04, 0.03),
              ((650, 600), (935, 275), 0.18, -0.03, -0.03),
              ((410, 720), (135, 600), 0.13, 0.03, 0.04),
              ((500, 790), (265, 750), 0.11, 0.06, -0.02),
              ((640, 690), (795, 590), 0.10, 0.05, 0.01),
              ((640, 800), (890, 665), 0.14, 0.06, -0.02),
              ((575, 640), (380, 545), 0.15, 0.12, 0.03)]
    for i, (b, t, w, y, x0) in enumerate(leaves):
        if i == 0:
            b, t = (590, 560), (690, 300)
        a = P(*b, y)
        e = P(*t, y + (0.0 if i else -0.02))
        foot = Vector((x0, y * 0.25, 0.33))
        mid = foot.lerp(a, 0.55) + Vector((0, 0, 0.02))
        tube(kb, [tuple(foot), tuple(foot.lerp(mid, 0.5)), tuple(mid), tuple(a)], 0.015, 'M_LeafBlob', stalk, sides=6)
        L = (e - a).length
        blade_leaf(kb, tuple(a), tuple(e - a), L, w * 1.15, green if i % 2 else green_d, side_hint=(0, 1, 0),
                   cup=0.22, droop=0.08, n=10, rib=col('#A9CD5E'), tip_round=0.6)
    return {}


# ------------------------------------------------------------------ six-cube ceiling lamp
@item('dept_liv_six_cube_ceiling_lamp')
def six_cube_ceiling_lamp(kb):
    """Lámpara de madera con seis cubos luminosos.png: a walnut ceiling plate with a two-layer lattice of square beams
    (capped ends) carrying six linen cube shades that glow from below."""
    wd = wood('#9A5631')
    kb.rbox((0, 0, -0.0175), (0.70, 0.48, 0.035), 'M_Wood', wd, r=0.01, segs=2)
    # upper layer: two long beams along x; lower layer: three beams along y, each end with a square cap
    for y in (-0.13, 0.13):
        kb.rbox((0, y, -0.057), (0.86, 0.042, 0.042), 'M_Wood', wd, r=0.008, segs=2)
        for sx in (-1, 1):
            kb.rbox((sx * 0.43, y, -0.057), (0.058, 0.058, 0.058), 'M_Wood', shade(wd, 0.03), r=0.012, segs=2)
    for x in (-0.25, 0.0, 0.25):
        kb.rbox((x, 0, -0.099), (0.042, 0.62, 0.042), 'M_Wood', wd, r=0.008, segs=2)
        for sy in (-1, 1):
            kb.rbox((x, sy * 0.31, -0.099), (0.058, 0.058, 0.058), 'M_Wood', shade(wd, 0.03), r=0.012, segs=2)
    shade_c = col('#F7EBD6')
    for x in (-0.25, 0.0, 0.25):
        for y in (-0.13, 0.13):
            kb.rcyl((x, y, -0.135), 0.012, 0.02, 'M_Metal', BRASS, n=8)
            s, z1 = 0.165, -0.135
            kb.rbox((x, y, z1 - s / 2), (s, s, s), 'M_Lampshade', shade_c, r=0.016, segs=2)
            g = s / 2 - 0.016
            zb = z1 - s - 0.0015
            kb.face([(x - g, y - g, zb), (x + g, y - g, zb), (x + g, y + g, zb), (x - g, y + g, zb)], 'M_LampGlow', GLOW,
                    out=(0, 0, -1))
    return {}


# ------------------------------------------------------------------ tripod floor lamp
@item('dept_liv_tripod_floor_lamp')
def tripod_floor_lamp(kb):
    """Lámpara trípode acogedora sobre fondo malva.png: three honey-wood legs through a tapered collar, splayed tips
    above it, a slim wooden stem and a wide linen drum shade glowing underneath."""
    wd = wood('#B0703A')
    hz, R = 0.90, 0.29
    angles = [math.radians(a) for a in (30, 150, 270)]
    for a in angles:
        cs, sn = math.cos(a), math.sin(a)
        foot = (cs * R, sn * R, 0.0)
        hub = (cs * 0.045, sn * 0.045, hz + 0.02)
        beam(kb, foot, hub, 0.05, 0.044, 'M_Wood', wd, r=0.015, segs=2, roll=a)
        kb.rcyl((cs * R * 0.995, sn * R * 0.995, 0), 0.02, 0.012, 'M_Paint', col('#6B4A30'), n=8)
        tip = (cs * 0.10, sn * 0.10, hz + 0.27)
        beam(kb, (cs * 0.04, sn * 0.04, hz - 0.02), tip, 0.05, 0.044, 'M_Wood', wd, r=0.015, segs=2, roll=a)
    lathe(kb, [(hz - 0.07, 0), (hz - 0.07, 0.05), (hz + 0.06, 0.066), (hz + 0.06, 0)], 'M_Wood', shade(wd, -0.04), segs=16)
    kb.rcyl((0, 0, hz + 0.06), 0.017, 0.33, 'M_Wood', wd, n=10)
    kb.rcyl((0, 0, hz + 0.35), 0.026, 0.03, 'M_Wood', wd, n=10)
    z0, z1, r = 1.18, 1.55, 0.275
    drum_shade(kb, z0, z1, r, col('#EDD3A2'))
    for z in (z0, z1):
        torus(kb, (0, 0, z), r, 0.009, 'M_Canvas', col('#D8BE92'), nu=28, nv=6)
    bulb(kb, (0, 0, z0 + 0.09), 0.04)
    return {}


# ------------------------------------------------------------------ lantern table lamp
@item('dept_liv_lantern_table_lamp')
def lantern_table_lamp(kb):
    """Lámparas de madera con luz cálida.png (one of the pair): a stepped honey-wood plinth, an open lantern frame of
    square posts and rails around a glowing Edison bulb, a wooden neck and a linen drum shade with wood rims and
    brown pinstripes, topped by a wooden finial."""
    wd, wd_l = wood('#AE7640'), wood('#B0804A')
    kb.rbox((0, 0, 0.021), (0.215, 0.17, 0.042), 'M_Wood', wd, r=0.01, segs=2)
    kb.rbox((0, 0, 0.049), (0.185, 0.145, 0.016), 'M_Wood', wd_l, r=0.006, segs=2)
    bx, by, z0, z1 = 0.079, 0.062, 0.057, 0.276
    p = 0.022
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * (bx - p / 2), sy * (by - p / 2), (z0 + z1) / 2), (p, p, z1 - z0), 'M_Wood', wd, r=0.005, segs=2)
    # rails (top pair and bottom pair on every side) and inner slats on the front and back
    for z in (z0 + 0.012, z0 + 0.04, z1 - 0.045, z1 - 0.018):
        for sy in (-1, 1):
            kb.rbox((0, sy * (by - 0.008), z), (2 * bx - 0.01, 0.014, 0.014), 'M_Wood', wd_l, r=0.004, segs=1)
        for sx in (-1, 1):
            kb.rbox((sx * (bx - 0.008), 0, z), (0.014, 2 * by - 0.01, 0.014), 'M_Wood', wd_l, r=0.004, segs=1)
    for sy in (-1, 1):
        for sx in (-1, 1):
            kb.rbox((sx * 0.04, sy * (by - 0.014), (z0 + z1) / 2), (0.012, 0.012, z1 - z0 - 0.02), 'M_Wood', wd_l, r=0.003, segs=1)
    kb.rbox((0, 0, z1 + 0.011), (0.165, 0.13, 0.022), 'M_Wood', wd, r=0.007, segs=2)
    kb.rbox((0, 0, z1 + 0.029), (0.115, 0.09, 0.014), 'M_Wood', wd_l, r=0.005, segs=2)
    # Edison bulb on a brass socket, hanging wire
    kb.rcyl((0, 0, z0 + 0.04), 0.03, 0.006, 'M_Wood', wd, n=12)
    kb.rcyl((0, 0, z0 + 0.046), 0.019, 0.03, 'M_Metal', BRASS, n=12)
    kb.sphere((0, 0, z0 + 0.115), 0.024, 'M_LampGlow', col('#FFD27A'), subdiv=2, scale=(1, 1, 1.75))
    kb.rod((0, 0, z0 + 0.155), (0, 0, z1), 0.002, 'M_Metal', STEEL_D, n=4)
    # neck, shade, finial
    kb.rcyl((0, 0, z1 + 0.036), 0.012, 0.05, 'M_Wood', wd, n=10)
    s0, s1, r = 0.345, 0.58, 0.15
    drum_shade(kb, s0, s1, r - 0.002, col('#F0DBAE'))
    for z in (s0, s1 - 0.022):
        lathe(kb, [(z, r - 0.004), (z, r + 0.005), (z + 0.022, r + 0.005), (z + 0.022, r - 0.004)], 'M_Paint', col('#D6B184'), segs=24)
    for z in (s0 + 0.03, s1 - 0.03):
        torus(kb, (0, 0, z), r - 0.001, 0.0035, 'M_Paint', col('#5A3A2A'), nu=24, nv=4)
    kb.rcyl((0, 0, s1 - 0.02), 0.012, 0.022, 'M_Wood', wd, n=8)
    kb.rcyl((0, 0, s1), 0.017, 0.04, 'M_Wood', wd, n=12)
    return {}
