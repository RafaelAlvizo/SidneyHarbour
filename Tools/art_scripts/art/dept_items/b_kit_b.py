"""Kitchen items (design folder furnituredesigns/kitchen), modeller kit_b.

The sage base cabinets (single, double, drawer, sink) are one modular set: 0.9 m high, 0.6 m deep (back at y = -0.3,
counter front at y = +0.3), the same recessed plinth, bottom lip, 0.055 m counter top and chunky gold pulls, and their
counter tops span exactly their nominal width so they butt together.  The cream uppers and tall pantry are the
matching cream set (uppers: back at y = 0, bottom at z = 1.45, 0.35 m deep).
"""
import math, random
from dept_items.common import *


# ------------------------------------------------------------------ palette
SAGE = col('#939C5E'); SAGE_D = shade(SAGE, -0.07); SAGE_L = shade(SAGE, 0.05)
TOP_CREAM = col('#F3DFCB')
CAB_CREAM = col('#F7E2CA'); CAB_CREAM_D = shade(CAB_CREAM, -0.05)
CHAMPAGNE = col('#C7B9A6')            # brushed nickel / champagne steel (tap, knob)
KIT_H, KIT_D = 0.90, 0.60


# ------------------------------------------------------------------ local helpers
def ball(kb, c, r, mat, colr, segs=10, rings=6, squash=1.0):
    """A smooth UV ball (cheaper and rounder than a subdiv-1 icosphere)."""
    prof = [(-r * squash * math.cos(math.pi * k / rings), r * math.sin(math.pi * k / rings)) for k in range(rings + 1)]
    prof[0] = (prof[0][0], 0.0); prof[-1] = (prof[-1][0], 0.0)
    lathe(kb, prof, mat, colr, segs=segs, c=c)


def gold_pull(kb, x, y, z, L, vertical=True, r=0.0145, knob=0.0195, off=0.034, colr=GOLD):
    """A chunky round gold bar pull with ball ends on short posts, on a +Y facing front at y."""
    if vertical:
        ends = [(x, y + off, z - L / 2), (x, y + off, z + L / 2)]
    else:
        ends = [(x - L / 2, y + off, z), (x + L / 2, y + off, z)]
    for e in ends:
        kb.rod((e[0], y - 0.004, e[2]), e, r * 0.85, 'M_Metal', colr, n=10)
        kb.rcyl((e[0], y - 0.003, e[2]), r * 1.35, 0.008, 'M_Metal', colr, n=12, axis='y')      # rosette
        ball(kb, e, knob, 'M_Metal', colr, segs=12, rings=6)
    kb.rod(ends[0], ends[1], r, 'M_Metal', colr, n=12)


def soft_panel(kb, x, y, z, w, h, colr, t=0.014, rc=0.035, mat='M_Paint'):
    """A raised panel with rounded corners and a soft rounded edge on a +Y face at y (centre x, z), w x h, raised t."""
    with kb.at(T((x, y, z)) @ Rx(-math.pi / 2)):
        slab(kb, (0, 0), w / 2, h / 2, -0.004, t + 0.004, rc, t * 0.85, mat, colr, n=4, edge=3, bottom_round=False)


def door(kb, x, y, z0, w, h, colr, margin=0.055, t=0.022, r=0.016, mat='M_Paint', panel=True):
    """Slab door / drawer front on the +Y face at y (bottom centre x, z0) with a soft rounded raised panel.
    Returns the y of its front face."""
    kb.rbox((x, y + t / 2, z0 + h / 2), (w, t, h), mat, colr, r=r, segs=2)
    if panel:
        soft_panel(kb, x, y + t - 0.003, z0 + h / 2, w - 2 * margin, h - 2 * margin, shade(colr, 0.015), t=0.013)
    return y + t


def rrect(hx, hy, rc, n=5):
    """Rounded rectangle outline (CCW, seen from +Z) with half sizes hx, hy and corner radius rc."""
    pts = []
    rc = max(0.0, min(rc, hx - 1e-4, hy - 1e-4))
    for cx, cy, a0 in ((hx - rc, hy - rc, 0), (-hx + rc, hy - rc, 90), (-hx + rc, -hy + rc, 180), (hx - rc, -hy + rc, 270)):
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n)
            pts.append((cx + rc * math.cos(a), cy + rc * math.sin(a)))
    return pts


def slab(kb, c, hx, hy, z0, t, rc, re, mat, colr, n=5, edge=3, bottom_round=True, ny=None):
    """A slab with a rounded-rectangle plan (corner radius rc) and rounded top (and bottom) edges of radius re:
    counter tops, island bodies, crowns.  c = (x, y) of the centre, z0 = bottom, t = thickness."""
    re = min(re, t / 2 - 1e-4) if bottom_round else min(re, t - 1e-4)
    if bottom_round:                                  # (z, inset) from the bottom edge up
        prof = [(z0 + re * (1 - math.cos(math.pi / 2 * k / edge)), re * (1 - math.sin(math.pi / 2 * k / edge))) for k in range(edge + 1)]
    else:
        prof = [(z0, 0.0)]
    for k in range(edge + 1):
        a = math.pi / 2 * k / edge
        prof.append((z0 + t - re + re * math.sin(a), re * (1 - math.cos(a))))
    bm = bmesh.new()
    rings = []
    for z, ins in prof:
        outl = rrect(hx - ins, hy - ins, rc - ins, n)
        rings.append([bm.verts.new((c[0] + px, c[1] + py, z)) for px, py in outl])
    m = len(rings[0])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(m):
            bm.faces.new([a[i], a[(i + 1) % m], b[(i + 1) % m], b[i]])
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    put(kb, bm, mat, colr, True)


def bands(kb, prof, colours, c=(0, 0, 0), segs=14, mat='M_Ceramic'):
    """Lathe a profile as separate bands, band i coloured colours(i, (z0, r0), (z1, r1)) - crisp painted stripes."""
    for i in range(len(prof) - 1):
        a, b = prof[i], prof[i + 1]
        if a[1] < 1e-6 and b[1] < 1e-6:
            continue
        lathe(kb, [a, b], mat, colours(i, a, b), segs=segs, c=c)


def base_cabinet(kb, w, top=SAGE_L, body=SAGE, side_panels=False):
    """The shared carcass of the modular sage base units: plinth, body, bottom lip and counter top.
    Returns (front y of the carcass face, z bottom of the door zone, z top of the door zone)."""
    hw = w / 2
    kb.rbox((0, -0.03, 0.055), (w - 0.05, KIT_D - 0.10, 0.11), 'M_Paint', SAGE_D if body is SAGE else shade(body, -0.07), r=0.025, segs=2)
    kb.rbox((0, -0.025, 0.48), (w - 0.03, KIT_D - 0.05, 0.75), 'M_Paint', body, r=0.02, segs=2)       # y -0.3 .. 0.25
    kb.rbox((0, -0.015, 0.13), (w - 0.012, KIT_D - 0.03, 0.05), 'M_Paint', body, r=0.022, segs=3)     # bottom lip
    kb.rbox((0, 0, KIT_H - 0.0275), (w, KIT_D, 0.055), 'M_Paint', top, r=0.024, segs=3)               # counter top
    if side_panels:
        for sx in (-1, 1):
            with kb.at(T((sx * (hw - 0.015), -0.03, 0.49)) @ Rz(-sx * math.pi / 2)):
                soft_panel(kb, 0, 0, 0, KIT_D - 0.18, 0.56, shade(body, 0.015), t=0.012)
    return 0.25, 0.165, KIT_H - 0.065


