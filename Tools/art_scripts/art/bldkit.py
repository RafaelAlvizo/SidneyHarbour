"""bldkit: the storybook building kit used by make_buildings.py.

Soft, chunky, toy-like architecture pieces (ref1 / ref3 / ref4): rounded boxes with hardened
normals (flat faces, smooth rounded edges), slate shingle roofs built from stepped courses,
timber-framed gables, dormers, porches, balconies with parasols, flower boxes, awnings,
hanging signs and lanterns.

Conventions (same as the rest of the pipeline): Blender Z up, metres, the front of a building
faces +Y, colours live in the vertex colour layer "Col" (sRGB, alpha = AO) and material
names map onto the shared Unity materials (sidney_materials.json):
  M_Plaster / M_Siding walls, M_Trim white trim, M_Wood timber (texture x tan palette -> use
  wood() to get the vertex colour), M_Paint exact vertex colour (roofs, painted parts),
  M_Stone, M_RedBrick, M_Canvas, M_Window / M_ShopWindow interior-mapped night-glowing glass
  (one quad per pane, UV 0..1), M_GlassClear (railings), M_LampGlow (night-only emissive),
  M_LeafBlob (plants), M_Metal / M_PaintedMetal.
"""
import bpy, bmesh, math, random
from contextlib import contextmanager
from mathutils import Vector, Matrix
from cozylib import MB, hexc, shade, box_uv, material, export, clear_scene, reset, hue_shift

I4 = Matrix.Identity(4)


def T(x, y=0.0, z=0.0):
    if not isinstance(x, (int, float)):
        return Matrix.Translation(Vector(x))
    return Matrix.Translation(Vector((x, y, z)))


def Rz(a):
    return Matrix.Rotation(a, 4, 'Z')


def lerp(a, b, t):
    return Vector(a).lerp(Vector(b), t)


# ------------------------------------------------------------------ palette
# What the Unity material does to the vertex colour (sRGB multiplier, from the texture average
# and the cozy palette in SidneyAssets.cs).  Used by wood()/stone() and by the previews.
MULT = {
    'M_Plaster': (0.93, 0.91, 0.87), 'M_Siding': (0.94, 0.93, 0.90), 'M_Trim': (0.97, 0.97, 0.97),
    'M_Wood': (0.69, 0.55, 0.41), 'M_Stone': (0.80, 0.74, 0.67), 'M_RedBrick': (0.74, 0.41, 0.33),
    'M_Canvas': (0.91, 0.89, 0.86), 'M_RoofFlat': (0.68, 0.66, 0.63), 'M_ConcreteSmooth': (0.85, 0.81, 0.76),
    'M_Wicker': (0.74, 0.59, 0.41), 'M_Metal': (0.9, 0.9, 0.9), 'M_PaintedMetal': (0.9, 0.9, 0.9),
    'M_WoodDark': (0.48, 0.35, 0.26),
}


def through(mat, target_hex):
    """Vertex colour that comes out as target_hex after the Unity material's tint."""
    c = hexc(target_hex)
    m = MULT.get(mat, (1, 1, 1))
    return (min(1, c[0] / m[0]), min(1, c[1] / m[1]), min(1, c[2] / m[2]), 1)


def wood(h):
    return through('M_Wood', h)


WALLS = {'cream': '#F7EAD0', 'butter': '#F6DC98', 'sage': '#CADBB4', 'powder': '#C8DCEA', 'blush': '#F4CFC2',
         'peach': '#F7D6AE', 'ivory': '#FBF3E3', 'mint': '#CFE6D3', 'lilac': '#DCD3EA'}
ROOFS = ['#4D566E', '#56607A', '#444C62', '#5B6682', '#4A5670', '#525B73']
TIMBERS = ['#A86E3E', '#9A6440', '#B37B47', '#8F5C3A']
ACCENTS = ['#3E7461', '#2F5D7C', '#B0503F', '#C98F2E', '#5E7C4E', '#3F5672', '#4F8C84']
AWNINGS = [('#3E7461', '#F7EEDC'), ('#B0503F', '#F7EEDC'), ('#2F6A93', '#FFFFFF'), ('#E0A43A', '#FFF6E0'),
           ('#5E8C5A', '#FFFFFF'), ('#D96F62', '#FFF6EE'), ('#4E8A70', '#4E8A70'), ('#C8604E', '#C8604E')]
SHUTTERS = ['#6F9A86', '#5D7FA3', '#8FB0C6', '#7E9C6A', '#C9826B', '#A9C3A0']
FLOWERS = ['#F59AB5', '#FFD45E', '#B49AF0', '#FF8A6B', '#FFFFFF', '#FF6F91', '#FFB3C7']
LEAF = ['#5FAE4E', '#6CBE57', '#529C46']
STONE = ['#C9BBA6', '#BFB2A0', '#D2C5B0']
DARKIRON = '#33363C'
GLOW = '#FFE0A0'


