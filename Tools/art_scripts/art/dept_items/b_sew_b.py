"""Stitching room items, part B (design folder Stitching Room): seating, storage, tables and the decorative windows."""
import math, random
from dept_items.common import *

# ------------------------------------------------------------------ local helpers

MI = Matrix.Identity(4)


def sheet(kb, P, mat, colr, uv=None, out=None, smooth=True):
    """A grid surface P[i][j] (rows i, columns j) drawn into kb (honours kb.at), shared vertices so it shades smooth.
    out (local vector) picks the side the faces look at; uv[i][j] optional (default: the grid fractions)."""
    rows, cols = len(P), len(P[0])
    flip = False
    if out is not None:
        i = (rows - 1) // 2; j = (cols - 1) // 2
        a, b, d = Vector(P[i][j]), Vector(P[i][j + 1]), Vector(P[i + 1][j])
        if (b - a).cross(d - a).dot(Vector(out)) < 0:
            flip = True
    bm = kb.bm; M = kb.M
    V = [[bm.verts.new(M @ Vector(p)) for p in row] for row in P]
    mi = kb.mi(mat)
    c = tuple(colr) if len(colr) == 4 else (*colr, 1)
    for i in range(rows - 1):
        for j in range(cols - 1):
            idx = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
            if flip:
                idx.reverse()
            try:
                f = bm.faces.new([V[a][b] for a, b in idx])
            except ValueError:
                continue
            f.material_index = mi; f.smooth = smooth
            for l, (a, b) in zip(f.loops, idx):
                l[kb.col] = c
                l[kb.uv].uv = uv[a][b] if uv else (b / (cols - 1), a / (rows - 1))


def picture_uv(kb, x0, x1, z0, z1, y, tex, u0=0.0, u1=1.0, v0=0.0, v1=1.0):
    """picture() with a sub-rectangle of the texture (u0 at the viewer's left = x1)."""
    m = tex_mat(tex)
    return kb.face([(x1, y, z0), (x0, y, z0), (x0, y, z1), (x1, y, z1)], m, (1, 1, 1, 1),
                   uvs=[(u0, v0), (u1, v0), (u1, v1), (u0, v1)], out=(0, 1, 0))


def disc_tex(kb, c, r, tex, n=20, back=None):
    """A round textured disc standing in the x/z plane facing +Y (embroidery inside a hoop)."""
    m = tex_mat(tex)
    for k in range(n):
        a0 = 2 * math.pi * k / n; a1 = 2 * math.pi * (k + 1) / n
        pts = [(c[0], c[1], c[2]), (c[0] + math.cos(a1) * r, c[1], c[2] + math.sin(a1) * r), (c[0] + math.cos(a0) * r, c[1], c[2] + math.sin(a0) * r)]
        uvs = [(0.5 - (p[0] - c[0]) / (2 * r), 0.5 + (p[2] - c[2]) / (2 * r)) for p in pts]
        kb.face(pts, m, (1, 1, 1, 1), uvs=uvs, out=(0, 1, 0))
        if back is not None:
            kb.face([(p[0], p[1] - 0.004, p[2]) for p in pts], 'M_Canvas', back, out=(0, -1, 0))


def soft2(kb, c, half, mat, colr, n1=3.0, n2=3.0, deform=None, xs=None, ys=None, zs=None):
    bm, _ = toylib.rbox(half, n1=n1, n2=n2, xs=xs, ys=ys, zs=zs, center=c, deform=deform)
    put(kb, bm, mat, colr, True)


def resample(pts, step):
    pts = [Vector(p) for p in pts]
    out = [pts[0]]
    for a, b in zip(pts[:-1], pts[1:]):
        n = max(1, int(round((b - a).length / step)))
        for k in range(1, n + 1):
            out.append(a.lerp(b, k / n))
    return out


def braid(kb, pts, r, colr, mat='M_Upholstery', sides=6, phase=0, depth=0.32):
    """A chunky knit rib: a tube that swells and pinches every other ring (reads as a chain of stitches)."""
    P = resample(pts, r * 1.05)
    bm = toylib.sweep([tuple(p) for p in P], r, sides=sides, caps=True)
    bm.verts.ensure_lookup_table()
    for i, p in enumerate(P):
        f = 1 - depth * ((i + phase) % 2)
        for k in range(sides):
            v = bm.verts[i * sides + k]
            v.co = p + (v.co - p) * f
    put(kb, bm, mat, colr, True)


def tex_pillow(kb, M, w, h, d, tex, back_col, n=6, pinch=0.1, mat_back='M_Upholstery'):
    """A plump pillow whose front (+Y in M) carries a print texture; the back is plain fabric."""
    F, B, U = [], [], []
    for i in range(n + 1):
        ez = -1 + 2 * i / n
        rf, rb, ru = [], [], []
        for j in range(n + 1):
            ex = -1 + 2 * j / n
            x = ex * w / 2 * (1 - pinch * (1 - ez * ez)); z = ez * h / 2 * (1 - pinch * (1 - ex * ex))
            y = d / 2 * ((1 - ex * ex) * (1 - ez * ez)) ** 0.45
            rf.append((x, y, z)); rb.append((x, -y, z)); ru.append(((1 - ex) / 2, (ez + 1) / 2))
        F.append(rf); B.append(rb); U.append(ru)
    with kb.at(M):
        sheet(kb, F, tex_mat(tex), (1, 1, 1, 1), uv=U, out=(0, 1, 0))
        sheet(kb, B, mat_back, back_col, out=(0, -1, 0))


def drape(kb, x0, x1, ztop, zbot, y, folds, amp, mat, colr, flare=0.0, nz=5, back_col=None, uvs=None, head=None,
          swing=0.0):
    """A pleated curtain panel hanging in the x/z plane at y (folds bulge towards +Y), facing +Y.  flare spreads the
    hem, swing pulls the hem sideways (tie-back look); uvs = texture tiles per metre (else 0..1)."""
    nx = folds * 6
    P, U = [], []
    for i in range(nz + 1):
        t = i / nz
        z = ztop + (zbot - ztop) * t
        a = amp * (0.8 + 0.5 * t)
        row, urow = [], []
        for j in range(nx + 1):
            s = j / nx
            x = x0 + (x1 - x0) * s + (s - 0.5) * flare * t * t + swing * t * t
            yy = y + a * 0.5 * (1 - math.cos(2 * math.pi * folds * s))
            zz = z + (0.015 * math.cos(2 * math.pi * folds * s) if i == nz else 0)
            row.append((x, yy, zz))
            urow.append((-x * uvs, zz * uvs) if uvs else (1 - s, 1 - t))
        P.append(row); U.append(urow)
    sheet(kb, P, mat, colr, uv=U, out=(0, 1, 0))
    sheet(kb, [[(p[0], p[1] - 0.006, p[2]) for p in row] for row in P], 'M_Canvas' if mat.startswith('TX_') else mat,
          back_col or shade(colr, -0.1), out=(0, -1, 0))
    if head:
        tube(kb, [(p[0], p[1] + 0.006, p[2] - 0.01) for p in P[0]], head[0], head[1], head[2], sides=5)
    return P


def fold_slab(kb, x0, x1, zr, R, fdrop, bdrop, th, tex, colr, edge, n_arc=6):
    """A folded quilt hanging over a rung along x at (y=0, z=zr): front panel at +Y (textured), round fold of radius
    R over the top, back panel; th = thickness."""
    prof, nrm = [], []
    for z in (zr - fdrop, zr - fdrop * 0.5, zr):
        prof.append(Vector((R, z))); nrm.append(Vector((1, 0)))
    for k in range(1, n_arc):
        a = k / n_arc * math.pi
        prof.append(Vector((R * math.cos(a), zr + R * math.sin(a)))); nrm.append(Vector((math.cos(a), math.sin(a))))
    for z in (zr, zr - bdrop * 0.5, zr - bdrop):
        prof.append(Vector((-R, z))); nrm.append(Vector((-1, 0)))
    s = [0.0]
    for a, b in zip(prof[:-1], prof[1:]):
        s.append(s[-1] + (b - a).length)
    outer = [p + n * th / 2 for p, n in zip(prof, nrm)]
    inner = [p - n * th / 2 for p, n in zip(prof, nrm)]
    def V(p, x):
        return (x, p.x, p.y)
    P = [[V(p, x0), V(p, x1)] for p in outer]
    U = []
    for si in s:
        v = si / fdrop if si <= fdrop else 1 - (si - fdrop) / fdrop * 0.5
        U.append([(1.0, v), (0.0, v)])
    mid = (len(prof) - 1) // 2
    om = nrm[mid] + nrm[mid + 1]
    if tex:
        sheet(kb, P, tex_mat(tex), (1, 1, 1, 1), uv=U, out=(0, om.x, om.y))
    else:
        sheet(kb, P, 'M_Quilt', colr, out=(0, om.x, om.y))
    sheet(kb, [[V(p, x0), V(p, x1)] for p in inner], 'M_Quilt', edge, out=(0, -om.x, -om.y))
    for x, sx in ((x0, -1), (x1, 1)):
        sheet(kb, [[V(o, x), V(i, x)] for o, i in zip(outer, inner)], 'M_Quilt', edge, out=(sx, 0, 0))
    for k in (0, len(prof) - 1):
        sheet(kb, [[V(outer[k], x0), V(outer[k], x1)], [V(inner[k], x0), V(inner[k], x1)]], 'M_Quilt', edge, out=(0, 0, -1))


def se_loop(cx, cy, z, a, b, n=3.0, count=28):
    """Points round a superellipse (for piping round a soft cushion)."""
    pts = []
    for k in range(count + 1):
        t = 2 * math.pi * k / count
        c, s_ = math.cos(t), math.sin(t)
        pts.append((cx + a * math.copysign(abs(c) ** (2 / n), c), cy + b * math.copysign(abs(s_) ** (2 / n), s_), z))
    return pts


def rrect(w, d, rad, cx=0.0, cy=0.0, z=0.0, n=4):
    pts = []
    for (sx, sy, a0) in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        ccx = cx + sx * (w / 2 - rad); ccy = cy + sy * (d / 2 - rad)
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n)
            pts.append((ccx + rad * math.cos(a), ccy + rad * math.sin(a), z))
    return pts


def facet(A, B, toward):
    """Local frame for a wall facet from A to B (x/y floor points): local x along the facet, local +Y facing the
    point `toward`, origin at the middle.  Returns (matrix, length)."""
    A = Vector((A[0], A[1], 0)); B = Vector((B[0], B[1], 0))
    ex = (B - A).normalized(); n = Vector((-ex.y, ex.x, 0)); mid = (A + B) / 2
    if n.dot(Vector((toward[0], toward[1], 0)) - mid) < 0:
        ex = -ex; n = -n
    M = Matrix(((ex.x, n.x, 0, mid.x), (ex.y, n.y, 0, mid.y), (0, 0, 1, 0), (0, 0, 0, 1)))
    return M, (B - A).length


# ---- small props
HONEY = col('#D48A3E'); HONEY_L = col('#E3A55C')
WICKER = through('M_Wicker', '#D9A85E')


def spool(kb, c, r, h, thread, flange=None, upright=True):
    fl = flange or col('#EBCB98')
    x, y, z = c
    if upright:
        kb.rcyl((x, y, z), r * 1.15, h * 0.12, 'M_Paint', fl, n=10)
        kb.rcyl((x, y, z + h * 0.12), r, h * 0.76, 'M_Upholstery', thread, n=10)
        kb.rcyl((x, y, z + h * 0.88), r * 1.15, h * 0.12, 'M_Paint', fl, n=10)
    else:       # lying along x
        kb.rcyl((x - h / 2, y, z), r * 1.15, h * 0.12, 'M_Paint', fl, n=10, axis='x')
        kb.rcyl((x - h / 2 + h * 0.12, y, z), r, h * 0.76, 'M_Upholstery', thread, n=10, axis='x')
        kb.rcyl((x + h / 2 - h * 0.12, y, z), r * 1.15, h * 0.12, 'M_Paint', fl, n=10, axis='x')


def fabric_stack(kb, x, y, z, w, d, layers, r=0.012):
    """Folded fabrics stacked from z up; layers = [(thickness, colour), ...].  Returns the top height."""
    for k, (t, c) in enumerate(layers):
        dx = (0.006 if k % 2 else -0.004)
        kb.rbox((x + dx, y, z + t / 2), (w, d, t), 'M_Upholstery', c, r=min(r, t * 0.45), segs=2)
        z += t
    return z


