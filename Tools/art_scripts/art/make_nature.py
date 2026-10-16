"""Storybook nature props (v0.7): cloud-puff trees, toy firs, round shrubs, hedges, flower beds,
planters, boulders and new scatter props (grass tufts, flower clumps, round seawall rocks).

Crowns are unions of smooth overlapping puffs (cozynature.puff_mass) with a baked top-light ->
deep-shade gradient in vertex colour 'Col' and dark creases (alpha = AO).  Foliage uses M_LeafBlob
(the game's foliage fade looks for 'Leaf' in the material name), trunks M_Bark / M_ArbutusBark.

    python make_nature.py -- <out dir> [id prefixes...]"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *
from cozynature import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'
LEAF = 'M_LeafBlob'

# lo (shade) / mid / hi (sunlit) foliage colours - fresh, saturated, yellow-green on top
PAL = {
    'maple':   [('#2E6844', '#5CA84C', '#ADD472'), ('#306C43', '#66B050', '#B8DA7A'), ('#2C6444', '#55A24A', '#A3CF6C')],
    'oak':     [('#2A5E41', '#4F9647', '#96C566'), ('#2B6040', '#559A46', '#9ECA68')],
    'cherry':  [('#C9668F', '#F2A0C0', '#FFE2EC'), ('#C76A96', '#F5AECB', '#FFE8F0'), ('#C25E88', '#EE96B8', '#FFD9E6')],
    'arbutus': [('#3B6639', '#74A44B', '#BAD47E'), ('#3E6A3B', '#7CAA4E', '#C2D984')],
    'autumn':  [('#B9502C', '#EE9440', '#FFD86E')],
    'fir':     [('#1C5446', '#2E855C', '#7BC678'), ('#1D5747', '#348C5E', '#86CC7C'), ('#1A5043', '#2B8058', '#72C072')],
}
#                H    R    crown squash  trunk r  lean  puffs
SPEC = {'maple':   (7.0, 2.9, 0.90, 0.36, 0.18, 10),
        'oak':     (7.8, 3.5, 0.80, 0.44, 0.15, 12),
        'cherry':  (5.8, 2.8, 0.78, 0.33, 0.30, 10),
        'arbutus': (6.5, 2.6, 0.85, 0.32, 0.65, 9),
        'autumn':  (6.9, 2.9, 0.90, 0.36, 0.18, 10)}
BARK = {'arbutus': ('M_ArbutusBark', hexc('#C0674C')), 'cherry': ('M_Bark', tint('M_Bark', '#5E4038'))}
FLOWERS = ['#FF8FB1', '#FFFFFF', '#FFD45E', '#C9A8F5', '#FF9A7A', '#8EC5FF', '#FF6F91']


def bark_col(base, z0, z1):
    b = C(base)

    def f(co, n):
        t = clamp((co.z - z0) / max(0.1, z1 - z0))
        side = n.x * 0.35 + n.y * 0.2 + 0.5           # a soft painted light side
        c = mix(shade(b, -0.25), shade(b, 0.1), clamp(0.25 + 0.5 * side))
        c = mix(c, shade(b, -0.4), smooth(0.75, 1.0, t) * 0.7)     # shade under the crown
        return with_a(c, 0.55 + 0.45 * clamp(t * 4))
    return f


def trunk(mb, rng, top, r, mat, col, lean, crown_ctr, R, branches=3):
    """Short chunky trunk with a flared, rooty base that forks into 2-3 stubby branches inside the crown."""
    dx, dy = rng.uniform(-lean, lean), rng.uniform(-lean, lean)
    pts = [Vector((dx * t * t * 0.6, dy * t * t * 0.6, top * t)) for t in (0, 0.08, 0.35, 0.7, 1.0)]
    radii = [r * 1.55, r * 1.18, r * 1.0, r * 0.9, r * 0.8]
    ph = rng.uniform(0, 6.28)

    def rfn(i, a):
        if i == 0:
            return 1 + 0.22 * max(0.0, math.cos(4 * a + ph)) ** 3
        if i == 1:
            return 1 + 0.08 * max(0.0, math.cos(4 * a + ph)) ** 3
        return 1.0
    zc = crown_ctr.z
    loft(mb, pts + [Vector((crown_ctr.x, crown_ctr.y, zc))], radii + [r * 0.65], mat, col, n=10, rfn=rfn,
         colfn=bark_col(col, 0, top + 0.6))
    base = pts[-1]
    a0 = rng.uniform(0, 6.28)
    for k in range(branches):
        a = a0 + k / branches * math.tau + rng.uniform(-0.3, 0.3)
        d = Vector((math.cos(a), math.sin(a), 0))
        mid = base + d * R * 0.25 + Vector((0, 0, R * 0.22))
        end = base + d * R * 0.5 + Vector((0, 0, R * 0.5))
        loft(mb, [base - Vector((0, 0, r * 0.4)), mid, end], [r * 0.6, r * 0.45, r * 0.3], mat, col, n=7,
             colfn=bark_col(col, 0, top + 0.6))


def crown_puffs(rng, ctr, R, sz, n, sub=(16, 10), flat=0.0):
    """Cloud crown: a core + n puffs spread over the upper ~3/4 of an ellipsoid (golden-angle spiral)."""
    puffs = [Puff(ctr + Vector((0, 0, -R * 0.05)), R * 0.74, sz=sz, bottom=0.8, sub=sub)]
    ga = math.pi * (3 - math.sqrt(5))
    for i in range(n):
        y = 1 - (i + 0.5) / n * 1.62          # 1 .. -0.62 : skip the very bottom
        rad = math.sqrt(max(0.0, 1 - y * y))
        a = i * ga + rng.uniform(-0.25, 0.25)
        d = Vector((math.cos(a) * rad, math.sin(a) * rad, y))
        r = R * rng.uniform(0.44, 0.54) * (0.88 if y < -0.2 else 1.0)
        p = ctr + Vector((d.x * R * 0.66, d.y * R * 0.66, d.z * R * 0.6 * sz))
        puffs.append(Puff(p, r, sz=0.88, bottom=0.6, sub=sub, tone=rng.uniform(-0.06, 0.06)))
    # a crowning puff so the silhouette is a soft dome
    puffs.append(Puff(ctr + Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), R * 0.62 * sz)), R * 0.46, sz=0.9, bottom=0.8, sub=sub, tone=0.05))
    return puffs


def blob_tree(name, species, seed, variant=0):
    rng = random.Random(seed)
    mb = MB()
    if species == 'fir':
        return fir_tree(name, rng, variant)
    H, R, sz, tr, lean, n = SPEC[species]
    H *= rng.uniform(0.94, 1.06); R *= rng.uniform(0.93, 1.07)
    lo, mid, hi = PAL[species][variant % len(PAL[species])]
    bmat, bcol = BARK.get(species, ('M_Bark', tint('M_Bark', '#6B4A36')))
    ctr = Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), H - R * sz * 1.05))
    if species == 'arbutus':
        ctr.x += rng.choice((-1, 1)) * 0.5
    trunk_top = ctr.z - R * sz * 0.55
    trunk(mb, rng, trunk_top, tr, bmat, bcol, lean, ctr, R, branches=3 if species != 'cherry' else 4)
    puffs = crown_puffs(rng, ctr, R, sz, n)
    if species == 'cherry':
        # a few fresh green leaf puffs peeking out underneath the blossom
        for pf in puffs[1:]:
            if pf.c.z < ctr.z - R * 0.2 and rng.random() < 0.35:
                pf.col = ('#3E7A44', '#6DB352', '#B5DA78')
    z0 = ctr.z - R * sz * 1.0; z1 = ctr.z + R * sz * 1.05
    puff_mass(mb, puffs, LEAF, leafy(lo, mid, hi, z0, z1), rng=rng, wobble=0.035)
    if species == 'cherry':
        # little white blossom sparkles on the sunny side of the crown
        for i in range(14):
            a = rng.uniform(0, math.tau); el = rng.uniform(-0.1, 1.2)
            d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
            p = ctr + Vector((d.x * R * 1.02, d.y * R * 1.02, d.z * R * sz * 1.0))
            daisy(mb, p, d, 0.2, '#FFFFFF', '#FFB3CC', mat=LEAF, spin=rng.uniform(0, 6))
    if species == 'autumn':
        for i in range(8):
            a = rng.uniform(0, math.tau)
            blossom_ball(mb, (math.cos(a) * R * 0.6, math.sin(a) * R * 0.6, 0.05), 0.22, rng.choice(['#F2A24B', '#E8783F', '#F6C455']), sub=1, squash=0.25)
    return mb.obj(name)


def fir_tree(name, rng, variant):
    """Toy Christmas tree: stacked, puffy, scallop-rimmed tiers on a stubby trunk."""
    mb = MB()
    lo, mid, hi = PAL['fir'][variant % 3]
    H = rng.uniform(9.0, 11.0)
    tiers = 5 if variant != 1 else 4
    bcol = tint('M_Bark', '#6B4A36')
    loft(mb, [(0, 0, 0), (0, 0, 0.5), (0, 0, H * 0.4)], [0.55, 0.4, 0.28], 'M_Bark', bcol, n=9,
         rfn=lambda i, a: 1 + (0.18 * max(0.0, math.cos(4 * a)) ** 3 if i == 0 else 0), colfn=bark_col(bcol, 0, 1.6))
    lo, mid, hi = C(lo), C(mid), C(hi)
    z = H * 0.12
    R0 = H * 0.29
    for i in range(tiers):
        t = i / (tiers - 1)
        R = R0 * (1 - 0.66 * t)
        h = H * (0.33 - 0.1 * t)
        lobes = 6 if i < 2 else 5
        ph = rng.uniform(0, 6.28)
        last = i == tiers - 1
        prof = [(R * 0.3, h * 0.1), (R * 0.72, -h * 0.02), (R * 0.97, h * 0.05), (R * 1.03, h * 0.16), (R * 0.93, h * 0.3),
                (R * 0.72, h * 0.5), (R * 0.45, h * 0.72)]
        prof += [(R * 0.22, h * 0.9), (R * 0.08, h * 1.0), (0.0, h * 1.02)] if last else [(R * 0.2, h * 0.9)]
        tz = z

        def rfn(r, zz, a, R=R, ph=ph, lobes=lobes, h=h):
            w = clamp(1 - abs(zz - h * 0.1) / (h * 0.45))
            return r * (1 + 0.1 * math.cos(lobes * a + ph) * w)

        def colfn(co, n, tz=tz, h=h, i=i):
            tt = clamp((co.z - tz) / h)
            up = n.z * 0.5 + 0.5
            L = clamp(-0.12 + 0.3 * tt + 0.8 * up * up + 0.04 * i)
            c = grad([lo, mid, hi], L)
            return with_a(c, clamp(0.5 + 0.5 * up))
        lathe(mb, prof, LEAF, mid, n=24, at=(0, 0, z), rfn=rfn, colfn=colfn, close_bottom=True, close_top=not last, rot=ph)
        z += h * 0.5
    return mb.obj(name)


# ------------------------------------------------------------------------------------------ shrubs & hedges
def shrub(name, seed, flowers=True, tone=0):
    rng = random.Random(seed)
    mb = MB()
    lo, mid, hi = [('#2E6B40', '#5CAE49', '#B4DB6B'), ('#2B6640', '#4FA246', '#A2D262'), ('#306E42', '#63B44C', '#BDE070')][tone % 3]
    puffs = [Puff((0, 0, 0.5), 0.55, sz=0.85, bottom=0.6, sub=(12, 8))]
    k = rng.randint(4, 5)
    a0 = rng.uniform(0, 6.28)
    for i in range(k):
        a = a0 + i / k * math.tau + rng.uniform(-0.25, 0.25)
        d = rng.uniform(0.38, 0.5)
        r = rng.uniform(0.38, 0.48)
        puffs.append(Puff((math.cos(a) * d, math.sin(a) * d, r * 0.75 + rng.uniform(0.0, 0.1)), r, sz=0.85, bottom=0.55, sub=(12, 8), tone=rng.uniform(-0.05, 0.05)))
    puffs.append(Puff((rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), 0.85), 0.45, sz=0.85, bottom=0.7, sub=(12, 8), tone=0.05))
    puff_mass(mb, puffs, LEAF, leafy(lo, mid, hi, 0.0, 1.25), rng=rng, wobble=0.03)
    if flowers:
        fc = ['#FFFFFF', '#FF8FB1', '#FFD45E'][seed % 3]
        n = 0
        for i in range(60):
            if n >= 11:
                break
            pf = rng.choice(puffs[1:])
            a = rng.uniform(0, math.tau); el = rng.uniform(0.1, 1.2)
            d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el) * 0.85))
            p = pf.c + d * pf.r
            if any(q is not pf and q.nd(p) < 1.0 for q in puffs):
                continue
            daisy(mb, p, d, rng.uniform(0.075, 0.095), fc, '#FFC94A' if fc != '#FFD45E' else '#FF9A5A', spin=rng.uniform(0, 6))
            n += 1
    return mb.obj(name)


def hedge(name):
    """1 m unit along X (the game stretches it to the hedge length, typically ~8 m), 0.9 m deep, 1.15 m tall.
    A soft rounded loaf whose surface is broken into clumps; along X the clumps are authored 1/8 wide so
    they read roughly round once stretched."""
    mb = MB()
    lo, mid, hi = C('#1F4F39'), C('#3E8441'), C('#88BD5A')
    W, Hh = 0.45, 1.12
    prof = []      # half profile around the loaf (y, z) from bottom-front, over the top, to bottom-back
    m = 18
    for k in range(m + 1):
        a = -math.pi / 2 + k / m * math.pi        # -90..90 deg (front bottom .. back bottom) over the top
        y = math.sin(a) * W
        zz = Hh * 0.5 + math.cos(a) * Hh * 0.5
        # squarer loaf: push towards a rounded box
        sy = math.copysign(abs(math.sin(a)) ** 0.55, math.sin(a)) * W
        sz = (abs(math.cos(a)) ** 0.5) * Hh
        prof.append((sy, sz, a))
    slices = 33

    def clump(x, a):
        u = (x + 0.5) * 8
        v = (a + math.pi / 2) / math.pi * 4 + (0.5 if int(u) % 2 else 0.0)
        du = (u % 1) - 0.5; dv = (v % 1) - 0.5
        return clamp(1 - (du * du + dv * dv) * 3.2)       # 1 at a clump centre .. 0 in the creases
    bm = bmesh.new()
    rows = []
    for i in range(slices):
        x = -0.5 + i / (slices - 1)
        row = []
        for j, (y, zz, a) in enumerate(prof):
            bump = 0.05 * clump(x, a) if abs(a) < math.pi / 2 - 0.05 else 0.0
            ny, nz = math.sin(a), math.cos(a)
            row.append(bm.verts.new((x, y + ny * bump, max(0.0, zz + nz * bump))))
        rows.append(row)
    for i in range(slices - 1):
        for j in range(len(prof) - 1):
            bm.faces.new([rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]])
    for r_, flip in ((rows[0], True), (rows[-1], False)):
        bm.faces.new(list(reversed(r_)) if flip else r_)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    def colfn(co, n):
        t = clamp(co.z / Hh)
        a = math.atan2(co.y, co.z - Hh * 0.5)
        k = clump(co.x, a)
        up = n.z * 0.5 + 0.5
        L = clamp(-0.12 + 0.4 * t + 0.45 * up * up + 0.25 * k)
        c = grad([lo, mid, hi], L)
        return with_a(c, (0.55 + 0.45 * t) * (0.7 + 0.3 * k))
    mb.merge(bm, LEAF, mid, smooth=True, colfn=colfn)
    return mb.obj(name)


# ------------------------------------------------------------------------------------------ beds & planters
CUSHION = {'pink': ('#C9668F', '#F59BBE', '#FFE0EC'), 'white': ('#B8B4C8', '#F4F1F6', '#FFFFFF'), 'yellow': ('#D79A2E', '#FFD45E', '#FFF1A8'),
           'purple': ('#7E62B8', '#B79AEF', '#E6DAFF'), 'coral': ('#D0604A', '#FF9A7A', '#FFD3C0'), 'rose': ('#B8406A', '#F0668F', '#FFC0D2')}


ACCENT = {'pink': ['#FFFFFF', '#E0457A'], 'white': ['#FFD45E', '#FF9AC0'], 'yellow': ['#FF8A4A', '#FFFFFF'], 'purple': ['#FFFFFF', '#8F6BE0'],
          'coral': ['#FFE07A', '#FFFFFF'], 'rose': ['#FFFFFF', '#FFC0D2']}


def dot_cushions(mb, rng, puffs, keys, n=3):
    """Little contrasting flowers on each blossom cushion so it reads as flowers, not a sweet."""
    for pf, k in zip(puffs, keys):
        if k:
            done = 0
            for i in range(n * 6):
                if done >= n:
                    break
                a = rng.uniform(0, math.tau); el = rng.uniform(0.3, 1.3)
                dd = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
                p = pf.c + Vector((dd.x * pf.r, dd.y * pf.r, dd.z * pf.r * pf.sz))
                if any(q is not pf and q.nd(p) < 1.0 for q in puffs):
                    continue
                c = rng.choice(ACCENT[k])
                daisy(mb, p, dd, rng.uniform(0.08, 0.1), c, '#FFC94A' if c != '#FFD45E' else '#FF9A5A', spin=rng.uniform(0, 6))
                done += 1


def bush_row(mb, rng, pts, r, lo='#2E6B40', mid='#5CAE49', hi='#B4DB6B', z0=0.4, z1=1.1, cushions=None, sub=(12, 7)):
    """Row of soft puffs; cushions[i] (a CUSHION key or None) turns a puff into a dome of massed blossom."""
    puffs = [Puff(p, r * rng.uniform(0.85, 1.1), sz=0.8, bottom=0.5, sub=sub, tone=rng.uniform(-0.06, 0.06),
                  col=CUSHION[cushions[i]] if cushions and cushions[i] else None) for i, p in enumerate(pts)]
    puff_mass(mb, puffs, LEAF, leafy(lo, mid, hi, z0, z1), rng=rng, wobble=0.03)
    return puffs


def sprinkle(mb, rng, puffs, n, colours, size=(0.08, 0.11), kinds=('daisy',)):
    done = 0
    for i in range(n * 8):
        if done >= n:
            break
        pf = rng.choice(puffs)
        a = rng.uniform(0, math.tau); el = rng.uniform(0.25, 1.35)
        d = Vector((math.cos(a) * math.cos(el), math.sin(a) * math.cos(el), math.sin(el)))
        p = pf.c + Vector((d.x * pf.r, d.y * pf.r, d.z * pf.r * pf.sz))
        if any(q is not pf and q.nd(p) < 1.0 for q in puffs):
            continue
        c = rng.choice(colours)
        kind = rng.choice(kinds)
        if kind == 'ball':
            blossom_ball(mb, p, rng.uniform(*size) * 0.9, c)
        else:
            daisy(mb, p, d, rng.uniform(*size), c, '#FFC94A' if c != '#FFD45E' else '#FF9A5A', spin=rng.uniform(0, 6))
        done += 1


def stone_curb_long(mb, L, W, h, col):
    """Chunky rounded stone kerb made of separate soft blocks."""
    st = tint('M_Stone', col)
    nb = 4
    for side in (-1, 1):
        for i in range(nb):
            x = -L / 2 + (i + 0.5) * L / nb
            c = shade(st, ((i * 37 + side) % 5 - 2) * 0.03)
            mb.box((x, side * (W / 2 - 0.13), h / 2), (L / nb - 0.05, 0.28, h), 'M_Stone', c, bevel=0.08, segs=1)
    for side in (-1, 1):
        mb.box((side * (L / 2 - 0.14), 0, h / 2), (0.28, W - 0.6, h), 'M_Stone', st, bevel=0.08, segs=1)


def flowerbed_long(name):
    rng = random.Random(7)
    mb = MB()
    L, W = 8.2, 1.82
    stone_curb_long(mb, L, W, 0.44, '#E9DDCB')
    mb.box((0, 0, 0.40), (L - 0.3, W - 0.4, 0.06), 'M_ForestFloor', tint('M_ForestFloor', '#7A5A44'))
    pts = []
    for i in range(10):
        x = -3.55 + i * 0.79 + rng.uniform(-0.08, 0.08)
        pts.append((x, rng.uniform(-0.18, 0.18), 0.52))
    cush = [None, 'pink', None, 'white', 'purple', None, 'pink', 'yellow', None, 'coral']
    puffs = bush_row(mb, rng, pts, 0.46, cushions=cush)
    sprinkle(mb, rng, [p for p, k in zip(puffs, cush) if not k], 12, ['#FFFFFF', '#FF8FB1', '#FFD45E'], size=(0.085, 0.11))
    dot_cushions(mb, rng, puffs, cush, 3)
    # tulips along the front and back edges
    for i in range(16):
        x = -3.7 + i * 0.49 + rng.uniform(-0.05, 0.05)
        for side in (-1, 1):
            if rng.random() < 0.3:
                tulip(mb, (x, side * 0.56, 0.42), rng.uniform(0.28, 0.38), 0.07, rng.choice(['#FF6F91', '#FFD45E', '#FF8A6B', '#C9A8F5', '#FFFFFF']))
    return mb.obj(name)


def flowerbed_round(name):
    rng = random.Random(11)
    mb = MB()
    st = tint('M_Stone', '#E9DDCB')
    nb = 14
    for i in range(nb):
        a = i / nb * math.tau
        c = shade(st, ((i * 37) % 5 - 2) * 0.02)
        mb.box((math.cos(a) * 3.15, math.sin(a) * 3.15, 0.22), (0.34, 1.38, 0.44), 'M_Stone', c, bevel=0.08, segs=1, rot=a)
    mb.cyl((0, 0, 0), 3.0, 0.42, 'M_ForestFloor', tint('M_ForestFloor', '#7A5A44'), n=24)
    # like the ref3 roundabout: an outer ring of pink and white blossom, a sunny ring, a green heart
    rings = [(2.45, 11, ['pink', 'white', 'pink', 'rose'], 0.58), (1.45, 6, ['yellow', 'coral', 'yellow', 'purple'], 0.58), (0.0, 1, [None], 0.75)]
    for rad, cnt, cols, rr in rings:
        pts = []
        for i in range(cnt):
            a = i / cnt * math.tau + rng.uniform(-0.05, 0.05)
            pts.append((math.cos(a) * rad, math.sin(a) * rad, 0.5 + (2.6 - rad) * 0.16))
        keys = [cols[i % len(cols)] for i in range(cnt)]
        puffs = bush_row(mb, rng, pts, rr, z0=0.4, z1=1.6, cushions=keys, sub=(10, 6))
        dot_cushions(mb, rng, puffs, keys, 3)
    sprinkle(mb, rng, puffs, 7, ['#FFFFFF', '#FF8FB1'], size=(0.1, 0.13))
    return mb.obj(name)


def planter(name):
    """Wooden flower box (1.36 x 0.66 x 0.64) overflowing with round bushes and daisies."""
    rng = random.Random(3)
    mb = MB()
    wood = tint('M_Wood', '#B07A4E')
    mb.box((0, 0, 0.32), (1.36, 0.66, 0.6), 'M_Wood', wood, bevel=0.05, segs=2)
    for z in (0.18, 0.38):
        for y in (-0.335, 0.335):
            mb.box((0, y, z), (1.3, 0.02, 0.012), 'M_Wood', shade(wood, -0.25))
    for x in (-0.66, 0.66):
        for y in (-0.31, 0.31):
            mb.box((x, y, 0.33), (0.1, 0.1, 0.66), 'M_Wood', shade(wood, -0.1), bevel=0.03, segs=1)
    mb.box((0, 0, 0.61), (1.3, 0.6, 0.03), 'M_ForestFloor', tint('M_ForestFloor', '#6E5040'))
    puffs = bush_row(mb, rng, [(-0.42, 0, 0.74), (0.02, 0.02, 0.78), (0.44, -0.01, 0.74)], 0.3, z0=0.6, z1=1.15)
    sprinkle(mb, rng, puffs, 12, ['#FF8FB1', '#FFFFFF', '#FFD45E'], size=(0.06, 0.08))
    return mb.obj(name)


def planter_large(name):
    """Big terracotta urn with a round topiary ball and a frill of flowers."""
    rng = random.Random(5)
    mb = MB()
    pot = C('#E39A74')
    prof = [(0.42, 0.0), (0.5, 0.06), (0.62, 0.35), (0.7, 0.7), (0.72, 0.8), (0.8, 0.84), (0.8, 0.94), (0.72, 0.97), (0.66, 0.93)]
    lathe(mb, prof, 'M_Ceramic', pot, n=16, colfn=lambda co, n: with_a(mix(shade(pot, -0.2), shade(pot, 0.08), clamp(co.z / 0.9) * 0.6 + 0.4 * (n.z * 0.5 + 0.5)), 0.7 + 0.3 * clamp(co.z)),
          close_top=False)
    mb.cyl((0, 0, 0.84), 0.67, 0.06, 'M_ForestFloor', tint('M_ForestFloor', '#6E5040'), n=18)
    ring = [(math.cos(a) * 0.48, math.sin(a) * 0.48, 1.0) for a in [i / 5 * math.tau for i in range(5)]]
    puffs = bush_row(mb, rng, ring, 0.3, z0=0.85, z1=1.3, cushions=[None, 'pink', None, 'white', 'purple'], sub=(10, 6))
    dot_cushions(mb, rng, puffs, [None, 'pink', None, 'white', 'purple'], 2)
    sprinkle(mb, rng, [puffs[0], puffs[2]], 5, ['#FF6F91', '#FFD45E', '#C9A8F5', '#FFFFFF'], size=(0.07, 0.09))
    top = [Puff((0, 0, 1.4), 0.5, sz=0.95, bottom=0.8, sub=(12, 8))]
    for i in range(4):
        a = i / 4 * math.tau
        top.append(Puff((math.cos(a) * 0.3, math.sin(a) * 0.3, 1.45 + 0.1 * (i % 2)), 0.3, sz=0.9, sub=(10, 7)))
    top.append(Puff((0, 0, 1.78), 0.3, sz=0.9, sub=(10, 7)))
    puff_mass(mb, top, LEAF, leafy('#2E6B40', '#5CAE49', '#B9DE6C', 0.95, 2.05), rng=rng)
    return mb.obj(name)


def furn_vase_flowers(name):
    rng = random.Random(9)
    mb = MB()
    cer = C('#8EC5E8')
    prof = [(0.07, 0.0), (0.11, 0.03), (0.14, 0.11), (0.12, 0.19), (0.07, 0.24), (0.075, 0.27), (0.09, 0.29), (0.07, 0.29)]
    lathe(mb, prof, 'M_Ceramic', cer, n=14, close_top=False,
          colfn=lambda co, n: with_a(mix(shade(cer, -0.15), shade(cer, 0.15), n.z * 0.5 + 0.5), 1.0))
    for i in range(7):
        a = i / 7 * math.tau + rng.uniform(-0.2, 0.2)
        lean = (math.cos(a) * 0.07, math.sin(a) * 0.07)
        tulip(mb, (0, 0, 0.22), rng.uniform(0.15, 0.22), 0.045, ['#FF6F91', '#FFD45E', '#FFFFFF', '#C9A8F5'][i % 4], lean=lean)
    return mb.obj(name)


# ------------------------------------------------------------------------------------------ rocks
def soft_rock(mb, rng, at, size, col, mat='M_Rock', sub=3):
    """Smooth, rounded pebble-like rock: low-frequency lumps, flat bottom, lighter top."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    ph = [rng.uniform(0, 6.28) for _ in range(6)]
    for v in bm.verts:
        p = v.co.copy()
        k = 1 + 0.09 * math.sin(p.x * 2.1 + ph[0]) * math.sin(p.y * 1.7 + ph[1]) + 0.06 * math.sin(p.z * 2.6 + ph[2] + p.x)
        p *= k
        p = Vector((p.x * size[0], p.y * size[1], p.z * size[2]))
        if p.z < -size[2] * 0.35:
            p.z = -size[2] * 0.35 - (p.z + size[2] * 0.35) * 0.15
        v.co = p + Vector(at) + Vector((0, 0, size[2] * 0.35))
    c = C(col)
    top = at[2] + size[2] * 1.35

    def colfn(co, n):
        t = clamp((co.z - at[2]) / (top - at[2]))
        L = clamp(0.25 + 0.4 * t + 0.35 * (n.z * 0.5 + 0.5))
        return with_a(mix(shade(c, -0.42), shade(c, 0.1), L), 0.5 + 0.5 * t)
    mb.merge(bm, mat, c, smooth=True, colfn=colfn)