# ------------------------------------------------------------------ mesh builder with a transform stack
class KB(MB):
    def __init__(self):
        super().__init__()
        self.M = Matrix.Identity(4)
        self._st = []
        self.ao = None          # optional fn(co) -> alpha (baked AO)

    @contextmanager
    def at(self, m):
        self._st.append(self.M)
        self.M = self.M @ m
        try:
            yield
        finally:
            self.M = self._st.pop()

    def tri_count(self):
        return sum(len(f.verts) - 2 for f in self.bm.faces)

    def face(self, pts, mat, color, uvs=None, smooth=False, out=None):
        pts = [self.M @ Vector(p) for p in pts]
        if out is not None:
            out = self.M.to_3x3() @ Vector(out)
        f = MB.face(self, pts, mat, color, uvs, smooth, out)
        if f is not None and self.ao:
            for l in f.loops:
                c = l[self.col]
                l[self.col] = (c[0], c[1], c[2], min(c[3], self.ao(l.vert.co)))
        return f

    def merge(self, tmp, mat, color, matrix=None, smooth=False, colfn=None, uvfn=None, keep=False):
        m = self.M @ (matrix if matrix is not None else I4)
        bmesh.ops.transform(tmp, matrix=m, verts=tmp.verts)
        tmp.normal_update()
        vmap = {v: self.bm.verts.new(v.co) for v in tmp.verts}
        mi = self.mi(mat)
        color = tuple(color) if len(color) == 4 else (*color, 1)
        for f in tmp.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = mi
            nf.smooth = f.smooth if keep else smooth
            n = f.normal
            for l, ol in zip(nf.loops, f.loops):
                c = colfn(ol.vert.co, n) if colfn else color
                c = tuple(c) if len(c) == 4 else (*c, 1)
                if self.ao:
                    c = (c[0], c[1], c[2], min(c[3], self.ao(ol.vert.co)))
                l[self.col] = c
                l[self.uv].uv = uvfn(ol.vert.co) if uvfn else box_uv(ol.vert.co, n)
        if keep:
            for e in tmp.edges:
                if not e.smooth:
                    ne = self.bm.edges.get((vmap[e.verts[0]], vmap[e.verts[1]]))
                    if ne is not None:
                        ne.smooth = False
        tmp.free()

    # ---------------------------------------------------------------- soft primitives
    @staticmethod
    def _soften(tmp, r, segs):
        if r > 0.0005:
            res = bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=r, segments=segs, profile=0.5,
                                  affect='EDGES', clamp_overlap=True)
            nf = set(res['faces'])
            for f in tmp.faces:
                f.smooth = True
            for e in tmp.edges:
                lf = list(e.link_faces)
                if len(lf) == 2 and ((lf[0] in nf) != (lf[1] in nf)):
                    e.smooth = False
        else:
            for f in tmp.faces:
                f.smooth = False

    def rbox(self, c, s, mat, col, r=0.05, segs=2, rot=0.0, colfn=None):
        """Box with rounded (bevelled) edges and hardened normals."""
        if getattr(self, 'cheap', False) and r < 0.09:
            return self.fbox(c, s, mat, col, rot=rot)
        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=1.0)
        bmesh.ops.scale(tmp, vec=Vector(s), verts=tmp.verts)
        self._soften(tmp, min(r, min(s) * 0.45), segs)
        self.merge(tmp, mat, col, T(c) @ Rz(rot), colfn=colfn, keep=True)

    def cbox(self, c, s, mat, col, r=0.0, segs=1, rot=0.0, colfn=None):
        """Cheap stand-in for rbox (flat box) for big repetitive buildings."""
        self.fbox(c, s, mat, col, rot=rot)

    def fbox(self, c, s, mat, col, rot=0.0, skip=()):
        """Plain flat box; skip = face keys to drop ('-y' = the face against the wall...)."""
        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=1.0)
        bmesh.ops.scale(tmp, vec=Vector(s), verts=tmp.verts)
        if skip:
            from cozylib import key_of
            dead = [f for f in tmp.faces if key_of(f.normal) in skip]
            bmesh.ops.delete(tmp, geom=dead, context='FACES_ONLY')
        for f in tmp.faces:
            f.smooth = False
        self.merge(tmp, mat, col, T(c) @ Rz(rot), keep=True)

    def prism(self, poly, vec, mat, col, r=0.0, segs=1, colfn=None):
        """Extrude a convex polygon along vec into a closed solid (optionally bevelled)."""
        pts = []
        for p in poly:
            p = Vector(p)
            if not pts or (p - pts[-1]).length > 1e-4:
                pts.append(p)
        if len(pts) > 2 and (pts[0] - pts[-1]).length < 1e-4:
            pts.pop()
        if len(pts) < 3:
            return
        tmp = bmesh.new()
        vec = Vector(vec)
        b = [tmp.verts.new(p) for p in pts]
        t = [tmp.verts.new(p + vec) for p in pts]
        n = len(pts)
        try:
            tmp.faces.new(b)
            tmp.faces.new(t[::-1])
            for i in range(n):
                tmp.faces.new([b[i], t[i], t[(i + 1) % n], b[(i + 1) % n]])
        except ValueError:
            tmp.free()
            return
        bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
        self._soften(tmp, r, segs)
        self.merge(tmp, mat, col, None, colfn=colfn, keep=True)

    def rcyl(self, c, r, h, mat, col, n=12, r2=None, axis='z', caps=True):
        """Cylinder (smooth sides, flat caps).  c = centre of the base; axis z/x/y."""
        tmp = bmesh.new()
        bmesh.ops.create_cone(tmp, cap_ends=caps, cap_tris=False, segments=n, radius1=r,
                              radius2=r if r2 is None else r2, depth=h)
        bmesh.ops.translate(tmp, vec=Vector((0, 0, h / 2)), verts=tmp.verts)
        tmp.normal_update()
        for f in tmp.faces:
            f.smooth = abs(f.normal.z) < 0.7
        for e in tmp.edges:
            lf = list(e.link_faces)
            if len(lf) == 2 and lf[0].smooth != lf[1].smooth:
                e.smooth = False
        rot = I4
        if axis == 'x':
            rot = Matrix.Rotation(math.pi / 2, 4, 'Y')
        elif axis == 'y':
            rot = Matrix.Rotation(-math.pi / 2, 4, 'X')
        elif axis != 'z':
            rot = axis
        self.merge(tmp, mat, col, T(c) @ rot, keep=True)

    def rod(self, a, b, r, mat, col, n=6):
        """Smooth round rod between two points."""
        a, b = Vector(a), Vector(b)
        d = b - a
        if d.length < 1e-4:
            return
        rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        tmp = bmesh.new()
        bmesh.ops.create_cone(tmp, cap_ends=True, cap_tris=False, segments=n, radius1=r, radius2=r, depth=d.length)
        bmesh.ops.translate(tmp, vec=Vector((0, 0, d.length / 2)), verts=tmp.verts)
        for f in tmp.faces:
            f.smooth = True
        self.merge(tmp, mat, col, T(a) @ rot, keep=True)

    def blob(self, c, r, col, scale=(1, 1, 1), subdiv=1, mat='M_LeafBlob'):
        self.sphere(c, r, mat, col, subdiv=subdiv, scale=scale)

    def glass(self, x0, x1, z0, z1, y, mat='M_Window'):
        """Interior-mapped window pane on a +Y facing plane (UV 0..1 across the pane)."""
        self.face([(x0, y, z0), (x0, y, z1), (x1, y, z1), (x1, y, z0)], mat, (1, 1, 1, 1),
                  uvs=[(0, 0), (0, 1), (1, 1), (1, 0)])

    def glass_poly(self, pts, y, mat='M_Window'):
        """Pane of any convex outline (x, z) on the plane y, facing +Y (UVs from the bounds)."""
        xs = [p[0] for p in pts]; zs = [p[1] for p in pts]
        x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
        P = [(x, y, z) for x, z in pts]
        uv = [((x - x0) / (x1 - x0), (z - z0) / (z1 - z0)) for x, z in pts]
        # wind so that the normal faces +Y: (x,z) counter-clockwise seen from +Y means x decreasing...
        f = MB.face(self, [self.M @ Vector(p) for p in P], mat, (1, 1, 1, 1), uv)
        if f is not None:
            n = (self.M.to_3x3().inverted() @ f.normal)
            if n.y < 0:
                f.normal_flip()
                # re-assign UVs after the flip so each corner keeps its own UV
                inv = self.M.inverted()
                for l in f.loops:
                    p = inv @ l.vert.co
                    l[self.uv].uv = ((p.x - x0) / (x1 - x0), (p.z - z0) / (z1 - z0))


