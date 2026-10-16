"""Chibi clay-toy townsfolk (v0.7 "Storybook" pass, after Reports/Sidney/reference/ref2.png).

Big round mochi heads (~40% of the height), huge glossy brown eyes with catch-lights, rosy
blush, a button nose and a small smile; chunky sculpted hair made of fat rounded locks; stubby
rounded limbs, mitten hands and chunky shoes; outfits built from soft bevelled panels that
wrap the body (aprons with pockets and prints, overalls with straps and buttons, vests,
cardigans, jackets, sailor collars, neckerchiefs, caps, beanies, straw hats, satchels...).
Vertex colours carry the paint *and* a baked ambient-occlusion pass, so the toon shader in
Unity still reads as soft clay.

The skeleton is the Unity Humanoid one (same bone names and hierarchy as before) so the
Quaternius animation library retargets onto every character.  Modelled directly in final
space: Blender Z up, metres, facing +Y, the character's left is -X, feet on z=0.

    python make_characters.py -- <out dir> [ids...]
Output: <out>/Assets/Sidney/Characters/<id>.fbx + characters.json."""
import sys, os, math, random, json
sys.path.insert(0, os.path.dirname(__file__))
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from cozylib import hexc, shade, hue_shift, reset, clear_scene, material

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
CHARS = OUT + '/Assets/Sidney/Characters/'
PROJECT_CHARS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Assets', 'Sidney', 'Characters')
TAU = math.tau
WHITE = (1.0, 1.0, 1.0, 1.0)

# ---------------------------------------------------------------- skeleton (final space)
ARM_Z = 0.73
SH_X, EL_X, WR_X, HA_X = 0.145, 0.275, 0.40, 0.48
LEG_X, HIP_Z, KNEE_Z, ANK_Z = 0.085, 0.45, 0.265, 0.085
BONES = [
    ('Hips', None, (0, 0, 0.46), (0, 0, 0.52)),
    ('Spine', 'Hips', (0, 0, 0.52), (0, 0, 0.60)),
    ('Chest', 'Spine', (0, 0, 0.60), (0, 0, 0.68)),
    ('UpperChest', 'Chest', (0, 0, 0.68), (0, 0, 0.76)),
    ('Neck', 'UpperChest', (0, 0, 0.77), (0, 0.004, 0.83)),
    ('Head', 'Neck', (0, 0.004, 0.83), (0, 0.004, 1.30)),
]
for _s, _side in ((-1, 'Left'), (1, 'Right')):
    BONES += [
        (_side + 'Shoulder', 'UpperChest', (_s * 0.03, 0, ARM_Z), (_s * 0.135, 0, ARM_Z)),
        (_side + 'UpperArm', _side + 'Shoulder', (_s * SH_X, 0, ARM_Z), (_s * EL_X, 0, ARM_Z)),
        (_side + 'LowerArm', _side + 'UpperArm', (_s * EL_X, 0, ARM_Z), (_s * WR_X, 0, ARM_Z)),
        (_side + 'Hand', _side + 'LowerArm', (_s * WR_X, 0, ARM_Z), (_s * HA_X, 0, ARM_Z)),
    ]
for _s, _side in ((-1, 'Left'), (1, 'Right')):
    BONES += [
        (_side + 'UpperLeg', 'Hips', (_s * LEG_X, 0, HIP_Z), (_s * LEG_X, 0, KNEE_Z)),
        (_side + 'LowerLeg', _side + 'UpperLeg', (_s * LEG_X, 0, KNEE_Z), (_s * LEG_X, 0, ANK_Z)),
        (_side + 'Foot', _side + 'LowerLeg', (_s * LEG_X, 0, ANK_Z), (_s * LEG_X, 0.09, 0.025)),
        (_side + 'Toes', _side + 'Foot', (_s * LEG_X, 0.09, 0.025), (_s * LEG_X, 0.15, 0.02)),
    ]
BONE_NAMES = [b[0] for b in BONES]

# v0.10: every character is exported through one Catmull-Clark subdivision level (rounder silhouettes, no
# faceted hair locks or hat brims under the toon ramp).  Townsfolk also carry the plain mesh as <name>_LOD1,
# which the game swaps in at a distance so a busy street costs no more than before.
SMOOTH_LEVELS = 1
MAKE_LOD = False

HEAD_C = Vector((0.0, 0.01, 1.075))
HEAD_R = 0.29
EYE_Z, EYE_X = 1.03, 0.106


# ---------------------------------------------------------------- small maths
def clamp(x, a=0.0, b=1.0):
    return a if x < a else (b if x > b else x)


def sstep(e0, e1, x):
    if e0 == e1: return 1.0 if x >= e1 else 0.0
    t = clamp((x - e0) / (e1 - e0)); return t * t * (3 - 2 * t)


def lerp(a, b, t): return a + (b - a) * t


def mixc(c1, c2, t):
    return (c1[0] + (c2[0] - c1[0]) * t, c1[1] + (c2[1] - c1[1]) * t, c1[2] + (c2[2] - c1[2]) * t, 1.0)


def wrapa(a): return math.atan2(math.sin(a), math.cos(a))


def C(h): return hexc(h) if isinstance(h, str) else h


def bez(pts, t):
    pts = [Vector(p) for p in pts]
    while len(pts) > 1:
        pts = [a.lerp(b, t) for a, b in zip(pts[:-1], pts[1:])]
    return pts[0]


def catmull(p0, p1, p2, p3, t):
    t2, t3 = t * t, t * t * t
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)


def smooth_profile(ctrl, n_per=2):
    P = [Vector(p) for p in ctrl]; out = []
    for i in range(len(P) - 1):
        p0 = P[i - 1] if i > 0 else P[i]; p3 = P[i + 2] if i + 2 < len(P) else P[i + 1]
        for k in range(n_per):
            out.append(catmull(p0, P[i], P[i + 1], p3, k / n_per))
    out.append(P[-1])
    return [(p.x, max(0.0, p.y)) for p in out]


def facing_z(n):
    """Rotation taking local +Z onto n."""
    return Vector(n).to_track_quat('Z', 'Y').to_matrix().to_4x4()


def facing_y(n):
    """Rotation taking local +Y onto n, local Z kept as close to world up as possible."""
    return Vector(n).to_track_quat('Y', 'Z').to_matrix().to_4x4()


def reg(a, f, s, b):
    """Blend a value around the head: f at the front, s at the sides, b at the back."""
    x = abs(wrapa(a)); wf = sstep(1.25, 0.35, x); wb = sstep(1.85, 2.75, x)
    return s + (f - s) * wf + (b - s) * wb


# ---------------------------------------------------------------- mesh building
def grid_bm(rows, closed_u=True, closed_v=False, weld=1e-7):
    t = bmesh.new()
    vr = [[t.verts.new(p) for p in row] for row in rows]
    n, m = len(rows[0]), len(rows)
    for i in range(m if closed_v else m - 1):
        i2 = (i + 1) % m
        for k in range(n if closed_u else n - 1):
            k2 = (k + 1) % n
            try: t.faces.new([vr[i][k], vr[i][k2], vr[i2][k2], vr[i2][k]])
            except ValueError: pass
    if weld: bmesh.ops.remove_doubles(t, verts=t.verts, dist=weld)
    return t


def lathe_bm(prof, segs, sx=1.0, sy=1.0):
    rows = [[Vector((sx * r * math.sin(TAU * k / segs), sy * r * math.cos(TAU * k / segs), z)) for k in range(segs)] for z, r in prof]
    return grid_bm(rows)


def orient_out(t, axis_fn):
    """Flip faces of an open surface so they point away from axis_fn(face centre)."""
    t.normal_update()
    bad = [f for f in t.faces if f.normal.dot(f.calc_center_median() - axis_fn(f.calc_center_median())) < 0]
    if bad: bmesh.ops.reverse_faces(t, faces=bad)


class Body:
    """Accumulates parts: geometry + material + vertex colour + per-vertex bone weights."""

    def __init__(self):
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.color.new('Col')
        self.uv = self.bm.loops.layers.uv.new('UVMap')
        self.dl = self.bm.verts.layers.deform.verify()
        self.mats = []

    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)

    def add(self, tmp, mat, color, weights, matrix=None, smooth=True, colfn=None, matfn=None, vcols=None):
        """weights: bone name or fn(co)->{bone: w}; colfn(co, normal)->rgba; matfn(face centre)->(mat, color, colfn) or None;
        vcols: {tmp vert: rgba}."""
        if matrix is not None: bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        tmp.normal_update()
        vm = {}
        for v in tmp.verts:
            nv = self.bm.verts.new(v.co); vm[v] = nv
            w = weights(v.co) if callable(weights) else {weights: 1.0}
            w = {b: x for b, x in w.items() if x > 1e-4}
            tot = sum(w.values())
            for b, x in w.items(): nv[self.dl][BONE_NAMES.index(b)] = x / tot
        for f in tmp.faces:
            try: nf = self.bm.faces.new([vm[v] for v in f.verts])
            except ValueError: continue
            m, c0, cf = mat, color, colfn
            if matfn:
                r = matfn(f.calc_center_median())
                if r: m, c0, cf = r
            nf.material_index = self.mi(m); nf.smooth = smooth
            for l, ol in zip(nf.loops, f.loops):
                if vcols is not None and ol.vert in vcols: c = vcols[ol.vert]
                elif cf: c = cf(ol.vert.co, ol.vert.normal)
                else: c = c0
                l[self.col] = c if len(c) == 4 else (*c, 1)
                l[self.uv].uv = (ol.vert.co.x * 2, ol.vert.co.z * 2)
        tmp.free()

    # ---------------------------------------------------------- primitives
    def blob(self, c, r, mat, color, weights, scale=(1, 1, 1), segs=10, rings=7, rot=None, colfn=None):
        prof = [(r * math.cos(math.pi * i / rings), r * math.sin(math.pi * i / rings)) for i in range(rings + 1)]
        prof[0] = (r, 0.0); prof[-1] = (-r, 0.0)
        t = lathe_bm(prof, segs)
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        m = Matrix.Translation(Vector(c)) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((*scale, 1))
        self.add(t, mat, color, weights, m, colfn=colfn)

    def capsule(self, a, b, r0, r1, mat, color, weights, segs=10, rings=2, mid=3, flat=1.0, colfn=None):
        a, b = Vector(a), Vector(b); d = b - a; L = d.length
        prof = []
        for i in range(rings + 1):
            th = math.pi / 2 * (1 - i / rings); prof.append((-math.sin(th) * r0, math.cos(th) * r0))
        for i in range(1, mid):
            s = i / mid; prof.append((L * s, r0 + (r1 - r0) * s))
        for i in range(rings + 1):
            th = math.pi / 2 * i / rings; prof.append((L + math.sin(th) * r1, math.cos(th) * r1))
        prof[0] = (-r0, 0.0); prof[-1] = (L + r1, 0.0)
        t = lathe_bm(prof, segs, sy=flat)
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        q = d.normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
        self.add(t, mat, color, weights, Matrix.Translation(a) @ q, colfn=colfn)

    def rbox(self, c, s, mat, color, weights, bevel=0.03, rot=None, colfn=None, segs=2):
        t = bmesh.new(); bmesh.ops.create_cube(t, size=1.0); bmesh.ops.scale(t, vec=Vector(s), verts=t.verts)
        bmesh.ops.bevel(t, geom=list(t.edges), offset=min(bevel, min(s) * 0.49), segments=segs, profile=0.5, affect='EDGES', clamp_overlap=True)
        self.add(t, mat, color, weights, Matrix.Translation(Vector(c)) @ (rot or Matrix.Identity(4)), colfn=colfn)

    def ring(self, c, R, r, mat, color, weights, rot=None, segs=16, tsegs=6, sx=1.0, sy=1.0, colfn=None, a0=0.0, a1=TAU):
        closed = abs(a1 - a0 - TAU) < 1e-6
        n = segs if closed else segs + 1
        rows = []
        for k in range(n):
            a = a0 + (a1 - a0) * k / segs
            ctr = Vector((math.cos(a) * R * sx, math.sin(a) * R * sy, 0))
            nr = Vector((math.cos(a), math.sin(a), 0))
            rows.append([ctr + nr * math.cos(b) * r + Vector((0, 0, math.sin(b) * r)) for b in (TAU * j / tsegs for j in range(tsegs))])
        if not closed:          # round end caps
            for end, k in ((0, 0), (1, n - 1)):
                a = a0 if end == 0 else a1
                tng = Vector((-math.sin(a), math.cos(a), 0)) * (-1 if end == 0 else 1)
                cap = [Vector(rows[k][0]) * 0 + Vector((math.cos(a) * R * sx, math.sin(a) * R * sy, 0)) + tng * r * 0.8] * tsegs
                if end == 0: rows.insert(0, cap)
                else: rows.append(cap)
        t = grid_bm(rows, closed_u=True, closed_v=closed)
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self.add(t, mat, color, weights, Matrix.Translation(Vector(c)) @ (rot or Matrix.Identity(4)), colfn=colfn)

    def tube(self, P, N, wfn, mat, color, weights, thick=0.5, segs=8, colfn=None):
        """Sweep a flattened ellipse along polyline P; N[i] is the section's thin axis; wfn(t) half-width."""
        t_ = bmesh.new(); rows = []; n = len(P)
        for i in range(n):
            t = i / (n - 1)
            tan = (P[min(i + 1, n - 1)] - P[max(i - 1, 0)]).normalized()
            rad = Vector(N[i]) - tan * Vector(N[i]).dot(tan)
            if rad.length < 1e-6: rad = tan.orthogonal()
            rad.normalize(); side = tan.cross(rad).normalized()
            w = max(1e-4, wfn(t))
            rows.append([P[i] + side * math.cos(a) * w + rad * math.sin(a) * w * thick for a in (TAU * k / segs for k in range(segs))])
        vr = [[t_.verts.new(p) for p in r] for r in rows]
        for i in range(n - 1):
            for k in range(segs):
                k2 = (k + 1) % segs
                t_.faces.new([vr[i][k], vr[i][k2], vr[i + 1][k2], vr[i + 1][k]])
        d0 = (P[1] - P[0]).normalized(); d1 = (P[-1] - P[-2]).normalized()
        c0 = t_.verts.new(P[0] - d0 * wfn(0.0) * 0.35); c1 = t_.verts.new(P[-1] + d1 * max(1e-4, wfn(1.0)) * 0.6)
        for k in range(segs):
            k2 = (k + 1) % segs
            t_.faces.new([c0, vr[0][k2], vr[0][k]]); t_.faces.new([c1, vr[-1][k], vr[-1][k2]])
        bmesh.ops.recalc_face_normals(t_, faces=t_.faces)
        self.add(t_, mat, color, weights, colfn=colfn)

    def lock(self, pts, W, mat, color, weights='Head', thick=0.55, center=None, steps=7, segs=6, root=0.72, colfn=None, tipw=None, taper='round'):
        """A chunky clay lock: Bezier sweep, flat section (thin axis away from `center`), soft rounded tip."""
        center = Vector(center) if center is not None else HEAD_C
        ts = [(i / steps) ** 0.8 for i in range(steps + 1)]
        P = [bez(pts, t) for t in ts]
        L = sum((P[i + 1] - P[i]).length for i in range(steps)) or 1e-3
        tz = clamp((tipw or W) / L, 0.12, 0.5)
        N = [p - center for p in P]

        def wfn(t):
            t = ts[min(range(len(ts)), key=lambda i: abs(i / steps - t))]
            base = root + (1 - root) * sstep(0.0, 0.35, t)
            if taper == 'point':
                e = math.cos(math.pi / 2 * clamp((t - 0.42) / 0.58)) ** 0.85
                return W * base * (1 + 0.18 * math.sin(math.pi * min(1.0, t * 1.4))) * max(e, 0.05)
            e = 1.0 if t < 1 - tz else math.sqrt(max(0.0, 1 - ((t - (1 - tz)) / tz) ** 2)) ** 0.8
            return W * base * (1 + 0.1 * math.sin(math.pi * t)) * max(e, 0.06)
        self.tube(P, N, wfn, mat, color, weights, thick=thick, segs=segs, colfn=colfn)

    def sheet(self, fn, nu, nv, thick, mat, color, weights, closed_u=False, gap=0.002, puff=0.6, edge=0.22, colfn=None, uvcol=None, matfn=None):
        """A soft thick panel over a parametric surface fn(u,v)->(point, normal).  Edges are thinner, so
        the panel reads as a rounded, bevelled piece of clay.  uvcol(u,v)->rgba paints it in panel space."""
        O, I, UV = [], [], []
        nU = nu if closed_u else nu + 1
        for j in range(nv + 1):
            v = j / nv; ro, ri, ru = [], [], []
            for i in range(nU):
                u = i / nu
                p, n = fn(u, v)
                d = min(v, 1 - v) if closed_u else min(v, 1 - v, u, 1 - u)
                k = sstep(0.0, edge, d) if edge > 0 else 1.0
                ro.append(p + n * (gap + thick * (1 - puff + puff * k))); ri.append(p + n * gap); ru.append((u, v))
            O.append(ro); I.append(ri); UV.append(ru)
        t = bmesh.new()
        vo = [[t.verts.new(p) for p in r] for r in O]; vi = [[t.verts.new(p) for p in r] for r in I]
        vcols = None
        if uvcol:
            vcols = {}
            for j in range(nv + 1):
                for i in range(nU):
                    c = uvcol(*UV[j][i]); vcols[vo[j][i]] = c; vcols[vi[j][i]] = c

        def q(a, b, c, d):
            try: t.faces.new([a, b, c, d])
            except ValueError: pass
        span = range(nU) if closed_u else range(nU - 1)
        for j in range(nv):
            for i in span:
                i2 = (i + 1) % nU
                q(vo[j][i], vo[j][i2], vo[j + 1][i2], vo[j + 1][i]); q(vi[j][i], vi[j + 1][i], vi[j + 1][i2], vi[j][i2])
        for j in (0, nv):
            for i in span:
                i2 = (i + 1) % nU
                q(vo[j][i], vi[j][i], vi[j][i2], vo[j][i2])
        if not closed_u:
            for i in (0, nU - 1):
                for j in range(nv):
                    q(vo[j][i], vo[j + 1][i], vi[j + 1][i], vi[j][i])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self.add(t, mat, color, weights, colfn=colfn, vcols=vcols, matfn=matfn)

    def torus_arc(self, c, R, r, a0, a1, mat, color, weights, rot=None, segs=10, tsegs=6, sz=1.0):
        """A curved little tube in the local XZ plane (smiles, lid lines, handles)."""
        rows = []
        for i in range(segs + 1):
            a = a0 + (a1 - a0) * i / segs
            ctr = Vector((math.cos(a) * R, 0, math.sin(a) * R * sz))
            nr = Vector((math.cos(a), 0, math.sin(a) * sz)).normalized()
            rr = r * (0.55 + 0.45 * math.sin(math.pi * i / segs))
            rows.append([ctr + nr * math.cos(b) * rr + Vector((0, 1, 0)) * math.sin(b) * rr for b in (TAU * k / tsegs for k in range(tsegs))])
        t = bmesh.new(); vr = [[t.verts.new(p) for p in row] for row in rows]
        for i in range(segs):
            for k in range(tsegs):
                k2 = (k + 1) % tsegs
                t.faces.new([vr[i][k], vr[i][k2], vr[i + 1][k2], vr[i + 1][k]])
        for row, rev in ((vr[0], True), (vr[-1], False)):
            ctr = sum((v.co for v in row), Vector()) / len(row)
            cv = t.verts.new(ctr)
            for k in range(tsegs):
                k2 = (k + 1) % tsegs
                t.faces.new([cv, row[k2], row[k]] if rev else [cv, row[k], row[k2]])
        bmesh.ops.recalc_face_normals(t, faces=t.faces)
        self.add(t, mat, color, weights, Matrix.Translation(Vector(c)) @ (rot or Matrix.Identity(4)))

    # ---------------------------------------------------------- finish
    def finish(self, name, arm, ao=True, extra=None):
        self.bm.normal_update()
        if ao: bake_ao(self.bm, self.col, self.mats, extra=extra)
        me = bpy.data.meshes.new(name); self.bm.to_mesh(me); self.bm.free()
        for m in self.mats: me.materials.append(material(m))
        # the painted face (eyes, brows, mouth, blush) keeps its exact shape: fully creased, so it only splits
        face_mats = {i for i, m in enumerate(self.mats) if m == 'CH_Face'}
        if SMOOTH_LEVELS and face_mats:
            ek = {e.key: e.index for e in me.edges}
            cr = me.attributes.get('crease_edge') or me.attributes.new('crease_edge', 'FLOAT', 'EDGE')
            for poly in me.polygons:
                if poly.material_index in face_mats:
                    for k in poly.edge_keys:
                        i = ek.get(k)
                        if i is not None: cr.data[i].value = 1.0
        o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
        for b in BONE_NAMES: o.vertex_groups.new(name=b)
        o.parent = arm
        lod = None
        if MAKE_LOD and SMOOTH_LEVELS:
            lod = bpy.data.objects.new(name + '_LOD1', me.copy()); bpy.context.scene.collection.objects.link(lod)
            for b in BONE_NAMES: lod.vertex_groups.new(name=b)
            lod.parent = arm
            lm = lod.modifiers.new('Armature', 'ARMATURE'); lm.object = arm
        if SMOOTH_LEVELS:
            sub = o.modifiers.new('Smooth', 'SUBSURF')        # before the armature: applied on export, weights interpolated
            sub.levels = SMOOTH_LEVELS; sub.render_levels = SMOOTH_LEVELS; sub.use_creases = True
            sub.uv_smooth = 'PRESERVE_BOUNDARIES'; sub.quality = 3
        mod = o.modifiers.new('Armature', 'ARMATURE'); mod.object = arm
        return o


