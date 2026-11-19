"""Shared helpers for the department store item models (make_dept_items.py).

Conventions (the same as every Sidney prop, see bldkit / cozylib):
  * Blender Z up, metres, real-world size.  The FRONT of an item faces +Y (it becomes Unity +Z).
  * Pivot (the origin):
      floor / rug / any / surface items - the centre of the footprint, on the floor (lowest point z = 0);
      wall items    - the centre of the BACK on the wall plane, at floor level: the back touches y = 0, the item
                      sticks out towards +Y and its art hangs at a real height (e.g. z 1.2 .. 1.9), like furn_wall_art;
      ceiling items - the centre of the canopy at the ceiling: the top is at z = 0 and the item hangs down (z < 0).
  * Colour lives in the vertex colours (sRGB, alpha = baked AO); material names are the shared Unity materials
    (Assets/Sidney/Materials), or TX_<texture> for a picture that needs a real texture (see textures.py).
  * Keep it cozy and toy-like: soft rounded edges (rbox r), chunky proportions, saturated pastel colours.

A builder is a function registered with @item('dept_xxx').  It receives a fresh KB (bldkit) and draws into it; it may
return a dict of extra placement data:
    surfaceTop   height (m) of a usable top other items can stand on (tables, cabinets, shelves)
    surfaceRect  [x0, y0, x1, y1] usable part of that top (Blender x / y, i.e. Unity x / z)
    use          home function: 'bed' | 'seat' | 'stove' | 'sink' | 'sewing' | 'wardrobe' | 'fridge'
    seats        for use 'seat' / 'bed': list of [x, y, seatHeight] sit points (Blender x/y in metres)
"""
import math, os, random
import bpy, bmesh
from mathutils import Vector, Matrix
from bldkit import KB, T, Rz, lerp, wood, through, hexc, shade, hue_shift, MULT, material
import toylib

REGISTRY = {}           # id -> builder
TEX_DIR = None          # set by make_dept_items.py: <repo>/Assets/Sidney/DepartmentStore/Items/Textures


def item(id_):
    def deco(fn):
        assert id_ not in REGISTRY, 'duplicate builder ' + id_
        REGISTRY[id_] = fn
        fn.item_id = id_
        return fn
    return deco


# ------------------------------------------------------------------ transforms
def Rx(a):
    return Matrix.Rotation(a, 4, 'X')


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


def S(x, y=None, z=None):
    if y is None:
        y = z = x
    return Matrix.Diagonal((x, y, z, 1))


# ------------------------------------------------------------------ palette helpers
GOLD = hexc('#D9A441'); GOLD_D = hexc('#B8862F'); BRASS = hexc('#C9963F')
CREAM = hexc('#F3E6CC'); IVORY = hexc('#F7F0E1'); WHITE = hexc('#FBF8F2')
STEEL = hexc('#C9CCCF'); STEEL_D = hexc('#8E9396'); BLACK = hexc('#2B2A2C')
GLOW = hexc('#FFE3A8')
LEAF = hexc('#5FA046'); LEAF_D = hexc('#3F7A33'); LEAF_L = hexc('#86C25A')


def col(h, a=1.0):
    """Hex -> vertex colour for M_Paint / M_Upholstery / M_Ceramic (exact colour)."""
    return hexc(h, a)


# ------------------------------------------------------------------ textured materials
def tex_mat(name):
    """Material TX_<name> showing the texture <TEX_DIR>/<name>.png (made by textures.py).  In Unity it becomes a
    Standard material with that texture (SidneyDeptItems).  Use it with picture() / UVs 0..1."""
    mname = 'TX_' + name
    if mname in bpy.data.materials:
        return mname
    m = bpy.data.materials.new(mname)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get('Principled BSDF')
    bsdf.inputs['Roughness'].default_value = 0.8
    path = os.path.join(TEX_DIR or '', name + '.png')
    if os.path.exists(path):
        img = bpy.data.images.load(path, check_existing=True)
        tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = img
        nt.links.new(tn.outputs['Color'], bsdf.inputs['Base Color'])
    else:
        print('WARNING texture missing (run textures.py first):', path)
        bsdf.inputs['Base Color'].default_value = (1, 0, 1, 1)
    return mname