# ------------------------------------------------------------------ small dressing
def flowers_on(kb, pts, rng, r=0.075, cols=None):
    cols = cols or FLOWERS
    for p in pts:
        kb.sphere(p, r, 'M_LeafBlob', hexc(rng.choice(cols)), subdiv=0 if r < 0.1 else 1)


def flower_box(kb, x, z, y, w, rng, boxcol=None, white=False, mat='M_Wood'):
    """Window box: chunky wooden trough, puffy leaves and dots of flowers (sits under a sill)."""
    boxcol = boxcol or wood('#9A6440')
    kb.rbox((x, y + 0.2, z - 0.17), (w, 0.34, 0.3), mat, boxcol, r=0.05, segs=1)
    n = max(2, int(round(w / 0.6)))
    g = hexc(rng.choice(LEAF))
    for k in range(n):
        px = x - w / 2 + (k + 0.5) * w / n
        kb.blob((px, y + 0.24, z + 0.02), 0.26, shade(g, rng.uniform(-0.08, 0.05)), scale=(w / n / 0.42, 0.75, 0.7))
    cols = ['#FFFFFF', '#FFF6D0'] if white else None
    m = max(3, int(w / 0.27))
    flowers_on(kb, [(x - w / 2 + 0.1 + k * (w - 0.2) / max(1, m - 1) + rng.uniform(-0.03, 0.03),
                     y + 0.33 + rng.uniform(0, 0.08), z + 0.06 + rng.uniform(0, 0.14)) for k in range(m)], rng, r=0.065, cols=cols)


def potted_plant(kb, x, y, z, rng, h=1.0, kind='bush', pot=None):
    """Terracotta pot with a puffy bush / little lollipop tree / flowers."""
    pot = pot or hexc(rng.choice(['#D9875F', '#E3A27A', '#C97B5A', '#EFE6D8']))
    pr = 0.22 * h
    kb.rcyl((x, y, z), pr, 0.42 * h, 'M_Paint', pot, n=8, r2=pr * 1.25)
    kb.rcyl((x, y, z + 0.38 * h), pr * 1.32, 0.08 * h, 'M_Paint', shade(pot, -0.06), n=8)
    g = hexc(rng.choice(LEAF))
    if kind == 'tree':
        kb.rod((x, y, z + 0.4 * h), (x, y, z + 1.3 * h), 0.04 * h, 'M_Wood', wood('#8F5C3A'))
        kb.blob((x, y, z + 1.55 * h), 0.45 * h, g, subdiv=1, scale=(1, 1, 0.9))
        kb.blob((x + 0.22 * h, y + 0.1 * h, z + 1.35 * h), 0.28 * h, shade(g, -0.06), subdiv=1)
    elif kind == 'flowers':
        kb.blob((x, y, z + 0.6 * h), 0.3 * h, g, subdiv=1, scale=(1, 1, 0.75))
        flowers_on(kb, [(x + math.cos(a) * 0.2 * h, y + math.sin(a) * 0.2 * h, z + (0.72 + 0.06 * (i % 2)) * h)
                        for i, a in enumerate([0.3, 1.5, 2.7, 3.9, 5.1])], rng, r=0.07 * h)
    else:
        kb.blob((x, y, z + 0.66 * h), 0.36 * h, g, subdiv=1, scale=(1, 1, 1.05))
        kb.blob((x + 0.1 * h, y - 0.08 * h, z + 0.95 * h), 0.24 * h, shade(g, 0.06), subdiv=1)