# ------------------------------------------------------------------ the modular sage base cabinets
@item('dept_kit_double_lower_cabinet')
def double_lower_cabinet(kb):
    """lower cabinet.png: a sage two-door base cabinet, sage top lip, soft raised panels, long round gold pulls."""
    w = 1.0
    fy, z0, z1 = base_cabinet(kb, w, top=SAGE_L)
    dw = (w - 0.07) / 2 - 0.006
    for sx in (-1, 1):
        x = sx * (dw / 2 + 0.006)
        door(kb, x, fy, z0, dw, z1 - z0, SAGE, margin=0.06)
        gold_pull(kb, sx * 0.048, fy + 0.022, z1 - 0.16, 0.18)
    return dict(surfaceTop=KIT_H, surfaceRect=[-w / 2 + 0.02, -0.28, w / 2 - 0.02, 0.28])


@item('dept_kit_single_lower_cabinet')
def single_lower_cabinet(kb):
    """Lower cabinet 2.png: a sage one-door base cabinet with a thick cream top and a vertical gold pull."""
    w = 0.6
    fy, z0, z1 = base_cabinet(kb, w, top=TOP_CREAM)
    dw = w - 0.07
    door(kb, 0, fy, z0, dw, z1 - z0, SAGE, margin=0.065)
    gold_pull(kb, dw / 2 - 0.05, fy + 0.022, z1 - 0.2, 0.15)          # +x = the viewer's left, as in the picture
    return dict(surfaceTop=KIT_H, surfaceRect=[-w / 2 + 0.02, -0.28, w / 2 - 0.02, 0.28])


@item('dept_kit_drawer_cabinet')
def drawer_cabinet(kb):
    """lower cabinet 3.png: a sage base cabinet with three panelled drawers and horizontal gold bar pulls."""
    w = 0.8
    fy, z0, z1 = base_cabinet(kb, w, top=SAGE_L)
    dw = w - 0.07
    gap = 0.012
    dh = (z1 - z0 - 2 * gap) / 3
    for i in range(3):
        zb = z0 + i * (dh + gap)
        door(kb, 0, fy, zb, dw, dh, SAGE, margin=0.05)
        gold_pull(kb, 0, fy + 0.022, zb + dh * 0.53, 0.19, vertical=False)
    return dict(surfaceTop=KIT_H, surfaceRect=[-w / 2 + 0.02, -0.28, w / 2 - 0.02, 0.28])


@item('dept_kit_sink_cabinet')
def sink_cabinet(kb):
    """Sink cabinet.png: sage base with a cream farmhouse apron sink, three drawers on the viewer's left (+x), two
    doors under the sink, a panelled stile on the viewer's right, cream counter and a champagne gooseneck tap."""
    w = 1.2; hw = w / 2
    sink_x0, sink_x1 = -0.37, 0.19
    sz0, sz1 = 0.56, 0.905                       # sink bottom / rim
    # carcass: full width below the sink, two side blocks beside it (the basin is hollow)
    kb.rbox((0, -0.03, 0.055), (w - 0.05, KIT_D - 0.10, 0.11), 'M_Paint', SAGE_D, r=0.025, segs=2)
    kb.rbox((0, -0.025, (0.105 + sz0) / 2), (w - 0.03, KIT_D - 0.05, sz0 - 0.105), 'M_Paint', SAGE, r=0.02, segs=2)
    for (a, b) in ((-hw + 0.015, sink_x0 + 0.01), (sink_x1 - 0.01, hw - 0.015)):
        kb.rbox(((a + b) / 2, -0.025, (sz0 - 0.02 + 0.855) / 2), (b - a, KIT_D - 0.05, 0.855 - sz0 + 0.02), 'M_Paint', SAGE, r=0.02, segs=2)
    kb.rbox((0, -0.015, 0.13), (w - 0.012, KIT_D - 0.03, 0.05), 'M_Paint', SAGE, r=0.022, segs=3)
    for sx in (-1, 1):
        with kb.at(T((sx * (hw - 0.015), -0.03, 0.49)) @ Rz(-sx * math.pi / 2)):
            soft_panel(kb, 0, 0, 0, KIT_D - 0.18, 0.56, shade(SAGE, 0.015), t=0.012)
    zt = KIT_H - 0.055
    kb.rbox(((-hw + sink_x0) / 2, 0, zt + 0.0275), (sink_x0 + hw + 0.02, KIT_D, 0.055), 'M_Paint', TOP_CREAM, r=0.024, segs=3)
    kb.rbox(((hw + sink_x1) / 2, 0, zt + 0.0275), (hw - sink_x1 + 0.02, KIT_D, 0.055), 'M_Paint', TOP_CREAM, r=0.024, segs=3)
    kb.rbox(((sink_x0 + sink_x1) / 2, -0.26, zt + 0.0275), (sink_x1 - sink_x0 + 0.02, 0.08, 0.055), 'M_Paint', TOP_CREAM, r=0.02, segs=2)
    fy = 0.25
    # drawer column (viewer's left)
    dx0, dx1 = sink_x1 + 0.02, hw - 0.035
    dcx, dw = (dx0 + dx1) / 2, dx1 - dx0
    z0, z1, gap = 0.165, KIT_H - 0.065, 0.012
    dh = (z1 - z0 - 2 * gap) / 3
    for i in range(3):
        zb = z0 + i * (dh + gap)
        door(kb, dcx, fy, zb, dw, dh, SAGE, margin=0.04)
        gold_pull(kb, dcx, fy + 0.022, zb + dh * 0.5, 0.15, vertical=False, r=0.013, knob=0.017)
    # farmhouse apron sink (hollow basin you can see into)
    sk = col('#F4E3C8'); sk_in = col('#EAD3B4')
    scx, sw = (sink_x0 + sink_x1) / 2, sink_x1 - sink_x0
    sy0, sy1 = -0.22, 0.315
    wall = 0.035
    kb.rbox((scx, sy1 - wall / 2, (sz0 + sz1) / 2), (sw, wall, sz1 - sz0), 'M_Ceramic', sk, r=0.02, segs=3)          # apron
    kb.rbox((scx, sy0 + wall / 2, (sz0 + sz1) / 2 + 0.01), (sw, wall, sz1 - sz0 - 0.02), 'M_Ceramic', sk, r=0.012, segs=2)  # back
    for sx in (-1, 1):
        kb.rbox((scx + sx * (sw / 2 - wall / 2), (sy0 + sy1) / 2, (sz0 + sz1) / 2), (wall, sy1 - sy0, sz1 - sz0), 'M_Ceramic', sk, r=0.012, segs=2)
    kb.rbox((scx, (sy0 + sy1) / 2, sz0 + 0.03), (sw - 0.02, sy1 - sy0 - 0.02, 0.06), 'M_Ceramic', sk_in, r=0.015, segs=2)  # basin floor
    kb.rcyl((scx, (sy0 + sy1) / 2 - 0.02, sz0 + 0.06), 0.022, 0.004, 'M_Metal', CHAMPAGNE, n=12)                       # drain
    # two doors under the sink
    ddw = (sw - 0.03) / 2
    for sx in (-1, 1):
        x = scx + sx * (ddw / 2 + 0.005)
        door(kb, x, fy, 0.165, ddw, sz0 - 0.175, SAGE, margin=0.045)
        gold_pull(kb, scx + sx * 0.04, fy + 0.022, sz0 - 0.14, 0.13, r=0.013, knob=0.017)
    # fixed panelled stile (viewer's right)
    door(kb, (-hw + 0.035 + sink_x0 - 0.02) / 2, fy, 0.165, sink_x0 - 0.02 + hw - 0.035, KIT_H - 0.065 - 0.165, SAGE, margin=0.035)
    # gooseneck tap behind the sink
    tx, ty = scx, -0.255
    kb.rcyl((tx, ty, KIT_H), 0.032, 0.012, 'M_Metal', CHAMPAGNE, n=14)
    kb.rcyl((tx, ty, KIT_H), 0.022, 0.13, 'M_Metal', CHAMPAGNE, n=12)
    kb.rcyl((tx, ty, KIT_H + 0.13), 0.016, 0.03, 'M_Metal', CHAMPAGNE, n=12)
    neck = [(tx, ty, KIT_H + 0.15), (tx, ty, KIT_H + 0.27)]
    neck += [(tx, ty + 0.085 + 0.085 * math.cos(math.pi * (1 - k / 8)), KIT_H + 0.27 + 0.085 * math.sin(math.pi * (1 - k / 8))) for k in range(1, 9)]
    neck.append((tx, ty + 0.17, KIT_H + 0.22))
    tube(kb, neck, 0.014, 'M_Metal', CHAMPAGNE, sides=10)
    kb.rcyl((tx, ty + 0.17, KIT_H + 0.20), 0.018, 0.035, 'M_Metal', CHAMPAGNE, n=12)            # spout tip
    kb.rod((tx - 0.022, ty, KIT_H + 0.09), (tx - 0.06, ty, KIT_H + 0.09), 0.011, 'M_Metal', CHAMPAGNE, n=8)
    kb.rod((tx - 0.06, ty, KIT_H + 0.08), (tx - 0.06, ty, KIT_H + 0.15), 0.008, 'M_Metal', CHAMPAGNE, n=8)
    return dict(surfaceTop=KIT_H, surfaceRect=[sink_x1 + 0.02, -0.28, hw - 0.02, 0.28], use='sink')