def picture(kb, x0, x1, z0, z1, y, tex, out=(0, 1, 0)):
    """A textured quad in the x/z plane at y, facing +Y (or -Y with out=(0,-1,0)), UV 0..1 with the image upright and
    NOT mirrored for a viewer in front of it (a viewer of a +Y face has +x on their LEFT, so u runs from x1 to x0)."""
    m = tex_mat(tex)
    if out[1] >= 0:
        pts = [(x1, y, z0), (x0, y, z0), (x0, y, z1), (x1, y, z1)]
    else:
        pts = [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)]
    return kb.face(pts, m, (1, 1, 1, 1), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)], out=out)


def picture_top(kb, x0, x1, y0, y1, z, tex):
    """A textured quad lying flat at height z facing up (quilt tops, rugs, mats, trays), read upright by someone standing
    in front of the item (at +Y looking down): the image's top edge is at the back (y0) and it is not mirrored."""
    m = tex_mat(tex)
    pts = [(x1, y1, z), (x0, y1, z), (x0, y0, z), (x1, y0, z)]
    return kb.face(pts, m, (1, 1, 1, 1), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)], out=(0, 0, 1))


def tex_box(kb, c, s, tex, top=True, sides=True, uv_scale=None):
    """A box whose visible faces carry a texture (a quilt draped over a mattress, a fabric bolt).  Each face maps the
    whole texture unless uv_scale=(u per metre, v per metre) tiles it."""
    m = tex_mat(tex)
    cx, cy, cz = c; sx, sy, sz = s[0] / 2, s[1] / 2, s[2] / 2
    def uv(p, ax):
        if uv_scale is None:
            return None
        a, b = {'x': (p[1], p[2]), 'y': (p[0], p[2]), 'z': (p[0], p[1])}[ax]
        return (a * uv_scale[0], b * uv_scale[1])
    faces = []
    if top:
        faces.append(([(cx - sx, cy - sy, cz + sz), (cx + sx, cy - sy, cz + sz), (cx + sx, cy + sy, cz + sz), (cx - sx, cy + sy, cz + sz)], (0, 0, 1), 'z'))
    if sides:
        faces += [([(cx - sx, cy - sy, cz - sz), (cx + sx, cy - sy, cz - sz), (cx + sx, cy - sy, cz + sz), (cx - sx, cy - sy, cz + sz)], (0, -1, 0), 'y'),
                  ([(cx + sx, cy + sy, cz - sz), (cx - sx, cy + sy, cz - sz), (cx - sx, cy + sy, cz + sz), (cx + sx, cy + sy, cz + sz)], (0, 1, 0), 'y'),
                  ([(cx - sx, cy + sy, cz - sz), (cx - sx, cy - sy, cz - sz), (cx - sx, cy - sy, cz + sz), (cx - sx, cy + sy, cz + sz)], (-1, 0, 0), 'x'),
                  ([(cx + sx, cy - sy, cz - sz), (cx + sx, cy + sy, cz - sz), (cx + sx, cy + sy, cz + sz), (cx + sx, cy - sy, cz + sz)], (1, 0, 0), 'x')]
    for pts, n, ax in faces:
        uvs = [uv(p, ax) for p in pts] if uv_scale else [(0, 0), (1, 0), (1, 1), (0, 1)]
        kb.face(pts, m, (1, 1, 1, 1), uvs=uvs, out=n)


# ------------------------------------------------------------------ shapes
def put(kb, bm, mat, colr, smooth=True, colfn=None, matrix=None):
    """Merge a temporary bmesh into kb (honours kb.at() transforms)."""
    for f in bm.faces:
        f.smooth = smooth
    kb.merge(bm, mat, colr, matrix, smooth=smooth, colfn=colfn)