def ao_dirs(n=14):
    out = []
    for i in range(n):
        u = (i + 0.5) / n; ph = i * 2.399963; r = math.sqrt(u)
        out.append(Vector((r * math.cos(ph), r * math.sin(ph), math.sqrt(1 - u))))
    return out


def bake_ao(bm, col, mats, dist=0.075, strength=0.6, extra=None, skip=('CH_Face',)):
    """Ambient occlusion into the vertex colours (the Unity toy shader has none): soft contact shadows under
    hair, collars, aprons, between locks and around the eyes - the 'clay figure under a softbox' look."""
    bm.normal_update()
    tree = BVHTree.FromBMesh(bm)
    dirs = ao_dirs()
    occ = {}
    for v in bm.verts:
        n = v.normal
        if n.length < 0.5: occ[v] = 1.0; continue
        M = n.to_track_quat('Z', 'Y').to_matrix()
        o = v.co + n * 0.0012; h = 0.0
        for d in dirs:
            dw = M @ d
            hit = tree.ray_cast(o, dw, dist); dd = hit[3] if hit[0] is not None else None
            if extra is not None:
                h2 = extra.ray_cast(o, dw, dist)
                if h2[0] is not None and (dd is None or h2[3] < dd): dd = h2[3]
            if dd is not None: h += 1.0 - 0.55 * (dd / dist)
        occ[v] = 1.0 - strength * h / len(dirs)
    skip_idx = {i for i, m in enumerate(mats) if m in skip}
    for f in bm.faces:
        if f.material_index in skip_idx: continue
        for l in f.loops:
            k = occ[l.vert]; c = l[col]
            l[col] = (c[0] * k, c[1] * k ** 1.1, c[2] * k ** 1.25, c[3])


# ---------------------------------------------------------------- weights
def torso_weights(co):
    z = co.z
    pts = [('Hips', 0.47), ('Spine', 0.56), ('Chest', 0.64), ('UpperChest', 0.72)]
    if z <= pts[0][1]: return {'Hips': 1}
    if z >= pts[-1][1]: return {'UpperChest': 1}
    for (b0, z0), (b1, z1) in zip(pts[:-1], pts[1:]):
        if z0 <= z <= z1:
            t = sstep(z0, z1, z); return {b0: 1 - t, b1: t}


def neck_w(co):
    t = sstep(0.79, 0.85, co.z)
    return {'UpperChest': 1 - t, 'Neck': t}


def arm_w(side):
    def f(co):
        x = abs(co.x)
        if x < SH_X - 0.01:
            t = sstep(0.09, SH_X - 0.01, x); return {side + 'Shoulder': 0.6 * (1 - t) + 0.0001, side + 'UpperArm': 0.4 + 0.6 * t}
        t = sstep(EL_X - 0.022, EL_X + 0.022, x)
        return {side + 'UpperArm': 1 - t, side + 'LowerArm': t}
    return f


def leg_w(side):
    def f(co):
        if co.z > HIP_Z - 0.02:
            t = sstep(HIP_Z - 0.02, HIP_Z + 0.06, co.z) * 0.7; return {'Hips': t, side + 'UpperLeg': 1 - t}
        t = sstep(KNEE_Z + 0.025, KNEE_Z - 0.025, co.z)
        return {side + 'UpperLeg': 1 - t, side + 'LowerLeg': t}
    return f


def skirt_w(hem):
    def f(co):
        t = sstep(0.49, hem, co.z) * 0.55
        s = sstep(-0.07, 0.07, co.x)
        return {'Hips': 1 - t + 1e-3, 'LeftUpperLeg': t * (1 - s), 'RightUpperLeg': t * s}
    return f


def build_armature(name):
    arm_data = bpy.data.armatures.new(name)
    arm = bpy.data.objects.new(name, arm_data); bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = {}
    for n, p, h, t in BONES:
        b = arm_data.edit_bones.new(n); b.head = Vector(h); b.tail = Vector(t)
        if p: b.parent = eb[p]; b.use_connect = False
        eb[n] = b
    bpy.ops.object.mode_set(mode='OBJECT')
    return arm


# ---------------------------------------------------------------- body shapes
def head_rx(ph): return 0.292 + 0.012 * sstep(1.35, 2.45, ph)


def head_raw(a, ph):
    s, c = math.sin(ph), math.cos(ph)
    low = sstep(1.35, 2.45, ph); fr = max(0.0, math.cos(a))
    ry = 0.266 + 0.024 * low * fr * fr                      # chubby cheeks push the lower face forward
    rz = 0.286 + (0.246 - 0.286) * sstep(0.3, -0.5, c)      # a squarer, shorter lower face
    return HEAD_C + Vector((head_rx(ph) * s * math.sin(a), ry * s * math.cos(a), rz * c))


def head_pt(a, ph, out=0.0):
    """Point on the head at azimuth a (0 = front/+Y, +pi/2 = the character's right/+X) and polar angle ph,
    pushed `out` along the surface normal; also returns the normal."""
    if ph <= 1e-4:
        n = Vector((0, 0, 1)); return HEAD_C + Vector((0, 0, 0.286 + out)), n
    ph = min(ph, math.pi - 1e-3)
    p = head_raw(a, ph); e = 1e-3
    da = head_raw(a + e, ph) - head_raw(a - e, ph); dp = head_raw(a, ph + e) - head_raw(a, ph - e)
    n = dp.cross(da)
    if n.length < 1e-10: n = p - HEAD_C
    n.normalize()
    if n.dot(p - HEAD_C) < 0: n = -n
    return p + n * out, n


def face_angles(x, z):
    lo, hi = 0.0, math.pi
    for _ in range(36):
        mid = (lo + hi) / 2
        if head_raw(0, mid).z > z: lo = mid
        else: hi = mid
    ph = (lo + hi) / 2
    a = math.asin(clamp(x / (head_rx(ph) * math.sin(ph)), -1, 1))
    return a, ph


def face_pt(x, z, out=0.0):
    a, ph = face_angles(x, z); return head_pt(a, ph, out)


TORSO_CTRL = [(0.372, 0.0), (0.384, 0.078), (0.405, 0.132), (0.44, 0.160), (0.50, 0.170), (0.57, 0.168), (0.63, 0.160),
              (0.68, 0.146), (0.722, 0.125), (0.758, 0.098), (0.785, 0.064), (0.80, 0.0)]


class Envelope:
    """A body-hugging surface of revolution (elliptical section): r(z), depth factor sy, optional belly."""

    def __init__(self, rfn, sy=0.8, belly=0.0, yoff=0.0):
        self.rfn, self.sy, self.belly, self.yoff = rfn, sy, belly, yoff

    def raw(self, a, z):
        r = self.rfn(z)
        b = 1 + self.belly * math.exp(-((z - 0.53) / 0.09) ** 2) * max(0.0, math.cos(a)) ** 2
        return Vector((r * math.sin(a), self.yoff + self.sy * r * math.cos(a) * b, z))

    def pt(self, a, z, out=0.0):
        p = self.raw(a, z); e = 1e-3
        n = (self.raw(a + e, z) - self.raw(a - e, z)).cross(self.raw(a, z + e) - self.raw(a, z - e))
        if n.length < 1e-10: n = Vector((p.x, p.y, 0))
        n.normalize()
        if n.dot(Vector((p.x, p.y - self.yoff, 0))) < 0: n = -n
        return p + n * out, n


class Torso(Envelope):
    def __init__(self, build=1.0, belly=0.0, depth=0.8):
        prof = smooth_profile(TORSO_CTRL, 1)
        self.zs = [z for z, r in prof]; self.rs = [r * build for z, r in prof]
        super().__init__(self.r, depth, belly)

    def r(self, z):
        zs, rs = self.zs, self.rs
        if z <= zs[0]: return rs[0]
        if z >= zs[-1]: return rs[-1]
        for i in range(len(zs) - 1):
            if zs[i] <= z <= zs[i + 1]:
                return lerp(rs[i], rs[i + 1], (z - zs[i]) / max(1e-6, zs[i + 1] - zs[i]))
        return rs[-1]


def skirt_env(torso, hem, flare, z0=0.50):
    r0 = torso.r(z0) + 0.006
    return Envelope(lambda z: r0 + (flare - r0) * sstep(z0, hem, z) ** 0.8 if z < z0 else torso.r(z) + 0.006, sy=0.84)


# ---------------------------------------------------------------- colours & patterns
SKINS = {'fair': '#F6D3BE', 'light': '#EDBE9D', 'tan': '#D9A07A', 'brown': '#B07650', 'deep': '#7E5136'}
EYE_DARK, EYE_LIGHT = hexc('#2A170F'), hexc('#7C4A28')
BLUSH = hexc('#F28F86')


def stripes(base, other, every=0.04, z0=0.0):
    def f(co, n): return base if int((co.z - z0) / every + 100) % 2 == 0 else other
    return f


def knit(base, n=None):
    hi = shade(base, 0.05); lo = shade(base, -0.05)
    def f(co, nn):
        a = math.atan2(co.x, co.y)
        return hi if int(a * 9 / math.pi + 100) % 2 == 0 else lo
    return f


def ribs(base):
    hi = shade(base, 0.05); lo = shade(base, -0.06)
    def f(co, n): return hi if int(co.z / 0.016 + 100) % 2 == 0 else lo
    return f


def dots(base, dot):
    def f(co, n):
        u = (math.atan2(co.x, co.y) * math.hypot(co.x, co.y) / 0.045) % 1; v = (co.z / 0.045 + 0.5 * (int(co.z / 0.045 + 100) % 2) * 0) % 1
        return dot if (u - 0.5) ** 2 + (v - 0.5) ** 2 < 0.07 else base
    return f