def basket(kb, c, w, d, h, handle=False, rim=True):
    x, y, z = c
    kb.rbox((x, y, z + h / 2), (w, d, h), 'M_Wicker', WICKER, r=0.015, segs=2)
    kb.rbox((x, y, z + h - 0.004), (w - 0.03, d - 0.03, 0.01), 'M_Wicker', shade(WICKER, -0.35), r=0.002, segs=1)
    if rim:
        pts = se_loop(x, y, z + h, w / 2, d / 2, 5.0, 24)
        tube(kb, pts, 0.009, 'M_Wicker', shade(WICKER, 0.08), sides=5, caps=False)
    if handle:
        tube(kb, arc_pts((x, y, z + h), (w * 0.4, h * 0.6), 0, math.pi, 8, 'xz'), 0.008, 'M_Wicker', WICKER, sides=5)


def jar(kb, c, r, h, fill, lid=None, buttons=None):
    """A glass jar (contents as a solid core) with a wooden lid; buttons = colour of a few buttons on the front."""
    x, y, z = c
    lid = lid or HONEY
    lathe(kb, [(0.003, 0), (0.003, r * 0.85), (h * 0.7, r * 0.84), (h * 0.84, r * 0.55), (h * 0.84, 0)], 'M_Paint', fill, segs=10, c=(x, y, z))
    lathe(kb, [(0, 0), (0, r), (h * 0.8, r), (h * 0.88, r * 0.75), (h * 0.9, 0)], 'M_GlassClear', (0.9, 0.95, 1, 1), segs=12, c=(x, y, z))
    kb.rcyl((x, y, z + h * 0.86), r * 0.8, h * 0.14, 'M_Paint', lid, n=12)
    if buttons:
        for k, (bx, bz) in enumerate(((-0.4, 0.25), (0.35, 0.35), (-0.05, 0.55), (0.4, 0.68), (-0.45, 0.62))):
            kb.rcyl((x + bx * r, y + r * 0.85, z + bz * h), r * 0.26, 0.006, 'M_Paint', shade(buttons, 0.08 * (k % 2)), n=8, axis='y')


def yarn(kb, c, r, colr):
    kb.sphere(c, r, 'M_Upholstery', colr, subdiv=2)
    for k in range(3):
        a = k * 1.1
        M = toylib.look_matrix((math.cos(a), math.sin(a) * 0.5, 0.7), c)
        with kb.at(M):
            ring(kb, (0, 0, 0), r * 0.98, r * 0.09, 'M_Upholstery', shade(colr, -0.1), n=14, sides=4)


def pincushion(kb, c, r, colr=None):
    colr = colr or col('#EE8A6C')
    x, y, z = c
    lathe(kb, [(0, 0), (0, r * 0.7), (r * 0.35, r), (r * 0.9, r * 0.85), (r * 1.25, r * 0.4), (r * 1.3, 0)], 'M_Upholstery', colr, segs=12, c=(x, y, z))
    for k in range(6):
        a = k / 6 * 2 * math.pi
        kb.rod((x, y, z + r * 1.32), (x + math.cos(a) * r * 0.9, y + math.sin(a) * r * 0.9, z + r * 0.3), r * 0.05, 'M_Upholstery', shade(colr, -0.15), n=4)
    kb.sphere((x, y, z + r * 1.3), r * 0.2, 'M_LeafBlob', LEAF, subdiv=1, scale=(1, 1, 0.5))
    for k, pc in enumerate(('#7FC4D9', '#F4C542', '#E8879C', '#9BCB7B')):
        a = k * 1.6 + 0.4
        b = (x + math.cos(a) * r * 0.4, y + math.sin(a) * r * 0.4, z + r * 1.1)
        t = (b[0] + math.cos(a) * r * 0.35, b[1] + math.sin(a) * r * 0.35, b[2] + r * 0.9)
        kb.rod(b, t, 0.0025, 'M_Metal', STEEL, n=4)
        kb.sphere(t, r * 0.16, 'M_Paint', col(pc), subdiv=1)


def scissors(kb, M, handle, blade_mat='M_Metal', blade=STEEL, s=1.0):
    """Scissors lying in the local x/y plane (blades towards +x); M places them."""
    with kb.at(M @ S(s)):
        for sy in (-1, 1):
            ring(kb, (-0.05, sy * 0.022, 0.006), 0.02, 0.006, 'M_Paint', handle, n=12, sides=5)
            kb.rod((-0.03, sy * 0.012, 0.006), (0.09, -sy * 0.004, 0.006), 0.006, blade_mat, blade, n=4)
        kb.sphere((0.0, 0, 0.008), 0.007, 'M_Metal', STEEL, subdiv=1)


def sewing_machine(kb, M, body=None, accent=None, s=1.0, heart=False):
    """A cozy sewing machine facing +Y in M, ~0.42 wide x 0.2 deep x 0.32 high at s = 1 (handwheel on the -x side)."""
    body = body or col('#F3E7D3'); accent = accent or col('#7FB8A2')
    with kb.at(M @ S(s)):
        kb.rbox((0, 0, 0.03), (0.42, 0.2, 0.06), 'M_Paint', shade(body, -0.04), r=0.02, segs=2)
        kb.rbox((-0.13, -0.01, 0.17), (0.13, 0.16, 0.24), 'M_Paint', body, r=0.04, segs=3)       # pillar
        kb.rbox((0.0, -0.01, 0.255), (0.40, 0.15, 0.10), 'M_Paint', body, r=0.045, segs=3)       # arm
        kb.rbox((0.15, -0.01, 0.2), (0.09, 0.13, 0.13), 'M_Paint', body, r=0.03, segs=2)        # head
        kb.rbox((0.0, 0.066, 0.25), (0.22, 0.01, 0.05), 'M_Paint', shade(body, -0.06), r=0.004, segs=1)
        kb.rod((0.16, 0.02, 0.14), (0.16, 0.02, 0.08), 0.004, 'M_Metal', STEEL, n=4)            # needle bar
        kb.rbox((0.16, 0.02, 0.065), (0.04, 0.03, 0.006), 'M_Metal', STEEL, r=0.002, segs=1)   # presser foot
        kb.rcyl((-0.205, -0.01, 0.2), 0.055, 0.03, 'M_Paint', accent, n=14, axis='x')         # handwheel
        kb.rcyl((-0.215, -0.01, 0.2), 0.03, 0.02, 'M_Paint', shade(accent, -0.15), n=10, axis='x')
        kb.sphere((-0.08, 0.075, 0.18), 0.022, 'M_Paint', accent, subdiv=1, scale=(1, 0.5, 1))  # dial
        kb.rod((-0.08, -0.02, 0.3), (-0.08, -0.02, 0.33), 0.004, 'M_Metal', STEEL, n=4)
        spool(kb, (-0.08, -0.02, 0.305), 0.018, 0.05, col('#EF8F6E'))
        if heart:
            for dx in (-0.012, 0.012):
                kb.sphere((-0.1 + dx, 0.08, 0.13), 0.017, 'M_Paint', col('#EE8E95'), subdiv=1, scale=(1, 0.4, 1))
            kb.sphere((-0.1, 0.08, 0.115), 0.016, 'M_Paint', col('#EE8E95'), subdiv=1, scale=(1, 0.4, 1))


def pencil_cup(kb, c, cup_col=None, items=('scissors', 'brush', 'pencil')):
    x, y, z = c
    cup_col = cup_col or col('#F4EAD8')
    lathe(kb, [(0, 0), (0, 0.04), (0.11, 0.042), (0.11, 0.036), (0.012, 0.034), (0.012, 0)], 'M_Ceramic', cup_col, segs=14, c=(x, y, z))
    kb.sphere((x, y + 0.04, z + 0.055), 0.012, 'M_Paint', col('#9DB86E'), subdiv=1, scale=(0.6, 0.3, 1.4))
    kb.sphere((x + 0.014, y + 0.039, z + 0.05), 0.01, 'M_Paint', col('#9DB86E'), subdiv=1, scale=(0.6, 0.3, 1.2))
    if 'scissors' in items:
        for sx in (-1, 1):
            ring(kb, (x + sx * 0.018, y + 0.005, z + 0.16), (0.016, 0.022), 0.005, 'M_Paint', col('#7CC2AE'), n=10, plane='xz', sides=4)
        kb.rod((x, y, z + 0.13), (x, y, z + 0.06), 0.005, 'M_Metal', STEEL, n=4)
    if 'brush' in items:
        kb.rod((x - 0.018, y - 0.01, z + 0.05), (x - 0.03, y - 0.012, z + 0.2), 0.006, 'M_Paint', HONEY, n=5)
        kb.sphere((x - 0.031, y - 0.012, z + 0.21), 0.009, 'M_Paint', col('#F3E3C7'), subdiv=1, scale=(1, 1, 1.6))
    if 'pencil' in items:
        kb.rod((x + 0.02, y - 0.012, z + 0.05), (x + 0.035, y - 0.014, z + 0.19), 0.006, 'M_Paint', col('#EE9A7F'), n=6)


# ====================================================================== SEATING
@item('dept_sew_pink_vintage_chair')
def pink_vintage_chair(kb):
    """Silla Vintage de Artesania Rosa.png: a carved cream swivel chair, balloon back and seat in pink linen, five-star
    base on grey castors."""
    cream = col('#F3E8D8'); cream_d = shade(cream, -0.1); pink = col('#E8A39F'); pink_d = shade(pink, -0.14)
    bud = col('#F1D9A2')
    # five-star base
    lathe(kb, [(0.07, 0), (0.07, 0.05), (0.1, 0.066), (0.16, 0.062), (0.19, 0.048), (0.215, 0.044), (0.215, 0)], 'M_Paint', cream, segs=16)
    for k in range(5):
        a = math.pi / 2 + 2 * math.pi * k / 5
        ca, sa = math.cos(a), math.sin(a)
        pts = [(ca * r, sa * r, z) for r, z in ((0.04, 0.12), (0.12, 0.122), (0.2, 0.108), (0.27, 0.088), (0.3, 0.08))]
        tube(kb, pts, 0.027, 'M_Paint', cream, sides=8)
        kb.sphere((ca * 0.3, sa * 0.3, 0.075), 0.03, 'M_Paint', cream, subdiv=1, scale=(1, 1, 0.8))
        with kb.at(T((ca * 0.3, sa * 0.3, 0.032)) @ Rz(a)):
            kb.rcyl((0, -0.022, 0), 0.032, 0.044, 'M_PaintedMetal', col('#A9A7A6'), n=12, axis='y')
            kb.rcyl((0, -0.025, 0), 0.016, 0.05, 'M_Metal', STEEL_D, n=8, axis='y')
    kb.rcyl((0, 0, 0.2), 0.022, 0.17, 'M_Metal', STEEL, n=12)
    lathe(kb, [(0.33, 0), (0.33, 0.06), (0.37, 0.085), (0.38, 0)], 'M_Paint', cream_d, segs=14)
    # seat: carved cream apron, plump pink cushion with piping, carved flower spray on the front
    soft(kb, (0, 0.0, 0.395), (0.26, 0.245, 0.035), 'M_Paint', cream, 3.2, 3.0)
    soft(kb, (0, 0.005, 0.46), (0.25, 0.235, 0.06), 'M_Upholstery', pink, 2.8, 2.6)
    tube(kb, se_loop(0, 0.005, 0.425, 0.252, 0.237, 2.8), 0.01, 'M_Upholstery', pink_d, sides=5, caps=False)
    flower(kb, (0, 0.243, 0.395), 0.034, cream, bud, petals=5, normal=(0, 1, 0))
    for sx in (-1, 1):
        for k in range(3):
            kb.sphere((sx * (0.045 + k * 0.028), 0.236, 0.395 + (0.004 if k % 2 else -0.004)), 0.016, 'M_Paint', cream_d, subdiv=1, scale=(1.5, 0.45, 0.7))
    # balloon back, tilted back
    zb, H = 0.06, 0.5
    prof = [(0, 0.17), (0.15, 0.165), (0.3, 0.172), (0.5, 0.205), (0.7, 0.222), (0.85, 0.21), (0.94, 0.18), (1.0, 0.13)]
    def hw(t):
        t = max(0, min(1, t))
        for (t0, w0), (t1, w1) in zip(prof[:-1], prof[1:]):
            if t <= t1:
                u = (t - t0) / (t1 - t0); u = u * u * (3 - 2 * u)
                return w0 + (w1 - w0) * u
        return prof[-1][1]
    hwmax = 0.222
    with kb.at(T((0, -0.2, 0.44)) @ Rx(0.15)):
        hz = H * 0.49
        zc = zb + H * 0.5
        def deform(p):
            t = (p.z + hz) / (2 * hz)
            return (p.x * hw(0.05 + t * 0.9) / hwmax, p.y, p.z)
        soft2(kb, (0, 0, zc), (hwmax - 0.008, 0.04, hz), 'M_Upholstery', pink, 3.0, 4.0, deform,
              zs=lattice_z(), xs=[-1, -0.8, -0.4, 0.4, 0.8, 1])
        # piping round the pad
        pip = []
        for k in range(17):
            t = k / 16
            pip.append((-(hw(0.05 + t * 0.9) - 0.006), 0.012, zc - hz + 0.01 + t * (2 * hz - 0.02)))
        tube(kb, pip, 0.008, 'M_Upholstery', pink_d, sides=4)
        tube(kb, [(-p[0], p[1], p[2]) for p in pip], 0.008, 'M_Upholstery', pink_d, sides=4)
        # carved frame: down the left post, round the arched top, down the right post
        pts = []
        for k in range(10):
            t = k / 9 * 0.93
            pts.append((hw(t) + 0.022, 0, zb - 0.07 + (t / 0.93) * (H * 0.93 + 0.07)))
        top = []
        r0 = hw(0.93) + 0.022; zt = zb + H * 0.93
        for k in range(1, 12):
            a = k / 12 * math.pi
            top.append((math.cos(a) * r0, 0, zt + math.sin(a) * 0.085))
        loop = pts + top + [(-p[0], p[1], p[2]) for p in reversed(pts)]
        tube(kb, loop, 0.03, 'M_Paint', cream, sides=8)
        # crest: a carved daisy with leaves
        flower(kb, (0, 0.012, zt + 0.1), 0.05, cream, bud, petals=6, normal=(0, 1, 0))
        for sx in (-1, 1):
            kb.sphere((sx * 0.07, 0.008, zt + 0.09), 0.026, 'M_Paint', cream_d, subdiv=1, scale=(1.5, 0.45, 0.6))
            kb.sphere((sx * 0.115, 0.004, zt + 0.075), 0.02, 'M_Paint', cream_d, subdiv=1, scale=(1.5, 0.45, 0.6))
    return dict(use='seat', seats=[[0.0, 0.03, 0.5]])