# ------------------------------------------------------------------ the island
def woven_stool(kb, x, y, rng):
    """A counter stool: turned wooden legs and stretchers, a chunky cream rope-woven seat."""
    wd = wood('#C9783C'); wd_d = wood('#B5652F')
    rope = col('#EFE0C6'); rope_d = shade(rope, -0.06)
    sh, sx, sy = 0.66, 0.40, 0.34
    for ix in (-1, 1):
        for iy in (-1, 1):
            top = (x + ix * (sx / 2 - 0.025), y + iy * (sy / 2 - 0.025), sh - 0.03)
            foot = (x + ix * (sx / 2 + 0.005), y + iy * (sy / 2 + 0.005), 0.0)
            kb.rod(foot, top, 0.021, 'M_Wood', wd, n=8)
            ball(kb, (top[0], top[1], sh - 0.015), 0.03, 'M_Wood', wd_d, segs=10, rings=5, squash=0.85)
    # seat frame rails
    for iy in (-1, 1):
        kb.rod((x - sx / 2 + 0.025, y + iy * (sy / 2 - 0.025), sh - 0.022), (x + sx / 2 - 0.025, y + iy * (sy / 2 - 0.025), sh - 0.022), 0.019, 'M_Wood', wd, n=8)
    for ix in (-1, 1):
        kb.rod((x + ix * (sx / 2 - 0.025), y - sy / 2 + 0.025, sh - 0.022), (x + ix * (sx / 2 - 0.025), y + sy / 2 - 0.025, sh - 0.022), 0.019, 'M_Wood', wd, n=8)
    # stretchers (front/back low, sides a bit higher)
    for iy in (-1, 1):
        z = 0.2
        kb.rod((x - sx / 2 + 0.02, y + iy * (sy / 2 - 0.018), z), (x + sx / 2 - 0.02, y + iy * (sy / 2 - 0.018), z), 0.013, 'M_Wood', wd, n=6)
    for ix in (-1, 1):
        z = 0.27
        kb.rod((x + ix * (sx / 2 - 0.016), y - sy / 2 + 0.02, z), (x + ix * (sx / 2 - 0.016), y + sy / 2 - 0.02, z), 0.013, 'M_Wood', wd, n=6)
    # woven seat: a soft cream pad plus chunky rope rolls across it
    kb.rbox((x, y, sh - 0.012), (sx - 0.06, sy - 0.05, 0.035), 'M_Upholstery', rope_d, r=0.012, segs=1)
    n = 7
    for k in range(n):
        yy = y - (sy - 0.07) / 2 + (sy - 0.07) * k / (n - 1)
        kb.rod((x - sx / 2 + 0.03, yy, sh + 0.004), (x + sx / 2 - 0.03, yy, sh + 0.004), 0.017, 'M_Upholstery', rope if k % 2 else rope_d, n=8)
    return [x, y, sh + 0.02]


