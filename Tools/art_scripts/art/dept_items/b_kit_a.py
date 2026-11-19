"""Kitchen items, part A (design folder furnituredesigns/kitchen): appliances, decor, lighting and the cream hutch."""
import math, os, random
from dept_items.common import *

# KIT_A_NOGLASS=1 leaves the clear glass out (QA previews only: Cycles shows M_GlassClear opaque, Unity does not).
NOGLASS = os.environ.get('KIT_A_NOGLASS') == '1'
GLASS = 'M_GlassClear'
W4 = (1, 1, 1, 1)
BRONZE = hexc('#B98E62'); BRONZE_D = hexc('#7A5C44')
CHAMP = hexc('#DCCCB2')
DARK = hexc('#353131'); DARK2 = hexc('#2A2828')


# ------------------------------------------------------------------ local helpers
def mirror_x(kb):
    """Mirror everything built so far across x = 0 (the builders below were laid out as seen in the reference, i.e. with
    the picture's left at -x; a viewer in front of a +Y face has +x on their LEFT).  Picture UVs are flipped back so
    printed art is not mirrored."""
    for v in kb.bm.verts:
        v.co.x = -v.co.x
    bmesh.ops.reverse_faces(kb.bm, faces=list(kb.bm.faces))
    tx = {i for i, m in enumerate(kb.mats) if m.startswith('TX_')}
    for f in kb.bm.faces:
        if f.material_index in tx:
            for l in f.loops:
                uv = l[kb.uv].uv
                l[kb.uv].uv = (1 - uv.x, uv.y)


def brushed(colr, z0, z1, k=0.12):
    """Brushed-steel look: a soft vertical gradient plus faint streaks."""
    return lambda co, n: shade(colr, -k * (1 - (co[2] - z0) / max(z1 - z0, 1e-3)) + 0.04 * math.sin(co[0] * 23 + co[2] * 5))


def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3)) + (1.0,)