def lattice_z():
    return [-1, -0.9, -0.7, -0.5, -0.3, -0.1, 0.1, 0.3, 0.5, 0.7, 0.9, 1]


@item('dept_sew_knit_throw_armchair')
def knit_throw_armchair(kb):
    """Sillon acogedor con manta tejida y flores.png: a honey-wood framed armchair with a round-topped cream back, scroll
    arms, an embroidered flower cushion and a chunky cream knit throw over the right arm."""
    wd = col('#C9732C'); wd_l = col('#D98A3E')
    fab = col('#F1D7A6'); fab_d = shade(fab, -0.08)
    W, D = 0.84, 0.8
    # legs and the base rails
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.prism([(sx * 0.37 - 0.035, sy * 0.33 - 0.035, 0), (sx * 0.37 + 0.035, sy * 0.33 - 0.035, 0),
                      (sx * 0.37 + 0.035, sy * 0.33 + 0.035, 0), (sx * 0.37 - 0.035, sy * 0.33 + 0.035, 0)],
                     (0, 0, 0.2), 'M_Paint', wd, r=0.012, segs=2)
    kb.rbox((0, 0.35, 0.25), (W - 0.04, 0.06, 0.12), 'M_Paint', wd, r=0.025, segs=2)
    kb.rbox((0, -0.35, 0.25), (W - 0.04, 0.06, 0.12), 'M_Paint', wd, r=0.025, segs=2)
    for sx in (-1, 1):
        kb.rbox((sx * 0.39, 0, 0.25), (0.06, D - 0.1, 0.12), 'M_Paint', wd, r=0.025, segs=2)
    # upholstered seat base and the loose cushion with piping
    kb.rbox((0, 0.01, 0.37), (0.64, 0.66, 0.14), 'M_Upholstery', fab_d, r=0.04, segs=3)
    soft(kb, (0, 0.04, 0.48), (0.31, 0.32, 0.07), 'M_Upholstery', fab, 4.0, 3.0)
    tube(kb, se_loop(0, 0.04, 0.505, 0.312, 0.322, 4.0, 32), 0.009, 'M_Upholstery', fab_d, sides=5, caps=False)
    tube(kb, se_loop(0, 0.02, 0.43, 0.322, 0.332, 4.0, 32), 0.009, 'M_Upholstery', fab_d, sides=5, caps=False)
    # arms: upholstered inner side, wooden scroll arm on top, curved front post
    for sx in (-1, 1):
        kb.rbox((sx * 0.355, -0.03, 0.47), (0.09, 0.62, 0.36), 'M_Upholstery', fab, r=0.04, segs=3)
        tube(kb, [(sx * 0.37, -0.3, 0.66), (sx * 0.375, 0.0, 0.665), (sx * 0.38, 0.27, 0.655)], 0.045, 'M_Paint', wd, sides=10)
        kb.rcyl((sx * 0.38, 0.27, 0.63), 0.065, 0.075, 'M_Paint', wd_l, n=14, axis='y')
        kb.rcyl((sx * 0.38, 0.30, 0.63), 0.04, 0.05, 'M_Paint', wd, n=12, axis='y')
        tube(kb, [(sx * 0.37, 0.34, 0.2), (sx * 0.375, 0.345, 0.36), (sx * 0.385, 0.33, 0.5), (sx * 0.38, 0.31, 0.6)], 0.038, 'M_Paint', wd, sides=8)
    # round-topped back (tilted), wooden band round it
    with kb.at(T((0, -0.31, 0.43)) @ Rx(0.2)):
        def arch(t):
            return 1.0 if t < 0.5 else math.sqrt(max(0.0, 1 - ((t - 0.5) / 0.52) ** 2))
        hz = 0.29
        def deform(p):
            t = (p.z + hz) / (2 * hz)
            return (p.x * (0.25 + 0.75 * arch(t)), p.y, p.z)
        soft2(kb, (0, 0.01, 0.31), (0.31, 0.075, hz), 'M_Upholstery', fab, 3.0, 2.6, deform, zs=lattice_z())
        band = []
        for k in range(15):
            t = k / 14
            band.append((0.355 * (0.25 + 0.75 * arch(0.02 + t * 0.98)) if t < 0.999 else 0.09, 0, 0.0 + t * 0.62))
        top = []
        for k in range(1, 12):
            a = k / 12 * math.pi
            top.append((math.cos(a) * 0.35, 0, 0.33 + math.sin(a) * 0.305))
        side = [(0.35, 0, 0.0), (0.355, 0, 0.12), (0.355, 0, 0.24), (0.352, 0, 0.33)]
        loop = side + top + [(-p[0], p[1], p[2]) for p in reversed(side)]
        tube(kb, loop, 0.042, 'M_Paint', wd, sides=10)
        # embroidered cushion leaning on the back
        tex_pillow(kb, T((0.04, 0.17, 0.27)) @ Rz(0.06) @ Rx(0.05), 0.44, 0.4, 0.17, 'T_DeptItem_sew_b_flower_pillow', fab, n=7)
    # chunky knit throw over the right arm (viewer's right = -x)
    path = [(-0.2, 0.0, 0.53), (-0.27, 0.0, 0.56), (-0.32, 0.0, 0.66), (-0.37, 0.0, 0.72), (-0.42, 0.0, 0.7),
            (-0.455, 0.0, 0.62), (-0.465, 0.0, 0.48), (-0.47, 0.0, 0.33), (-0.465, 0.0, 0.24)]
    knit = col('#F6E2B4')
    for k in range(7):
        y = -0.06 + k * 0.052
        ln = len(path) - (1 if k in (0, 6) else 0)
        braid(kb, [(p[0], y + 0.01 * math.sin(k + p[2] * 6), p[2]) for p in path[:ln]], 0.027, shade(knit, -0.04 if k % 2 else 0.02), phase=k % 2)
    # a second fold hanging down in front of the arm
    path2 = [(-0.3, 0.33, 0.69), (-0.37, 0.36, 0.73), (-0.43, 0.38, 0.66), (-0.45, 0.39, 0.5), (-0.45, 0.39, 0.38)]
    for k in range(3):
        braid(kb, [(p[0] + 0.0, p[1] - k * 0.05 + 0.02, p[2] - k * 0.03) for p in path2], 0.026, shade(knit, -0.02 * k), phase=k % 2)
    return dict(use='seat', seats=[[0.0, 0.06, 0.52]])


# ====================================================================== STORAGE
@item('dept_sew_blanket_ladder')
def blanket_ladder(kb):
    """Escalera de Mantas Florales.png: a leaning honey-wood ladder with cream painted feet and cream dowel rungs,
    four folded quilts (yellow sprig, floral, spool print, daisy) and a cream knit strap."""
    cream = col('#F4E6CC'); wd = col('#D88A3A')
    tilt = 0.2
    with kb.at(T((0, 0.17, 0.007)) @ Rx(tilt)):
        L = 1.7
        for sx in (-1, 1):
            kb.rbox((sx * 0.25, 0, 0.21), (0.068, 0.05, 0.42), 'M_Paint', cream, r=0.014, segs=2)
            kb.rbox((sx * 0.25, 0, 0.42 + (L - 0.42) / 2), (0.068, 0.05, L - 0.42), 'M_Paint', wd, r=0.016, segs=2)
        for zr in (0.21, 0.48, 0.79, 1.09, 1.28, 1.5):
            kb.rcyl((-0.23, 0, zr), 0.018, 0.46, 'M_Paint', cream, n=10, axis='x')
        q = [  # rung z, front drop, under-layer colour, texture, under texture
            (1.5, 0.3, col('#EE9A8E'), 'T_DeptItem_sew_b_quilt_yellow'),
            (1.09, 0.22, col('#F2C9B4'), 'T_DeptItem_sew_b_quilt_floral'),
            (0.79, 0.25, col('#A9CFC5'), 'T_DeptItem_sew_b_quilt_spools'),
            (0.48, 0.25, col('#F2A487'), 'T_DeptItem_sew_b_quilt_daisy'),
        ]
        for k, (zr, fd, under, tx) in enumerate(q):
            x0 = -0.2 + (0.01 if k % 2 else -0.012); x1 = x0 + 0.4
            fold_slab(kb, x0 + 0.01, x1 - 0.005, zr, 0.03, fd + 0.045, fd * 0.8, 0.018, None, under, shade(under, -0.1))
            fold_slab(kb, x0, x1, zr, 0.052, fd, fd * 0.75, 0.02, tx, None, col('#F5E3C6') if k else col('#E6A23A'))
        # knit strap over the yellow quilt
        fold_slab(kb, -0.03, 0.08, 1.5, 0.078, 0.18, 0.1, 0.03, None, col('#F2E4CB'), col('#E8D8BC'))
        for k in range(3):
            x = -0.012 + k * 0.036
            braid(kb, [(x, 0.095, 1.33), (x, 0.095, 1.45), (x, 0.08, 1.54), (x, 0.03, 1.59)], 0.012, col('#F4E8D2'), phase=k % 2, depth=0.25)