def lathe(kb, profile, mat, colr, segs=20, c=(0, 0, 0), smooth=True, colfn=None, phase=0.0):
    """Surface of revolution round the vertical axis at c.  profile = [(z, radius), ...] from bottom to top; a radius
    of 0 closes the end.  Vases, pots, lamp bases, bowls, fountains, knobs, legs."""
    bm, _ = toylib.lathe([(z, r) for z, r in profile], segs=segs, axis='Z', phase=phase)
    put(kb, bm, mat, colr, smooth, colfn, T(c))


def tube(kb, pts, r, mat, colr, sides=8, caps=True, smooth=True):
    """A round tube through a polyline (bent rods, chains, frames, rattan loops, cabriole legs, handles)."""
    if len(pts) < 2:
        return
    bm = toylib.sweep(pts, r, sides=sides, caps=caps)
    put(kb, bm, mat, colr, smooth)


def arc_pts(c, r, a0, a1, n=12, plane='xz'):
    """Points along a circular arc (angles in radians, 0 = +x).  plane 'xz' (standing, facing Y), 'xy' (flat) or 'yz'."""
    out = []
    for k in range(n + 1):
        a = a0 + (a1 - a0) * k / n
        u, v = math.cos(a) * (r[0] if isinstance(r, (tuple, list)) else r), math.sin(a) * (r[1] if isinstance(r, (tuple, list)) else r)
        if plane == 'xz':
            out.append((c[0] + u, c[1], c[2] + v))
        elif plane == 'xy':
            out.append((c[0] + u, c[1] + v, c[2]))
        else:
            out.append((c[0], c[1] + u, c[2] + v))
    return out


def ring(kb, c, r, rr, mat, colr, n=24, plane='xy', sides=8):
    """A closed hoop (torus-like tube) of radius r, tube radius rr."""
    pts = arc_pts(c, r, 0, 2 * math.pi, n, plane)
    tube(kb, pts, rr, mat, colr, sides=sides, caps=False)


