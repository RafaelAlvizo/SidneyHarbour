"""Shared helpers for the v0.7 'storybook' nature & street-prop pass.

  * puff_mass()  - a union of smooth, overlapping puffs (cloud-like tree crowns, shrubs).  Faces buried
                   inside a neighbouring puff are dropped, so the visible surface is a set of scalloped
                   domes with soft dark creases (vertex AO) - the look of the reference trees.
  * loft()       - smooth tube along a polyline with per-ring radius (trunks, branches, iron scrolls).
  * lathe()      - surface of revolution from an (r, z) profile, optional lobes (fir tiers, posts, pots).
  * daisy(), blossom_ball(), tulip(), blade() - tiny flowers and grass blades.
  * tint()       - vertex colour that lands on a target colour in game for a textured shared material
                   (Sidney/Lit multiplies the material's base colour by the vertex colour).
Only ADDS to cozylib; nothing there is changed."""
import bpy, bmesh, math, random
from mathutils import Vector, Matrix
from cozylib import MB, hexc, shade, hue_shift, material, export, clear_scene, reset

# Approximate in-game base colour of the shared materials = lerp(texture average, cozy palette, weight)
# (see SidneyAssets.cs Palette + the texture averages).  Untextured materials (M_Paint, M_LeafBlob,
# M_Ceramic, M_CarLight) are plain vertex colour.
BASE = {'M_Bark': '#785E4A', 'M_ArbutusBark': '#E8D2C0', 'M_Wood': '#A98868', 'M_WoodWarm': '#B18459',
        'M_PaintedMetal': '#E6E6E6', 'M_Metal': '#E6E6E6', 'M_Stone': '#CAB9A3', 'M_Rock': '#AAABAF',
        'M_ForestFloor': '#79684B', 'M_ConcreteSmooth': '#D4CCBD', 'M_Emissive': '#FFD99A'}
SAT = {'M_Bark': 1.0, 'M_ArbutusBark': 0.55}          # Sidney/Lit saturation (default 1.3)


def C(c):
    return hexc(c) if isinstance(c, str) else (tuple(c) if len(c) == 4 else (*c, 1.0))


def tint(mat, c):
    """Vertex colour giving roughly colour c in game on material `mat`."""
    c = C(c)
    if mat not in BASE:
        return c
    b = hexc(BASE[mat])
    return tuple(min(1.0, c[i] / max(0.05, b[i])) for i in range(3)) + (c[3],)


def clamp(x, a=0.0, b=1.0):
    return a if x < a else b if x > b else x


def smooth(e0, e1, x):
    t = clamp((x - e0) / (e1 - e0))
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3)) + ((a[3] + (b[3] - a[3]) * t,) if len(a) > 3 and len(b) > 3 else (1.0,))


def grad(stops, t):
    """stops: list of colours evenly spaced 0..1"""
    t = clamp(t) * (len(stops) - 1)
    i = min(int(t), len(stops) - 2)
    return mix(C(stops[i]), C(stops[i + 1]), t - i)


def with_a(c, a):
    return (c[0], c[1], c[2], a)


# ------------------------------------------------------------------------------------------ puffs
class Puff:
    def __init__(self, c, r, sz=0.9, bottom=0.75, sub=3, tone=0.0, col=None):
        self.c = Vector(c); self.r = r; self.sz = sz; self.bottom = bottom; self.sub = sub
        self.tone = tone; self.col = col

    def nd(self, p):
        d = p - self.c
        z = d.z / (self.sz * (self.bottom if d.z < 0 else 1.0))
        return math.sqrt(d.x * d.x + d.y * d.y + z * z) / self.r


def puff_mass(mb, puffs, mat, colfn, margin=0.985, crease=1.45, rng=None, wobble=0.0):
    """colfn(co, n, occ, puff) -> rgba.  occ = 1 open surface .. ~0.5 deep in a crease."""
    for i, pf in enumerate(puffs):
        bm = bmesh.new()
        if isinstance(pf.sub, tuple):
            bmesh.ops.create_uvsphere(bm, u_segments=pf.sub[0], v_segments=pf.sub[1], radius=1.0)
            if rng:     # random spin so the seams of neighbouring puffs don't line up
                bmesh.ops.rotate(bm, verts=bm.verts, matrix=Matrix.Rotation(rng.uniform(0, 6.28), 3, 'Z'))
        else:
            bmesh.ops.create_icosphere(bm, subdivisions=pf.sub, radius=1.0)
        ph = rng.uniform(0, 6.28) if rng else 0.0
        for v in bm.verts:
            co = v.co.copy()
            if wobble:
                co *= 1 + wobble * math.sin(co.x * 3.1 + ph) * math.sin(co.y * 2.7 + ph * 0.7) * math.sin(co.z * 2.3 + 1.1)
            if co.z < 0:
                co.z *= pf.bottom
            co.z *= pf.sz
            v.co = co * pf.r + pf.c
        others = [q for j, q in enumerate(puffs) if j != i and (q.c - pf.c).length < (q.r + pf.r) * 1.05]
        dead = [f for f in bm.faces if any(all(q.nd(v.co) < margin for v in f.verts) for q in others)]
        if dead:
            bmesh.ops.delete(bm, geom=dead, context='FACES')
        loose = [v for v in bm.verts if not v.link_faces]
        if loose:
            bmesh.ops.delete(bm, geom=loose, context='VERTS')
        if not bm.faces:
            bm.free(); continue

        def cf(co, n, pf=pf, others=others):
            occ = 1.0
            for q in others:
                d = q.nd(co)
                if d < crease:
                    occ = min(occ, 0.3 + 0.7 * smooth(0.97, crease, d))
            return colfn(co, n, occ, pf)
        mb.merge(bm, mat, (1, 1, 1, 1), smooth=True, colfn=cf)