def boulder(name, seed):
    rng = random.Random(seed)
    mb = MB()
    col = tint('M_Rock', hue_shift(hexc('#A79F96'), dv=rng.uniform(-0.05, 0.04)))
    soft_rock(mb, rng, (0, 0, -0.05), (0.72, 0.62, 0.55), col)
    if seed % 2:
        soft_rock(mb, rng, (0.55, 0.35, -0.05), (0.35, 0.3, 0.28), shade(col, 0.04), sub=2)
    return mb.obj(name)


def rock_round(name, seed):
    """Seawall rock like ref3: a big soft grey-taupe pebble with a smaller one tucked against it."""
    rng = random.Random(seed)
    mb = MB()
    col = tint('M_Rock', ['#A39A90', '#9C9894'][seed % 2])
    soft_rock(mb, rng, (0, 0, -0.05), (0.6, 0.5, 0.42) if seed % 2 == 0 else (0.5, 0.55, 0.46), col)
    soft_rock(mb, rng, (0.5, -0.28, -0.05), (0.28, 0.25, 0.21), shade(col, 0.05), sub=2)
    return mb.obj(name)


# ------------------------------------------------------------------------------------------ scatter props
def grass_tuft(name, seed):
    """A little stylised clump of chunky blades (~0.3-0.5 m), <= ~250 tris."""
    rng = random.Random(seed)
    mb = MB()
    lo, hi = [('#3E8A3C', '#B7DE6A'), ('#3A8240', '#A6D65E'), ('#47923C', '#C7E47A')][seed % 3]
    n = [9, 11, 8][seed % 3]
    hmax = [0.42, 0.34, 0.5][seed % 3]
    for i in range(n):
        a = i / n * math.tau + rng.uniform(-0.3, 0.3)
        d = rng.uniform(0.0, 0.07)
        p = (math.cos(a) * d, math.sin(a) * d, -0.02)
        h = hmax * rng.uniform(0.6, 1.0) * (1.0 if d < 0.04 else 0.85)
        blade(mb, p, h, rng.uniform(0.028, 0.04), a, rng.uniform(0.25, 0.55), lo, hi, mat=LEAF)
    return mb.obj(name)


