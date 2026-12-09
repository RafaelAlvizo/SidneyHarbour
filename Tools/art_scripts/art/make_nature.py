"""Storybook nature props (v0.7): coastal broadleaves, Douglas-firs, round shrubs, hedges, flower beds,
planters, boulders and new scatter props (grass tufts, flower clumps, round seawall rocks).

Tree crowns use individual forked branches and textured sprays. Shrubs and hedges use
smooth puffs with a baked lighting gradient. Shrub foliage uses M_LeafBlob
(the game's foliage fade looks for 'Leaf' in the material name), trunks M_Bark / M_ArbutusBark.

    python make_nature.py -- <out dir> [id prefixes...]"""
import sys, os, math, random
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *
from cozynature import *

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'
LEAF = 'M_LeafBlob'

# Nominal height, crown radius, fork height, trunk radius, foliage tile.
TREE_FORM = {
    'maple': (12.5, 4.7, 3.2, .37, 0), 'oak': (11.8, 5.4, 3.4, .44, 1),
    'cherry': (7.3, 3.1, 2.5, .22, 2), 'plum': (8.7, 3.7, 2.8, .28, 3),
    'arbutus': (10.4, 4.2, 3.1, .35, 4), 'fir': (17.5, 4.1, 3.0, .47, 5),
    'autumn': (11.6, 4.5, 3.2, .35, 6),
}
FLOWERS = ['#FF8FB1', '#FFFFFF', '#FFD45E', '#C9A8F5', '#FF9A7A', '#8EC5FF', '#FF6F91']
UP = Vector((0, 0, 1))


def direction(angle):
    return Vector((math.cos(angle), math.sin(angle), 0))