def bubble_pot_plant(kb, c, rng):
    """The little cream hobnail pot with a bright green plant from the island picture."""
    pot = col('#F3DDBB')
    cx, cy, cz = c
    r, h = 0.1, 0.16
    lathe(kb, [(0, 0), (0, r * 0.92), (0.01, r), (h - 0.006, r), (h, r * 0.94), (h, r * 0.82), (h - 0.015, r * 0.8)], 'M_Ceramic', pot, segs=16, c=c)
    lathe(kb, [(h - 0.02, 0), (h - 0.02, r * 0.8)], 'M_Paint', col('#6B4A2F'), segs=12, c=c)      # soil
    for row, zf in enumerate((0.25, 0.5, 0.75)):
        for k in range(8):
            a = 2 * math.pi * (k + 0.5 * (row % 2)) / 8
            ball(kb, (cx + math.cos(a) * r, cy + math.sin(a) * r, cz + h * zf), 0.013, 'M_Ceramic', pot, segs=6, rings=3)
    for k in range(11):
        a = 2 * math.pi * k / 11 + rng.uniform(-0.2, 0.2)
        up = rng.uniform(0.9, 1.6)
        d = (math.cos(a) * 0.8, math.sin(a) * 0.8, up)
        base = (cx + math.cos(a) * 0.01, cy + math.sin(a) * 0.01, cz + h - 0.02)
        st = rng.uniform(0.09, 0.16)
        tip = (base[0] + d[0] * st, base[1] + d[1] * st, base[2] + d[2] * st * 1.2)
        kb.rod(base, tip, 0.005, 'M_LeafBlob', LEAF_D, n=4)
        leaf(kb, tip, d, rng.uniform(0.13, 0.17), 0.095,
             shade(LEAF_L, rng.uniform(-0.06, 0.06)), curl=0.25)


@item('dept_kit_island_with_stools')
def island_with_stools(kb):
    """Kitchen Island.png: a long fluted mint-sage island with rounded ends, a thick cream top overhanging the front,
    four rope-woven wooden counter stools in front and a hobnail pot plant on the top."""
    rng = random.Random(80)
    mint = col('#A9BE97'); mint_d = shade(mint, -0.06)
    L, hx, hy = 1.9, 0.92, 0.33
    by = -0.16                                    # body centre y (front face at +0.17, stools in front)
    rc = 0.2
    slab(kb, (0, by), hx, hy, 0.0, 0.86, rc, 0.03, 'M_Paint', mint_d, n=5, edge=2)
    # flutes all round the body
    outl = rrect(hx + 0.004, hy + 0.004, rc + 0.004, n=8)
    per = []
    tot = 0.0
    for i in range(len(outl)):
        a, b = Vector(outl[i] + (0,)), Vector(outl[(i + 1) % len(outl)] + (0,))
        per.append((a, b, tot)); tot += (b - a).length
    nfl = int(tot / 0.047)
    for k in range(nfl):
        s = tot * k / nfl
        for a, b, s0 in per:
            seg = (b - a).length
            if s0 <= s <= s0 + seg + 1e-9:
                p = a + (b - a) * ((s - s0) / max(seg, 1e-6))
                break
        kb.rcyl((p.x, by + p.y, 0.025), 0.021, 0.81, 'M_Paint', mint, n=8, caps=False)
    slab(kb, (0, by), hx + 0.02, hy + 0.02, 0.0, 0.035, rc + 0.02, 0.012, 'M_Paint', mint_d, n=5, edge=2)   # base band
    # thick cream top, overhanging at the front (stool side)
    top_c = col('#F5E1CC')
    ty0, ty1 = by - hy - 0.06, by + hy + 0.13
    slab(kb, (0, (ty0 + ty1) / 2), hx + 0.1, (ty1 - ty0) / 2, 0.86, 0.065, 0.2, 0.028, 'M_Paint', top_c, n=6, edge=3)
    # stools
    seats = [woven_stool(kb, x, 0.36, rng) for x in (-0.69, -0.23, 0.23, 0.69)]
    bubble_pot_plant(kb, (-0.5, by - 0.1, 0.925), rng)
    return dict(surfaceTop=0.925, surfaceRect=[-hx - 0.05, ty0 + 0.03, hx + 0.05, ty1 - 0.03])


# ------------------------------------------------------------------ blue & cream pantry hutch
def cup_pull(kb, x, y, z, w=0.075, colr=GOLD):
    """A half-moon cup (bin) pull on a +Y face."""
    pts = arc_pts((x, y + 0.012, z + 0.006), (w / 2, w * 0.4), math.pi, 2 * math.pi, 8, 'xz')
    tube(kb, pts, 0.008, 'M_Metal', colr, sides=8)
    kb.rbox((x, y + 0.006, z + 0.008), (w + 0.01, 0.012, 0.014), 'M_Metal', colr, r=0.005, segs=1)
    with kb.at(T((x, y + 0.006, z - 0.006)) @ S(w / 2, 0.012, w * 0.35)):
        ball(kb, (0, 0, 0), 1.0, 'M_Metal', shade(colr, -0.08), segs=10, rings=4)


def hinge(kb, x, y, z, colr=GOLD):
    kb.rbox((x, y, z), (0.012, 0.012, 0.06), 'M_Metal', colr, r=0.004, segs=1)


def mini_cup(kb, c, band, cream):
    lathe(kb, [(0, 0), (0, 0.03), (0.004, 0.034), (0.07, 0.036), (0.07, 0.032), (0.012, 0.028), (0.012, 0)], 'M_Ceramic', cream, segs=12, c=c)
    lathe(kb, [(0.022, 0.0352), (0.04, 0.0358)], 'M_Ceramic', band, segs=12, c=(c[0], c[1], c[2]))
    tube(kb, arc_pts((c[0] + 0.04, c[1], c[2] + 0.04), (0.016, 0.018), -math.pi / 2, math.pi / 2, 6, 'xz'), 0.005, 'M_Ceramic', cream, sides=6)


