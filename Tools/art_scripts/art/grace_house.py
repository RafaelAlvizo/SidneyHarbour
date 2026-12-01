"""Grace's House (ticket 14J, Dec 2026): Grace Mitchell's craftsman home on Mount Baker Avenue, from the Design Team's
approved images (GraceHome-Implementation: 01 front, 02 back, 03 garage with Maria's flat, 04 kitchen garden, 09/10 plans).

One model for the whole estate, built with the storybook kit (bldkit) like every other house:
  * the house: cedar-shingle walls (warm brown), charcoal roofs, cream trim, a big front cross gable over a covered porch
    on tapered columns and stone piers, the navy front door with a glazed side light, lanterns and hanging baskets, the
    picture window, the stone chimneys; behind, the two-storey glass gable of the great room, the balcony on stone-pier
    columns, French doors to the stone terrace (dining table under a parasol, sofas round a fire pit);
  * the detached three-car garage (navy carriage doors with lites, carriage lamps) with Maria's flat above it in slate-blue
    shingles: two windows with flower boxes, the side deck and the outside stair;
  * the garden: lawn over the whole site, the curved driveway and the paver walks, a cream picket fence with square posts
    along the street and the promenade side, flower borders (hydrangeas, roses, lavender), boulders, and the kitchen
    garden behind the garage (raised beds, sunflowers, a rose arbour gate) as in 04.

Frame (as every kit): origin = the middle of the house's front wall at ground level, the front faces +Y (Unity +Z, north
on Mount Baker Avenue), x to the east (towards the water).  The garage stands west of the house (01: on the right as you
look at the house from the street).  SITE gives the whole lot in this frame; the producer (SidneyGraceHouse.cs) reads it
from the meta.
"""
import math, random
from bldkit import *
from bldkit import _facet

# ---- the plan (metres, model frame)
SITE = (-24.3, 11.15, -24.6, 6.25)          # x0, x1, y0 (back), y1 (front = lot front line, back of the pavement)
HX0, HX1, HD = -9.8, 9.8, 13.2               # house walls: x, depth
WX = 5.0                                     # the east wing (office, den) starts here; the two-storey block is west of it
FB = 0.55                                    # ground floor level
Z1 = FB + 3.0                                # upper floor level
ZT = Z1 + 2.8                                # eave of the two-storey block
ZW = FB + 3.35                               # eave of the east wing
PORCH = (0.4, 7.6, 2.7)                      # porch deck x0, x1, depth
DOOR_X = 4.0                                 # the front door (the vestibule's middle)
G = (-22.0, -11.8, -9.8, -2.6)               # garage walls x0, x1, y0 (back), y1 (front)
GZ = 3.2                                     # garage ground storey
LOT_FRONT = SITE[3]
DRIVE = (-19.7, -14.6)                       # driveway at the lot front
GATE = (3.2, 4.8)                            # the front gate (on the door's line)
VEG = (-23.9, -12.4, -23.9, -10.6)          # kitchen garden fence x0, x1, y0, y1
PATIO = (-10.6, 10.2, -17.8)                 # terrace x0, x1, back edge (front edge = the back wall)

SHINGLE = '#B4794C'
SHINGLE_DK = '#9C6640'
TRIM = '#F3E8D2'
ROOF = '#3F434F'
NAVY = '#2E4468'
SLATE = '#61728F'
STONE_C = '#A69C8E'
PIER = '#9A8F80'