def lantern(kb, x, z, y, side=0):
    """Wall lantern: iron bracket, warm glowing glass, little roof and finial."""
    iron = hexc(DARKIRON)
    kb.fbox((x, y + 0.16, z + 0.24), (0.05, 0.32, 0.05), 'M_PaintedMetal', iron)
    kb.fbox((x, y + 0.03, z + 0.1), (0.12, 0.06, 0.36), 'M_PaintedMetal', iron, skip=('-y',))
    kb.rbox((x, y + 0.3, z), (0.2, 0.2, 0.28), 'M_LampGlow', hexc(GLOW), r=0.03, segs=1)
    kb.prism([(x - 0.15, y + 0.15, z + 0.14), (x + 0.15, y + 0.15, z + 0.14), (x + 0.15, y + 0.45, z + 0.14), (x - 0.15, y + 0.45, z + 0.14)],
             (0, 0, 0.06), 'M_PaintedMetal', iron)
    kb.prism([(x - 0.13, y + 0.17, z + 0.2), (x + 0.13, y + 0.17, z + 0.2), (x, y + 0.3, z + 0.32)], (0, 0.26, 0), 'M_PaintedMetal', iron)
    kb.fbox((x, y + 0.3, z - 0.17), (0.16, 0.16, 0.06), 'M_PaintedMetal', iron)


def hanging_basket(kb, x, z, y, rng):
    kb.fbox((x, y + 0.25, z + 0.4), (0.04, 0.5, 0.04), 'M_PaintedMetal', hexc(DARKIRON))
    kb.rod((x, y + 0.45, z + 0.4), (x, y + 0.45, z + 0.12), 0.012, 'M_PaintedMetal', hexc(DARKIRON), n=4)
    kb.sphere((x, y + 0.45, z - 0.04), 0.22, 'M_Wicker', hexc('#E8C9A0'), subdiv=1, scale=(1, 1, 0.6))
    kb.blob((x, y + 0.45, z + 0.04), 0.26, hexc(rng.choice(LEAF)), scale=(1, 1, 0.7))
    flowers_on(kb, [(x + math.cos(a) * 0.22, y + 0.45 + math.sin(a) * 0.22, z + 0.02 - (k % 3) * 0.08)
                    for k, a in enumerate([k * 2.4 for k in range(7)])], rng, r=0.07)


def hanging_sign(kb, x, z, y, col, rng, out=1.0):
    """Wrought-iron bracket with a rounded painted sign board (perpendicular to the wall)."""
    iron = hexc(DARKIRON)
    kb.fbox((x, y + out / 2, z + 0.62), (0.05, out, 0.05), 'M_PaintedMetal', iron)
    kb.rod((x, y + 0.05, z + 0.25), (x, y + out * 0.55, z + 0.62), 0.022, 'M_PaintedMetal', iron, n=5)
    kb.fbox((x, y + 0.03, z + 0.45), (0.12, 0.06, 0.5), 'M_PaintedMetal', iron)
    by = y + out * 0.55
    for dy in (-0.22, 0.22):
        kb.rod((x, by + dy, z + 0.62), (x, by + dy, z + 0.47), 0.012, 'M_PaintedMetal', iron, n=4)
    kb.rbox((x, by, z + 0.17), (0.08, 0.72, 0.6), 'M_Paint', col, r=0.04, segs=2)
    kb.rbox((x, by, z + 0.17), (0.1, 0.56, 0.44), 'M_Paint', hexc('#FFF6E4'), r=0.03, segs=1)
    em = hexc(rng.choice(['#E0A43A', '#B0503F', '#3E7461', '#2F5D7C', '#F59AB5']))
    for s in (-1, 1):
        kb.rcyl((x + s * 0.05, by, z + 0.17), 0.13, 0.03, 'M_Paint', em, n=12, axis=Matrix.Rotation(s * math.pi / 2, 4, 'Y'))


def awning(kb, x, w, z, y, depth, cols, scallops=True):
    """Striped canvas awning with a soft two-step slope, a scalloped valance and side cheeks."""
    n = max(3, int(round(w / 0.5)))
    sw = w / n
    drop = depth * 0.55
    prof = [(0.0, 0.0), (depth * 0.55, -drop * 0.45), (depth, -drop)]
    for i in range(n):
        c = hexc(cols[i % 2])
        x0 = x - w / 2 + i * sw; x1 = x0 + sw
        for (a, b) in zip(prof[:-1], prof[1:]):
            q = [(x0, y + a[0], z + a[1]), (x0, y + b[0], z + b[1]), (x1, y + b[0], z + b[1]), (x1, y + a[0], z + a[1])]
            kb.face(q, 'M_Canvas', c, out=(0, 0.4, 1))
            kb.face(q, 'M_Canvas', shade(c, -0.25), out=(0, -0.4, -1))
        vz = z - drop
        if scallops:
            pts = [(x0, y + depth, vz)]
            for k in range(6):
                a = math.pi * k / 5
                pts.append((x0 + sw / 2 - math.cos(a) * sw / 2, y + depth, vz - 0.2 - math.sin(a) * 0.13))
            pts.append((x1, y + depth, vz))
            kb.face(pts, 'M_Canvas', c, out=(0, 1, 0))
            kb.face(pts, 'M_Canvas', shade(c, -0.25), out=(0, -1, 0))
    for sx in (x - w / 2, x + w / 2):
        pts = [(sx, y, z)] + [(sx, y + p[0], z + p[1]) for p in prof[1:]] + [(sx, y + depth, z - drop - 0.2), (sx, y, z - drop - 0.2)]
        kb.face(pts, 'M_Canvas', hexc(cols[0]), out=(1, 0, 0))
        kb.face(pts, 'M_Canvas', hexc(cols[0]), out=(-1, 0, 0))
    kb.rod((x - w / 2, y + depth - 0.02, z - drop - 0.02), (x + w / 2, y + depth - 0.02, z - drop - 0.02), 0.03, 'M_PaintedMetal', hexc(DARKIRON), n=5)


