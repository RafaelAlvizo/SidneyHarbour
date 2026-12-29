"""theaterkit: what The Star Theater's script (make_theater.py) draws with, on top of the storybook kit (bldkit):
outlines and rims in the wall plane (x, z), puffy stars, raised lettering, block brickwork, hanging cloth, film reels,
theatre masks and leafy plants.

Conventions as bldkit: Z up, metres, everything is drawn on a plane facing +Y.  The viewer in front of it (looking at -Y)
has +X on the LEFT; lettering and pictures are laid out for that viewer.
"""
import bpy, bmesh, math, os, random
from bldkit import *

RED = hexc('#A32A2B'); RED_D = hexc('#7E1D22'); RED_L = hexc('#BF3A37'); FASCIA = hexc('#8C2024')
GOLD = hexc('#F0B440'); GOLD_D = hexc('#D0902C'); GOLD_L = hexc('#FBD272')
CREAM = hexc('#F6E6CB'); CREAM_D = hexc('#E5CDA8'); SLATE = hexc('#55657A'); SLATE_D = hexc('#465467')
DOORWOOD = hexc('#7A4526'); DOORWOOD_D = hexc('#5E331C'); IRON = hexc('#3A2F2C')
GLOWC = hexc('#FFE3A6')
FONT = None


def Rx(a):
    return Matrix.Rotation(a, 4, 'X')


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


def S(x, y, z):
    return Matrix.Diagonal((x, y, z, 1))


# ------------------------------------------------------------------ outlines (lists of (x, z))
def arc(cx, cz, r, a0, a1, n, rz=None):
    rz = r if rz is None else rz
    return [(cx + math.cos(a0 + (a1 - a0) * k / n) * r, cz + math.sin(a0 + (a1 - a0) * k / n) * rz) for k in range(n + 1)]


def rrect(cx, cz, w, h, r, n=5):
    x0, x1, z0, z1 = cx - w / 2, cx + w / 2, cz - h / 2, cz + h / 2
    H = math.pi / 2
    return arc(x1 - r, z0 + r, r, -H, 0, n) + arc(x1 - r, z1 - r, r, 0, H, n) + arc(x0 + r, z1 - r, r, H, 2 * H, n) + arc(x0 + r, z0 + r, r, 2 * H, 3 * H, n)


def area(p):
    return sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p))) / 2


def offset(pts, d, closed=True):
    """The outline moved d to its left (inwards for an anticlockwise one)."""
    n = len(pts); out = []
    for i in range(n):
        a = pts[(i - 1) % n] if closed or i > 0 else pts[i]
        b = pts[(i + 1) % n] if closed or i < n - 1 else pts[i]
        p = pts[i]
        d1 = Vector((p[0] - a[0], p[1] - a[1])); d2 = Vector((b[0] - p[0], b[1] - p[1]))
        d1 = d1.normalized() if d1.length > 1e-6 else d2.normalized(); d2 = d2.normalized() if d2.length > 1e-6 else d1
        t = d1 + d2
        t = t.normalized() if t.length > 1e-6 else d1
        nrm = Vector((-t.y, t.x)); k = max(0.35, nrm.dot(Vector((-d1.y, d1.x))))
        out.append((p[0] + nrm.x * d / k, p[1] + nrm.y * d / k))
    return out


def ccw(p):
    return p if area(p) > 0 else p[::-1]


def slab(kb, pts, y0, y1, mat, col, side=None, back=False, smooth_side=False):
    """A flat shape (any simple outline) from y0 to its face at y1."""
    pts = ccw(pts)
    kb.face([(x, y1, z) for x, z in pts], mat, col, out=(0, 1, 0))
    if back:
        kb.face([(x, y0, z) for x, z in pts], mat, col, out=(0, -1, 0))
    n = len(pts); side = side or shade(col, -0.12)
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        o = (b[1] - a[1], 0, -(b[0] - a[0]))
        if abs(o[0]) + abs(o[2]) < 1e-6:
            continue
        kb.face([(a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1])], mat, side, out=o, smooth=smooth_side)


def rim(kb, pts, w, y0, y1, mat, col, closed=True, round_=True):
    """A raised rim of width w along the inside of an outline (open lines: along their left), with a soft profile."""
    if closed:
        pts = ccw(pts)
    prof = [(0.0, y0), (0.0, y0 + (y1 - y0) * 0.6), (w * 0.25, y1), (w * 0.75, y1), (w, y0 + (y1 - y0) * 0.6), (w, y0)] if round_ else [(0, y0), (0, y1), (w, y1), (w, y0)]
    lines = [[(x, y, z) for x, z in offset(pts, o, closed)] for o, y in prof]
    n = len(pts)
    cen = Vector((0, 0, 0))
    for k in range(len(prof) - 1):
        A, B = lines[k], lines[k + 1]
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            q = [A[i], A[j], B[j], B[i]]
            mid = (Vector(lines[0][i]) + Vector(lines[-1][i])) / 2
            c = sum((Vector(p) for p in q), Vector()) / 4
            o = c - Vector((mid.x, y0 - 0.02, mid.z))
            kb.face(q, mat, col, out=tuple(o), smooth=False)


