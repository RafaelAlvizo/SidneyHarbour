"""Storybook toy boats (v0.7): chunky cute boats - plump white/cream hulls with coloured stripes,
wooden decks, rounded cabins with dark glass, fat billowing sails, little flags, life rings, fenders.

Blender: bow faces +Y (Unity +Z), origin at the waterline centre (z = 0 is the sea surface).
Footprints follow the previous models so marina berths and sea loops still fit.

  moored in the marina (SidneyTownBuilder 'boat' / 'boat_small'):
    boat_0..3        yachts with furled sails (boat_2 is a motor cruiser), 8-11 m
    boat_small_0..2  rowboat / dinghy with outboard / little skiff, ~4.8 m
  sailing loops at sea (SidneyStreets.Boats):
    boat_fishing, boat_sail, boat_cruiser
  new variety (not yet referenced by the Unity side):
    boat_sail_1 (catboat), boat_sail_2 (two-sail sloop), boat_ferry (little passenger ferry), boat_kayak

    python make_boats.py -- <out dir> [ids...]
"""
import sys, os, math, random, bisect
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *
from toylib import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'

WHITE = hexc('#FBF7EE'); CREAM = hexc('#F3E8D2'); NAVY = hexc('#2F5D8A'); RED = hexc('#D9573F'); TEAL = hexc('#3F8796')
WOOD = hexc('#FFF1DE')      # M_Wood is tinted warm wood in Unity: keep the vertex colour pale
WOOD_D = hexc('#E8CFAE')
GLASS = hexc('#9FB8CC')
METAL = hexc('#D8DADC'); DARK = hexc('#45474D')
ANTIFOUL = hexc('#C8553D')


def ao_hull(top):
    def f(co):
        return 0.75 + 0.25 * max(0.0, min(1.0, (co.z + 0.6) / (top + 0.6)))
    return f


# ----------------------------------------------------------------------------------- hull
class Hull:
    def __init__(self, mb, L, W, top, bottom, topside=WHITE, stripe=NAVY, under=ANTIFOUL, boot=None, deck=WOOD,
                 sheer=0.25, taper=0.8, transom=0.88, n=(2.6, 2.3), planks=10, open_depth=0.0, inner=WOOD, rail=None,
                 rail_c=WOOD_D, stripe_w=0.14, stripe2=None):
        self.L, self.W, self.top, self.bottom = L, W, top, bottom
        a, b, H = W / 2, L / 2, top - bottom
        self.a, self.b, self.H, self.n = a, b, H, n
        self.sheer, self.taper, self.transom = sheer, taper, transom
        xs = sorted(set([round(-1 + 2 * i / planks, 4) for i in range(planks + 1)]) | {-0.97, 0.97})
        ys = lattice(0.25, 0.5, 0.7, 0.85, 0.95)
        pw = round(-top / H, 4)
        pb = round(-(top - 0.12) / H, 4)
        ps1 = round(-stripe_w / H, 4)
        ps2a, ps2b = round(-(stripe_w + 0.3) / H, 4), round(-(stripe_w + 0.14) / H, 4)
        zs = {-1.0, -0.8, -0.55, pw, -0.03, 0.0, ps1}
        if boot is not None:
            zs.add(pb)
        if stripe2 is not None:
            zs |= {ps2a, ps2b}
        zs = sorted(z for z in zs if -1.0 <= z <= 0.0)
        mids = [(z0_ + z1_) / 2 for z0_, z1_ in zip(zs[:-1], zs[1:])]
        if max(abs(m_ - pw) for m_ in mids) > 0:
            zs = sorted(set(zs) | {round((pw - 1) / 2, 4), round((pw + ps1) / 2, 4)})
        bm, params = rbox((a, b, H), n[0], n[1], xs, ys, zs, center=(0, 0, top), deform=self.deform)
        self.surf = Surface(bm)
        inner_faces = set()
        if open_depth > 0:
            topf = [f for f in bm.faces if params.get(f, ('',))[0] == '+z']
            bmesh.ops.delete(bm, geom=topf, context='FACES_ONLY')
            # inner shell: the same shape, a little smaller, facing inwards
            ai, bi, Hi = a - 0.09, b - 0.13, open_depth
            dfi = self.make_deform(ai, bi, Hi, sheer * (bi / b) ** 2)
            ibm, iparams = rbox((ai, bi, Hi), n[0], n[1], xs, ys, [-1.0, -0.6, -0.3, 0.0], center=(0, 0, top), deform=dfi)
            dead = [f for f in ibm.faces if iparams.get(f, ('',))[0] == '+z']
            bmesh.ops.delete(ibm, geom=dead, context='FACES_ONLY')
            bmesh.ops.reverse_faces(ibm, faces=ibm.faces)
            put(mb, ibm, lambda f: ('M_Wood', inner if bisect.bisect(xs, iparams.get(f, ('', (0, 0, 0)))[1][0]) % 2 else shade(inner, -0.06)),
                ao=lambda co: 0.7 + 0.3 * max(0.0, min(1.0, (co.z - (top - Hi)) / Hi)))
            rail = rail or 0.065
            rail_c = rail_c if rail_c is not None else WOOD_D
        def style(f):
            side, (px, py, pz) = params.get(f, ('', (0, 0, 0)))
            if f in inner_faces:
                if side == '+z':
                    i = bisect.bisect(xs, px)
                    return ('M_Wood', inner if i % 2 else shade(inner, -0.06))
                return ('M_Paint', shade(inner, -0.02) if open_depth > 0 else inner)
            if side == '+z':
                i = bisect.bisect(xs, px)
                return ('M_Wood', deck if i % 2 else shade(deck, -0.07))
            if side == '-z' or pz < pw:
                return ('M_Paint', under)
            if boot is not None and pz < pb:
                return ('M_Paint', boot)
            if pz > ps1:
                return ('M_Paint', stripe)
            if stripe2 is not None and ps2a < pz < ps2b:
                return ('M_Paint', stripe2)
            return ('M_Paint', topside)
        put(mb, bm, style, ao=ao_hull(top), sharp_deg=50)
        if rail:
            pts = self.outline(40, inset=0.97 if open_depth <= 0 else 1 - 0.045 / a)
            put(mb, sweep(pts + [pts[0]], rail, sides=6), ('M_Wood', rail_c))

    def _sheer_at(self, y):
        return self.sheer * max(0.0, y / self.b) ** 2

    def make_deform(self, a, b, H, sheer):
        taper, transom = self.taper, self.transom

        def d(p):
            u = p.y / b
            if u > 0:
                p.x *= 1 - taper * u ** 1.8
                p.z *= 1 - 0.45 * u ** 2
            if p.y < -b * transom:
                p.y = -b * transom
            if u < 0:
                p.z *= 1 - 0.25 * (-u) ** 3
            p.z += sheer * max(0.0, u) ** 2 * (1 + p.z / H)
            return p
        return d

    def deform(self, p):
        return self.make_deform(self.a, self.b, self.H, self.sheer)(p)

    def outline(self, n=40, inset=1.0, z_off=0.0):
        a, b = self.a, self.b
        n1 = self.n[0]
        pts = []
        for k in range(n):
            t = 2 * math.pi * k / n
            cx, cy = math.cos(t), math.sin(t)
            m = max(abs(cx), abs(cy)); cx /= m; cy /= m
            f = (abs(cx) ** n1 + abs(cy) ** n1) ** (1 / n1)
            p = Vector((cx / f * a * inset, cy / f * b * inset, 0))
            p = self.deform(p)
            pts.append((p.x, p.y, p.z + self.top + z_off))
        return pts

    def deck_z(self, x, y):
        z, _ = self.surf.top_z(x, y, self.top)
        return z

    def half_width(self, y, z=None):
        x, _ = self.surf.side_x(1, y, (z if z is not None else self.top - 0.1), self.a)
        return x