# ------------------------------------------------------------------ windows & doors
def window(kb, x, z, w, h, frame, y=0.0, fmat='M_Trim', mull=(2, 2), arch=False, sill=True, box=None, rng=None,
           shutters=None, mat='M_Window', head=None, simple=False, boxwhite=False, t=0.12):
    """A window on a +Y facing wall plane y: one interior-mapped pane, chunky frame, mullions, sill.
    arch=True gives a round top.  box = flower-box vertex colour (or None)."""
    rng = rng or random
    gy = y + 0.02
    if arch:
        r = w / 2
        zc = z + h - r
        pts = [(x - w / 2, z), (x + w / 2, z)] + [(x + math.cos(a) * r, zc + math.sin(a) * r) for a in [math.pi * k / 8 for k in range(1, 8)]] + [(x - w / 2, zc)]
        pts = [(x - w / 2, z), (x + w / 2, z), (x + w / 2, zc)] + [(x + math.cos(math.pi * k / 8) * r, zc + math.sin(math.pi * k / 8) * r) for k in range(1, 8)] + [(x - w / 2, zc)]
        kb.glass_poly(pts, gy, mat)
    else:
        kb.glass(x - w / 2, x + w / 2, z, z + h, gy, mat)
    d = 0.12
    if simple:
        kb.fbox((x - w / 2 - t / 2, y + d / 2, z + h / 2), (t, d, h + 2 * t), fmat, frame, skip=('-y',))
        kb.fbox((x + w / 2 + t / 2, y + d / 2, z + h / 2), (t, d, h + 2 * t), fmat, frame, skip=('-y',))
        kb.fbox((x, y + d / 2, z + h + t / 2), (w, d, t), fmat, frame, skip=('-y',))
        kb.fbox((x, y + 0.08, z - t / 2), (w + 2 * t + 0.12, 0.16, t), fmat, frame, skip=('-y',))
        if mull[0] > 1:
            kb.fbox((x, y + 0.04, z + h / 2), (0.06, 0.06, h), fmat, frame, skip=('-y',))
        return
    if arch:
        r = w / 2; zc = z + h - r
        kb.fbox((x - w / 2 - t / 2, y + d / 2, z + (h - r) / 2), (t, d, h - r + t), fmat, frame, skip=('-y',))
        kb.fbox((x + w / 2 + t / 2, y + d / 2, z + (h - r) / 2), (t, d, h - r + t), fmat, frame, skip=('-y',))
        segs = 6
        for k in range(segs):
            a0 = math.pi * k / segs; a1 = math.pi * (k + 1) / segs
            ri, ro = r, r + t
            q = [(x + math.cos(a0) * ri, y, zc + math.sin(a0) * ri), (x + math.cos(a1) * ri, y, zc + math.sin(a1) * ri),
                 (x + math.cos(a1) * ro, y, zc + math.sin(a1) * ro), (x + math.cos(a0) * ro, y, zc + math.sin(a0) * ro)]
            kb.prism(q, (0, d, 0), fmat, frame)
        if head is not None:
            kb.rbox((x, y + d / 2 + 0.02, zc + r + t / 2), (0.22, d + 0.04, 0.3), fmat, head, r=0.03, segs=1)   # keystone
        if mull[0] > 1:
            kb.fbox((x, y + 0.045, z + (h - 0.05) / 2), (0.06, 0.07, h - 0.05), fmat, frame, skip=('-y',))
        if mull[1] > 1:
            kb.fbox((x, y + 0.04, zc), (w, 0.06, 0.06), fmat, frame, skip=('-y',))
    else:
        kb.fbox((x - w / 2 - t / 2, y + d / 2, z + h / 2), (t, d, h + 2 * t), fmat, frame, skip=('-y',))
        kb.fbox((x + w / 2 + t / 2, y + d / 2, z + h / 2), (t, d, h + 2 * t), fmat, frame, skip=('-y',))
        kb.fbox((x, y + d / 2, z + h + t / 2), (w, d, t), fmat, frame, skip=('-y',))
        nx, nz = mull
        for i in range(1, nx):
            kb.fbox((x - w / 2 + i * w / nx, y + 0.045, z + h / 2), (0.06, 0.07, h), fmat, frame, skip=('-y',))
        for j in range(1, nz):
            kb.fbox((x, y + 0.04, z + j * h / nz), (w, 0.06, 0.06), fmat, frame, skip=('-y',))
        if head is not None:
            kb.rbox((x, y + d / 2 + 0.03, z + h + t + 0.08), (w + 2 * t + 0.16, d + 0.06, 0.16), fmat if head is frame else 'M_Wood', head, r=0.04, segs=1)
    if sill:
        kb.rbox((x, y + 0.11, z - t / 2), (w + 2 * t + 0.16, 0.22, t + 0.02), fmat, frame, r=0.04, segs=1)
    if shutters is not None:
        for s in (-1, 1):
            sx = x + s * (w / 2 + t + 0.22)
            kb.fbox((sx, y + 0.05, z + h / 2), (0.4, 0.07, h + 0.1), 'M_Paint', shutters, skip=('-y',))
            for k in range(2):
                kb.fbox((sx, y + 0.09, z + h * (0.3 + 0.4 * k)), (0.3, 0.02, 0.05), 'M_Paint', shade(shutters, -0.18), skip=('-y',))
    if box is not None:
        flower_box(kb, x, z - t, y, w + 0.3, rng, boxcol=box, white=boxwhite)