def gingham(base, other):
    mix = mixc(base, other, 0.5)
    def f(co, n):
        a = int(co.z / 0.028 + 100) % 2; b = int((math.atan2(co.x, co.y) * 0.17 + 10) / 0.028) % 2
        return other if a and b else (mix if a or b else base)
    return f


def hair_col(c):
    lo = shade(c, -0.14); hi = shade(c, 0.1)
    def f(co, n):
        base = mixc(lo, hi, sstep(HEAD_C.z - 0.3, HEAD_C.z + 0.3, co.z))
        k = 0.06 * max(0.0, n.z)
        return (min(1, base[0] + k), min(1, base[1] + k), min(1, base[2] + k), 1)
    return f


# ---------------------------------------------------------------- head & face
def head(B, spec, skin_v, M_SKIN, M_FACE, player=False):
    """The mochi head (skin with painted blush and optional stubble) plus the face features."""
    blush = (1.0, 0.8, 0.78, 1) if player else mixc(skin_v, BLUSH, 0.75)
    bl_pts = [face_pt(s * 0.158, EYE_Z - 0.06, 0)[0] for s in (-1, 1)]
    stub = spec.get('stubble')
    stub_c = C(stub) if isinstance(stub, str) else None
    rng = random.Random(hash(spec['id']) & 0xffff)

    def skin_col(co, n):
        c = skin_v
        if stub_c is not None:
            a = math.atan2(co.x, co.y - HEAD_C.y)
            w = sstep(EYE_Z - 0.07, EYE_Z - 0.13, co.z) * sstep(1.75, 0.9, abs(a)) * (1 - 0.8 * math.exp(-(((co.z - (EYE_Z - 0.095)) / 0.02) ** 2 + (co.x / 0.035) ** 2)))
            c = mixc(c, stub_c, w * (0.32 + 0.22 * rng.random()))
        for b in bl_pts:
            d2 = ((co.x - b.x) / 0.05) ** 2 + ((co.z - b.z) / 0.034) ** 2 + ((co.y - b.y) / 0.05) ** 2
            c = mixc(c, blush, 0.72 * math.exp(-d2))
        return c
    rows = []
    for i in range(17):
        ph = math.pi * i / 16
        rows.append([head_pt(TAU * k / 26, ph)[0] for k in range(26)])
    t = grid_bm(rows); bmesh.ops.recalc_face_normals(t, faces=t.faces)
    B.add(t, M_SKIN, skin_v, 'Head', colfn=skin_col)
    # ears
    for s in (-1, 1):
        p, n = head_pt(s * 1.56, 1.66, 0.004)
        B.blob(p, 1.0, M_SKIN, skin_v, 'Head', scale=(0.05, 0.03, 0.06), rot=facing_z(n) @ Matrix.Rotation(math.radians(90), 4, 'Z'), segs=10, rings=6)
        B.blob(p + n * 0.02, 1.0, M_SKIN, mixc(skin_v, BLUSH, 0.25), 'Head', scale=(0.026, 0.012, 0.034), rot=facing_z(n) @ Matrix.Rotation(math.radians(90), 4, 'Z'), segs=6, rings=4)
    # neck
    B.capsule((0, 0, 0.74), (0, 0.004, 0.9), 0.05, 0.05, M_SKIN, skin_v, neck_w, segs=8, rings=2)
    face(B, spec, skin_v, M_SKIN, M_FACE)


def face(B, spec, skin_v, M_SKIN, M_FACE):
    old = spec.get('age') == 'old'
    es = spec.get('eye_scale', 0.94 if old else 1.0)
    ew, eh, ed = 0.044 * es, 0.058 * es, 0.012
    dark = C(spec.get('eyes', EYE_DARK)); light = C(spec.get('eyes_lo', EYE_LIGHT))
    lash_c = hexc('#22140E')
    for s in (-1, 1):
        x = s * EYE_X
        p, n = face_pt(x, EYE_Z, -0.0062)
        nf = (n + Vector((0, 0.9, 0))).normalized()
        rot = facing_y(nf)
        cz = p.z

        def ic(co, nrm, cz=cz):
            t = clamp((cz - co.z) / eh * 0.5 + 0.5)                 # 0 top .. 1 bottom
            c = mixc(dark, light, sstep(0.45, 1.0, t) * 0.85)
            return c
        B.blob(p, 1.0, M_FACE, dark, 'Head', scale=(ew, ed, eh), rot=rot, segs=12, rings=8, colfn=ic)
        # catch-lights: a big oval up and to the viewer's left, a small dot low on the other side
        side = Vector((1, 0, 0)); up = Vector((0, 0, 1))
        h1 = p + nf * (ed * 0.55) + rot.to_3x3() @ Vector((-ew * 0.3, 0, eh * 0.36))
        B.blob(h1, 1.0, M_FACE, WHITE, 'Head', scale=(ew * 0.4, 0.004, eh * 0.36), rot=rot, segs=8, rings=5)
        h2 = p + nf * (ed * 0.5) + rot.to_3x3() @ Vector((ew * 0.36, 0, -eh * 0.4))
        B.blob(h2, 1.0, M_FACE, WHITE, 'Head', scale=(ew * 0.17, 0.003, eh * 0.15), rot=rot, segs=6, rings=4)
        # upper lid line hugging the top of the eye
        lp, ln = face_pt(x, EYE_Z + eh * 0.12, 0.0005)
        B.torus_arc(lp, ew * 1.04, 0.0052, math.radians(18), math.radians(162), M_FACE, lash_c, 'Head',
                    rot=facing_y((ln + Vector((0, 0.9, 0))).normalized()), segs=8, tsegs=5, sz=eh / ew * 0.86)
        lashes = ((30, 0.024), (52, 0.02)) if spec.get('lashes') else ((34, 0.016),)
        if True:
            for k, (ang, ln_) in enumerate(lashes):
                a = math.radians(ang)
                b0 = p + rot.to_3x3() @ Vector((s * ew * math.cos(a) * 1.0, 0, eh * math.sin(a) * 0.95)) + nf * 0.004
                d = rot.to_3x3() @ Vector((s * math.cos(a) * 1.3, 0.25, math.sin(a) * 0.8)).normalized()
                B.capsule(b0, b0 + d * ln_, 0.0052, 0.0022, M_FACE, lash_c, 'Head', segs=6, rings=2, mid=1)
        # brows
        bc = C(spec.get('brow', shade(C(spec.get('hair_color', '#5E3B26')), -0.25)))
        bw = 0.0105 if not old else 0.0125
        b0, _ = face_pt(x - s * 0.03, EYE_Z + 0.088, 0.004); b1, _ = face_pt(x + s * 0.03, EYE_Z + 0.083, 0.004)
        bm_, _ = face_pt(x, EYE_Z + 0.096, 0.005)
        B.lock([b0, bm_, b1], bw, M_FACE, bc, 'Head', thick=0.7, steps=5, segs=5, root=0.9)
    # button nose
    np_, nn = face_pt(0, EYE_Z - 0.04, 0.0)
    B.blob(np_, 1.0, M_SKIN, mixc(skin_v, BLUSH, 0.22), 'Head', scale=(0.021, 0.014, 0.016), rot=facing_y(nn), segs=10, rings=6)
    # mouth
    mouth = spec.get('mouth', 'smile')
    if mouth == 'open':
        mp, mn = face_pt(0, EYE_Z - 0.086, 0.0006)
        mouth_open(B, M_FACE, mp, mn, 0.033, 0.03)
    else:
        mp, mn = face_pt(0, EYE_Z - 0.078, 0.0012)
        w = 0.026 if mouth == 'smile' else 0.034
        B.torus_arc(mp, w, 0.0052, math.radians(200), math.radians(340), M_FACE, hexc('#7A3A32'), 'Head', rot=facing_y((mn + Vector((0, 1, 0))).normalized()), segs=10)


def mouth_open(B, M, c, n, w, h):
    """A 'D'-shaped open smile: flat top, round bottom, dark red with a pink tongue."""
    t = bmesh.new()
    ring = [Vector((-w, 0, 0))] + [Vector((-w * math.cos(math.pi * i / 12), 0, -h * math.sin(math.pi * i / 12))) for i in range(1, 12)] + [Vector((w, 0, 0))]
    vs = [t.verts.new(p) for p in ring]; cv = t.verts.new(Vector((0, 0.002, -h * 0.4)))
    for i in range(len(vs)):
        try: t.faces.new([cv, vs[i], vs[(i + 1) % len(vs)]])
        except ValueError: pass
    t.normal_update()
    if sum((f.normal.y for f in t.faces)) < 0: bmesh.ops.reverse_faces(t, faces=list(t.faces))
    nf = (n + Vector((0, 1, 0))).normalized()
    B.add(t, M, hexc('#7E2A30'), 'Head', Matrix.Translation(c) @ facing_y(nf) @ Matrix.Translation((0, 0.0015, h * 0.25)), smooth=False)
    B.blob(c + nf * 0.003 - Vector((0, 0, h * 0.5)), 1.0, M, hexc('#EE7F86'), 'Head', scale=(w * 0.55, 0.004, h * 0.28), rot=facing_y(nf), segs=10, rings=5)


# ---------------------------------------------------------------- hair
def head_shell(B, M, color, hem, drop=None, start=None, out=0.03, thick=0.022, segs=28, nrow=6, groove=None, flare=0.035, colfn=None, weights='Head'):
    """A thick shell around the head: from the crown (or start(a)) down to hem(a) (polar angle), then, where
    drop(a) > 0, straight down for drop(a) metres.  out may be a number or fn(ph).  groove=(n, amp) adds soft
    lengthwise lumps.  Used for hair caps, hat crowns and bands."""
    A = [TAU * k / segs for k in range(segs)]
    O = (lambda ph: out) if not callable(out) else out

    def gfac(a, s):
        if not groove: return 1.0
        return 1 + groove[1] * math.cos(groove[0] * a + groove[2] if len(groove) > 2 else groove[0] * a) * sstep(0.05, 0.3, s)

    def path(a, s, off):
        ph0 = start(a) if start else 0.0; ph1 = hem(a); dr = drop(a) if drop else 0.0
        arc = HEAD_R * max(1e-4, ph1 - ph0); L = arc + max(0.0, dr); d = s * L
        if d <= arc or dr <= 1e-4:
            ph = ph0 + (ph1 - ph0) * min(1.0, d / arc)
            return head_pt(a, ph, off(ph))[0]
        base, n = head_pt(a, ph1, off(ph1))
        k = (d - arc) / dr
        hz = Vector((n.x, n.y, 0)); hz = hz.normalized() if hz.length > 1e-6 else Vector()
        return base - Vector((0, 0, d - arc)) + hz * flare * k * k
    S = [i / nrow for i in range(nrow + 1)]
    outer = [[path(a, s, lambda ph, a=a, s=s: O(ph) * gfac(a, s)) for a in A] for s in S]
    inner = [[path(a, s, lambda ph, a=a, s=s: O(ph) * gfac(a, s) - thick) for a in A] for s in reversed(S)]

    def lip(s_end, back):
        row = []
        for a in A:
            pa = path(a, s_end, lambda ph, a=a: O(ph) * gfac(a, s_end) - thick * 0.5)
            pb = path(a, s_end + (-0.04 if s_end > 0.5 else 0.04), lambda ph, a=a: O(ph) * gfac(a, s_end) - thick * 0.5)
            row.append(pa + (pa - pb).normalized() * thick * 0.45)
        return row
    rows = outer + [lip(1.0, False)] + inner
    if start:
        rows.append(lip(0.0, True))
    t = grid_bm(rows, closed_u=True, closed_v=bool(start))
    bmesh.ops.recalc_face_normals(t, faces=t.faces)
    B.add(t, M, color, weights, colfn=colfn)


def hlock(B, M, colfn, a0, ph0, a1, ph1, w, lift=0.04, o0=0.022, o1=0.024, curl=0.0, thick=0.62, root=0.8, mid=0.5, steps=7):
    P0 = head_pt(a0, ph0, o0)[0]; P2, n2 = head_pt(a1, ph1, o1)
    P1 = head_pt(lerp(a0, a1, mid), lerp(ph0, ph1, mid), max(o0, o1) + lift)[0]
    pts = [P0, P1, P2]
    if curl:
        d = (P2 - P1).normalized()
        pts.append(P2 + d * abs(curl) * 1.2 - n2 * curl)
    B.lock(pts, w, M, WHITE, 'Head', thick=thick, root=root, colfn=colfn, steps=steps, taper='point')


def free_lock(B, M, colfn, pts, w, thick=0.62, root=0.8, center=None, steps=8, taper='point'):
    B.lock(pts, w, M, WHITE, 'Head', thick=thick, root=root, colfn=colfn, center=center, steps=steps, taper=taper)


HAIR_STYLES = ['shoulder', 'bob', 'pixie', 'bun', 'curly', 'ponytail', 'short_m', 'receding_m', 'messy', 'wavy_m',
               'bun_top', 'grandma_bun', 'pigtails', 'bald']


HAT_HEM = {'cap': lambda a: reg(a, 1.05, 1.22, 1.32), 'beanie': lambda a: reg(a, 1.08, 1.28, 1.38), 'straw': lambda a: 0.98,
           'sunhat': lambda a: 1.0, 'beret': lambda a: 0.6}