@item('dept_sew_sewing_bookcase')
def sewing_bookcase(kb):
    """Librero de costura en tonos pastel.png: a tall cream bookcase with a stepped cornice and plinth, eight shelves of
    print-spine books, folded fabrics, spools, button jars and boxes; a wicker sewing basket and a box on top."""
    cream = col('#F4E7CF'); cream_d = shade(cream, -0.09)
    rng = random.Random(7)
    W, D = 0.8, 0.34
    kb.rbox((0, 0.01, 0.05), (W + 0.06, D + 0.04, 0.1), 'M_Paint', cream, r=0.02, segs=2)
    kb.rbox((0, 0.01, 0.105), (W + 0.02, D + 0.02, 0.02), 'M_Paint', cream_d, r=0.008, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.03), 0, 0.99), (0.06, D, 1.78), 'M_Paint', cream, r=0.012, segs=2)
        kb.rbox((sx * (W / 2 - 0.035), D / 2 + 0.008, 0.99), (0.075, 0.02, 1.76), 'M_Paint', shade(cream, 0.03), r=0.008, segs=2)
    kb.rbox((0, -D / 2 + 0.012, 0.99), (W - 0.08, 0.024, 1.78), 'M_Paint', cream_d, r=0.004, segs=1)
    kb.rbox((0, 0.0, 1.89), (W + 0.04, D + 0.03, 0.05), 'M_Paint', cream, r=0.015, segs=2)
    kb.rbox((0, 0.0, 1.925), (W + 0.02, D + 0.01, 0.02), 'M_Paint', cream_d, r=0.006, segs=1)
    kb.rbox((0, 0.01, 1.955), (W + 0.1, D + 0.07, 0.045), 'M_Paint', cream, r=0.016, segs=2)
    ix = W / 2 - 0.06          # inner half width
    zs = [0.115 + k * 0.222 for k in range(9)]
    for z in zs[1:]:
        kb.rbox((0, 0.0, z - 0.012), (2 * ix + 0.01, D - 0.03, 0.024), 'M_Paint', cream, r=0.008, segs=2)
    y = 0.0
    pastel = ['#7FB3C8', '#F2B8A0', '#EE8F8A', '#9EBF84', '#F3C870', '#E9A4B5', '#F5D9A8', '#ED9F6A']
    def bookrow(x0, x1, z, hmin=0.14, hmax=0.19):
        x = x0
        while x < x1 - 0.03:
            w = rng.uniform(0.025, 0.04); hh = rng.uniform(hmin, hmax)
            c = col(rng.choice(pastel))
            kb.rbox((x + w / 2, y + 0.02, z + hh / 2), (w, 0.17, hh), 'M_Paper', c, r=0.004, segs=1)
            kb.fbox((x + w / 2, y + 0.106, z + hh * 0.5), (w * 0.6, 0.004, hh * 0.5), 'M_Paper', shade(c, 0.35))
            x += w + 0.003
    def boxlabel(x, z, w, h, c):
        kb.rbox((x, y + 0.01, z + h / 2), (w, 0.24, h), 'M_Paint', c, r=0.015, segs=2)
        kb.rbox((x, y + 0.131, z + h * 0.45), (0.08, 0.008, 0.04), 'M_Metal', GOLD, r=0.003, segs=1)
        kb.rbox((x, y + 0.134, z + h * 0.45), (0.06, 0.006, 0.024), 'M_Paper', col('#FBF4E6'), r=0.002, segs=1)
    # 0: fabric bolts (orange/yellow two-tone, then gingham)
    z = zs[0]
    tex_box(kb, (0, y + 0.01, z + 0.03), (2 * ix - 0.02, 0.24, 0.055), 'T_DeptItem_sew_b_gingham', uv_scale=(5, 5))
    kb.rbox((0.15, y + 0.01, z + 0.09), (0.32, 0.25, 0.06), 'M_Upholstery', col('#F4A86A'), r=0.02, segs=2)
    kb.rbox((-0.15, y + 0.01, z + 0.09), (0.32, 0.25, 0.06), 'M_Upholstery', col('#F5C64E'), r=0.02, segs=2)
    kb.rbox((0.15, y + 0.01, z + 0.15), (0.32, 0.25, 0.055), 'M_Upholstery', col('#F09060'), r=0.02, segs=2)
    kb.rbox((-0.15, y + 0.01, z + 0.15), (0.32, 0.25, 0.055), 'M_Upholstery', col('#F3BA42'), r=0.02, segs=2)
    # 1: two storage boxes, fabric on the left one
    z = zs[1]
    boxlabel(0.15, z, 0.3, 0.13, col('#F1DDBF'))
    boxlabel(-0.15, z, 0.28, 0.12, col('#E8BDBC'))
    fabric_stack(kb, 0.15, y, z + 0.13, 0.28, 0.2, [(0.025, col('#A9C6A0')), (0.025, col('#F1C9A6'))])
    # 2: a row of spools, fabrics behind
    z = zs[2]
    fabric_stack(kb, 0.1, y - 0.06, z, 0.4, 0.12, [(0.03, col('#F2C4A8')), (0.03, col('#A6CDBF'))])
    for k, c in enumerate(['#F49A9A', '#F08A5D', '#F7B65A', '#EE7466', '#F4A291', '#6FB2CF', '#9BCB7B', '#8CC0A0', '#7FB8D2']):
        spool(kb, (ix - 0.035 - k * 0.071, y + 0.07, z), 0.03, 0.105, col(c))
    # 3: fabrics on big spools (viewer's left = +x), books (right = -x)
    z = zs[3]
    for k, c in enumerate(['#F2727A', '#EE5A50', '#F7C540', '#F5B330']):
        spool(kb, (ix - 0.045 - k * 0.075, y + 0.05, z), 0.034, 0.12, col(c))
    fabric_stack(kb, 0.17, y + 0.02, z + 0.125, 0.29, 0.18, [(0.022, col('#F1B7A6')), (0.022, col('#A9CBD9')), (0.02, col('#F4D6C0'))])
    bookrow(-ix, -0.03, z, 0.15, 0.18)
    # 4: small jars of spools (left), wooden box with fabrics (right)
    z = zs[4]
    for k in range(4):
        jar(kb, (ix - 0.05 - k * 0.075, y + 0.03, z), 0.033, 0.12, col(['#F5B860', '#EE8E8A', '#F4C9A9', '#F28E9C'][k]))
    kb.rbox((-0.17, y + 0.01, z + 0.04), (0.3, 0.2, 0.08), 'M_Paint', HONEY, r=0.012, segs=2)
    kb.rbox((-0.17, y + 0.112, z + 0.06), (0.04, 0.008, 0.03), 'M_Metal', GOLD, r=0.003, segs=1)
    fabric_stack(kb, -0.17, y, z + 0.08, 0.3, 0.2, [(0.025, col('#F2B39B')), (0.025, col('#F5D07A')), (0.02, col('#EE9A97'))])
    # 5: books (viewer's left = +x), two button jars (right = -x)
    z = zs[5]
    bookrow(-0.04, ix, z, 0.16, 0.19)
    jar(kb, (-0.25, y + 0.03, z), 0.06, 0.14, col('#F3E2C8'), buttons=col('#EADBC0'))
    jar(kb, (-0.11, y + 0.03, z), 0.06, 0.14, col('#F28E9A'), buttons=col('#F6A9B0'))
    # 6: folded fabric stack (left), floral tin (right)
    z = zs[6]
    fabric_stack(kb, 0.17, y, z, 0.3, 0.2, [(0.03, col('#F4A7A0')), (0.026, col('#F4DCC8')), (0.03, col('#7FBBD0')), (0.026, col('#F2C0A2')), (0.026, col('#A8D0CC'))])
    kb.rbox((-0.14, y + 0.01, z + 0.06), (0.34, 0.22, 0.12), 'M_Paint', col('#F4E2CC'), r=0.015, segs=2)
    flower(kb, (-0.14, y + 0.125, z + 0.06), 0.03, col('#F08E86'), GOLD, petals=6, normal=(0, 1, 0))
    for dx in (-0.08, 0.08):
        flower(kb, (-0.14 + dx, y + 0.122, z + 0.06), 0.017, col('#F4B5A0'), GOLD, petals=5, normal=(0, 1, 0))
    # 7: a full row of books
    bookrow(-ix, ix, zs[7], 0.15, 0.2)
    # on top: wicker sewing basket and a lidded box
    zt = 1.978
    kb.rbox((0.15, 0.02, zt + 0.06), (0.3, 0.2, 0.12), 'M_Wicker', WICKER, r=0.04, segs=3)
    kb.rbox((0.15, 0.02, zt + 0.125), (0.28, 0.18, 0.03), 'M_Wicker', shade(WICKER, 0.06), r=0.012, segs=2)
    kb.rbox((0.15, 0.125, zt + 0.08), (0.06, 0.012, 0.03), 'M_Metal', GOLD, r=0.004, segs=1)
    kb.rbox((-0.17, -0.01, zt + 0.07), (0.26, 0.22, 0.14), 'M_Paint', col('#F4E6CE'), r=0.012, segs=2)
    kb.rbox((-0.17, -0.01, zt + 0.135), (0.27, 0.23, 0.03), 'M_Paint', col('#F7ECD8'), r=0.01, segs=2)
    kb.rbox((-0.17, 0.104, zt + 0.07), (0.07, 0.008, 0.03), 'M_Metal', GOLD, r=0.003, segs=1)


@item('dept_sew_cubby_organizer')
def cubby_organizer(kb):
    """Organizador de Costura Encantador.png: a cream 5 x 6 cubby unit on bun feet: a toy sewing machine, folded fabrics
    and two clear boxes in the cubbies; knit baskets with fabric rolls and a trailing pothos on top."""
    cream = col('#F6EEDF'); inner = shade(cream, -0.08)
    W, D, H = 1.25, 0.36, 1.42
    z0 = 0.035
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.sphere((sx * (W / 2 - 0.06), sy * (D / 2 - 0.06), 0.02), 0.03, 'M_Paint', inner, subdiv=1, scale=(1, 1, 0.7))
    kb.rbox((0, -D / 2 + 0.01, (z0 + H) / 2), (W - 0.02, 0.02, H - z0), 'M_Paint', inner, r=0.004, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.016), 0, (z0 + H - 0.03) / 2), (0.032, D, H - 0.03 - z0), 'M_Paint', cream, r=0.01, segs=2)
    kb.rbox((0, 0.005, H - 0.018), (W + 0.02, D + 0.01, 0.036), 'M_Paint', cream, r=0.012, segs=2)
    kb.rbox((0, 0, z0 + 0.018), (W - 0.03, D, 0.036), 'M_Paint', cream, r=0.01, segs=2)
    ix0, ix1 = -W / 2 + 0.032, W / 2 - 0.032
    iz0, iz1 = z0 + 0.036, H - 0.036
    t = 0.022
    cw = (ix1 - ix0 - 4 * t) / 5; ch = (iz1 - iz0 - 5 * t) / 6
    for k in range(1, 5):
        x = ix0 + k * cw + (k - 0.5) * t
        kb.rbox((x, 0.0, (iz0 + iz1) / 2), (t, D - 0.02, iz1 - iz0), 'M_Paint', cream, r=0.006, segs=1)
    for k in range(1, 6):
        z = iz0 + k * ch + (k - 0.5) * t
        kb.rbox((0, 0.004, z), (ix1 - ix0, D - 0.012, t), 'M_Paint', cream, r=0.007, segs=2)
    def cell(c, r):        # column from the viewer's left (+x), row from the top -> (x, floor z)
        x = ix1 - (c + 0.5) * cw - c * t
        z = iz1 - (r + 1) * ch - r * t
        return x, z
    # row 0: toy sewing machine, folded fabrics
    x, z = cell(1, 0)
    kb.rbox((x, 0.03, z + 0.01), (0.17, 0.1, 0.02), 'M_Paint', HONEY_L, r=0.006, segs=1)
    sewing_machine(kb, T((x, 0.03, z + 0.02)), s=0.38, heart=True, body=col('#F5EDDF'), accent=col('#9CC8B0'))
    x, z = cell(3, 0)
    fabric_stack(kb, x, 0.04, z, 0.17, 0.2, [(0.04, col('#F3B7B0')), (0.04, col('#F5D47A'))])
    for dx in (-0.05, 0.0, 0.05):
        flower(kb, (x + dx, 0.142, z + 0.06), 0.01, WHITE, GOLD, petals=5, normal=(0, 1, 0))
    # row 1: clear box with spools and a pincushion
    x, z = cell(2, 1)
    kb.rbox((x, 0.03, z + 0.055), (0.17, 0.16, 0.11), 'M_GlassClear', (0.9, 0.95, 1, 1), r=0.01, segs=2)
    kb.rbox((x, 0.03, z + 0.115), (0.18, 0.17, 0.014), 'M_GlassClear', (0.9, 0.95, 1, 1), r=0.005, segs=1)
    kb.rbox((x, 0.115, z + 0.112), (0.05, 0.012, 0.016), 'M_Paint', col('#A889C2'), r=0.004, segs=1)
    spool(kb, (x + 0.05, 0.05, z + 0.005), 0.014, 0.06, col('#86BCD8'))
    spool(kb, (x + 0.02, 0.06, z + 0.005), 0.014, 0.055, col('#F2A8AE'))
    pincushion(kb, (x - 0.035, 0.05, z + 0.005), 0.032)
    # row 4: green fabric stack, clear box with yarn
    x, z = cell(0, 4)
    fabric_stack(kb, x, 0.04, z, 0.18, 0.2, [(0.04, col('#F6E6CE')), (0.045, col('#A8C99A'))])
    flower(kb, (x + 0.04, 0.142, z + 0.02), 0.01, col('#F29A8E'), GOLD, petals=5, normal=(0, 1, 0))
    flower(kb, (x - 0.03, 0.142, z + 0.02), 0.01, col('#F29A8E'), GOLD, petals=5, normal=(0, 1, 0))
    x, z = cell(3, 4)
    yarn(kb, (x + 0.035, 0.03, z + 0.05), 0.045, col('#F4E8D2'))
    yarn(kb, (x - 0.04, 0.02, z + 0.05), 0.045, col('#C6B2D9'))
    kb.rbox((x, 0.105, z + 0.045), (0.05, 0.006, 0.05), 'M_Paper', col('#FBF1E2'), r=0.004, segs=1)
    kb.sphere((x, 0.11, z + 0.045), 0.011, 'M_Paint', col('#EE8E95'), subdiv=1, scale=(1, 0.4, 1))
    kb.rbox((x, 0.03, z + 0.055), (0.17, 0.16, 0.11), 'M_GlassClear', (0.9, 0.95, 1, 1), r=0.01, segs=2)
    kb.rbox((x, 0.03, z + 0.115), (0.18, 0.17, 0.014), 'M_GlassClear', (0.9, 0.95, 1, 1), r=0.005, segs=1)
    kb.rbox((x, 0.115, z + 0.112), (0.05, 0.012, 0.016), 'M_Paint', col('#A889C2'), r=0.004, segs=1)
    # on top: knit basket with fabric rolls (left), knit basket with a trailing pothos (right)
    knit = col('#F3EAD8')
    for bx in (0.44, -0.44):
        kb.rbox((bx, 0.0, H + 0.06), (0.24, 0.17, 0.12), 'M_Upholstery', knit, r=0.04, segs=3)
        for zz in (H + 0.035, H + 0.075):
            tube(kb, se_loop(bx, 0.0, zz, 0.121, 0.086, 5.0, 24), 0.012, 'M_Upholstery', shade(knit, -0.05), sides=5, caps=False)
        kb.rbox((bx, 0.086, H + 0.1), (0.06, 0.006, 0.02), 'M_Upholstery', shade(knit, -0.4), r=0.005, segs=1)
    with kb.at(T((0.42, 0.0, H + 0.06)) @ Ry(0.55)):
        kb.rcyl((0, 0, 0), 0.045, 0.17, 'M_Upholstery', col('#F5BE84'), n=12)
        for zz in (0.05, 0.1, 0.15):
            kb.rcyl((0, 0, zz), 0.046, 0.012, 'M_Upholstery', col('#EE9A5E'), n=12)
    kb.rcyl((0.36, 0.0, H + 0.14), 0.045, 0.12, 'M_Upholstery', col('#EE9C9A'), n=12, axis='y')
    kb.rcyl((0.36, 0.06, H + 0.14), 0.02, 0.005, 'M_Upholstery', shade(col('#EE9C9A'), -0.2), n=8, axis='y')
    rng = random.Random(3)
    foliage_ball(kb, (-0.46, 0.0, H + 0.17), 0.1, LEAF_L, rng, count=10, squash=0.7)
    for k in range(6):
        a = 0.4 + k * 0.45
        leaf(kb, (-0.46, 0.0, H + 0.15), (math.cos(a) * 0.6, math.sin(a) * 0.4, 0.5), 0.1, 0.06, LEAF)
    vine = [(-0.55, 0.06, H + 0.12), (-0.6, 0.12, H + 0.05), (-0.63, 0.15, H - 0.05), (-0.63, 0.16, H - 0.15), (-0.62, 0.17, H - 0.24)]
    tube(kb, vine, 0.005, 'M_LeafBlob', LEAF_D, sides=4)
    for k, p in enumerate(vine[1:]):
        leaf(kb, p, (0.4 if k % 2 else -0.4, 0.5, -0.6), 0.07, 0.05, LEAF_L if k % 2 else LEAF)
    return dict(surfaceTop=H, surfaceRect=[-0.3, -0.16, 0.3, 0.16])