def grace_house(name, seed, lite=0):
    rng = random.Random(seed)
    # two meshes: the house's body (its walls, roofs and windows: Unity hides it from the camera that looks out of the windows
    # of the rooms below the town, SidGraceHouse) and everything else (porch, terrace, garage, garden, fences)
    kb_site, kb_body = KB(), KB()
    kb_site.cheap = kb_body.cheap = lite >= 1
    kb = kb_site
    kb.cheap = lite >= 1
    course = 0.5 if kb.cheap else 0.4
    siding = through('M_Siding', SHINGLE)
    siding_dk = through('M_Siding', SHINGLE_DK)
    trim = through('M_Trim', TRIM)
    trim_p = hexc(TRIM)
    roof = hexc(ROOF)
    navy = hexc(NAVY)
    slate = through('M_Siding', SLATE)
    stone = through('M_Stone', STONE_C)
    pier = through('M_Stone', PIER)
    found = through('M_Stone', '#B9AE9E')
    pavers = through('M_Pavers', '#D9D2C6')
    drive_c = through('M_Pavers', '#BEB8AF')
    border = through('M_Pavers', '#A79C8D')
    timber = wood('#B5834F')
    t = 0.14

    # =========================================================== ground: lawn over the whole site (covers the old paving)
    x0, x1, y0, y1 = SITE
    kb.rbox(((x0 + x1) / 2, (y0 + y1) / 2, 0.01), (x1 - x0, y1 - y0, 0.08), 'M_Grass', (1, 1, 1, 1), r=0.03, segs=1)
    LZ = 0.05                                                     # lawn top

    # =========================================================== the house
    kb = kb_body

    def walls(xa, xb, ya, yb, za, zb, col=siding):
        kb.rbox(((xa + xb) / 2, (ya + yb) / 2, (za + zb) / 2), (xb - xa, yb - ya, zb - za), 'M_Siding', col, r=0.05, segs=1)

    # stone plinth to the floor, shingle walls: the two-storey block and the lower east wing
    kb.rbox(((HX0 + HX1) / 2, -HD / 2, FB / 2), (HX1 - HX0 + 0.14, HD + 0.14, FB), 'M_Stone', found, r=0.04, segs=1)
    walls(HX0, WX, -HD, 0, FB - 0.02, ZT)
    walls(WX - 0.05, HX1, -HD, 0, FB - 0.02, ZW)
    # belt course between the storeys, frieze under the eaves, corner boards
    for (xa, xb, z) in ((HX0, WX, Z1 + 0.05), (HX0, WX, ZT - 0.14), (WX, HX1, ZW - 0.14)):
        for yy in (0.04, -HD - 0.04):
            kb.rbox(((xa + xb) / 2, yy, z), (xb - xa + 0.12, 0.12, 0.24), 'M_Trim', trim, r=0.03, segs=1)
    for (xx, top) in ((HX0, ZT), (HX1, ZW)):
        for yy in (0.0, -HD):
            kb.rbox((xx, yy, (FB + top) / 2), (0.24, 0.24, top - FB), 'M_Trim', trim, r=0.03, segs=1)
    for xx, top in ((HX0, ZT), (WX, ZT), (HX1, ZW)):
        kb.rbox((xx + (0.04 if xx > 0 else -0.04), -HD / 2, top - 0.14), (0.12, HD + 0.1, 0.24), 'M_Trim', trim, r=0.03, segs=1)

    # ---- roofs: the main side-gabled roof, the east wing's (ridge front to back), the front and back cross gables
    zr = gable_roof(kb, (HX0 + WX) / 2, -HD / 2, WX - HX0, HD, ZT, 0.62, roof, rng, oe=0.6, og=0.55, course=course,
                    fill=siding, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim')
    zw = gable_roof(kb, (WX + HX1) / 2 + 0.1, -HD / 2, HD, HX1 - WX + 0.2, ZW, 0.95, roof, rng, rot=math.pi / 2, oe=0.55, og=0.55,
                    course=course, fill=siding, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim')
    FGX0, FGX1 = -3.0, 4.2                     # the front cross gable
    fgc, fgw = (FGX0 + FGX1) / 2, FGX1 - FGX0
    zf = gable_roof(kb, fgc, -3.0, 6.0, fgw, ZT, 0.9, roof, rng, rot=math.pi / 2, oe=0.55, og=0.7, course=course,
                    fill=siding_dk, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True))
    BGX0, BGX1 = -3.6, 3.6                     # the back cross gable (the great room's glass)
    zb = gable_roof(kb, 0.0, -HD + 3.0, 6.0, BGX1 - BGX0, ZT, 0.9, roof, rng, rot=math.pi / 2, oe=0.55, og=0.8, course=course,
                    fill=None, barge=trim, barge_mat='M_Trim', ends=(True, False), fill_ends=(False, False))
    # craftsman knee braces under the gable eaves and stick work in the front gable
    for (gx, gy, side) in ((FGX0 - 0.1, 0.25, -1), (FGX1 + 0.1, 0.25, 1), (BGX0 - 0.1, -HD - 0.25, -1), (BGX1 + 0.1, -HD - 0.25, 1)):
        kb.prism([(gx, gy, ZT - 0.9), (gx, gy, ZT - 0.75), (gx + side * 0.75, gy, ZT + 0.05), (gx + side * 0.6, gy, ZT + 0.05)],
                 (0, 0.14 if gy > 0 else -0.14, 0), 'M_Trim', trim)
    for gx in (fgc - 1.6, fgc, fgc + 1.6):
        kb.rbox((gx, 0.42, ZT + 0.25), (0.16, 0.9, 0.16), 'M_Trim', trim, r=0.03, segs=1)                  # outlookers
    kb.rbox((fgc, 0.05, ZT + 0.12), (fgw, 0.14, 0.2), 'M_Trim', trim, r=0.03, segs=1)                       # gable band
    kb.rbox((fgc, 0.08, ZT + 2.3), (0.9, 0.1, 0.55), 'M_Trim', trim, r=0.03, segs=1)                        # gable vent
    for k in range(4):
        kb.fbox((fgc, 0.14, ZT + 2.12 + k * 0.12), (0.7, 0.05, 0.05), 'M_Trim', shade(trim, -0.15))
    # brackets under the main eaves (front and back) and the wing's
    for bx in (-8.6, -5.6, 5.6, 8.6):
        for (yy, s) in ((0.0, 1), (-HD, -1)):
            zz = ZT if bx < WX else ZW
            kb.prism([(bx, yy, zz - 0.55), (bx, yy, zz - 0.4), (bx, yy + s * 0.5, zz + 0.02), (bx, yy + s * 0.36, zz + 0.02)], (0.12, 0, 0), 'M_Trim', trim)

    # ---- chimneys (01: one at the east end, one through the main roof)
    stone_ch = through('M_Stone', '#B8AC9A')
    kb.rbox((HX1 + 0.45, -9.4, (0 + zw + 1.2) / 2), (0.95, 1.6, zw + 1.2), 'M_Stone', stone_ch, r=0.06, segs=1)
    kb.rbox((HX1 + 0.45, -9.4, zw + 1.25), (1.1, 1.75, 0.16), 'M_Stone', shade(stone_ch, 0.08), r=0.04, segs=1)
    for dy in (-0.3, 0.3):
        kb.rcyl((HX1 + 0.45, -9.4 + dy, zw + 1.3), 0.12, 0.32, 'M_Paint', hexc('#7A6A5C'), n=8, r2=0.1)
    kb.rbox((-6.2, -8.6, (ZT + zr + 0.9) / 2), (0.9, 0.9, zr + 0.9 - ZT), 'M_Stone', stone_ch, r=0.05, segs=1)
    kb.rbox((-6.2, -8.6, zr + 0.95), (1.05, 1.05, 0.15), 'M_Stone', shade(stone_ch, 0.08), r=0.04, segs=1)

    # ---- windows: cream sashes in cream casings (01, 02)
    frame = trim_p

    def win(x, z, w, h, mull=(2, 2), y=0.0, box=None, head=True):
        window(kb, x, z, w, h, frame, y=y, fmat='M_Trim', mull=mull, rng=rng, sill=True, box=box, head=trim if head else None, t=0.1)

    def on_wall(wall):
        """Transform onto a wall plane: 'front' y=0 facing +y; 'back' y=-HD facing -y (x mirrored); 'east' x=HX1 (+x);
        'west' x=HX0 (-x).  Along-wall coordinate u: front/back = x, east/west = -y (metres behind the front wall)."""
        if wall == 'front':
            return T(0, 0, 0)
        if wall == 'back':
            return T(0, -HD, 0) @ Rz(math.pi)
        if wall == 'east':
            return T(HX1, 0, 0) @ Rz(-math.pi / 2)
        return T(HX0, 0, 0) @ Rz(math.pi / 2)

    def U(wall, u):
        """Local x on a wall transform for a world position along it (x for front, -x for back, depth for the sides)."""
        return {'front': u, 'back': -u, 'east': u, 'west': -u}[wall]

    # front, ground floor: the picture window (small room), the guest bath, the office; the studio's front window
    with kb.at(on_wall('front')):
        win(-2.4, FB + 0.65, 2.7, 1.75, mull=(3, 1))
        kb.glass(-2.4 - 1.35, -2.4 + 1.35, FB + 2.55, FB + 2.95, 0.02)                     # transom lights
        for k in range(1, 6):
            kb.fbox((-2.4 - 1.35 + k * 0.45, 0.06, FB + 2.75), (0.05, 0.06, 0.4), 'M_Trim', trim)
        kb.fbox((-2.4, 0.06, FB + 2.5), (2.8, 0.08, 0.1), 'M_Trim', trim)
        win(0.55, FB + 1.55, 0.6, 0.9, mull=(1, 2))
        win(8.6, FB + 0.8, 1.2, 1.7)
        win(-7.2, FB + 0.8, 1.6, 1.8, mull=(3, 2), box=wood('#8F5C3A'))
        # upstairs: two windows in the front gable above the porch roof, one in the west bay, the wing's attic light
        win(fgc - 1.55, ZT - 1.25, 1.1, 1.35)
        win(fgc + 1.55, ZT - 1.25, 1.1, 1.35)
        win(-7.2, Z1 + 0.85, 1.3, 1.4)
        win((WX + HX1) / 2 + 0.1, ZW + 0.5, 0.8, 0.8, mull=(2, 2), head=False)
    # sides: the studio's long west wall (many windows), the office and den on the east
    with kb.at(on_wall('west')):
        for u in (2.4, 6.6, 10.8):                                   # (on the west wall local x = -depth)
            win(-u, FB + 0.75, 1.6, 1.85, mull=(3, 2))
        for u in (3.4, 9.6):
            win(-u, Z1 + 0.85, 1.2, 1.4)
        win(-6.6, ZT + 1.6, 0.9, 0.9, mull=(2, 2), head=False)                               # attic light in the gable
    with kb.at(on_wall('east')):                                     # (on the east wall local x = +depth)
        win(2.2, FB + 0.8, 1.2, 1.7)
        win(6.6, FB + 0.8, 1.2, 1.7)
    # back: the great room's two-storey glass wall in the back gable, French doors (dining) and the kitchen garden door,
    # the studio's windows under the balcony, upstairs the balcony doors and bedroom windows
    with kb.at(on_wall('back')):
        gx0, gx1 = BGX0 + 0.25, BGX1 - 0.25
        top = ZT + (BGX1 - BGX0) / 2 * 0.9 - 0.45
        cols = 5
        for i in range(cols):
            a, b = gx0 + i * (gx1 - gx0) / cols, gx0 + (i + 1) * (gx1 - gx0) / cols
            kb.glass(a + 0.05, b - 0.05, FB + 0.05, Z1 - 0.12, 0.03)
            kb.glass(a + 0.05, b - 0.05, Z1 + 0.12, ZT - 0.05, 0.03)
        # the gable triangle: glazing under the rafters
        pts = [(gx0, ZT + 0.05), (gx1, ZT + 0.05), (0.0, top)]
        kb.glass_poly([(gx0 + 0.05, ZT + 0.12), (gx1 - 0.05, ZT + 0.12), (0.0, top - 0.1)], 0.03)
        for i in range(cols + 1):
            xx = gx0 + i * (gx1 - gx0) / cols
            ztop = ZT + 0.05 + (top - ZT - 0.05) * max(0.0, 1 - abs(xx) / gx1)
            kb.fbox((xx, 0.07, (FB + ztop) / 2), (0.12, 0.12, ztop - FB), 'M_Trim', trim, skip=('-y',))
        for zz in (FB, Z1, ZT + 0.05):
            kb.fbox((0, 0.07, zz), (gx1 - gx0 + 0.12, 0.13, 0.14), 'M_Trim', trim, skip=('-y',))
        for s in (-1, 1):
            kb.prism([(s * gx1, 0.0, ZT + 0.05), (s * (gx1 + 0.12), 0.0, ZT + 0.05), (0.06 * s, 0.0, top + 0.12), (0.0, 0.0, top)], (0, 0.14, 0), 'M_Trim', trim)
        # French doors: the dining nook (east) and the kitchen (west of the glass) - u is world x, mirrored on the back wall
        for (u, w) in ((7.6, 1.6), (4.35, 1.1)):
            x = U('back', u)
            kb.glass(x - w / 2 + 0.08, x + w / 2 - 0.08, FB + 0.1, FB + 2.25, 0.03)
            kb.fbox((x, 0.06, FB + 1.17), (0.08, 0.08, 2.2), 'M_Trim', trim, skip=('-y',))
            for s in (-1, 1):
                kb.fbox((x + s * w / 2, 0.06, FB + 1.17), (0.12, 0.12, 2.35), 'M_Trim', trim, skip=('-y',))
            kb.fbox((x, 0.06, FB + 2.33), (w + 0.24, 0.12, 0.14), 'M_Trim', trim, skip=('-y',))
            for k in range(1, 4):
                kb.fbox((x, 0.08, FB + 0.1 + k * 0.54), (w - 0.2, 0.04, 0.04), 'M_Trim', trim, skip=('-y',))
            lantern(kb, x + (w / 2 + 0.35), FB + 2.0, 0.0)
        win(U('back', -8.4), FB + 0.75, 1.5, 1.8, mull=(3, 2))
        win(U('back', -6.2), FB + 0.75, 0.9, 1.8, mull=(1, 2))
        # upstairs: balcony doors (Grace's room looks over the water), the north bedroom, the wing's attic window
        x = U('back', -6.8)
        kb.glass(x - 0.75, x + 0.75, Z1 + 0.1, Z1 + 2.3, 0.03)
        kb.fbox((x, 0.06, Z1 + 1.2), (0.08, 0.08, 2.2), 'M_Trim', trim, skip=('-y',))
        kb.fbox((x, 0.06, Z1 + 2.38), (1.75, 0.12, 0.14), 'M_Trim', trim, skip=('-y',))
        for s in (-1, 1):
            kb.fbox((x + s * 0.8, 0.06, Z1 + 1.2), (0.12, 0.12, 2.4), 'M_Trim', trim, skip=('-y',))
        win(U('back', -4.75), Z1 + 0.85, 0.8, 1.35)
        win(U('back', 4.3), Z1 + 0.85, 1.1, 1.35)
        win(U('back', (WX + HX1) / 2 + 0.1), ZW + 0.45, 1.3, 0.95, mull=(3, 1), head=False)

    kb = kb_site
    # ---- the front porch: stone deck, steps, tapered columns on stone piers, its own gable roof (01)
    px0, px1, pdep = PORCH
    pcx = (px0 + px1) / 2
    kb.rbox((pcx, pdep / 2, FB / 2), (px1 - px0, pdep, FB), 'M_Stone', stone, r=0.04, segs=1)
    kb.rbox((pcx, pdep / 2, FB - 0.03), (px1 - px0 + 0.08, pdep + 0.06, 0.08), 'M_Wood', wood('#A56E43'), r=0.02, segs=1)
    for k in range(3):
        top = FB * (3 - k) / 4
        kb.rbox((DOOR_X, pdep + (k + 0.5) * 0.32, top / 2), (2.4 - 0.08 * k, 0.34, top), 'M_Stone', shade(stone, 0.03 - 0.03 * k), r=0.03, segs=1)
    pz = FB + 2.75                               # porch beam
    for cxp in (px0 + 0.35, px1 - 0.35):
        kb.rbox((cxp, pdep - 0.3, 0.6), (0.78, 0.78, 1.2), 'M_Stone', pier, r=0.05, segs=1)                # stone pier
        kb.rbox((cxp, pdep - 0.3, 1.25), (0.86, 0.86, 0.12), 'M_Stone', shade(pier, 0.08), r=0.03, segs=1)
        kb.prism([(cxp - 0.28, pdep - 0.58, 1.3), (cxp + 0.28, pdep - 0.58, 1.3), (cxp + 0.28, pdep - 0.02, 1.3), (cxp - 0.28, pdep - 0.02, 1.3)],
                 (0, 0, 0.01), 'M_Trim', trim)
        kb.rcyl((cxp, pdep - 0.3, 1.31), 0.3, pz - 1.31, 'M_Trim', trim, n=4, r2=0.2)                       # tapered column
        kb.rbox((cxp, pdep - 0.3, pz - 0.08), (0.5, 0.5, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    kb.rbox((pcx, pdep - 0.3, pz + 0.12), (px1 - px0 + 0.3, 0.32, 0.36), 'M_Trim', trim, r=0.04, segs=1)    # beam
    for cxp in (px0 + 0.1, px1 - 0.1):
        kb.rbox((cxp, pdep / 2 - 0.15, pz + 0.12), (0.22, pdep - 0.3, 0.3), 'M_Trim', trim, r=0.03, segs=1)
    kb.fbox((pcx, pdep / 2 - 0.15, pz + 0.3), (px1 - px0, pdep - 0.3, 0.04), 'M_Wood', wood('#C69A6A'))       # beadboard ceiling
    zp = gable_roof(kb, pcx, pdep / 2 - 0.3, pdep + 0.6, px1 - px0, pz + 0.3, 0.42, roof, rng, rot=math.pi / 2, oe=0.4, og=0.5,
                    course=course, fill=trim, fill_mat='M_Trim', barge=trim, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True))
    for gx in (pcx - 1.2, pcx, pcx + 1.2):                                                                  # gable sticks
        kb.fbox((gx, pdep + 0.36, pz + 0.3 + (zp - pz - 0.3) * (1 - abs(gx - pcx) / ((px1 - px0) / 2)) / 2),
                (0.12, 0.1, (zp - pz - 0.3) * (1 - abs(gx - pcx) / ((px1 - px0) / 2))), 'M_Trim', trim)
    for s in (-1, 1):                                                                                         # brackets
        kb.prism([(pcx + s * ((px1 - px0) / 2 - 0.1), pdep + 0.3, pz + 0.1), (pcx + s * ((px1 - px0) / 2 - 0.1), pdep + 0.3, pz + 0.26),
                  (pcx + s * ((px1 - px0) / 2 + 0.45), pdep + 0.3, pz + 0.55), (pcx + s * ((px1 - px0) / 2 + 0.3), pdep + 0.3, pz + 0.55)], (0, 0.12, 0), 'M_Trim', trim)
    # the front door: navy, nine lites, a glazed side light, brass, lanterns, a mat, hanging baskets, a potted plant
    dw, dh = 1.05, 2.3
    kb.rbox((DOOR_X, 0.02, FB + dh / 2), (dw, 0.08, dh), 'M_Paint', navy, r=0.02, segs=1)
    kb.glass(DOOR_X - 0.36, DOOR_X + 0.36, FB + 1.3, FB + 2.05, 0.08, 'M_ShopWindow')                # SidneyGraceHouse finds the door by it
    for k in (1, 2):
        kb.fbox((DOOR_X - 0.36 + k * 0.24, 0.09, FB + 1.67), (0.04, 0.03, 0.75), 'M_Paint', shade(navy, -0.1))
        kb.fbox((DOOR_X, 0.09, FB + 1.3 + k * 0.25), (0.72, 0.03, 0.04), 'M_Paint', shade(navy, -0.1))
    for zz in (FB + 0.3, FB + 0.75):
        kb.rbox((DOOR_X, 0.07, zz + 0.2), (0.75, 0.03, 0.36), 'M_Paint', shade(navy, 0.08), r=0.01, segs=1)
    kb.sphere((DOOR_X + 0.38, 0.12, FB + 1.05), 0.045, 'M_Metal', hexc('#D9B45A'), subdiv=1)
    sl = DOOR_X - 1.0                                                                                       # side light
    kb.glass(sl - 0.3, sl + 0.3, FB + 0.25, FB + 2.2, 0.03, 'M_ShopWindow')
    for zz in (FB + 0.9, FB + 1.55):
        kb.fbox((sl, 0.07, zz), (0.6, 0.04, 0.04), 'M_Trim', trim)
    for (cx, w) in ((DOOR_X, dw), (sl, 0.6)):
        for s in (-1, 1):
            kb.fbox((cx + s * (w / 2 + 0.07), 0.06, FB + 1.2), (0.14, 0.12, 2.42), 'M_Trim', trim, skip=('-y',))
        kb.rbox((cx, 0.08, FB + 2.42), (w + 0.36, 0.16, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    for lx in (sl - 0.6, DOOR_X + 0.85):
        lantern(kb, lx, FB + 1.75, 0.0)
    kb.rbox((DOOR_X, 0.55, FB + 0.01), (1.2, 0.7, 0.02), 'M_Canvas', hexc('#8C6E52'), r=0.01, segs=1)       # door mat
    pinks = ['#F28AB2', '#F6A7C6', '#E86F9E', '#FFFFFF']
    blues = ['#7FA4E6', '#98B6F0', '#A99AE8', '#6E8FD8']
    for hx in (px0 + 1.2, px1 - 1.2):
        hanging_basket(kb, hx, pz - 0.15, pdep - 0.45, rng)
        flowers_on(kb, [(hx + math.cos(a) * 0.2, pdep - 0.45 + 0.45 + math.sin(a) * 0.2, pz - 0.6) for a in (0.2, 1.4, 2.6, 3.8, 5.0)], rng, r=0.08, cols=pinks + blues)
    potted_plant(kb, DOOR_X + 1.2, 0.6, FB, rng, h=1.0, kind='flowers')

    # ---- the back: balcony on stone-pier columns over the terrace (02), the stone terrace and its furniture
    bx0, bx1, bdep = HX0, -3.8, 2.2
    kb.rbox(((bx0 + bx1) / 2, -HD - bdep / 2, Z1 - 0.12), (bx1 - bx0, bdep, 0.24), 'M_Trim', trim, r=0.04, segs=1)
    for xx in (bx0 + 0.25, (bx0 + bx1) / 2, bx1 - 0.25):
        kb.rbox((xx, -HD - bdep + 0.3, 0.55), (0.6, 0.6, 0.8), 'M_Stone', pier, r=0.04, segs=1)
        kb.rbox((xx, -HD - bdep + 0.3, (0.95 + Z1 - 0.24) / 2), (0.3, 0.3, Z1 - 0.24 - 0.95), 'M_Trim', trim, r=0.03, segs=1)
    railing(kb, (bx0, -HD - bdep + 0.08), (bx1, -HD - bdep + 0.08), Z1, 1.0, trim, mat='M_Trim', spacing=0.2)
    railing(kb, (bx1 - 0.06, -HD - 0.1), (bx1 - 0.06, -HD - bdep + 0.08), Z1, 1.0, trim, mat='M_Trim', spacing=0.2)
    railing(kb, (bx0 + 0.06, -HD - 0.1), (bx0 + 0.06, -HD - bdep + 0.08), Z1, 1.0, trim, mat='M_Trim', spacing=0.2)
    for k in range(2):
        flower_box(kb, -8.6 + k * 2.6, Z1 + 1.1, -HD - bdep - 0.12, 1.2, rng, boxcol=trim)
    tx0, tx1, ty0 = PATIO
    TZ = 0.3
    kb.rbox(((tx0 + tx1) / 2, (ty0 - HD) / 2, TZ / 2), (tx1 - tx0, -HD - ty0, TZ), 'M_Stone', through('M_Stone', '#CBBFAE'), r=0.04, segs=1)
    # flagstones on top
    yy = -HD - 0.1
    row = 0
    while yy > ty0 + 0.4:
        xx = tx0 + 0.1 + (0.35 if row % 2 else 0)
        while xx < tx1 - 0.4:
            w = rng.uniform(0.7, 1.1)
            kb.fbox((xx + w / 2, yy - 0.35, TZ + 0.005), (w - 0.06, 0.64, 0.02), 'M_Stone', shade(through('M_Stone', '#D4C8B6'), rng.uniform(-0.06, 0.05)))
            xx += w
        yy -= 0.7; row += 1
    for k in range(2):                                                                                       # steps down to the lawn
        kb.rbox((0, ty0 - 0.2 - k * 0.32, TZ * (2 - k) / 3 / 2 + 0.0), (3.2, 0.34, TZ * (2 - k) / 3), 'M_Stone', stone, r=0.03, segs=1)
    for k in range(2):                                                                                       # door steps up to the floor
        for u in (7.6, 4.35):
            kb.rbox((u, -HD - 0.25 - k * 0.3, TZ + (FB - TZ) * (2 - k) / 3 / 2), (1.9, 0.32, (FB - TZ) * (2 - k) / 3 + 0.02), 'M_Stone', stone, r=0.03, segs=1)
    # dining (west): a table, six chairs and a parasol; lounge (east): sofas round a fire pit
    teak = wood('#A7743F')
    dcx, dcy = -6.6, -15.9
    kb.rbox((dcx, dcy, TZ + 0.72), (2.2, 1.0, 0.07), 'M_Wood', teak, r=0.02, segs=1)
    for s1 in (-1, 1):
        for s2 in (-1, 1):
            kb.fbox((dcx + s1 * 0.95, dcy + s2 * 0.4, TZ + 0.36), (0.07, 0.07, 0.72), 'M_Wood', teak)
    for (cx, cy, yaw) in ((dcx - 0.65, dcy + 0.8, 0), (dcx + 0.65, dcy + 0.8, 0), (dcx - 0.65, dcy - 0.8, 1), (dcx + 0.65, dcy - 0.8, 1), (dcx - 1.45, dcy, 2), (dcx + 1.45, dcy, 3)):
        kb.rbox((cx, cy, TZ + 0.45), (0.5, 0.5, 0.06), 'M_Wood', teak, r=0.02, segs=1)
        bxo, byo = {0: (0, 0.24), 1: (0, -0.24), 2: (-0.24, 0), 3: (0.24, 0)}[yaw]
        kb.fbox((cx + bxo, cy + byo, TZ + 0.75), (0.5 if yaw < 2 else 0.06, 0.06 if yaw < 2 else 0.5, 0.6), 'M_Wood', teak)
        for s1 in (-1, 1):
            for s2 in (-1, 1):
                kb.fbox((cx + s1 * 0.2, cy + s2 * 0.2, TZ + 0.22), (0.05, 0.05, 0.44), 'M_Wood', teak)
    parasol(kb, dcx, dcy, TZ, hexc('#F4EEE0'), rng, r=1.5)
    lcx, lcy = 5.6, -15.8
    kb.rcyl((lcx, lcy, TZ), 0.55, 0.38, 'M_Stone', through('M_Stone', '#8F8678'), n=12)
    kb.rcyl((lcx, lcy, TZ + 0.38), 0.4, 0.05, 'M_LampGlow', hexc('#FFB45A'), n=12)
    wicker = hexc('#8B6A4A')
    cush = hexc('#F2EEE6')
    for (cx, cy, w, d) in ((lcx, lcy - 1.25, 2.2, 0.8), (lcx - 1.45, lcy, 0.8, 1.4), (lcx + 1.45, lcy, 0.8, 1.4)):
        kb.rbox((cx, cy, TZ + 0.22), (w, d, 0.44), 'M_Wicker', wicker, r=0.06, segs=1)
        kb.rbox((cx, cy, TZ + 0.5), (w - 0.12, d - 0.12, 0.14), 'M_Canvas', cush, r=0.06, segs=1)
        bo = (0, -d / 2 + 0.1) if w > d else ((-w / 2 + 0.1 if cx < lcx else w / 2 - 0.1), 0)
        kb.rbox((cx + bo[0], cy + bo[1], TZ + 0.68), (w if w > d else 0.2, 0.2 if w > d else d, 0.5), 'M_Wicker', wicker, r=0.06, segs=1)
    for (px, py) in ((tx0 + 0.5, -HD - 0.6), (tx1 - 0.5, -HD - 0.6), (-2.2, ty0 + 0.5), (2.2, ty0 + 0.5)):
        kb.rcyl((px, py, TZ), 0.32, 0.5, 'M_Paint', hexc('#C9805C'), n=10, r2=0.38)
        npc_like_hydrangea(kb, px, py - 0.05, TZ + 0.35, rng, blues if px < 0 else pinks, r=0.4)

    # =========================================================== the garage with Maria's flat above it (03)
    gx0, gx1, gy0, gy1 = G
    gcx, gw = (gx0 + gx1) / 2, gx1 - gx0
    gcy, gd = (gy0 + gy1) / 2, gy1 - gy0
    cream = through('M_Siding', '#EFE6D4')
    kb.rbox((gcx, gcy, 0.12), (gw + 0.12, gd + 0.12, 0.24), 'M_Stone', found, r=0.03, segs=1)
    walls(gx0, gx1, gy0, gy1, 0.1, GZ, cream)
    doors = [gx0 + gw * (k + 0.5) / 3 for k in range(3)]
    for x in doors:                                                     # carriage doors: panels, a row of lites, trim
        kb.rbox((x, gy1 + 0.02, 0.1 + 1.15), (2.55, 0.08, 2.3), 'M_Paint', navy, r=0.02, segs=1)
        for k in range(4):
            kb.glass(x - 1.2 + k * 0.6 + 0.06, x - 1.2 + (k + 1) * 0.6 - 0.06, 1.85, 2.2, gy1 + 0.07, 'M_ShopWindow')
        for zz in (0.55, 1.15):
            for k in range(2):
                kb.rbox((x - 0.62 + k * 1.24, gy1 + 0.07, zz), (1.1, 0.03, 0.42), 'M_Paint', shade(navy, 0.07), r=0.01, segs=1)
        for s in (-1, 1):
            kb.fbox((x + s * 1.35, gy1 + 0.06, 1.3), (0.16, 0.12, 2.55), 'M_Trim', trim, skip=('-y',))
        kb.fbox((x, gy1 + 0.06, 2.5), (2.86, 0.12, 0.16), 'M_Trim', trim, skip=('-y',))
    for lx in [gx0 + 0.3] + [(doors[k] + doors[k + 1]) / 2 for k in range(2)] + [gx1 - 0.3]:
        lantern(kb, lx, 2.25, gy1)
    # a pent roof over the doors, the flat's slate-blue upper storey, its front gable with two flower-box windows
    _facet(kb, (gx0 - 0.3, gy1 + 0.75, GZ - 0.05), (gx1 + 0.3, gy1 + 0.75, GZ - 0.05), (gx1 + 0.3, gy1 - 0.2, GZ + 0.45), (gx0 - 0.3, gy1 - 0.2, GZ + 0.45),
           roof, 0.14, 0.4, rng, rows=not kb.cheap)
    ux0, ux1, uy0, uy1 = gx0 + 0.6, gx1 - 0.6, gy0 + 0.3, gy1 - 0.45
    walls(ux0, ux1, uy0, uy1, GZ - 0.1, GZ + 2.1, slate)
    zg = gable_roof(kb, (ux0 + ux1) / 2, (uy0 + uy1) / 2, uy1 - uy0, ux1 - ux0, GZ + 2.1, 0.72, roof, rng, rot=math.pi / 2, oe=0.6, og=0.6,
                    course=course, fill=slate, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim')
    ucx = (ux0 + ux1) / 2
    for s in (-1, 1):
        kb.prism([(ucx + s * ((ux1 - ux0) / 2 - 0.05), uy1 + 0.1, GZ + 1.5), (ucx + s * ((ux1 - ux0) / 2 - 0.05), uy1 + 0.1, GZ + 1.66),
                  (ucx + s * ((ux1 - ux0) / 2 + 0.45), uy1 + 0.1, GZ + 2.05), (ucx + s * ((ux1 - ux0) / 2 + 0.3), uy1 + 0.1, GZ + 2.05)], (0, 0.14, 0), 'M_Trim', trim)
    kb.rbox((ucx, uy1 + 0.4, GZ + 2.6), (0.16, 0.8, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    with kb.at(T(0, uy1, 0)):
        for wx in (ucx - 1.9, ucx + 1.9):
            win(wx, GZ + 0.55, 1.35, 1.35, box=wood('#8F5C3A'))
    # the side deck (west, upstairs) and the outside stair up to it from the driveway (03: on the right)
    dx0, dx1, dy0, dy1 = gx0 - 1.6, ux0, uy0, uy0 + 3.0
    kb.rbox(((dx0 + dx1) / 2, (dy0 + dy1) / 2, GZ - 0.08), (dx1 - dx0, dy1 - dy0, 0.16), 'M_Wood', wood('#C69A6A'), r=0.02, segs=1)
    for (xx, yy) in ((dx0 + 0.1, dy0 + 0.1), (dx0 + 0.1, dy1 - 0.1)):
        kb.rbox((xx, yy, GZ / 2), (0.16, 0.16, GZ), 'M_Trim', trim, r=0.02, segs=1)
    railing(kb, (dx0 + 0.05, dy0 + 0.05), (dx0 + 0.05, dy1 - 0.05), GZ, 1.0, trim, mat='M_Trim', spacing=0.22)
    railing(kb, (dx0 + 0.05, dy0 + 0.05), (gx0 - 0.05, dy0 + 0.05), GZ, 1.0, trim, mat='M_Trim', spacing=0.22)
    kb.rbox((ux0 - 0.02, dy0 + 1.6, GZ + 1.05), (0.08, 0.95, 2.1), 'M_Paint', navy, r=0.02, segs=1)          # the flat's door
    with kb.at(T(ux0, 0, 0) @ Rz(math.pi / 2)):
        kb.glass((dy0 + 1.6) - 0.3, (dy0 + 1.6) + 0.3, GZ + 1.3, GZ + 1.9, 0.06, 'M_ShopWindow')
    nst = 16
    sx0, sx1 = gx0 - 1.55, gx0 - 0.4
    for k in range(nst):
        z = GZ * (k + 1) / nst
        yy = gy1 - 0.4 - k * 0.3
        kb.rbox(((sx0 + sx1) / 2, yy, z - 0.04), (sx1 - sx0, 0.32, 0.08), 'M_Wood', wood('#B88A5A'), r=0.01, segs=1)
    for xs in (sx0 + 0.04, sx1 - 0.04):
        kb.prism([(xs - 0.04, gy1 - 0.1, 0.0), (xs + 0.04, gy1 - 0.1, 0.0), (xs + 0.04, dy1, GZ - 0.1), (xs - 0.04, dy1, GZ - 0.1)], (0, 0, 0.3), 'M_Trim', trim)
    for k in range(0, nst + 1, 2):                                                                      # outer handrail posts
        yy = gy1 - 0.4 - k * 0.3
        z = GZ * k / nst
        kb.fbox((sx0 + 0.04, yy, z + 0.5), (0.06, 0.06, 1.0), 'M_Trim', trim)
    kb.rod((sx0 + 0.04, gy1 - 0.4, 1.0), (sx0 + 0.04, gy1 - 0.4 - nst * 0.3, GZ + 1.0), 0.04, 'M_Trim', trim)
    potted_plant(kb, dx0 + 0.5, dy1 - 0.5, GZ, rng, h=0.9, kind='flowers')

    # =========================================================== the garden
    # the driveway: from the three doors, narrowing in a curve to the lot front (01); pavers edge it
    def ribbon(left, right, z, mat, col, w_border=None, bcol=None):
        """A paved strip from cross sections [(xl, y)], [(xr, y)] (front to back), with an optional border band."""
        for i in range(len(left) - 1):
            a, b = left[i], left[i + 1]
            c, d = right[i + 1], right[i]
            kb.face([(a[0], a[1], z), (d[0], d[1], z), (c[0], c[1], z), (b[0], b[1], z)], mat, col, out=(0, 0, 1))
            if w_border:
                for (p, q, sgn) in ((a, b, -1), (d, c, 1)):
                    kb.face([(p[0], p[1], z + 0.005), (p[0] + sgn * w_border, p[1], z + 0.005), (q[0] + sgn * w_border, q[1], z + 0.005), (q[0], q[1], z + 0.005)],
                            mat, bcol, out=(0, 0, 1))
    n = 8
    left, right = [], []
    for i in range(n + 1):
        f = i / n                                       # 0 at the lot front, 1 at the garage
        y = LOT_FRONT - f * (LOT_FRONT - gy1)
        e = f * f * (3 - 2 * f)
        left.append((DRIVE[0] + (gx0 + 0.1 - DRIVE[0]) * e, y))
        right.append((DRIVE[1] + (gx1 - 0.1 - DRIVE[1]) * e, y))
    ribbon(left, right, LZ + 0.02, 'M_Pavers', drive_c, w_border=0.35, bcol=border)
    kb.face([(gx0, gy1, LZ + 0.02), (gx1, gy1, LZ + 0.02), (gx1, gy1 - 0.1, LZ + 0.02), (gx0, gy1 - 0.1, LZ + 0.02)], 'M_Pavers', drive_c, out=(0, 0, 1))
    # the front walk: gate -> porch steps, and a curved walk from the porch to the driveway (01)
    ribbon([(GATE[0], LOT_FRONT), (GATE[0] + 0.1, PORCH[2] + 0.95)], [(GATE[1], LOT_FRONT), (GATE[1] - 0.1, PORCH[2] + 0.95)], LZ + 0.025, 'M_Pavers', pavers, 0.2, border)
    walk = []
    for i in range(9):
        f = i / 8
        x = DOOR_X - 1.4 - f * (DOOR_X - 1.4 - (DRIVE[1] + 0.8))
        y = PORCH[2] + 0.55 + 1.3 * math.sin(f * math.pi) * 0.6
        walk.append((x, y))
    ribbon([(p[0], p[1] + 0.6) for p in walk], [(p[0], p[1] - 0.6) for p in walk], LZ + 0.024, 'M_Pavers', pavers)
    # stepping stones: past the west end of the house to the terrace, and in the kitchen garden
    for k in range(10):
        kb.rcyl((-10.9 + rng.uniform(-0.15, 0.15), -2.5 - k * 1.45, LZ), 0.36, 0.04, 'M_Stone', shade(through('M_Stone', '#CFC5B5'), rng.uniform(-0.05, 0.05)), n=8)

    # the picket fence: cream pickets, square posts with caps (01), along the street and the promenade side
    def fence(a, b, h=1.0, post_every=2.4, gaps=()):
        a = Vector((a[0], a[1], 0)); b = Vector((b[0], b[1], 0))
        d = b - a; L = d.length; u = d / L
        ang = math.atan2(d.y, d.x)
        def open_at(s):
            return any(g0 < s < g1 for (g0, g1) in gaps)
        s = 0.0
        runs = []
        cur = None
        step = 0.13
        while s <= L + 1e-6:
            if open_at(s):
                if cur is not None:
                    runs.append((cur, s - step)); cur = None
            elif cur is None:
                cur = s
            s += step
        if cur is not None:
            runs.append((cur, L))
        for (s0, s1) in runs:
            if s1 - s0 < 0.1:
                continue
            m = a + u * ((s0 + s1) / 2)
            for zz in (0.3, h - 0.25):
                kb.fbox((m.x, m.y, LZ + zz), (s1 - s0, 0.05, 0.07), 'M_Trim', trim, rot=ang)
            k = 0
            p = s0
            while p <= s1 + 1e-6:
                q = a + u * p
                kb.fbox((q.x, q.y, LZ + (h - 0.08) / 2), (0.075, 0.03, h - 0.08), 'M_Trim', trim, rot=ang)
                kb.prism([(q.x - u.x * 0.037, q.y - u.y * 0.037, LZ + h - 0.08), (q.x + u.x * 0.037, q.y + u.y * 0.037, LZ + h - 0.08),
                          (q.x, q.y, LZ + h)], (-u.y * 0.03, u.x * 0.03, 0), 'M_Trim', trim)
                p += step
            nposts = max(1, int(round((s1 - s0) / post_every)))
            for j in range(nposts + 1):
                q = a + u * (s0 + (s1 - s0) * j / nposts)
                big = j == 0 or j == nposts
                pw = 0.2 if big else 0.14
                kb.rbox((q.x, q.y, LZ + (h + 0.1) / 2), (pw, pw, h + 0.1), 'M_Trim', trim, r=0.02, segs=1)
                kb.prism([(q.x - pw / 2 - 0.03, q.y - pw / 2 - 0.03, LZ + h + 0.1), (q.x + pw / 2 + 0.03, q.y - pw / 2 - 0.03, LZ + h + 0.1),
                          (q.x + pw / 2 + 0.03, q.y + pw / 2 + 0.03, LZ + h + 0.1), (q.x - pw / 2 - 0.03, q.y + pw / 2 + 0.03, LZ + h + 0.1)], (0, 0, 0.05), 'M_Trim', trim)
                kb.prism([(q.x - pw / 2, q.y - pw / 2, LZ + h + 0.15), (q.x + pw / 2, q.y - pw / 2, LZ + h + 0.15), (q.x + pw / 2, q.y + pw / 2, LZ + h + 0.15),
                          (q.x - pw / 2, q.y + pw / 2, LZ + h + 0.15)], (0, 0, 0.1), 'M_Trim', trim)
    fy = LOT_FRONT - 0.25
    fence((x0 + 0.1, fy), (x1 - 0.1, fy), gaps=((DRIVE[0] - x0 - 0.1, DRIVE[1] - x0 - 0.1), (GATE[0] - x0 - 0.1, GATE[1] - x0 - 0.1)))
    fence((x1 - 0.1, fy), (x1 - 0.1, y0 + 0.4))
    # the open gate leaf, swung in against the fence
    kb.fbox((GATE[1] + 0.08, fy - 0.75, LZ + 0.5), (0.04, 1.5, 0.85), 'M_Trim', trim)

    # flower borders: hydrangeas, roses, lavender and white flowers under the windows and along the fence (01)
    whites = ['#FFFFFF', '#FFF6E2', '#F8F1FF']
    lav = ['#9C7FD6', '#B49AF0', '#8C6FC8']

    def lavender(x, y, z=LZ):
        kb.blob((x, y, z + 0.18), 0.3, hexc('#7FA36A'), scale=(1.1, 0.9, 0.7))
        for k in range(6):
            a = k * 1.05 + rng.uniform(-0.2, 0.2)
            px, py = x + math.cos(a) * 0.18, y + math.sin(a) * 0.15
            kb.rod((px, py, z + 0.2), (px, py, z + 0.55), 0.035, 'M_LeafBlob', hexc(rng.choice(lav)), n=4)

    def bed(xa, xb, ya, yb, z=LZ):
        kb.rbox(((xa + xb) / 2, (ya + yb) / 2, z + 0.03), (xb - xa, yb - ya, 0.08), 'M_Paint', hexc('#6B4A35'), r=0.03, segs=1)

    bed(HX0, -0.2, 0.15, 1.9)                                    # west of the porch: a deep border, two rows (01)
    bed(px1 + 0.15, HX1, 0.15, 1.9)
    xx = HX0 + 0.45
    k = 0
    while xx < -0.5:                                             # the back row: big hydrangeas and roses under the windows
        if k % 3 == 2:
            npc_like_shrub(kb, xx, 0.6, LZ, 0.42, rng, flowers=pinks)
        else:
            npc_like_hydrangea(kb, xx, 0.6, LZ, rng, blues if k % 2 == 0 else pinks, r=0.5, heads=6)
        xx += 0.95; k += 1
    xx = HX0 + 0.9
    k = 0
    while xx < -0.8:                                             # the front row: lavender, white and pink flowers
        if k % 3 == 0:
            lavender(xx, 1.45)
        else:
            npc_like_shrub(kb, xx, 1.45, LZ, 0.28, rng, g='#6DB55A', flowers=whites if k % 3 == 1 else ['#F59AB5', '#FFD45E'])
        xx += 0.8; k += 1
    for (bx, by, cols, r) in ((px1 + 0.7, 0.6, pinks, 0.5), (px1 + 1.6, 0.6, blues, 0.5), (px1 + 0.9, 1.45, whites, 0.34), (HX1 - 0.4, 1.4, blues, 0.4)):
        npc_like_hydrangea(kb, bx, by, LZ, rng, cols, r=r, heads=6)
    # climbing roses up the porch's stone piers and columns (01)
    for cxp in (px0 + 0.35, px1 - 0.35):
        vine(kb, cxp + 0.45, pdep - 0.3, LZ + 0.3, pz - 0.2, rng, flower_cols=('#F59AB5', '#FF6F91', '#FFFFFF'), wiggle=0.08, step=0.38, r=0.2, axis=(0, 1, 0), out=(1, 0, 0))
    lavender(px1 - 0.1 + 0.0, PORCH[2] + 0.7)
    lavender(px0 + 0.3, PORCH[2] + 0.7)
    for (bx, by, r) in ((px1 + 0.5, 2.3, 0.45), (px0 - 0.6, 2.2, 0.4), (-9.0, 2.0, 0.5)):
        kb.sphere((bx, by, LZ + r * 0.4), r, 'M_Stone', shade(through('M_Stone', '#B7AFA3'), rng.uniform(-0.05, 0.05)), subdiv=1, scale=(1.3, 1.0, 0.75))
    # along the front fence inside: flower borders either side of the gate and of the drive
    for (xa, xb) in ((DRIVE[1] + 0.6, GATE[0] - 0.4), (GATE[1] + 1.2, x1 - 0.6), (x0 + 0.6, DRIVE[0] - 0.6)):      # (the mailbox stands at GATE[1] + 0.8)
        bed(xa, xb, fy - 1.0, fy - 0.15)
        xx = xa + 0.35
        while xx < xb - 0.3:
            c = rng.random()
            if c < 0.4:
                npc_like_hydrangea(kb, xx, fy - 0.55, LZ, rng, rng.choice([blues, pinks, whites]), r=0.4, heads=6)
            elif c < 0.65:
                npc_like_shrub(kb, xx, fy - 0.55, LZ, 0.34, rng, flowers=pinks if rng.random() < 0.5 else ['#FFD45E', '#FFFFFF'])
            elif c < 0.85:
                lavender(xx, fy - 0.55)
            else:
                npc_like_shrub(kb, xx, fy - 0.55, LZ, 0.32, rng, g='#6DB55A', flowers=whites)
            xx += rng.uniform(0.6, 0.8)
    # a little evergreen cone beside the porch (01), boulders by the drive
    for (cx, cy) in ((px1 + 1.2, 2.4),):
        kb.rcyl((cx, cy, LZ), 0.45, 2.2, 'M_LeafBlob', hexc('#4F8E4A'), n=8, r2=0.05)
    for (bx, by, r) in ((DRIVE[1] + 0.6, 4.5, 0.5), (DRIVE[0] - 0.5, 3.8, 0.45), (gx1 + 0.6, gy1 + 1.2, 0.4)):
        kb.sphere((bx, by, LZ + r * 0.4), r, 'M_Stone', shade(through('M_Stone', '#B7AFA3'), rng.uniform(-0.05, 0.05)), subdiv=1, scale=(1.3, 1.0, 0.75))

    # the back garden: hydrangea beds along the terrace, boulders (02), a bench and a birdbath on the lawn
    bed(tx0, -2.0, ty0 - 1.0, ty0 - 0.1)
    bed(2.0, tx1, ty0 - 1.0, ty0 - 0.1)
    for xx in [tx0 + 0.6 + k * 1.2 for k in range(7)] + [2.6 + k * 1.2 for k in range(7)]:
        if rng.random() < 0.55:
            npc_like_hydrangea(kb, xx, ty0 - 0.55, LZ, rng, rng.choice([blues, pinks, whites]), r=0.42)
        elif rng.random() < 0.5:
            lavender(xx, ty0 - 0.55)
        else:
            npc_like_shrub(kb, xx, ty0 - 0.55, LZ, 0.34, rng, flowers=['#F58FB0', '#FFD45E'])
    for (bx, by, r) in ((-4.5, -21.6, 0.7), (-3.4, -22.3, 0.5), (6.5, -22.0, 0.65), (8.8, -20.4, 0.5), (0.6, -23.2, 0.45)):
        kb.sphere((bx, by, LZ + r * 0.35), r, 'M_Stone', shade(through('M_Stone', '#ADA597'), rng.uniform(-0.05, 0.05)), subdiv=1, scale=(1.35, 1.1, 0.75))
    kb.rbox((1.5, -22.2, LZ + 0.45), (1.6, 0.45, 0.06), 'M_Wood', teak, r=0.02, segs=1)                        # bench
    kb.rbox((1.5, -22.42, LZ + 0.75), (1.6, 0.06, 0.5), 'M_Wood', teak, r=0.02, segs=1)
    for s in (-1, 1):
        kb.fbox((1.5 + s * 0.7, -22.2, LZ + 0.22), (0.08, 0.4, 0.44), 'M_Wood', teak)
    kb.rcyl((-1.8, -20.5, LZ), 0.16, 0.7, 'M_Stone', through('M_Stone', '#CFC6B8'), n=10, r2=0.12)           # birdbath
    kb.rcyl((-1.8, -20.5, LZ + 0.7), 0.42, 0.1, 'M_Stone', through('M_Stone', '#CFC6B8'), n=12)
    kb.rcyl((-1.8, -20.5, LZ + 0.79), 0.34, 0.02, 'M_Paint', hexc('#9CC6DE'), n=12)

    # the kitchen garden behind the garage (04): a picket fence with a rose arbour gate, raised beds, sunflowers
    vx0, vx1, vy0, vy1 = VEG
    gate_at = (vy1 + vy0) / 2
    fence((vx1, vy1), (vx0, vy1), h=0.9)
    fence((vx0, vy1), (vx0, vy0), h=0.9)
    fence((vx0, vy0), (vx1, vy0), h=0.9)
    fence((vx1, vy0), (vx1, vy1), h=0.9, gaps=((gate_at - vy0 - 0.65, gate_at - vy0 + 0.65),))
    # the arbour: two white posts each side, an arched top, climbing roses
    for s in (-1, 1):
        for dx in (-0.3, 0.3):
            kb.rbox((vx1 + dx, gate_at + s * 0.75, LZ + 1.1), (0.1, 0.1, 2.2), 'M_Trim', trim, r=0.02, segs=1)
    for k in range(9):
        a0 = math.pi * k / 9; a1 = math.pi * (k + 1) / 9
        for dx in (-0.3, 0.3):
            kb.rod((vx1 + dx, gate_at + math.cos(a0) * 0.75, LZ + 2.2 + math.sin(a0) * 0.45), (vx1 + dx, gate_at + math.cos(a1) * 0.75, LZ + 2.2 + math.sin(a1) * 0.45), 0.05, 'M_Trim', trim)
    for k in range(5):
        yy = gate_at - 0.6 + k * 0.3
        kb.fbox((vx1, yy, LZ + 2.2 + 0.42 * math.sin(math.pi * (k + 1) / 6)), (0.75, 0.05, 0.05), 'M_Trim', trim)
    for s in (-1, 1):
        vine(kb, vx1 + 0.35, gate_at + s * 0.75, LZ + 0.2, LZ + 2.3, rng, flower_cols=('#F59AB5', '#FF6F91', '#FFFFFF'), wiggle=0.1, step=0.4, r=0.2, axis=(0, 1, 0), out=(1, 0, 0))
    vine(kb, vx1 + 0.35, gate_at, LZ + 2.45, LZ + 2.75, rng, flower_cols=('#F59AB5', '#FF6F91'), wiggle=0.6, step=0.12, r=0.22, axis=(0, 1, 0), out=(0, 0, 1))
    # gravel paths and six raised beds
    kb.rbox(((vx0 + vx1) / 2, gate_at, LZ + 0.01), (vx1 - vx0 - 0.4, 1.1, 0.03), 'M_Gravel', through('M_Gravel', '#CDBFA8'), r=0.01, segs=1)
    for i in range(3):
        for j in (-1, 1):
            cx = vx0 + 1.6 + i * 3.3
            cy = gate_at + j * 2.6
            kb.rbox((cx, cy, LZ + 0.22), (2.6, 1.3, 0.44), 'M_Wood', wood('#A9743F'), r=0.03, segs=1)
            kb.rbox((cx, cy, LZ + 0.42), (2.45, 1.15, 0.06), 'M_Paint', hexc('#5C3F2C'), r=0.02, segs=1)
            crop = (i + (j > 0)) % 3
            for k in range(4):
                px = cx - 0.9 + k * 0.6
                if crop == 0:                                         # tomatoes on stakes
                    kb.rod((px, cy, LZ + 0.44), (px, cy, LZ + 1.3), 0.025, 'M_Wood', wood('#B88A5A'), n=4)
                    kb.blob((px, cy, LZ + 0.95), 0.26, hexc('#5E9E48'), scale=(1, 1, 1.5))
                    for q in range(3):
                        kb.sphere((px + rng.uniform(-0.18, 0.18), cy + 0.2, LZ + 0.75 + q * 0.18), 0.07, 'M_LeafBlob', hexc('#E2452F'), subdiv=0)
                elif crop == 1:                                       # lettuces and cabbages
                    for q in (-0.3, 0.3):
                        kb.blob((px, cy + q, LZ + 0.55), 0.2, hexc(rng.choice(['#8BCB5A', '#6FB04E', '#A7D46E'])), scale=(1, 1, 0.7))
                else:                                                 # beans up a cane wigwam
                    kb.blob((px, cy, LZ + 0.7), 0.24, hexc('#4F9A46'), scale=(0.9, 0.9, 1.6))
    for k in range(6):                                                # sunflowers along the back fence
        sx = vx0 + 0.8 + k * 1.8
        sy = vy0 + 0.5
        kb.rod((sx, sy, LZ), (sx, sy, LZ + 1.9), 0.035, 'M_LeafBlob', hexc('#5E9E48'), n=4)
        kb.rcyl((sx, sy + 0.05, LZ + 1.95), 0.26, 0.06, 'M_LeafBlob', hexc('#F4C21E'), n=10, axis='y')
        kb.rcyl((sx, sy + 0.09, LZ + 1.95), 0.12, 0.04, 'M_LeafBlob', hexc('#6B4226'), n=8, axis='y')
        kb.blob((sx + 0.15, sy, LZ + 1.0), 0.16, hexc('#5E9E48'), scale=(1.4, 0.6, 0.5))
    kb.rcyl((vx1 - 1.1, gate_at + 0.9, LZ), 0.16, 0.26, 'M_PaintedMetal', hexc('#8FB3A0'), n=10)           # watering can
    kb.rod((vx1 - 1.1, gate_at + 0.9, LZ + 0.2), (vx1 - 1.45, gate_at + 0.9, LZ + 0.4), 0.025, 'M_PaintedMetal', hexc('#8FB3A0'))

    o = kb_site.obj(name)
    body = kb_body.obj(name + '_body', parent=o)
    meta = dict(w=round(HX1 - HX0, 2), d=round(HD, 2), h=round(zr + 1.0, 2), eave=round(ZT, 2), porch=round(PORCH[2] + 0.96, 2),
                kind='estate', floors=2, tris=kb_tris_count(o) + kb_tris_count(body), doors=[[DOOR_X, 0.08]], named=True, venue=True, estate=True, design="Grace's House",
                site=[round(v, 2) for v in SITE], floor=FB, garage=[G[0], G[1], G[2], G[3]], drive=[DRIVE[0], DRIVE[1], round(G[3], 2)],
                back=round(HD + 4.6, 2), gate=[GATE[0], GATE[1]], terrace=[PATIO[0], PATIO[1], PATIO[2]], veg=list(VEG))
    return o, meta


# ---- little plants (as the NPC houses draw them)
def npc_like_hydrangea(kb, x, y, z, rng, cols, r=0.38, heads=5):
    g = hexc('#5E9E48')
    kb.blob((x, y, z + r * 0.75), r, shade(g, rng.uniform(-0.05, 0.05)), scale=(1.25, 1.0, 0.85))
    for k in range(heads):
        a = 2 * math.pi * k / heads + rng.uniform(-0.3, 0.3)
        kb.sphere((x + math.cos(a) * r * 0.8, y + math.sin(a) * r * 0.6, z + r * (1.05 + 0.15 * math.sin(a * 2)) + rng.uniform(-0.04, 0.06)),
                  r * 0.36, 'M_LeafBlob', hexc(rng.choice(cols)), subdiv=1)


def npc_like_shrub(kb, x, y, z, r, rng, g='#5FAE4E', flowers=None):
    kb.blob((x, y, z + r * 0.7), r, shade(hexc(g), rng.uniform(-0.06, 0.04)), scale=(1.1, 0.95, 0.85))
    if flowers:
        flowers_on(kb, [(x + math.cos(a) * r * 0.75, y + math.sin(a) * r * 0.75, z + r * (1.0 + 0.15 * (k % 2)))
                        for k, a in enumerate([0.3, 1.0, 1.7, 2.4, 2.9, 3.6, 4.4, 5.3])], rng, r=0.075, cols=flowers)


def kb_tris_count(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)