def hair(B, style, M, c, hat=None, M_ACC=None, acc=None, seed=0):
    hc = hair_col(c)
    hatted = hat in ('cap', 'beanie', 'straw', 'sunhat', 'beret')

    def L(a0, ph0, a1, ph1, w, **k):
        if hatted:          # under a hat, locks emerge from beneath the brim/band
            hh = HAT_HEM[hat](a0)
            if ph0 < hh: ph0 = hh - 0.03; k['o0'] = min(k.get('o0', 0.022), -0.014)
            k['lift'] = min(k.get('lift', 0.04), 0.004); k['o1'] = min(k.get('o1', 0.024), 0.024)
            if ph1 < hh + 0.1: return
        hlock(B, M, hc, a0, ph0, a1, ph1, w, **k)
    cap = lambda **k: head_shell(B, M, WHITE, colfn=hc, **k)
    acc = C(acc or '#E9DFCB'); M_ACC = M_ACC or M
    top0 = 0.85 if hatted else 0.42          # where fringe locks start (under a hat: from beneath the band)
    lift = 0.016 if hatted else 0.04
    if style == 'messy':
        cap(hem=lambda a: reg(a, 0.98, 1.5, 2.2), out=0.03 if not hatted else 0.024, thick=0.02, groove=(9, 0.12))
        if not hatted:
            for k in range(7):
                a = 0.25 + TAU * k / 7
                L(a, 0.1, a + 0.32, 0.88, 0.105, lift=0.06, o0=0.03, o1=0.042, curl=0.016)
        for k, a in enumerate((-0.74, -0.37, 0.0, 0.35, 0.7)):
            L(a * 0.5, top0, a + 0.24, 1.14 + 0.07 * (k % 2), 0.088, lift=lift, o0=0.03, o1=0.022, curl=0.012)
        for s in (-1, 1):
            for a, ph in ((1.22, 1.62), (1.68, 1.74), (2.15, 1.98)):
                if hatted: L(s * a, ph - 0.45, s * (a + 0.14), ph + 0.05, 0.075, lift=0.012, o0=0.026, o1=0.03, curl=-0.012)
                else: L(s * a, ph - 0.7, s * (a + 0.14), ph, 0.085, lift=0.035, o0=0.03, o1=0.036, curl=-0.013)
        for a in (2.65, 3.0, 3.35, 3.7):
            if hatted: L(a, 1.55, a + 0.08, 2.3, 0.09, lift=0.012, o0=0.026, o1=0.028, curl=0.012)
            else: L(a, 1.3, a + 0.08, 2.3, 0.1, lift=0.03, o0=0.03, o1=0.03, curl=0.012)
    elif style == 'short_m':
        cap(hem=lambda a: reg(a, 0.9, 1.5, 2.1), out=0.026, thick=0.02, groove=(12, 0.1))
        if not hatted:
            for k in range(5):
                a = 0.4 + TAU * k / 5
                L(a, 0.12, a + 0.25, 0.8, 0.1, lift=0.042, o0=0.026, o1=0.03, curl=0.012)
        for a in (-0.5, -0.17, 0.17, 0.5):
            L(a * 0.4, top0, a + 0.2, 1.0, 0.085, lift=lift * 0.8, o0=0.026, o1=0.022, curl=0.008)
        for s in (-1, 1):
            L(s * 1.35, 1.0, s * 1.45, 1.52, 0.08, lift=0.02, o0=0.026, o1=0.026, curl=0.006)
        for a in (2.6, 3.14, 3.68):
            L(a, 1.4, a, 2.12, 0.1, lift=0.02, o0=0.026, o1=0.026, curl=0.008)
    elif style == 'wavy_m':
        cap(hem=lambda a: reg(a, 0.92, 1.5, 2.1), out=0.03, groove=(10, 0.14))
        if not hatted:
            for k, a in enumerate((-0.5, -0.05, 0.4)):          # the big swept-back quiff
                L(a, 0.98, a * 0.5 + 0.35, 0.22, 0.12 - 0.01 * k, lift=0.085, o0=0.026, o1=0.05, curl=0.03, mid=0.35)
            for a in (1.9, 2.5, 3.14, 3.78, 4.38):
                L(a, 0.32, a + 0.15, 1.45, 0.11, lift=0.04, o0=0.03, o1=0.032, curl=0.015)
        L(-0.15, 0.62 if not hatted else top0, -0.95, 1.18, 0.1, lift=0.05 if not hatted else 0.02, o0=0.035, o1=0.03, curl=0.02)
        for s in (-1, 1):
            L(s * 1.2, 1.0, s * 1.6, 1.52, 0.09, lift=0.03, o0=0.03, o1=0.03, curl=-0.012)
            L(s * 1.75, 1.15, s * 2.15, 1.78, 0.09, lift=0.03, o0=0.03, o1=0.03, curl=0.012)
        for a in (2.7, 3.14, 3.58):
            L(a, 1.4, a, 2.15, 0.1, lift=0.025, o0=0.03, o1=0.03, curl=0.012)
    elif style == 'receding_m':
        st = lambda a: lerp(1.15, 0.8, sstep(1.3, 3.0, abs(wrapa(a)))); hm = lambda a: reg(a, 1.62, 1.6, 2.15)
        B.sheet(lambda u, v: head_pt(lerp(1.05, TAU - 1.05, u), lerp(st(lerp(1.05, TAU - 1.05, u)), hm(lerp(1.05, TAU - 1.05, u)), v), 0.006),
                18, 5, 0.03, M, WHITE, 'Head', colfn=hc, edge=0.3)
        for s in (-1, 1):       # soft tufts swept back above and behind the ears
            L(s * 1.3, 1.2, s * 1.8, 1.48, 0.068, lift=0.004, o0=0.008, o1=0.012, curl=0.006, thick=0.5)
            L(s * 1.85, 1.12, s * 2.35, 1.6, 0.075, lift=0.004, o0=0.008, o1=0.012, curl=0.006, thick=0.5)
        for a in (2.75, 3.14, 3.53):
            L(a, 1.05, a, 1.95, 0.095, lift=0.006, o0=0.012, o1=0.016, curl=0.006, thick=0.5)
    elif style == 'bob':
        cap(hem=lambda a: reg(a, 1.02, 1.62, 1.62), drop=lambda a: 0.08 * sstep(1.05, 1.5, abs(wrapa(a))), out=0.034, groove=(14, 0.1), flare=0.03)
        if not hatted:
            for k in range(5):
                a = 0.6 + TAU * k / 5
                L(a, 0.1, a + 0.2, 0.85, 0.11, lift=0.04, o0=0.032, o1=0.04, curl=0.01)
        for k in range(6):
            a = lerp(-0.78, 0.78, k / 5)
            L(a * 0.5, top0, a * 1.05, 1.18, 0.086, lift=lift * 0.9, o0=0.033, o1=0.026, curl=0.013)
        for s in (-1, 1):
            for a in (1.2, 1.6, 2.0, 2.45):
                p0 = head_pt(s * a, 0.6, 0.032)[0]; p1, n1 = head_pt(s * a, 1.45, 0.075)
                p2 = head_pt(s * a, 1.62, 0.068)[0] - Vector((0, 0, 0.07))
                inn = Vector((-n1.x, -n1.y, 0)).normalized()
                free_lock(B, M, hc, [p0, p1, p2, p2 + inn * 0.035 - Vector((0, 0, 0.012))], 0.095)
        for a in (2.85, 3.14, 3.43):
            p0 = head_pt(a, 0.8, 0.032)[0]; p1, n1 = head_pt(a, 1.5, 0.07)
            p2 = head_pt(a, 1.62, 0.062)[0] - Vector((0, 0, 0.065))
            free_lock(B, M, hc, [p0, p1, p2, p2 + Vector((-n1.x, -n1.y, 0)).normalized() * 0.035], 0.1)
    elif style == 'shoulder':
        dr = lambda a: 0.2 * sstep(1.05, 1.55, abs(wrapa(a)))
        cap(hem=lambda a: reg(a, 1.02, 1.62, 1.62), drop=dr, out=0.034, groove=(14, 0.12), flare=0.07)
        if not hatted:
            for k in range(5):
                a = 0.6 + TAU * k / 5
                L(a, 0.1, a + 0.2, 0.85, 0.11, lift=0.04, o0=0.032, o1=0.04, curl=0.01)
        for s in (-1, 1):                                    # a soft side parting
            L(s * 0.15, top0, s * 0.62, 1.2, 0.1, lift=lift, o0=0.033, o1=0.026, curl=0.012)
            L(s * 0.4, top0 + 0.1, s * 0.95, 1.3, 0.092, lift=lift, o0=0.033, o1=0.03, curl=0.01)
        L(0.0, top0, -0.05, 1.08, 0.08, lift=lift, o0=0.033, o1=0.024, curl=0.01)
        for s in (-1, 1):
            for a, fl in ((1.15, 1), (1.5, 1), (1.9, -1), (2.35, -1)):
                p0 = head_pt(s * a, 0.75, 0.032)[0]; p1, n1 = head_pt(s * a, 1.5, 0.08)
                p2 = head_pt(s * a, 1.62, 0.085)[0] - Vector((0, 0, 0.2))
                outv = Vector((n1.x, n1.y, 0)).normalized()
                free_lock(B, M, hc, [p0, p1, p2 + outv * 0.02, p2 + outv * 0.05 * fl + Vector((0, 0, 0.03 if fl > 0 else -0.01))], 0.1)
        for a in (2.8, 3.14, 3.48):
            p0 = head_pt(a, 0.8, 0.032)[0]; p1, n1 = head_pt(a, 1.5, 0.08)
            p2 = head_pt(a, 1.62, 0.08)[0] - Vector((0, 0, 0.2))
            free_lock(B, M, hc, [p0, p1, p2, p2 + Vector((n1.x, n1.y, 0)).normalized() * 0.03 - Vector((0, 0, 0.02))], 0.105)
    elif style == 'pixie':
        cap(hem=lambda a: reg(a, 0.95, 1.45, 2.05), out=0.028, groove=(14, 0.12))
        if not hatted:
            for k in range(5):
                a = 0.3 + TAU * k / 5
                L(a, 0.1, a + 0.3, 0.75, 0.1, lift=0.045, o0=0.028, o1=0.036, curl=0.014)
        for a in (-0.62, -0.26, 0.1, 0.46):
            L(a * 0.4, top0, a + 0.45, 1.1, 0.088, lift=lift, o0=0.03, o1=0.024, curl=0.012)
        for s in (-1, 1):
            L(s * 1.25, 0.9, s * 1.12, 1.62, 0.072, lift=0.025, o0=0.028, o1=0.024, curl=0.014)
        for a in (2.75, 3.14, 3.53):
            L(a, 1.3, a, 2.1, 0.09, lift=0.025, o0=0.028, o1=0.028, curl=0.012)
    elif style in ('bun', 'grandma_bun', 'bun_top', 'ponytail', 'pigtails'):
        if style == 'grandma_bun':
            cap(hem=lambda a: reg(a, 0.95, 1.6, 2.1), out=0.032, groove=(12, 0.12))
        elif style == 'pigtails':
            cap(hem=lambda a: reg(a, 1.0, 1.72, 2.15), out=0.03, groove=(14, 0.1))
        elif style == 'bun_top':
            cap(hem=lambda a: reg(a, 1.0, 1.45, 2.15), out=0.028, groove=(18, 0.09))
        else:
            cap(hem=lambda a: reg(a, 1.0, 1.68, 2.2), out=0.028, groove=(18, 0.09))
        # fringes
        if style == 'grandma_bun':
            for a0, a1, ph1, w in ((-0.2, 0.55, 1.08, 0.115), (0.25, 1.0, 1.22, 0.105), (-0.6, -0.95, 1.18, 0.105)):
                L(a0, top0, a1, ph1, w, lift=lift * 1.3, o0=0.032, o1=0.03, curl=0.02)
        elif style == 'pigtails':
            for k, a in enumerate((-0.7, -0.35, 0.0, 0.35, 0.7)):
                L(a * 0.5, top0, a * 1.1, 1.15 + 0.04 * (k % 2), 0.095, lift=lift, o0=0.03, o1=0.024, curl=0.013)
        elif style == 'bun_top':
            for k, a in enumerate((-0.66, -0.33, 0.0, 0.3, 0.6)):
                L(a * 0.5, max(top0, 0.74), a * 1.15 + 0.1, 1.2 + 0.05 * (k % 2), 0.072, lift=0.016, o0=0.03, o1=0.026, curl=0.016)
        else:
            for a0, a1, ph1, w in ((-0.15, 0.5, 1.12, 0.105), (0.15, 0.85, 1.22, 0.1), (-0.45, -0.75, 1.16, 0.1)):
                L(a0, top0, a1, ph1, w, lift=lift, o0=0.03, o1=0.026, curl=0.014)
        # combed-back strands over the crown so it doesn't read as a plain helmet
        if not hatted and style in ('bun', 'ponytail'):
            for a in (-1.1, -0.45, 0.45, 1.1):
                L(a, 1.0, math.pi - a * 0.25, 0.55, 0.1, lift=0.03, o0=0.026, o1=0.03, mid=0.45)
        # face-framing side locks
        for s in (-1, 1):
            if style == 'bun_top':
                p0 = head_pt(s * 1.12, 1.15, 0.022)[0]; p1, n1 = head_pt(s * 1.2, 1.6, 0.03)
                p2 = head_pt(s * 1.18, 1.92, 0.03)[0] - Vector((0, 0, 0.02))
                free_lock(B, M, hc, [p0, p1, p2, p2 + Vector((n1.x, n1.y, 0)).normalized() * 0.035 + Vector((0, 0, 0.01))], 0.05, thick=0.7)
            elif style == 'pigtails':
                L(s * 1.0, 1.0, s * 1.05, 1.78, 0.08, lift=0.03, o0=0.03, o1=0.03, curl=0.016)
            elif style == 'grandma_bun':
                for a, ph, r in ((1.25, 1.35, 0.075), (1.7, 1.45, 0.078), (2.2, 1.55, 0.072)):
                    p, n = head_pt(s * a, ph, 0.04)
                    B.blob(p, r, M, WHITE, 'Head', scale=(1.0, 0.72, 0.9), rot=facing_y(n), segs=10, rings=7, colfn=hc)
            else:
                L(s * 1.2, 1.1, s * 1.25, 1.78, 0.062, lift=0.025, o0=0.03, o1=0.03, curl=0.014)
        if style == 'grandma_bun':
            p, n = head_pt(math.pi, 1.55, 0.04)
            B.blob(p, 0.085, M, WHITE, 'Head', scale=(1.1, 0.7, 0.85), rot=facing_y(n), segs=10, rings=7, colfn=hc)
        # the bun / tail itself
        if style in ('bun', 'grandma_bun', 'bun_top'):
            if style == 'bun': bp, bn = head_pt(math.pi, 1.42, 0.1); br = 0.1
            elif style == 'grandma_bun': bp, bn = head_pt(math.pi, 0.3, 0.1); br = 0.105
            else: bp, bn = head_pt(math.pi - 0.55, 0.42, 0.095); br = 0.1
            if not hatted:
                B.blob(bp, br, M, WHITE, 'Head', scale=(1.0, 0.95, 0.88), rot=facing_z(bn), segs=14, rings=9, colfn=hc)
                side = bn.orthogonal().normalized(); side2 = bn.cross(side)
                for k in range(3):     # wrapped strands round the bun
                    a = TAU * k / 3 + 0.4
                    d = side * math.cos(a) + side2 * math.sin(a)
                    q0 = bp + d * br * 0.95 - bn * br * 0.2; q1 = bp + (d + bn * 0.9) * br * 0.95; q2 = bp + (bn - d * 0.6) * br * 0.9
                    free_lock(B, M, hc, [q0, q1, q2], 0.06, thick=0.6, center=bp, steps=7)
                B.ring(bp - bn * br * 0.6, br * 0.62, 0.016, M, shade(c, -0.3) if c != WHITE else (0.72, 0.72, 0.72, 1), 'Head', rot=facing_z(bn), segs=16, tsegs=6)
        if style == 'ponytail':
            root, rn = head_pt(math.pi, 0.95, 0.035)
            B.ring(root + rn * 0.01, 0.045, 0.02, M_ACC if M_ACC else M, acc, 'Head', rot=facing_z((rn + Vector((0, -0.6, 0))).normalized()), segs=14, tsegs=7)
            for dx, w in ((-0.035, 0.075), (0.0, 0.085), (0.035, 0.075)):
                pts = [root + Vector((dx * 0.5, -0.02, 0.0)), root + Vector((dx, -0.14, 0.02)), root + Vector((dx * 1.4, -0.2, -0.17)),
                       root + Vector((dx * 0.8, -0.13, -0.33))]
                free_lock(B, M, hc, pts, w, thick=0.7, center=root + Vector((0, -0.06, -0.12)))
        if style == 'pigtails':
            for s in (-1, 1):
                tp, tn = head_pt(s * 1.9, 1.7, 0.055)
                B.blob(tp, 0.026, M_ACC, acc, 'Head', scale=(1, 1, 1), segs=8, rings=5)
                outv = Vector((tn.x, tn.y, 0)).normalized()
                for k, (dz, ln_) in enumerate(((0.02, 0.12), (-0.025, 0.11))):
                    pts = [tp, tp + outv * 0.07 + Vector((0, 0, dz + 0.012)), tp + outv * ln_ + Vector((0, -0.015, dz - 0.05))]
                    free_lock(B, M, hc, pts, 0.058, thick=0.75, center=tp - outv * 0.1, steps=7)
        if style == 'bun_top' and not hatted:
            # cream headband over the crown with a big bow on top
            P, N = [], []
            for i in range(15):
                a = lerp(-1.62, 1.62, i / 14)
                ph = lerp(0.62, 1.52, abs(a) / 1.62)
                p, n = head_pt(a, ph, 0.062 - 0.02 * abs(a) / 1.62); P.append(p); N.append(n)
            B.tube(P, N, lambda t: 0.032, M_ACC, acc, 'Head', thick=0.42, segs=8)
            bc, bn = head_pt(0.5, 0.5, 0.085)
            fr = facing_z(bn) @ Matrix.Rotation(math.radians(-25), 4, 'Z')
            for s in (-1, 1):
                B.blob(bc + fr.to_3x3() @ Vector((s * 0.066, 0, 0.008)), 1.0, M_ACC, acc, 'Head', scale=(0.068, 0.04, 0.03),
                       rot=fr @ Matrix.Rotation(s * math.radians(-18), 4, 'Y'), segs=10, rings=7)
                B.capsule(bc, bc + fr.to_3x3() @ Vector((s * 0.04, -0.065, -0.02)), 0.02, 0.026, M_ACC, shade(acc, -0.03), 'Head', segs=8, flat=0.5)
            B.blob(bc, 0.026, M_ACC, shade(acc, -0.06), 'Head', segs=8, rings=6)
        if style in ('bun', 'bun_top') or (style == 'grandma_bun'):
            for a in (2.75, 3.14, 3.53):
                L(a, 1.25, a, 2.1, 0.1, lift=0.02, o0=0.03, o1=0.03, curl=0.01)
        elif style in ('ponytail', 'pigtails'):
            for a in (2.6, 3.68):
                L(a, 1.25, a, 2.1, 0.1, lift=0.02, o0=0.03, o1=0.03, curl=0.01)
    elif style == 'curly':
        cap(hem=lambda a: reg(a, 1.0, 1.66, 2.15), out=0.028, thick=0.026)
        hem = lambda a: reg(a, 1.0, 1.66, 2.15)
        rng = random.Random(41 + seed)
        ph = 0.0 if not hatted else 0.95
        rr = 0.07
        while ph < 2.2:
            ring_r = max(0.02, HEAD_R * math.sin(max(ph, 0.01)))
            n = max(1, int(TAU * ring_r / (rr * 1.45))) if ph > 0.05 else 1
            off = rng.random() * TAU
            for k in range(n):
                a = off + TAU * k / n
                if ph > hem(a) + 0.02: continue
                p, nn = head_pt(a, ph, 0.032)
                r = rr * rng.uniform(0.9, 1.12)
                tone = rng.uniform(-0.06, 0.05)
                B.blob(p, r, M, WHITE, 'Head', scale=(1, 1, 0.8), rot=facing_z(nn), segs=7, rings=5,
                       colfn=lambda co, n_, tone=tone: shade(hc(co, n_), tone))
            ph += rr * 1.4 / HEAD_R
        for k, a in enumerate((-0.55, -0.18, 0.18, 0.55)):
            p, nn = head_pt(a, 1.02, 0.035)
            B.blob(p, 0.052, M, WHITE, 'Head', scale=(1, 1, 0.8), rot=facing_z(nn), segs=7, rings=5, colfn=hc)
    elif style == 'bald':
        pass