# ----------------------------------------------------------------------------------- parts
def cabin(mb, c, half, body=WHITE, roof=None, glass=GLASS, n=(3.2, 3.5), rake=0.25, rake_r=0.05, tumble=0.12,
          wins=((-0.75, 0.75),), band=(-0.1, 0.55), front=True, back=False, roof_lip=True):
    """Rounded coach-roof / wheelhouse with a band of dark windows."""
    a, b, h = half
    cx, cy, cz = c

    def d(p):
        tv = max(0.0, min(1.0, (p.z + h) / (2 * h)))
        p.x *= 1 - tumble * tv
        if p.y > 0:
            p.y -= rake * tv * min(1.0, p.y / (b * 0.6))
        else:
            p.y += rake_r * tv * min(1.0, -p.y / (b * 0.6))
        return p
    ys = sorted({-1.0, -0.93, 0.93, 1.0} | {round(v, 4) for w in wins for v in w})
    zs = sorted({-1.0, -0.6, band[0], band[1], 0.85, 1.0})
    bm, params = rbox(half, n[0], n[1], lattice(0.75, 0.93), ys, zs, center=c, deform=d)
    surf = Surface(bm)

    def is_glass(f):
        side, (px, py, pz) = params.get(f, ('', (0, 0, 0)))
        if not (band[0] < pz < band[1]):
            return False
        if side in ('+x', '-x'):
            return any(w[0] < py < w[1] for w in wins)
        if side == '+y' and front:
            return abs(px) < 0.75
        if side == '-y' and back:
            return abs(px) < 0.6
        return False
    gl = [f for f in bm.faces if is_glass(f)]
    bmesh.ops.inset_region(bm, faces=gl, thickness=0.04, depth=-0.025, use_even_offset=True)
    gls = set(gl)
    edges = [e for f in gl for e in f.edges if any(o not in gls for o in e.link_faces)]
    rc = roof if roof is not None else body

    def st(f):
        if f in gls:
            return ('M_CarGlass', glass)
        side, (px, py, pz) = params.get(f, ('', (0, 0, 0)))
        if pz > 0.86 or (side == '+z'):
            return ('M_Paint', rc)
        return ('M_Paint', body)
    put(mb, bm, st, sharp_edges=edges, ao=lambda co: 0.8 + 0.2 * max(0, min(1, (co.z - (cz - h)) / (2 * h))))
    return surf


def soft(mb, c, half, mat, col, n=(4, 4), rot=None, res=None):
    lat = lattice(*res) if res else [-1.0, 0.0, 1.0]
    bm, _ = rbox(half, n[0], n[1], lat, lat, lat)
    put(mb, xform(bm, T(c) @ (rot if rot is not None else Matrix.Identity(4))), (mat, col))


def tube(mb, pts, r, col, mat='M_PaintedMetal', sides=6, caps=True):
    put(mb, sweep(pts, r, sides=sides, caps=caps), (mat, col))