def pane(kb, x0, x1, z0, z1, y):
    """A clear glass pane facing +Y (skipped in glass-free QA previews)."""
    if not NOGLASS:
        kb.face([(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], GLASS, W4, out=(0, 1, 0))


def ball(kb, c, r, mat, colr, segs=12, rings=8, scale=(1, 1, 1), colfn=None):
    """A low-poly UV ball (cheaper than an icosphere for fruit and knobs)."""
    prof = [(-r * math.cos(math.pi * k / rings), r * math.sin(math.pi * k / rings)) for k in range(rings + 1)]
    prof[0] = (-r, 0.0); prof[-1] = (r, 0.0)
    with kb.at(T(c) @ S(*scale)):
        lathe(kb, prof, mat, colr, segs=segs, colfn=colfn)


def vessel(kb, prof, thick, mat, colr, segs=16, c=(0, 0, 0), colfn=None, deform=None, smooth=True):
    """An open container with a wall thickness: prof = outer [(z, r), ...] from the bottom centre (r=0) up to the rim."""
    z0 = prof[0][0]
    inner = [(max(z, z0 + thick), max(r - thick, 0.001)) for z, r in prof[1:]]
    pts = list(prof) + inner[::-1] + [(z0 + thick, 0.0)]
    bm, _ = toylib.lathe(pts, segs=segs, axis='Z')
    if deform:
        for v in bm.verts:
            v.co = Vector(deform(tuple(v.co)))
    put(kb, bm, mat, colr, smooth, colfn, T(c))


def taper_tube(kb, pts, r0, r1, mat, colr, sides=8):
    """A tube through pts whose radius goes from r0 to r1 (bananas, stems, spouts), with round ends."""
    bm = toylib.sweep(pts, 1.0, sides=sides, caps=False)
    n = len(pts)
    vs = list(bm.verts)
    for i in range(n):
        rr = r0 + (r1 - r0) * i / (n - 1)
        p = Vector(pts[i])
        for k in range(sides):
            v = vs[i * sides + k]
            v.co = p + (v.co - p) * rr
    put(kb, bm, mat, colr, True)
    kb.sphere(pts[0], r0 * 0.98, mat, colr, subdiv=1)
    kb.sphere(pts[-1], r1 * 0.98, mat, colr, subdiv=1)


def frame4(kb, x0, x1, z0, z1, ox0, ox1, oz0, oz1, yb, yf, mat, colr, r=0.015, segs=2):
    """A flat frame filling the rectangle [x0,x1]x[z0,z1] around the opening [ox0,ox1]x[oz0,oz1], from yb to yf."""
    d = yf - yb; yc = (yb + yf) / 2
    kb.rbox(((x0 + ox0) / 2, yc, (z0 + z1) / 2), (ox0 - x0, d, z1 - z0), mat, colr, r=r, segs=segs)
    kb.rbox(((ox1 + x1) / 2, yc, (z0 + z1) / 2), (x1 - ox1, d, z1 - z0), mat, colr, r=r, segs=segs)
    kb.rbox(((ox0 + ox1) / 2, yc, (z0 + oz0) / 2), (ox1 - ox0 + 2.5 * r, d, oz0 - z0), mat, colr, r=r, segs=segs)
    kb.rbox(((ox0 + ox1) / 2, yc, (oz1 + z1) / 2), (ox1 - ox0 + 2.5 * r, d, z1 - oz1), mat, colr, r=r, segs=segs)


def pleated_shade(kb, c, z0, z1, r0, r1, pleats, colr, thick=0.006, scallop=0.0, depth=0.05, mat='M_Lampshade'):
    """A pleated (zig-zag) cone lamp shade with an optional scalloped hem, open top and bottom."""
    segs = pleats * 2
    bm, _ = toylib.lathe([(z0, r0), (z1, r1), (z1, r1 - thick), (z0, r0 - thick)], segs=segs, axis='Z', closed=True)
    for v in bm.verts:
        a = math.atan2(v.co.y, v.co.x)
        k = 1 + depth * math.cos(pleats * a)
        v.co.x *= k; v.co.y *= k
        if scallop and v.co.z < (z0 + z1) / 2:
            v.co.z -= scallop * (1 + math.cos(pleats * a)) / 2
    put(kb, bm, mat, colr, True, None, T(c))


def knob(kb, x, y, z, r, mat, colr, depth=0.03, ridge=True):
    """A round control knob on a +Y face, with a grip ridge."""
    kb.rcyl((x, y, z), r, depth, mat, colr, n=14, axis='y')
    kb.sphere((x, y + depth, z), r * 0.92, mat, shade(colr, 0.05), subdiv=1, scale=(1, 0.25, 1))
    if ridge:
        kb.rbox((x, y + depth + 0.004, z), (r * 0.42, 0.016, r * 1.7), mat, shade(colr, 0.08), r=r * 0.18, segs=1)


def bar_handle(kb, x0, x1, z, y, r, mat, colr, off=0.04, caps=None):
    """A horizontal bar handle on standoffs, sticking out off from the face at y."""
    kb.rod((x0, y + off, z), (x1, y + off, z), r, mat, colr, n=10)
    for x in (x0 + r * 2, x1 - r * 2):
        kb.rod((x, y, z), (x, y + off, z), r * 0.8, mat, shade(colr, -0.05), n=8)
    for x in (x0, x1):
        kb.sphere((x, y + off, z), r * 1.02, mat, caps or colr, subdiv=1)


def vbar_handle(kb, x, z0, z1, y, r, mat, colr, off=0.04, bow=0.0):
    """A vertical bar handle on standoffs (bow > 0 bends it outwards in the middle)."""
    pts = []
    for k in range(9):
        t = k / 8
        pts.append((x, y + off + bow * math.sin(math.pi * t), z0 + (z1 - z0) * t))
    tube(kb, pts, r, mat, colr, sides=10)
    for zz in (z0 + 0.02, z1 - 0.02):
        kb.rod((x, y, zz), (x, y + off, zz), r * 0.85, mat, shade(colr, -0.05), n=8)


def leaf_spray(kb, base, rng, n, length, colr, spread=0.9, up=0.55, width=0.5):
    """A loose spray of leaves from a point (pot plants, lemon leaves)."""
    for k in range(n):
        a = 2 * math.pi * k / n + rng.uniform(-0.3, 0.3)
        d = (math.cos(a) * spread, math.sin(a) * spread, up + rng.uniform(-0.15, 0.25))
        L = length * rng.uniform(0.8, 1.15)
        leaf(kb, base, d, L, L * width, shade(colr, rng.uniform(-0.08, 0.08)), curl=0.25)


def round_leaf_plant(kb, base, rng, n, rad, h, leaf_r, colr):
    """A bushy little herb (pilea / basil style): round leaves on short stems in a dome over base."""
    stem = shade(colr, -0.25)
    for k in range(n):
        a = k * 2.399 + rng.uniform(-0.2, 0.2); t = math.sqrt((k + 0.5) / n)
        p = (base[0] + math.cos(a) * rad * t, base[1] + math.sin(a) * rad * t * 0.9, base[2] + h * (1 - 0.55 * t * t) * rng.uniform(0.85, 1.05))
        kb.rod(base, p, 0.0025, 'M_LeafBlob', stem, n=4)
        tilt = (math.cos(a) * t * 0.5, math.sin(a) * t * 0.5)
        kb.sphere(p, leaf_r * rng.uniform(0.85, 1.15), 'M_LeafBlob', shade(colr, rng.uniform(-0.1, 0.08)), subdiv=1,
                  scale=(1 + abs(tilt[0]) * 0.3, 1 + abs(tilt[1]) * 0.3, 0.42))


def jar_lid(kb, x, y, z, r, colr, knob_r=None):
    """A wooden canister lid with a ball knob (z = underside)."""
    lathe(kb, [(z, 0), (z, r * 1.04), (z + 0.012, r * 1.06), (z + 0.022, r * 1.0), (z + 0.026, r * 0.8), (z + 0.026, 0)],
          'M_Wood', colr, segs=16, c=(x, y, 0))
    kr = knob_r or r * 0.3
    kb.rcyl((x, y, z + 0.024), kr * 0.45, kr * 0.6, 'M_Wood', shade(colr, -0.05), n=8)
    ball(kb, (x, y, z + 0.024 + kr * 1.2), kr, 'M_Wood', colr, segs=10, rings=6, scale=(1, 1, 0.85))


def glass_jar(kb, x, y, r, h, segs=14):
    """A clear straight jar with soft shoulders, bottom at z 0 (open top, the lid sits on it)."""
    if NOGLASS:
        return
    prof = [(0.0, 0.0), (0.0, r * 0.9), (0.008, r), (h - 0.02, r), (h - 0.008, r * 0.93), (h, r * 0.9)]
    vessel(kb, prof, 0.004, GLASS, W4, segs=segs, c=(x, y, 0))


# ================================================================== appliances
def muffin(kb, c, rng):
    x, y, z = c
    with kb.at(T((x, y, z)) @ S(1, 0.7, 1)):
        kb.rcyl((0, 0, 0), 0.033, 0.034, 'M_Paint', col('#D48A3E'), n=12, r2=0.04)
        ball(kb, (0, 0, 0.04), 0.045, 'M_Paint', col('#E8A54E'), segs=12, rings=6, scale=(1, 1, 0.6))
    for k in range(4):
        a = rng.uniform(0.3, math.pi - 0.3)
        kb.sphere((x + math.cos(a) * 0.026, y + 0.022, z + 0.044 + math.sin(a) * 0.012), 0.0065,
                  'M_Paint', col('#5A3424'), subdiv=0)


@item('dept_kit_retro_range')
def retro_range(kb):
    """Horno retro con muffins y cazuela.png: cream & sage gas range, bronze knobs, 4 burners under cast-iron grates,
    a glowing oven window with a tray of muffins and a sage casserole, a long bronze bar handle."""
    rng = random.Random(7)
    W, D = 0.76, 0.64
    cream = col('#F0E4CC'); sage = col('#7F9271'); dark = DARK
    yf = D / 2; yb = yf - 0.09
    # feet + cream plinth drawer
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.3, sy * 0.24, 0), 0.034, 0.045, 'M_Metal', BRONZE, n=12)
    kb.rbox((0, 0, 0.105), (W - 0.01, D - 0.02, 0.13), 'M_Paint', cream, r=0.035, segs=3)
    # sage oven body (behind the door) + door frame round the window
    kb.rbox((0, -0.05, 0.44), (W - 0.02, D - 0.1, 0.54), 'M_Paint', shade(sage, -0.05), r=0.03)
    ox0, ox1, oz0, oz1 = -0.29, 0.29, 0.25, 0.585
    frame4(kb, -W / 2 + 0.004, W / 2 - 0.004, 0.17, 0.71, ox0, ox1, oz0, oz1, yb, yf, 'M_Paint', sage, r=0.03)
    # dark rubber lining of the window, glowing oven cavity
    t = 0.022
    frame4(kb, ox0, ox1, oz0, oz1, ox0 + t, ox1 - t, oz0 + t, oz1 - t, yf - 0.03, yf - 0.004, 'M_Paint', DARK2, r=0.008)
    gx0, gx1, gz0, gz1 = ox0 + t, ox1 - t, oz0 + t, oz1 - t
    hot_hi, hot_lo = col('#FFD08A'), col('#D98A3E')
    gl = lambda co, n: mix(hot_lo, hot_hi, (co[2] - gz0) / (gz1 - gz0) * 1.3)
    kb.rbox((0, yb + 0.003, (gz0 + gz1) / 2), (gx1 - gx0 + 0.02, 0.006, gz1 - gz0 + 0.02), 'M_LampGlow', hot_hi, r=0.002, segs=1, colfn=gl)
    for (cx, cz, sx, sz) in ((gx0 - 0.004, (gz0 + gz1) / 2, 0.008, gz1 - gz0), (gx1 + 0.004, (gz0 + gz1) / 2, 0.008, gz1 - gz0),
                             (0, gz0 - 0.004, gx1 - gx0, 0.008), (0, gz1 + 0.004, gx1 - gx0, 0.008)):
        kb.fbox((cx, yb + 0.03, cz), (sx, 0.055, sz), 'M_LampGlow', col('#C9813C'))
    # racks
    rk = col('#E2B06C')
    for zr in (0.335, 0.455):
        for yy in (yb + 0.02, yb + 0.07):
            kb.rod((gx0, yy, zr), (gx1, yy, zr), 0.004, 'M_Metal', rk, n=6)
        for k in range(8):
            xx = gx0 + 0.02 + (gx1 - gx0 - 0.04) * k / 7
            kb.rod((xx, yb + 0.01, zr - 0.002), (xx, yb + 0.075, zr - 0.002), 0.003, 'M_Metal', rk, n=4)
    # muffin tray + six muffins (back row a touch higher, like the picture)
    kb.rbox((0, yb + 0.045, 0.463), (0.42, 0.075, 0.012), 'M_Metal', col('#D8B888'), r=0.004, segs=1)
    for row, (yy, dz) in enumerate(((yb + 0.03, 0.022), (yb + 0.062, 0.0))):
        for k in (-1, 0, 1):
            muffin(kb, (k * 0.13 + (0.012 if row == 0 else 0), yy, 0.469 + dz), rng)
    # sage casserole with lid on the lower rack
    pot = col('#8FA06C')
    with kb.at(T((0, yb + 0.045, 0.34)) @ S(1.25, 0.32, 1.1)):
        lathe(kb, [(0, 0), (0, 0.1), (0.01, 0.112), (0.07, 0.112), (0.075, 0.108), (0.075, 0)], 'M_Ceramic', pot, segs=20)
        lathe(kb, [(0.072, 0.116), (0.085, 0.11), (0.098, 0.07), (0.103, 0.0)], 'M_Ceramic', col('#BDB083'), segs=20)
        lathe(kb, [(0.072, 0), (0.072, 0.116)], 'M_Ceramic', col('#BDB083'), segs=20)
    kb.rcyl((0, yb + 0.045, 0.45), 0.008, 0.01, 'M_Ceramic', col('#BDB083'), n=8)
    ball(kb, (0, yb + 0.045, 0.462), 0.022, 'M_Ceramic', col('#C9BC8E'), segs=10, rings=5, scale=(1, 0.55, 0.45))
    for sx in (-1, 1):
        tube(kb, [(sx * 0.13, yb + 0.045, 0.405), (sx * 0.17, yb + 0.045, 0.41), (sx * 0.175, yb + 0.045, 0.395), (sx * 0.133, yb + 0.045, 0.39)],
             0.008, 'M_Ceramic', pot, sides=6)
    pane(kb, gx0, gx1, gz0, gz1, yf - 0.012)
    # long bronze handle
    bar_handle(kb, -0.31, 0.31, 0.655, yf, 0.017, 'M_Metal', BRONZE, off=0.035)
    # cream control band with six knobs and the display
    kb.rbox((0, 0, 0.805), (W, D, 0.19), 'M_Paint', cream, r=0.035, segs=3)
    for x in (-0.31, -0.225, -0.14, 0.14, 0.225, 0.31):
        knob(kb, x, yf - 0.004, 0.785, 0.033, 'M_Metal', BRONZE, depth=0.03)
        kb.sphere((x, yf + 0.001, 0.86), 0.005, 'M_Metal', BRONZE_D, subdiv=1)
    kb.rbox((0, yf, 0.79), (0.22, 0.012, 0.105), 'M_Paint', DARK2, r=0.012, segs=2)
    picture(kb, -0.1, 0.1, 0.745, 0.835, yf + 0.0065, 'T_DeptItem_kit_a_range_display')
    # cooktop: dark tray, four burners under heavy grates
    kb.rbox((0, 0, 0.9), (W - 0.05, D - 0.05, 0.014), 'M_PaintedMetal', DARK2, r=0.005, segs=1)
    kb.rbox((0, 0, 0.912), (0.012, D - 0.08, 0.012), 'M_PaintedMetal', DARK, r=0.004, segs=1)
    gr = col('#3B3734')
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx, cy = sx * 0.185, sy * 0.14
            big = 0.052 if sy > 0 else 0.044
            kb.rcyl((cx, cy, 0.905), big, 0.016, 'M_Metal', col('#B7A694'), n=16)
            kb.rcyl((cx, cy, 0.921), big * 0.74, 0.01, 'M_PaintedMetal', DARK, n=16)
            gw, gd, gz = 0.335, 0.27, 0.937
            for (bx, by, bsx, bsy) in ((cx, cy - gd / 2, gw, 0.02), (cx, cy + gd / 2, gw, 0.02),
                                       (cx - gw / 2, cy, 0.02, gd), (cx + gw / 2, cy, 0.02, gd)):
                kb.rbox((bx, by, gz), (bsx, bsy, 0.02), 'M_PaintedMetal', gr, r=0.006, segs=1)
            for (dx, dy) in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                L = (gw / 2 if dx else gd / 2) - big - 0.01
                mx = cx + dx * (big + 0.01 + L / 2); my = cy + dy * (big + 0.01 + L / 2)
                kb.rbox((mx, my, gz), (L if dx else 0.02, L if dy else 0.02, 0.02), 'M_PaintedMetal', gr, r=0.006, segs=1)
    return dict(use='stove')