def flower_clump(name, seed):
    """Tiny flower patch: leafy base + daisies / tulips / pastel balls.  <= ~400 tris."""
    rng = random.Random(seed)
    mb = MB()
    if seed % 3 == 0:          # white daisies with yellow hearts
        for i in range(5):
            a = i / 5 * math.tau
            blade(mb, (math.cos(a) * 0.05, math.sin(a) * 0.05, -0.02), 0.16, 0.03, a, 0.8, '#3E8A3C', '#8ECF5E', mat=LEAF, segs=2)
        for i in range(5):
            a = i / 5 * math.tau + 0.6; d = 0.06 + 0.04 * (i % 2)
            h = rng.uniform(0.18, 0.28)
            p = Vector((math.cos(a) * d, math.sin(a) * d, 0))
            loft(mb, [p, p + Vector((0, 0, h))], [0.008, 0.006], LEAF, '#4E9A42', n=3, cap1=False)
            daisy(mb, p + Vector((0, 0, h)), (math.cos(a) * 0.3, math.sin(a) * 0.3, 1), 0.06, '#FFFFFF', spin=rng.uniform(0, 6))
    elif seed % 3 == 1:        # tulips
        for i in range(4):
            a = i / 4 * math.tau
            blade(mb, (math.cos(a) * 0.04, math.sin(a) * 0.04, -0.02), 0.2, 0.035, a, 0.5, '#3E8A3C', '#8ECF5E', mat=LEAF, segs=2)
        cols = ['#FF6F91', '#FFD45E', '#FF8A6B', '#C9A8F5']
        for i in range(4):
            a = i / 4 * math.tau + 0.4
            tulip(mb, (math.cos(a) * 0.05, math.sin(a) * 0.05, 0), rng.uniform(0.24, 0.34), 0.05, cols[(i + seed) % 4],
                  lean=(math.cos(a) * 0.05, math.sin(a) * 0.05))
    else:                      # mixed pastel cushion
        puffs = [Puff((0, 0, 0.06), 0.16, sz=0.7, bottom=0.3, sub=(10, 6)), Puff((0.13, 0.05, 0.05), 0.11, sz=0.7, bottom=0.3, sub=(10, 6))]
        puff_mass(mb, puffs, LEAF, leafy('#2E6B40', '#5CAE49', '#B4DB6B', -0.02, 0.2))
        for i in range(6):
            a = i / 6 * math.tau
            p = Vector((math.cos(a) * 0.09, math.sin(a) * 0.09, 0.13))
            blossom_ball(mb, p, 0.045, ['#FF8FB1', '#C9A8F5', '#FFFFFF', '#8EC5FF'][i % 4], sub=1)
    return mb.obj(name)


