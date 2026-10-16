"""toylib: soft 'vinyl toy' shape helpers for the vehicles & boats generators (v0.7 storybook pass).

Everything here builds temporary bmeshes that are then merged into a cozylib.MB with `put()`
(per-face material + vertex colour, optional AO in the alpha channel, optional hard edges).

  rbox()    superellipsoid "squircle box" over a non-uniform cube lattice; faces remember their
            lattice parameters so windows / panels can be picked out as clean rectangles.
  lathe()   surface of revolution (tyres, hubcaps, bezels, lenses, pots, rolled mats).
  sweep()   round tube along a polyline with capped ends (rails, arch lips, straps).
  capsule() short tube between two points.
  boolean() exact boolean through a throw-away Blender object (wheel arches).
  Surface   BVH ray-caster to stick details onto curved bodies.
"""
import math
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from cozylib import MB, hexc, shade, material, box_uv


def lattice(*inner, sym=True):
    vals = {-1.0, 1.0}
    for v in inner:
        vals.add(round(v, 5))
        if sym:
            vals.add(round(-v, 5))
    return sorted(vals)


def smooth01(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------ superellipsoid box
def rbox(half, n1=4.0, n2=4.0, xs=None, ys=None, zs=None, center=(0, 0, 0), deform=None):
    """Closed superellipsoid |(x,y)|_n1 , z |_n2 = 1 scaled by half.  Returns (bm, params)
    where params[face] = (side, (cx, cy, cz)) in cube-lattice space ([-1,1]^3)."""
    xs = xs or lattice(0.4, 0.8)
    ys = ys or lattice(0.4, 0.8)
    zs = zs or lattice(0.4, 0.8)
    a, b, c = half
    bm = bmesh.new()
    vid = {}
    ctr = Vector(center)

    def V(i, j, k):
        key = (i, j, k)
        v = vid.get(key)
        if v is not None:
            return v
        cx, cy, cz = xs[i], ys[j], zs[k]
        h = (abs(cx) ** n1 + abs(cy) ** n1) ** (1.0 / n1)
        f = (h ** n2 + abs(cz) ** n2) ** (1.0 / n2)
        p = Vector((cx / f * a, cy / f * b, cz / f * c))
        if deform:
            p = Vector(deform(p))
        v = bm.verts.new(p + ctr)
        vid[key] = v
        return v

    params = {}
    nx, ny, nz = len(xs), len(ys), len(zs)

    def add(vs, side, pc):
        try:
            f = bm.faces.new(vs)
        except ValueError:
            return
        params[f] = (side, pc)

    for i in (0, nx - 1):
        for j in range(ny - 1):
            for k in range(nz - 1):
                add([V(i, j, k), V(i, j + 1, k), V(i, j + 1, k + 1), V(i, j, k + 1)], '+x' if i else '-x',
                    (xs[i], (ys[j] + ys[j + 1]) / 2, (zs[k] + zs[k + 1]) / 2))
    for j in (0, ny - 1):
        for i in range(nx - 1):
            for k in range(nz - 1):
                add([V(i, j, k), V(i + 1, j, k), V(i + 1, j, k + 1), V(i, j, k + 1)], '+y' if j else '-y',
                    ((xs[i] + xs[i + 1]) / 2, ys[j], (zs[k] + zs[k + 1]) / 2))
    for k in (0, nz - 1):
        for i in range(nx - 1):
            for j in range(ny - 1):
                add([V(i, j, k), V(i + 1, j, k), V(i + 1, j + 1, k), V(i, j + 1, k)], '+z' if k else '-z',
                    ((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2, zs[k]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, params


# ------------------------------------------------------------------ lathe
def _axis_point(axis, a, u, v):
    if axis == 'X':
        return Vector((a, u, v))
    if axis == 'Y':
        return Vector((v, a, u))
    return Vector((u, v, a))


def lathe(profile, segs=16, axis='X', closed=False, phase=0.0):
    """profile: [(axial, radius), ...]; radius 0 makes a pole.  Returns (bm, info[face]=(band, seg))."""
    bm = bmesh.new()
    rings = []
    for a, r in profile:
        if r < 1e-6:
            rings.append([bm.verts.new(_axis_point(axis, a, 0, 0))])
        else:
            rings.append([bm.verts.new(_axis_point(axis, a, r * math.cos(2 * math.pi * k / segs + phase), r * math.sin(2 * math.pi * k / segs + phase))) for k in range(segs)])
    pairs = [(i, i + 1) for i in range(len(rings) - 1)]
    if closed:
        pairs.append((len(rings) - 1, 0))
    info = {}
    for band, (i0, i1) in enumerate(pairs):
        r0, r1 = rings[i0], rings[i1]
        if len(r0) == 1 and len(r1) == 1:
            continue
        for k in range(segs):
            k2 = (k + 1) % segs
            if len(r0) == 1:
                vs = [r0[0], r1[k2], r1[k]]
            elif len(r1) == 1:
                vs = [r0[k], r0[k2], r1[0]]
            else:
                vs = [r0[k], r0[k2], r1[k2], r1[k]]
            try:
                f = bm.faces.new(vs)
            except ValueError:
                continue
            info[f] = (band, k)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm, info


def xform(bm, m):
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return bm


def T(x, y=None, z=None):
    if y is None:
        return Matrix.Translation(Vector(x))
    return Matrix.Translation(Vector((x, y, z)))


def R(angle, axis):
    return Matrix.Rotation(angle, 4, axis)


def S(x, y, z):
    return Matrix.Diagonal((x, y, z, 1))


def look_matrix(direction, origin):
    """Matrix that maps local +Z to `direction`, placed at origin."""
    q = Vector(direction).normalized().to_track_quat('Z', 'Y')
    return Matrix.Translation(Vector(origin)) @ q.to_matrix().to_4x4()


# ------------------------------------------------------------------ tubes
def sweep(points, r, sides=6, caps=True):
    """Round tube through points with rounded-ish (pole) caps."""
    pts = [Vector(p) for p in points]
    bm = bmesh.new()
    rings = []
    up_ref = Vector((0, 0, 1))
    prev_u = None
    for i, p in enumerate(pts):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == len(pts) - 1:
            t = pts[-1] - pts[-2]
        else:
            t = (pts[i + 1] - pts[i]).normalized() + (pts[i] - pts[i - 1]).normalized()
        t.normalize()
        if prev_u is None:
            ref = up_ref if abs(t.dot(up_ref)) < 0.9 else Vector((1, 0, 0))
            u = t.cross(ref).normalized()
        else:
            u = (prev_u - t * prev_u.dot(t)).normalized()
        prev_u = u
        w = t.cross(u).normalized()
        rings.append([bm.verts.new(p + (u * math.cos(2 * math.pi * k / sides) + w * math.sin(2 * math.pi * k / sides)) * r) for k in range(sides)])
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for k in range(sides):
            k2 = (k + 1) % sides
            bm.faces.new([r0[k], r0[k2], r1[k2], r1[k]])
    if caps:
        for ring, p, d in ((rings[0], pts[0], (pts[0] - pts[1]).normalized()), (rings[-1], pts[-1], (pts[-1] - pts[-2]).normalized())):
            tip = bm.verts.new(p + d * r * 0.6)
            for k in range(sides):
                bm.faces.new([ring[k], ring[(k + 1) % sides], tip])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def capsule(p0, p1, r, sides=6):
    return sweep([p0, p1], r, sides)


def disc(center, normal, r, segs=12, thick=0.02, bulge=0.0):
    """A short rounded puck facing `normal`."""
    prof = [(-thick, 0), (-thick, r * 0.9), (-thick * 0.4, r), (thick * 0.3, r * 0.92), (thick + bulge, 0)]
    bm, _ = lathe(prof, segs=segs, axis='Z')
    return xform(bm, look_matrix(normal, center))


# ------------------------------------------------------------------ merge into MB
def put(mb, bm, style, smooth=True, ao=None, sharp_deg=None, sharp_edges=None):
    """style: (mat, colour) or fn(face) -> (mat, colour); colour may be fn(co) -> rgb."""
    bm.normal_update()
    es = set(sharp_edges or [])
    if sharp_deg is not None:
        lim = math.radians(sharp_deg)
        for e in bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0) > lim:
                es.add(e)
    styles = {}
    for f in bm.faces:
        styles[f] = style(f) if callable(style) else style
    if es:
        bmesh.ops.split_edges(bm, edges=[e for e in es if e.is_valid])
    bm.normal_update()
    vmap = {v: mb.bm.verts.new(v.co) for v in bm.verts}
    for f in bm.faces:
        st = styles.get(f)
        if st is None:
            st = style(f) if callable(style) else style
        if st is None:
            continue
        m, c = st
        try:
            nf = mb.bm.faces.new([vmap[v] for v in f.verts])
        except ValueError:
            continue
        nf.material_index = mb.mi(m)
        nf.smooth = smooth
        for l, ol in zip(nf.loops, f.loops):
            co = ol.vert.co
            cc = c(co) if callable(c) else c
            a = ao(co) if ao else 1.0
            l[mb.col] = (cc[0], cc[1], cc[2], a)
            l[mb.uv].uv = box_uv(co, f.normal)
    bm.free()


# ------------------------------------------------------------------ booleans
def boolean(bm, cutters, op='DIFFERENCE'):
    me = bpy.data.meshes.new('_bool_tmp')
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new('_bool_tmp', me)
    bpy.context.scene.collection.objects.link(ob)
    cobs = []
    for c in cutters:
        cm = bpy.data.meshes.new('_cut')
        c.to_mesh(cm)
        c.free()
        co = bpy.data.objects.new('_cut', cm)
        bpy.context.scene.collection.objects.link(co)
        cobs.append(co)
        mod = ob.modifiers.new('b', 'BOOLEAN')
        mod.operation = op
        mod.object = co
        mod.solver = 'EXACT'
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    nm = bpy.data.meshes.new_from_object(ev)
    out = bmesh.new()
    out.from_mesh(nm)
    for o in cobs + [ob]:
        d = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.meshes.remove(d)
    bpy.data.meshes.remove(nm)
    return out


def cylinder_x(x0, x1, y, z, r, segs=24):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=abs(x1 - x0))
    return xform(bm, T((x0 + x1) / 2, y, z) @ R(math.pi / 2, 'Y'))


# ------------------------------------------------------------------ surface sticking
class Surface:
    def __init__(self, bm):
        bm.normal_update()
        self.tree = BVHTree.FromBMesh(bm)

    def hit(self, origin, direction):
        loc, nrm, idx, dist = self.tree.ray_cast(Vector(origin), Vector(direction).normalized())
        return (loc, nrm) if loc is not None else (None, None)

    def side_x(self, sx, y, z, default):
        loc, n = self.hit((sx * 5, y, z), (-sx, 0, 0))
        return (loc.x if loc else default), n

    def front_y(self, sy, x, z, default):
        loc, n = self.hit((x, sy * 8, z), (0, -sy, 0))
        return (loc.y if loc else default), n

    def top_z(self, x, y, default):
        loc, n = self.hit((x, y, 8), (0, 0, -1))
        return (loc.z if loc else default), n


# ------------------------------------------------------------------ counting
def tri_count(obj):
    me = obj.data
    return sum(len(p.vertices) - 2 for p in me.polygons)


def tris_recursive(obj):
    return tri_count(obj) + sum(tri_count(c) for c in obj.children_recursive if c.type == 'MESH')