@item('dept_kit_stainless_stove')
def stainless_stove(kb):
    """Stainless steel stove.png: brushed-steel electric range, black glass cooktop with four rings, a steel back panel
    with four black knobs and a green-lit display, a big dark-framed glowing oven window and a storage drawer."""
    W, D = 0.76, 0.66
    steel = STEEL; yf = D / 2
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.31, sy * 0.25, 0), 0.04, 0.05, 'M_PaintedMetal', DARK, n=12)
    kb.rbox((0, -0.02, 0.45), (W - 0.02, D - 0.07, 0.82), 'M_Metal', STEEL_D, r=0.025, colfn=brushed(STEEL_D, 0.05, 0.85))   # carcass
    kb.rbox((0, yf - 0.06, 0.45), (W - 0.04, 0.06, 0.8), 'M_PaintedMetal', DARK, r=0.01)                               # dark reveals
    # drawer
    kb.rbox((0, yf - 0.03, 0.155), (W - 0.02, 0.05, 0.19), 'M_Metal', steel, r=0.03, segs=3, colfn=brushed(steel, 0.06, 0.25))
    bar_handle(kb, -0.3, 0.3, 0.195, yf - 0.005, 0.016, 'M_Metal', shade(steel, 0.05), off=0.03, caps=col('#5B5654'))
    for sx in (-1, 1):
        kb.rbox((sx * 0.3, yf + 0.018, 0.195), (0.05, 0.04, 0.04), 'M_PaintedMetal', col('#5B5654'), r=0.015, segs=2)
    # oven door: steel frame round a dark rounded window
    yb = yf - 0.075
    ox0, ox1, oz0, oz1 = -0.31, 0.31, 0.325, 0.69
    frame4(kb, -W / 2 + 0.01, W / 2 - 0.01, 0.26, 0.755, ox0, ox1, oz0, oz1, yb, yf, 'M_Metal', shade(steel, -0.04), r=0.03)
    t = 0.05
    frame4(kb, ox0, ox1, oz0, oz1, ox0 + t, ox1 - t, oz0 + t, oz1 - t, yb, yf - 0.006, 'M_PaintedMetal', DARK, r=0.02)
    gx0, gx1, gz0, gz1 = ox0 + t, ox1 - t, oz0 + t, oz1 - t
    hot_hi, hot_lo = col('#C79A64'), col('#5A4334')
    gl = lambda co, n: mix(hot_lo, hot_hi, 0.35 + 0.65 * ((co[2] - gz0) / (gz1 - gz0)) * (0.6 + 0.4 * (co[0] - gx0) / (gx1 - gx0)))
    kb.rbox((0, yb + 0.003, (gz0 + gz1) / 2), (gx1 - gx0 + 0.02, 0.006, gz1 - gz0 + 0.02), 'M_LampGlow', hot_hi, r=0.002, segs=1, colfn=gl)
    for zr in (gz0 + 0.035, gz0 + 0.12, gz0 + 0.2):
        kb.rbox((0, yb + 0.03, zr), (gx1 - gx0 - 0.03, 0.04, 0.006), 'M_LampGlow', col('#A88158'), r=0.002, segs=1)
    pane(kb, gx0, gx1, gz0, gz1, yf - 0.02)
    # dark band under the cooktop, the cooktop slab and its black glass
    kb.rbox((0, 0.0, 0.84), (W + 0.02, D + 0.0, 0.15), 'M_PaintedMetal', col('#302D2E'), r=0.045, segs=3)
    kb.rbox((0, 0.03, 0.912), (W - 0.04, D - 0.11, 0.012), 'M_Ceramic', col('#1F1E22'), r=0.005, segs=1)
    rc = col('#C9C2BC')
    for (cx, cy, R) in ((-0.2, 0.15, 0.1), (0.2, 0.15, 0.085), (-0.2, -0.1, 0.085), (0.2, -0.1, 0.1)):
        ring(kb, (cx, cy, 0.919), R, 0.0035, 'M_Metal', rc, n=24, sides=4)
    # backguard: dark foot + rounded steel control panel
    yb2 = -D / 2 + 0.065
    kb.rbox((0, yb2, 0.95), (W - 0.04, 0.11, 0.08), 'M_PaintedMetal', DARK, r=0.02)
    kb.rbox((0, yb2, 1.07), (W - 0.08, 0.09, 0.2), 'M_Metal', steel, r=0.05, segs=4)
    for x in (-0.27, -0.185, 0.185, 0.27):
        knob(kb, x, yb2 + 0.045, 1.065, 0.032, 'M_PaintedMetal', col('#3A3636'), depth=0.022, ridge=False)
        kb.rbox((x, yb2 + 0.075, 1.085), (0.005, 0.006, 0.02), 'M_Paint', col('#EDE8E2'), r=0.002, segs=1)
    kb.rbox((0, yb2 + 0.045, 1.065), (0.2, 0.012, 0.09), 'M_Paint', DARK2, r=0.014, segs=2)
    for x in (-0.04, 0, 0.04):
        kb.rbox((x, yb2 + 0.052, 1.065), (0.026, 0.006, 0.01), 'M_LampGlow', col('#8BD34A'), r=0.004, segs=1)
    return dict(use='stove')


def fridge_body(kb, W, D, H, body, side, foot, zf=0.05, zsplit=0.69, rr=0.05):
    """Common French-door fridge: carcass, freezer drawer, two doors.  Returns the front y."""
    yf = D / 2
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * (W / 2 - 0.09), sy * (D / 2 - 0.1), 0.025), (0.13, 0.09, 0.05), 'M_PaintedMetal', foot, r=0.02, segs=2)
    kb.rbox((0, -0.04, zf + (H - zf) / 2), (W - 0.02, D - 0.08, H - zf), 'M_PaintedMetal', side, r=rr, segs=3)
    kb.rbox((0, yf - 0.045, (zf + 0.01 + zsplit) / 2), (W, 0.09, zsplit - zf - 0.01), 'M_PaintedMetal', body, r=0.035, segs=3)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 4 + 0.002), yf - 0.045, (zsplit + 0.012 + H) / 2), (W / 2 - 0.006, 0.09, H - zsplit - 0.012),
                'M_PaintedMetal', body, r=rr, segs=3)
    return yf


@item('dept_kit_sage_fridge')
def sage_fridge(kb):
    """Refrigerador verde con dispensador moderno.png: sage French-door fridge, champagne bar handles, a recessed
    water/ice dispenser with a dark icon strip on the left door, a wide freezer drawer and bronze feet."""
    W, D, H = 0.94, 0.74, 1.78
    sage = col('#77896B')
    yf = fridge_body(kb, W, D, H, sage, shade(sage, -0.1), col('#6E5A4C'))
    m = 'M_Metal'
    vbar_handle(kb, -0.058, 0.8, 1.6, yf, 0.022, m, CHAMP, off=0.035)
    vbar_handle(kb, 0.058, 0.8, 1.6, yf, 0.022, m, CHAMP, off=0.035)
    bar_handle(kb, -0.385, 0.385, 0.6, yf, 0.022, m, CHAMP, off=0.035)
    # dispenser recess on the left door
    cx, x0, x1, z0, z1 = -0.25, -0.375, -0.125, 0.9, 1.29
    kb.rbox((cx, yf + 0.002, (z0 + z1) / 2), (x1 - x0, 0.006, z1 - z0), 'M_PaintedMetal', shade(sage, -0.12), r=0.02, segs=2)
    frame4(kb, x0 - 0.012, x1 + 0.012, z0 - 0.012, z1 + 0.012, x0, x1, z0, z1, yf - 0.01, yf + 0.012, 'M_PaintedMetal', shade(sage, 0.04), r=0.01)
    kb.rbox((cx, yf + 0.008, 1.255), (x1 - x0, 0.012, 0.07), 'M_Paint', DARK2, r=0.012, segs=2)
    picture(kb, x0 + 0.01, x1 - 0.01, 1.226, 1.284, yf + 0.0145, 'T_DeptItem_kit_a_fridge_icons')
    kb.rbox((cx, yf + 0.025, 1.18), (0.09, 0.045, 0.045), m, CHAMP, r=0.018, segs=2)
    kb.rcyl((cx, yf + 0.03, 1.04), 0.026, 0.14, m, shade(CHAMP, -0.04), n=12)
    kb.rbox((cx, yf + 0.03, 0.915), (0.19, 0.06, 0.02), m, CHAMP, r=0.008, segs=2)
    for k in range(3):
        kb.rbox((cx, yf + 0.03 + (k - 1) * 0.014, 0.926), (0.13, 0.004, 0.003), 'M_Paint', shade(CHAMP, -0.3), r=0.001, segs=1)
    mirror_x(kb)
    return dict(use='fridge')


@item('dept_kit_stainless_fridge')
def stainless_fridge(kb):
    """Stainless fridge.png: brushed-steel French-door fridge, bowed bar handles, a steel dispenser with a dark screen,
    a wide freezer drawer with a bowed handle and a dark toe-kick."""
    W, D, H = 0.9, 0.74, 1.78
    steel = STEEL
    yf = fridge_body(kb, W, D, H, STEEL_D, shade(STEEL_D, -0.1), col('#6E6A68'), zsplit=0.71, rr=0.06)
    # the body/doors were made in M_PaintedMetal by the helper: re-skin the doors in brushed metal
    m = 'M_Metal'
    for sx in (-1, 1):
        kb.rbox((sx * (W / 4 + 0.002), yf - 0.004, (0.723 + H) / 2 - 0.004), (W / 2 - 0.03, 0.01, H - 0.723 - 0.035), m, steel, r=0.03, segs=2,
                colfn=brushed(steel, 0.72, H))
    kb.rbox((0, yf - 0.004, 0.38), (W - 0.03, 0.01, 0.6), m, steel, r=0.03, segs=2, colfn=brushed(steel, 0.05, 0.7))
    vbar_handle(kb, -0.045, 0.82, 1.62, yf, 0.022, m, shade(steel, 0.12), off=0.03, bow=0.025)
    vbar_handle(kb, 0.045, 0.82, 1.62, yf, 0.022, m, shade(steel, 0.12), off=0.03, bow=0.025)
    pts = [(-0.31 + 0.62 * k / 8, yf + 0.03 + 0.02 * math.sin(math.pi * k / 8), 0.63) for k in range(9)]
    tube(kb, pts, 0.022, m, shade(steel, 0.12), sides=10)
    for x in (-0.29, 0.29):
        kb.rod((x, yf, 0.63), (x, yf + 0.032, 0.63), 0.018, m, steel, n=8)
    # dispenser
    cx, x0, x1, z0, z1 = -0.22, -0.345, -0.095, 0.88, 1.31
    kb.rbox((cx, yf + 0.006, (z0 + z1) / 2), (x1 - x0 + 0.03, 0.014, z1 - z0 + 0.03), m, shade(steel, 0.06), r=0.02, segs=2)
    kb.rbox((cx, yf + 0.012, 1.0), (x1 - x0 - 0.01, 0.006, 0.2), 'M_PaintedMetal', col('#8E8984'), r=0.015, segs=2)
    kb.rbox((cx, yf + 0.016, 1.24), (x1 - x0, 0.016, 0.09), m, shade(steel, 0.1), r=0.015, segs=2)
    kb.rbox((cx, yf + 0.024, 1.24), (0.1, 0.006, 0.055), 'M_Paint', col('#3B3F45'), r=0.008, segs=1)
    for x in (cx - 0.095, cx + 0.095):
        kb.sphere((x, yf + 0.025, 1.24), 0.008, m, shade(steel, 0.15), subdiv=1)
    kb.rbox((cx, yf + 0.03, 1.165), (0.07, 0.04, 0.03), m, shade(steel, 0.1), r=0.012, segs=2)
    kb.rcyl((cx, yf + 0.03, 1.07), 0.022, 0.1, m, shade(steel, 0.08), n=12)
    kb.rbox((cx, yf + 0.03, 0.9), (0.2, 0.05, 0.016), m, shade(steel, -0.1), r=0.006, segs=1)
    mirror_x(kb)
    return dict(use='fridge')


