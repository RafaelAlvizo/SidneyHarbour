"""Storybook toy cars (v0.7): a family of cute rounded retro minis in the spirit of ref5.png
(two-tone body + cream roof/pillars/bumpers, big round headlights in cream bezels, grille with
emblem, round tail lights, chunky tyres with pale hubcaps, clear windows with seats inside,
optional roof rack with suitcase / rolled sleeping mat / little plant) plus siblings in the
same design language: mini wagon (woodie), bubbly hatchback, kei van, kei truck, delivery van.

Node names the game relies on: the body object (car_N / vehicle_taxi / vehicle_bus / vehicle_player)
with four children Wheel_FL / Wheel_FR / Wheel_RL / Wheel_RR, each pivoted at its wheel centre
(axle along X) with identity rotation, so SidVehicle / SidTrafficCar can spin and steer them.
Front faces +Y in Blender (Unity +Z), origin at ground centre.

    python make_vehicles.py -- <out dir> [ids...]      ids: car_0..car_11 vehicle_taxi vehicle_delivery taxi_stand
"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *
from toylib import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'

PAINT = {
    'cream': '#EEDFC0', 'sage': '#86A673', 'mustard': '#E8B53E', 'red': '#D95A4C', 'blue': '#7FA5D6',
    'taxi': '#F6C735', 'mint': '#8FCBB5', 'peach': '#EFA07C', 'teal': '#5FA7A6', 'lilac': '#AE9BD6',
}
CREAM = hexc('#F3E8D2')       # roof, pillars, bumpers
CREAM_W = hexc('#FBF6EA')     # roof for cream-bodied cars
DARK = hexc('#3D3F45')
WELL = hexc('#2C2D33')
TAN = hexc('#BF7F4A')
RACK = hexc('#4B4E55')
HUB = hexc('#E8E5DE')
HUB_DARK = hexc('#8E9096')
TYRE = hexc('#3A3B41')
LAMP = hexc('#FFE7A8')
AMBER = hexc('#FFA238')
TAILC = hexc('#FFD9D0')       # M_CarTail is tinted deep red in Unity; vertex colour stays pale
GLASS = (0.8, 0.9, 0.95, 1)

# ----------------------------------------------------------------------------------- body kinds
#  L, W: body length / width (bumpers add ~0.12 each end), z0 body bottom, zb belt, zr roof
#  cab: (rear, front) of the cabin base, rake_f/rake_r: windshield / back lean, tumble: cabin narrowing
#  wr wheel radius, wy (front, rear) wheel y, nb/nc: plan & vertical superellipse exponents
KINDS = {
    'mini':  dict(L=3.24, W=1.62, z0=0.22, zb=0.96, zr=1.78, cab=(-1.50, 0.48), rake_f=0.34, rake_r=0.07, tumble=0.13,
                  wr=0.34, wy=(1.08, -1.08), tw=0.26, hood=0.07, nb=(6.0, 4.0), nc=(5.0, 4.5), doors=2, wins=[(0.06, 0.80), (-0.78, -0.06)]),
    'wagon': dict(L=3.86, W=1.66, z0=0.22, zb=0.98, zr=1.72, cab=(-1.84, 0.58), rake_f=0.34, rake_r=0.04, tumble=0.12,
                  wr=0.35, wy=(1.30, -1.26), tw=0.27, hood=0.07, nb=(6.0, 4.0), nc=(6.0, 4.5), doors=3, wins=[(0.30, 0.82), (-0.30, 0.22), (-0.86, -0.38)]),
    'hatch': dict(L=3.55, W=1.70, z0=0.24, zb=0.94, zr=1.60, cab=(-1.48, 0.52), rake_f=0.42, rake_r=0.46, tumble=0.16,
                  wr=0.34, wy=(1.16, -1.14), tw=0.27, hood=0.10, nb=(4.5, 3.4), nc=(3.6, 3.4), doors=2, wins=[(0.04, 0.74), (-0.62, -0.04)]),
    'van':   dict(L=3.62, W=1.64, z0=0.24, zb=0.95, zr=2.02, cab=(-1.76, 1.30), rake_f=0.32, rake_r=0.02, tumble=0.06,
                  wr=0.34, wy=(1.14, -1.16), tw=0.27, hood=0.04, nb=(7.0, 4.5), nc=(6.0, 5.0), doors=3, wins=[(0.50, 0.86), (-0.10, 0.42), (-0.86, -0.18)]),
    'kei':   dict(L=3.62, W=1.62, z0=0.26, zb=0.98, zr=1.86, cab=(0.30, 1.42), rake_f=0.18, rake_r=0.0, tumble=0.06,
                  wr=0.34, wy=(1.16, -1.14), tw=0.27, hood=0.04, nb=(7.0, 4.5), nc=(6.0, 5.0), doors=1, wins=[(-0.55, 0.75)]),
    'deliv': dict(L=4.20, W=1.78, z0=0.26, zb=1.02, zr=2.30, cab=(-2.06, 1.66), rake_f=0.34, rake_r=0.02, tumble=0.05,
                  wr=0.38, wy=(1.36, -1.36), tw=0.30, hood=0.04, nb=(7.0, 4.5), nc=(7.0, 5.0), doors=1, wins=[(0.66, 0.90)], rear_win=False),
}


def _ao(z0, z1, lo=0.7):
    def f(co):
        t = max(0.0, min(1.0, (co.z - z0) / max(1e-4, z1 - z0)))
        return lo + (1 - lo) * t
    return f


def blob(mb, c, half, mat, col, rot=None, n=2.2):
    bm, _ = rbox(half, n, n, [-1, 0, 1], [-1, 0, 1], [-1, 0, 1])
    m = T(c) @ (rot if rot is not None else Matrix.Identity(4))
    put(mb, xform(bm, m), (mat, col))


def soft_box(mb, c, half, mat, col, n=(5, 5), res=None, rot=None, ao=None, deform=None, big=False):
    lat = lattice(0.8) if big else [-1.0, 0.0, 1.0]
    bm, _ = rbox(half, n[0], n[1], lat, lat, lat, deform=deform)
    m = T(c) @ (rot if rot is not None else Matrix.Identity(4))
    put(mb, xform(bm, m), (mat, col), ao=ao)


# ----------------------------------------------------------------------------------- wheels
def wheel(name, r, w, parent, pos, side, hub=HUB, segs=14):
    """Chunky tyre with a domed pale hubcap on the outer side (side = -1 left / +1 right)."""
    mb = MB()
    s = side
    hw = w / 2
    prof = [(-hw * s + 0.03 * s, 0.0), (-hw * s, r * 0.5), (-hw * s, r - 0.085), (-hw * s + 0.07 * s, r - 0.008),
            (hw * s - 0.07 * s, r - 0.008), (hw * s, r - 0.085), (hw * s, r * 0.6), (hw * s - 0.06 * s, 0.0)]
    bm, info = lathe(prof, segs=segs, axis='X')
    put(mb, bm, ('M_Rubber', TYRE))
    # hubcap: dish with a ring of dark holes and a domed centre cap
    x0 = hw * s - 0.05 * s
    hp = [(x0 + 0.075 * s, 0.0), (x0 + 0.06 * s, 0.075), (x0 + 0.045 * s, r * 0.36), (x0 + 0.05 * s, r * 0.5),
          (x0 + 0.02 * s, r * 0.61), (x0 - 0.02 * s, 0.0)]
    bm, info = lathe(hp, segs=12, axis='X', phase=math.pi / 12)

    def hstyle(f):
        band, k = info.get(f, (0, 0))
        if band == 1 and k % 2 == 0:
            return ('M_CarPaint', HUB_DARK)
        if band == 0:
            return ('M_CarPaint', shade(hub, 0.3))
        return ('M_CarPaint', hub)
    put(mb, bm, hstyle)
    o = mb.obj(name, parent)
    o.location = pos
    return o


def add_wheels(body, K, hub=HUB):
    wr, tw, W = K['wr'], K['tw'], K['W']
    fy, ry = K['wy']
    x = W / 2 - tw / 2 + 0.01
    for nm, sx, y in (('Wheel_FL', -1, fy), ('Wheel_FR', 1, fy), ('Wheel_RL', -1, ry), ('Wheel_RR', 1, ry)):
        wheel(nm, wr, tw, body, (sx * x, y, wr), sx, hub=hub)


# ----------------------------------------------------------------------------------- the car
def build_car(name, kind, paint, roof=None, rack=False, cargo='luggage', taxi=False, deliver=False, woodie=False,
              stripe=None, hub=HUB, interior=True, seed=0):
    K = KINDS[kind]
    rng = random.Random(seed)
    L, W, z0, zb, zr = K['L'], K['W'], K['z0'], K['zb'], K['zr']
    cb0, cb1 = K['cab']
    wr = K['wr']
    body_c = hexc(PAINT[paint]) if isinstance(paint, str) else paint
    roof_c = roof if roof is not None else (CREAM_W if paint == 'cream' else CREAM)
    mb = MB()

    # ------------------------------------------------ lower body: a plump rounded tub
    ca, cbh = W / 2 * 0.93, (cb1 - cb0) / 2
    a, b, c = W / 2, L / 2, (zb - z0) / 2
    zc = (zb + z0) / 2

    def body_def(p):
        t = (p.z + c) / (2 * c)
        p.x *= 1 - 0.07 * (1 - t) ** 2                 # tuck the bottom under
        p.x *= 1 + 0.025 * (1 - (p.y / b) ** 2)         # and bulge the flanks a touch
        yf = (p.y - cb1) / max(0.1, b - cb1)
        p.z -= K['hood'] * smooth01(yf) * max(0.0, t - 0.3) / 0.7 * 2 * c * 0.5
        return p
    bm, _ = rbox((a, b, c), K['nb'][0], K['nb'][1], lattice(0.5, 0.85, 0.96), lattice(0.3, 0.6, 0.82, 0.94),
                 lattice(0.5, 0.85, 0.96), center=(0, 0, zc), deform=body_def)
    # wheel arches
    R0 = wr + 0.075
    cutters = [cylinder_x(sx * (W / 2 - 0.40), sx * (W / 2 + 0.3), y, wr + 0.02, R0, segs=18) for sx in (-1, 1) for y in K['wy']]
    bm = boolean(bm, cutters)
    surf = Surface(bm)

    def well(f):
        cen = f.calc_center_median()
        for y in K['wy']:
            if math.hypot(cen.y - y, cen.z - wr - 0.02) < R0 + 0.004 and abs(cen.x) < W / 2 - 0.02 and abs(f.normal.x) < 0.6:
                return True
        return False

    def body_style(f):
        if well(f):
            return ('M_CarPaint', WELL)
        cen = f.calc_center_median()
        if f.normal.z > 0.6 and abs(cen.x) < ca * 0.7 and cb0 + 0.25 < cen.y < cb1 - 0.3 and cen.z > zb - 0.06:
            return ('M_CarPaint', hexc('#4E4540'))
        if woodie and abs(f.normal.x) > 0.55 and z0 + 0.22 < cen.z < zb - 0.08 and cb0 - 0.2 < cen.y < cb1 - 0.1:
            return ('M_CarPaint', hexc('#B9824F'))
        if stripe is not None and abs(f.normal.x) > 0.4 and zb - 0.30 < cen.z < zb - 0.18:
            return ('M_CarPaint', stripe)
        if deliver and cen.z > zb - 0.02:
            return ('M_CarPaint', roof_c)
        return ('M_CarPaint', body_c)
    put(mb, bm, body_style, ao=_ao(z0, zb * 0.75, 0.62), sharp_deg=48)

    # ------------------------------------------------ cabin: cream pillars + roof, clear glass
    ch0 = zb - 0.14
    ca, cbh, cc = W / 2 * 0.93, (cb1 - cb0) / 2, (zr - ch0) / 2
    ccy, ccz = (cb0 + cb1) / 2, (zr + ch0) / 2
    tumble, rf, rr = K['tumble'], K['rake_f'], K['rake_r']

    def pz(z):      # world z -> cabin lattice param (approx., flat region)
        return (z - ccz) / cc
    p_belt = pz(zb + 0.035)
    p_top = pz(zr - 0.12)
    zs = sorted({-1.0, -0.75, round(p_belt - 0.08, 4), round(p_belt, 4), round((p_belt + p_top) / 2, 4), round(p_top, 4), 0.86, 0.96, 1.0})

    def cab_def(p):
        tv = max(0.0, min(1.0, (p.z + ccz - zb) / (zr - zb)))
        p.x *= 1 - tumble * tv
        if p.y > 0:
            p.y -= rf * tv * min(1.0, p.y / (cbh * 0.6))
        else:
            p.y += rr * tv * min(1.0, -p.y / (cbh * 0.6))
        return p
    wins = K['wins']
    ys = sorted({-1.0, -0.93, 0.93, 1.0} | {round(v, 4) for w in wins for v in w})
    bm, params = rbox((ca, cbh, cc), K['nc'][0], K['nc'][1], lattice(0.74, 0.93), ys, zs, center=(0, ccy, ccz), deform=cab_def)
    roof_surf = Surface(bm)

    def is_glass(f):
        side, (px, py, pzz) = params.get(f, ('', (0, 0, 0)))
        inz = p_belt < pzz < p_top
        if side in ('+x', '-x') and inz:
            return any(w[0] < py < w[1] for w in wins)
        if side == '+y' and inz:
            return abs(px) < 0.74
        if side == '-y' and inz and K.get('rear_win', True):
            return abs(px) < 0.74 and pzz > p_belt + 0.02
        return False
    glass = [f for f in bm.faces if is_glass(f)]
    res = bmesh.ops.inset_region(bm, faces=glass, thickness=0.032, depth=-0.018, use_even_offset=True)
    gl = set(glass)
    edges = set()
    for f in glass:
        for e in f.edges:
            if any(o not in gl for o in e.link_faces):
                edges.add(e)
    rims = set(res['faces'])
    for f in rims:
        for e in f.edges:
            if any((o not in rims and o not in gl) for o in e.link_faces):
                edges.add(e)

    def cab_style(f):
        if f in gl:
            return ('M_GlassClear', GLASS)
        cen = f.calc_center_median()
        if deliver and cen.z < zb + 0.25:
            return ('M_CarPaint', body_c)
        return ('M_CarPaint', roof_c)
    put(mb, bm, cab_style, ao=_ao(zb - 0.1, zr, 0.85), sharp_edges=edges)

    # ------------------------------------------------ interior (seen through the glass)
    if interior:
        lin = lattice(0.8)
        bm, _ = rbox((ca * 0.9, cbh * 0.94, cc * 0.95), K['nc'][0], K['nc'][1], lin, lin, lin, center=(0, ccy, ccz - 0.01), deform=cab_def)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        put(mb, bm, ('M_CarPaint', lambda co: hexc('#4E4540') if co.z < zb + 0.04 else hexc('#DCCBAE')))
        fy = cb1 - 0.55 if kind not in ('kei', 'deliv', 'van') else cb1 - 0.75
        seat_z = zb + 0.02
        if kind == 'deliv':
            seat_z = zb + 0.05
        hs = min(1.0, (zr - zb - 0.2) / 0.62)
        for sx in (-1, 1):
            mb.box((sx * 0.34, fy, seat_z + 0.06), (0.42, 0.42, 0.14), 'M_CarPaint', TAN, bevel=0.05, segs=1)
            mb.box((sx * 0.34, fy - 0.24, seat_z + 0.08 + 0.26 * hs), (0.42, 0.13, 0.52 * hs), 'M_CarPaint', TAN, bevel=0.05, segs=1)
        if kind in ('mini', 'wagon', 'hatch', 'van'):
            ry = fy - (0.85 if kind != 'hatch' else 0.7)
            mb.box((0, ry, seat_z + 0.06), (1.05, 0.42, 0.14), 'M_CarPaint', TAN, bevel=0.05, segs=1)
            mb.box((0, ry - 0.22, seat_z + 0.08 + 0.24 * hs), (1.05, 0.13, 0.48 * hs), 'M_CarPaint', TAN, bevel=0.05, segs=1)
        # dashboard + steering wheel
        dy = cb1 - 0.12 - (0.18 if kind in ('mini', 'wagon', 'hatch') else 0.05)
        mb.box((0, dy, zb + 0.08), (W * 0.8, 0.26, 0.16), 'M_CarPaint', hexc('#5B5550'), bevel=0.05, segs=1)
        bm, _ = lathe([(-0.018, 0.13), (0.018, 0.13), (0.018, 0.16), (-0.018, 0.16)], segs=10, axis='Z', closed=True)
        put(mb, xform(bm, T(-0.34, dy - 0.2, zb + 0.24) @ R(math.radians(-62), 'X')), ('M_CarPaint', DARK))
        bm = capsule((-0.34, dy - 0.2, zb + 0.24), (-0.34, dy - 0.02, zb + 0.14), 0.025, sides=5)
        put(mb, bm, ('M_CarPaint', DARK))

    # ------------------------------------------------ front: bumper, headlights, grille, indicators
    fz = z0 + 0.1
    yb, _ = surf.front_y(1, 0, fz + 0.04, b)
    wrap = 0.35 if K['nb'][0] < 5 else 0.22

    def bump_def(p):
        p.y -= wrap * (abs(p.x) / (a + 0.03)) ** 4
        return p
    bm, _ = rbox((a + 0.03, 0.1, 0.09), 3.0, 3.0, lattice(0.6, 0.92), lattice(0.5), lattice(0.5), deform=bump_def)
    put(mb, xform(bm, T(0, yb + 0.05, fz)), ('M_CarPaint', roof_c if not deliver else CREAM))
    bm, _ = rbox((a + 0.03, 0.1, 0.09), 3.0, 3.0, lattice(0.6, 0.92), lattice(0.5), lattice(0.5), deform=lambda p: Vector((p.x, p.y + wrap * (abs(p.x) / (a + 0.03)) ** 4, p.z)))
    yr, _ = surf.front_y(-1, 0, fz + 0.04, -b)
    put(mb, xform(bm, T(0, yr - 0.05, fz)), ('M_CarPaint', roof_c if not deliver else CREAM))
    # rubber guards + plates
    for sy, yy in ((1, yb + 0.05), (-1, yr - 0.05)):
        for sx in (-1, 1):
            soft_box(mb, (sx * 0.42, yy + sy * 0.07, fz), (0.045, 0.05, 0.11), 'M_Rubber', DARK, n=(3, 3), res=(0.5,))
    soft_box(mb, (0, yb + 0.155, fz + 0.01), (0.2, 0.012, 0.055), 'M_CarPaint', hexc('#45474E'), n=(6, 6), res=(0.8,))
    hz = z0 + 0.5 * (zb - z0) + 0.08
    hx = W * 0.31
    for sx in (-1, 1):
        yh, nrm = surf.front_y(1, sx * hx, hz, b)
        n = Vector((sx * 0.12, 1, 0.05)).normalized()
        base = Vector((sx * hx, yh - 0.025, hz))
        rin, rout = 0.125, 0.168
        bm, _ = lathe([(-0.04, rin), (0.055, rin + 0.008), (0.055, rout - 0.012), (-0.04, rout)], segs=12, axis='Z', closed=True)
        put(mb, xform(bm, look_matrix(n, base)), ('M_CarPaint', roof_c if paint != 'cream' else hexc('#F8F1E2')))
        bm, _ = lathe([(0.078, 0.0), (0.065, 0.07), (0.04, rin * 0.98), (-0.02, 0.0)], segs=12, axis='Z')
        put(mb, xform(bm, look_matrix(n, base)), ('M_LampGlow', LAMP))
        # amber indicator under each headlight
        iz = fz + 0.135
        yi, _ = surf.front_y(1, sx * (hx + 0.04), iz, b)
        soft_box(mb, (sx * (hx + 0.04), yi + 0.0, iz), (0.065, 0.03, 0.03), 'M_CarLight', AMBER, n=(3, 3), res=(0.5,))
    # grille with chrome slats and a little emblem
    gz = hz - 0.03
    yg, _ = surf.front_y(1, 0, gz, b)
    soft_box(mb, (0, yg - 0.005, gz), (0.24, 0.03, 0.075), 'M_CarPaint', hexc('#34363C'), n=(4, 4), res=(0.6,))
    for k in range(3):
        mb.box((0, yg + 0.025, gz - 0.045 + k * 0.045), (0.42, 0.02, 0.018), 'M_CarPaint', hexc('#D9D7D2'))
    bm = disc((0, yg + 0.04, gz), (0, 1, 0), 0.042, segs=10, thick=0.012, bulge=0.012)
    put(mb, bm, ('M_CarPaint', hexc('#F4F1EA')))

    # ------------------------------------------------ rear: round-topped tail lights, plate, hatch handle
    tz = min(0.72, z0 + 0.6 * (zb - z0) + 0.05)
    tx = W * 0.35
    for sx in (-1, 1):
        yt, _ = surf.front_y(-1, sx * tx, tz, -b)
        soft_box(mb, (sx * tx, yt + 0.0, tz), (0.1, 0.03, 0.15), 'M_CarPaint', hexc('#5A5B61'), n=(2.6, 2.6), res=(0.5, 0.85))
        soft_box(mb, (sx * tx, yt - 0.022, tz + 0.035), (0.08, 0.022, 0.095), 'M_CarTail', TAILC, n=(2.4, 2.4), res=(0.5,))
        soft_box(mb, (sx * tx, yt - 0.02, tz - 0.09), (0.072, 0.02, 0.035), 'M_CarLight', hexc('#FFF6E6'), n=(2.4, 2.4), res=(0.5,))
    yp, _ = surf.front_y(-1, 0, tz - 0.08, -b)
    soft_box(mb, (0, yp - 0.01, tz - 0.08), (0.17, 0.015, 0.07), 'M_CarPaint', hexc('#E7CFA0'), n=(6, 6), res=(0.8,))
    yh2, _ = surf.front_y(-1, 0, tz + 0.12, -b)
    mb.box((0, yh2 - 0.012, tz + 0.12), (0.24, 0.035, 0.04), 'M_CarPaint', hexc('#D9D7D2'))

    # ------------------------------------------------ sides: mirrors, door seams, handles
    for sx in (-1, 1):
        my = cb1 - 0.22 if kind not in ('kei', 'deliv', 'van') else cb1 - 0.12
        xs_, _ = surf.side_x(sx, my, zb - 0.05, a)
        mp = Vector((sx * (abs(xs_) + 0.13), my, zb + 0.12))
        put(mb, capsule((sx * (abs(xs_) - 0.02), my + 0.02, zb - 0.02), mp + Vector((-sx * 0.04, 0, -0.02)), 0.022, sides=5), ('M_CarPaint', DARK))
        soft_box(mb, tuple(mp), (0.06, 0.12, 0.085), 'M_CarPaint', roof_c, n=(3, 3), res=(0.5,), rot=R(sx * math.radians(-12), 'Z'))
        seam_ys = []
        if K['doors'] >= 2:
            seam_ys = [cb1 - 0.12, cb0 + (cb1 - cb0) * 0.5 + 0.05]
            if K['doors'] == 3:
                seam_ys.append(cb0 + (cb1 - cb0) * 0.12 + 0.08)
        else:
            seam_ys = [cb1 - 0.1, cb0 + 0.08]
        for y in seam_ys:
            pts = []
            for k in range(3):
                z = z0 + 0.2 + (zb - 0.04 - z0 - 0.2) * k / 2
                xh, _ = surf.side_x(sx, y, z, a)
                pts.append((xh + sx * 0.002, y, z))
            put(mb, sweep(pts, 0.008, sides=4), ('M_CarPaint', shade(body_c, -0.35)))
        for y in seam_ys[:2]:
            hy = y - 0.18
            xh, _ = surf.side_x(sx, hy, zb - 0.12, a)
            mb.box((xh + sx * 0.01, hy, zb - 0.12), (0.03, 0.13, 0.03), 'M_CarPaint', hexc('#E2E0DA'))

    # ------------------------------------------------ roof extras
    rtop, _ = roof_surf.top_z(0, ccy - 0.05, zr)
    if rack:
        _roof_rack(mb, roof_surf, ccy, cbh, ca, rtop, cargo, rng)
    if taxi:
        soft_box(mb, (0, ccy, rtop + 0.12), (0.3, 0.13, 0.11), 'M_LampGlow', hexc('#FFF4C4'), n=(3, 3), res=(0.5, 0.85))
        soft_box(mb, (0, ccy, rtop + 0.03), (0.33, 0.15, 0.03), 'M_CarPaint', DARK, n=(4, 4), res=(0.6,))
        for sy in (-1, 1):
            for k in range(4):
                mb.box((-0.165 + k * 0.11, ccy + sy * 0.128, rtop + 0.13), (0.07, 0.012, 0.07), 'M_CarPaint', DARK if k % 2 == 0 else hexc('#FFFFFF'))
        # checker band along the flanks
        for sx in (-1, 1):
            for k in range(10):
                y = cb0 + 0.25 + k * 0.17
                for row in range(2):
                    z = zb - 0.17 - row * 0.085
                    xh, _ = surf.side_x(sx, y, z, a)
                    dark_sq = (k + row) % 2 == 0
                    mb.box((xh + sx * 0.003, y, z), (0.014, 0.085, 0.085), 'M_CarPaint', DARK if dark_sq else hexc('#FFFDF5'))
    if deliver:
        # a little rounded roof sign and a round badge on each flank
        soft_box(mb, (0, ccy + 0.6, rtop + 0.28), (0.6, 0.06, 0.2), 'M_CarPaint', body_c, n=(4, 4), res=(0.6, 0.9))
        for sy in (-1, 1):
            soft_box(mb, (0, ccy + 0.6 + sy * 0.062, rtop + 0.28), (0.52, 0.01, 0.14), 'M_CarPaint', CREAM_W, n=(5, 5), res=(0.8,))
            for k in range(3):
                blob(mb, (-0.24 + k * 0.24, ccy + 0.6 + sy * 0.075, rtop + 0.28), (0.07, 0.015, 0.07), 'M_CarPaint', [hexc('#E8695A'), hexc('#7FB069'), hexc('#F2B94B')][k])
        for sy in (-0.5, 0.5):
            put(mb, capsule((0, ccy + 0.6 + sy, rtop - 0.02), (0, ccy + 0.6 + sy, rtop + 0.1), 0.02, sides=5), ('M_CarPaint', DARK))
        for sx in (-1, 1):
            yb2 = ccy - 0.4
            xh, n = roof_surf.side_x(sx, yb2, zb + 0.6, ca)
            bm = disc((xh + sx * 0.005, yb2, zb + 0.6), (sx, 0, 0), 0.34, segs=18, thick=0.012, bulge=0.01)
            put(mb, bm, ('M_CarPaint', CREAM_W))
            bm = disc((xh + sx * 0.022, yb2, zb + 0.6), (sx, 0, 0), 0.2, segs=14, thick=0.008, bulge=0.012)
            put(mb, bm, ('M_CarPaint', body_c))
            bm = disc((xh + sx * 0.035, yb2, zb + 0.62), (sx, 0, 0), 0.09, segs=10, thick=0.006, bulge=0.01)
            put(mb, bm, ('M_CarPaint', hexc('#F2B94B')))

    if kind == 'kei':
        _kei_bed(mb, K, body_c, roof_c, rng)
    if deliver:
        # rear double doors: a centre seam, two handles and little hinges
        pts = []
        for k in range(5):
            z = zb + 0.05 + (zr - zb - 0.25) * k / 4
            yy, _ = roof_surf.front_y(-1, 0, z, cb0)
            pts.append((0, yy - 0.003, z))
        put(mb, sweep(pts, 0.009, sides=4), ('M_CarPaint', shade(roof_c, -0.4)))
        for sx in (-1, 1):
            z = zb + 0.55
            yy, _ = roof_surf.front_y(-1, sx * 0.1, z, cb0)
            soft_box(mb, (sx * 0.1, yy - 0.015, z), (0.02, 0.02, 0.09), 'M_CarPaint', hexc('#D9D7D2'), n=(3, 3), res=(0.5,))
            for z in (zb + 0.2, zr - 0.35):
                yy, _ = roof_surf.front_y(-1, sx * (ca * 0.8), z, cb0)
                soft_box(mb, (sx * ca * 0.8, yy - 0.01, z), (0.05, 0.015, 0.03), 'M_CarPaint', DARK, n=(3, 3), res=(0.5,))

    body = mb.obj(name)
    add_wheels(body, K, hub)
    return body


def _roof_rack(mb, roof_surf, ccy, cbh, ca, rtop, cargo, rng):
    rz = rtop + 0.1
    rx = ca * 0.62
    y0, y1 = ccy - cbh * 0.62, ccy + cbh * 0.5
    for sx in (-1, 1):
        x = sx * rx
        put(mb, sweep([(x, y0 - 0.02, rtop - 0.01), (x, y0 + 0.04, rz), (x, y1 - 0.04, rz), (x, y1 + 0.02, rtop - 0.01)], 0.022, sides=6), ('M_PaintedMetal', RACK))
    for k in range(4):
        y = y0 + 0.08 + (y1 - y0 - 0.16) * k / 3
        put(mb, sweep([(-rx, y, rz), (rx, y, rz)], 0.017, sides=5, caps=False), ('M_PaintedMetal', RACK))
    for sx in (-1, 1):
        put(mb, sweep([(sx * rx, y0 + 0.04, rz + 0.1), (sx * rx, y1 - 0.04, rz + 0.1)], 0.016, sides=5), ('M_PaintedMetal', RACK))
        for y in (y0 + 0.08, (y0 + y1) / 2, y1 - 0.08):
            put(mb, sweep([(sx * rx, y, rz), (sx * rx, y, rz + 0.1)], 0.014, sides=4, caps=False), ('M_PaintedMetal', RACK))
    if cargo is None:
        return
    base = rz + 0.02
    # brown suitcase (front half) with two cream straps, buckles and a handle
    case_c = hexc('#B5693B'); strap = hexc('#E3D2AE'); buckle = hexc('#C9A45C')
    cy = y0 + (y1 - y0) * 0.62
    cw, cd, chh = rx * 0.72, 0.24, 0.16
    cx = -rx * 0.18
    soft_box(mb, (cx, cy, base + chh), (cw, cd, chh), 'M_CarPaint', case_c, n=(6, 6), big=True)
    for k in (-1, 1):
        sxp = cx + k * cw * 0.52
        soft_box(mb, (sxp, cy, base + chh), (0.035, cd + 0.008, chh + 0.008), 'M_CarPaint', strap, n=(8, 8), res=(0.7, 0.95))
        mb.box((sxp, cy + cd + 0.01, base + chh * 1.25), (0.075, 0.02, 0.06), 'M_CarPaint', buckle)
    put(mb, sweep([(cx - 0.09, cy + cd - 0.01, base + chh * 2 - 0.01), (cx - 0.07, cy + cd - 0.01, base + chh * 2 + 0.06), (cx + 0.07, cy + cd - 0.01, base + chh * 2 + 0.06), (cx + 0.09, cy + cd - 0.01, base + chh * 2 - 0.01)], 0.018, sides=5), ('M_CarPaint', shade(case_c, -0.25)))
    # rolled green sleeping mat across the back with brown straps and spiral ends
    mat_c = hexc('#6F8D4B'); mat_l = hexc('#93AE68')
    my = y0 + (y1 - y0) * 0.2
    mr = 0.15
    ml = rx * 0.88
    prof = [(-ml, 0.0), (-ml, mr * 0.4), (-ml, mr * 0.75), (-ml + 0.03, mr), (ml - 0.03, mr), (ml, mr * 0.75), (ml, mr * 0.4), (ml, 0.0)]
    bm, info = lathe(prof, segs=12, axis='X')

    def mstyle(f):
        band, k = info.get(f, (4, 0))
        if band in (0, 6):
            return ('M_CarPaint', mat_l)
        if band in (1, 5):
            return ('M_CarPaint', shade(mat_c, -0.2))
        return ('M_CarPaint', mat_c)
    put(mb, xform(bm, T(0.04, my, base + mr)), mstyle)
    for x in (-ml * 0.5, ml * 0.5):
        bm, _ = lathe([(-0.03, mr + 0.012), (0.03, mr + 0.012), (0.03, mr - 0.01), (-0.03, mr - 0.01)], segs=10, axis='X', closed=True)
        put(mb, xform(bm, T(0.04 + x, my, base + mr)), ('M_CarPaint', hexc('#6B4630')))
    if cargo == 'luggage':
        # a little leafy plant tucked behind the suitcase
        px, py = rx * 0.62, cy - 0.05
        bm, _ = lathe([(0.0, 0.0), (0.0, 0.08), (0.14, 0.1), (0.16, 0.11), (0.16, 0.0)], segs=10, axis='Z')
        put(mb, xform(bm, T(px, py, base)), ('M_CarPaint', hexc('#D88A5C')))
        leaf = hexc('#5E9A45')
        for k in range(5):
            ang = k * 2 * math.pi / 5 + rng.uniform(-0.2, 0.2)
            tilt = math.radians(rng.uniform(25, 45))
            rot = R(ang, 'Z') @ R(tilt, 'X')
            ctr = Vector((px, py, base + 0.15)) + (rot @ Vector((0, 0, 0.15, 0))).to_3d()
            blob(mb, tuple(ctr), (0.065, 0.025, 0.16), 'M_CarPaint', shade(leaf, rng.uniform(-0.1, 0.12)), rot=rot.to_3x3().to_4x4())
        blob(mb, (px, py, base + 0.28), (0.06, 0.06, 0.1), 'M_CarPaint', shade(leaf, 0.15))


def _kei_bed(mb, K, body_c, roof_c, rng):
    """Flat bed with drop-side gates and a couple of produce crates (kei truck)."""
    L, W, zb = K['L'], K['W'], K['zb']
    y0, y1 = -L / 2 + 0.06, K['cab'][0] - 0.06
    bed_z = zb - 0.02
    soft_box(mb, (0, (y0 + y1) / 2, bed_z), (W / 2 - 0.02, (y1 - y0) / 2, 0.03), 'M_CarPaint', shade(body_c, -0.1), n=(8, 8), res=(0.9,))
    gh = 0.26
    for sx in (-1, 1):
        soft_box(mb, (sx * (W / 2 - 0.04), (y0 + y1) / 2, bed_z + gh / 2), (0.035, (y1 - y0) / 2, gh / 2), 'M_CarPaint', roof_c, n=(6, 6), res=(0.8,))
    soft_box(mb, (0, y0 + 0.03, bed_z + gh / 2), (W / 2 - 0.04, 0.035, gh / 2), 'M_CarPaint', roof_c, n=(6, 6), res=(0.8,))
    soft_box(mb, (0, y1 - 0.02, bed_z + gh * 0.9), (W / 2 - 0.06, 0.035, gh * 0.9), 'M_CarPaint', roof_c, n=(6, 6), res=(0.8,))
    for i, (x, y, fruit) in enumerate(((-0.38, y0 + 0.45, '#E8574A'), (0.36, y0 + 0.5, '#F2A33A'), (0.0, y1 - 0.42, '#86B95A'))):
        mb.box((x, y, bed_z + 0.2), (0.56, 0.48, 0.36), 'M_Wood', hexc('#F1DDBE'), bevel=0.03, segs=1)
        for k in range(4):
            blob(mb, (x - 0.13 + (k % 2) * 0.26, y - 0.1 + (k // 2) * 0.2, bed_z + 0.4), (0.11, 0.11, 0.09), 'M_CarPaint', shade(hexc(fruit), rng.uniform(-0.08, 0.08)))


# ----------------------------------------------------------------------------------- the line-up
# (kind, paint, rack, extras)
PARKED = [
    ('mini', 'cream', True, {}),                    # car_0
    ('mini', 'sage', False, {}),                    # car_1
    ('mini', 'mustard', True, {}),                  # car_2
    ('wagon', 'sage', False, {'woodie': True}),     # car_3
    ('mini', 'red', False, {}),                     # car_4
    ('hatch', 'mint', False, {}),                   # car_5
    ('kei', 'red', False, {}),                      # car_6
    ('van', 'blue', False, {}),                     # car_7
    ('mini', 'blue', True, {'cargo': 'mat'}),       # car_8
    ('hatch', 'peach', False, {}),                  # car_9
    ('wagon', 'mustard', True, {'cargo': 'mat'}),   # car_10
    ('van', 'cream', False, {'stripe': hexc('#D95A4C')}),   # car_11
]


def build(id_):
    if id_.startswith('car_'):
        i = int(id_[4:])
        k, c, rack, ex = PARKED[i]
        return build_car(id_, k, c, rack=rack, seed=i, **ex)
    if id_ == 'vehicle_taxi':
        return build_car('vehicle_taxi', 'mini', 'taxi', taxi=True, seed=40)
    if id_ == 'vehicle_delivery':
        return build_car('vehicle_bus', 'deliv', 'red', deliver=True, seed=41)
    if id_ == 'taxi_stand':
        return taxi_stand('taxi_stand')
    raise KeyError(id_)


ALL = ['car_%d' % i for i in range(12)] + ['vehicle_taxi', 'vehicle_delivery', 'taxi_stand']


def taxi_stand(name):
    mb = MB()
    yellow = hexc('#FFD24A'); dark = hexc('#3B3B44'); cream = hexc('#FFF8EC')
    mb.cyl((0, 0, 0), 0.07, 2.6, 'M_PaintedMetal', hexc('#5E7FA8'), n=10)
    mb.box((0, 0.02, 2.55), (0.95, 0.12, 0.62), 'M_Paint', yellow, bevel=0.08, segs=2)
    for k in range(6):
        mb.box((-0.375 + k * 0.15, 0.09, 2.33), (0.15, 0.02, 0.1), 'M_Paint', dark if k % 2 == 0 else cream)
    # a little car pictogram
    mb.box((0, 0.09, 2.62), (0.42, 0.02, 0.14), 'M_Paint', dark, bevel=0.03, segs=1)
    mb.box((0, 0.09, 2.74), (0.24, 0.02, 0.12), 'M_Paint', dark, bevel=0.03, segs=1)
    for sx in (-0.13, 0.13):
        mb.cyl((sx, 0.11, 2.55), 0.05, 0.02, 'M_Paint', cream, n=10, rot=Matrix.Rotation(-math.pi / 2, 4, 'X'))
    mb.sphere((0, 0, 2.95), 0.09, 'M_PaintedMetal', hexc('#5E7FA8'), subdiv=1)
    # a bench to wait on
    wood = hexc('#CFA073')
    for k in range(3):
        mb.box((1.4, -0.15 + k * 0.16, 0.48), (1.5, 0.13, 0.05), 'M_Wood', wood, bevel=0.02, segs=1)
    mb.box((1.4, -0.33, 0.78), (1.5, 0.06, 0.32), 'M_Wood', wood, bevel=0.02, segs=1)
    for sx in (0.75, 2.05):
        mb.box((sx, 0, 0.24), (0.07, 0.45, 0.48), 'M_PaintedMetal', hexc('#5E7FA8'))
    # flower pot by the sign
    mb.cyl((-0.6, 0.0, 0), 0.22, 0.38, 'M_ConcreteSmooth', hexc('#E7A07F'), n=10, r2=0.28)
    mb.sphere((-0.6, 0.0, 0.55), 0.28, 'M_LeafBlob', hexc('#6CBE52'), subdiv=2)
    for a in range(5):
        mb.sphere((-0.6 + 0.18 * math.cos(a * 1.3), 0.18 * math.sin(a * 1.3), 0.72), 0.08, 'M_LeafBlob', hexc('#FF8A6B'), subdiv=1)
    return mb.obj(name)


if __name__ == '__main__':
    reset()
    args = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    ids = [a for a in args if not a.startswith('--')] or [i for i in ALL if i != 'taxi_stand']
    for id_ in ids:
        clear_scene()
        o = build(id_)
        print('tris', id_, tris_recursive(o))
        export([o], PROPS + id_ + '.fbx')
        print('exported', id_)