def arched_door(kb, x, z, y, col, frame, w=1.1, h=2.25, fmat='M_Wood', glass=True):
    """Plank door with a round top, a small window, iron straps, chunky frame and a knob."""
    r = w / 2
    zc = z + h - r
    kb.rbox((x, y + 0.03, z + (h - r) / 2), (w, 0.08, h - r), 'M_Wood', col, r=0.02, segs=1)
    kb.rcyl((x, y - 0.01, zc), r, 0.08, 'M_Wood', col, n=16, axis='y')
    for k in range(1, 4):
        kb.fbox((x - w / 2 + k * w / 4, y + 0.075, z + (h - r) / 2), (0.025, 0.02, h - r - 0.1), 'M_Wood', shade(col, -0.25))
    for zz in (0.4, h - r - 0.2):
        kb.fbox((x - w * 0.18, y + 0.08, z + zz), (w * 0.55, 0.02, 0.06), 'M_PaintedMetal', hexc(DARKIRON))
    if glass:
        kb.glass_poly([(x - 0.2, zc - 0.15), (x + 0.2, zc - 0.15), (x + 0.2, zc + 0.12), (x, zc + 0.3), (x - 0.2, zc + 0.12)], y + 0.08, 'M_ShopWindow')
        kb.fbox((x, y + 0.09, zc - 0.17), (0.48, 0.03, 0.05), 'M_Wood', shade(col, -0.2))
    kb.sphere((x + w * 0.32, y + 0.12, z + h * 0.45), 0.05, 'M_Metal', hexc('#E2B95A'), subdiv=1)
    t = 0.16
    kb.rbox((x - w / 2 - t / 2, y + 0.07, z + (h - r) / 2), (t, 0.16, h - r), fmat, frame, r=0.03, segs=1)
    kb.rbox((x + w / 2 + t / 2, y + 0.07, z + (h - r) / 2), (t, 0.16, h - r), fmat, frame, r=0.03, segs=1)
    segs = 7
    for k in range(segs):
        a0 = math.pi * k / segs; a1 = math.pi * (k + 1) / segs
        ri, ro = r, r + t
        q = [(x + math.cos(a0) * ri, y - 0.01, zc + math.sin(a0) * ri), (x + math.cos(a1) * ri, y - 0.01, zc + math.sin(a1) * ri),
             (x + math.cos(a1) * ro, y - 0.01, zc + math.sin(a1) * ro), (x + math.cos(a0) * ro, y - 0.01, zc + math.sin(a0) * ro)]
        kb.prism(q, (0, 0.16, 0), fmat, frame)


def shop_door(kb, x, z, y, col, trim, w=1.1, h=2.35):
    """Painted shop door with a big glass panel, transom light and brass handle."""
    kb.rbox((x, y + 0.03, z + h / 2), (w, 0.08, h), 'M_Paint', col, r=0.025, segs=1)
    kb.glass(x - w * 0.32, x + w * 0.32, z + h * 0.4, z + h * 0.92, y + 0.08, 'M_ShopWindow')
    kb.rbox((x, y + 0.09, z + h * 0.2), (w * 0.64, 0.03, h * 0.2), 'M_Paint', shade(col, -0.12), r=0.015, segs=1)
    kb.rod((x + w * 0.38, y + 0.14, z + h * 0.42), (x + w * 0.38, y + 0.14, z + h * 0.62), 0.025, 'M_Metal', hexc('#E2B95A'), n=6)
    kb.glass(x - w / 2, x + w / 2, z + h + 0.12, z + h + 0.52, y + 0.02, 'M_ShopWindow')
    kb.rbox((x, y + 0.06, z + h + 0.06), (w + 0.3, 0.14, 0.12), 'M_Paint', col, r=0.03, segs=1)
    kb.rbox((x, y + 0.06, z + h + 0.6), (w + 0.3, 0.14, 0.14), 'M_Paint', col, r=0.03, segs=1)
    for s in (-1, 1):
        kb.rbox((x + s * (w / 2 + 0.08), y + 0.06, z + (h + 0.6) / 2), (0.16, 0.14, h + 0.66), 'M_Paint', col, r=0.03, segs=1)
    kb.rbox((x, y + 0.25, z - 0.05), (w + 0.5, 0.5, 0.12), 'M_Stone', through('M_Stone', '#D8CDBC'), r=0.03, segs=1)


# ------------------------------------------------------------------ roofs
def _facet(kb, A, B, C, D, col, thick, course, rng, underside=None, rows=True):
    """One roof plane: eave edge A->B, top edge D->C.  A base slab plus stepped shingle courses."""
    A, B, C, D = Vector(A), Vector(B), Vector(C), Vector(D)
    n = (B - A).cross(D - A)
    if n.length < 1e-6:
        n = (B - A).cross(C - B)
    n.normalize()
    if n.z < 0:
        n = -n
    kb.prism([A, B, C, D], n * thick, 'M_Paint', underside or shade(col, -0.12), r=0.05, segs=1)
    if not rows:
        return
    S = max((D - A).length, (C - B).length)
    N = max(2, int(round(S / course)))
    for i in range(N):
        t0 = i / N; t1 = min(1.0, (i + 1) / N + 0.35 / N)
        p0, p1 = lerp(A, D, t0), lerp(B, C, t0)
        p2, p3 = lerp(B, C, t1), lerp(A, D, t1)
        c = shade(col, (0.05 if i % 2 else -0.02) + rng.uniform(-0.03, 0.03))
        lo = n * (thick + 0.075); hi = n * (thick + 0.0)
        kb.prism([p0 + lo, p1 + lo, p2 + hi, p3 + hi], n * 0.05, 'M_Paint', c)