def life_ring(mb, c, normal, r=0.3, t=0.075, segs=12):
    bm, info = lathe([(-t, r - t), (t, r - t), (t, r + t), (-t, r + t)], segs=segs, axis='Z', closed=True)
    bm2, info2 = lathe([(-t * 0.95, r - t * 1.05), (t * 0.95, r - t * 1.05), (t * 0.95, r + t * 1.05), (-t * 0.95, r + t * 1.05)], segs=segs, axis='Z', closed=True)
    bm2.free()
    xform(bm, look_matrix(normal, c))
    put(mb, bm, lambda f: ('M_Paint', RED if (info.get(f, (0, 0))[1] // 3) % 2 == 0 else WHITE))


def fender(mb, c, col=WHITE):
    soft(mb, c, (0.11, 0.11, 0.22), 'M_Paint', col, n=(2.2, 2.2))
    soft(mb, (c[0], c[1], c[2] + 0.2), (0.03, 0.03, 0.05), 'M_Paint', NAVY, n=(2, 2))


def flag(mb, base, h=0.6, col=RED, col2=WHITE, pole=True, length=0.55, up=True):
    x, y, z = base
    if pole:
        tube(mb, [(x, y, z), (x, y, z + h)], 0.022, METAL, sides=5)
    zt = z + h - 0.02
    pts = [(x, y, zt), (x, y, zt - 0.28), (x, y - length, zt - 0.1)]
    for sx in (-1, 1):
        q = [(px + sx * 0.008, py, pz) for px, py, pz in pts]
        mb.face(q, 'M_Paint', col, out=(sx, 0, 0))
    q = [(x + 0.0, y - 0.01, zt - 0.06), (x, y - 0.01, zt - 0.22), (x, y - length * 0.45, zt - 0.12)]
    for sx in (-1, 1):
        mb.face([(px + sx * 0.012, py, pz) for px, py, pz in q], 'M_Paint', col2, out=(sx, 0, 0))


def sail(mb, tack, head, clew, billow=0.45, col=CREAM, bands=(), nu=12, nv=8, roach=0.15, side=1):
    """Fat double-sided sail; bands = [(u0, u1, colour)] horizontal stripes (u along the luff)."""
    tack, head, clew = Vector(tack), Vector(head), Vector(clew)
    bm = bmesh.new()
    info = {}
    for s_ in (1, -1):
        rows = []
        for i in range(nu + 1):
            u = i / nu
            if i == nu:
                rows.append([bm.verts.new(head + Vector((s_ * 0.012, 0, 0)))])
                continue
            luff = tack + (head - tack) * u
            leech = clew + (head - clew) * u
            row = []
            for j in range(nv + 1):
                v = j / nv
                p = luff + (leech - luff) * v
                # roach: let the leech bulge aft a little
                p += (leech - luff).normalized() * 0 + Vector((0, -1, 0)) * roach * math.sin(math.pi * v) * math.sin(math.pi * u) * 0.0
                bul = billow * math.sin(math.pi * min(1.0, v * 1.05)) * (1 - u) ** 0.7 * (0.6 + 0.4 * math.sin(math.pi * min(1.0, 0.25 + u)))
                p += Vector((side * bul + s_ * 0.012, 0, 0))
                row.append(bm.verts.new(p))
            rows.append(row)
        for i in range(nu):
            r0, r1 = rows[i], rows[i + 1]
            for j in range(nv):
                if len(r1) == 1:
                    vs = [r0[j], r0[j + 1], r1[0]]
                else:
                    vs = [r0[j], r0[j + 1], r1[j + 1], r1[j]]
                try:
                    f = bm.faces.new(vs)
                except ValueError:
                    continue
                f.normal_update()
                want = s_ * side
                if f.normal.x * want < 0:
                    f.normal_flip()
                info[f] = (i + 0.5) / nu

    def st(f):
        u = info.get(f, 0.5)
        for u0, u1, c in bands:
            if u0 <= u < u1:
                return ('M_Canvas', c)
        return ('M_Canvas', col)
    put(mb, bm, st)


def mast(mb, x, y, z0, h, r=0.075, col=WHITE):
    tube(mb, [(x, y, z0), (x, y, z0 + h)], r, col, sides=8)
    soft(mb, (x, y, z0 + h + 0.04), (0.09, 0.09, 0.06), 'M_Paint', col, n=(2.2, 2.2))


def rig(mb, pts, col=hexc('#B9BDC2')):
    tube(mb, pts, 0.012, col, sides=3, caps=False)


def wheel_helm(mb, c, normal=(0, 1, 0), r=0.3):
    bm, _ = lathe([(-0.02, r - 0.025), (0.02, r - 0.025), (0.02, r + 0.025), (-0.02, r + 0.025)], segs=12, axis='Z', closed=True)
    put(mb, xform(bm, look_matrix(normal, c)), ('M_Wood', WOOD_D))
    for k in range(3):
        a = k * math.pi / 3
        d = Vector((math.cos(a), 0, math.sin(a))) * r
        tube(mb, [Vector(c) - d, Vector(c) + d], 0.015, WOOD_D, mat='M_Wood', sides=4, caps=False)


def pulpit(mb, hull, y0, h=0.55, col=METAL):
    """Bow rail: a hoop from one side round the bow to the other."""
    pts = []
    for k in range(9):
        t = -math.pi / 2 + math.pi * k / 8
        y = y0 + (hull.b * 0.9 - y0) * math.cos(t) ** 0.6 if abs(math.cos(t)) > 1e-4 else y0
        y = y0 + (hull.b * 0.93 - y0) * max(0.0, math.cos(t))
        hw = hull.half_width(y) * 0.9
        x = hw * math.sin(t)
        pts.append((x, y, hull.deck_z(x * 0.5, y) + h))
    tube(mb, pts, 0.025, col, sides=5)
    for k in (0, 4, 8):
        x, y, z = pts[k]
        tube(mb, [(x, y, z - h), (x, y, z)], 0.02, col, sides=4, caps=False)


# ----------------------------------------------------------------------------------- boats
def yacht(name, L, W, mast_h, top=0.95, bottom=-0.75, topside=WHITE, stripe=NAVY, cover=hexc('#3E6E9E'), deck=WOOD, seed=0):
    mb = MB(); rng = random.Random(seed)
    hull = Hull(mb, L, W, top, bottom, topside=topside, stripe=stripe, sheer=0.3, taper=0.82, rail=0.05, boot=stripe)
    dz = top
    # coach-roof cabin and cockpit
    cy = -L * 0.06
    cabin(mb, (0, cy, dz + 0.25), (W * 0.31, L * 0.2, 0.42), body=WHITE, roof=CREAM, rake=0.35, rake_r=0.1,
          wins=((-0.7, -0.15), (0.0, 0.6)), band=(-0.05, 0.6), front=True)
    ck = -L * 0.33
    soft(mb, (0, ck, dz + 0.2), (W * 0.36, L * 0.11, 0.2), 'M_Paint', WHITE, n=(4, 4))
    soft(mb, (0, ck, dz + 0.36), (W * 0.29, L * 0.09, 0.06), 'M_Wood', WOOD, n=(6, 6))
    wheel_helm(mb, (0, ck - L * 0.06, dz + 0.75), r=0.32)
    tube(mb, [(0, ck - L * 0.06, dz + 0.36), (0, ck - L * 0.06, dz + 0.72)], 0.03, METAL, sides=5)
    # mast, boom with a fat furled sail under its cover
    my = L * 0.12
    mast(mb, 0, my, dz + 0.6, mast_h - dz - 0.6)
    bz = dz + 1.55
    tube(mb, [(0, my, bz), (0, -L * 0.36, bz)], 0.06, WHITE, sides=6)
    soft(mb, (0, (my - L * 0.36) / 2 - 0.1, bz + 0.2), (0.2, (my + L * 0.36) / 2 - 0.15, 0.2), 'M_Canvas', cover, n=(2.2, 3), res=(0.6,))
    for k in range(4):
        yy = my - 0.6 - k * (my + L * 0.36 - 1.0) / 3
        soft(mb, (0, yy, bz + 0.2), (0.215, 0.04, 0.215), 'M_Canvas', shade(cover, -0.2), n=(2.2, 2.2))
    # furled jib along the forestay
    bow = (0, hull.b * 0.97, hull.deck_z(0, hull.b * 0.9) + 0.1)
    top_pt = (0, my, mast_h - 0.6)
    rig(mb, [bow, top_pt])
    # furled jib: a short canvas roll low on the forestay
    tube(mb, [Vector(bow) + (Vector(top_pt) - Vector(bow)) * 0.04, Vector(bow) + (Vector(top_pt) - Vector(bow)) * 0.16], 0.09, CREAM, mat='M_Canvas', sides=6)
    rig(mb, [(0, -hull.b * hull.transom + 0.1, dz + 0.35), (0, my, mast_h - 0.2)])
    for sx in (-1, 1):
        rig(mb, [(sx * hull.half_width(my) * 0.92, my, dz + 0.1), (0, my, mast_h * 0.62), (sx * 0.0, my, mast_h - 0.3)])
        # stanchion lifelines along the sides
        pts = [(sx * hull.half_width(y) * 0.9, y, hull.deck_z(0, y) + 0.55) for y in (-hull.b * 0.8, -hull.b * 0.3, hull.b * 0.2, hull.b * 0.6)]
        tube(mb, pts, 0.015, METAL, sides=4)
        for x, y, z in pts:
            tube(mb, [(x, y, z - 0.55), (x, y, z)], 0.018, METAL, sides=4, caps=False)
        for y in (-L * 0.2, L * 0.1):
            fender(mb, (sx * (hull.half_width(y, 0.5) + 0.1), y, 0.45))
    pulpit(mb, hull, hull.b * 0.62)
    life_ring(mb, (0, -hull.b * hull.transom - 0.05, dz - 0.25), (0, -1, 0), r=0.26)
    flag(mb, (0, -hull.b * hull.transom + 0.12, dz + 0.3), h=1.0, col=RED)
    flag(mb, (0, my, mast_h + 0.05), h=0.0, col=hexc('#F2C14E'), col2=hexc('#F2C14E'), pole=False, length=0.5)
    # a little name plate on the transom
    soft(mb, (0, -hull.b * hull.transom - 0.02, dz - 0.5), (0.5, 0.02, 0.1), 'M_Paint', stripe, n=(4, 4))
    return mb.obj(name)


def motor_cruiser(name, L, W, top, bottom, topside=WHITE, stripe=NAVY, accent=NAVY, fly=True, seed=0):
    mb = MB()
    hull = Hull(mb, L, W, top, bottom, topside=topside, stripe=stripe, sheer=0.35, taper=0.78, rail=0.045, boot=accent, stripe2=None)
    dz = top
    ch = 0.62 if fly else 0.55
    cy = -L * 0.02
    surf = cabin(mb, (0, cy, dz + ch - 0.05), (W * 0.36, L * 0.25, ch), body=WHITE, roof=CREAM, rake=0.55, rake_r=0.08, tumble=0.15,
                 wins=((-0.75, -0.1), (0.05, 0.75)), band=(-0.15, 0.62), front=True, back=True)
    rz, _ = surf.top_z(0, cy - 0.2, dz + 2 * ch)
    if fly:
        # flybridge: helm seat, little windscreen and a striped bimini canopy
        soft(mb, (0, cy - 0.3, rz + 0.15), (0.45, 0.25, 0.14), 'M_Paint', CREAM, n=(4, 4))
        soft(mb, (0, cy + 0.35, rz + 0.25), (W * 0.26, 0.03, 0.17), 'M_CarGlass', GLASS, n=(5, 5), rot=R(math.radians(-25), 'X'))
        for sx in (-1, 1):
            for y in (cy - 0.7, cy + 0.2):
                tube(mb, [(sx * W * 0.25, y, rz), (sx * W * 0.22, y, rz + 1.0)], 0.02, METAL, sides=4, caps=False)
        bm, params = rbox((W * 0.28, 0.6, 0.06), 3, 3, lattice(0.8), lattice(*[0.2 * i for i in range(1, 5)]), lattice(0.5), center=(0, cy - 0.25, rz + 1.02))
        put(mb, bm, lambda f: ('M_Canvas', accent if int((params.get(f, ('', (0, 0, 0)))[1][1] + 1) * 5) % 2 else CREAM))
    else:
        # radar arch + a little mast light
        tube(mb, [(-W * 0.3, cy - L * 0.18, dz + 0.1), (-W * 0.25, cy - L * 0.18, rz + 0.5), (W * 0.25, cy - L * 0.18, rz + 0.5), (W * 0.3, cy - L * 0.18, dz + 0.1)], 0.06, WHITE, sides=6)
        soft(mb, (0, cy - L * 0.18, rz + 0.62), (0.22, 0.22, 0.08), 'M_Paint', WHITE, n=(2.5, 2.5))
    # aft deck: bench, swim platform, ladder
    soft(mb, (0, -L * 0.36, dz + 0.22), (W * 0.3, 0.22, 0.2), 'M_Paint', CREAM, n=(4, 4))
    soft(mb, (0, -hull.b * hull.transom - 0.25, 0.22), (W * 0.36, 0.28, 0.05), 'M_Wood', WOOD, n=(5, 5))
    for k in range(3):
        tube(mb, [(-0.2, -hull.b * hull.transom - 0.45, 0.22 - k * 0.18), (0.2, -hull.b * hull.transom - 0.45, 0.22 - k * 0.18)], 0.02, METAL, sides=4)
    for sx in (-1, 1):
        y = L * 0.05
        life_ring(mb, (sx * (surf.side_x(sx, cy - L * 0.18, dz + 0.4, W * 0.36)[0] * sx + 0.08), cy - L * 0.18, dz + 0.45), (sx, 0, 0), r=0.22, t=0.06)
        fender(mb, (sx * (hull.half_width(-L * 0.15, 0.4) + 0.1), -L * 0.15, 0.4))
    pulpit(mb, hull, hull.b * 0.45, h=0.5)
    flag(mb, (0, -hull.b * hull.transom + 0.1, dz + 0.05), h=1.0, col=RED)
    return mb.obj(name)


def fishing_boat(name):
    L, W, top, bottom = 6.1, 2.6, 1.0, -1.0
    mb = MB(); rng = random.Random(5)
    teal = hexc('#3F8296'); cream = hexc('#F3E6CB'); roofc = hexc('#D9573F')
    hull = Hull(mb, L, W, top, bottom, topside=teal, stripe=cream, under=hexc('#B5473A'), boot=cream, sheer=0.45, taper=0.75, rail=0.07, rail_c=WOOD_D, stripe_w=0.16)
    dz = top
    cy = 0.55
    surf = cabin(mb, (0, cy, dz + 0.9), (0.85, 0.8, 0.95), body=cream, roof=roofc, n=(4, 4), rake=0.12, rake_r=0.0, tumble=0.08,
                 wins=((-0.6, 0.6),), band=(0.05, 0.62), front=True, back=True)
    rz, _ = surf.top_z(0, cy, dz + 1.85)
    soft(mb, (0, cy + 0.05, rz + 0.02), (1.0, 0.98, 0.07), 'M_Paint', roofc, n=(4, 6), res=(0.8,))
    # door, lantern, searchlight, horn, mast with a light, antenna
    dy, _ = surf.front_y(-1, 0.2, dz + 0.7, cy - 0.8)
    soft(mb, (0.2, dy - 0.02, dz + 0.65), (0.26, 0.03, 0.55), 'M_Wood', WOOD_D, n=(5, 5))
    soft(mb, (-0.45, dy - 0.05, dz + 1.2), (0.07, 0.07, 0.1), 'M_LampGlow', hexc('#FFE3A0'), n=(2.5, 2.5))
    soft(mb, (0.5, cy + 0.45, rz + 0.17), (0.12, 0.12, 0.12), 'M_PaintedMetal', DARK, n=(2.5, 2.5))
    soft(mb, (0.5, cy + 0.58, rz + 0.17), (0.09, 0.03, 0.09), 'M_LampGlow', hexc('#FFF0C0'), n=(2.2, 2.2))
    mast(mb, -0.35, cy - 0.3, rz, 1.3, r=0.05, col=WHITE)
    tube(mb, [(-0.35, cy - 0.3, rz + 1.0), (-0.35, cy - 0.65, rz + 1.0)], 0.03, WHITE, sides=5)
    flag(mb, (-0.35, cy - 0.3, rz + 1.38), h=0.0, pole=False, col=hexc('#F2C14E'), col2=RED, length=0.45)
    # aft deck: crates of fish, coiled rope, a little crane with a buoy, a net pile
    for i, (x, y) in enumerate(((-0.55, -1.3), (0.35, -1.55), (-0.2, -1.95))):
        mb.box((x, y, dz + 0.2), (0.55, 0.45, 0.38), 'M_Wood', shade(WOOD, rng.uniform(-0.08, 0.02)), bevel=0.03, segs=1)
        for k in range(3):
            soft(mb, (x - 0.15 + k * 0.15, y, dz + 0.41), (0.06, 0.18, 0.05), 'M_Paint', hexc('#A9C3D1'), n=(2.2, 2.2))
    bm, _ = lathe([(0.0, 0.0), (0.0, 0.25), (0.08, 0.26), (0.16, 0.2), (0.18, 0.0)], segs=12, axis='Z')
    put(mb, xform(bm, T(0.6, -0.75, dz)), ('M_Canvas', hexc('#E8C98E')))
    soft(mb, (-0.6, -0.65, dz + 0.12), (0.35, 0.3, 0.12), 'M_Paint', hexc('#5E8A6A'), n=(2.4, 2.4), res=(0.6,))
    tube(mb, [(0.8, -0.2, dz), (0.8, -0.2, dz + 1.5)], 0.06, hexc('#F2C14E'), sides=6)
    tube(mb, [(0.8, -0.2, dz + 1.45), (0.95, -1.4, dz + 1.85)], 0.05, hexc('#F2C14E'), sides=6)
    tube(mb, [(0.95, -1.4, dz + 1.85), (0.95, -1.4, dz + 1.15)], 0.01, DARK, sides=3, caps=False)
    soft(mb, (0.95, -1.4, dz + 1.05), (0.14, 0.14, 0.14), 'M_Paint', RED, n=(2, 2))
    for sx in (-1, 1):
        life_ring(mb, (sx * (surf.side_x(sx, cy - 0.1, dz + 0.5, 0.85)[0] * sx + 0.08), cy - 0.1, dz + 0.45), (sx, 0, 0), r=0.24, t=0.065)
        for y in (-1.6, 0.0, 1.5):
            fender(mb, (sx * (hull.half_width(y, 0.5) + 0.1), y, 0.5), col=hexc('#F2C14E') if y == 0 else WHITE)
    for k in range(4):
        mb.box((0, -hull.b * hull.transom - 0.04, dz - 0.15 - k * 0.22), (0.5, 0.06, 0.05), 'M_Wood', WOOD_D)
    soft(mb, (0, hull.b * 0.9, hull.deck_z(0, hull.b * 0.85) + 0.18), (0.08, 0.08, 0.18), 'M_Wood', WOOD_D, n=(3, 3))
    return mb.obj(name)


def sailboat(name, L, W, mast_h, top, bottom, hull_c=WHITE, stripe=NAVY, main=CREAM, main_bands=(), jib=None, jib_bands=(),
             cat=False, billow=0.85, seed=0):
    mb = MB()
    hull = Hull(mb, L, W, top, bottom, topside=hull_c, stripe=stripe, sheer=0.3, taper=0.82, rail=0.045, boot=stripe if hull_c == WHITE else WHITE)
    dz = top
    my = L * (0.32 if cat else 0.12)
    cabin(mb, (0, -L * 0.04, dz + 0.18), (W * 0.3, L * 0.17, 0.32), body=WHITE if hull_c != WHITE else CREAM, roof=CREAM,
          rake=0.3, rake_r=0.08, wins=((-0.6, 0.6),), band=(0.0, 0.6), front=True)
    soft(mb, (0, -L * 0.32, dz + 0.12), (W * 0.33, L * 0.1, 0.12), 'M_Wood', WOOD, n=(5, 5))
    mast(mb, 0, my, dz + 0.3, mast_h - dz - 0.3)
    bz = dz + (0.95 if cat else 1.15)
    boom_end = -L * 0.42
    tube(mb, [(0, my, bz), (0, boom_end, bz)], 0.055, WOOD_D, mat='M_Wood', sides=6)
    # big fat mainsail (billowing to starboard)
    sail(mb, (0.0, my - 0.12, bz + 0.12), (0.0, my - 0.08, mast_h - 0.35), (0.0, boom_end + 0.15, bz + 0.12), billow=billow, col=main, bands=main_bands, side=1)
    if jib is not None:
        bow = Vector((0, hull.b * 0.95, hull.deck_z(0, hull.b * 0.88) + 0.15))
        head = Vector((0, my + 0.05, mast_h * 0.82))
        clew = Vector((0, my - L * 0.12, dz + 0.45))
        sail(mb, tuple(bow + Vector((0, -0.1, 0.1))), tuple(head + Vector((0, -0.05, -0.1))), tuple(clew), billow=billow * 0.8, col=jib, bands=jib_bands, side=1, nu=10, nv=7)
        rig(mb, [tuple(bow), tuple(head)])
    rig(mb, [(0, -hull.b * hull.transom + 0.1, dz + 0.3), (0, my, mast_h - 0.15)])
    for sx in (-1, 1):
        rig(mb, [(sx * hull.half_width(my) * 0.92, my, dz + 0.05), (0, my, mast_h * 0.7)])
    wheel_helm(mb, (0, -L * 0.33, dz + 0.55), r=0.25)
    tube(mb, [(0, -L * 0.33, dz + 0.1), (0, -L * 0.33, dz + 0.52)], 0.025, METAL, sides=5)
    life_ring(mb, (0, -hull.b * hull.transom - 0.05, dz - 0.2), (0, -1, 0), r=0.24)
    flag(mb, (0, my, mast_h + 0.05), h=0.0, pole=False, col=RED, col2=hexc('#F2C14E'), length=0.6)
    pulpit(mb, hull, hull.b * 0.6, h=0.45)
    return mb.obj(name)


def ferry():
    L, W, top, bottom = 11.0, 3.6, 1.1, -0.9
    mb = MB()
    hull = Hull(mb, L, W, top, bottom, topside=WHITE, stripe=RED, under=hexc('#2F5D8A'), boot=RED, sheer=0.35, taper=0.72, rail=0.06, rail_c=WHITE, stripe_w=0.22,
                stripe2=hexc('#F2C14E'), n=(3.2, 2.4), deck=WOOD)
    dz = top
    # long rounded passenger saloon with a band of windows
    surf = cabin(mb, (0, -0.4, dz + 0.85), (W * 0.42, L * 0.33, 0.9), body=CREAM, roof=WHITE, n=(4.5, 4), rake=0.35, rake_r=0.2, tumble=0.06,
                 wins=((-0.85, -0.6), (-0.52, -0.27), (-0.19, 0.06), (0.14, 0.39), (0.47, 0.72)), band=(0.05, 0.7), front=True, back=True)
    rz, _ = surf.top_z(0, -0.4, dz + 1.8)
    # upper deck railing, benches and a little wheelhouse up front
    rail_pts = []
    for k in range(13):
        t = 2 * math.pi * k / 12
        rail_pts.append((math.cos(t) * W * 0.36, -0.6 + math.sin(t) * L * 0.27, rz + 0.55))
    tube(mb, rail_pts, 0.03, WHITE, sides=5)
    for k in range(0, 12, 2):
        x, y, z = rail_pts[k]
        tube(mb, [(x, y, rz), (x, y, z)], 0.025, WHITE, sides=4, caps=False)
    s2 = cabin(mb, (0, 1.4, rz + 0.55), (W * 0.27, 0.7, 0.6), body=WHITE, roof=RED, n=(4, 4), rake=0.2, rake_r=0.0, wins=((-0.7, 0.7),), band=(-0.1, 0.65), front=True, back=True)
    for x in (-0.6, 0.6):
        soft(mb, (x, -1.6, rz + 0.22), (0.25, 1.0, 0.18), 'M_Wood', WOOD, n=(4, 4))
    # funnel
    bm, info = lathe([(0.0, 0.0), (0.0, 0.32), (0.9, 0.3), (1.15, 0.33), (1.25, 0.28), (1.25, 0.0)], segs=14, axis='Z')
    put(mb, xform(bm, T(0, -2.9, rz) @ S(1.0, 1.25, 1.0)), lambda f: ('M_Paint', RED if info.get(f, (0, 0))[0] >= 2 else (CREAM if info.get(f, (0, 0))[0] == 1 else DARK)))
    flag(mb, (0, -hull.b * hull.transom + 0.15, dz), h=1.4, col=RED)
    flag(mb, (0, 1.4, rz + 1.25), h=0.6, col=hexc('#F2C14E'), col2=RED)
    for sx in (-1, 1):
        for y in (-2.8, 1.0):
            xh, _ = surf.side_x(sx, y, dz + 0.6, W * 0.42)
            life_ring(mb, (xh + sx * 0.06, y, dz + 0.55), (sx, 0, 0), r=0.24, t=0.06)
        for y in (-3.5, -1.0, 1.8):
            fender(mb, (sx * (hull.half_width(y, 0.6) + 0.1), y, 0.55))
    pulpit(mb, hull, hull.b * 0.55, h=0.6, col=WHITE)
    return mb.obj('boat_ferry')


def rowboat(name, L=4.6, W=1.7, outside=WHITE, stripe=RED, inner=WOOD, oars=True, motor=False, console=False, seed=0):
    mb = MB()
    top, bottom = 0.55, -0.35
    hull = Hull(mb, L, W, top, bottom, topside=outside, stripe=stripe, under=shade(stripe, -0.1), sheer=0.22, taper=0.75, transom=0.9,
                n=(2.4, 2.2), planks=8, open_depth=0.55, inner=inner, stripe_w=0.12)
    floor = top - 0.5
    soft(mb, (0, -0.1, floor + 0.02), (0.38, 1.5, 0.02), 'M_Wood', WOOD_D, n=(3, 6), res=(0.6,))
    for y in ((-0.2, 0.9) if not console else (-1.2,)):
        hw = hull.half_width(y, top - 0.15) * 0.92
        mb.box((0, y, top - 0.17), (2 * hw, 0.3, 0.06), 'M_Wood', WOOD_D, bevel=0.02, segs=1)
    if oars:
        for sx in (-1, 1):
            x = sx * 0.35
            tube(mb, [(x, -1.4, top - 0.05), (x * 0.9, 1.2, top + 0.02)], 0.03, WOOD_D, mat='M_Wood', sides=5)
            soft(mb, (x * 0.9, 1.45, top + 0.03), (0.09, 0.32, 0.02), 'M_Wood', WOOD_D, n=(2.5, 2.5))
            soft(mb, (sx * (hull.half_width(0.2, top) - 0.02), 0.2, top + 0.06), (0.03, 0.05, 0.06), 'M_PaintedMetal', DARK, n=(2.5, 2.5))
    if motor:
        ty = -hull.b * hull.transom
        soft(mb, (0, ty - 0.18, top + 0.15), (0.2, 0.22, 0.25), 'M_Paint', DARK, n=(2.6, 2.6), res=(0.6,))
        soft(mb, (0, ty - 0.18, top + 0.36), (0.18, 0.2, 0.06), 'M_Paint', CREAM, n=(2.6, 2.6))
        tube(mb, [(0, ty - 0.25, top - 0.1), (0, ty - 0.25, -0.35)], 0.05, DARK, sides=6)
        tube(mb, [(0, ty, top + 0.1), (0, ty + 0.5, top + 0.15)], 0.025, DARK, sides=4)
    if console:
        soft(mb, (0, 0.1, floor + 0.4), (0.32, 0.28, 0.42), 'M_Paint', WHITE, n=(4, 4), res=(0.6,))
        soft(mb, (0, 0.28, floor + 0.92), (0.28, 0.03, 0.14), 'M_CarGlass', GLASS, n=(5, 5), rot=R(math.radians(-25), 'X'))
        wheel_helm(mb, (0, -0.18, floor + 0.72), normal=(0, -1, 0.5), r=0.13)
        flag(mb, (0, -hull.b * hull.transom + 0.1, top), h=0.8, col=hexc('#3F8796'), col2=WHITE, length=0.4)
    # bow ring + painter rope
    bm, _ = lathe([(-0.02, 0.05), (0.02, 0.05), (0.02, 0.08), (-0.02, 0.08)], segs=8, axis='Z', closed=True)
    put(mb, xform(bm, look_matrix((0, 1, 0), (0, hull.b * 0.93, hull.deck_z(0, hull.b * 0.85) - 0.05))), ('M_PaintedMetal', METAL))
    return mb.obj(name)


def kayak():
    mb = MB()
    L, W, top, bottom = 3.6, 0.72, 0.24, -0.16
    orange = hexc('#F08A3E')
    hull = Hull(mb, L, W, top, bottom, topside=orange, stripe=orange, under=shade(orange, -0.1), deck=orange, sheer=0.1, taper=0.9, transom=0.99,
                n=(2.0, 2.2), planks=4, stripe_w=0.04)
    # make the stern pointy too: a second tapered cap is overkill - add a soft tail cone instead
    soft(mb, (0, -1.55, 0.12), (0.22, 0.32, 0.1), 'M_Paint', orange, n=(2.2, 2.2), res=(0.6,))
    # cockpit coaming + seat
    bm, _ = lathe([(-0.04, 0.0), (-0.04, 0.24), (0.06, 0.26), (0.06, 0.22), (0.0, 0.2), (0.0, 0.0)], segs=14, axis='Z')
    put(mb, xform(bm, T(0, -0.1, top - 0.02) @ S(1.0, 1.8, 1.0)), lambda f: ('M_Paint', DARK))
    # deck bungee + paddle
    for y in (0.75, 1.0):
        tube(mb, [(-0.2, y, hull.deck_z(-0.2, y) + 0.01), (0.2, y, hull.deck_z(0.2, y) + 0.01)], 0.012, DARK, sides=3)
    tube(mb, [(-0.9, -0.05, top + 0.12), (0.9, -0.05, top + 0.12)], 0.022, hexc('#3B3E44'), sides=5)
    for sx in (-1, 1):
        soft(mb, (sx * 1.05, -0.05, top + 0.12), (0.2, 0.09, 0.015), 'M_Paint', hexc('#F2C14E'), n=(2.5, 2.5), rot=R(sx * 0.3, 'X'))
    return mb.obj('boat_kayak')


# ----------------------------------------------------------------------------------- ids
def build(id_):
    if id_ == 'boat_0':
        return yacht('boat_0', 9.5, 3.2, 12.7, stripe=NAVY, cover=hexc('#3E6E9E'), seed=0)
    if id_ == 'boat_1':
        return yacht('boat_1', 11.0, 3.6, 14.6, top=1.05, bottom=-0.75, stripe=RED, cover=hexc('#B5473A'), seed=1)
    if id_ == 'boat_2':
        return motor_cruiser('boat_2', 8.0, 2.75, 1.05, -0.75, stripe=TEAL, accent=TEAL, fly=True)
    if id_ == 'boat_3':
        return yacht('boat_3', 10.0, 3.3, 13.4, topside=hexc('#5E9BB3'), stripe=CREAM, cover=hexc('#E8D8B5'), seed=3)
    if id_ == 'boat_small_0':
        return rowboat('boat_small_0', outside=hexc('#F3E8D2'), stripe=hexc('#3F8796'), oars=True)
    if id_ == 'boat_small_1':
        return rowboat('boat_small_1', outside=WHITE, stripe=RED, inner=CREAM, oars=False, motor=True)
    if id_ == 'boat_small_2':
        return rowboat('boat_small_2', outside=hexc('#E8B53E'), stripe=WHITE, inner=WOOD, oars=False, motor=True, console=True)
    if id_ == 'boat_fishing':
        return fishing_boat('boat_fishing')
    if id_ == 'boat_sail':
        return sailboat('boat_sail', 7.0, 2.35, 8.6, 0.85, -0.78, hull_c=WHITE, stripe=NAVY, main=CREAM, main_bands=((0.0, 0.1, NAVY),),
                        jib=CREAM, jib_bands=((0.0, 0.12, NAVY),))
    if id_ == 'boat_cruiser':
        return motor_cruiser('boat_cruiser', 6.6, 2.45, 0.95, -0.8, stripe=hexc('#5C9FD6'), accent=NAVY, fly=False)
    if id_ == 'boat_sail_1':
        return sailboat('boat_sail_1', 5.6, 2.2, 7.0, 0.75, -0.6, hull_c=hexc('#E8B53E'), stripe=WHITE, main=CREAM,
                        main_bands=((0.0, 0.1, RED), (0.16, 0.24, RED)), cat=True, billow=0.95)
    if id_ == 'boat_sail_2':
        return sailboat('boat_sail_2', 8.2, 2.6, 10.0, 0.9, -0.8, hull_c=hexc('#5F86C9'), stripe=WHITE, main=WHITE,
                        main_bands=((0.62, 0.78, RED),), jib=RED, jib_bands=((0.25, 0.42, WHITE), (0.6, 0.75, WHITE)), billow=0.9)
    if id_ == 'boat_ferry':
        return ferry()
    if id_ == 'boat_kayak':
        return kayak()
    raise KeyError(id_)


ALL = ['boat_0', 'boat_1', 'boat_2', 'boat_3', 'boat_small_0', 'boat_small_1', 'boat_small_2', 'boat_fishing', 'boat_sail', 'boat_cruiser',
       'boat_sail_1', 'boat_sail_2', 'boat_ferry', 'boat_kayak']

if __name__ == '__main__':
    reset()
    args = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    ids = [a for a in args if not a.startswith('--')] or ALL
    for id_ in ids:
        clear_scene()
        o = build(id_)
        print('tris', id_, tris_recursive(o))
        export([o], PROPS + id_ + '.fbx')
        print('exported', id_)