@item('dept_kit_blue_pantry_hutch')
def blue_pantry_hutch(kb):
    """Kitchen pantry.png: a cream base (three cup-pull drawers, four knob doors, gold hinges) on a sage plinth with
    bun feet and a warm wood top; above it a dusty-blue hutch with two solid and two glass doors showing striped
    china, blue corbels, a sage beadboard back lit from under the hutch, and canisters, a basket, a plant and a jug."""
    rng = random.Random(81)
    W, hw = 1.5, 0.75
    blue = col('#7F97A6'); blue_d = shade(blue, -0.08); blue_l = shade(blue, 0.05)
    cream = col('#F4DCBE'); cream_d = shade(cream, -0.05)
    sage = col('#A9B083'); bead = col('#A3AC8E')
    wd = wood('#B9733D')
    china = col('#F3E6D0'); china_b = col('#7C98AA')
    D0, D1 = -0.25, 0.25                        # base depth
    # bun feet + sage plinth
    for sx in (-1, 1):
        for yy in (-0.15, 0.15):
            ball(kb, (sx * (hw - 0.12), yy, 0.045), 0.06, 'M_Paint', sage, segs=12, rings=5, squash=0.75)
    kb.rbox((0, 0, 0.115), (W - 0.04, D1 - D0 + 0.02, 0.075), 'M_Paint', sage, r=0.03, segs=3)
    # cream carcass
    kb.rbox((0, -0.01, 0.5), (W - 0.08, D1 - D0 - 0.03, 0.7), 'M_Paint', cream, r=0.025, segs=2)
    fy = 0.235
    # wood counter top
    kb.rbox((0, 0.005, 0.875), (W, D1 - D0 + 0.04, 0.05), 'M_Wood', wd, r=0.022, segs=3)
    # drawers row
    dz0, dz1 = 0.72, 0.835
    for (x0, x1) in ((-hw + 0.06, -0.33), (-0.31, 0.31), (0.33, hw - 0.06)):
        door(kb, (x0 + x1) / 2, fy, dz0, x1 - x0, dz1 - dz0, cream, margin=0.02, panel=False, r=0.01, t=0.02)
        cup_pull(kb, (x0 + x1) / 2, fy + 0.02, (dz0 + dz1) / 2 + 0.004)
    # doors row: outer two, central pair
    z0, z1 = 0.19, 0.70
    doors = [(-hw + 0.06, -0.33, 1), (-0.31, -0.005, 0), (0.005, 0.31, 0), (0.33, hw - 0.06, -1)]
    for i, (x0, x1, hside) in enumerate(doors):
        cx = (x0 + x1) / 2
        door(kb, cx, fy, z0, x1 - x0, z1 - z0, cream, margin=0.045, r=0.012, t=0.02)
        # beadboard grooves on the panel
        for k in range(1, 4):
            gx = x0 + 0.045 + (x1 - x0 - 0.09) * k / 4
            kb.fbox((gx, fy + 0.034, (z0 + z1) / 2), (0.004, 0.003, z1 - z0 - 0.12), 'M_Paint', cream_d)
        if hside:
            kx = x1 - 0.045 if hside > 0 else x0 + 0.045
            for hz in (z0 + 0.08, z1 - 0.08):
                hinge(kb, x0 - 0.004 if hside > 0 else x1 + 0.004, fy + 0.012, hz)
        else:
            kx = x1 - 0.04 if i == 1 else x0 + 0.04
        ball(kb, (kx, fy + 0.04, (z0 + z1) / 2 + 0.03), 0.019, 'M_Metal', GOLD, segs=10, rings=5)
        kb.rod((kx, fy + 0.018, (z0 + z1) / 2 + 0.03), (kx, fy + 0.035, (z0 + z1) / 2 + 0.03), 0.008, 'M_Metal', GOLD, n=6)
    # ---- hutch: beadboard back, side posts with corbels
    hb0 = 0.9
    uy0, uy1 = -0.25, 0.07
    uz0, uz1 = 1.36, 1.93
    hm = (hb0 + uz0) / 2
    kb.rbox((0, -0.235, hm), (W - 0.12, 0.03, uz0 - hb0 + 0.04), 'M_Paint', bead, r=0.008, segs=1)
    for k in range(16):
        x = -hw + 0.1 + (W - 0.2) * k / 15
        kb.rod((x, -0.218, hb0), (x, -0.218, uz0), 0.006, 'M_Paint', shade(bead, -0.05), n=4)
    for sx in (-1, 1):
        kb.rbox((sx * (hw - 0.075), -0.18, hm), (0.06, 0.12, uz0 - hb0 + 0.04), 'M_Paint', blue, r=0.015, segs=2)
        # corbel (a stepped bracket)
        xb = sx * (hw - 0.105)
        kb.prism([(xb, -0.12, uz0 - 0.01), (xb, 0.03, uz0 - 0.01), (xb, -0.12, uz0 - 0.2)], (sx * 0.06, 0, 0), 'M_Paint', blue, r=0.008)
        kb.prism([(xb, -0.12, uz0 - 0.06), (xb, 0.0, uz0 - 0.06), (xb, -0.03, uz0 - 0.15), (xb, -0.12, uz0 - 0.19)], (sx * 0.06, 0, 0), 'M_Paint', blue_d, r=0.008)
    # warm light strip under the hutch (lights the shelf at night)
    kb.rbox((0, -0.1, uz0 - 0.005), (W - 0.32, 0.03, 0.012), 'M_LampGlow', GLOW, r=0.004, segs=1)
    # ---- upper cabinet
    # an open-fronted box (back, top, bottom, sides, two dividers) so the china behind the glass doors shows
    uw = W - 0.1
    kb.rbox((0, uy0 + 0.015, (uz0 + uz1) / 2), (uw, 0.03, uz1 - uz0), 'M_Paint', blue, r=0.012, segs=1)
    for zz in (uz0 + 0.02, uz1 - 0.02):
        kb.rbox((0, (uy0 + uy1) / 2, zz), (uw, uy1 - uy0, 0.04), 'M_Paint', blue, r=0.015, segs=2)
    for xx in (-uw / 2 + 0.02, uw / 2 - 0.02):
        kb.rbox((xx, (uy0 + uy1) / 2, (uz0 + uz1) / 2), (0.04, uy1 - uy0, uz1 - uz0), 'M_Paint', blue, r=0.015, segs=2)
    for xx in (-0.385, 0.385):
        kb.fbox((xx, (uy0 + uy1) / 2, (uz0 + uz1) / 2), (0.02, uy1 - uy0 - 0.01, uz1 - uz0 - 0.04), 'M_Paint', blue_d)
    kb.rbox((0, (uy0 + uy1) / 2 + 0.01, uz0 + 0.012), (W - 0.06, uy1 - uy0 + 0.03, 0.035), 'M_Paint', blue, r=0.015, segs=2)
    # crown
    kb.rbox((0, (uy0 + uy1) / 2 + 0.01, uz1 + 0.02), (W - 0.04, uy1 - uy0 + 0.04, 0.045), 'M_Paint', blue_d, r=0.02, segs=2)
    kb.rbox((0, (uy0 + uy1) / 2 + 0.02, uz1 + 0.06), (W + 0.02, uy1 - uy0 + 0.07, 0.05), 'M_Paint', blue_l, r=0.024, segs=3)
    ufy = uy1
    gz0, gz1 = uz0 + 0.04, uz1 - 0.03
    udoors = [(-hw + 0.065, -0.4, 'solid', 1), (-0.385, -0.005, 'glass', 0), (0.005, 0.385, 'glass', 0), (0.4, hw - 0.065, 'solid', -1)]
    for i, (x0, x1, kind, hside) in enumerate(udoors):
        cx = (x0 + x1) / 2
        if kind == 'solid':
            door(kb, cx, ufy, gz0, x1 - x0, gz1 - gz0, blue, margin=0.04, r=0.012, t=0.02)
            for hz in (gz0 + 0.07, gz1 - 0.07):
                hinge(kb, x0 - 0.004 if hside > 0 else x1 + 0.004, ufy + 0.012, hz)
            kx = x1 - 0.04 if hside > 0 else x0 + 0.04
        else:
            fr = 0.035
            # frame
            for (fx, fz, sx_, sz_) in ((cx, gz0 + fr / 2, x1 - x0, fr), (cx, gz1 - fr / 2, x1 - x0, fr),
                                       (x0 + fr / 2, (gz0 + gz1) / 2, fr, gz1 - gz0), (x1 - fr / 2, (gz0 + gz1) / 2, fr, gz1 - gz0)):
                kb.rbox((fx, ufy + 0.012, fz), (sx_, 0.024, sz_), 'M_Paint', blue, r=0.008, segs=1)
            kb.rbox((cx, ufy + 0.012, (gz0 + gz1) / 2), (0.016, 0.016, gz1 - gz0 - 0.04), 'M_Paint', blue, r=0.005, segs=1)
            kb.rbox((cx, ufy + 0.012, (gz0 + gz1) / 2), (x1 - x0 - 0.04, 0.016, 0.016), 'M_Paint', blue, r=0.005, segs=1)
            # interior: cream back, wood shelf, china
            kb.fbox((cx, uy0 + 0.032, (gz0 + gz1) / 2), (x1 - x0, 0.004, gz1 - gz0), 'M_Paint', col('#EFDDC2'))
            sz = (gz0 + gz1) / 2 - 0.005
            kb.rbox((cx, ufy - 0.11, sz), (x1 - x0 - 0.06, 0.2, 0.018), 'M_Wood', wd, r=0.006, segs=1)
            if i == 2:                           # viewer's left (+x): cups and a bowl
                for k in (-1, 1):
                    mini_cup(kb, (cx + k * 0.08 - 0.02, ufy - 0.08, sz + 0.009), china_b, china)
                bowl_p = [(0, 0), (0, 0.04), (0.01, 0.05), (0.06, 0.075), (0.06, 0.07), (0.015, 0.045), (0.015, 0)]
                lathe(kb, bowl_p, 'M_Ceramic', china, segs=14, c=(cx, ufy - 0.08, gz0 + 0.035))
                lathe(kb, [(0.03, 0.064), (0.045, 0.071)], 'M_Ceramic', china_b, segs=14, c=(cx, ufy - 0.08, gz0 + 0.035))
            else:
                # teapot on the shelf, plate stack below
                tc = (cx, ufy - 0.09, sz + 0.009)
                lathe(kb, [(0, 0), (0, 0.04), (0.01, 0.055), (0.05, 0.062), (0.085, 0.045), (0.095, 0.02), (0.1, 0.02), (0.115, 0.008), (0.12, 0)], 'M_Ceramic', china, segs=14, c=tc)
                lathe(kb, [(0.035, 0.061), (0.055, 0.0605)], 'M_Ceramic', china_b, segs=14, c=tc)
                tube(kb, [(tc[0] + 0.05, tc[1], tc[2] + 0.04), (tc[0] + 0.085, tc[1], tc[2] + 0.07), (tc[0] + 0.1, tc[1], tc[2] + 0.095)], 0.009, 'M_Ceramic', china, sides=6)
                tube(kb, arc_pts((tc[0] - 0.06, tc[1], tc[2] + 0.06), 0.03, -math.pi / 2, math.pi / 2, 6, 'xz')[::-1], 0.007, 'M_Ceramic', china, sides=6)
                for k in range(4):
                    pz = gz0 + 0.035 + k * 0.013
                    lathe(kb, [(pz, 0), (pz, 0.09), (pz + 0.012, 0.095), (pz + 0.012, 0)], 'M_Ceramic', china if k % 2 else china_b, segs=14, c=(cx, ufy - 0.11, 0))
            kx = x1 - 0.035 if i == 1 else x0 + 0.035
        ball(kb, (kx, ufy + 0.045, gz0 + 0.12), 0.019, 'M_Metal', GOLD, segs=10, rings=5)
        kb.rod((kx, ufy + 0.01, gz0 + 0.12), (kx, ufy + 0.04, gz0 + 0.12), 0.008, 'M_Metal', GOLD, n=6)
    # ---- accessories on the counter
    ct = 0.9
    # plant in a cream pot
    lathe(kb, [(0, 0), (0, 0.06), (0.01, 0.075), (0.1, 0.085), (0.11, 0.088), (0.11, 0.075), (0.095, 0.074)], 'M_Ceramic', col('#F2E4CE'), segs=14, c=(0.55, -0.08, ct))
    foliage_ball(kb, (0.55, -0.08, ct + 0.17), 0.1, LEAF, rng, count=14, squash=0.8)
    for k in range(4):
        a = -0.5 + k * 0.4
        leaf(kb, (0.55 - math.cos(a) * 0.08, -0.08 + math.sin(a) * 0.08 + 0.05, ct + 0.12), (-math.cos(a) * 0.6, 0.6, -0.8), 0.09, 0.06, LEAF_L, curl=0.1)
    # canisters
    for (x, r, h) in ((0.28, 0.06, 0.15), (0.13, 0.05, 0.11)):
        lathe(kb, [(0, 0), (0, r), (h, r), (h, 0)], 'M_Ceramic', china, segs=14, c=(x, -0.08, ct))
        lathe(kb, [(0.02, r + 0.001), (0.045, r + 0.001)], 'M_Ceramic', china_b, segs=14, c=(x, -0.08, ct))
        lathe(kb, [(h, 0), (h, r + 0.004), (h + 0.022, r + 0.003), (h + 0.025, 0)], 'M_Wood', wd, segs=14, c=(x, -0.08, ct))
        ball(kb, (x, -0.08, ct + h + 0.035), 0.016, 'M_Wood', wd, segs=8, rings=4)
    # wicker basket with rolled towels
    kb.rbox((-0.25, -0.08, ct + 0.06), (0.26, 0.16, 0.12), 'M_Wicker', through('M_Wicker', '#C98A4E'), r=0.015, segs=2)
    for k, cl in enumerate(('#F2EAD8', '#B5C49A', '#F2EAD8')):
        kb.rod((-0.33 + k * 0.08, -0.14, ct + 0.13), (-0.33 + k * 0.08, -0.02, ct + 0.13), 0.035, 'M_Upholstery', col(cl), n=10)
    # flower jug
    jc = (-0.57, -0.08, ct)
    lathe(kb, [(0, 0), (0, 0.055), (0.07, 0.065), (0.13, 0.045), (0.16, 0.05), (0.16, 0.04), (0.14, 0.035)], 'M_Ceramic', china, segs=14, c=jc)
    lathe(kb, [(0.04, 0.0625), (0.075, 0.064)], 'M_Ceramic', china_b, segs=14, c=jc)
    for k in range(7):
        a = 2 * math.pi * k / 7
        kb.sphere((jc[0] + math.cos(a) * 0.05, jc[1] + math.sin(a) * 0.05, ct + 0.2 + 0.02 * (k % 2)), 0.035, 'M_Paint', col('#F6EBC6'), subdiv=1, jitter=0.06, rng=rng)
    kb.sphere((jc[0], jc[1], ct + 0.235), 0.04, 'M_Paint', col('#F8EFCF'), subdiv=1, jitter=0.06, rng=rng)
    return dict(surfaceTop=ct, surfaceRect=[-hw + 0.05, -0.2, hw - 0.05, 0.24])