def gable_roof(kb, cx, cy, L, D, zb, pitch, col, rng, rot=0.0, oe=0.45, og=0.4, thick=0.18, course=0.44,
               fill=None, fill_mat='M_Plaster', barge=None, barge_mat='M_Wood', ends=(True, True), fill_ends=(True, True),
               ridge=True, rows=True):
    """Gable roof over a rectangle centred (cx, cy) with the ridge along local x (rot rotates it).
    L = wall length along the ridge, D = wall span across.  Returns the ridge height."""
    hd = D / 2
    rise = hd * pitch
    zt = zb + rise
    ze = zb - oe * pitch
    x0, x1 = -L / 2 - og, L / 2 + og
    with kb.at(T(cx, cy, 0) @ Rz(rot)):
        for s in (1, -1):
            A = (x0, s * (hd + oe), ze); B = (x1, s * (hd + oe), ze)
            C = (x1, 0, zt); Dd = (x0, 0, zt)
            if s < 0:
                A, B, C, Dd = B, A, Dd, C
            _facet(kb, A, B, C, Dd, col, thick, course, rng, rows=rows)
        if ridge:
            kb.rcyl((x0 - 0.05, 0, zt + thick + 0.06), 0.15, x1 - x0 + 0.1, 'M_Paint', shade(col, -0.18), n=8, axis='x')
        for k, xs in enumerate((-L / 2, L / 2)):
            sg = -1 if k == 0 else 1
            if fill is not None and fill_ends[k]:
                kb.prism([(xs, -hd, zb - 0.02), (xs, hd, zb - 0.02), (xs, 0, zt + 0.02)], (-sg * 0.3, 0, 0), fill_mat, fill)
            if barge is not None and ends[k]:
                xe = xs + sg * (og - 0.02)
                for s in (1, -1):
                    ye = s * (hd + oe + 0.02)
                    zl = ze - 0.12
                    poly = [(xe, ye, zl), (xe, ye, zl + 0.36), (xe, 0, zt + thick + 0.2), (xe, 0, zt + thick - 0.16)]
                    kb.prism(poly, (sg * 0.16, 0, 0), barge_mat, barge, r=0.03, segs=1)
                kb.rbox((xe + sg * 0.08, 0, zt + thick + 0.1), (0.22, 0.34, 0.34), barge_mat, barge, r=0.06, segs=1)
    return zt


def hip_roof(kb, cx, cy, L, D, zb, pitch, col, rng, rot=0.0, oe=0.45, thick=0.18, course=0.44, trunc=None, top_col=None, rows=True):
    """Hip roof (or a mansard-like truncated hip when trunc = height of the sloped part)."""
    hl, hw = L / 2 + oe, D / 2 + oe
    ze = zb - oe * pitch
    inset = min(hl, hw) if trunc is None else min(trunc / pitch, min(hl, hw) - 0.3)
    zt = ze + inset * pitch
    tl, tw = max(0.0, hl - inset), max(0.0, hw - inset)
    E = [(-hl, hw), (hl, hw), (hl, -hw), (-hl, -hw)]      # clockwise seen from above, front first
    Tp = [(-tl, tw), (tl, tw), (tl, -tw), (-tl, -tw)]
    with kb.at(T(cx, cy, 0) @ Rz(rot)):
        for i in range(4):
            j = (i + 1) % 4
            A = (E[i][0], E[i][1], ze); B = (E[j][0], E[j][1], ze)
            C = (Tp[j][0], Tp[j][1], zt); Dd = (Tp[i][0], Tp[i][1], zt)
            _facet(kb, A, B, C, Dd, col, thick, course, rng, rows=rows)
            n = Vector((0, 0, 1))
            kb.rod((E[i][0], E[i][1], ze + thick + 0.05), (Tp[i][0], Tp[i][1], zt + thick + 0.05), 0.11, 'M_Paint', shade(col, -0.18), n=6)
        if trunc is None:
            if tl > 0.01:
                kb.rcyl((-tl - 0.1, 0, zt + thick + 0.05), 0.14, 2 * tl + 0.2, 'M_Paint', shade(col, -0.18), n=8, axis='x')
            elif tw > 0.01:
                kb.rcyl((0, -tw - 0.1, zt + thick + 0.05), 0.14, 2 * tw + 0.2, 'M_Paint', shade(col, -0.18), n=8, axis='y')
        else:
            kb.prism([(-tl, tw, zt), (tl, tw, zt), (tl, -tw, zt), (-tl, -tw, zt)], (0, 0, thick + 0.04), 'M_RoofFlat', top_col or hexc('#E2DCD0'))
            for (a, b) in zip(Tp, Tp[1:] + Tp[:1]):
                kb.rod((a[0], a[1], zt + thick + 0.08), (b[0], b[1], zt + thick + 0.08), 0.1, 'M_Paint', shade(col, -0.2), n=6)
    return zt


def dormer(kb, x, yw, zb, pitch, w, h, wallc, roofc, frame, rng, fmat='M_Wood', box=None, wall_mat='M_Plaster',
           set_back=0.55, barge=None, arch=False, boxwhite=False):
    """Gabled dormer sitting on a roof slope that rises from the wall plane yw (front, +Y) at
    eave height zb with the given pitch."""
    yd = yw - set_back
    zs = zb + set_back * pitch
    dpitch = 0.85
    rise = (w / 2 + 0.3) * dpitch
    dep = (h + rise + 0.2) / pitch + 0.3
    kb.rbox((x, yd - dep / 2, zs - 0.4 + (h + 0.4) / 2), (w, dep, h + 0.4), wall_mat, wallc, r=0.06, segs=1)
    ww = min(w - 0.7, 1.3)
    window(kb, x, zs + 0.35, ww, h - 0.75, frame, y=yd, fmat=fmat, mull=(2, 2 if not arch else 1), rng=rng, box=box, arch=arch, boxwhite=boxwhite)
    gable_roof(kb, x, yd - dep / 2 + 0.1, dep + 0.2, w, zs + h, dpitch, roofc, rng, rot=math.pi / 2, oe=0.3, og=0.3,
               fill=wallc, fill_mat=wall_mat, barge=barge if barge is not None else frame, barge_mat=fmat, ends=(False, True), fill_ends=(False, True), course=0.5)