def leafy(lo, mid, hi, z0, z1, ctr=None, ao_lo=0.62, rim=0.0):
    """Top-lit foliage gradient: deep shade underneath, fresh mid tone, yellow-green highlight on top."""
    lo, mid, hi = C(lo), C(mid), C(hi)

    def f(co, n, occ, pf):
        t = clamp((co.z - z0) / max(0.1, z1 - z0))
        up = n.z * 0.5 + 0.5
        L = clamp(-0.08 + 0.55 * t + 0.6 * up * up + (pf.tone if pf else 0))
        if pf is None or pf.col is None:
            pal = [lo, mid, hi]
            c = grad(pal, L)
        else:
            # a cushion of massed blossom: mottled flower colours on top, leaves peeking out underneath
            pal = [C(x) for x in pf.col]
            m = math.sin(co.x * 23.0 + co.y * 7.0) * math.sin(co.y * 19.0 - co.z * 5.0) * math.sin(co.z * 29.0 + co.x * 3.0)
            c = grad(pal, clamp(L + 0.35 * m))
            tl = (co.z - pf.c.z) / (pf.r * pf.sz)
            c = mix(c, grad([lo, mid, hi], L * 0.8), smooth(0.25, -0.35, tl))
            pal = [mix(pal[0], lo, 0.5)]
        c = mix(pal[0], c, 0.35 + 0.65 * occ)            # creases sink into the shade colour
        a = (ao_lo + (1 - ao_lo) * t) * (0.55 + 0.45 * occ)
        return with_a(c, clamp(a, 0.3, 1.0))
    return f


# ------------------------------------------------------------------------------------------ loft / lathe
def _frames(pts):
    pts = [Vector(p) for p in pts]
    ts = []
    for i in range(len(pts)):
        a = pts[max(0, i - 1)]; b = pts[min(len(pts) - 1, i + 1)]
        ts.append((b - a).normalized())
    u0 = Vector((1, 0, 0)) if abs(ts[0].x) < 0.9 else Vector((0, 1, 0))
    us = []
    u = (u0 - ts[0] * u0.dot(ts[0])).normalized()
    for t in ts:
        u = (u - t * u.dot(t)).normalized()
        us.append(u)
    return pts, ts, us


def loft(mb, pts, radii, mat, col, n=10, cap0=False, cap1=True, rfn=None, colfn=None, round1=False):
    """Smooth tube.  radii: list per point.  rfn(i, ang) -> radius multiplier (bumps/flutes).
    colfn(co, n) as in MB.merge.  round1: close the end with a little dome instead of a flat cap."""
    pts, ts, us = _frames(pts)
    bm = bmesh.new()
    rings = []
    for i, (p, t, u) in enumerate(zip(pts, ts, us)):
        v = t.cross(u)
        ring = []
        for k in range(n):
            a = k / n * math.tau
            r = radii[i] * (rfn(i, a) if rfn else 1.0)
            ring.append(bm.verts.new(p + (u * math.cos(a) + v * math.sin(a)) * r))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for k in range(n):
            k2 = (k + 1) % n
            bm.faces.new([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])
    if cap0:
        c = bm.verts.new(pts[0] - ts[0] * radii[0] * 0.15)
        for k in range(n):
            bm.faces.new([c, rings[0][(k + 1) % n], rings[0][k]])
    if cap1:
        c = bm.verts.new(pts[-1] + ts[-1] * radii[-1] * (0.6 if round1 else 0.1))
        for k in range(n):
            bm.faces.new([c, rings[-1][k], rings[-1][(k + 1) % n]])
    bm.normal_update()
    mb.merge(bm, mat, C(col), smooth=True, colfn=colfn)