if __name__ == '__main__':
    reset()
    jobs = []
    for sp, cnt in [('maple', 3), ('cherry', 3), ('fir', 3), ('oak', 2), ('arbutus', 2), ('autumn', 1)]:
        for i in range(cnt):
            jobs.append(('tree_%s_%d' % (sp, i), lambda n, sp=sp, i=i: blob_tree(n, sp, sum(map(ord, sp)) * 31 + i * 977, i)))
    for i in range(3):
        jobs.append(('shrub_%d' % i, lambda n, i=i: shrub(n, 40 + i, flowers=(i != 1), tone=i)))
    for i in range(4):
        jobs.append(('boulder_%d' % i, lambda n, i=i: boulder(n, 90 + i)))
    for i in range(3):
        jobs.append(('grass_tuft_%d' % i, lambda n, i=i: grass_tuft(n, i)))
        jobs.append(('flower_clump_%d' % i, lambda n, i=i: flower_clump(n, i)))
    for i in range(2):
        jobs.append(('rock_round_%d' % i, lambda n, i=i: rock_round(n, i)))
    jobs += [('hedge', hedge), ('flowerbed_long', flowerbed_long), ('flowerbed_round', flowerbed_round),
             ('planter_large', planter_large), ('planter', planter), ('furn_vase_flowers', furn_vase_flowers)]
    only = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    for name, fn in jobs:
        if only and not any(name.startswith(o) for o in only):
            continue
        clear_scene()
        o = fn(name)
        export([o], PROPS + name + '.fbx')
        print('exported', name, 'tris', tris(o))