@item('dept_kit_chibi_microwave')
def chibi_microwave(kb):
    """Microondas Chibi con Reloj Digital.png: a chubby white microwave, brushed-steel door with a dark window onto a
    glowing cavity and turntable, a chrome D handle, a white control column with the 12:05 clock, three buttons and a
    chrome dial; vents on the side and chrome feet."""
    W, D, H = 0.5, 0.36, 0.3
    white = col('#F3F0EB'); zb = 0.025; yf = D / 2; yb = yf - 0.05
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.19, sy * 0.12, 0), 0.022, zb + 0.005, 'M_Metal', STEEL, n=12)
    kb.rbox((0, -0.025, zb + H / 2), (W, D - 0.05, H), 'M_Paint', white, r=0.06, segs=4)
    # control column (white) and the brushed door frame
    kb.rbox((0.183, yb + 0.022, zb + H / 2), (0.11, 0.05, H - 0.03), 'M_Paint', white, r=0.03, segs=3)
    ox0, ox1, oz0, oz1 = -0.222, 0.058, zb + 0.055, zb + 0.245
    frame4(kb, -W / 2 + 0.012, 0.126, zb + 0.012, zb + H - 0.012, ox0, ox1, oz0, oz1, yb, yf, 'M_Metal', shade(STEEL, -0.12), r=0.014)
    t = 0.016
    frame4(kb, ox0, ox1, oz0, oz1, ox0 + t, ox1 - t, oz0 + t, oz1 - t, yb, yf - 0.006, 'M_Paint', DARK2, r=0.008)
    gx0, gx1, gz0, gz1 = ox0 + t, ox1 - t, oz0 + t, oz1 - t
    hi, lo = col('#FFC46A'), col('#C46A1E')
    gl = lambda co, n: mix(lo, hi, 0.25 + 0.9 * (co[2] - gz0) / (gz1 - gz0) - 0.3 * abs(co[0] - (gx0 + gx1) / 2) / (gx1 - gx0))
    kb.rbox(((gx0 + gx1) / 2, yb + 0.002, (gz0 + gz1) / 2), (gx1 - gx0 + 0.01, 0.004, gz1 - gz0 + 0.01), 'M_LampGlow', hi, r=0.002, segs=1, colfn=gl)
    # glowing turntable
    with kb.at(T(((gx0 + gx1) / 2, yb + 0.022, gz0 + 0.025)) @ S(1, 0.22, 1)):
        lathe(kb, [(0, 0), (0, 0.085), (0.008, 0.095), (0.012, 0.09), (0.006, 0.0)], 'M_LampGlow', col('#F0A050'), segs=20)
    pane(kb, gx0, gx1, gz0, gz1, yf - 0.012)
    # chrome D handle
    hx = 0.088
    tube(kb, [(hx, yf - 0.004, zb + 0.255), (hx, yf + 0.03, zb + 0.24), (hx, yf + 0.036, zb + 0.15),
              (hx, yf + 0.03, zb + 0.06), (hx, yf - 0.004, zb + 0.045)], 0.015, 'M_Metal', shade(STEEL, 0.1), sides=10)
    # clock, buttons, dial
    px = 0.183; pf = yb + 0.047
    kb.rbox((px, pf, zb + 0.235), (0.09, 0.01, 0.046), 'M_Paint', DARK2, r=0.008, segs=2)
    picture(kb, px - 0.04, px + 0.04, zb + 0.215, zb + 0.255, pf + 0.0055, 'T_DeptItem_kit_a_mw_display')
    for k in (-1, 0, 1):
        kb.rcyl((px + k * 0.032, pf, zb + 0.17), 0.012, 0.008, 'M_Paint', col('#8F8C8A'), n=12, axis='y')
        kb.sphere((px + k * 0.032, pf + 0.008, zb + 0.17), 0.011, 'M_Paint', col('#9C9997'), subdiv=1, scale=(1, 0.35, 1))
    kb.rcyl((px, pf - 0.002, zb + 0.085), 0.034, 0.008, 'M_Metal', shade(STEEL, -0.1), n=18, axis='y')
    kb.rcyl((px, pf + 0.004, zb + 0.085), 0.027, 0.022, 'M_Metal', shade(STEEL, 0.08), n=18, axis='y')
    kb.sphere((px, pf + 0.026, zb + 0.085), 0.025, 'M_Metal', shade(STEEL, 0.12), subdiv=1, scale=(1, 0.18, 1))
    arc = [(px + math.cos(a) * 0.044, pf + 0.001, zb + 0.085 + math.sin(a) * 0.044) for a in [math.radians(160 - 140 * k / 8) for k in range(9)]]
    tube(kb, arc, 0.0018, 'M_Paint', DARK, sides=4, caps=False)
    for a in (160, 90, 20):
        kb.sphere((px + math.cos(math.radians(a)) * 0.052, pf + 0.001, zb + 0.085 + math.sin(math.radians(a)) * 0.052), 0.003, 'M_Paint', DARK, subdiv=0)
    # side vents
    for k in range(5):
        kb.rbox((W / 2 - 0.001, yf - 0.1, zb + 0.09 + k * 0.022), (0.006, 0.07, 0.008), 'M_Paint', shade(white, -0.22), r=0.003, segs=1)
    mirror_x(kb)
    return dict(surfaceTop=zb + H, surfaceRect=[-0.2, -0.13, 0.2, 0.1])


# ================================================================== decor
def apple(kb, c, r, colr, rng, leafy=True):
    ball(kb, c, r, 'M_Ceramic', colr, segs=14, rings=8, scale=(1, 1, 0.9),
         colfn=lambda co, n: shade(colr, 0.12 * n[2] - 0.05 * max(0, n[0])))
    top = (c[0], c[1], c[2] + r * 0.82)
    kb.rod((top[0], top[1], top[2] - 0.006), (top[0] + 0.004, top[1], top[2] + r * 0.45), r * 0.09, 'M_Wood', wood('#6E4527'), n=5)
    if leafy:
        leaf(kb, (top[0] + 0.004, top[1], top[2] + r * 0.2), (1, rng.uniform(-0.3, 0.3), 0.45), r * 0.9, r * 0.5, col('#7FA63E'), curl=0.2)


@item('dept_kit_fruit_bowl')
def fruit_bowl(kb):
    """Cuenco de frutas colorido.png: a wavy-rimmed oval wooden bowl heaped with a red and a green apple, a pear, an
    orange, a peach, bananas, green and red grapes, strawberries, raspberries and a little dish of blueberries."""
    rng = random.Random(3)
    sy = 0.72
    bw = wood('#B4703B')
    def wavy(p):
        x, y, z = p
        a = math.atan2(y, x)
        k = max(0.0, (z - 0.03) / 0.12)
        return (x, y * sy, z + 0.02 * math.sin(3 * a + 0.6) * k * k)
    vessel(kb, [(0, 0), (0, 0.12), (0.008, 0.135), (0.05, 0.175), (0.1, 0.205), (0.135, 0.218), (0.15, 0.22)], 0.012, 'M_Wood', bw,
           segs=24, deform=wavy, colfn=lambda co, n: shade(bw, 0.06 * math.sin(co[2] * 70 + co[0] * 12)))
    kb.sphere((0, 0, 0.1), 0.17, 'M_Wood', shade(bw, -0.25), subdiv=2, scale=(1, 0.66, 0.3))   # hidden filler under the fruit
    # back: grapes, red grapes, bananas
    def grapes(cx, cy, cz, colr, n=11, r=0.019):
        for k in range(n):
            lvl = 0 if k < 5 else (1 if k < 9 else 2); a = k * 2.4
            rr = (0.034, 0.024, 0.01)[lvl]
            ball(kb, (cx + math.cos(a) * rr, cy + math.sin(a) * rr * 0.8, cz + 0.035 - lvl * 0.028 + rng.uniform(-0.004, 0.004)),
                 r, 'M_Ceramic', shade(colr, rng.uniform(-0.07, 0.07)), segs=8, rings=5)
        kb.rod((cx, cy, cz + 0.05), (cx + 0.01, cy, cz + 0.085), 0.004, 'M_Wood', wood('#6E4527'), n=5)
    grapes(-0.11, -0.04, 0.215, col('#B6CD52'))
    grapes(0.0, -0.06, 0.235, col('#9B2B3A'))
    leaf(kb, (-0.005, -0.06, 0.29), (-1, 0.2, 0.3), 0.05, 0.03, col('#86A944'))
    leaf(kb, (0.0, -0.06, 0.29), (0.6, 0.2, 0.5), 0.045, 0.028, col('#86A944'))
    ban = col('#F2CB3A')
    for k in range(3):
        x0 = 0.1 + k * 0.032
        pts = [(x0 - 0.03, -0.04 + k * 0.012, 0.13), (x0 - 0.012, -0.035 + k * 0.012, 0.2), (x0 + 0.005, -0.04 + k * 0.012, 0.26), (0.13, -0.05, 0.3)]
        taper_tube(kb, pts, 0.016, 0.018, 'M_Ceramic', shade(ban, -0.02 * k), sides=8)
    kb.rcyl((0.13, -0.05, 0.29), 0.018, 0.03, 'M_Wood', wood('#7A4A28'), n=8)
    # middle: pear, red apple, orange, peach
    pear = col('#E8C33D')
    lathe(kb, [(0, 0), (0.002, 0.03), (0.02, 0.045), (0.045, 0.042), (0.07, 0.028), (0.09, 0.02), (0.1, 0.012), (0.106, 0)],
          'M_Ceramic', pear, segs=14, c=(-0.165, 0.0, 0.11), colfn=lambda co, n: shade(pear, 0.1 * n[2] - 0.04))
    kb.rod((-0.165, 0, 0.21), (-0.16, 0, 0.235), 0.004, 'M_Wood', wood('#6E4527'), n=5)
    leaf(kb, (-0.165, 0, 0.225), (-1, 0.3, 0.3), 0.045, 0.026, col('#7FA63E'))
    apple(kb, (-0.06, -0.01, 0.17), 0.058, col('#D7332B'), rng)
    orng = col('#F28A1E')
    ball(kb, (0.075, 0.0, 0.16), 0.05, 'M_Ceramic', orng, segs=14, rings=8, scale=(1, 1, 0.94), colfn=lambda co, n: shade(orng, 0.1 * n[2] - 0.03))
    leaf(kb, (0.075, 0.0, 0.208), (1, 0.2, 0.25), 0.045, 0.025, col('#7FA63E'))
    pch = col('#F6A36B'); blush = col('#E2574A')
    ball(kb, (0.17, 0.03, 0.14), 0.048, 'M_Ceramic', pch, segs=14, rings=8,
         colfn=lambda co, n: mix(pch, blush, 0.3 + 0.6 * n[0]))
    leaf(kb, (0.19, 0.04, 0.18), (1, 0.4, 0.4), 0.04, 0.024, col('#7FA63E'))
    # front: green apple, strawberries, raspberries, blueberry dish
    apple(kb, (0.0, 0.06, 0.15), 0.05, col('#8DC03C'), rng, leafy=False)
    for (x, y, z) in ((-0.12, 0.07, 0.135), (-0.065, 0.085, 0.13)):
        lathe(kb, [(0, 0), (0.01, 0.014), (0.025, 0.022), (0.04, 0.024), (0.048, 0.016), (0.05, 0)], 'M_Ceramic', col('#D8302C'),
              segs=10, c=(x, y, z))
        for k in range(5):
            a = 2 * math.pi * k / 5
            kb.sphere((x + math.cos(a) * 0.013, y + math.sin(a) * 0.013, z + 0.05), 0.008, 'M_LeafBlob', col('#4E9A30'), subdiv=0, scale=(1.4, 1.4, 0.4))
    for (x, y) in ((-0.025, 0.11), (0.0, 0.115)):
        kb.sphere((x, y, 0.135), 0.022, 'M_Ceramic', col('#D8304C'), subdiv=1, jitter=0.12, rng=rng)
    vessel(kb, [(0, 0), (0, 0.035), (0.025, 0.05), (0.03, 0.052)], 0.005, 'M_Wood', wood('#9B5B2E'), segs=12, c=(0.08, 0.075, 0.115))
    for k in range(7):
        a = k * 2.4; rr = 0.0 if k == 0 else 0.03
        ball(kb, (0.08 + math.cos(a) * rr, 0.075 + math.sin(a) * rr * 0.8, 0.152 + (0.012 if k == 0 else 0)), 0.016, 'M_Ceramic', col('#3E4A8C'), segs=8, rings=5)
    mirror_x(kb)
    return {}