def chimney(kb, x, y, z0, z1, col=None, mat='M_RedBrick', cap=None):
    col = col or through('M_RedBrick', '#C9735D')
    kb.rbox((x, y, (z0 + z1) / 2), (0.8, 0.8, z1 - z0), mat, col, r=0.06, segs=2)
    for k in range(int((z1 - z0) / 0.5)):
        if z0 + 0.3 + k * 0.5 > z1 - 0.6:
            break
    kb.rbox((x, y, z1 - 0.35), (0.92, 0.92, 0.14), mat, shade(col, 0.1), r=0.04, segs=1)
    kb.rbox((x, y, z1 + 0.06), (1.0, 1.0, 0.16), 'M_Stone', cap or through('M_Stone', '#D8CDBC'), r=0.05, segs=2)
    for dx in (-0.18, 0.18):
        kb.rcyl((x + dx, y, z1 + 0.12), 0.11, 0.32, 'M_Paint', hexc('#C8785A'), n=8, r2=0.09)


def stone_base(kb, x0, x1, y0, y1, h, col, rng, front_stones=True):
    """Fieldstone plinth with a row of soft pillow stones along the front."""
    kb.rbox(((x0 + x1) / 2, (y0 + y1) / 2, h / 2), (x1 - x0 + 0.16, y1 - y0 + 0.16, h), 'M_Stone', col, r=0.05, segs=1)
    if front_stones:
        x = x0 + 0.05
        row = 0
        while x < x1 - 0.2:
            sw = rng.uniform(0.7, 1.1)
            sw = min(sw, x1 - x)
            kb.rbox((x + sw / 2, y1 + 0.07, h * (0.3 if row % 2 == 0 else 0.68)), (sw - 0.06, 0.12, h * 0.42), 'M_Stone',
                    shade(col, rng.uniform(-0.12, 0.08)), r=0.05, segs=1)
            x += sw
            row += 1


def railing(kb, a, b, z0, h, col, mat='M_Wood', spacing=0.34, post=0.09):
    """Wooden railing from a to b (x, y) standing on z0: top + bottom rail and balusters."""
    a = Vector((a[0], a[1], 0)); b = Vector((b[0], b[1], 0))
    d = b - a
    L = d.length
    if L < 0.05:
        return
    ang = math.atan2(d.y, d.x)
    mid = (a + b) / 2
    kb.rbox((mid.x, mid.y, z0 + h), (L + 0.1, 0.1, 0.08), mat, col, r=0.03, segs=1, rot=ang)
    kb.fbox((mid.x, mid.y, z0 + 0.12), (L, 0.06, 0.06), mat, col, rot=ang)
    n = max(1, int(L / spacing))
    for k in range(n + 1):
        p = a + d * (k / n)
        kb.fbox((p.x, p.y, z0 + h / 2), (0.05, 0.05, h), mat, col, rot=ang)


def parasol(kb, x, y, z, col, rng, r=1.0):
    kb.rod((x, y, z), (x, y, z + 2.2), 0.03, 'M_Wood', wood('#B37B47'), n=6)
    kb.rcyl((x, y, z + 1.95), r, 0.35, 'M_Canvas', col, n=10, r2=0.06)
    kb.rcyl((x, y, z + 1.85), r, 0.1, 'M_Canvas', shade(col, -0.05), n=10)
    kb.sphere((x, y, z + 2.35), 0.06, 'M_Wood', wood('#B37B47'), subdiv=1)
    kb.rcyl((x, y, z), 0.35, 0.05, 'M_Paint', hexc('#F4EFE6'), n=10)
    kb.rcyl((x, y, z + 0.7), 0.4, 0.05, 'M_Paint', hexc('#F4EFE6'), n=10)
    kb.rod((x, y, z), (x, y, z + 0.7), 0.04, 'M_Paint', hexc('#F4EFE6'), n=6)


def vine(kb, x, y, z0, z1, rng, flower_cols=('#F59AB5', '#FF6F91', '#FFFFFF'), wiggle=0.35, step=0.55, r=0.28, axis=(1, 0, 0), out=(0, 1, 0)):
    """Climbing flower vine: a column of puffy leaf clumps with flowers creeping up a wall."""
    ax = Vector(axis); on = Vector(out)
    z = z0
    k = 0
    g = hexc(rng.choice(LEAF))
    while z < z1:
        off = math.sin(k * 1.3) * wiggle
        p = Vector((x, y, z)) + ax * off + on * (r * 0.55)
        kb.blob(p, r * rng.uniform(0.85, 1.15), shade(g, rng.uniform(-0.1, 0.06)), scale=(1, 0.7, 1))
        if rng.random() < 0.8:
            q = p + on * (r * 0.5) + ax * rng.uniform(-0.15, 0.15) + Vector((0, 0, rng.uniform(-0.1, 0.1)))
            kb.sphere(q, 0.075, 'M_LeafBlob', hexc(rng.choice(flower_cols)), subdiv=0)
        z += step * rng.uniform(0.8, 1.15)
        k += 1