def lathe(mb, prof, mat, col, n=16, at=(0, 0, 0), rfn=None, colfn=None, close_bottom=True, close_top=True, rot=0.0):
    """prof: [(r, z), ...] bottom -> top.  rfn(r, z, ang) -> new r (lobes etc).  Points with r<=1e-4 become poles."""
    at = Vector(at)
    bm = bmesh.new()
    rows = []
    for (r, z) in prof:
        if r <= 1e-4:
            rows.append([bm.verts.new(at + Vector((0, 0, z)))])
            continue
        row = []
        for k in range(n):
            a = k / n * math.tau + rot
            rr = rfn(r, z, a) if rfn else r
            row.append(bm.verts.new(at + Vector((math.cos(a) * rr, math.sin(a) * rr, z))))
        rows.append(row)
    for i in range(len(rows) - 1):
        A, B = rows[i], rows[i + 1]
        if len(A) == 1 and len(B) == 1:
            continue
        for k in range(n):
            k2 = (k + 1) % n
            if len(A) == 1:
                bm.faces.new([A[0], B[k], B[k2]])
            elif len(B) == 1:
                bm.faces.new([A[k], A[k2], B[0]])
            else:
                bm.faces.new([A[k], A[k2], B[k2], B[k]])
    if close_bottom and len(rows[0]) > 1:
        bm.faces.new(list(reversed(rows[0])))
    if close_top and len(rows[-1]) > 1:
        bm.faces.new(rows[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mb.merge(bm, mat, C(col), smooth=True, colfn=colfn)


# ------------------------------------------------------------------------------------------ flowers & grass
def _basis(nrm):
    nrm = Vector(nrm).normalized()
    u = Vector((0, 0, 1)).cross(nrm)
    if u.length < 1e-3:
        u = Vector((1, 0, 0))
    u.normalize()
    return nrm, u, nrm.cross(u)


def daisy(mb, p, nrm, r, petal, centre='#FFC94A', petals=5, mat='M_LeafBlob', spin=0.0, cup=0.25):
    """Flat star flower (rounded petals) facing nrm, with a raised dome centre.  ~30 tris."""
    nrm, u, v = _basis(nrm)
    p = Vector(p) + nrm * 0.01
    bm = bmesh.new()
    c0 = bm.verts.new(p + nrm * r * 0.08)
    ring = []
    for k in range(petals):
        base = spin + k / petals * math.tau
        for da, rr in ((-0.5, 0.32), (-0.24, 0.92), (0.0, 1.0), (0.24, 0.92)):
            a = base + da * math.tau / petals
            q = p + (u * math.cos(a) + v * math.sin(a)) * r * rr + nrm * r * cup * rr * rr
            ring.append(bm.verts.new(q))
    m = len(ring)
    for k in range(m):
        bm.faces.new([c0, ring[k], ring[(k + 1) % m]])
    bm.normal_update()
    pc = C(petal)
    mb.merge(bm, mat, pc, smooth=True, colfn=lambda co, n: with_a(mix(shade(pc, -0.12), pc, clamp((co - p).length / r * 1.6)), 1.0))
    # centre: a little 5-sided dome
    bm = bmesh.new()
    top = bm.verts.new(p + nrm * r * 0.2)
    rim = [bm.verts.new(p + nrm * r * 0.1 + (u * math.cos(k / 5 * math.tau) + v * math.sin(k / 5 * math.tau)) * r * 0.3) for k in range(5)]
    for k in range(5):
        bm.faces.new([top, rim[k], rim[(k + 1) % 5]])
    bm.normal_update()
    mb.merge(bm, mat, C(centre), smooth=True)


def blossom_ball(mb, p, r, col, mat='M_LeafBlob', sub=1, squash=0.8):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    cc = C(col)
    pz = Vector(p).z
    mb.merge(bm, mat, cc, Matrix.Translation(Vector(p)) @ Matrix.Diagonal((1, 1, squash, 1)), smooth=True,
             colfn=lambda co, n: with_a(mix(shade(cc, -0.18), shade(cc, 0.12), n.z * 0.5 + 0.5), 1.0))


def tulip(mb, p, h, r, col, leaf='#5DAA4A', mat='M_LeafBlob', lean=(0, 0)):
    """Stem + cup of 3 rounded petals (lobed lathe)."""
    p = Vector(p)
    top = p + Vector((lean[0], lean[1], h))
    loft(mb, [p, p + (top - p) * 0.5, top], [r * 0.16, r * 0.14, r * 0.12], mat, leaf, n=4, cap1=False)
    cc = C(col)
    prof = [(0.0, -r * 0.1), (r * 0.6, 0.0), (r * 0.95, r * 0.45), (r * 0.9, r * 1.05), (r * 0.55, r * 1.25), (0.0, r * 0.95)]
    lathe(mb, prof, mat, cc, n=6, at=top, rfn=lambda rr, z, a: rr * (1 + 0.16 * math.cos(3 * a) * clamp(z / r)),
          colfn=lambda co, n: with_a(mix(shade(cc, -0.2), shade(cc, 0.1), clamp((co.z - top.z) / (r * 1.2))), 1.0))


def blade(mb, p, h, w, ang, bend, lo, hi, mat='M_LeafBlob', segs=3, sides=3):
    """Chunky tapered grass blade with a triangular cross-section, curving outwards."""
    p = Vector(p)
    d = Vector((math.cos(ang), math.sin(ang), 0))
    pts, radii = [], []
    for i in range(segs + 1):
        t = i / segs
        pts.append(p + d * bend * h * t * t + Vector((0, 0, h * t * (1 - 0.18 * t * t))))
        radii.append(w * (1 - 0.92 * t))
    lo, hi = C(lo), C(hi)
    z0 = p.z
    loft(mb, pts, radii, mat, lo, n=sides, cap1=True, round1=False,
         colfn=lambda co, n: with_a(grad([lo, mix(lo, hi, 0.55), hi], (co.z - z0) / h), 0.6 + 0.4 * clamp((co.z - z0) / h)))


# ------------------------------------------------------------------------------------------ preview shading
def preview_materials(objs=None):
    """Make Cycles previews behave like Sidney/Lit: base colour x vertex colour, then the cozy saturation."""
    for m in bpy.data.materials:
        if not m.use_nodes:
            continue
        nt = m.node_tree
        b = nt.nodes.get('Principled BSDF')
        if not b:
            continue
        vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = 'Col'
        mul = nt.nodes.new('ShaderNodeMixRGB'); mul.blend_type = 'MULTIPLY'; mul.inputs[0].default_value = 1.0
        base = hexc(BASE.get(m.name, '#FFFFFF'))
        if m.name == 'M_CarLight':
            base = (0.92, 0.93, 0.9, 1)
        mul.inputs[1].default_value = tuple(c ** 2.2 for c in base[:3]) + (1,)
        nt.links.new(vc.outputs['Color'], mul.inputs[2])
        hs = nt.nodes.new('ShaderNodeHueSaturation'); hs.inputs['Saturation'].default_value = SAT.get(m.name, 1.3)
        nt.links.new(mul.outputs[0], hs.inputs['Color'])
        gm = nt.nodes.new('ShaderNodeGamma'); gm.inputs[1].default_value = 0.9
        nt.links.new(hs.outputs[0], gm.inputs[0])
        nt.links.new(gm.outputs[0], b.inputs['Base Color'])
        b.inputs['Roughness'].default_value = 0.75
        if m.name in ('M_Emissive', 'M_LampGlow'):
            b.inputs['Emission Strength'].default_value = 0.6
            nt.links.new(gm.outputs[0], b.inputs['Emission Color'])
        if m.name == 'M_GlassClear':
            b.inputs['Base Color'].default_value = (0.7, 0.85, 0.9, 1)
            for l in list(nt.links):
                if l.to_socket == b.inputs['Base Color']:
                    nt.links.remove(l)
            b.inputs['Alpha'].default_value = 0.35


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons) + sum(tris(c) for c in o.children if c.type == 'MESH')


def tbox(mb, M, s, mat, col, bevel=0.0, segs=1, colfn=None):
    """Box of size s, bevelled, placed by an arbitrary 4x4 matrix M (rotations allowed)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(s), verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(bevel, min(s) * 0.49), segments=segs, profile=0.5, affect='EDGES', clamp_overlap=True)
    mb.merge(bm, mat, C(col), M, smooth=bevel > 0, colfn=colfn)


def prism(mb, poly, y0, y1, mat, col, colfn=None, smooth_sides=True, caps=True):
    """Extrude a closed 2D outline poly [(x, z), ...] (counter-clockwise seen from -Y) along Y from y0 to y1."""
    bm = bmesh.new()
    A = [bm.verts.new((x, y0, z)) for x, z in poly]
    B = [bm.verts.new((x, y1, z)) for x, z in poly]
    n = len(poly)
    for k in range(n):
        bm.faces.new([A[k], A[(k + 1) % n], B[(k + 1) % n], B[k]])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mb.merge(bm, mat, C(col), smooth=smooth_sides, colfn=colfn)
    if caps:
        for y, rev in ((y0, False), (y1, True)):
            pts = [(x, y, z) for x, z in poly]
            mb.face(pts, mat, C(col) if colfn is None else colfn(Vector(pts[0]), Vector((0, 1, 0))), out=(0, -1 if not rev else 1, 0))