# ---------------------------------------------------------------- hats
def hat(B, kind, M, c, c2=None, c3=None):
    c = C(c); c2 = C(c2) if c2 else shade(c, -0.25); c3 = C(c3) if c3 else c2
    if kind == 'cap':           # fisherman's cap: cream crown, navy brim/band, fish emblem, button
        hem = lambda a: reg(a, 1.05, 1.22, 1.32)
        capc = lambda co, n: shade(mixc(c, c2, sstep(0.95, 1.2, abs(math.atan2(co.x, co.y - HEAD_C.y)))), -0.04 * (1 - n.z))
        head_shell(B, M, c, hem=hem, out=lambda ph: 0.056 + 0.01 * (1 - ph), thick=0.026, segs=24, nrow=5, colfn=capc)
        head_shell(B, M, c2, start=lambda a: hem(a) - 0.09, hem=lambda a: hem(a) + 0.012, out=0.064, thick=0.022, segs=24, nrow=1)
        def brim(u, v):
            a = lerp(-0.95, 0.95, u)
            base, n = head_pt(a, hem(a), 0.064)
            fwd = Vector((math.sin(a) * 0.4, math.cos(a), 0)).normalized()
            L = 0.15 * math.sqrt(max(0.0, 1 - (2 * u - 1) ** 2)) ** 0.6 + 0.006
            p = base + fwd * L * v - Vector((0, 0, 0.045 * v * v + 0.006 * v))
            return p, Vector((0, -0.3, 1)).normalized()
        B.sheet(brim, 10, 4, 0.024, M, c2, 'Head', gap=-0.012, edge=0.3)
        tp, _ = head_pt(0, 0.0, 0.064)
        B.blob(tp, 0.024, M, c2, 'Head', scale=(1, 1, 0.6), segs=10, rings=6)
        fp, fn = head_pt(0.0, 0.74, 0.064)
        fr = facing_y(fn); R3 = fr.to_3x3()
        B.blob(fp + R3 @ Vector((0.012, 0, 0)), 1.0, M, c3, 'Head', scale=(0.052, 0.008, 0.026), rot=fr, segs=12, rings=6)
        B.blob(fp + R3 @ Vector((-0.05, 0, 0)), 1.0, M, c3, 'Head', scale=(0.016, 0.007, 0.026), rot=fr, segs=8, rings=5)
        B.blob(fp + R3 @ Vector((0.04, 0.006, 0.006)), 0.006, M, c, 'Head', segs=6, rings=4)
    elif kind == 'beanie':      # knit beanie with folded cuff and a little label
        hem = lambda a: reg(a, 1.08, 1.28, 1.38)
        rib = lambda co, n: shade(c, 0.05 if int((math.atan2(co.x, co.y - HEAD_C.y) / TAU) * 64 + 100) % 2 == 0 else -0.05)
        head_shell(B, M, c, hem=hem, out=lambda ph: 0.062 + 0.012 * max(0.0, 1 - ph / 0.6), thick=0.03, segs=24, nrow=5, colfn=rib)
        head_shell(B, M, c, start=lambda a: hem(a) - 0.26, hem=lambda a: hem(a) + 0.02, out=0.085, thick=0.03, segs=24, nrow=2, colfn=rib)
        lp, ln = head_pt(0.55, 1.12, 0.1)
        fr = facing_y(ln)
        B.blob(lp, 1.0, M, c2, 'Head', scale=(0.04, 0.007, 0.028), rot=fr, segs=10, rings=6)
        B.blob(lp + ln * 0.004, 1.0, M, c3, 'Head', scale=(0.026, 0.005, 0.014), rot=fr, segs=8, rings=5)
    elif kind in ('straw', 'sunhat'):
        crown_h = 0.98 if kind == 'straw' else 1.0
        weave = lambda co, n: shade(c, 0.05 if (int(math.atan2(co.x, co.y - HEAD_C.y) * 14 + 100) + int(co.z / 0.02 + 100)) % 2 == 0 else -0.04)
        head_shell(B, M, c, hem=lambda a: crown_h, out=lambda ph: 0.075 - 0.03 * max(0.0, 1 - ph / 0.5) + 0.02 * ph / crown_h, thick=0.03, segs=24, nrow=5, colfn=weave)
        ext = 0.13 if kind == 'straw' else 0.16
        def brim(u, v):
            a = TAU * u
            base, n = head_pt(a, crown_h, 0.09)
            h = Vector((math.sin(a), math.cos(a), 0))
            return base + h * ext * v - Vector((0, 0, 0.012 + 0.04 * v * v)), Vector((0, 0, 1))
        B.sheet(brim, 24, 3, 0.016, M, c, 'Head', closed_u=True, gap=-0.008, edge=0.35, colfn=weave)
        head_shell(B, M, c2, start=lambda a: crown_h - 0.2, hem=lambda a: crown_h - 0.02, out=0.098, thick=0.022, segs=24, nrow=1)
        bp, bn = head_pt(-1.75, crown_h - 0.12, 0.11)
        fr = facing_y(bn)
        for s in (-1, 1):
            B.blob(bp + fr.to_3x3() @ Vector((s * 0.045, 0, 0.012)), 1.0, M, c2, 'Head', scale=(0.045, 0.014, 0.026), rot=fr @ Matrix.Rotation(s * math.radians(18), 4, 'Y'), segs=10, rings=6)
            B.capsule(bp, bp + fr.to_3x3() @ Vector((s * 0.03, 0.01, -0.07)), 0.014, 0.017, M, c2, 'Head', segs=8, flat=0.45)
        B.blob(bp, 0.018, M, shade(c2, -0.1), 'Head', segs=8, rings=6)
    elif kind == 'beret':
        tp, tn = head_pt(0.35, 0.3, 0.012)
        B.blob(tp, 1.0, M, c, 'Head', scale=(0.3, 0.29, 0.085), rot=Matrix.Rotation(math.radians(-14), 4, 'Y') @ Matrix.Rotation(math.radians(6), 4, 'X'), segs=20, rings=8,
               colfn=lambda co, n: shade(c, -0.08 * (1 - n.z)))
        B.capsule(tp + Vector((0, 0, 0.07)), tp + Vector((0.005, 0, 0.1)), 0.008, 0.006, M, shade(c, -0.15), 'Head', segs=6, rings=2)


# ---------------------------------------------------------------- shoes
def shoes(B, kind, M_SHOE, M_ACC, col, col2, skin_v, socks=None, M_SKIN='CH_Skin'):
    """Chunky toy shoes (all on the Foot bone): a thick soft sole, a rounded upper and a big round toe."""
    vert = Matrix.Rotation(math.radians(90), 4, 'Y') @ Matrix.Rotation(math.radians(90), 4, 'X')
    for s, side in ((-1, 'Left'), (1, 'Right')):
        x = s * LEG_X; W = side + 'Foot'
        if kind == 'sandals':
            B.blob((x, 0.04, 0.022), 1.0, M_SHOE, col, W, scale=(0.072, 0.134, 0.022), segs=16, rings=6)
            B.blob((x, 0.04, 0.054), 1.0, M_SKIN, skin_v, W, scale=(0.058, 0.105, 0.036), segs=10, rings=6)
            B.blob((x, 0.113, 0.048), 1.0, M_SKIN, skin_v, W, scale=(0.054, 0.042, 0.028), segs=10, rings=6)
            for yy in (0.03, 0.1):
                B.ring((x, yy, 0.044), 0.06, 0.012, M_SHOE, shade(col, -0.08), W, rot=vert, segs=12, tsegs=5, a0=math.radians(-10), a1=math.radians(190))
            B.ring((x, -0.012, 0.085), 0.052, 0.01, M_SHOE, shade(col, -0.08), W, segs=14, tsegs=5)
        elif kind == 'boots':
            B.blob((x, 0.04, 0.026), 1.0, M_ACC, col2, W, scale=(0.077, 0.142, 0.026), segs=16, rings=6)
            B.rbox((x, 0.02, 0.085), (0.138, 0.2, 0.12), M_SHOE, col, W, bevel=0.052)
            B.blob((x, 0.112, 0.068), 1.0, M_SHOE, shade(col, 0.07), W, scale=(0.07, 0.078, 0.055), segs=12, rings=7)
            B.capsule((x, -0.002, 0.1), (x, -0.002, 0.185), 0.072, 0.071, M_SHOE, col, W, segs=12, rings=2)
            B.capsule((x, -0.002, 0.178), (x, -0.002, 0.2), 0.076, 0.076, M_SHOE, shade(col, -0.12), W, segs=12, rings=2, mid=1)
            for k in range(3):
                B.capsule((x - 0.026, 0.072 - k * 0.026, 0.115 + k * 0.022), (x + 0.026, 0.072 - k * 0.026, 0.115 + k * 0.022), 0.0078, 0.0078, M_ACC, shade(col2, 0.05), W, segs=6, rings=2, mid=1)
        elif kind == 'sneakers':
            B.blob((x, 0.04, 0.03), 1.0, M_ACC, col2, W, scale=(0.076, 0.14, 0.03), segs=16, rings=6)
            B.rbox((x, 0.016, 0.085), (0.136, 0.196, 0.105), M_SHOE, col, W, bevel=0.046)
            B.blob((x, 0.115, 0.06), 1.0, M_ACC, col2, W, scale=(0.068, 0.066, 0.046), segs=12, rings=7)
            B.capsule((x, -0.006, 0.11), (x, -0.006, 0.15), 0.066, 0.066, M_SHOE, col, W, segs=12, rings=2, mid=1)
            for k in range(3):
                B.capsule((x - 0.024, 0.074 - k * 0.024, 0.108 + k * 0.018), (x + 0.024, 0.074 - k * 0.024, 0.108 + k * 0.018), 0.0078, 0.0078, M_ACC, col2, W, segs=6, rings=2, mid=1)
            B.blob((x + s * 0.068, 0.02, 0.075), 1.0, M_ACC, col2, W, scale=(0.006, 0.045, 0.018), segs=8, rings=5)
        else:                           # rounded shoes with a strap
            B.blob((x, 0.038, 0.023), 1.0, M_ACC, col2, W, scale=(0.073, 0.136, 0.023), segs=16, rings=6)
            B.rbox((x, 0.022, 0.066), (0.132, 0.2, 0.085), M_SHOE, col, W, bevel=0.038)
            B.blob((x, 0.108, 0.055), 1.0, M_SHOE, col, W, scale=(0.068, 0.076, 0.047), segs=12, rings=7)
            B.ring((x, 0.045, 0.076), 0.064, 0.009, M_SHOE, shade(col, -0.14), W, rot=vert, segs=10, tsegs=5, a0=math.radians(12), a1=math.radians(168))
        if socks:
            sc = C(socks[0]); st = C(socks[1]) if len(socks) > 1 and socks[1] else None
            def sf(co, n, sc=sc, st=st):
                if st and (0.17 < co.z < 0.183 or 0.192 < co.z < 0.204): return st
                return sc
            B.capsule((x, 0, 0.1), (x, 0, 0.21), 0.055, 0.055, M_ACC, sc, side + 'LowerLeg', segs=10, rings=2, colfn=sf)