# ====================================================================== TABLES
@item('dept_sew_light_workbench')
def light_workbench(kb):
    """Banco de trabajo de madera clara.png: a cream painted frame with knee braces, low side stretchers and adjustable
    feet, a three-plank honey-wood top and a low cream back rail."""
    cream = col('#F5E6C8'); cream_d = shade(cream, -0.07)
    W, D, H = 1.6, 0.56, 0.75
    pw = (D - 0.008) / 3
    for k in range(3):
        y = -D / 2 + pw / 2 + k * (pw + 0.004)
        kb.rbox((0, y, H - 0.025), (W, pw, 0.05), 'M_Paint', col('#D99448') if k != 1 else col('#D48C40'), r=0.018, segs=2)
    kb.rbox((0, -D / 2 + 0.02, H + 0.11), (W - 0.12, 0.035, 0.22), 'M_Paint', cream, r=0.03, segs=3)
    lx, ly = W / 2 - 0.12, D / 2 - 0.08
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * lx, sy * ly, 0.065 + (H - 0.05 - 0.065) / 2), (0.08, 0.08, H - 0.05 - 0.065), 'M_Paint', cream, r=0.014, segs=2)
            kb.rcyl((sx * lx, sy * ly, 0.03), 0.012, 0.04, 'M_Metal', STEEL, n=8)
            kb.rcyl((sx * lx, sy * ly, 0.0), 0.034, 0.032, 'M_Paint', col('#4B4038'), n=12)
        kb.rbox((sx * lx, 0, 0.2), (0.055, 2 * ly, 0.065), 'M_Paint', cream, r=0.012, segs=2)
        kb.rbox((sx * lx, 0, H - 0.095), (0.05, 2 * ly, 0.09), 'M_Paint', cream, r=0.01, segs=2)
        kb.sphere((sx * lx, ly + 0.042, H - 0.1), 0.013, 'M_Metal', STEEL, subdiv=1, scale=(1, 0.5, 1))
    for sy in (-1, 1):
        kb.rbox((0, sy * ly, H - 0.095), (2 * lx, 0.05, 0.09), 'M_Paint', cream, r=0.01, segs=2)
        for sx in (-1, 1):
            x0 = sx * (lx - 0.04); x1 = sx * (lx - 0.17)
            kb.prism([(x0, sy * ly - 0.018, H - 0.14), (x0, sy * ly - 0.018, H - 0.27), (x1, sy * ly - 0.018, H - 0.14)],
                     (0, 0.036, 0), 'M_Paint', cream_d, r=0.006, segs=1)
    return dict(surfaceTop=H, surfaceRect=[-0.76, -0.22, 0.76, 0.26])


@item('dept_sew_craft_island')
def craft_island(kb):
    """Isla de manualidades en tonos pastel.png: a cream island with three drawers and six open cubbies (baskets, fabric,
    a mint box, books, yarn, button jars), beadboard side, a craft top with a cutting mat, notebook, pincushion, washi
    tape, a pencil cup and a mint cutting machine, and a round cream stool."""
    cream = col('#F5EBDA'); cream_d = shade(cream, -0.08); inner = shade(cream, -0.12)
    TX0, TX1 = -0.82, 0.48             # top extent (x)
    BX0, BX1 = -0.78, 0.38             # body extent
    H = 0.92; Dy = 0.3
    bcx = (BX0 + BX1) / 2; bw = BX1 - BX0
    kb.rbox(((TX0 + TX1) / 2, 0.0, H - 0.03), (TX1 - TX0, 0.76, 0.06), 'M_Paint', cream, r=0.025, segs=3)
    kb.rbox((bcx, 0, 0.04), (bw - 0.04, 2 * Dy - 0.04, 0.08), 'M_Paint', cream_d, r=0.01, segs=1)
    kb.rbox((bcx, -0.16, 0.48), (bw - 0.06, 0.28, 0.8), 'M_Paint', cream, r=0.012, segs=2)          # closed back half
    for sx, x in ((1, BX1), (-1, BX0)):
        kb.rbox((x - sx * 0.025, 0.0, 0.48), (0.05, 2 * Dy, 0.8), 'M_Paint', cream, r=0.012, segs=2)
        for k in range(6):
            kb.fbox((x + sx * 0.002, -Dy + 0.07 + k * 0.093, 0.48), (0.006, 0.008, 0.6), 'M_Paint', cream_d)
        kb.rbox((x + sx * 0.004, 0, 0.13), (0.012, 2 * Dy - 0.04, 0.05), 'M_Paint', cream, r=0.005, segs=1)
        kb.rbox((x + sx * 0.004, 0, 0.82), (0.012, 2 * Dy - 0.04, 0.04), 'M_Paint', cream, r=0.005, segs=1)
    # front frame: drawer band, two rows of three cubbies
    fy = Dy
    cwid = (bw - 0.1 - 2 * 0.025) / 3
    xs = [BX1 - 0.05 - cwid / 2 - k * (cwid + 0.025) for k in range(3)]      # from the viewer's left (+x)
    kb.rbox((bcx, -0.02, 0.785), (bw - 0.02, 0.6, 0.17), 'M_Paint', cream, r=0.01, segs=1)
    for k, x in enumerate(xs):
        kb.rbox((x, fy + 0.006, 0.785), (cwid, 0.014, 0.12), 'M_Paint', cream, r=0.01, segs=2)
        kb.rbox((x, fy + 0.014, 0.785), (cwid - 0.04, 0.006, 0.08), 'M_Paint', cream_d, r=0.004, segs=1)
        kb.sphere((x, fy + 0.035, 0.785), 0.02, 'M_Metal', GOLD, subdiv=2, scale=(1, 0.8, 1))
    kb.rbox((bcx, 0.0, 0.42), (bw - 0.08, 0.6, 0.025), 'M_Paint', cream, r=0.006, segs=1)
    kb.rbox((bcx, 0.0, 0.1), (bw - 0.08, 0.6, 0.04), 'M_Paint', cream, r=0.006, segs=1)
    kb.rbox((bcx, -0.02, 0.69), (bw - 0.08, 0.6, 0.03), 'M_Paint', cream, r=0.006, segs=1)
    for k in range(2):
        x = (xs[k] + xs[k + 1]) / 2
        kb.rbox((x, 0.0, 0.4), (0.025, 0.6, 0.6), 'M_Paint', cream, r=0.006, segs=1)
    kb.rbox((bcx, -0.015, 0.4), (bw - 0.08, 0.01, 0.58), 'M_Paint', inner, r=0.002, segs=1)
    # cubby contents (top row z 0.433, bottom row z 0.12)
    zt, zb_ = 0.433, 0.12
    x = xs[0]
    basket(kb, (x, 0.12, zt), 0.26, 0.2, 0.12)
    for k, (c, a) in enumerate(((col('#F3E3C6'), -0.25), (col('#F4A787'), 0.0), (col('#F5E9D3'), 0.25))):
        with kb.at(T((x - 0.07 + k * 0.07, 0.12, zt + 0.06)) @ Ry(a) @ Rx(0.35)):
            kb.rcyl((0, 0, 0), 0.032, 0.2, 'M_Upholstery', c, n=10)
    x = xs[1]
    fabric_stack(kb, x, 0.1, zt, 0.26, 0.22, [(0.04, col('#A6C5C6')), (0.045, col('#F5D2B6')), (0.045, col('#A9C58C'))])
    for dx in (-0.07, 0.0, 0.07):
        flower(kb, (x + dx, 0.212, zt + 0.065), 0.012, col('#F08F78'), GOLD, petals=5, normal=(0, 1, 0))
    x = xs[2]
    kb.rbox((x, 0.08, zt + 0.08), (0.27, 0.24, 0.16), 'M_Paint', col('#A9D2BC'), r=0.012, segs=2)
    kb.rbox((x, 0.08, zt + 0.165), (0.28, 0.25, 0.03), 'M_Paint', col('#B5DAC6'), r=0.01, segs=2)
    kb.rbox((x, 0.203, zt + 0.08), (0.08, 0.006, 0.04), 'M_Metal', GOLD, r=0.003, segs=1)
    kb.rbox((x, 0.206, zt + 0.08), (0.065, 0.006, 0.028), 'M_Paper', col('#FBF4E6'), r=0.002, segs=1)
    x = xs[0]
    for k, c in enumerate(('#9DB27A', '#F3E1C0', '#EE8F74', '#F1C98C')):
        kb.rbox((x + 0.09 - k * 0.045, 0.12, zb_ + 0.12), (0.035, 0.18, 0.24), 'M_Paper', col(c), r=0.005, segs=1, rot=0)
    with kb.at(T((x - 0.1, 0.12, zb_)) @ Ry(-0.35)):
        kb.rbox((0, 0, 0.11), (0.035, 0.18, 0.22), 'M_Paper', col('#E9C17E'), r=0.005, segs=1)
    x = xs[1]
    basket(kb, (x, 0.12, zb_), 0.26, 0.2, 0.11)
    yarn(kb, (x + 0.05, 0.12, zb_ + 0.13), 0.06, col('#F4E6CF'))
    yarn(kb, (x - 0.04, 0.08, zb_ + 0.15), 0.065, col('#EE9C92'))
    x = xs[2]
    jar(kb, (x + 0.04, 0.12, zb_), 0.065, 0.2, col('#F3E2C8'), buttons=col('#EDDCBF'))
    jar(kb, (x - 0.08, 0.14, zb_), 0.045, 0.13, col('#9CC9B1'))
    # the top: cutting mat, notebook, pen, pincushion, washi tape, folded fabric, pencil cup, cutting machine
    picture_top(kb, -0.42, -0.02, -0.08, 0.16, H + 0.004, 'T_DeptItem_sew_b_cutmat')
    kb.rbox((-0.22, 0.04, H + 0.002), (0.41, 0.25, 0.004), 'M_Paint', col('#86B49B'), r=0.001, segs=1)
    with kb.at(T((0.16, 0.2, H)) @ Rz(0.05)):
        kb.rbox((0, 0, 0.007), (0.22, 0.15, 0.014), 'M_Paper', col('#F8EEDD'), r=0.004, segs=1)
        flower(kb, (0, 0.0, 0.015), 0.03, col('#F09A84'), GOLD, petals=6)
        for k in range(8):
            ring(kb, (-0.09 + k * 0.025, -0.075, 0.009), 0.007, 0.0015, 'M_Metal', GOLD, n=6, plane='yz', sides=3)
    kb.rod((0.03, 0.15, H + 0.008), (-0.07, 0.11, H + 0.008), 0.007, 'M_Paint', col('#9CC9AE'), n=6)
    pincushion(kb, (0.13, -0.18, H), 0.05)
    for k, (c, dx) in enumerate(((col('#F2B98C'), 0.0), (col('#A9D2BC'), -0.075))):
        kb.rcyl((-0.02 + dx, -0.2 + k * 0.05, H), 0.035, 0.04, 'M_Paper', c, n=12)
        kb.rcyl((-0.02 + dx, -0.2 + k * 0.05, H + 0.001), 0.018, 0.04, 'M_Paper', col('#F7EEDF'), n=8)
    fabric_stack(kb, 0.3, -0.15, H, 0.22, 0.15, [(0.025, col('#F2CC8E')), (0.025, col('#A9C58C')), (0.025, col('#F5D6BE'))])
    pencil_cup(kb, (-0.33, -0.23, H))
    with kb.at(T((-0.6, -0.17, H))):
        kb.rbox((0, 0, 0.025), (0.42, 0.2, 0.05), 'M_Paint', col('#F5ECDD'), r=0.02, segs=2)
        soft(kb, (0, 0, 0.09), (0.19, 0.095, 0.07), 'M_Paint', col('#A9CDB6'), 3.5, 3.0)
        kb.rbox((0, 0.055, 0.09), (0.3, 0.06, 0.008), 'M_Paint', shade(col('#A9CDB6'), -0.12), r=0.003, segs=1)
        kb.rcyl((-0.15, 0.095, 0.07), 0.018, 0.01, 'M_Paint', col('#F7F0E4'), n=10, axis='y')
    # the stool on the viewer's left
    sx_, sz = 0.6, 0.64
    lathe(kb, [(sz - 0.04, 0), (sz - 0.04, 0.15), (sz - 0.015, 0.17), (sz + 0.02, 0.165), (sz + 0.03, 0.12), (sz + 0.03, 0)], 'M_Paint', cream, segs=18, c=(sx_, 0.1, 0))
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        kb.rod((sx_ + math.cos(a) * 0.1, 0.1 + math.sin(a) * 0.1, sz - 0.04), (sx_ + math.cos(a) * 0.15, 0.1 + math.sin(a) * 0.15, 0.0), 0.022, 'M_Paint', cream, n=8)
    ring(kb, (sx_, 0.1, 0.22), 0.135, 0.014, 'M_Paint', cream, n=20, sides=6)
    return dict(surfaceTop=H, surfaceRect=[TX0 + 0.03, -0.35, TX1 - 0.03, 0.35])