# ------------------------------------------------------------------ the cream set: tall pantry and uppers
def cream_unit(kb, w, z0, h, d, y0, pull_z, pull_len, crown=0.055, base=0.045):
    """A cream two-door cabinet with a rounded crown lip and base lip, soft raised panels, gold bar pulls with ball
    ends near the centre.  Back at y0, bottom at z0."""
    hw = w / 2
    yb = y0 + (d - 0.02) / 2
    kb.rbox((0, yb, z0 + h / 2), (w - 0.06, d - 0.02, h - 0.04), 'M_Paint', CAB_CREAM, r=0.02, segs=2)       # body
    kb.rbox((0, y0 + d / 2 + 0.008, z0 + base / 2), (w + 0.01, d + 0.016, base), 'M_Paint', CAB_CREAM, r=base * 0.42, segs=3)   # base lip
    kb.rbox((0, y0 + d / 2, z0 + h - crown * 0.8), (w - 0.025, d - 0.004, crown * 0.45), 'M_Paint', CAB_CREAM_D, r=0.012, segs=2)  # frieze
    kb.rbox((0, y0 + d / 2 + 0.016, z0 + h - crown * 0.32), (w + 0.04, d + 0.032, crown * 0.64), 'M_Paint', CAB_CREAM, r=crown * 0.29, segs=3)  # bullnose crown
    fy = y0 + d - 0.02
    dw = (w - 0.08) / 2 - 0.004
    dz0, dz1 = z0 + base + 0.006, z0 + h - crown - 0.004
    for sx in (-1, 1):
        door(kb, sx * (dw / 2 + 0.004), fy, dz0, dw, dz1 - dz0, CAB_CREAM, margin=0.05, r=0.014)
        gold_pull(kb, sx * 0.045, fy + 0.022, pull_z, pull_len, r=0.012, knob=0.021)
    return fy