def jar_fill(kb, x, y, r, h, colr, rng, bits=None, nbits=10, bit_r=0.012, mat='M_Paint'):
    """What is inside a pantry jar: a soft cylinder of the food, with some bumps (beans, pasta, nuts) on its surface."""
    kb.rcyl((x, y, 0.006), r, h, mat, colr, n=12)
    kb.sphere((x, y, 0.006 + h), r * 0.98, mat, colr, subdiv=1, scale=(1, 1, 0.22))
    for k in range(nbits if bits else 0):
        a = rng.uniform(-0.6 * math.pi, 1.6 * math.pi)
        z = rng.uniform(0.02, h)
        c = rng.choice(bits)
        kb.sphere((x + math.cos(a) * r, y + math.sin(a) * r, z), bit_r * rng.uniform(0.8, 1.2), mat, c, subdiv=0,
                  scale=(1, 1, 0.75))


@item('dept_kit_pantry_jars')
def pantry_jars(kb):
    """Frascos de cocina con pastas y cereales.png: seven clear canisters with round wooden lids and ball knobs, filled
    with flour, spaghetti, red beans, fusilli, farfalle, granola and oats."""
    rng = random.Random(11)
    lid = wood('#C98F55')
    jars = [  # x, y, r, h, fill colour, fill height, bits
        (-0.13, -0.075, 0.062, 0.22, '#F2EADF', 0.15, None),
        (0.0, -0.085, 0.074, 0.29, '#F3C233', 0.2, None),
        (0.14, -0.07, 0.062, 0.21, '#7C2A22', 0.19, ['#8E3328', '#6E2219']),
        (-0.2, 0.065, 0.066, 0.155, '#F4C33E', 0.135, ['#F7CE52', '#E8B22C']),
        (-0.065, 0.1, 0.06, 0.11, '#EADCB8', 0.09, ['#F1E2C0', '#9BB25A', '#E98A3C']),
        (0.07, 0.075, 0.066, 0.16, '#D5A060', 0.14, ['#8A5532', '#E3B878', '#7A4428']),
        (0.2, 0.045, 0.064, 0.18, '#E7BE73', 0.16, ['#EFCB86', '#D9A85C']),
    ]
    for (x, y, r, h, fc, fh, bits) in jars:
        jar_fill(kb, x, y, r - 0.007, fh, col(fc), rng, [col(b) for b in bits] if bits else None, nbits=16)
        glass_jar(kb, x, y, r, h)
        jar_lid(kb, x, y, h - 0.004, r, lid, knob_r=0.02)
    # spaghetti sticking up out of its fill
    for k in range(14):
        a = 2 * math.pi * k / 14; rr = 0.04 * (k % 3) / 2 + 0.01
        x0, y0 = math.cos(a) * rr, -0.085 + math.sin(a) * rr
        kb.rod((x0, y0, 0.18), (x0 * 1.25, y0 + (y0 + 0.085) * 0.25, 0.265), 0.0035, 'M_Paint', col('#F6C93A'), n=4)
    mirror_x(kb)
    return {}


@item('dept_kit_utensil_triptych')
def utensil_triptych(kb):
    """Triptico de utensilios, cafe y vino.png: three dark-framed cream relief plaques - cutlery, a steaming cup of
    coffee, a wine bottle with a glass - hung side by side."""
    w, h, gap, zc = 0.29, 0.47, 0.03, 1.48
    frame = col('#4B3B31'); depth = 0.034; b = 0.026
    for k, tex in enumerate(('cutlery', 'coffee', 'wine')):
        cx = (k - 1) * (w + gap)
        x0, x1, z0, z1 = cx - w / 2, cx + w / 2, zc - h / 2, zc + h / 2
        kb.rbox((cx, 0.008, zc), (w - 0.01, 0.016, h - 0.01), 'M_Paint', shade(frame, -0.1), r=0.006, segs=1)
        frame4(kb, x0, x1, z0, z1, x0 + b, x1 - b, z0 + b, z1 - b, 0.0, depth, 'M_Paint', frame, r=0.011)
        kb.rbox((cx, 0.02, zc), (w - 2 * b + 0.01, 0.01, h - 2 * b + 0.01), 'M_Paint', col('#F2E2C8'), r=0.004, segs=1)
        picture(kb, x0 + b + 0.004, x1 - b - 0.004, z0 + b + 0.004, z1 - b - 0.004, 0.0255, 'T_DeptItem_kit_a_trip_' + tex)
    mirror_x(kb)
    return {}