def kitchen_chair(kb, M, cream, tex=None):
    """A cream spindle chair (facing +Y in M, seat 0.46 high) with a patchwork cushion."""
    with kb.at(M):
        kb.rbox((0, 0, 0.44), (0.42, 0.4, 0.035), 'M_Paint', cream, r=0.012, segs=2)
        for sx in (-1, 1):
            lathe(kb, [(0, 0.017), (0.08, 0.02), (0.12, 0.026), (0.16, 0.018), (0.24, 0.024), (0.3, 0.028), (0.34, 0.02), (0.42, 0.022), (0.43, 0)],
                  'M_Paint', cream, segs=10, c=(sx * 0.17, 0.16, 0))
            kb.rbox((sx * 0.17, -0.165, 0.47), (0.035, 0.035, 0.94), 'M_Paint', cream, r=0.01, segs=2)
            kb.rbox((sx * 0.17, 0, 0.18), (0.022, 0.32, 0.022), 'M_Paint', cream, r=0.006, segs=1)
            kb.rod((sx * 0.06, -0.165, 0.6), (sx * 0.035, -0.165, 0.86), 0.015, 'M_Paint', cream, n=6)
        kb.rbox((0, 0.16, 0.2), (0.32, 0.02, 0.022), 'M_Paint', cream, r=0.006, segs=1)
        kb.rbox((0, -0.165, 0.89), (0.42, 0.04, 0.08), 'M_Paint', cream, r=0.02, segs=2)
        kb.rbox((0, -0.165, 0.58), (0.32, 0.03, 0.03), 'M_Paint', cream, r=0.008, segs=1)
        tex_pillow(kb, T((0, 0.01, 0.495)) @ Rx(math.pi / 2), 0.42, 0.4, 0.08, tex or 'T_DeptItem_sew_b_patchwork', col('#F1C8B4'), n=6, pinch=0.06)


@item('dept_sew_pastel_sewing_table')
def pastel_sewing_table(kb):
    """Mesa de Costura Pastel Acogedora.png: a pink drop-leaf sewing table with a rolling cubby cart (folded fabrics,
    a basket of yarn), a cutting mat, fabrics, pincushion, button jar, pencil cup and a cream sewing machine, plus a
    cream spindle chair with a patchwork cushion at the end."""
    pink = col('#EE9A97'); pink_d = shade(pink, -0.1); cream = col('#F5E8D2')
    W, D, H = 1.3, 0.68, 0.75
    ox = 0.16
    with kb.at(T((ox, 0, 0))):
        kb.rbox((0, 0, H - 0.02), (W, D, 0.04), 'M_Paint', pink, r=0.015, segs=2)
        kb.rbox((0.0, 0, H + 0.0005), (0.006, D - 0.01, 0.04), 'M_Paint', pink_d, r=0.001, segs=1)
        for sx in (-1, 1):
            for sy in (-1, 1):
                kb.rbox((sx * (W / 2 - 0.06), sy * (D / 2 - 0.06), (H - 0.04) / 2), (0.065, 0.065, H - 0.04), 'M_Paint', pink, r=0.012, segs=2)
        # rolling cart
        cx, cy = 0.02, -0.02
        cw, cd, chh = 0.34, 0.5, 0.62
        kb.rbox((cx, cy - cd / 2 + 0.01, 0.06 + chh / 2), (cw, 0.02, chh), 'M_Paint', pink_d, r=0.006, segs=1)
        for sx in (-1, 1):
            kb.rbox((cx + sx * (cw / 2 - 0.012), cy, 0.06 + chh / 2), (0.024, cd, chh), 'M_Paint', pink, r=0.008, segs=2)
        for z in (0.07, 0.36, 0.06 + chh - 0.012):
            kb.rbox((cx, cy, z), (cw, cd, 0.024), 'M_Paint', pink, r=0.008, segs=2)
        for sx in (-1, 1):
            for sy in (-1, 1):
                kb.rcyl((cx + sx * (cw / 2 - 0.04), cy + sy * (cd / 2 - 0.05) - 0.012, 0.028), 0.028, 0.025, 'M_Paint', col('#5B4A3F'), n=10, axis='y')
        fabric_stack(kb, cx, cy + 0.05, 0.372, cw - 0.07, 0.3, [(0.035, col('#8FB8D8')), (0.035, col('#C6A6D6')), (0.035, col('#F2A586')), (0.035, col('#F5CB6A'))])
        basket(kb, (cx, cy + 0.06, 0.082), cw - 0.06, 0.28, 0.14)
        yarn(kb, (cx + 0.07, cy + 0.08, 0.25), 0.06, col('#F4E2CB'))
        yarn(kb, (cx - 0.02, cy + 0.02, 0.27), 0.065, col('#EE9C92'))
        yarn(kb, (cx - 0.08, cy + 0.11, 0.24), 0.055, col('#9DB27A'))
        # cutting mat with fabric and scissors
        picture_top(kb, 0.08, 0.6, -0.16, 0.24, H + 0.004, 'T_DeptItem_sew_b_cutmat')
        kb.rbox((0.34, 0.04, H + 0.002), (0.53, 0.41, 0.004), 'M_Paint', col('#5F9D86'), r=0.001, segs=1)
        with kb.at(T((0.3, 0.04, H + 0.006)) @ Rz(-0.2)):
            kb.rbox((0, 0, 0.008), (0.2, 0.13, 0.016), 'M_Upholstery', col('#F6DCC6'), r=0.006, segs=1)
            for dx, dy in ((-0.05, 0.02), (0.03, -0.03), (0.06, 0.04)):
                flower(kb, (dx, dy, 0.017), 0.016, col('#F09A84'), GOLD, petals=5)
        scissors(kb, T((0.2, 0.17, H + 0.006)) @ Rz(2.9), col('#F49A3C'))
        # stack, pincushion, spool, pencil cup, buttons
        fabric_stack(kb, 0.47, -0.22, H, 0.24, 0.15, [(0.035, col('#F5C9A4')), (0.035, col('#A9C58C')), (0.035, col('#F5E3CB'))])
        pincushion(kb, (0.26, -0.24, H), 0.05)
        spool(kb, (0.15, -0.14, H), 0.03, 0.05, col('#F2A07E'))
        pencil_cup(kb, (0.05, -0.24, H))
        jar(kb, (-0.1, -0.2, H), 0.05, 0.11, col('#F3D7B8'), buttons=col('#EE9A8E'))
        sewing_machine(kb, T((-0.36, -0.08, H)), s=0.95)
    # chair at the right-hand end
    kitchen_chair(kb, T((ox - 0.79, 0.12, 0)) @ Rz(-1.15), cream)
    return dict(use='sewing', seats=[[round(ox - 0.79, 3), 0.12, 0.5]], surfaceTop=H, surfaceRect=[ox - 0.6, -0.3, ox + 0.6, 0.3])