@item('dept_kit_tall_pantry')
def tall_pantry(kb):
    """pantry_tall.png: a tall cream two-door pantry with a rounded crown and base lip, long soft raised panels and
    two gold ball-end bar pulls (raised to a usable hand height; the picture has them lower)."""
    w, h, d = 0.9, 2.05, 0.6
    cream_unit(kb, w, 0.0, h, d, -d / 2, 0.95, 0.36, crown=0.07, base=0.06)
    return dict(surfaceTop=h, surfaceRect=[-w / 2 + 0.03, -d / 2 + 0.03, w / 2 - 0.03, d / 2 - 0.03])


@item('dept_kit_upper_compact')
def upper_compact(kb):
    """upper_compact.png: a compact cream wall cabinet, two doors, crown and base lips, gold ball-end pulls low."""
    w, h, d = 0.6, 0.62, 0.35
    cream_unit(kb, w, 1.45, h, d, 0.0, 1.45 + 0.17, 0.15, crown=0.075, base=0.045)
    return dict(surfaceTop=1.45 + h, surfaceRect=[-w / 2 + 0.03, 0.03, w / 2 - 0.03, d - 0.03])


@item('dept_kit_upper_wide')
def upper_wide(kb):
    """upper_wide.png: the wide cream wall cabinet - same design as the compact one, wider and a little taller."""
    w, h, d = 0.9, 0.7, 0.35
    cream_unit(kb, w, 1.45, h, d, 0.0, 1.45 + 0.19, 0.17, crown=0.08, base=0.05)
    return dict(surfaceTop=1.45 + h, surfaceRect=[-w / 2 + 0.03, 0.03, w / 2 - 0.03, d - 0.03])


# ------------------------------------------------------------------ table-top kitchenware
AQUA = col('#86BCB2'); STRIPE_CREAM = col('#EFE8D6'); RIM = col('#7A6558')


def plate(kb, r, stripes, segs=20):
    """A striped plate lying flat at the origin (concentric aqua / cream rings, brown rim)."""
    prof = [(0.0, 0.0), (0.0, r * 0.55), (0.006, r * 0.62), (0.014, r * 0.97), (0.018, r), (0.021, r * 0.985), (0.02, r * 0.93)]
    widths = [1.5 if k % 2 == 0 else 0.9 for k in range(stripes)]       # aqua rings wider than the pale ones
    acc = 0.0
    for wk in widths:
        acc += wk
        rr = r * 0.93 * (1 - acc / sum(widths))
        prof.append((0.02 - 0.009 * min(1.0, (1 - rr / (r * 0.93)) / 0.3), max(0.0, rr)))
    pale = col('#E4EFE6')

    def colours(i, a, b):
        if i <= 2:
            return STRIPE_CREAM
        if i <= 4:
            return RIM
        return AQUA if (i - 5) % 2 == 0 else pale
    bands(kb, prof, colours, segs=segs)


def striped_bowl(kb, c, r, h, stripes=5, inside=True, segs=16):
    fr = r * 0.5
    outer = [(0.0, 0.0), (0.0, fr), (0.012, fr * 1.02)]
    for k in range(stripes + 1):
        t = k / stripes
        z = 0.012 + (h - 0.016) * t
        rr = fr + (r - fr) * math.sin(t * math.pi / 2) ** 0.8
        outer.append((z, rr))
    outer += [(h, r * 1.005), (h + 0.003, r * 0.97)]
    n_out = len(outer)
    if inside:
        outer += [(h - 0.01, r * 0.9), (0.02, fr * 0.8), (0.02, 0.0)]

    def colours(i, a, b):
        if i <= 1:
            return STRIPE_CREAM
        if i < n_out - 3:
            return AQUA if (i - 2) % 2 == 0 else STRIPE_CREAM
        if i < n_out - 1:
            return RIM
        return AQUA
    bands(kb, outer, colours, c=c, segs=segs)


@item('dept_kit_striped_dish_set')
def striped_dish_set(kb):
    """Dish sets.png: three aqua-striped plates standing in a row (viewer's left), a bowl in front of them, a stack of
    three bowls and a striped mug with an aqua handle (viewer's right); every piece has the brown glaze rim."""
    lean = math.radians(12)
    for (x, y, r) in ((0.15, -0.075, 0.135), (0.09, -0.04, 0.11), (0.04, -0.01, 0.088)):
        with kb.at(T((x, y, r * math.cos(lean) + 0.002)) @ Rx(-(math.pi / 2 - lean)) @ T((0, 0, -0.01))):
            plate(kb, r, 7 if r > 0.1 else 5, segs=24 if r > 0.1 else 20)
    striped_bowl(kb, (0.08, 0.085, 0.0), 0.075, 0.08)
    # stack of three bowls
    for k in range(3):
        striped_bowl(kb, (-0.15, -0.04, k * 0.05), 0.072, 0.075, inside=(k == 2), segs=16 if k == 2 else 14)
    # mug, handle towards the viewer's right (-x)
    mc = (-0.15, 0.1, 0.0)
    prof = [(0.0, 0.0), (0.0, 0.038), (0.008, 0.04)]
    for k in range(1, 7):
        prof.append((0.008 + 0.082 * k / 6, 0.04 + 0.006 * k / 6))
    prof += [(0.093, 0.0465), (0.09, 0.043), (0.015, 0.04), (0.015, 0.0)]

    def mug_col(i, a, b):
        if i <= 1:
            return STRIPE_CREAM
        if 2 <= i <= 7:
            return AQUA if i % 2 == 0 else STRIPE_CREAM
        if i <= 9:
            return RIM
        return AQUA
    bands(kb, prof, mug_col, c=mc, segs=16)
    tube(kb, arc_pts((mc[0] - 0.05, mc[1], 0.048), (0.027, 0.03), math.pi / 2 - 0.25, 3 * math.pi / 2 + 0.25, 10, 'xz'), 0.009, 'M_Ceramic', AQUA, sides=8)
    return None