# ---------------------------------------------------------------- the character
def make_character(spec, player=False):
    """spec: dict of look parameters (see CAST / folk()).  Returns (armature, mesh)."""
    cid = spec['id']
    arm = build_armature(cid)
    B = Body()
    M_SKIN, M_HAIR, M_TOP, M_BOT, M_SHOE, M_FACE, M_ACC = ('CH_Skin_' + cid, 'CH_Hair_' + cid, 'CH_Cloth_%s_top' % cid, 'CH_Cloth_%s_bottom' % cid,
                                                         'CH_Shoe_' + cid, 'CH_Face', 'CH_Acc_' + cid)
    V = (lambda c: WHITE) if player else (lambda c: C(c))
    skin = C(SKINS.get(spec.get('skin', 'light'), spec.get('skin', '#EDBE9D')))
    skin_v = WHITE if player else skin
    top_c = C(spec.get('top', '#E7DFCF')); bot_c = C(spec.get('bottom', '#3E4C63')); shoe_c = C(spec.get('shoes', '#6B4A35'))
    hair_c = C(spec.get('hair_color', '#5E3B26'))
    top_v, bot_v, shoe_v = V(top_c), V(bot_c), V(shoe_c)
    top_fn = None if player else spec.get('top_pattern')
    build = spec.get('build', 1.0)
    T = Torso(build, spec.get('belly', 0.0))
    bt = spec.get('bottom_type', 'pants')
    waist = 0.495

    # ------------- head, face, hair, hat
    head(B, spec, skin_v, M_SKIN, M_FACE, player)
    if spec.get('hair', 'bob') != 'bald' and not player:
        hair(B, spec.get('hair', 'bob'), M_HAIR, hair_c, hat=spec.get('hat'), M_ACC=M_ACC, acc=spec.get('hair_acc'), seed=len(cid))
    fh = spec.get('facial') or []
    if 'mustache' in fh:
        mc = C(spec.get('beard_color', spec.get('hair_color', '#BBB'))); mcol = hair_col(mc)
        for s in (-1, 1):
            p0, _ = face_pt(s * 0.004, EYE_Z - 0.06, 0.012); p1, _ = face_pt(s * 0.045, EYE_Z - 0.066, 0.02)
            p2, n2 = face_pt(s * 0.082, EYE_Z - 0.07, 0.016)
            B.lock([p0, p1, p2, p2 + Vector((s * 0.012, 0.0, 0.022))], 0.034, M_HAIR, WHITE, 'Head', thick=0.62, root=0.95, colfn=mcol, steps=8)
    if 'beard' in fh:
        bc = C(spec.get('beard_color', spec.get('hair_color', '#BBB')))
        p, n = face_pt(0, EYE_Z - 0.16, 0.0)
        B.blob(p + Vector((0, 0.005, 0.01)), 1.0, M_HAIR, bc, 'Head', scale=(0.17, 0.1, 0.085), segs=16, rings=8, colfn=hair_col(bc))
    if spec.get('glasses'):
        gc = C(spec.get('glasses_color', '#5A4238'))
        ctrs = []
        for s in (-1, 1):
            p, n = face_pt(s * EYE_X, EYE_Z, 0.018)
            nf = (n + Vector((0, 0.9, 0))).normalized()
            B.ring(p, 0.066, 0.0065, M_ACC, gc, 'Head', rot=facing_z(nf), segs=18, tsegs=5)
            ctrs.append((p, nf))
            tp0 = p + Vector((s * 0.058, -0.01, 0.01)); tp1, _ = head_pt(s * 1.5, 1.5, 0.012)
            B.capsule(tp0, tp1, 0.0055, 0.005, M_ACC, gc, 'Head', segs=6, rings=2, mid=1)
        b0 = ctrs[0][0] + Vector((0.058, 0, 0.012)); b1 = ctrs[1][0] + Vector((-0.058, 0, 0.012))
        B.lock([b0, (b0 + b1) / 2 + Vector((0, 0.012, 0.012)), b1], 0.006, M_ACC, gc, 'Head', thick=1.0, steps=5, segs=6, root=1.0)
    if spec.get('hat'):
        hat(B, spec['hat'], M_ACC, spec.get('hat_color', '#3E4C63'), spec.get('hat2'), spec.get('hat3'))

    # ------------- torso: one smooth lathe, top above the waist, bottom below
    def tmat(cen):
        if bt == 'dress' or cen.z > waist: return (M_TOP, top_v, top_fn)
        return (M_BOT, bot_v, None)
    rows = []
    for z, r in zip(T.zs, T.rs):
        rows.append([T.raw(TAU * k / 22, z) for k in range(22)])
    rows[0] = [Vector((0, 0, T.zs[0]))] * 22; rows[-1] = [Vector((0, 0, T.zs[-1]))] * 22
    tb = grid_bm(rows); bmesh.ops.recalc_face_normals(tb, faces=tb.faces)
    B.add(tb, M_TOP, top_v, torso_weights, matfn=tmat)

    # ------------- arms
    sleeves = spec.get('sleeves', 'long')
    outer = spec.get('cardigan') or spec.get('jacket')
    sl_m, sl_c, sl_fn = (M_ACC, C(outer), knit(C(outer)) if spec.get('cardigan') else None) if outer else (M_TOP, top_v, top_fn)
    if outer: sleeves = 'long'
    cuff_c = C(spec.get('cuff', shade(sl_c, -0.07) if not player or outer else WHITE))
    for s, side in ((-1, 'Left'), (1, 'Right')):
        aw = arm_w(side); z = ARM_Z
        def X(x): return (s * x, 0, z)
        if sleeves == 'long':
            B.capsule(X(0.105), X(0.384), 0.053 * build ** 0.5, 0.046, sl_m, sl_c, aw, segs=10, rings=2, mid=5, colfn=sl_fn)
            if outer and spec.get('hood_cuffs'):
                B.capsule(X(0.385), X(0.404), 0.046, 0.046, M_TOP, top_v, aw, segs=10, rings=2, mid=1)
            B.capsule(X(0.37), X(0.392), 0.05, 0.05, sl_m, cuff_c if not outer else shade(sl_c, -0.06), aw, segs=10, rings=2, mid=1)
        elif sleeves == 'rolled':
            B.capsule(X(0.105), X(0.29), 0.053 * build ** 0.5, 0.05, M_TOP, top_v, aw, segs=10, rings=2, mid=4, colfn=top_fn)
            B.capsule(X(0.275), X(0.315), 0.058, 0.058, M_TOP, shade(top_v, -0.05) if not player else WHITE, aw, segs=10, rings=2, mid=1)
            B.capsule(X(0.3), X(0.395), 0.043, 0.041, M_SKIN, skin_v, aw, segs=10)
        elif sleeves in ('short', 'puff'):
            if sleeves == 'puff':
                B.blob(X(0.17), 1.0, M_TOP, top_v, aw, scale=(0.08, 0.068, 0.07), segs=10, rings=7, colfn=top_fn)
            else:
                B.capsule(X(0.105), X(0.225), 0.058, 0.056, M_TOP, top_v, aw, segs=10, rings=2, mid=2, colfn=top_fn)
            B.capsule(X(0.215), X(0.24), 0.058, 0.058, M_TOP, shade(top_v, -0.06) if not player else WHITE, aw, segs=10, rings=2, mid=1)
            B.capsule(X(0.2), X(0.395), 0.044, 0.041, M_SKIN, skin_v, aw, segs=10, rings=2, mid=4)
        else:
            B.capsule(X(0.12), X(0.395), 0.046, 0.041, M_SKIN, skin_v, aw, segs=10, rings=2, mid=4)
        # mitten hand + thumb
        B.blob((s * 0.442, 0.004, z - 0.004), 1.0, M_SKIN, skin_v, side + 'Hand', scale=(0.054, 0.04, 0.05), segs=10, rings=7)
        B.blob((s * 0.418, 0.036, z + 0.006), 1.0, M_SKIN, skin_v, side + 'Hand', scale=(0.026, 0.02, 0.02), segs=8, rings=6)

    # ------------- legs
    bare = bt in ('skirt', 'dress', 'shorts', 'cargo', 'overall_shorts')
    leg_c = C(spec['tights']) if spec.get('tights') else skin_v
    leg_m = M_ACC if spec.get('tights') else M_SKIN
    socks = spec.get('socks')
    for s, side in ((-1, 'Left'), (1, 'Right')):
        x = s * LEG_X; lw = leg_w(side)
        if bt in ('pants', 'rolled'):
            zb = 0.105 if bt == 'pants' else 0.175
            B.capsule((x, 0, 0.5), (x, 0, zb), 0.08 * build ** 0.5, 0.07 if bt == 'pants' else 0.072, M_BOT, bot_v, lw, segs=10, rings=2, mid=5)
            if bt == 'rolled':
                B.capsule((x, 0, zb - 0.005), (x, 0, zb + 0.03), 0.079, 0.079, M_BOT, V(shade(bot_c, 0.22)), lw, segs=10, rings=2, mid=1)
                if not socks: B.capsule((x, 0, 0.2), (x, 0, 0.08), 0.047, 0.047, leg_m, leg_c, lw, segs=10, rings=2, mid=2)
        elif bt in ('shorts', 'cargo', 'overall_shorts'):
            B.capsule((x, 0, 0.5), (x, 0, 0.315), 0.086 * build ** 0.5, 0.084, M_BOT, bot_v, lw, segs=10, rings=2, mid=3)
            B.capsule((x, 0, 0.3), (x, 0, 0.33), 0.087, 0.087, M_BOT, V(shade(bot_c, 0.15 if bt == 'overall_shorts' else -0.06)), lw, segs=10, rings=2, mid=1)
            B.capsule((x, 0, 0.34), (x, 0, 0.08), 0.051, 0.047, leg_m, leg_c, lw, segs=10, rings=2, mid=4)
            if bt == 'cargo':
                pc = V(shade(bot_c, 0.06))
                B.rbox((x + s * 0.08, 0.0, 0.395), (0.024, 0.085, 0.085), M_BOT, pc, lw, bevel=0.011)
                B.rbox((x + s * 0.09, 0.0, 0.435), (0.016, 0.09, 0.03), M_BOT, V(shade(bot_c, -0.08)), lw, bevel=0.007)
        else:
            B.capsule((x, 0, 0.46), (x, 0, 0.08), 0.056, 0.048, leg_m, leg_c, lw, segs=10, rings=2, mid=5)
    shoes(B, spec.get('shoe_type', 'shoes'), M_SHOE, M_ACC, shoe_v, C(spec.get('sole', '#F1E6D0')), skin_v, socks=socks, M_SKIN=M_SKIN)
    # ------------- skirt / dress
    if bt in ('skirt', 'dress'):
        hem = spec.get('hem', 0.3); flare = spec.get('flare', 0.215) * build ** 0.5
        env = skirt_env(T, hem, flare)
        sk_m, sk_c, sk_fn = (M_TOP, top_v, top_fn) if bt == 'dress' else (M_BOT, bot_v, None if player else spec.get('bottom_pattern'))
        prof = []
        for i in range(8):
            zz = lerp(0.53, hem, i / 7); prof.append(zz)
        rows = [[env.pt(TAU * k / 28, zz, -0.006 if i == 0 else 0.0)[0] for k in range(28)] for i, zz in enumerate(prof)]
        rows.append([env.pt(TAU * k / 28, hem - 0.008, -0.006)[0] for k in range(28)])
        rows.append([env.pt(TAU * k / 28, hem + 0.01, -0.02)[0] for k in range(28)])
        st = grid_bm(rows, closed_u=True); orient_out(st, lambda p: Vector((0, 0, p.z)))
        B.add(st, sk_m, sk_c, skirt_w(hem), colfn=sk_fn)
    # ------------- garments
    sk_env = skirt_env(T, 0.27, 0.205)

    def band(env, z0, z1, mat, col, out=0.008, w=torso_weights, segs=22, colfn=None):
        prof = [(z1, -0.004), (z1 + 0.002, out * 0.75), (z1 - 0.003, out), (z0 + 0.003, out), (z0 - 0.002, out * 0.75), (z0, -0.004)]
        rows = [[env.pt(TAU * k / segs, zz, o)[0] for k in range(segs)] for zz, o in prof]
        t = grid_bm(rows, closed_u=True); orient_out(t, lambda p: Vector((0, 0, p.z)))
        B.add(t, mat, col, w, colfn=colfn)

    def tpanel(a_fn, z0, z1, out, thick, mat, col, nu=8, nv=5, env=None, w=torso_weights, colfn=None, uvcol=None, edge=0.22, closed=False):
        env = env or T
        B.sheet(lambda u, v: env.pt(a_fn(u, v), lerp(z0, z1, v), out), nu, nv, thick, mat, col, w, colfn=colfn, uvcol=uvcol, edge=edge, closed_u=closed)

    # belt / waistband
    if spec.get('belt'):
        bc = C(spec['belt'])
        bo = 0.03 if (spec.get('overalls') or spec.get('apron')) else 0.011
        band(T, 0.478, 0.512, M_ACC, bc, out=bo)
        p, n = T.pt(0.0, 0.495, bo + 0.007)
        B.rbox(p, (0.045, 0.012, 0.038), M_ACC, hexc('#D8B25A'), torso_weights, bevel=0.006)
        B.rbox(p + Vector((0, 0.004, 0)), (0.026, 0.012, 0.02), M_ACC, shade(bc, -0.1), torso_weights, bevel=0.004)
    elif bt in ('pants', 'rolled', 'shorts', 'cargo') and not spec.get('overalls'):
        band(T, 0.482, 0.508, M_BOT, V(shade(bot_c, -0.06)), out=0.006)

    # collars & neck things
    col_kind = spec.get('collar')
    colc = C(spec.get('collar_color', top_c)) if not player else WHITE
    colm = M_ACC if spec.get('collar_color') else M_TOP
    if col_kind in ('shirt', 'peter'):
        for s in (-1, 1):
            if col_kind == 'shirt':
                af = lambda u, v, s=s: s * lerp(0.05, lerp(0.95, 0.42, v), u)
                zf = (0.79, 0.69)
            else:
                af = lambda u, v, s=s: s * lerp(0.04, lerp(0.95, 0.6, v) - 0.25 * math.sin(math.pi * u) * v, u)
                zf = (0.79, 0.715)
            tpanel(af, zf[0], zf[1], 0.004, 0.01, colm, colc, nu=5, nv=3, w='UpperChest')
    elif col_kind == 'hood':
        hcol_ = C(spec.get('hood_color', top_c)) if not player else WHITE
        hm = M_TOP if not spec.get('hood_color') else M_ACC
        B.ring((0, -0.004, 0.783), 0.077, 0.03, hm, hcol_, 'UpperChest', segs=16, tsegs=6, sy=0.92)
        B.blob((0, -0.098, 0.79), 1.0, hm, hcol_, 'UpperChest', scale=(0.13, 0.065, 0.075), segs=14, rings=8)
        B.blob((0, -0.115, 0.805), 1.0, hm, shade(hcol_, -0.1), 'UpperChest', scale=(0.08, 0.03, 0.04), segs=10, rings=6)
        sc = C(spec.get('string', '#CDBFA4'))
        for s in (-1, 1):
            p0, _ = T.pt(s * 0.3, 0.765, 0.03); p1, n1 = T.pt(s * 0.22, 0.66, 0.012)
            B.capsule(p0, p1, 0.0065, 0.0065, M_ACC, sc, torso_weights, segs=6, rings=2, mid=2)
            B.capsule(p1, p1 - Vector((0, 0, 0.018)), 0.011, 0.011, M_ACC, shade(sc, -0.15), torso_weights, segs=8, rings=2, mid=1)
    elif col_kind == 'sailor':
        sc = C(spec.get('collar_color', '#3E5A8A')); trim = hexc('#F6F1E6')
        def scol(u, v, side=False):
            e = min(u, 1 - u, 1 - v) if not side else min(1 - u, 1 - v, u)
            return trim if 0.12 < e < 0.25 else sc
        so = 0.03 if spec.get('overalls') else 0.007
        tpanel(lambda u, v: lerp(math.pi - 1.2, math.pi + 1.2, u), 0.797, 0.61, so, 0.011, M_ACC, sc, nu=8, nv=4, w='UpperChest', uvcol=scol)
        for s in (-1, 1):
            tpanel(lambda u, v, s=s: s * lerp(lerp(0.28, 0.02, v), lerp(1.75, 0.08, v ** 0.75), u), 0.795, 0.665, so + 0.001, 0.011, M_ACC, sc, nu=4, nv=4, w='UpperChest',
                   uvcol=lambda u, v: trim if 0.7 < u < 0.86 and v < 0.85 else sc)
        tc = C(spec.get('tie', '#4F74A8'))
        kp, kn = T.pt(0.0, 0.672, so + 0.016)
        B.blob(kp, 0.02, M_ACC, tc, torso_weights, segs=8, rings=6)
        for s in (-1, 1):
            B.blob(kp + Vector((s * 0.03, 0.002, 0.006)), 1.0, M_ACC, tc, torso_weights, scale=(0.03, 0.012, 0.018), segs=10, rings=6)
            B.capsule(kp, kp + Vector((s * 0.02, 0.012, -0.055)), 0.012, 0.016, M_ACC, tc, torso_weights, segs=8, flat=0.45)
    elif col_kind == 'round':
        band(T, 0.765, 0.785, colm, colc, out=0.006, w='UpperChest')
    if spec.get('neckerchief'):
        nc = C(spec['neckerchief'])
        B.ring((0, 0.0, 0.79), 0.068, 0.023, M_ACC, nc, 'UpperChest', segs=18, tsegs=7, sy=0.9)
        kp, kn = T.pt(0.0, 0.755, 0.04)
        B.blob(kp, 1.0, M_ACC, shade(nc, -0.06), 'UpperChest', scale=(0.026, 0.022, 0.024), segs=10, rings=6)
        spread = 0.75 if spec.get('kerchief_wide') else 0.4
        for s in (-1, 1):
            tp, _ = T.pt(s * spread * 0.55, 0.68, 0.03)
            B.lock([kp, (kp + tp) / 2 + Vector((0, 0.015, 0)), tp], 0.036, M_ACC, nc, 'UpperChest', thick=0.35, center=Vector((0, 0, 0.68)), root=0.8, steps=6)
    # outer garments
    if spec.get('vest'):
        vc = C(spec['vest'])
        g = lambda v: 0.12 + 0.48 * sstep(0.35, 1.0, v)
        tpanel(lambda u, v: lerp(g(v), TAU - g(v), u), 0.47, 0.78, 0.007, 0.014, M_ACC, vc, nu=20, nv=6, edge=0.08)
        for k in range(3):
            z = 0.52 + k * 0.05; v = (z - 0.47) / 0.31
            p, n = T.pt(-g(v) - 0.05, z, 0.02)
            B.blob(p, 0.0095, M_ACC, shade(vc, -0.3), torso_weights, segs=8, rings=5)
        for s in (-1, 1):
            p, n = T.pt(s * 0.62, 0.535, 0.022)
            B.rbox(p, (0.055, 0.012, 0.012), M_ACC, shade(vc, -0.14), torso_weights, bevel=0.005)
        if spec.get('badge'):
            p, n = T.pt(-0.5, 0.665, 0.022)
            B.blob(p, 1.0, M_ACC, hexc('#F1E6CC'), torso_weights, scale=(0.034, 0.006, 0.014), rot=facing_y(n), segs=10, rings=5)
            B.blob(p + n * 0.004, 1.0, M_ACC, hexc('#8A6A4A'), torso_weights, scale=(0.022, 0.004, 0.0035), rot=facing_y(n), segs=8, rings=4)
    if outer:
        oc = C(outer); cardi = bool(spec.get('cardigan'))
        g = (lambda v: 0.24 + 0.32 * sstep(0.55, 1.0, v)) if cardi else (lambda v: 0.36 + 0.3 * sstep(0.6, 1.0, v))
        zb = 0.43 if cardi else 0.445
        tpanel(lambda u, v: lerp(g(v), TAU - g(v), u), zb, 0.785, 0.01, 0.016, M_ACC, oc, nu=20, nv=6, edge=0.07, colfn=knit(oc) if cardi else None)
        if cardi:
            for k in range(4):
                z = 0.48 + k * 0.065; v = (z - zb) / (0.785 - zb)
                p, n = T.pt(-g(v) - 0.03, z, 0.028)
                B.blob(p, 0.011, M_ACC, hexc('#F4EFE6'), torso_weights, segs=8, rings=5)
        else:
            for s in (-1, 1):       # lapels and patch pockets
                tpanel(lambda u, v, s=s: s * lerp(lerp(0.36, 0.62, v), lerp(0.75, 1.15, v), u), 0.7, 0.785, 0.028, 0.01, M_ACC, shade(oc, 0.06), nu=3, nv=3)
                tpanel(lambda u, v, s=s: s * lerp(0.62, 1.12, u), 0.47, 0.55, 0.026, 0.01, M_ACC, shade(oc, 0.05), nu=4, nv=3)
                tpanel(lambda u, v, s=s: s * lerp(0.6, 1.14, u), 0.548, 0.568, 0.036, 0.008, M_ACC, shade(oc, -0.06), nu=4, nv=1)
    # overalls: bib, straps, buttons, bib pocket
    if spec.get('overalls'):
        oc = bot_c
        tpanel(lambda u, v: lerp(-lerp(0.66, 0.5, v), lerp(0.66, 0.5, v), u), 0.47, 0.69, 0.009, 0.014, M_BOT, bot_v, nu=8, nv=5)
        tpanel(lambda u, v: lerp(-0.26, 0.26, u), 0.585, 0.655, 0.026, 0.008, M_BOT, V(shade(oc, -0.07)), nu=4, nv=3)
        stc = V(shade(oc, -0.12))
        for s in (-1, 1):
            path = [(0.5, 0.672), (0.62, 0.73), (0.85, 0.775), (1.25, 0.792), (1.75, 0.79), (2.2, 0.765), (2.55, 0.69), (2.75, 0.56), (2.82, 0.49)]
            P, N = [], []
            for a, z in path:
                p, n = T.pt(s * a, z, 0.016); P.append(p); N.append(n)
            B.tube(P, N, lambda t: 0.021, M_BOT, stc, torso_weights, thick=0.38, segs=6)
            bp, bn = T.pt(s * 0.46, 0.665, 0.03)
            B.blob(bp, 1.0, M_ACC, hexc('#D8B25A'), torso_weights, scale=(0.017, 0.009, 0.017), rot=facing_y(bn), segs=10, rings=6)
    # aprons
    ap = spec.get('apron')
    if ap:
        ac = C(ap['color']); kind = ap.get('kind', 'bib'); hem = ap.get('hem', 0.285)
        env = skirt_env(T, hem, 0.21 * build ** 0.5)
        if kind == 'bib':
            tpanel(lambda u, v: lerp(-lerp(0.62, 0.48, v), lerp(0.62, 0.48, v), u), 0.5, 0.705, 0.016, 0.012, M_ACC, ac, nu=7, nv=5)
            for s in (-1, 1):
                P, N = [], []
                for a, z in ((0.44, 0.69), (0.5, 0.74), (0.75, 0.78), (1.2, 0.795), (1.8, 0.795), (2.6, 0.79), (3.14, 0.785)):
                    p, n = T.pt(s * a, z, 0.02); P.append(p); N.append(n)
                B.tube(P, N, lambda t: 0.012, M_ACC, shade(ac, -0.08), torso_weights, thick=0.4, segs=6)
        if not spec.get('belt'): band(T, 0.488, 0.512, M_ACC, shade(ac, -0.06), out=0.02)
        for s in (-1, 1):       # bow at the back
            p, n = T.pt(math.pi + s * 0.15, 0.5, 0.035)
            B.blob(p, 1.0, M_ACC, shade(ac, -0.06), torso_weights, scale=(0.032, 0.012, 0.018), segs=8, rings=5)
        B.sheet(lambda u, v: env.pt(lerp(-0.98, 0.98, u), lerp(0.505, hem, v), 0.018), 9, 6, 0.013, M_ACC, ac, skirt_w(hem), edge=0.18,
                colfn=None)
        pk = ap.get('pockets', 1)
        pkc = shade(ac, ap.get('pocket_shade', -0.08))
        if pk == 1:
            B.sheet(lambda u, v: env.pt(lerp(-0.42, 0.42, u), lerp(0.43, 0.33, v), 0.032), 5, 4, 0.01, M_ACC, pkc, skirt_w(hem), edge=0.2)
        elif pk == 2:
            for s in (-1, 1):
                B.sheet(lambda u, v, s=s: env.pt(s * lerp(0.15, 0.68, u), lerp(0.44, 0.35, v), 0.032), 4, 4, 0.01, M_ACC, pkc, skirt_w(hem), edge=0.2)
        if ap.get('print') == 'cup':
            pc = C(ap.get('print_color', '#F1E6CC'))
            cp, cn = env.pt(0.0, 0.395, 0.046)
            fr = facing_y(cn); R3 = fr.to_3x3(); W_ = skirt_w(hem)
            B.blob(cp, 1.0, M_ACC, pc, W_, scale=(0.026, 0.006, 0.02), rot=fr, segs=10, rings=5)
            B.ring(cp + R3 @ Vector((0.03, 0.0, 0.004)), 0.011, 0.0042, M_ACC, pc, W_, rot=fr @ Matrix.Rotation(math.radians(90), 4, 'X'), segs=10, tsegs=5)
            B.blob(cp + R3 @ Vector((0, 0.0, -0.024)), 1.0, M_ACC, pc, W_, scale=(0.04, 0.005, 0.006), rot=fr, segs=10, rings=4)
            for k in (-1, 1):
                q0 = cp + R3 @ Vector((k * 0.01, 0.002, 0.03)); q1 = cp + R3 @ Vector((k * 0.01 + 0.006, 0.002, 0.045)); q2 = cp + R3 @ Vector((k * 0.01 - 0.003, 0.002, 0.06))
                B.lock([q0, q1, q2], 0.0042, M_ACC, pc, W_, thick=1.0, steps=5, segs=5, root=1.0, center=cp - cn * 0.1)
        if ap.get('flowers'):
            for k, (a, h) in enumerate(((0.38, 0.06), (0.5, 0.04), (-0.45, 0.05))):
                p, n = env.pt(a, 0.44 + h * 0.5, 0.04)
                st = p - Vector((0, 0, 0.04))
                B.capsule(st, p, 0.004, 0.004, M_ACC, hexc('#5E8A4A'), skirt_w(hem), segs=5, rings=1, mid=1)
                for j in range(5):
                    aa = TAU * j / 5
                    B.blob(p + Vector((math.cos(aa) * 0.011, 0.004, math.sin(aa) * 0.011)), 1.0, M_ACC, hexc('#FBF7EE'), skirt_w(hem), scale=(0.009, 0.004, 0.009), segs=6, rings=4)
                B.blob(p + Vector((0, 0.007, 0)), 0.006, M_ACC, hexc('#F2C14E'), skirt_w(hem), segs=6, rings=4)
    # satchel / crossbody bag
    if spec.get('bag'):
        bc = C(spec['bag']); side = spec.get('bag_side', -1)
        path = [(-1.45, 0.53), (-0.85, 0.56), (-0.25, 0.62), (0.3, 0.68), (0.75, 0.735), (1.15, 0.775), (1.57, 0.79), (1.95, 0.775), (2.4, 0.72), (2.9, 0.65), (3.6, 0.58), (4.3, 0.54), (4.78, 0.53)]
        P, N = [], []
        for a, z in path:
            aa = a if side < 0 else -a
            p, n = T.pt(aa, z, 0.02 + (0.01 if z > 0.74 else 0.0)); P.append(p); N.append(n)
        B.tube(P, N, lambda t: 0.02, M_ACC, shade(bc, -0.12), torso_weights, thick=0.36, segs=6)
        c = Vector((side * 0.19, 0.085, 0.46)); rz = Matrix.Rotation(side * math.radians(40), 4, 'Z'); R3 = rz.to_3x3()
        B.rbox(c, (0.062, 0.17, 0.14), M_ACC, bc, 'Hips', bevel=0.03, rot=rz)
        B.rbox(c + R3 @ Vector((side * 0.026, 0.0, 0.03)), (0.022, 0.176, 0.09), M_ACC, shade(bc, -0.08), 'Hips', bevel=0.011, rot=rz)
        B.blob(c + R3 @ Vector((side * 0.04, 0.0, 0.0)), 1.0, M_ACC, hexc('#D8B25A'), 'Hips', scale=(0.006, 0.014, 0.014), segs=8, rings=5, rot=rz)
    # extras
    ex = spec.get('extras', [])
    if 'rope' in ex:
        rc = hexc('#D8C49A')
        rope = lambda co, n: shade(rc, 0.06 if int((math.atan2(co.z - 0.45, co.y - 0.12)) * 5 + 100) % 2 == 0 else -0.08)
        for k in range(2):
            B.ring((0.165 + k * 0.008, 0.105, 0.43 - k * 0.014), 0.042 - k * 0.004, 0.011, M_ACC, rc, 'Hips', rot=Matrix.Rotation(math.radians(90), 4, 'Y') @ Matrix.Rotation(math.radians(15), 4, 'X'), segs=14, tsegs=5, colfn=rope)
    if 'duck' in ex:
        dp = Vector((0.16, 0.135, 0.445)); dc = hexc('#F7F2E6'); k_ = 1.45
        B.blob(dp, 1.0, M_ACC, dc, 'Hips', scale=(0.036 * k_, 0.042 * k_, 0.03 * k_), segs=10, rings=6)
        B.blob(dp + Vector((0, 0.03, 0.035)) * k_, 0.024 * k_, M_ACC, dc, 'Hips', segs=8, rings=6)
        B.blob(dp + Vector((0, 0.056, 0.03)) * k_, 1.0, M_ACC, hexc('#F0A040'), 'Hips', scale=(0.012 * k_, 0.012 * k_, 0.006 * k_), segs=8, rings=5)
        for s in (-1, 1):
            B.blob(dp + Vector((s * 0.012, 0.048, 0.043)) * k_, 0.0045 * k_, M_FACE, hexc('#2A1A12'), 'Hips', segs=6, rings=4)
        B.blob(dp + Vector((-0.036, -0.01, 0.0)) * k_, 1.0, M_ACC, shade(dc, -0.05), 'Hips', scale=(0.012 * k_, 0.03 * k_, 0.02 * k_), segs=8, rings=5)
        B.ring(dp + Vector((0, -0.01, 0.075)), 0.014, 0.004, M_ACC, hexc('#D8B25A'), 'Hips', rot=Matrix.Rotation(math.radians(90), 4, 'Y'), segs=10, tsegs=5)
    if spec.get('necklace'):
        for k in range(9):
            a = lerp(-0.85, 0.85, k / 8)
            p, n = T.pt(a, 0.765 - 0.025 * math.cos(a * 1.8), 0.012)
            B.blob(p, 0.0085, M_ACC, C(spec['necklace']), 'UpperChest', segs=6, rings=4)
    body = B.finish(cid + '_Mesh', arm)
    return arm, body