# ================================================================== lighting
@item('dept_kit_lemon_counter_light')
def lemon_counter_light(kb):
    """Bodegon acogedor de cocina con limones.png: the counter still life under a warm LED bar - a cream pitcher with a
    blue-grey leaf sprig and a green plant, a striped bowl of lemons, a wooden paddle board and a round board leaning
    back, two cream canisters with wooden lids, a glass cruet of olive oil and a little potted plant - on a cream slab,
    the under-cabinet light as a glowing bar on two slim sage posts behind."""
    rng = random.Random(5)
    cream = col('#F4EAD7'); zb = 0.022
    kb.rbox((0, 0, zb / 2), (0.96, 0.3, zb), 'M_Stone', through('M_Stone', '#EDE0CA'), r=0.008, segs=2)
    # light bar on posts
    sage = col('#8A9A74')
    for sx in (-1, 1):
        kb.rcyl((sx * 0.44, -0.125, zb), 0.03, 0.012, 'M_Paint', sage, n=12)
        kb.rcyl((sx * 0.44, -0.125, zb), 0.008, 0.38, 'M_Paint', sage, n=8)
    kb.rbox((0, -0.11, zb + 0.395), (0.93, 0.065, 0.032), 'M_Paint', sage, r=0.012, segs=2)
    kb.rbox((0, -0.105, zb + 0.376), (0.86, 0.03, 0.01), 'M_LampGlow', col('#FFE2A0'), r=0.004, segs=1)
    for x in (-0.12, -0.06, 0.32, 0.38):
        kb.sphere((x, -0.076, zb + 0.395), 0.012, 'M_Metal', GOLD, subdiv=1, scale=(1, 0.6, 1))
    # cutting boards leaning back
    bd = wood('#B06A35')
    with kb.at(T((-0.2, -0.085, zb)) @ Rx(-0.12)):
        kb.rbox((0, 0, 0.12), (0.15, 0.018, 0.24), 'M_Wood', bd, r=0.02, segs=2)
        kb.rbox((0, 0, 0.26), (0.055, 0.018, 0.06), 'M_Wood', bd, r=0.02, segs=2)
        kb.rcyl((0, 0.0, 0.268), 0.011, 0.002, 'M_Paint', DARK, n=10, axis='y')
        kb.rcyl((0, -0.011, 0.268), 0.011, 0.002, 'M_Paint', DARK, n=10, axis='y')
    rbd = wood('#D49A5C')
    with kb.at(T((-0.12, -0.05, zb)) @ Rx(-0.15) @ S(1, 1, 1.12)):
        kb.rcyl((0, 0, 0.078), 0.078, 0.018, 'M_Wood', rbd, n=20, axis='y')
    # pitcher with leaf sprig and a plant
    px, py = -0.385, 0.03
    vessel(kb, [(0, 0), (0, 0.05), (0.005, 0.058), (0.04, 0.066), (0.1, 0.062), (0.125, 0.052), (0.14, 0.055)], 0.006, 'M_Ceramic', cream,
           segs=16, c=(px, py, zb))
    kb.sphere((px + 0.05, py, zb + 0.135), 0.014, 'M_Ceramic', cream, subdiv=1, scale=(1.4, 1.0, 0.5))
    tube(kb, [(px - 0.05, py, zb + 0.115), (px - 0.09, py, zb + 0.11), (px - 0.095, py, zb + 0.06), (px - 0.058, py, zb + 0.035)], 0.009, 'M_Ceramic', cream, sides=6)
    bl = col('#8FA6AA')
    kb.rod((px - 0.02, py + 0.064, zb + 0.03), (px + 0.025, py + 0.062, zb + 0.105), 0.0025, 'M_Paint', bl, n=4)
    for k in range(5):
        t = 0.15 + k * 0.17; s = 1 if k % 2 else -1
        bx, bz = px - 0.02 + 0.045 * t, zb + 0.03 + 0.075 * t
        kb.sphere((bx + s * 0.012, py + 0.064, bz), 0.012, 'M_Paint', bl, subdiv=1, scale=(1.2, 0.2, 0.55))
    kb.sphere((px, py, zb + 0.14), 0.055, 'M_LeafBlob', shade(LEAF_D, -0.1), subdiv=1, scale=(1, 1, 0.45))
    round_leaf_plant(kb, (px, py, zb + 0.12), rng, 22, 0.1, 0.16, 0.024, col('#86B83C'))
    # striped bowl of lemons
    bx, by = -0.235, 0.06
    vessel(kb, [(0, 0), (0, 0.04), (0.004, 0.048), (0.03, 0.07), (0.055, 0.078), (0.06, 0.078)], 0.006, 'M_Ceramic', cream, segs=18,
           c=(bx, by, zb), colfn=lambda co, n: col('#7E9AB0') if 0.034 + zb < co[2] < 0.044 + zb and n[2] < 0.6 else cream)
    lem = col('#F4D02E')
    for (dx, dy, dz) in ((-0.03, 0.0, 0.07), (0.025, 0.01, 0.075), (0.0, -0.025, 0.08)):
        ball(kb, (bx + dx, by + dy, zb + dz), 0.034, 'M_Ceramic', lem, segs=12, rings=7, scale=(1.18, 0.95, 0.92))
    for d in ((1, 0.2, 0.3), (0.8, 0.6, 0.2)):
        leaf(kb, (bx + 0.04, by, zb + 0.1), d, 0.05, 0.028, col('#6EA236'))
    # canisters
    for (x, r, h, lr) in ((0.13, 0.058, 0.13, 0.025), (0.235, 0.045, 0.09, 0.02)):
        lathe(kb, [(0, 0), (0, r - 0.006), (0.006, r), (h - 0.008, r), (h, r - 0.004), (h, 0)], 'M_Ceramic', cream, segs=16, c=(x, -0.02, zb))
        jar_lid(kb, x, -0.02, zb + h - 0.002, r * 0.96, wood('#C98F55'), knob_r=lr * 0.75)
        for s in (-1, 1):
            leaf(kb, (x, -0.02 + r + 0.001, zb + h * 0.32), (s * 0.6, 0.0, 1), h * 0.32, h * 0.16, shade(cream, -0.06), mat='M_Ceramic', curl=0.0, up=(0, 1, 0))
        kb.rod((x, -0.02 + r + 0.002, zb + h * 0.25), (x, -0.02 + r + 0.002, zb + h * 0.62), 0.0025, 'M_Ceramic', shade(cream, -0.06), n=4)
    # olive oil cruet
    ox, oy = 0.315, 0.0
    kb.rcyl((ox, oy, zb + 0.003), 0.03, 0.09, 'M_Ceramic', col('#C9B238'), n=14)
    if not NOGLASS:
        lathe(kb, [(0, 0), (0, 0.033), (0.11, 0.033), (0.14, 0.016), (0.165, 0.012), (0.17, 0)], GLASS, W4, segs=14, c=(ox, oy, zb))
        tube(kb, [(ox + 0.012, oy, zb + 0.15), (ox + 0.045, oy, zb + 0.14), (ox + 0.048, oy, zb + 0.09), (ox + 0.03, oy, zb + 0.06)], 0.005, GLASS, W4, sides=6)
    kb.rcyl((ox, oy, zb + 0.16), 0.014, 0.03, 'M_Wood', wood('#C58A50'), n=10)
    # small potted plant
    qx, qy = 0.41, -0.03
    lathe(kb, [(0, 0), (0, 0.034), (0.06, 0.042), (0.07, 0.043), (0.07, 0)], 'M_Ceramic', cream, segs=14, c=(qx, qy, zb))
    kb.sphere((qx, qy, zb + 0.08), 0.04, 'M_LeafBlob', shade(LEAF_D, -0.05), subdiv=1, scale=(1, 1, 0.5))
    round_leaf_plant(kb, (qx, qy, zb + 0.065), rng, 14, 0.065, 0.1, 0.018, col('#86B83C'))
    mirror_x(kb)
    return {}


@item('dept_kit_four_globe_pendant')
def four_globe_pendant(kb):
    """Lampara colgante de cuatro globos.png: an industrial bronze pipe bar hung on two chains from round canopies,
    four socket collars holding clear glass globes with warm filament bulbs."""
    br = hexc('#6A4C37'); brl = shade(br, 0.1)
    m = 'M_Metal'
    bar_z = -0.44
    for sx in (-1, 1):
        x = sx * 0.205
        lathe(kb, [(-0.04, 0), (-0.04, 0.05), (-0.032, 0.066), (-0.012, 0.072), (0, 0.072), (0, 0)], m, br, segs=18, c=(x, 0, 0))
        kb.rcyl((x, 0, -0.06), 0.012, 0.022, m, br, n=10)
        z = -0.062; k = 0
        while z - 0.042 > bar_z + 0.04:
            plane = 'xz' if k % 2 == 0 else 'yz'
            ring(kb, (x, 0, z - 0.021), (0.011, 0.021), 0.0045, m, br, n=8, plane=plane, sides=5)
            z -= 0.034; k += 1
        kb.rod((x, 0, z - 0.004), (x, 0, bar_z), 0.008, m, br, n=8)
        kb.rcyl((x, 0, bar_z + 0.012), 0.022, 0.025, m, brl, n=12)
    kb.rod((-0.44, 0, bar_z), (0.44, 0, bar_z), 0.021, m, br, n=12)
    gl_hi = col('#FFD27A')
    for x in (-0.44, -0.147, 0.147, 0.44):
        kb.rcyl((x, 0, bar_z - 0.035), 0.03, 0.07, m, brl, n=14)
        kb.sphere((x, 0, bar_z + 0.035), 0.03, m, brl, subdiv=1, scale=(1, 1, 0.3))
        lathe(kb, [(bar_z - 0.09, 0.0), (bar_z - 0.09, 0.03), (bar_z - 0.075, 0.034), (bar_z - 0.06, 0.03), (bar_z - 0.035, 0.03)], m, br, segs=14, c=(x, 0, 0))
        lathe(kb, [(bar_z - 0.1, 0.0), (bar_z - 0.1, 0.064), (bar_z - 0.088, 0.066), (bar_z - 0.082, 0.04), (bar_z - 0.082, 0.0)], m, brl, segs=18, c=(x, 0, 0))
        kb.rcyl((x, 0, bar_z - 0.145), 0.024, 0.05, m, br, n=12)
        # filament bulb
        lathe(kb, [(bar_z - 0.235, 0), (bar_z - 0.232, 0.025), (bar_z - 0.215, 0.042), (bar_z - 0.19, 0.044), (bar_z - 0.165, 0.028),
                   (bar_z - 0.148, 0.018), (bar_z - 0.145, 0)], 'M_LampGlow', gl_hi, segs=12, c=(x, 0, 0))
        # globe
        if not NOGLASS:
            gc = bar_z - 0.2; R = 0.12
            prof = []
            for k in range(9):
                a = math.radians(-58 + (58 + 62) * k / 8)
                prof.append((gc + R * math.sin(a), R * math.cos(a)))
            lathe(kb, prof, GLASS, W4, segs=20, c=(x, 0, 0))
            ring(kb, (x, 0, gc + R * math.sin(math.radians(-58))), R * math.cos(math.radians(-58)), 0.005, GLASS, W4, n=20, sides=5)
    return {}