def torus(kb, c, R, r, mat, colr, nu=24, nv=10, plane='xy'):
    """A real torus (smooth), lying flat (plane 'xy') or standing facing Y ('xz')."""
    def P(u, v):
        x = (R + r * math.cos(v)) * math.cos(u); y = (R + r * math.cos(v)) * math.sin(u); z = r * math.sin(v)
        if plane == 'xz':
            x, y, z = x, z, y
        return (c[0] + x, c[1] + y, c[2] + z)
    bm = bmesh.new()
    vs = [[bm.verts.new(P(2 * math.pi * i / nu, 2 * math.pi * j / nv)) for j in range(nv)] for i in range(nu)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new([vs[i][j], vs[(i + 1) % nu][j], vs[(i + 1) % nu][(j + 1) % nv], vs[i][(j + 1) % nv]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, True)


def soft(kb, c, half, mat, colr, n1=3.0, n2=3.0, deform=None):
    """A soft superellipsoid 'pillow' (cushions, mattresses, seat pads, puffy armrests).  half = half-size (x, y, z);
    lower n = rounder (2 = ellipsoid, 4-6 = boxy with soft edges)."""
    bm, _ = toylib.rbox(half, n1=n1, n2=n2, center=c, deform=deform)
    put(kb, bm, mat, colr, True)


def cushion(kb, c, w, h, d, mat, colr, tilt=0.0, puff=0.6):
    """A plump throw cushion standing up (w across x, h tall, d thick), leaning back by tilt (radians).  Its corners
    are pinched like a real pillow."""
    def deform(p):
        x, y, z = p
        ex, ez = abs(x) / (w / 2), abs(z) / (h / 2)
        k = 1 - puff * 0.55 * (1 - (1 - ex) * (1 - ez)) ** 1.5      # thinner towards the edges and corners
        return (x * (1 - 0.08 * ez * ez), y * max(0.25, k), z * (1 - 0.08 * ex * ex))
    with kb.at(T(c) @ Rx(-tilt)):
        soft(kb, (0, 0, 0), (w / 2, d / 2, h / 2), mat, colr, 2.6, 2.6, deform)


def tufts(kb, x0, x1, z0, z1, y, rows, cols, mat, colr, r=0.012, plane='xz', stagger=True):
    """Button tufting: little studs on a padded face (plane 'xz' faces +Y at y; 'xy' lies on top at height y)."""
    for i in range(rows):
        for j in range(cols):
            fx = (j + (0.5 if stagger and i % 2 else 0.0) + 0.5) / (cols + (0.5 if stagger else 0.0))
            fz = (i + 0.5) / rows
            u = x0 + (x1 - x0) * fx; v = z0 + (z1 - z0) * fz
            p = (u, y, v) if plane == 'xz' else (u, v, y)
            kb.sphere(p, r, mat, colr, subdiv=1)


def leg_cabriole(kb, x, y, h, r, mat, colr, out=(1, 1), sides=8):
    """A curved cabriole leg from the floor (with a little foot) up to height h, bowing outwards (out = sign x, y)."""
    pts = []
    for k in range(9):
        t = k / 8
        bow = math.sin(t * math.pi) * 0.22 - 0.1 * (1 - t) ** 3
        pts.append((x + out[0] * r * bow * 3, y + out[1] * r * bow * 3, h * t))
    bm = toylib.sweep(pts, r, sides=sides)
    # thicker knee, slim ankle
    for v in bm.verts:
        t = v.co.z / max(h, 1e-4)
        k = 0.75 + 0.45 * t
        cx = x + out[0] * r * (math.sin(t * math.pi) * 0.22 - 0.1 * (1 - t) ** 3) * 3
        cy = y + out[1] * r * (math.sin(t * math.pi) * 0.22 - 0.1 * (1 - t) ** 3) * 3
        v.co.x = cx + (v.co.x - cx) * k; v.co.y = cy + (v.co.y - cy) * k
    put(kb, bm, mat, colr, True)
    kb.sphere((x + out[0] * r * 0.3, y + out[1] * r * 0.3, r * 0.8), r * 1.15, mat, colr, subdiv=2, scale=(1, 1, 0.7))


def flower(kb, c, r, petal_col, centre_col=GOLD, petals=5, mat='M_Paint', normal=(0, 0, 1), cup=0.25):
    """A simple cozy flower: a ring of round petals and a centre bead, facing `normal`."""
    m = toylib.look_matrix(normal, c)
    with kb.at(m):
        for k in range(petals):
            a = 2 * math.pi * k / petals
            kb.sphere((math.cos(a) * r * 0.55, math.sin(a) * r * 0.55, r * cup * 0.4), r * 0.48, mat, petal_col, subdiv=1, scale=(1, 1, 0.45))
        kb.sphere((0, 0, r * 0.25), r * 0.32, mat, centre_col, subdiv=1, scale=(1, 1, 0.7))


def leaf(kb, base, direction, length, width, colr, mat='M_LeafBlob', curl=0.25, up=(0, 0, 1)):
    """A single leaf blade (two-sided, slightly folded) from base along direction."""
    d = Vector(direction).normalized()
    side = d.cross(Vector(up))
    if side.length < 1e-3:
        side = d.cross(Vector((1, 0, 0)))
    side.normalize()
    nrm = side.cross(d).normalized()
    b = Vector(base)
    n = 6
    left, right, mid = [], [], []
    for k in range(n + 1):
        t = k / n
        w = width * math.sin(math.pi * min(1, t * 1.05)) * 0.5
        droop = -nrm * (curl * length * t * t)
        p = b + d * (length * t) + droop
        mid.append(p + nrm * (width * 0.08 * math.sin(math.pi * t)))
        left.append(p - side * w)
        right.append(p + side * w)
    for k in range(n):
        for (a0, a1) in ((left, mid), (mid, right)):
            pts = [a0[k], a0[k + 1], a1[k + 1], a1[k]]
            f = kb.face([tuple(p) for p in pts], mat, colr, smooth=True)
            f2 = kb.face([tuple(p) for p in reversed(pts)], mat, shade(colr, -0.12), smooth=True)


def foliage_ball(kb, c, r, colr, rng, count=18, leaf_r=None, mat='M_LeafBlob', squash=1.0):
    """A bushy ball made of overlapping leaf blobs (topiary, shrubs, tree canopies, hydrangea heads)."""
    leaf_r = leaf_r or r * 0.42
    kb.sphere(c, r * 0.82, mat, shade(colr, -0.15), subdiv=2, scale=(1, 1, squash))
    for k in range(count):
        z = rng.uniform(-0.7, 1.0); a = rng.uniform(0, 2 * math.pi); rr = math.sqrt(max(0, 1 - z * z))
        p = (c[0] + math.cos(a) * rr * r * 0.85, c[1] + math.sin(a) * rr * r * 0.85, c[2] + z * r * 0.85 * squash)
        kb.sphere(p, leaf_r * rng.uniform(0.8, 1.15), mat, shade(colr, rng.uniform(-0.08, 0.1)), subdiv=1, jitter=0.08, rng=rng)


def bulb(kb, c, r, colr=GLOW):
    """A glowing bulb / light (night-lit in homes)."""
    kb.sphere(c, r, 'M_LampGlow', colr, subdiv=2)


def knit_throw(kb, pts_top, width, thick, colr, mat='M_Upholstery', ribs=7, fringe=True):
    """A chunky knit throw draped along a polyline of its centre line (pts_top, from where it hangs to its end),
    width across x.  Ribs run along its length; an optional tassel fringe at the end."""
    pts = [Vector(p) for p in pts_top]
    for i in range(ribs):
        off = (i - (ribs - 1) / 2) * width / ribs
        line = [p + Vector((off, 0, 0)) for p in pts]
        tube(kb, [tuple(p) for p in line], thick * 0.6, mat, shade(colr, (-0.06 if i % 2 else 0.03)), sides=6)
    if fringe:
        end = pts[-1]; d = (pts[-1] - pts[-2]).normalized()
        for i in range(ribs * 2):
            off = (i - (ribs * 2 - 1) / 2) * width / (ribs * 2)
            a = end + Vector((off, 0, 0)); b = a + d * thick * 4
            kb.rod(tuple(a), tuple(b), thick * 0.18, mat, shade(colr, -0.04), n=4)


def books(kb, x0, y, z, count, rng, h=(0.2, 0.26), d=0.16, cols=None, lean_last=False):
    """A row of books standing on a shelf from x0 to the right (spines face +Y)."""
    cols = cols or ['#C0504D', '#4F81BD', '#9BBB59', '#F2C14E', '#8064A2', '#4BACC6', '#F79646', '#E8D5B5']
    x = x0
    for k in range(count):
        w = rng.uniform(0.025, 0.045); hh = rng.uniform(*h)
        kb.rbox((x + w / 2, y, z + hh / 2), (w, d, hh), 'M_Paper', hexc(rng.choice(cols)), r=0.004, segs=1)
        x += w + 0.002
    return x


def drawer_pull(kb, x, y, z, w, mat='M_Metal', colr=GOLD, r=0.008):
    """A bar handle on a +Y facing front."""
    kb.rod((x - w / 2, y + 0.02, z), (x + w / 2, y + 0.02, z), r, mat, colr, n=6)
    kb.rod((x - w / 2, y, z), (x - w / 2, y + 0.02, z), r * 0.8, mat, colr, n=6)
    kb.rod((x + w / 2, y, z), (x + w / 2, y + 0.02, z), r * 0.8, mat, colr, n=6)


def panel_door(kb, x, y, z, w, h, colr, mat='M_Paint', inset=0.035, depth=0.012, r=0.012):
    """A raised-panel door / drawer front on the +Y face at y (bottom-left x - w/2, z)."""
    kb.rbox((x, y + depth / 2, z + h / 2), (w, depth, h), mat, colr, r=r, segs=2)
    kb.rbox((x, y + depth + 0.004, z + h / 2), (w - inset * 2, 0.008, h - inset * 2), mat, shade(colr, -0.04), r=r * 0.8, segs=2)