# ---------------------------------------------------------------- the cast
CAST = [
    # fabric shop: grey back bun, glasses, cardigan, long skirt
    dict(id='maggie', age='old', skin='fair', hair='bun', hair_color='#D9D6D0', top='#E9DDC4', collar='peter', collar_color='#F6F1E6', cardigan='#B07A86',
         bottom='#4F5A6E', bottom_type='skirt', hem=0.2, shoes='#5A3A2A', shoe_type='shoes', glasses=True, necklace='#F4EFE6', build=1.06, lashes=True,
         socks=('#F1EBDD',)),
    # baker = ref "cafe girl": bun + headband bow, brown apron with a coffee cup, blue neckerchief, rolled jeans
    dict(id='rosa', skin='tan', hair='bun_top', hair_color='#5B3826', hair_acc='#F1E6CF', top='#F2E9D8', sleeves='rolled', neckerchief='#5D7FA8',
         apron=dict(color='#8A5A3B', kind='bib', print='cup', pockets=1, hem=0.3), bottom='#6E8DB5', bottom_type='rolled', shoes='#6E4630', shoe_type='shoes',
         socks=('#F4EFE6',), mouth='open', lashes=True, build=1.04),
    # florist = ref "grandma": grey top bun, round glasses, green apron with pockets, tan skirt
    dict(id='evelyn', age='old', skin='light', hair='grandma_bun', hair_color='#CFCBC4', top='#F1E8D6', collar='round', sleeves='long',
         apron=dict(color='#6F8A5A', kind='bib', pockets=2, hem=0.3, flowers=True, pocket_shade=0.08), bottom='#C9A77C', bottom_type='skirt', hem=0.22,
         shoes='#7A4E33', shoe_type='shoes', socks=('#F4EFE6',), glasses=True, glasses_color='#4A3A32', lashes=True, build=0.98),
    # community organiser: auburn shoulder hair, striped top
    dict(id='nora', skin='light', hair='shoulder', hair_color='#8C4A2F', top='#F3EFE6', top_stripes=('#F3EFE6', '#2F4A6E'), sleeves='long',
         bottom='#4A5F80', bottom_type='rolled', shoes='#E8E2D6', shoe_type='sneakers', sole='#FFFFFF', socks=('#F4EFE6',), lashes=True, bag='#C99B3A', build=1.0),
    # retired fisherman = ref "fisherman": fish cap, cream hoodie, teal denim overalls, belt, satchel, rope, boots, grey stubble
    dict(id='hal', age='old', skin='light', hair='messy', hair_color='#B9B3AA', brow='#A39C92', stubble='#A8A29A', hat='cap', hat_color='#EEE7D6',
         hat2='#33456B', hat3='#33456B', top='#EFE6D2', collar='hood', sleeves='long', overalls=True, bottom='#5F7E86', bottom_type='rolled',
         belt='#7A5236', shoes='#7C7A4E', shoe_type='boots', sole='#EDE3CC', bag='#8A5A3B', bag_side=-1, extras=['rope'], build=1.1),
    # bookshop: glasses, gingham shirt, waistcoat
    dict(id='daniel', skin='deep', hair='short_m', hair_color='#1E1916', top='#E9EEF2', top_gingham='#7F9CC0', collar='shirt', vest='#7D6A50',
         bottom='#B8A582', bottom_type='pants', shoes='#4A3324', shoe_type='shoes', glasses=True, glasses_color='#2B2B2B', build=1.0),
    # painter: silver pixie, red beret, mustard neckerchief
    dict(id='june', age='old', skin='light', hair='pixie', hair_color='#CBC8C2', top='#C9B48C', sleeves='rolled', hat='beret', hat_color='#B4404F',
         neckerchief='#E8C27A', bottom='#3D4A44', bottom_type='rolled', shoes='#7A3D33', shoe_type='shoes', socks=('#E8C27A',), lashes=True, build=0.95),
    # postmistress: white curls, navy polka-dot dress, pink cardigan, glasses, handbag
    dict(id='bea', age='old', skin='fair', hair='curly', hair_color='#E6E2DA', top='#3A4F6D', top_dots='#F2EDE2', bottom='#3A4F6D', bottom_type='dress',
         cardigan='#C98D8F', hem=0.24, shoes='#2A2420', shoe_type='shoes', socks=('#F4EFE6',), glasses=True, glasses_color='#9C5A6A', bag='#8C6A4E', bag_side=1,
         lashes=True, build=1.08),
    # furniture shop: black ponytail, teal top, gold necklace
    dict(id='priya', skin='brown', hair='ponytail', hair_color='#1E1916', hair_acc='#C99B3A', top='#2F6E6A', sleeves='rolled', collar='round',
         bottom='#262B33', bottom_type='pants', shoes='#C99B3A', shoe_type='shoes', necklace='#F2C14E', lashes=True, build=0.97),
    # grocer = ref "shopkeeper": sandy wavy hair, big mustache, green vest + badge, red neckerchief, beige waist apron, satchel, boots
    dict(id='tom', skin='tan', hair='wavy_m', hair_color='#C9A06A', facial=['mustache'], beard_color='#B88A55', stubble='#B88A70', brow='#9A7448',
         top='#F1E8D6', sleeves='rolled', vest='#5F7F57', badge=True, neckerchief='#C2533F', kerchief_wide=True,
         apron=dict(color='#E3D3B5', kind='waist', pockets=1, hem=0.29), belt='#6B4630', bottom='#5A3D2C', bottom_type='pants',
         shoes='#7A4E33', shoe_type='boots', sole='#E9DCC3', bag='#8A5A3B', bag_side=-1, build=1.1, belly=0.08),
    # clothing shop: honey bob, white peter-pan collar, pleated skirt
    dict(id='grace', skin='light', hair='bob', hair_color='#C8A66E', top='#C9877F', collar='peter', collar_color='#FFFFFF', sleeves='puff',
         bottom='#F2F1ED', bottom_type='skirt', hem=0.27, shoes='#C9877F', shoe_type='shoes', socks=('#FFFFFF',), necklace='#F4EFE6', lashes=True, build=0.98),
    # park regular: sunhat, cardigan, glasses, white mustache
    dict(id='walter', age='old', skin='fair', hair='receding_m', hair_color='#C9C5BE', facial=['mustache'], beard_color='#E6E2DA', brow='#BDB7AC',
         top='#8C9A7A', collar='shirt', collar_color='#EDE7DA', cardigan='#8C7A5A', bottom='#3E4C63', bottom_type='pants', shoes='#3B2A20', shoe_type='shoes',
         glasses=True, hat='sunhat', hat_color='#E8DCC0', hat2='#5F7F57', build=1.05),
    # the customisable player: colours come from material tints (vertex colours are white)
    dict(id='player', skin='light', hair='shoulder', hair_color='#5E3B26', top='#E7DFCF', collar='round', sleeves='long', bottom='#3E4C63', bottom_type='rolled',
         shoes='#6B4A35', shoe_type='sneakers', sole='#F4EFE6', socks=('#F4EFE6',), bag='#8A5A3B', lashes=True),
]
FOLK_TOPS = ['#F2B5A8', '#8EC5F2', '#FFE07A', '#A8C98A', '#C3A8F0', '#F7A8C4', '#F6F1E6', '#5FC2C2', '#E8A05A', '#6C86C9']
FOLK_BOTS = ['#3E4C63', '#6B6455', '#2F3B4A', '#B8A582', '#4F5A6E', '#8FA89A', '#C9877F', '#6E8DB5']
HAIRS_F = ['bob', 'shoulder', 'bun', 'curly', 'ponytail', 'pixie', 'bun_top', 'grandma_bun', 'pigtails']
HAIRS_M = ['short_m', 'receding_m', 'messy', 'wavy_m', 'short_m']
NFOLK = 20
HAIR_COLS = ['#5E3B26', '#2B211C', '#8C4A2F', '#C8A66E', '#9A948B', '#D9D6D0', '#E6E2DA', '#A35A32']
YOUNG_HAIR = ['#5E3B26', '#2B211C', '#8C4A2F', '#C8A66E', '#A35A32', '#4A2E20', '#6B4128']
SHOE_COLS = ['#3B2A20', '#E8E4DC', '#6B4A35', '#2A2A2A', '#C9877F', '#C8483B', '#5F7F57']