@item('dept_sew_embroidery_corner')
def embroidery_corner(kb):
    """Rincon de bordado en tonos pastel.png: a sage side table with a honey-wood top and shelf, turned legs and a drawer;
    a lace doily, an embroidery hoop on its stand, a pitcher of daisies, pincushion, golden scissors and a spool on top;
    a wicker basket of rolled towels and a floral tin on the shelf."""
    sage = col('#A3AE7A'); sage_d = shade(sage, -0.1); wd = col('#D88B40')
    H = 0.7
    kb.prism(rrect(0.64, 0.4, 0.12, z=H - 0.04), (0, 0, 0.04), 'M_Paint', wd, r=0.012, segs=2)
    kb.rbox((0, -0.01, H - 0.1), (0.54, 0.32, 0.12), 'M_Paint', sage, r=0.012, segs=2)
    kb.rbox((0, 0.152, H - 0.1), (0.38, 0.012, 0.08), 'M_Paint', shade(sage, 0.04), r=0.01, segs=2)
    kb.sphere((0, 0.172, H - 0.1), 0.022, 'M_Metal', GOLD, subdiv=2, scale=(1, 0.8, 1))
    for sx in (-1, 1):
        for sy in (-1, 1):
            lathe(kb, [(0, 0.016), (0.05, 0.022), (0.14, 0.03), (0.22, 0.022), (0.27, 0.03), (0.33, 0.024), (0.42, 0.032), (0.47, 0.022), (0.52, 0.028), (H - 0.04, 0.026), (H - 0.04, 0)],
                  'M_Paint', sage, segs=10, c=(sx * 0.24, sy * 0.13 - 0.01, 0))
    kb.rbox((0, -0.01, 0.13), (0.56, 0.34, 0.03), 'M_Paint', wd, r=0.01, segs=2)
    # lace doily with a front flap
    lace = col('#F6EEDC')
    kb.prism(rrect(0.5, 0.26, 0.06, cy=0.04, z=H), (0, 0, 0.004), 'M_Canvas', lace, r=0.0)
    kb.face([(0.16, 0.204, H + 0.002), (-0.16, 0.204, H + 0.002), (0, 0.204, H - 0.1)], 'M_Canvas', lace, out=(0, 1, 0))
    for k in range(9):
        t = k / 8
        for sx in (-1, 1):
            kb.sphere((sx * 0.16 * (1 - t), 0.205, H - 0.1 * t), 0.012, 'M_Canvas', lace, subdiv=1, scale=(1, 0.3, 1))
    flower(kb, (0, 0.21, H - 0.04), 0.018, col('#F09A8E'), GOLD, petals=5, normal=(0, 1, 0))
    for sx in (-1, 1):
        kb.sphere((sx * 0.03, 0.208, H - 0.035), 0.008, 'M_LeafBlob', LEAF, subdiv=1, scale=(1.6, 0.4, 0.8))
    # embroidery hoop on its stand
    hz = 0.98
    kb.rbox((0, -0.03, H + 0.015), (0.3, 0.1, 0.022), 'M_Paint', wd, r=0.008, segs=2)
    kb.rbox((0, -0.03, H + 0.04), (0.06, 0.05, 0.03), 'M_Paint', wd, r=0.008, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * 0.15, -0.03, (H + 0.026 + hz - 0.16) / 2), (0.025, 0.035, hz - 0.16 - H - 0.026), 'M_Paint', wd, r=0.008, segs=1)
        kb.sphere((sx * 0.15, -0.012, hz - 0.16), 0.016, 'M_Paint', col('#C67A34'), subdiv=1, scale=(1, 0.6, 1))
    hc = (0, -0.03, hz - 0.16)
    torus(kb, hc, 0.13, 0.013, 'M_Paint', wd, nu=24, nv=6, plane='xz')
    disc_tex(kb, (0, -0.03, hc[2]), 0.122, 'T_DeptItem_sew_b_hoop', back=col('#F1E5CC'))
    kb.rbox((0, -0.03, hc[2] + 0.145), (0.05, 0.025, 0.02), 'M_Metal', GOLD, r=0.006, segs=1)
    kb.rcyl((-0.03, -0.03, hc[2] + 0.145), 0.01, 0.06, 'M_Metal', GOLD, n=8, axis='x')
    # pitcher of daisies (viewer's left = +x)
    vx, vy = 0.2, -0.05
    lathe(kb, [(0, 0), (0, 0.05), (0.03, 0.065), (0.1, 0.064), (0.15, 0.045), (0.19, 0.042), (0.205, 0.05), (0.205, 0.04), (0.06, 0.03), (0.06, 0)],
          'M_Ceramic', col('#F6EBDC'), segs=14, c=(vx, vy, H))
    tube(kb, [(vx + 0.055, vy, H + 0.17), (vx + 0.1, vy, H + 0.16), (vx + 0.1, vy, H + 0.09), (vx + 0.055, vy, H + 0.06)], 0.009, 'M_Ceramic', col('#F6EBDC'), sides=6)
    for k, (dx, dy, h) in enumerate(((-0.05, 0.0, 0.17), (0.01, 0.01, 0.24), (0.07, -0.01, 0.19), (-0.09, 0.03, 0.1), (0.04, 0.04, 0.1))):
        top = (vx + dx * 1.6, vy + dy, H + 0.2 + h)
        kb.rod((vx + dx * 0.3, vy + dy * 0.3, H + 0.18), top, 0.007, 'M_LeafBlob', LEAF_D, n=4)
        flower(kb, top, 0.05, WHITE, GOLD, petals=8, normal=(dx * 2, 0.8, 0.6), cup=0.1)
    for k in range(9):
        a = k * 0.75
        leaf(kb, (vx + math.cos(a) * 0.02, vy, H + 0.19 + 0.02 * (k % 3)), (math.cos(a), math.sin(a) * 0.5 + 0.3, 0.5), 0.11, 0.05, LEAF if k % 2 else LEAF_L)
    # pincushion, scissors cup, spool
    pincushion(kb, (0.12, 0.08, H + 0.004), 0.052)
    lathe(kb, [(0, 0), (0, 0.043), (0.1, 0.045), (0.1, 0.039), (0.012, 0.037), (0.012, 0)], 'M_Ceramic', col('#F6ECDC'), segs=14, c=(-0.22, -0.02, H))
    flower(kb, (-0.22, 0.024, H + 0.05), 0.016, col('#F08F86'), GOLD, petals=5, normal=(0, 1, 0))
    for sx in (-1, 1):
        ring(kb, (-0.22 + sx * 0.022, -0.02, H + 0.19), (0.02, 0.028), 0.006, 'M_Metal', GOLD, n=10, plane='xz', sides=5)
    kb.rod((-0.22, -0.02, H + 0.16), (-0.22, -0.02, H + 0.06), 0.006, 'M_Metal', GOLD, n=4)
    spool(kb, (-0.24, 0.09, H), 0.03, 0.07, col('#8DB24E'))
    # shelf: basket with towel rolls, floral tin
    basket(kb, (0.08, 0.0, 0.145), 0.26, 0.18, 0.13, handle=True)
    for k, (c, a) in enumerate(((col('#F3E5CC'), 0.25), (col('#EC8E8C'), -0.25))):
        with kb.at(T((0.04 + k * 0.08, 0.0, 0.29)) @ Ry(a)):
            kb.rcyl((0, 0, -0.08), 0.042, 0.19, 'M_Upholstery', c, n=12)
            kb.rcyl((0, 0, 0.1), 0.022, 0.005, 'M_Upholstery', shade(c, -0.15), n=8)
    tc = (-0.17, 0.01, 0.145)
    kb.rcyl(tc, 0.075, 0.09, 'M_Paint', col('#F4E7D2'), n=16)
    kb.rcyl((tc[0], tc[1], tc[2] + 0.085), 0.078, 0.02, 'M_Paint', col('#F7EDDD'), n=16)
    flower(kb, (tc[0], tc[1] + 0.074, tc[2] + 0.045), 0.02, col('#F08F86'), GOLD, petals=6, normal=(0, 1, 0))
    flower(kb, (tc[0], tc[1], tc[2] + 0.106), 0.022, col('#F08F86'), GOLD, petals=6)
    for sx in (-1, 1):
        flower(kb, (tc[0] + sx * 0.05, tc[1] + 0.055, tc[2] + 0.045), 0.013, col('#F4B0A6'), GOLD, petals=5, normal=(sx * 0.7, 0.7, 0))
    return dict(surfaceTop=H, surfaceRect=[-0.28, 0.06, 0.28, 0.18])


# ====================================================================== WINDOWS
def window_frame(kb, w, z0, z1, cols, rows, frame, fw=0.06, fd=0.07, mw=0.032, view=None, uv=(0, 1, 0, 1), glass=False,
                 rails=None):
    """A window in the local x/z plane (facing +Y, centred on x = 0, the opening from z0 to z1, width w): a frame, a
    grid of mullions, the painted view a little behind.  rails = explicit z of horizontal bars (else evenly spaced)."""
    h = z1 - z0
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 + fw / 2), 0, (z0 + z1) / 2), (fw, fd, h + 2 * fw), 'M_Paint', frame, r=0.012, segs=2)
    kb.rbox((0, 0, z1 + fw / 2), (w + 2 * fw, fd, fw), 'M_Paint', frame, r=0.012, segs=2)
    kb.rbox((0, 0, z0 - fw / 2), (w + 2 * fw, fd, fw), 'M_Paint', frame, r=0.012, segs=2)
    for k in range(1, cols):
        kb.rbox((-w / 2 + w * k / cols, 0, (z0 + z1) / 2), (mw, fd * 0.6, h), 'M_Paint', frame, r=0.008, segs=1)
    zs = rails if rails is not None else [z0 + h * k / rows for k in range(1, rows)]
    for z in zs:
        kb.rbox((0, 0, z), (w, fd * 0.6, mw), 'M_Paint', frame, r=0.008, segs=1)
    if view:
        picture_uv(kb, -w / 2 - 0.01, w / 2 + 0.01, z0 - 0.01, z1 + 0.01, -fd / 2 - 0.01, view, *uv)
    if glass:
        kb.face([(w / 2, -0.005, z0), (-w / 2, -0.005, z0), (-w / 2, -0.005, z1), (w / 2, -0.005, z1)], 'M_GlassClear', (0.9, 0.95, 1, 1), out=(0, 1, 0))


def beadboard(kb, w, z0, z1, y, colr, n=None, frame=True):
    """A panel of vertical boards in the local x/z plane at y (facing +Y)."""
    n = n or max(2, int(w / 0.09))
    kb.rbox((0, y - 0.01, (z0 + z1) / 2), (w, 0.02, z1 - z0), 'M_Paint', colr, r=0.005, segs=1)
    for k in range(1, n):
        kb.rbox((-w / 2 + w * k / n, y + 0.001, (z0 + z1) / 2), (0.006, 0.006, z1 - z0 - 0.08), 'M_Paint', shade(colr, -0.12), r=0.002, segs=1)
    if frame:
        for z in (z0 + 0.025, z1 - 0.025):
            kb.rbox((0, y + 0.006, z), (w, 0.014, 0.04), 'M_Paint', shade(colr, 0.03), r=0.006, segs=1)
        for sx in (-1, 1):
            kb.rbox((sx * (w / 2 - 0.02), y + 0.006, (z0 + z1) / 2), (0.04, 0.014, z1 - z0), 'M_Paint', shade(colr, 0.03), r=0.006, segs=1)


@item('dept_sew_sunny_curtain_window')
def sunny_curtain_window(kb):
    """Ventana con cortinas y paisaje soleado.png: a white-framed window (a transom row of three over three tall panes)
    with a sunlit woodland view, cream pinch-pleat curtains on a dark bronze rod with ball finials."""
    frame = col('#F7F1E6'); frame_d = shade(frame, -0.07)
    W, Z0, Z1 = 1.12, 0.94, 2.15            # opening
    fw, fd = 0.065, 0.08
    # casing round the opening and the sash lips
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 + fw / 2), fd / 2, (Z0 + Z1) / 2), (fw, fd, Z1 - Z0 + 2 * fw), 'M_Paint', frame, r=0.018, segs=2)
        kb.rbox((sx * (W / 2 - 0.012), fd * 0.35, (Z0 + Z1) / 2), (0.024, fd * 0.7, Z1 - Z0), 'M_Paint', frame_d, r=0.006, segs=1)
    kb.rbox((0, fd / 2, Z1 + fw / 2), (W + 2 * fw, fd, fw), 'M_Paint', frame, r=0.018, segs=2)
    kb.rbox((0, fd / 2, Z0 - fw / 2), (W + 2 * fw, fd, fw), 'M_Paint', frame, r=0.018, segs=2)
    kb.rbox((0, fd / 2 + 0.02, Z0 - fw - 0.012), (W + 2 * fw + 0.06, fd + 0.04, 0.03), 'M_Paint', frame, r=0.012, segs=2)   # sill
    zt = 1.87
    kb.rbox((0, fd * 0.4, zt), (W, fd * 0.8, 0.055), 'M_Paint', frame, r=0.012, segs=2)
    for x in (0.3, -0.3):
        kb.rbox((x, fd * 0.4, (Z0 + Z1) / 2), (0.05, fd * 0.8, Z1 - Z0), 'M_Paint', frame, r=0.012, segs=2)
        kb.rbox((x, fd * 0.42, zt), (0.075, fd * 0.84, 0.075), 'M_Paint', frame, r=0.015, segs=2)
    # inner sash beads round each pane
    for (xa, xb) in ((0.325, W / 2), (-0.275, 0.275), (-W / 2, -0.325)):
        for (za, zb) in ((Z0, zt - 0.0275), (zt + 0.0275, Z1)):
            cx, w = (xa + xb) / 2, xb - xa
            for z in (za + 0.008, zb - 0.008):
                kb.rbox((cx, fd * 0.55, z), (w, 0.012, 0.016), 'M_Paint', frame_d, r=0.004, segs=1)
            for x in (xa + 0.008, xb - 0.008):
                kb.rbox((x, fd * 0.55, (za + zb) / 2), (0.016, 0.012, zb - za), 'M_Paint', frame_d, r=0.004, segs=1)
    picture_uv(kb, -W / 2 - 0.01, W / 2 + 0.01, Z0 - 0.01, Z1 + 0.01, 0.012, 'T_DeptItem_sew_b_view_sunny')
    for (xa, xb) in ((0.325, W / 2), (-0.275, 0.275), (-W / 2, -0.325)):
        for (za, zb) in ((Z0, zt - 0.0275), (zt + 0.0275, Z1)):
            pass
    # rod, finials, brackets
    bronze = col('#5C4B3E')
    rz, ry = 2.29, 0.13
    kb.rod((-0.95, ry, rz), (0.95, ry, rz), 0.016, 'M_PaintedMetal', bronze, n=10)
    for sx in (-1, 1):
        kb.sphere((sx * 0.97, ry, rz), 0.036, 'M_PaintedMetal', bronze, subdiv=2)
        kb.rod((sx * 0.8, 0.0, rz), (sx * 0.8, ry, rz), 0.01, 'M_PaintedMetal', bronze, n=6)
        kb.rcyl((sx * 0.8, 0.0, rz), 0.025, 0.012, 'M_PaintedMetal', bronze, n=10, axis='y')
        for k in range(7):
            ring(kb, (sx * (0.62 + k * 0.05), ry, rz), 0.024, 0.006, 'M_PaintedMetal', shade(bronze, 0.1), n=10, plane='yz', sides=4)
    # curtains
    cur = col('#F7E9C8')
    for sx in (-1, 1):
        x0, x1 = sx * 0.59, sx * 0.93
        drape(kb, min(x0, x1), max(x0, x1), rz - 0.03, 0.76, 0.1, 5, 0.06, 'M_Canvas', through('M_Canvas', '#F7E9C8'),
              flare=0.06, nz=6, head=(0.012, 'M_Canvas', through('M_Canvas', '#F3E2BC')))