def star_pts(cx, cz, r, inner=0.5, n=5, rot=math.pi / 2):
    return [(cx + math.cos(rot + math.pi * k / n) * (r if k % 2 == 0 else r * inner), cz + math.sin(rot + math.pi * k / n) * (r if k % 2 == 0 else r * inner)) for k in range(2 * n)]


def star(kb, cx, cz, y, r, d, mat='M_Paint', col=GOLD, inner=0.52):
    """A puffy five-pointed star standing d proud of y."""
    o = star_pts(cx, cz, r, inner); m = [(cx + (x - cx) * 0.84, cz + (z - cz) * 0.84) for x, z in o]
    n = len(o)
    for i in range(n):
        j = (i + 1) % n
        kb.face([(o[i][0], y, o[i][1]), (o[j][0], y, o[j][1]), (m[j][0], y + d * 0.7, m[j][1]), (m[i][0], y + d * 0.7, m[i][1])], mat, shade(col, -0.16), out=(o[i][0] + o[j][0] - 2 * cx, 0.1, o[i][1] + o[j][1] - 2 * cz))
        lit = 0.10 if (i // 1) % 2 == 0 else -0.03
        kb.face([(m[i][0], y + d * 0.7, m[i][1]), (m[j][0], y + d * 0.7, m[j][1]), (cx, y + d, cz)], mat, shade(col, lit), out=(0, 1, 0))


def merge_bm(kb, tmp, mat, col, m, keep=False):
    kb.merge(tmp, mat, col, m, keep=keep)


def text(kb, s, cx, cz, y, h, mat, col, depth=0.06, width=None, bevel=0.0, font=None, side=None):
    """Raised letters centred on (cx, cz), cap height h, reading for the viewer in front (+Y).  width: squeeze to fit."""
    cu = bpy.data.curves.new('t', 'FONT'); cu.body = s
    if font:
        cu.font = bpy.data.fonts.load(font, check_existing=True)
    cu.align_x = 'CENTER'; cu.size = 1.0; cu.extrude = 0.0; cu.resolution_u = 3
    o = bpy.data.objects.new('t', cu); bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    xs = [v.co.x for v in me.vertices]; ys = [v.co.y for v in me.vertices]
    k = h / (max(ys) - min(ys)); kx = k
    if width and (max(xs) - min(xs)) * k > width:
        kx = width / (max(xs) - min(xs))
    mx, my = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    bm = bmesh.new(); bm.from_mesh(me)
    P = lambda v, yy: (cx - (v.x - mx) * kx, yy, cz + (v.y - my) * k)
    side = side or shade(col, -0.25)
    for f in bm.faces:
        kb.face([P(v.co, y + depth) for v in f.verts], mat, col, out=(0, 1, 0))
    for e in bm.edges:
        if len(e.link_faces) == 1:
            a, b = e.verts; fc = e.link_faces[0].calc_center_median(); mid = (a.co + b.co) / 2
            t = (b.co - a.co); nr = Vector((t.y, -t.x, 0))
            if nr.dot(mid - fc) < 0:
                nr = -nr
            kb.face([P(a.co, y), P(b.co, y), P(b.co, y + depth), P(a.co, y + depth)], mat, side, out=(-nr.x, 0, nr.y))
    bm.free(); bpy.data.objects.remove(o); bpy.data.meshes.remove(me); bpy.data.curves.remove(cu)


# ------------------------------------------------------------------ walls
def bricks(kb, x0, x1, z0, z1, y, rng, col=RED, bw=0.95, bh=0.4, gap=0.035, holes=()):
    """Big soft bricks on a +Y wall plane: a darker backing and a face per brick, cut round the holes (x0, x1, z0, z1)."""
    kb.face([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], 'M_Paint', shade(col, -0.24), out=(0, 1, 0)) if not holes else None
    cells = [(x0, x1, z0, z1)]
    for h in holes:
        nxt = []
        for c in cells:
            if h[0] >= c[1] or h[1] <= c[0] or h[2] >= c[3] or h[3] <= c[2]:
                nxt.append(c); continue
            if h[2] > c[2]: nxt.append((c[0], c[1], c[2], h[2]))
            if h[3] < c[3]: nxt.append((c[0], c[1], h[3], c[3]))
            zl, zh = max(c[2], h[2]), min(c[3], h[3])
            if h[0] > c[0]: nxt.append((c[0], h[0], zl, zh))
            if h[1] < c[1]: nxt.append((h[1], c[1], zl, zh))
        cells = nxt
    if holes:
        for c in cells:
            kb.face([(c[0], y, c[2]), (c[1], y, c[2]), (c[1], y, c[3]), (c[0], y, c[3])], 'M_Paint', shade(col, -0.24), out=(0, 1, 0))
    for c in cells:
        r0, r1 = int(math.floor(c[2] / bh)), int(math.ceil(c[3] / bh))
        for r in range(r0, r1):
            off = 0.5 * bw * (r % 2)
            i0, i1 = int(math.floor((c[0] - off) / bw)), int(math.ceil((c[1] - off) / bw))
            for i in range(i0, i1):
                rr = random.Random(i * 7919 + r * 104729)
                a, b = max(c[0], off + i * bw + gap / 2), min(c[1], off + (i + 1) * bw - gap / 2)
                p, q = max(c[2], r * bh + gap / 2), min(c[3], (r + 1) * bh - gap / 2)
                if b - a < 0.02 or q - p < 0.02:
                    continue
                kb.face([(a, y + 0.012, p), (b, y + 0.012, p), (b, y + 0.012, q), (a, y + 0.012, q)], 'M_Paint', shade(col, rr.uniform(-0.09, 0.06)), out=(0, 1, 0))


def cornice(kb, x0, x1, y0, y1, z, h, col=CREAM, out=0.28, steps=((0.0, 0.28, 0.35), (0.28, 0.42, 0.62), (0.42, 1.0, 1.0)), sides=(1, 1)):
    """A cream cornice round the front and the sides of a block: stepped, the top band the widest."""
    for a, b, o in steps:
        d = out * o
        xa, xb = x0 - d * sides[0], x1 + d * sides[1]
        kb.rbox(((xa + xb) / 2, (y0 + y1 + d) / 2, z + h * (a + b) / 2), (xb - xa, y1 + d - y0, h * (b - a)), 'M_Paint', col if o == 1.0 else shade(col, -0.05), r=0.035, segs=2)


# ------------------------------------------------------------------ cloth
def cloth(kb, fn, nu, nv, mat, colfn, two=False):
    """A sheet: fn(s, t) -> point, s across 0..1, t down 0..1; colfn(s, t) -> colour.  Smooth, facing +Y."""
    tmp = [[Vector(fn(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
    vs = [[kb.bm.verts.new(kb.M @ p) for p in r] for r in tmp]
    mi = kb.mi(mat)
    for i in range(nu):
        for j in range(nv):
            q = [vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]]; st = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            f = kb.bm.faces.new(q); f.normal_update()
            if (kb.M.to_3x3().inverted() @ f.normal).y < 0:
                f.normal_flip()
            f.material_index = mi; f.smooth = True
            look = {v: k for v, k in zip(q, st)}
            for l in f.loops:
                a, b = look[l.vert]; c = colfn(a / nu, b / nv)
                l[kb.col] = c if len(c) == 4 else (*c, 1); l[kb.uv].uv = (a / nu, b / nv)


def folds(col, n, dark=0.34, lite=0.08):
    def f(s, t):
        k = 0.5 + 0.5 * math.sin(s * n * 2 * math.pi)
        return shade(col, -dark + (dark + lite) * k)
    return f


# ------------------------------------------------------------------ emblems
def reel(kb, cx, cz, y, r, d=0.08, col=GOLD, hole=FASCIA, n=28):
    slab(kb, arc(cx, cz, r, 0, 2 * math.pi, n)[:-1], y, y + d, 'M_Paint', col)
    rim(kb, arc(cx, cz, r, 0, 2 * math.pi, n)[:-1], r * 0.13, y + d * 0.5, y + d * 1.5, 'M_Paint', GOLD_L if col is GOLD else shade(col, 0.15))
    for k in range(6):
        a = math.pi / 6 + k * math.pi / 3
        slab(kb, arc(cx + math.cos(a) * r * 0.55, cz + math.sin(a) * r * 0.55, r * 0.21, 0, 2 * math.pi, 12)[:-1], y + d, y + d + 0.004, 'M_Paint', hole)
    slab(kb, arc(cx, cz, r * 0.15, 0, 2 * math.pi, 14)[:-1], y + d, y + d * 1.6, 'M_Paint', GOLD_L if col is GOLD else shade(col, 0.2))


def filmstrip(kb, pts, w, y, d=0.05, col=GOLD, hole=FASCIA):
    """A strip of film along a line (x, z), with its frames."""
    up, dn = offset(pts, w / 2, False), offset(pts, -w / 2, False)
    for i in range(len(pts) - 1):
        slab(kb, [up[i], up[i + 1], dn[i + 1], dn[i]], y, y + d, 'M_Paint', col)
        def at(k, t):
            a = Vector(up[i]).lerp(Vector(up[i + 1]), k); b = Vector(dn[i]).lerp(Vector(dn[i + 1]), k); return tuple(a.lerp(b, t))
        slab(kb, [at(0.12, 0.24), at(0.88, 0.24), at(0.88, 0.76), at(0.12, 0.76)], y + d, y + d + 0.004, 'M_Paint', hole)
        for k in (0.2, 0.62):
            for t in (0.07, 0.84):
                slab(kb, [at(k, t), at(k + 0.2, t), at(k + 0.2, t + 0.09), at(k, t + 0.09)], y + d, y + d + 0.004, 'M_Paint', hole)


def mask(kb, cx, cz, y, h, col, dark, happy=True, d=0.03, rot=0.0):
    """A comedy (or tragedy) mask: a shield-shaped face with brows, eyes and a mouth."""
    k = h / 2.0
    def R(p):
        c, s = math.cos(rot), math.sin(rot)
        return (cx + (p[0] * c - p[1] * s) * k, cz + (p[0] * s + p[1] * c) * k)
    top = [(0.78 * math.cos(a), 0.62 + (0.16 if abs(math.cos(a)) > 0.6 else 0.0) * abs(math.cos(a)) - 0.10 * math.sin(a)) for a in [math.pi * i / 8 for i in range(9)]]
    side = [(-0.84, 0.2), (-0.74, -0.25), (-0.5, -0.65), (-0.2, -0.92), (0.2, -0.92), (0.5, -0.65), (0.74, -0.25), (0.84, 0.2)]
    out = [R(p) for p in top + side]
    slab(kb, out, y, y + d, 'M_Paint', col)
    f = y + d
    for s in (-1, 1):
        eye = [(s * (0.36 + 0.2 * math.cos(a)), 0.22 + (0.13 * math.sin(a) if happy else 0.12 * math.sin(a) - s * 0.0) + (0.08 * math.cos(a) * (-1 if happy else 1) * 0)) for a in [math.pi * i / 6 for i in range(7)]]
        if not happy:
            eye = [(p[0], 0.44 - p[1]) for p in eye]
        slab(kb, [R(p) for p in eye], f, f + 0.004, 'M_Paint', dark)
    m = [(0.44 * math.cos(a), -0.3 - 0.34 * math.sin(a)) for a in [math.pi * i / 10 for i in range(11)]] + [(-0.22, -0.4), (0, -0.44), (0.22, -0.4)]
    if not happy:
        m = [(p[0], -0.94 - p[1]) for p in m]
    slab(kb, [R(p) for p in m], f, f + 0.004, 'M_Paint', dark)
    slab(kb, [R(p) for p in [(-0.07, 0.2), (0.07, 0.2), (0.12, -0.12), (0, -0.18), (-0.12, -0.12)]], f, f + 0.012, 'M_Paint', shade(col, -0.12))


def shape(kb, pts, y0, y1, col, mat='M_Paint'):
    slab(kb, pts, y0, y1, mat, col)


def leaf(kb, base, az, tilt, L, W, col):
    """One broad glossy leaf from a point: az round the stem, tilt up from level."""
    m = T(base) @ Rz(az) @ Ry(-tilt)
    with kb.at(m):
        n = 7
        def pt(t, s):
            w = W * math.sin(math.pi * min(1, 0.06 + t * 0.94) ** 0.75) * 0.5
            return Vector((t * L, s * w, 0.10 * L * math.sin(math.pi * t) + abs(s) * 0.12 * W - 0.18 * L * t * t))
        for i in range(n):
            a, b = i / n, (i + 1) / n
            for s0, s1 in ((-1, 0), (0, 1)):
                c = shade(col, 0.06 if s0 < 0 else -0.04)
                q = [pt(a, s0), pt(b, s0), pt(b, s1), pt(a, s1)]
                kb.face(q, 'M_LeafBlob', c, smooth=True, out=(0, 0, 1)); kb.face(q, 'M_LeafBlob', shade(c, -0.2), smooth=True, out=(0, 0, -1))


def finish(kb, name):
    ng = [f for f in kb.bm.faces if len(f.verts) > 4]
    if ng:
        bmesh.ops.triangulate(kb.bm, faces=ng)
    return kb.obj(name)