@item('dept_kit_cozy_lamp_corner')
def cozy_lamp_corner(kb):
    """Rincon acogedor de cocina iluminado.png: a dark walnut oval tray holding a dimpled cream ceramic lamp with a gold
    neck and a pleated scalloped shade, two wooden pepper mills with gold finials and a green olive-oil bottle with a
    steel pourer; a wicker basket of glossy leaves and white berries beside it."""
    rng = random.Random(9)
    tw = wood('#6B3F25')
    tx, ty = 0.08, 0.02
    with kb.at(T((tx, ty, 0)) @ S(1, 0.6, 1)):
        vessel(kb, [(0, 0), (0, 0.2), (0.004, 0.212), (0.026, 0.22), (0.032, 0.218)], 0.014, 'M_Wood', tw, segs=28)
    for sx in (-1, 1):
        kb.rbox((tx + sx * 0.228, ty, 0.024), (0.04, 0.08, 0.016), 'M_Wood', tw, r=0.008, segs=2)
    zt = 0.014
    # lamp
    lx, ly = 0.165, 0.03
    cr = col('#F3E8D2')
    ball(kb, (lx, ly, zt + 0.078), 0.08, 'M_Ceramic', cr, segs=18, rings=12)
    for k in range(26):
        z = rng.uniform(-0.6, 0.75); a = k * 2.399
        rr = math.sqrt(1 - z * z)
        p = (lx + math.cos(a) * rr * 0.073, ly + math.sin(a) * rr * 0.073, zt + 0.078 + z * 0.073)
        kb.sphere(p, 0.011, 'M_Ceramic', shade(cr, -0.14), subdiv=1)
    kb.rcyl((lx, ly, zt + 0.15), 0.028, 0.012, 'M_Metal', GOLD, n=14)
    kb.rcyl((lx, ly, zt + 0.16), 0.012, 0.035, 'M_Metal', GOLD, n=10)
    kb.rcyl((lx, ly, zt + 0.19), 0.022, 0.006, 'M_Metal', GOLD, n=12)
    bulb(kb, (lx, ly, zt + 0.215), 0.03)
    pleated_shade(kb, (lx, ly, 0), zt + 0.2, zt + 0.335, 0.122, 0.055, 22, col('#FBF4E8'), thick=0.004, scallop=0.006, depth=0.025)
    kb.rcyl((lx, ly, zt + 0.33), 0.053, 0.006, 'M_Lampshade', col('#F8EFE0'), n=20)
    kb.rcyl((lx, ly, zt + 0.335), 0.006, 0.01, 'M_Metal', GOLD, n=8)
    ball(kb, (lx, ly, zt + 0.353), 0.013, 'M_Metal', GOLD, segs=10, rings=6)
    # pepper mills
    mw = wood('#A6612F')
    for (mx, my, h) in ((-0.045, 0.03, 0.15), (0.012, 0.045, 0.14)):
        lathe(kb, [(0, 0), (0, 0.03), (0.006, 0.033), (0.02, 0.033), (0.026, 0.026), (0.05, 0.02), (0.07, 0.026), (0.08, 0.03),
                   (0.088, 0.03), (0.092, 0.027), (h * 0.83, 0.025), (h * 0.9, 0.019), (h * 0.94, 0.008), (h * 0.95, 0)],
              'M_Wood', mw, segs=14, c=(mx, my, zt))
        ball(kb, (mx, my, zt + h * 0.95 + 0.008), 0.011, 'M_Metal', GOLD, segs=10, rings=6)
    # oil bottle behind
    bx, by = -0.01, -0.06
    lathe(kb, [(0, 0), (0, 0.034), (0.004, 0.038), (0.12, 0.038), (0.15, 0.03), (0.18, 0.017), (0.2, 0.016), (0.205, 0.0)],
          'M_Ceramic', col('#4D5C24'), segs=16, c=(bx, by, zt), colfn=lambda co, n: shade(col('#4D5C24'), 0.15 * max(0, n[0] + n[1])))
    kb.rcyl((bx, by, zt + 0.195), 0.019, 0.03, 'M_Metal', STEEL_D, n=12)
    tube(kb, [(bx, by, zt + 0.22), (bx, by, zt + 0.26), (bx + 0.008, by, zt + 0.272), (bx + 0.02, by, zt + 0.268)], 0.0045, 'M_Metal', STEEL_D, sides=6)
    # basket plant
    kx, ky = -0.22, -0.035
    vessel(kb, [(0, 0), (0, 0.068), (0.01, 0.072), (0.125, 0.085)], 0.008, 'M_Wicker', through('M_Wicker', '#D3A65C'), segs=18, c=(kx, ky, 0))
    for z, r in ((0.012, 0.072), (0.123, 0.085)):
        ring(kb, (kx, ky, z), r, 0.008, 'M_Wicker', through('M_Wicker', '#C99550'), n=18, sides=5)
    kb.sphere((kx, ky, 0.13), 0.075, 'M_LeafBlob', shade(LEAF_D, -0.1), subdiv=1, scale=(1, 1, 0.45))
    for k in range(16):
        a = 2 * math.pi * k / 16 + rng.uniform(-0.2, 0.2)
        d = (math.cos(a), math.sin(a), 0.35 + 0.4 * (k % 3) / 2)
        leaf(kb, (kx + math.cos(a) * 0.02, ky + math.sin(a) * 0.02, 0.13), d, rng.uniform(0.085, 0.11), 0.05, shade(col('#3F9A2E'), rng.uniform(-0.08, 0.1)), curl=0.3)
    for k in range(16):
        a = rng.uniform(0, 2 * math.pi); rr = rng.uniform(0.0, 0.06)
        kb.sphere((kx + math.cos(a) * rr, ky + math.sin(a) * rr, 0.17 + rng.uniform(0, 0.06)), 0.011, 'M_Ceramic', col('#EEEBD2'), subdiv=1)
    mirror_x(kb)
    return {}


# ================================================================== storage
def bowl_stack(kb, x, y, z, r, n, colr, h=0.026):
    for k in range(n):
        vessel(kb, [(0, 0), (0, r * 0.55), (h * 0.5, r * 0.85), (h, r)], 0.004, 'M_Ceramic', colr, segs=8, c=(x, y, z + k * h * 0.55))


def plate_stack(kb, x, y, z, r, n, colr):
    for k in range(n):
        kb.rcyl((x, y, z + k * 0.009), r, 0.008, 'M_Ceramic', shade(colr, -0.03 if k % 2 else 0), n=12, r2=r * 1.03)


def mug(kb, x, y, z, r, h, colr):
    vessel(kb, [(0, 0), (0, r), (h, r)], 0.004, 'M_Ceramic', colr, segs=8, c=(x, y, z))
    tube(kb, [(x + r, y, z + h * 0.78), (x + r + h * 0.3, y, z + h * 0.72), (x + r + h * 0.3, y, z + h * 0.3), (x + r, y, z + h * 0.25)],
         h * 0.07, 'M_Ceramic', colr, sides=5)


def pitcher(kb, x, y, z, h, colr):
    vessel(kb, [(0, 0), (0, h * 0.3), (h * 0.06, h * 0.36), (h * 0.45, h * 0.38), (h * 0.8, h * 0.26), (h, h * 0.3)], 0.004, 'M_Ceramic', colr,
           segs=8, c=(x, y, z))
    tube(kb, [(x - h * 0.27, y, z + h * 0.85), (x - h * 0.5, y, z + h * 0.8), (x - h * 0.5, y, z + h * 0.35), (x - h * 0.33, y, z + h * 0.2)],
         h * 0.06, 'M_Ceramic', colr, sides=5)
    kb.sphere((x + h * 0.3, y, z + h * 0.97), h * 0.08, 'M_Ceramic', colr, subdiv=1, scale=(1.3, 0.8, 0.4))


def jar_small(kb, x, y, z, r, h, fill, rng, bits=None):
    kb.rcyl((x, y, z + 0.004), r - 0.004, h * 0.7, 'M_Paint', fill, n=10)
    for k in range(5 if bits else 0):
        a = rng.uniform(-0.5 * math.pi, 1.5 * math.pi)
        kb.sphere((x + math.cos(a) * (r - 0.004), y + math.sin(a) * (r - 0.004), z + rng.uniform(0.01, h * 0.7)), 0.008, 'M_Paint', rng.choice(bits), subdiv=0)
    if not NOGLASS:
        kb.rcyl((x, y, z), r, h - 0.012, GLASS, W4, n=12)
    kb.rcyl((x, y, z + h - 0.014), r * 1.03, 0.016, 'M_Wood', wood('#C98F55'), n=12)