@item('dept_kit_knife_block')
def knife_block(kb):
    """Knife block.png: a honey-wood stepped knife block on little dark feet, four big riveted knives in the tall
    slanted back part, kitchen shears in front of them and six steak knives in the low front step."""
    wd = wood('#E07B33')
    handle = col('#4A3A34'); steel = col('#D9CBB8'); slot = col('#3A2A20')
    hw = 0.075
    # tall back part: a slanted block leaning back
    kb.prism([(-hw, -0.09, 0.012), (-hw, 0.03, 0.012), (-hw, -0.025, 0.27), (-hw, -0.14, 0.255)], (2 * hw, 0, 0), 'M_Wood', wd, r=0.01, segs=2)
    # low front step
    kb.prism([(-hw, 0.0, 0.012), (-hw, 0.11, 0.012), (-hw, 0.11, 0.13), (-hw, 0.0, 0.155)], (2 * hw, 0, 0), 'M_Wood', wd, r=0.01, segs=2)
    for sx in (-1, 1):
        for yy in (-0.075, 0.09):
            kb.rcyl((sx * (hw - 0.02), yy, 0.0), 0.015, 0.014, 'M_Paint', col('#7A4A2C'), n=10)
    lean = math.atan2(0.06, 0.26)

    def big_knife(x, y, z, L):
        with kb.at(T((x, y, z)) @ Rx(lean)):
            kb.rbox((0, 0, L / 2 + 0.012), (0.04, 0.024, L), 'M_Paint', handle, r=0.011, segs=2)
            kb.rbox((0, 0, 0.012), (0.044, 0.027, 0.026), 'M_Metal', steel, r=0.011, segs=2)        # bolster
            kb.rbox((0, 0, L + 0.01), (0.042, 0.026, 0.03), 'M_Metal', steel, r=0.012, segs=2)       # end cap
            for k in range(3):
                kb.rcyl((0, 0.012, 0.05 + (L - 0.07) * k / 2), 0.0065, 0.003, 'M_Metal', steel, n=8, axis='y')
    # back row (taller) then front row, set into the slanted top; the broad riveted sides face the front
    for (x, y, L) in ((0.04, -0.125, 0.17), (-0.008, -0.115, 0.2), (0.018, -0.08, 0.15), (-0.042, -0.075, 0.15)):
        z = 0.255 + (y + 0.14) * (0.27 - 0.255) / 0.115 - 0.01
        big_knife(x, y, z, L)
    # slot marks on the front step's top and the block's front
    for k in range(6):
        kb.fbox((0.055 - 0.022 * k, 0.03, 0.15), (0.012, 0.016, 0.006), 'M_Paint', slot)
    # shears: two loop handles rising between the steps
    for sx in (-1, 1):
        pts = arc_pts((sx * 0.034, 0.0, 0.225), (0.03, 0.04), 0, 2 * math.pi, 16, 'xz')
        tube(kb, pts, 0.0085, 'M_Paint', handle, sides=6, caps=False)
        kb.rod((sx * 0.008, -0.01, 0.15), (sx * 0.024, -0.01, 0.19), 0.006, 'M_Metal', steel, n=6)
    # six steak knives in the front step (leaning slightly forward, a steel spine stripe on each)
    for k in range(6):
        x = 0.055 - 0.022 * k
        with kb.at(T((x, 0.03, 0.14)) @ Rx(-0.15)):
            kb.rbox((0, 0, 0.055), (0.016, 0.034, 0.11), 'M_Paint', handle, r=0.007, segs=2)
            kb.rbox((0, 0.001, 0.056), (0.005, 0.036, 0.108), 'M_Metal', steel, r=0.002, segs=1)
    return None


@item('dept_kit_dutch_oven')
def dutch_oven(kb):
    """Pot.png: a glossy blue enamel round casserole with lighter ear handles, a deeper blue lid rim, a lighter ridged
    lid top and a champagne steel knob."""
    body = col('#3F86AC'); lid_d = col('#36689A'); lid_l = col('#4E8FB0'); hand = col('#6DB2CB')
    R, H = 0.12, 0.105
    lathe(kb, [(0, 0), (0, R - 0.03), (0.003, R - 0.016), (0.012, R - 0.005), (0.028, R), (H - 0.01, R), (H, R - 0.002),
               (H + 0.004, R - 0.006), (H, R - 0.012), (H - 0.02, R - 0.015), (H - 0.02, 0)], 'M_Ceramic', body, segs=28)
    # lid: deep blue flange and shoulder, lighter top with concentric ridges
    lp = [(H - 0.004, 0), (H - 0.004, R + 0.008), (H + 0.01, R + 0.012), (H + 0.02, R + 0.006), (H + 0.027, R - 0.012),
          (H + 0.031, R - 0.03), (H + 0.034, 0.07), (H + 0.037, 0.045), (H + 0.038, 0)]
    bands(kb, lp, lambda i, a, b: lid_d if i <= 4 else lid_l, segs=28, mat='M_Ceramic')
    for rr, zz in ((0.083, H + 0.0325), (0.062, H + 0.0355), (0.04, H + 0.0375)):
        ring(kb, (0, 0, zz), rr, 0.0045, 'M_Ceramic', shade(lid_l, 0.05), n=28, sides=6)
    # knob
    lathe(kb, [(H + 0.036, 0), (H + 0.036, 0.017), (H + 0.05, 0.014), (H + 0.066, 0.026), (H + 0.077, 0.027), (H + 0.083, 0.02), (H + 0.085, 0)],
          'M_Metal', CHAMPAGNE, segs=16)
    # ear handles: thick loops tilting up a little
    for sx in (-1, 1):
        pts = []
        for k in range(13):
            a = -math.pi / 2 + math.pi * k / 12
            pts.append((sx * (R - 0.012 + 0.05 * math.cos(a)), 0.04 * math.sin(a), H - 0.03 + 0.012 * math.cos(a)))
        tube(kb, pts, 0.0165, 'M_Ceramic', hand, sides=10)
    return None