def folk(i):
    r = random.Random(500 + i)
    f = r.random() < 0.55
    age = r.choice(['adult', 'adult', 'old', 'young'])
    hc = r.choice(YOUNG_HAIR if age != 'old' else ['#9A948B', '#D9D6D0', '#E6E2DA', '#C9C5BE'])
    hairs_f = [h for h in HAIRS_F if age == 'old' or h != 'grandma_bun']
    d = dict(id='folk_%d' % i, age=age, skin=r.choice(list(SKINS)), hair=r.choice(hairs_f if f else HAIRS_M), hair_color=hc,
             top=r.choice(FOLK_TOPS), bottom=r.choice(FOLK_BOTS), shoes=r.choice(SHOE_COLS),
             shoe_type=r.choice(['shoes', 'sneakers', 'boots', 'shoes'] + (['sandals'] if age == 'young' else [])),
             bottom_type=r.choice(['skirt', 'pants', 'dress', 'rolled']) if f else r.choice(['pants', 'pants', 'shorts', 'rolled', 'cargo']),
             sleeves=r.choice(['long', 'short', 'rolled', 'long'] + (['puff'] if f else [])), build=r.uniform(0.95, 1.1), hem=r.uniform(0.2, 0.3),
             lashes=f, mouth=r.choice(['smile', 'smile', 'open']))
    if d['shoe_type'] == 'sneakers': d['sole'] = '#FFFFFF'
    if d['bottom_type'] in ('skirt', 'dress', 'rolled') or d['shoe_type'] == 'sandals':
        if r.random() < 0.6: d['socks'] = (r.choice(['#F4EFE6', '#FFFFFF', '#E8C27A', '#C9877F']),)
    if r.random() < (0.5 if age == 'old' else 0.25): d['glasses'] = True; d['glasses_color'] = r.choice(['#5A4238', '#2B2B2B', '#9C5A6A'])
    roll = r.random()
    if roll < 0.18: d['hat'] = r.choice(['straw', 'sunhat', 'beret', 'beanie', 'cap']); d['hat_color'] = r.choice(FOLK_TOPS + ['#E2C48A']); d['hat2'] = r.choice(FOLK_BOTS)
    o = r.random()
    if o < 0.18: d['cardigan'] = r.choice(FOLK_TOPS)
    elif o < 0.3: d['jacket'] = r.choice(['#5677A6', '#5F7F57', '#C8483B', '#8A5A3B'])
    elif o < 0.4: d['vest'] = r.choice(['#5F7F57', '#7D6A50', '#3E4C63'])
    elif o < 0.5 and d['bottom_type'] in ('pants', 'rolled', 'shorts'):
        d['overalls'] = True; d['bottom'] = r.choice(['#5F7E86', '#6E8DB5', '#8C6A4E']); d['belt'] = None
        if d['bottom_type'] == 'shorts': d['bottom_type'] = 'overall_shorts'
    elif o < 0.6: d['apron'] = dict(color=r.choice(['#8A5A3B', '#6F8A5A', '#E3D3B5', '#C9877F']), kind=r.choice(['bib', 'waist']), pockets=r.choice([1, 2]), hem=0.3)
    c = r.random()
    d['collar'] = r.choice(['shirt', 'peter', 'round', 'hood', None]) if c < 0.7 else ('sailor' if f and c < 0.8 else None)
    if d['collar'] == 'sailor': d['collar_color'] = r.choice(['#3E5A8A', '#C8483B'])
    if d['collar'] == 'peter': d['collar_color'] = '#F6F1E6'
    if r.random() < 0.25: d['neckerchief'] = r.choice(['#5D7FA8', '#C2533F', '#E8C27A', '#5F7F57'])
    if r.random() < 0.3: d['bag'] = r.choice(['#8C6A4E', '#C99B3A', '#E8DCC0', '#8A5A3B']); d['bag_side'] = r.choice([-1, 1])
    if r.random() < 0.25 and d['bottom_type'] in ('pants', 'rolled', 'cargo', 'shorts'): d['belt'] = r.choice(['#7A5236', '#3B2A20'])
    if r.random() < 0.3: d['top_stripes'] = (d['top'], '#F6F1E6')
    if not f and r.random() < 0.4:
        d['facial'] = [r.choice(['mustache', 'beard'])]
        if r.random() < 0.5: d['stubble'] = shade(hexc(hc), -0.1)
    return d


def resolve_patterns(spec):
    if spec.get('top_stripes'):
        a, b = spec['top_stripes']; spec['top_pattern'] = stripes(C(a), C(b), 0.04)
    elif spec.get('top_knit'):
        spec['top_pattern'] = knit(C(spec['top']))
    elif spec.get('top_gingham'):
        spec['top_pattern'] = gingham(C(spec['top']), C(spec['top_gingham']))
    elif spec.get('top_dots'):
        spec['top_pattern'] = dots(C(spec['top']), C(spec['top_dots']))
    return spec


def export_char(arm, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True)
    for c in arm.children_recursive: c.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS',
                             mesh_smooth_type='OFF', colors_type='SRGB', add_leaf_bones=False, object_types={'MESH', 'ARMATURE'}, use_mesh_modifiers=True,
                             use_armature_deform_only=True, bake_anim=False, path_mode='STRIP', primary_bone_axis='Y', secondary_bone_axis='X')


PLAYER_HAIR = ['shoulder', 'bob', 'pixie', 'bun', 'curly', 'ponytail']


def player_with_hairstyles():
    spec = resolve_patterns(dict(CAST[-1]))
    arm, body = make_character(spec, player=True)
    me = body.data
    occ = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
    # each hairstyle is its own mesh named Hair_<style> so the game can switch them
    for st in PLAYER_HAIR:
        B = Body()
        hair(B, st, 'CH_Hair_player', WHITE, None, M_ACC='CH_Hair_player', acc=WHITE)
        B.finish('Hair_' + st, arm, extra=occ)
    return arm


def tri_count(arm, detail=False):
    n = 0; per = {}
    for o in arm.children:
        if o.type == 'MESH':
            for p in o.data.polygons:
                k = len(p.vertices) - 2; n += k
                m = o.data.materials[p.material_index].name if o.data.materials else '-'
                key = (o.name if o.name.startswith('Hair_') else m.split('_')[1] if '_' in m else m)
                per[key] = per.get(key, 0) + k
    return (n, per) if detail else n


def materials_json(specs):
    mats = {}
    for s in specs:
        cid = s['id']; player = cid == 'player'
        white = [1, 1, 1]
        def c(h): return [round(x, 4) for x in C(h)[:3]]
        mats['CH_Skin_' + cid] = {'kind': 'toy', 'color': c(SKINS[s.get('skin', 'light')]) if player else white, 'role': 'skin', 'soft': True}
        mats['CH_Hair_' + cid] = {'kind': 'toy', 'color': c(s.get('hair_color', '#5E3B26')) if player else white, 'role': 'hair', 'soft': True}
        mats['CH_Cloth_%s_top' % cid] = {'kind': 'toy', 'color': c(s.get('top', '#E7DFCF')) if player else white, 'role': 'cloth', 'soft': True}
        mats['CH_Cloth_%s_bottom' % cid] = {'kind': 'toy', 'color': c(s.get('bottom', '#3E4C63')) if player else white, 'role': 'cloth', 'soft': True}
        mats['CH_Shoe_' + cid] = {'kind': 'toy', 'color': c(s.get('shoes', '#6B4A35')) if player else white, 'role': 'cloth', 'soft': True}
        mats['CH_Acc_' + cid] = {'kind': 'toy', 'color': white, 'role': 'cloth', 'soft': True}
    mats['CH_Face'] = {'kind': 'toy', 'color': [1, 1, 1], 'role': 'face'}
    return mats


def all_specs():
    return [resolve_patterns(dict(s)) for s in CAST] + [resolve_patterns(folk(i)) for i in range(NFOLK)]


def build(spec):
    global MAKE_LOD
    MAKE_LOD = False
    if spec['id'] == 'player': return player_with_hairstyles()
    MAKE_LOD = True                 # townsfolk and neighbours get a far-distance LOD
    try:
        arm, body = make_character(spec)
    finally:
        MAKE_LOD = False
    return arm


if __name__ == '__main__':
    reset()
    only = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []
    specs = all_specs()
    for s in specs:
        if only and s['id'] not in only: continue
        clear_scene()
        for a in list(bpy.data.armatures): bpy.data.armatures.remove(a)
        arm = build(s)
        print('tris', s['id'], tri_count(arm))
        export_char(arm, CHARS + s['id'] + '.fbx')
        print('exported', s['id'])
    cast_meta = [{'id': s['id'], 'name': s['id'], 'gender': 'f' if s.get('hair') in HAIRS_F else 'm', 'hair': s.get('hair')} for s in CAST]
    src = os.path.join(CHARS, 'characters.json') if os.path.exists(os.path.join(CHARS, 'characters.json')) else os.path.join(PROJECT_CHARS, 'characters.json')
    old = json.load(open(src))
    names = {c['id']: c for c in old['cast']}
    for c in cast_meta:
        if c['id'] in names: c.update({k: v for k, v in names[c['id']].items() if k in ('name', 'role', 'gender')})
    mats = dict(old.get('materials', {})); mats.update(materials_json(specs))     # keeps the heroes' materials
    out = dict(old); out.update({'materials': mats, 'cast': cast_meta, 'folk': ['folk_%d' % i for i in range(NFOLK)]})
    os.makedirs(CHARS, exist_ok=True)
    json.dump(out, open(CHARS + 'characters.json', 'w'), indent=1)
    print('characters.json written')