@item('dept_kit_glass_hutch')
def glass_hutch(kb):
    """Individual kitchen cabinet.png: a cream kitchen hutch - a base with a drawer row, four panel doors and yellow
    knobs under a honey wood counter (flour jar, bowls, lemons, a canister, a spoon crock); above it a three-door glass
    cabinet with honey shelves of bowls, plates, mugs, pitchers, jars, glasses and a bread basket, a crown moulding and
    a basket of white hydrangeas, a pewter jug, a bottle and two canisters on top."""
    rng = random.Random(4)
    W, D, Du = 1.12, 0.5, 0.34
    cream = col('#F2E4C6'); cr_d = shade(cream, -0.06); knobc = col('#F0B21E')
    honey = wood('#C9813A'); shelf = wood('#C98C4C')
    yf = D / 2
    # plinth with bracket feet
    kb.rbox((0, 0, 0.065), (W, D, 0.07), 'M_Paint', cr_d, r=0.015)
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.07), 0, 0.03), (0.14, D, 0.06), 'M_Paint', cr_d, r=0.012)
        kb.rbox((0, 0, 0.03), (0.2, D - 0.02, 0.06), 'M_Paint', shade(cr_d, -0.05), r=0.012)
    kb.rbox((0, 0, 0.1), (W + 0.015, D + 0.015, 0.02), 'M_Paint', cream, r=0.008, segs=1)
    # lower carcass + fronts
    kb.rbox((0, -0.01, 0.47), (W - 0.03, D - 0.02, 0.72), 'M_Paint', cream, r=0.015)
    fy = yf - 0.02
    for sx in (-1, 1):
        panel_door(kb, sx * 0.402, fy, 0.14, 0.235, 0.66, cream, inset=0.035)
        ball(kb, (sx * 0.315, fy + 0.03, 0.47), 0.021, 'M_Paint', knobc, segs=8, rings=5)
        for z in (0.2, 0.74):
            kb.rbox((sx * 0.523, fy + 0.006, z), (0.008, 0.012, 0.045), 'M_Metal', BRONZE_D, r=0.003, segs=1)
    for k, (x, w) in enumerate(((-0.162, 0.177), (0.004, 0.13), (0.168, 0.177))):
        panel_door(kb, x, fy, 0.69, w, 0.12, cream, inset=0.022)
        ball(kb, (x, fy + 0.03, 0.75), 0.02, 'M_Paint', knobc, segs=8, rings=5)
    for sx in (-1, 1):
        panel_door(kb, sx * 0.128, fy, 0.14, 0.245, 0.53, cream, inset=0.035)
        ball(kb, (sx * 0.03, fy + 0.03, 0.43), 0.02, 'M_Paint', knobc, segs=8, rings=5)
    # counter
    zc = 0.885
    kb.rbox((0, 0.01, zc - 0.022), (W + 0.04, D + 0.05, 0.044), 'M_Wood', honey, r=0.014, segs=2)
    # upper unit (shallow, against the back)
    yb_u = -D / 2 + 0.005; yf_u = yb_u + Du
    cy = (yb_u + yf_u) / 2
    for sx in (-1, 1):
        kb.rbox((sx * (W / 2 - 0.045), cy, (zc + 1.72) / 2), (0.07, Du, 1.72 - zc), 'M_Paint', cream, r=0.012)
    kb.rbox((0, yb_u + 0.01, (zc + 1.72) / 2), (W - 0.06, 0.02, 1.72 - zc), 'M_Paint', shade(cream, -0.03), r=0.004, segs=1)
    kb.rbox((0, cy, 1.065), (W - 0.06, Du, 0.05), 'M_Paint', cream, r=0.01)                          # glass-case floor
    kb.rbox((0, cy + 0.01, 1.07), (W - 0.02, Du + 0.02, 0.022), 'M_Paint', cr_d, r=0.008, segs=1)
    kb.rbox((0, cy, 1.695), (W - 0.06, Du, 0.05), 'M_Paint', cream, r=0.01)
    # crown
    kb.rbox((0, cy, 1.745), (W - 0.02, Du + 0.01, 0.05), 'M_Paint', cream, r=0.01)
    kb.rbox((0, cy + 0.02, 1.785), (W + 0.07, Du + 0.06, 0.035), 'M_Paint', shade(cream, 0.04), r=0.012, segs=2)
    kb.rbox((0, cy + 0.01, 1.762), (W + 0.03, Du + 0.03, 0.02), 'M_Paint', cr_d, r=0.008, segs=1)
    # interior: warm back, honey shelves
    ib = yb_u + 0.022
    kb.rbox((0, ib + 0.002, 1.39), (W - 0.1, 0.004, 0.6), 'M_Paint', col('#C9A77C'), r=0.001, segs=1)
    for z in (1.09, 1.245, 1.39, 1.535):
        kb.rbox((0, cy, z), (W - 0.1, Du - 0.04, 0.016), 'M_Wood', shelf, r=0.004, segs=1)
    # glass doors
    doors = ((-0.335, 0.305), (0.0, 0.305), (0.335, 0.305))
    dz0, dz1 = 1.095, 1.7; st = 0.038
    for (x, w) in doors:
        frame4(kb, x - w / 2, x + w / 2, dz0, dz1, x - w / 2 + st, x + w / 2 - st, dz0 + st, dz1 - st, yf_u - 0.005, yf_u + 0.018, 'M_Paint', cream, r=0.008, segs=1)
        pane(kb, x - w / 2 + st, x + w / 2 - st, dz0 + st, dz1 - st, yf_u + 0.004)
    for x in (-0.188, -0.152, 0.188):
        ball(kb, (x, yf_u + 0.035, 1.395), 0.021, 'M_Paint', knobc, segs=8, rings=5)
    # contents: (z of shelf top)
    wh = col('#F7F2EA'); iv = col('#EFE4CF')
    s0, s1, s2, s3 = 1.098, 1.253, 1.398, 1.543
    yc = cy - 0.01
    # left column
    pitcher(kb, -0.4, yc, s3, 0.085, wh)
    for k in range(4):
        kb.sphere((-0.4 + rng.uniform(-0.03, 0.03), yc + rng.uniform(-0.02, 0.02), s3 + 0.1 + rng.uniform(0, 0.02)), 0.014, 'M_Paint', col('#FBF6EC'), subdiv=1)
    kb.sphere((-0.4, yc, s3 + 0.085), 0.03, 'M_LeafBlob', LEAF, subdiv=1, scale=(1.2, 1, 0.5))
    bowl_stack(kb, -0.29, yc, s3, 0.045, 3, wh)
    pitcher(kb, -0.4, yc, s2, 0.12, wh)
    mug(kb, -0.3, yc, s2, 0.034, 0.075, wh)
    bowl_stack(kb, -0.41, yc, s1, 0.05, 3, wh); bowl_stack(kb, -0.3, yc, s1, 0.045, 3, wh)
    jar_small(kb, -0.41, yc, s0, 0.04, 0.11, col('#F5F1EA'), rng)
    jar_small(kb, -0.31, yc, s0, 0.04, 0.11, col('#E9CF8E'), rng, [col('#D9B56A')])
    # middle column
    bowl_stack(kb, -0.07, yc, s3, 0.035, 4, wh); bowl_stack(kb, 0.04, yc, s3, 0.065, 3, wh)
    bowl_stack(kb, -0.05, yc, s2, 0.055, 2, iv); mug(kb, 0.05, yc, s2, 0.035, 0.08, wh)
    plate_stack(kb, 0.0, yc, s1, 0.085, 5, wh)
    kb.rcyl((-0.08, yc, s0), 0.04, 0.06, 'M_Ceramic', wh, n=12)
    vessel(kb, [(0, 0), (0, 0.04), (0.03, 0.065), (0.04, 0.07)], 0.004, 'M_Ceramic', wh, segs=14, c=(0.04, yc, s0))
    for (dx, dy, dz) in ((-0.022, 0.0, 0.04), (0.02, 0.01, 0.04), (0.0, -0.015, 0.055)):
        ball(kb, (0.04 + dx, yc + dy, s0 + dz), 0.024, 'M_Ceramic', col('#F4C928'), segs=8, rings=5)
    # right column
    jar_small(kb, 0.29, yc, s3, 0.038, 0.1, col('#F2EDE2'), rng, [col('#F7F3EA')])
    jar_small(kb, 0.39, yc, s3, 0.038, 0.1, col('#C68A4E'), rng, [col('#A86A36')])
    jar_small(kb, 0.29, yc, s2, 0.038, 0.1, col('#9DB255'), rng, [col('#7E9840')])
    jar_small(kb, 0.39, yc, s2, 0.038, 0.1, col('#5A3A2A'), rng, [col('#3E2A20')])
    for x in (0.27, 0.335, 0.4):
        if not NOGLASS:
            vessel(kb, [(0, 0), (0, 0.027), (0.075, 0.03)], 0.003, GLASS, W4, segs=10, c=(x, yc, s1))
        else:
            kb.rcyl((x, yc, s1), 0.028, 0.004, 'M_Paint', col('#BFD6DA'), n=10)
    vessel(kb, [(0, 0), (0, 0.06), (0.05, 0.085)], 0.006, 'M_Wicker', through('M_Wicker', '#C8914E'), segs=14, c=(0.335, yc, s0))
    for k in range(4):
        ball(kb, (0.335 + (k - 1.5) * 0.04, yc + (0.015 if k % 2 else -0.015), s0 + 0.06), 0.03, 'M_Paint', col('#D69A55'), segs=8, rings=5, scale=(1.2, 1, 0.75))
    # counter items
    ci = yf - 0.07
    zc2 = zc
    jar_small(kb, -0.43, ci, zc2, 0.045, 0.11, col('#F4F0E8'), rng)
    vessel(kb, [(0, 0), (0, 0.04), (0.02, 0.06), (0.05, 0.075)], 0.006, 'M_Wood', wood('#B0652E'), segs=16, c=(-0.24, ci, zc2))
    kb.rcyl((-0.24, ci, zc2 + 0.035), 0.064, 0.004, 'M_Paint', col('#F6F0E4'), n=16)
    vessel(kb, [(0, 0), (0, 0.035), (0.02, 0.055), (0.04, 0.068)], 0.006, 'M_Wood', wood('#C27536'), segs=16, c=(0.13, ci, zc2))
    for (dx, dy, dz) in ((-0.025, 0.0, 0.04), (0.02, 0.01, 0.04), (0.0, -0.015, 0.055), (0.03, -0.02, 0.05)):
        ball(kb, (0.13 + dx, ci + dy, zc2 + dz), 0.022, 'M_Ceramic', col('#F4C928'), segs=8, rings=5)
    lathe(kb, [(0, 0), (0, 0.04), (0.09, 0.045), (0.1, 0.035), (0.1, 0)], 'M_Ceramic', iv, segs=14, c=(0.3, ci, zc2))
    jar_lid(kb, 0.3, ci, zc2 + 0.098, 0.038, iv, knob_r=0.014)
    lathe(kb, [(0, 0), (0, 0.042), (0.085, 0.045), (0.085, 0)], 'M_Ceramic', iv, segs=14, c=(0.44, ci, zc2))
    leaf(kb, (0.44, ci + 0.044, zc2 + 0.03), (0, 0, 1), 0.04, 0.02, col('#8FA35C'), mat='M_Paint', curl=0.0, up=(0, 1, 0))
    for k, a in enumerate((-0.35, 0.0, 0.35)):
        top = (0.44 + math.sin(a) * 0.11, ci - 0.01, zc2 + 0.06 + math.cos(a) * 0.11)
        kb.rod((0.44 + math.sin(a) * 0.02, ci, zc2 + 0.05), top, 0.006, 'M_Wood', wood('#C27E44'), n=6)
        kb.sphere(top, 0.022, 'M_Wood', wood('#C27E44'), subdiv=1, scale=(0.8, 0.35, 1.3))
    # top decor (on the crown at z 1.8)
    zt = 1.8; ty = cy + 0.0
    with kb.at(T((-0.3, ty, zt)) @ S(1, 0.55, 1)):
        vessel(kb, [(0, 0), (0, 0.11), (0.02, 0.12), (0.085, 0.14)], 0.008, 'M_Wicker', through('M_Wicker', '#C98C45'), segs=16)
        ring(kb, (0, 0, 0.085), 0.14, 0.01, 'M_Wicker', through('M_Wicker', '#B9803D'), n=16, sides=5)
    for (dx, dz, r) in ((-0.08, 0.13, 0.065), (0.0, 0.16, 0.07), (0.08, 0.13, 0.065), (-0.03, 0.12, 0.055)):
        kb.sphere((-0.3 + dx, ty + 0.01, zt + dz), r, 'M_LeafBlob', col('#F6F0E2'), subdiv=1, jitter=0.1, rng=rng)
    for k in range(7):
        a = math.pi * (k / 6.0)
        leaf(kb, (-0.3 + math.cos(a) * 0.08, ty + 0.02, zt + 0.1), (math.cos(a), 0.4, 0.35 + 0.5 * math.sin(a)), 0.07, 0.04, col('#7EA84A'), curl=0.3)
    pw = hexc('#9EA1A0')
    lathe(kb, [(0, 0), (0, 0.055), (0.01, 0.06), (0.09, 0.058), (0.13, 0.048), (0.15, 0.052), (0.15, 0)], 'M_Metal', pw, segs=14, c=(0.0, ty, zt))
    tube(kb, [(0.05, ty, zt + 0.13), (0.09, ty, zt + 0.12), (0.09, ty, zt + 0.06), (0.055, ty, zt + 0.03)], 0.007, 'M_Metal', pw, sides=6)
    if not NOGLASS:
        lathe(kb, [(0, 0), (0, 0.03), (0.11, 0.03), (0.14, 0.012), (0.17, 0.011), (0.17, 0)], GLASS, W4, segs=12, c=(0.11, ty, zt))
    kb.rcyl((0.11, ty, zt + 0.165), 0.012, 0.025, 'M_Wood', wood('#C98F55'), n=8)
    for x in (0.26, 0.4):
        lathe(kb, [(0, 0), (0, 0.055), (0.09, 0.058), (0.1, 0.05), (0.1, 0)], 'M_Ceramic', iv, segs=14, c=(x, ty, zt))
        jar_lid(kb, x, ty, zt + 0.098, 0.056, wood('#C98F55'), knob_r=0.015)
    mirror_x(kb)
    return dict(surfaceTop=zc, surfaceRect=[-0.54, yf_u + 0.02, 0.54, yf + 0.03])