def spray(mb, start, axis, width, roll, tile, tone):
    """A creased, tapered spray. The midrib and both wings occupy one padded alpha tile."""
    side = axis.cross(UP).normalized()
    normal = side.cross(axis).normalized()
    wing = (side * math.cos(roll) + normal * math.sin(roll)) * width * .5
    mid = start + axis * .52
    ends = [start, mid - wing, mid + normal * width * .13, mid + wing, start + axis]
    coords = [(.50, .006), (.006, .50), (.50, .50), (.994, .50), (.50, .994)]
    # Use the full rectangular texture, retaining the lobes of the lateral shoots.
    for sign, outer in ((-1, 1), (1, 3)):
        edge_u = .006 if sign < 0 else .994
        for i, j, v in ((0, 2, .006), (4, 2, .994)):
            points = [ends[i], ends[i] + sign * wing, ends[outer], ends[j]]
            uvs = [coords[i], (edge_u, v), coords[outer], coords[j]]
            if (outer == 1) == (i == 0):
                points.reverse()
                uvs.reverse()
            uvs = [((tile % 4 + u) / 4, (1 - tile // 4 + vv) / 2) for u, vv in uvs]
            mb.face(points, 'M_LeafSprays', (tone, tone, tone, .8), uvs, out=normal)


def coastal_tree(name, species, seed, variant=0):
    rng = random.Random(seed)
    mb = MB()
    h, radius, fork, trunk, tile = TREE_FORM[species]
    h *= rng.uniform(.92, 1.08)
    radius *= rng.uniform(.89, 1.08)
    fir = species == 'fir'
    if species == 'cherry' and variant == 2:
        tile = 7                         # a pale ornamental cherry among the summer-green cultivars
    mat = 'M_ArbutusBark' if species == 'arbutus' else 'M_Bark'
    bark = hexc('#B87854' if species == 'arbutus' else '#96816E' if species == 'cherry' else '#806E5E')

    def wood(points, widths, sides=6):
        loft(mb, points, widths, mat, bark, n=sides)

    lean = direction(rng.uniform(0, math.tau)) * (1.35 if species == 'arbutus' else .42)
    crook = direction(rng.uniform(0, math.tau)) * {'arbutus': .88, 'oak': .52, 'plum': .34}.get(species, .16)
    base = Vector((0, 0, 0))
    def leader(z):
        return UP * z + lean * (z / h) ** 1.6 + crook * math.sin(z / h * math.tau)
    top = h if fir else h * .86
    wood([base, leader(.45), leader(fork), leader(h * .55), leader(h * .76), leader(top)],
         [trunk * 1.35, trunk, trunk * .83, trunk * .58, trunk * .33, .04], 10)

    phase = rng.uniform(0, math.tau)
    if fir:
        # Offset tiers with open sky between the lower boughs and a fine, single leader.
        for level in range(19):
            t = level / 19
            z = fork + t * (h - fork)
            count = max(3, round(6 - 3 * t))
            phase += 2.40
            for i in range(count):
                angle = phase + math.tau * i / count + rng.uniform(-.19, .19)
                outward = direction(angle)
                length = radius * (1 - t) ** .72 * rng.uniform(.70, 1.20)
                root = leader(z + rng.uniform(-.43, .43))
                elbow = root + outward * length * .55 - UP * length * .17
                tip = root + outward * length + UP * length * .04
                wood([root, elbow, tip], [.07 * (1 - t) + .025, .043, .014], 4)
                for side in (-1, 1):
                    for j in range(3):
                        start = root.lerp(elbow, .22 + .33 * j)
                        axis = direction(angle + side * (.65 - j * .12)) * length * (.80 - j * .10)
                        axis.z = length * (rng.uniform(-.38, .11) + .11 * j)
                        spray(mb, start, axis, length * .52, side * rng.uniform(.25, .93), tile, rng.uniform(.74, 1))
                spray(mb, elbow, tip - elbow + outward * length * .19, length * .32, 0, tile, 1)
        for i in range(5):
            axis = direction(i * 2.40) * .26 + UP * .80
            spray(mb, leader(h - .82), axis, .37, rng.uniform(-.9, .9), tile, 1)
    else:
        # Spreading oaks, upright maples and vase-shaped garden trees carry their leaves
        # on branching scaffolds. A biased side and uneven limb lengths break radial symmetry.
        for i in range(17):
            t = (i + .4) / 17
            angle = phase + i * 2.40 + rng.uniform(-.23, .23)
            reach = radius * (.72 + .32 * math.sin(t * math.pi)) * (1 - .65 * t ** 2)
            reach *= rng.uniform(.82, 1.12) * (1 + .11 * math.cos(angle - phase))
            root = leader(fork + t * (top - fork) * .97)
            # A Garry oak carries spreading elbows and a flatter crown; the maple's
            # ascending scaffold has a deeper crown. Plum and cherry fork into a vase.
            rise_ratio = {'oak': .22, 'maple': .39, 'arbutus': .32, 'plum': .31}.get(species, .36)
            rise = (h - fork) * rise_ratio * (1 - .52 * t) * rng.uniform(.80, 1.19)
            if species == 'oak':
                reach *= (1.08 - .28 * t)
            elif species in ('cherry', 'plum'):
                reach *= .80 + .29 * math.sin(math.pi * t)
            elbow = root + direction(angle - .28) * reach * .37 + UP * rise * .47
            end = root + direction(angle) * reach * .83 + UP * rise
            wood([root, elbow, end], [trunk * (.50 - .26 * t), trunk * .24, .045])
            for j, side in enumerate((-1, 0, 1)):
                start = elbow.lerp(end, .13 + .25 * j)
                twig_angle = angle + side * rng.uniform(.60, 1.13)
                axis = direction(twig_angle) * radius * rng.uniform(.29, .45) + UP * rise * .33
                twig = start + axis
                wood([start, twig], [.069, .018], 4)
                for k in range(5):
                    a = twig_angle + (k - 2) * .77
                    stem = start.lerp(twig, .22 + .15 * k)
                    length = radius * rng.uniform(.47, .70)
                    pitch = rng.uniform(-.23, .92) + .32 * t
                    spray(mb, stem, (direction(a) + UP * pitch).normalized() * length,
                          length * rng.uniform(.76, 1.05), rng.uniform(-1.15, 1.15),
                          tile, rng.uniform(.77, 1))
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
    for sp, cnt in [('maple', 3), ('cherry', 3), ('fir', 3), ('oak', 2), ('arbutus', 2), ('plum', 2), ('autumn', 1)]:
        for i in range(cnt):
            jobs.append(('tree_%s_%d' % (sp, i), lambda n, sp=sp, i=i: coastal_tree(n, sp, sum(map(ord, sp)) * 31 + i * 977, i)))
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