@item('dept_sew_window_seat')
def window_seat(kb):
    """Ventana acogedora con banco y flores.png: a bay with three cream gridded windows on a garden view, a padded
    window seat on a panelled base with a honey-wood edge, four print cushions, a potted flower on the sill, floral
    drapes at both sides and a cornice with a downlight."""
    cream = col('#F1DCC0'); cream_l = shade(cream, 0.05); frame = col('#F3E3CC')
    seat_col = col('#D9C5AE')
    # bay plan
    cy = -0.36
    A, B = (-0.5, cy), (0.5, cy)
    SL = ((-0.8, -0.13), (-0.5, cy)); SR = ((0.5, cy), (0.8, -0.13))
    room = (0, 2.0)
    # seat base following the bay, convex front
    poly = [(-0.84, -0.08), (-0.5, -0.34), (0.5, -0.34), (0.84, -0.08), (0.84, 0.12), (0.44, 0.29), (-0.44, 0.29), (-0.84, 0.12)]
    def grow(p, d):
        return [(x * (1 + d / 0.84), y + (d if y > 0 else -d * 0.2)) for x, y in p]
    kb.prism([(x, y, 0) for x, y in grow(poly, 0.02)], (0, 0, 0.07), 'M_Paint', shade(cream, -0.05), r=0.01, segs=1)
    kb.prism([(x, y, 0.07) for x, y in poly], (0, 0, 0.35), 'M_Paint', cream, r=0.0)
    kb.prism([(x, y, 0.42) for x, y in grow(poly, 0.018)], (0, 0, 0.04), 'M_Paint', col('#D9913E'), r=0.012, segs=2)
    kb.prism([(x, y, 0.46) for x, y in grow(poly, 0.0)], (0, 0, 0.1), 'M_Upholstery', seat_col, r=0.035, segs=3)
    for (P0, P1) in (((-0.44, 0.29), (0.44, 0.29)), ((0.44, 0.29), (0.84, 0.12)), ((-0.84, 0.12), (-0.44, 0.29))):
        Mf, L = facet(P0, P1, ((P0[0] + P1[0]), (P0[1] + P1[1]) / 2 + 1.0))
        with kb.at(Mf):
            beadboard(kb, L - 0.06, 0.1, 0.4, 0.012, cream_l, frame=True)
    # windows: centre 3 x 3, sides 2 x 3, painted garden behind
    Z0, Z1 = 0.62, 1.84
    Mc, Lc = facet(A, B, room)
    with kb.at(Mc):
        window_frame(kb, Lc - 0.06, Z0, Z1, 3, 3, frame, fw=0.05, view='T_DeptItem_sew_b_view_garden', uv=(0.0, 1.0, 0.0, 1.0))
        kb.rbox((0, 0.05, Z0 - 0.03), (Lc + 0.06, 0.16, 0.035), 'M_Paint', frame, r=0.01, segs=2)          # sill
    for (P0, P1), u in ((SL, (0.0, 0.45)), (SR, (0.55, 1.0))):
        Ms, Ls = facet(P0, P1, room)
        with kb.at(Ms):
            window_frame(kb, Ls - 0.06, Z0, Z1, 2, 3, frame, fw=0.05, view='T_DeptItem_sew_b_view_garden', uv=(u[0], u[1], 0.0, 1.0))
            kb.rbox((0, 0.04, Z0 - 0.03), (Ls + 0.02, 0.12, 0.035), 'M_Paint', frame, r=0.01, segs=2)
    for x in (-0.5, 0.5):
        kb.rbox((x, cy + 0.01, (Z0 + Z1) / 2), (0.07, 0.07, Z1 - Z0 + 0.1), 'M_Paint', frame, r=0.015, segs=2)
    # side returns (room wall reveal) and the cornice with a downlight
    for sx in (-1, 1):
        kb.rbox((sx * 0.9, -0.08, 1.05), (0.2, 0.12, 2.1), 'M_Paint', cream, r=0.015, segs=2)
    soff = [(-0.8, -0.13), (-0.5, -0.38), (0.5, -0.38), (0.8, -0.13), (0.8, 0.12), (-0.8, 0.12)]
    kb.prism([(x, y, 1.9) for x, y in soff], (0, 0, 0.16), 'M_Paint', cream_l, r=0.0)
    kb.rbox((0, 0.15, 2.0), (2.0, 0.08, 0.2), 'M_Paint', cream, r=0.02, segs=2)
    kb.rbox((0, 0.17, 2.12), (2.08, 0.12, 0.05), 'M_Paint', cream_l, r=0.018, segs=2)
    kb.rbox((0, 0.15, 1.905), (1.96, 0.1, 0.03), 'M_Paint', shade(cream, -0.05), r=0.01, segs=1)
    kb.rcyl((0, -0.12, 1.885), 0.06, 0.015, 'M_Paint', col('#F6EBD8'), n=16)
    kb.rcyl((0, -0.12, 1.878), 0.045, 0.01, 'M_LampGlow', GLOW, n=16)
    # cushions: blue damask outside, cream floral inside
    fab = col('#E9D7BE')
    for sx in (-1, 1):
        tex_pillow(kb, T((sx * 0.64, -0.08, 0.72)) @ Rz(sx * 0.65) @ Rx(0.18), 0.36, 0.34, 0.14, 'T_DeptItem_sew_b_pillow_damask', col('#6F7F93'))
        tex_pillow(kb, T((sx * 0.36, -0.2, 0.71)) @ Rz(sx * 0.18) @ Rx(0.15), 0.34, 0.32, 0.14, 'T_DeptItem_sew_b_pillow_cream', fab)
    # pot of flowers on the sill
    px, py, pz = 0.0, -0.27, Z0 - 0.012
    lathe(kb, [(0, 0), (0, 0.04), (0.08, 0.052), (0.09, 0.056), (0.09, 0.046), (0.075, 0)], 'M_Ceramic', col('#F2DCC0'), segs=12, c=(px, py, pz))
    rng = random.Random(5)
    for k in range(5):
        a = k * 1.25
        leaf(kb, (px, py, pz + 0.085), (math.cos(a), math.sin(a) * 0.7 + 0.2, 0.25), 0.08, 0.045, LEAF)
    for k in range(9):
        a = rng.uniform(0, 6.28); r = rng.uniform(0, 0.04)
        kb.sphere((px + math.cos(a) * r, py + math.sin(a) * r, pz + 0.12 + rng.uniform(0, 0.03)), 0.018, 'M_Paint', col(rng.choice(['#F07A3A', '#E8642E', '#F39A4A'])), subdiv=1)
    # floral drapes at both sides
    for sx in (-1, 1):
        x0, x1 = sx * 0.7, sx * 1.0
        drape(kb, min(x0, x1), max(x0, x1), 1.98, 0.14, 0.2, 4, 0.07, tex_mat('T_DeptItem_sew_b_curtain_floral'), (1, 1, 1, 1),
              flare=0.04, nz=6, back_col=col('#E6CDA8'), uvs=2.5, head=(0.016, 'M_Canvas', through('M_Canvas', '#E9D2AE')))
    return dict(use='seat', seats=[[-0.4, 0.05, 0.56], [0.0, 0.05, 0.56], [0.4, 0.05, 0.56]])


@item('dept_sew_beige_bay_window')
def beige_bay_window(kb):
    """Ventana de bahia con cortinas beige.png: a cream bay (a sash window flanked by two narrow angled ones) on a
    panelled knee wall, sheer cafe curtains, a crown cornice following the bay, a bronze rod with ball finials and
    rings, and floor-length caramel ticking-stripe drapes."""
    cream = col('#F2DEC2'); cream_l = shade(cream, 0.05); frame = col('#F1DBBE')
    dy = 0.12
    with kb.at(T((0, dy, 0))):
        cy = -0.36
        C = ((-0.42, cy), (0.42, cy)); SL = ((-0.72, -0.13), (-0.42, cy)); SR = ((0.42, cy), (0.72, -0.13))
        room = (0, 2.0)
        Z0, Z1 = 0.86, 2.0
        sheer = through('M_Canvas', '#FBF1DD')
        for k, ((P0, P1), u) in enumerate(((C, (0.0, 1.0)), (SL, (0.0, 0.35)), (SR, (0.65, 1.0)))):
            M, L = facet(P0, P1, room)
            with kb.at(M):
                w = L - 0.12
                beadboard(kb, L, 0.0, Z0 - 0.06, 0.0, cream_l, n=6 if k == 0 else 2)
                kb.rbox((0, 0.03, 0.04), (L, 0.04, 0.08), 'M_Paint', cream, r=0.01, segs=1)              # skirting
                kb.rbox((0, 0.05, Z0 - 0.04), (L + 0.03, 0.12, 0.04), 'M_Paint', cream, r=0.012, segs=2)  # sill
                zr = 1.44
                window_frame(kb, w, Z0, Z1, 1, 2, frame, fw=0.06, fd=0.08, mw=0.04, view='T_DeptItem_sew_b_view_leaves', uv=(u[0], u[1], 0, 1),
                             rails=[zr] if k == 0 else [zr, 1.72])
                if k == 0:
                    kb.rbox((0, 0.0, Z1 + 0.06), (L, 0.06, 0.04), 'M_Paint', frame, r=0.01, segs=1)
                    kb.rbox((0, 0.035, zr + 0.01), (0.05, 0.02, 0.02), 'M_Paint', col('#9A6A44'), r=0.006, segs=1)
                # cafe curtain on a slim rod
                kb.rod((-w / 2, 0.06, zr - 0.01), (w / 2, 0.06, zr - 0.01), 0.008, 'M_Metal', col('#E8DCC4'), n=6)
                drape(kb, -w / 2 + 0.01, w / 2 - 0.01, zr - 0.01, Z0 + 0.03, 0.035, 6 if k == 0 else 2, 0.03, 'M_Canvas', sheer,
                      nz=3, head=(0.012, 'M_Canvas', sheer))
                # header above the window
                kb.rbox((0, 0.0, 2.13), (L + 0.02, 0.08, 0.2), 'M_Paint', cream, r=0.01, segs=1)
        for P in (C[0], C[1]):
            kb.rbox((P[0], P[1] + 0.02, 1.15), (0.08, 0.1, 2.3), 'M_Paint', frame, r=0.015, segs=2)
        # crown following the bay
        soff = [(-0.72, -0.13), (-0.42, -0.38), (0.42, -0.38), (0.72, -0.13), (0.72, 0.0), (-0.72, 0.0)]
        kb.prism([(x, y, 2.06) for x, y in soff], (0, 0, 0.18), 'M_Paint', cream_l, r=0.0)
        for (P0, P1) in (C, SL, SR):
            M, L = facet(P0, P1, room)
            with kb.at(M):
                kb.rbox((0, 0.03, 2.27), (L + 0.1, 0.08, 0.06), 'M_Paint', cream_l, r=0.02, segs=2)
                kb.rbox((0, 0.06, 2.31), (L + 0.14, 0.1, 0.035), 'M_Paint', shade(cream_l, 0.03), r=0.012, segs=2)
        for sx in (-1, 1):
            kb.rbox((sx * 0.86, -0.07, 1.16), (0.28, 0.14, 2.32), 'M_Paint', cream, r=0.015, segs=2)
            kb.rbox((sx * 0.86, -0.0, 2.3), (0.32, 0.16, 0.06), 'M_Paint', cream_l, r=0.015, segs=2)
        # bronze rod round the bay, finials, rings
        bronze = col('#8A5A34')
        rz = 2.1
        rod = [(-0.98, 0.04, rz), (-0.66, 0.02, rz), (-0.42, -0.2, rz), (0.42, -0.2, rz), (0.66, 0.02, rz), (0.98, 0.04, rz)]
        for a, b in zip(rod[:-1], rod[1:]):
            kb.rod(a, b, 0.016, 'M_Metal', bronze, n=8)
        for p in rod[1:-1]:
            kb.sphere(p, 0.02, 'M_Metal', bronze, subdiv=1)
        for sx in (-1, 1):
            kb.sphere((sx * 1.0, 0.04, rz), 0.042, 'M_Metal', bronze, subdiv=2)
            for k in range(7):
                ring(kb, (sx * (0.68 + k * 0.045), 0.04, rz), 0.028, 0.007, 'M_Metal', shade(bronze, 0.08), n=10, plane='yz', sides=4)
            x0, x1 = sx * 0.64, sx * 0.98
            drape(kb, min(x0, x1), max(x0, x1), rz - 0.03, 0.02, 0.02, 6, 0.08, tex_mat('T_DeptItem_sew_b_stripes'), (1, 1, 1, 1),
                  nz=7, back_col=col('#E2B57E'), uvs=1.5)
