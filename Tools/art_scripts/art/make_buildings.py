"""Storybook town architecture kit (v0.7): one consistent style for the whole town.

  cozy_shop_0..11      2-3 storey craftsman shop-houses (ref3)      - same ids/footprints as v0.6
  cozy_cottage_0..9    1.5 storey storybook cottages (ref4)           - same ids/footprints as v0.6
  cozy_far_0..5        cheap background rows of little houses        - same row widths as v0.6
  cozy_house_0..11     detached family houses, 1-2.5 storeys (ref4)  - new
  cozy_apartment_0..3  3-5 storey cream-stone apartment blocks (ref1) - new
  cozy_shoprow_0..5    extra downtown shop-houses 6-14 m wide (ref3)  - new

Origin = centre of the front wall at ground level; the front faces +Y (Unity +Z); the main
footprint is x in [-w/2, w/2], y in [-d, 0].  Porches / steps / balconies stick out in front
by meta 'porch'; shop awnings and signs overhang the pavement by meta 'awning'.

Usage:  python make_buildings.py -- <project root> [id-prefix ...]
Writes Assets/Sidney/Town/Cozy/<id>.fbx and Assets/Sidney/Resources/sidney_buildings_meta.json
"""
import sys, os, math, random, json
sys.path.insert(0, os.path.dirname(__file__))
from bldkit import *
from grace_house import grace_house

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = ARGS[0] if ARGS and not ARGS[0].startswith('cozy') else '.'
ONLY = [a for a in ARGS[1:] if not a.startswith('-')] if len(ARGS) > 1 else []
TOWN = OUT + '/Assets/Sidney/Town/Cozy/'
META = OUT + '/Assets/Sidney/Resources/sidney_buildings_meta.json'

WHITE = hexc('#FFFFFF')
CREAMTRIM = hexc('#FFF8EC')


def ground_ao(co):
    return 0.62 + 0.38 * min(1.0, max(0.0, co.z / 1.3))


def side_windows(kb, w, d, levels, frame, fmat, rng, back=True, sides=True, skip_front=1.2, wh=(1.1, 1.3), mull=(2, 1)):
    """Plain framed windows on the side walls and the back wall (cheap, never seen up close)."""
    ww, hh = wh
    for z in levels:
        if sides:
            n = max(1, int(round((d - 2 * skip_front) / 3.3)))
            for k in range(n):
                yy = -d + skip_front + (k + 0.5) * (d - 2 * skip_front) / n
                for sx in (-1, 1):
                    with kb.at(T(sx * w / 2, yy, 0) @ Rz(-sx * math.pi / 2)):
                        window(kb, 0, z, ww, hh, frame, fmat=fmat, simple=True, mull=mull)
        if back:
            n = max(1, int(round(w / 3.2)))
            for k in range(n):
                xx = -w / 2 + (k + 0.5) * w / n
                with kb.at(T(xx, -d, 0) @ Rz(math.pi)):
                    window(kb, 0, z, ww, hh, frame, fmat=fmat, simple=True, mull=mull)


def timber_gable(kb, x, y, zb, hw, pitch, timber, posts=True):
    """Exposed timber on a front gable: tie beam, collar beam and two short posts."""
    rise = hw * pitch
    kb.rbox((x, y + 0.06, zb + 0.08), (2 * hw + 0.1, 0.14, 0.2), 'M_Wood', timber, r=0.04, segs=1)
    zc = zb + rise * 0.5
    hc = hw * 0.5
    kb.rbox((x, y + 0.06, zc), (2 * hc + 0.2, 0.14, 0.18), 'M_Wood', timber, r=0.04, segs=1)
    if posts:
        for s in (-1, 1):
            px = x + s * hw * 0.62
            top = zb + (hw - abs(px - x)) * pitch - 0.05
            kb.rbox((px, y + 0.06, (zb + top) / 2), (0.16, 0.14, top - zb), 'M_Wood', timber, r=0.03, segs=1)


def porch(kb, x, pw, deck_d, base, roofc, timber, stone, rng, posts_h=2.4, pitch=0.7, nsteps=3, roof=True):
    """Covered entry porch: deck on a stone skirt, steps, stone-footed timber posts with braces
    and a little slate gable roof."""
    deck = wood('#C08A5A')
    kb.rbox((x, deck_d / 2, base - 0.08), (pw, deck_d, 0.16), 'M_Wood', deck, r=0.03, segs=1)
    if base > 0.25:
        kb.rbox((x, deck_d / 2 - 0.05, (base - 0.16) / 2), (pw - 0.12, deck_d - 0.1, base - 0.16), 'M_Stone', stone, r=0.04, segs=1)
    sw = min(1.8, pw - 0.4)
    for k in range(nsteps):
        top = base * (nsteps - k) / (nsteps + 1)
        kb.rbox((x, deck_d + (k + 0.5) * 0.32, top / 2), (sw, 0.34, top), 'M_Stone', shade(stone, 0.06 - 0.03 * k), r=0.035, segs=1)
    extent = deck_d + nsteps * 0.32
    if not roof:
        return extent
    py = deck_d - 0.2
    for s in (-1, 1):
        px = x + s * (pw / 2 - 0.17)
        kb.rbox((px, py, base + 0.2), (0.36, 0.36, 0.4), 'M_Stone', stone, r=0.05, segs=1)
        kb.rbox((px, py, base + 0.4 + posts_h / 2), (0.2, 0.2, posts_h), 'M_Wood', timber, r=0.03, segs=1)
        # brace between post and beam
        zt = base + 0.4 + posts_h
        bx = px - s * 0.42
        kb.prism([(px - s * 0.08, py - 0.06, zt - 0.5), (px - s * 0.08, py - 0.06, zt - 0.32), (bx, py - 0.06, zt - 0.08), (bx + s * 0.18, py - 0.06, zt - 0.08)], (0, 0.12, 0), 'M_Wood', timber)
    zt = base + 0.4 + posts_h
    kb.rbox((x, py, zt + 0.1), (pw + 0.2, 0.22, 0.22), 'M_Wood', timber, r=0.04, segs=1)
    for s in (-1, 1):
        kb.fbox((x + s * (pw / 2 - 0.17), py / 2, zt + 0.1), (0.16, py, 0.18), 'M_Wood', timber)
    gable_roof(kb, x, (py + 0.2) / 2 - 0.15, py + 0.5, pw + 0.1, zt + 0.21, pitch, roofc, rng, rot=math.pi / 2, oe=0.25, og=0.3,
               fill=shade(timber, 0.05), fill_mat='M_Wood', barge=timber, ends=(False, True), fill_ends=(False, True), course=0.36)
    return extent


def balcony(kb, x, bw, depth, zf, timber, rng, parasol_ok=True, posts=False, base=0.5, stone=None):
    """Timber balcony on brackets (or posts) with a railing, flower pots and a parasol."""
    floor = wood('#C08A5A')
    kb.rbox((x, depth / 2, zf - 0.09), (bw, depth, 0.18), 'M_Wood', floor, r=0.03, segs=1)
    kb.rbox((x, depth - 0.02, zf - 0.2), (bw + 0.08, 0.14, 0.16), 'M_Wood', timber, r=0.03, segs=1)
    if posts:
        for s in (-1, 1):
            px = x + s * (bw / 2 - 0.15)
            if stone is not None:
                kb.rbox((px, depth - 0.18, 0.25), (0.36, 0.36, 0.5), 'M_Stone', stone, r=0.05, segs=1)
            kb.rbox((px, depth - 0.18, (0.5 + zf - 0.2) / 2), (0.2, 0.2, zf - 0.7), 'M_Wood', timber, r=0.03, segs=1)
    else:
        for s in (-1, 1):
            px = x + s * (bw / 2 - 0.35)
            kb.prism([(px - 0.07, 0.0, zf - 1.0), (px - 0.07, 0.0, zf - 0.75), (px - 0.07, depth - 0.25, zf - 0.18), (px - 0.07, depth - 0.55, zf - 0.18)], (0.14, 0, 0), 'M_Wood', timber)
    rh = 0.95
    railing(kb, (x - bw / 2 + 0.05, depth - 0.06), (x + bw / 2 - 0.05, depth - 0.06), zf, rh, timber)
    for s in (-1, 1):
        railing(kb, (x + s * (bw / 2 - 0.05), 0.05), (x + s * (bw / 2 - 0.05), depth - 0.06), zf, rh, timber)
    kb.rbox((x - bw / 2 + 0.6, depth - 0.25, zf + rh + 0.12), (0.9, 0.24, 0.22), 'M_Wood', wood('#9A6440'), r=0.04, segs=1)
    for k in range(4):
        kb.blob((x - bw / 2 + 0.25 + k * 0.23, depth - 0.25, zf + rh + 0.27), 0.16, hexc(rng.choice(LEAF)), scale=(1, 1, 0.8))
        kb.sphere((x - bw / 2 + 0.25 + k * 0.23, depth - 0.12, zf + rh + 0.33), 0.065, 'M_LeafBlob', hexc(rng.choice(FLOWERS)), subdiv=0)
    if parasol_ok and bw > 2.2:
        parasol(kb, x + bw / 2 - 0.8, depth * 0.5, zf, hexc(rng.choice(['#F6EEDC', '#F59AB5', '#9DC7E0', '#F7DE9E'])), rng, r=0.95)
    potted_plant(kb, x - bw / 2 + 0.4, 0.4, zf, rng, h=0.8, kind='flowers')


# ======================================================================= residences (ref4)
def residence(name, seed, w, d, floors, kind='house', style=None, deck_d=None, wing=None, balc=None, lite=0):
    rng = random.Random(seed)
    full = int(floors)
    attic = floors - full > 0.01
    base = 0.5
    fh = 2.9
    knee = 0.7 if attic else 0.0
    zt = base + fh * full + knee
    wall_key = rng.choice(['cream', 'cream', 'ivory', 'butter', 'sage', 'powder', 'blush', 'peach', 'cream'])
    wallc = through('M_Plaster', WALLS[wall_key])
    timber_hex = rng.choice(TIMBERS)
    timber = wood(timber_hex)
    roofc = hexc(rng.choice(ROOFS))
    stone = through('M_Stone', rng.choice(STONE))
    white_frames = rng.random() < 0.3
    frame, fmat = (WHITE, 'M_Trim') if white_frames else (timber, 'M_Wood')
    shutters = hexc(rng.choice(SHUTTERS)) if rng.random() < 0.35 else None
    boxwhite = rng.random() < 0.5
    boxc = wood('#9A6440')
    style = style or rng.choice(['side', 'side', 'front', 'hip'])
    if style == 'side' and w < 7.9:
        style = 'front'
    pitch = 1.0 if (attic or full == 1) else 0.82
    if style == 'hip':
        pitch = min(pitch, 0.85)
    if style == 'front' and attic:
        pitch = 0.88

    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    stone_base(kb, -w / 2, w / 2, -d, 0, base, stone, rng)
    kb.rbox((0, -d / 2, base + (zt - base) / 2), (w, d, zt - base), 'M_Plaster', wallc, r=0.1, segs=2)

    # ---- facade plan
    use_wing = style == 'side' and (wing if wing is not None else True)
    if use_wing:
        ww = min(5.0, max(3.4, w * 0.42))
        ws = rng.choice([-1, 1])
        xw = ws * (w / 2 - ww / 2)
        rest = (-w / 2, w / 2 - ww) if ws > 0 else (-w / 2 + ww, w / 2)
    else:
        ww = 0; ws = 0; xw = 0
        rest = (-w / 2, w / 2)
    rw = rest[1] - rest[0]
    nr = max(1, int(round(rw / 2.8)))
    bays = [rest[0] + (i + 0.5) * rw / nr for i in range(nr)]
    if use_wing:
        door_i = (nr - 1) if ws > 0 else 0          # next to the wing
    else:
        door_i = nr // 2 if nr % 2 == 1 else rng.choice([nr // 2 - 1, nr // 2])
    xd = bays[door_i]
    if nr == 1 and not use_wing:
        xd = 0.0

    # ---- timber frame on the front: corner posts, floor beams, bay posts
    tz0 = base
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 - 0.06), 0.03, (tz0 + zt) / 2), (0.22, 0.14, zt - tz0), 'M_Wood', timber, r=0.035, segs=1)
    kb.rbox((0, 0.04, base + 0.08), (w + 0.04, 0.12, 0.18), 'M_Wood', timber, r=0.03, segs=1)
    for f in range(1, full + 1):
        zf = base + fh * f
        if zf < zt - 0.2:
            kb.rbox((0, 0.05, zf), (w + 0.06, 0.14, 0.22), 'M_Wood', timber, r=0.035, segs=1)
    kb.rbox((0, 0.05, zt - 0.1), (w + 0.1, 0.16, 0.22), 'M_Wood', timber, r=0.035, segs=1)
    if use_wing:
        bx = xw - ws * ww / 2
        kb.rbox((bx, 0.03, (tz0 + zt) / 2), (0.2, 0.12, zt - tz0), 'M_Wood', timber, r=0.03, segs=1)
    if full >= 2:
        for i in range(1, nr):
            bx = rest[0] + i * rw / nr
            if abs(bx - xd) > 1.2 or True:
                kb.rbox((bx, 0.03, base + fh + (zt - base - fh) / 2), (0.16, 0.12, zt - base - fh), 'M_Wood', timber, r=0.03, segs=1)

    # ---- ground floor
    gwz = base + 0.75
    for i, bxx in enumerate(bays):
        if i == door_i:
            continue
        window(kb, bxx, gwz, 1.35, 1.4, frame, fmat=fmat, mull=(2, 2), rng=rng, box=boxc, boxwhite=boxwhite, shutters=shutters)
    door_col = wood(rng.choice(['#9A6440', '#8F5C3A', '#A86E3E']))
    arched_door(kb, xd, base, 0.0, door_col, timber, h=2.2)
    porch_ext = 0.0
    ddeck = deck_d if deck_d is not None else (1.95 if kind == 'cottage' else rng.choice([1.3, 1.5, 1.7]))
    pw = 2.7 if rw >= 2.9 else max(2.2, rw - 0.1)
    pxx = min(max(xd, rest[0] + pw / 2 + 0.05), rest[1] - pw / 2 - 0.05) if rw > pw else xd
    if full >= 2:
        ph, pp = 2.25, 0.62
    elif attic:
        ph, pp = 2.15, 0.6
    else:
        ph, pp = 2.25, 0.7
    porch_ext = max(porch_ext, porch(kb, pxx, pw, ddeck, base, roofc, timber, stone, rng, posts_h=ph, pitch=pp))
    lantern(kb, xd + (0.95 if xd <= pxx else -0.95), base + 1.75, 0.0)
    potted_plant(kb, pxx + (pw / 2 - 0.35) * (1 if xd <= pxx else -1), ddeck * 0.55, base, rng, h=0.9, kind='bush')

    # wing ground window (big, three panes) or bay window
    if use_wing:
        bay = rng.random() < 0.4 and kind == 'house'
        if bay:
            bwid = min(ww - 0.9, 2.8)
            kb.rbox((xw, 0.35, base + 0.2), (bwid + 0.3, 0.7, 0.4), 'M_Stone', stone, r=0.04, segs=1)
            kb.rbox((xw, 0.33, base + 1.25), (bwid + 0.1, 0.66, 1.7), 'M_Plaster', wallc, r=0.06, segs=2)
            window(kb, xw, base + 0.6, bwid - 0.4, 1.35, frame, y=0.66, fmat=fmat, mull=(3, 2), rng=rng)
            hip_roof(kb, xw, 0.33, bwid + 0.1, 0.66, base + 2.1, 0.55, roofc, rng, oe=0.2, thick=0.1, course=0.3)
            porch_ext = max(porch_ext, 0.9)
        else:
            window(kb, xw, gwz, min(ww - 1.3, 2.1), 1.45, frame, fmat=fmat, mull=(3, 2), rng=rng, box=boxc, boxwhite=boxwhite)

    # ---- upper full floors
    for f in range(1, full):
        zf = base + fh * f + 0.7
        for i, bxx in enumerate(bays):
            window(kb, bxx, zf, 1.2, 1.35, frame, fmat=fmat, mull=(2, 2), rng=rng,
                   box=boxc if (i + f) % 2 == 0 and lite < 2 else None, boxwhite=boxwhite, shutters=shutters)
    want_balc = balc if balc is not None else (rng.random() < 0.55)
    if use_wing and full >= 2:
        zf = base + fh * (full - 1)
        if want_balc and floors >= 2:
            window(kb, xw, zf + 0.1, 1.1, 2.0, frame, fmat=fmat, mull=(2, 3), sill=False, mat='M_Window')
            balcony(kb, xw, ww - 0.3, 1.25, zf + 0.02, timber, rng, posts=False)
            porch_ext = max(porch_ext, 1.25)
        else:
            window(kb, xw, zf + 0.7, min(ww - 1.4, 1.8), 1.35, frame, fmat=fmat, mull=(3, 2), rng=rng, box=boxc, boxwhite=boxwhite)

    # ---- roof
    if style == 'side':
        cut = None
        if use_wing:
            cut = (xw - ww / 2 - 0.02, xw + ww / 2 + 0.02) if True else None
        zr = gable_roof_cut(kb, w, d, zt, pitch, roofc, rng, wallc, timber, cut)
        if use_wing:
            Lw = d / 2 + 0.05
            zwr = gable_roof(kb, xw, -Lw / 2, Lw, ww, zt, pitch, roofc, rng, rot=math.pi / 2, oe=0.4, og=0.4,
                             fill=wallc, barge=timber, ends=(False, True), fill_ends=(False, True))
            hwg = ww / 2
            timber_gable(kb, xw, 0.0, zt, hwg, pitch, timber, posts=False)
            gz = zt + 0.35
            if attic and want_balc and full < 2:
                zf = base + fh * full
                window(kb, xw, zf + 0.1, 1.0, min(1.9, zt + hwg * pitch - zf - 0.9), frame, fmat=fmat, mull=(2, 3), sill=False)
                balcony(kb, xw, ww - 0.3, 1.3, zf + 0.02, timber, rng, posts=True, stone=stone)
                porch_ext = max(porch_ext, 1.3)
            elif attic or full >= 2:
                window(kb, xw, gz, 1.0, min(1.25, hwg * pitch - 0.9), frame, fmat=fmat, mull=(2, 2), rng=rng,
                       box=boxc if attic else None, boxwhite=boxwhite, arch=not attic)
        # dormers over the rest bays (attic) or a single little one (2 floors)
        if attic or full == 1:
            for i, bxx in enumerate(bays):
                if lite >= 2 and nr >= 3 and i % 2 == 1:
                    continue
                if attic or i == door_i:
                    dwid = min(2.1, rw / nr - 0.3)
                    if dwid > 1.5:
                        dormer(kb, bxx, 0.0, zt, pitch, dwid, 1.7, wallc, roofc, frame, rng, fmat=fmat, box=boxc if attic else None,
                               barge=timber, boxwhite=boxwhite)
        # side gable windows
        for sx in (-1, 1):
            with kb.at(T(sx * w / 2, -d / 2, 0) @ Rz(-sx * math.pi / 2)):
                window(kb, 0, zt + 0.3, 0.9, min(1.1, (d / 2) * pitch - 1.2), frame, fmat=fmat, mull=(2, 2), simple=True)
    elif style == 'front':
        zr = gable_roof(kb, 0, -d / 2, d, w, zt, pitch, roofc, rng, rot=math.pi / 2, oe=0.45, og=0.45, fill=wallc, barge=timber)
        timber_gable(kb, 0, 0.0, zt, w / 2, pitch, timber, posts=True)
        if attic or full >= 2:
            gh = (w / 2) * pitch
            if attic and want_balc and w >= 8.5:
                zf = base + fh * full
                window(kb, 0, zf + 0.1, 1.1, min(1.9, gh - 0.4), frame, fmat=fmat, mull=(2, 3), sill=False)
                balcony(kb, 0, min(3.4, w * 0.45), 1.2, zf + 0.02, timber, rng, posts=False)
                porch_ext = max(porch_ext, 1.2)
            else:
                window(kb, 0, zt + 0.35, 1.25, min(1.4, gh * 0.5 - 0.1), frame, fmat=fmat, mull=(2, 2), rng=rng,
                       box=boxc, boxwhite=boxwhite)
        if attic:
            # a dormer on each side slope (seen from the street at an angle)
            for sx in (-1, 1):
                with kb.at(T(sx * w / 2, -d * 0.55, 0) @ Rz(-sx * math.pi / 2)):
                    dormer(kb, 0, 0.0, zt, pitch, 2.0, 1.6, wallc, roofc, frame, rng, fmat=fmat, barge=timber)
    else:  # hip
        zr = hip_roof(kb, 0, -d / 2, w, d, zt, pitch, roofc, rng)
        if attic or full == 1:
            n = 2 if (w > 9.5 and attic) else 1
            for k in range(n):
                dx = 0 if n == 1 else (-1 if k == 0 else 1) * w * 0.22
                dormer(kb, dx, 0.0, zt, pitch, 2.0, 1.6, wallc, roofc, frame, rng, fmat=fmat, box=boxc, barge=timber, boxwhite=boxwhite)
    # chimney
    cxs = rng.choice([-1, 1]) * (w / 2 - 1.2)
    if style == 'front':
        cz = zt + (w / 2 - abs(cxs) - 0.4) * pitch
        chimney(kb, cxs, -d * 0.6, cz - 0.6, zr + 0.7)
    else:
        chimney(kb, cxs, -d * 0.62, zt, zr + 0.8, mat='M_Stone' if rng.random() < 0.4 else 'M_RedBrick',
                col=shade(stone, -0.04) if rng.random() < 0.4 else None)

    # ---- sides & back
    lv = [base + 0.8 + fh * f for f in range(full)]
    side_windows(kb, w, d, lv, frame, fmat, rng)
    # back door
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        kb.rbox((w * 0.25, 0.04, base + 1.05), (0.95, 0.08, 2.1), 'M_Wood', door_col, r=0.02, segs=1)
        kb.rbox((w * 0.25, 0.45, base * 0.5), (1.4, 0.9, base), 'M_Stone', stone, r=0.04, segs=1)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(zr + 0.2, 2), eave=round(zt, 2), porch=round(porch_ext, 2), kind=kind,
                floors=floors, tris=kb_tris(o))
    return o, meta


def gable_roof_cut(kb, w, d, zt, pitch, roofc, rng, wallc, timber, cut):
    """Side-gable main roof; when cut=(xa, xb) the front slope above a front wing starts at the
    wall line instead of the eave so the wing gable reads cleanly."""
    if cut is None:
        return gable_roof(kb, 0, -d / 2, w, d, zt, pitch, roofc, rng, fill=wallc, barge=timber)
    xa, xb = cut
    zr = gable_roof(kb, 0, -d / 2, w, d, zt, pitch, roofc, rng, fill=wallc, barge=timber, front=(xa, xb))
    return zr


def kb_tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


# patch gable_roof with the optional 'front' cut (kept here so bldkit stays generic)
_gable = gable_roof


def gable_roof(kb, cx, cy, L, D, zb, pitch, col, rng, rot=0.0, oe=0.45, og=0.4, thick=0.18, course=0.44,
               fill=None, fill_mat='M_Plaster', barge=None, barge_mat='M_Wood', ends=(True, True), fill_ends=(True, True),
               ridge=True, rows=True, front=None):
    if front is None:
        return _gable(kb, cx, cy, L, D, zb, pitch, col, rng, rot, oe, og, thick, course, fill, fill_mat, barge, barge_mat, ends, fill_ends, ridge, rows)
    # build the back slope + ends with the generic roof minus its front slope, then the split front slope
    import bldkit
    hd = D / 2
    zt = zb + hd * pitch
    ze = zb - oe * pitch
    x0, x1 = -L / 2 - og, L / 2 + og
    xa, xb = front
    tcut = oe / (hd + oe)
    with kb.at(T(cx, cy, 0) @ Rz(rot)):
        A = (x0, -(hd + oe), ze); B = (x1, -(hd + oe), ze)
        bldkit._facet(kb, B, A, (x0, 0, zt), (x1, 0, zt), col, thick, course, rng)
        for (u0, u1, t0) in ((x0, xa, 0.0), (xa, xb, tcut), (xb, x1, 0.0)):
            if u1 - u0 < 0.05:
                continue
            Af = Vector((u0, hd + oe, ze)); Bf = Vector((u1, hd + oe, ze))
            Cf = Vector((u1, 0, zt)); Df = Vector((u0, 0, zt))
            bldkit._facet(kb, lerp(Af, Df, t0), lerp(Bf, Cf, t0), Cf, Df, col, thick, course, rng)
        kb.rcyl((x0 - 0.05, 0, zt + thick + 0.06), 0.15, x1 - x0 + 0.1, 'M_Paint', shade(col, -0.18), n=8, axis='x')
        for k, xs in enumerate((-L / 2, L / 2)):
            sg = -1 if k == 0 else 1
            if fill is not None:
                kb.prism([(xs, -hd, zb - 0.02), (xs, hd, zb - 0.02), (xs, 0, zt + 0.02)], (-sg * 0.3, 0, 0), fill_mat, fill)
            if barge is not None:
                xe = xs + sg * (og - 0.02)
                for s in (1, -1):
                    ye = s * (hd + oe + 0.02)
                    poly = [(xe, ye, ze - 0.12), (xe, ye, ze + 0.24), (xe, 0, zt + thick + 0.2), (xe, 0, zt + thick - 0.16)]
                    kb.prism(poly, (sg * 0.16, 0, 0), barge_mat, barge, r=0.03, segs=1)
                kb.rbox((xe + sg * 0.08, 0, zt + thick + 0.1), (0.22, 0.34, 0.34), barge_mat, barge, r=0.06, segs=1)
    return zt


def cottage(name, seed, w=None, d=None, lite=0):
    """v0.6 footprint draws kept (w, d), restyled as a ref4 storybook cottage, 1.5 storeys."""
    rng = random.Random(seed)
    w = w or rng.choice([8.0, 9.0, 10.0])
    d = d or rng.choice([8.0, 9.0])
    srng = random.Random(seed * 13 + 5)
    style = srng.choice(['side', 'side', 'front', 'side', 'hip'])
    return residence(name, seed * 31 + 7, w, d, 1.5, kind='cottage', style=style, deck_d=1.95, lite=lite)


HOUSES = [  # (w, d, floors, style)
    (8.0, 8.0, 1.5, 'front'), (9.0, 9.0, 2, 'side'), (10.0, 9.0, 1.5, 'side'), (10.0, 10.0, 2, 'hip'),
    (11.0, 9.0, 1, 'side'), (11.0, 10.0, 2, 'side'), (12.0, 10.0, 1.5, 'side'), (12.0, 11.0, 2, 'front'),
    (9.5, 11.0, 2, 'front'), (13.0, 10.0, 2, 'side'), (7.5, 9.0, 2.5, 'front'), (12.5, 12.0, 2.5, 'side'),
]


def house(name, i, lite=0):
    w, d, fl, st = HOUSES[i]
    return residence(name, 5000 + i * 17, w, d, fl, kind='house', style=st, lite=lite)


# ======================================================================= shop-houses (ref3)
def shopfront(kb, x0, x1, gh, acc, trim, awn, rng, door_at=1, sign=True):
    """Craftsman shopfront: pilasters, fascia with a sign board, display windows over a panelled
    stall riser, a glazed door with transom, a striped awning, lantern, sign and planters.
    Returns the door's x and the fascia sign board (meta 'signs': centre x, centre height, how far its lettering
    stands out from the wall, its width and height), where the game hangs a shop's real name (SidneyShopSigns.cs)."""
    w = x1 - x0
    cx = (x0 + x1) / 2
    accd = shade(acc, -0.15)
    fz0, fz1 = gh - 1.0, gh - 0.25
    for px in (x0 + 0.22, x1 - 0.22):
        kb.rbox((px, 0.1, fz0 / 2), (0.42, 0.2, fz0), 'M_Paint', acc, r=0.04, segs=2)
        kb.rbox((px, 0.14, fz0 - 0.1), (0.52, 0.26, 0.2), 'M_Paint', shade(acc, 0.12), r=0.04, segs=1)
        kb.rbox((px, 0.14, 0.12), (0.52, 0.26, 0.24), 'M_Paint', accd, r=0.04, segs=1)
    kb.rbox((cx, 0.12, (fz0 + fz1) / 2), (w, 0.24, fz1 - fz0), 'M_Paint', acc, r=0.05, segs=2)
    kb.rbox((cx, 0.2, fz1 + 0.08), (w + 0.2, 0.36, 0.16), 'M_Trim', trim, r=0.05, segs=2)
    board = None
    if sign:
        sw = min(w * 0.62, 5.0)
        board = [round(cx, 3), round((fz0 + fz1) / 2, 3), 0.315, round(sw + 0.12, 3), 0.62]
        kb.rbox((cx, 0.26, (fz0 + fz1) / 2), (sw, 0.06, 0.5), 'M_Paint', hexc('#FFF6E4'), r=0.03, segs=1)
        kb.rbox((cx, 0.24, (fz0 + fz1) / 2), (sw + 0.12, 0.05, 0.62), 'M_Paint', accd, r=0.03, segs=1)
        # stylised lettering: two or three chunky 'words' between little emblems
        lc = shade(acc, -0.25)
        words = [rng.uniform(0.5, 1.1) for _ in range(3 if sw > 3.5 else 2)]
        tot = sum(words) + 0.22 * (len(words) - 1)
        xx = cx - tot / 2
        for lw in words:
            kb.rbox((xx + lw / 2, 0.3, (fz0 + fz1) / 2), (lw, 0.03, 0.2), 'M_Paint', lc, r=0.04, segs=1)
            xx += lw + 0.22
        for s in (-1, 1):
            kb.rcyl((cx + s * (sw / 2 - 0.3), 0.27, (fz0 + fz1) / 2), 0.15, 0.04, 'M_Paint', hexc(rng.choice(['#E0A43A', '#F59AB5', '#FFFFFF'])), n=10, axis='y')
    # door + windows
    dw = 1.1
    dx = (x1 - 0.42 - dw / 2 - 0.15) if door_at > 0 else (x0 + 0.42 + dw / 2 + 0.15)
    shop_door(kb, dx, 0.12, 0.0, accd, trim, w=dw, h=2.05)
    wx0 = x0 + 0.45 if door_at > 0 else dx + dw / 2 + 0.3
    wx1 = dx - dw / 2 - 0.3 if door_at > 0 else x1 - 0.45
    ww = wx1 - wx0
    if ww > 0.8:
        wz0, wz1 = 0.72, fz0 - 0.1
        kb.rbox(((wx0 + wx1) / 2, 0.08, wz0 / 2), (ww, 0.16, wz0), 'M_Paint', acc, r=0.03, segs=1)
        np_ = max(1, int(round(ww / 1.4)))
        for k in range(np_):
            px = wx0 + (k + 0.5) * ww / np_
            kb.rbox((px, 0.17, wz0 / 2), (ww / np_ - 0.25, 0.04, wz0 - 0.24), 'M_Paint', shade(acc, 0.1), r=0.02, segs=1)
        tz = wz1 - 0.45
        kb.glass(wx0, wx1, wz0, tz - 0.05, 0.02, 'M_ShopWindow')
        kb.glass(wx0, wx1, tz + 0.05, wz1, 0.02, 'M_ShopWindow')
        kb.rbox(((wx0 + wx1) / 2, 0.07, tz), (ww, 0.12, 0.1), 'M_Paint', acc, r=0.025, segs=1)
        kb.rbox(((wx0 + wx1) / 2, 0.14, wz0 + 0.02), (ww + 0.12, 0.26, 0.08), 'M_Paint', shade(acc, 0.12), r=0.03, segs=1)
        for k in range(1, np_):
            kb.fbox((wx0 + k * ww / np_, 0.06, (wz0 + wz1) / 2), (0.1, 0.1, wz1 - wz0), 'M_Paint', acc, skip=('-y',))
        nt = np_ * 2
        for k in range(1, nt):
            if k % 2:
                kb.fbox((wx0 + k * ww / nt, 0.04, (tz + wz1) / 2), (0.05, 0.06, wz1 - tz), 'M_Paint', acc, skip=('-y',))
        kb.rbox(((wx0 + wx1) / 2, 0.06, wz1 + 0.04), (ww + 0.1, 0.12, 0.1), 'M_Paint', acc, r=0.025, segs=1)
    awning(kb, cx, w - 0.6, fz0 - 0.02, 0.24, 1.25, awn)
    lantern(kb, dx + (dw / 2 + 0.38) * (-1 if door_at > 0 else 1), 1.95, 0.0)
    # planters either side of the door
    for s in (-1, 1):
        px = dx + s * (dw / 2 + 0.45)
        if x0 + 0.5 < px < x1 - 0.5:
            potted_plant(kb, px, 0.42, 0.0, rng, h=0.85, kind=rng.choice(['bush', 'flowers', 'tree']))
    return dx, board


def shophouse(name, seed, w=None, d=None, floors=None, kind='shop', style=None, units=None, lite=0):
    rng0 = random.Random(seed)
    w = w or rng0.choice([7.5, 8.5, 9.5, 10.5])
    d = d or rng0.choice([10.0, 11.0, 12.0])
    floors = floors or rng0.choice([2, 2, 2, 3])
    rng = random.Random(seed * 7 + 3)
    gh = 3.8
    fh = 3.1
    H = gh + fh * (floors - 1)
    wall_key = rng.choice(['cream', 'butter', 'sage', 'powder', 'blush', 'peach', 'ivory', 'butter', 'cream', 'mint'])
    wall_mat = 'M_Siding' if rng.random() < 0.65 else 'M_Plaster'
    wallc = through(wall_mat, WALLS[wall_key])
    trim = WHITE
    acc = hexc(rng.choice(ACCENTS))
    roofc = hexc(rng.choice(ROOFS))
    awn = rng.choice(AWNINGS)
    if style is None:
        opts = ['front', 'side', 'cross', 'hip', 'front']
        if floors >= 3:
            opts += ['mansard', 'mansard']
        if w < 8:
            opts = ['front', 'front', 'hip'] + (['mansard'] if floors >= 3 else [])
        style = rng.choice(opts)
    shutters = hexc(rng.choice(SHUTTERS)) if rng.random() < 0.45 else None
    boxc = wood('#9A6440') if rng.random() < 0.6 else WHITE
    boxwhite = rng.random() < 0.35
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    kb.rbox((0, -d / 2, H / 2), (w, d, H), wall_mat, wallc, r=0.1, segs=2)
    kb.rbox((0, -d / 2, 0.15), (w + 0.12, d + 0.12, 0.3), 'M_Stone', through('M_Stone', '#D5C8B4'), r=0.04, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 - 0.07), 0.02, gh + (H - gh) / 2), (0.26, 0.14, H - gh), 'M_Trim', trim, r=0.035, segs=1)
    # ground floor shopfront(s)
    units = units or (2 if w >= 12.5 else 1)
    door_x, boards = [], []
    for u in range(units):
        x0 = -w / 2 + u * w / units
        x1 = x0 + w / units
        a = acc if u == 0 else hexc(rng.choice([c for c in ACCENTS if hexc(c) != acc]))
        aw = awn if u == 0 else rng.choice([c for c in AWNINGS if c != awn])
        dx, board = shopfront(kb, x0 + 0.02, x1 - 0.02, gh, a, trim, aw, rng, door_at=rng.choice([-1, 1]) if units == 1 else (1 if u == 0 else -1))
        door_x.append(dx)
        if board:
            boards.append(board)
    # hanging sign at one end, hanging baskets
    sgn = rng.choice([-1, 1])
    hanging_sign(kb, sgn * (w / 2 - 0.25), gh + 0.15, 0.1, acc, rng, out=1.0)
    hanging_basket(kb, -sgn * (w / 2 - 0.4), gh + 0.5, 0.1, rng)
    # floor bands
    for f in range(1, floors):
        z = gh + (f - 1) * fh
        kb.rbox((0, 0.06, z + 0.05), (w + 0.1, 0.16, 0.2), 'M_Trim', trim, r=0.04, segs=1)
    # upper floors
    nwin = max(2, int(round(w / 3.1)))
    oriel = (w >= 9 and rng.random() < 0.35 and style not in ('front',))
    for f in range(1, floors):
        z = gh + (f - 1) * fh + 0.75
        if oriel and f == 1:
            ow = min(3.6, w * 0.4)
            kb.rbox((0, 0.32, z + 0.7), (ow, 0.64, 1.95), wall_mat, wallc, r=0.06, segs=2)
            kb.rbox((0, 0.34, z - 0.35), (ow + 0.15, 0.7, 0.2), 'M_Trim', trim, r=0.04, segs=1)
            for k in range(3):
                kb.prism([(-ow / 2 + 0.3 + k * (ow - 0.6) / 2 - 0.2, 0.0, z - 0.45), (-ow / 2 + 0.3 + k * (ow - 0.6) / 2 + 0.2, 0.0, z - 0.45),
                          (-ow / 2 + 0.3 + k * (ow - 0.6) / 2 + 0.2, 0.55, z - 0.45), (-ow / 2 + 0.3 + k * (ow - 0.6) / 2, 0.0, z - 1.0)], (0, 0, 0), 'M_Trim', trim)
            window(kb, 0, z, ow - 0.6, 1.4, trim, y=0.64, mull=(3, 2), rng=rng, box=boxc, boxwhite=boxwhite)
            hip_roof(kb, 0, 0.32, ow, 0.64, z + 1.68, 0.6, roofc, rng, oe=0.2, thick=0.1, course=0.3)
            for k in range(nwin):
                x = -w / 2 + (k + 0.5) * w / nwin
                if abs(x) > ow / 2 + 0.9:
                    window(kb, x, z, 1.05, 1.45, trim, mull=(2, 2), rng=rng, shutters=shutters)
            continue
        for k in range(nwin):
            x = -w / 2 + (k + 0.5) * w / nwin
            window(kb, x, z, 1.15, 1.5, trim, mull=(2, 2), rng=rng, box=boxc if (k + f) % 2 == 0 or nwin == 2 else None,
                   boxwhite=boxwhite, shutters=shutters, arch=(f == floors - 1 and style == 'mansard' and False))
    side_windows(kb, w, d, [gh + (f - 1) * fh + 0.85 for f in range(1, floors)] + [0.9], trim, 'M_Trim', rng, back=True, sides=True)
    # roof
    if style == 'front':
        pitch = 0.9 if w < 9 else 0.8
        zr = gable_roof(kb, 0, -d / 2, d, w, H, pitch, roofc, rng, rot=math.pi / 2, oe=0.4, og=0.45, fill=wallc, fill_mat=wall_mat,
                        barge=trim, barge_mat='M_Trim')
        gzh = (w / 2) * pitch
        kb.rbox((0, 0.06, H + 0.08), (w + 0.1, 0.16, 0.2), 'M_Trim', trim, r=0.04, segs=1)
        if gzh > 2.2:
            window(kb, 0, H + 0.45, 1.1, min(1.6, gzh - 1.6), trim, mull=(2, 2), arch=True, rng=rng, head=trim,
                   box=boxc, boxwhite=boxwhite)
        else:
            kb.rcyl((0, -0.02, H + gzh * 0.45), 0.42, 0.1, 'M_Trim', trim, n=16, axis='y')
            kb.glass_poly([(math.cos(a) * 0.3, H + gzh * 0.45 + math.sin(a) * 0.3) for a in [k * math.pi / 6 for k in range(12)]], 0.09)
    elif style == 'side':
        pitch = 0.75
        zr = gable_roof(kb, 0, -d / 2, w, d, H, pitch, roofc, rng, fill=wallc, fill_mat=wall_mat, barge=trim, barge_mat='M_Trim')
        nd = 1 if w < 9 else 2
        for k in range(nd):
            dx = 0 if nd == 1 else (-1 if k == 0 else 1) * w * 0.24
            dormer(kb, dx, 0.0, H, pitch, 1.9, 1.6, wallc, roofc, trim, rng, fmat='M_Trim', box=boxc, wall_mat=wall_mat, barge=trim, boxwhite=boxwhite)
    elif style == 'cross':
        pitch = 0.75
        cw = max(3.6, w * 0.48)
        cs = rng.choice([-1, 1])
        xc = cs * (w / 2 - cw / 2)
        zr = gable_roof(kb, 0, -d / 2, w, d, H, pitch, roofc, rng, fill=wallc, fill_mat=wall_mat, barge=trim, barge_mat='M_Trim',
                        front=(xc - cw / 2 - 0.02, xc + cw / 2 + 0.02))
        Lc = d / 2 + 0.05
        gable_roof(kb, xc, -Lc / 2, Lc, cw, H, pitch * 1.1, roofc, rng, rot=math.pi / 2, oe=0.4, og=0.45, fill=wallc, fill_mat=wall_mat,
                   barge=trim, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True))
        window(kb, xc, H + 0.4, 1.0, min(1.3, (cw / 2) * pitch * 1.1 - 1.0), trim, mull=(2, 2), arch=True, rng=rng, head=trim)
        dormer(kb, -cs * w * 0.25, 0.0, H, pitch, 1.7, 1.5, wallc, roofc, trim, rng, fmat='M_Trim', wall_mat=wall_mat, barge=trim)
    elif style == 'hip':
        pitch = 0.7
        zr = hip_roof(kb, 0, -d / 2, w, d, H, pitch, roofc, rng)
        dormer(kb, 0, 0.0, H, pitch, 2.0, 1.6, wallc, roofc, trim, rng, fmat='M_Trim', box=boxc, wall_mat=wall_mat, barge=trim, boxwhite=boxwhite)
    else:  # mansard: steep slate lower slope with dormers, flat top
        pitch = 2.4
        zr = hip_roof(kb, 0, -d / 2, w, d, H, pitch, roofc, rng, oe=0.25, trunc=2.5, course=0.4)
        kb.rbox((0, -d / 2, H + 0.05), (w + 0.4, d + 0.4, 0.22), 'M_Trim', trim, r=0.06, segs=2)
        nd = max(1, int(round(w / 3.4)))
        for k in range(nd):
            dx = -w / 2 + (k + 0.5) * w / nd
            dormer(kb, dx, 0.2, H + 0.1, pitch, 1.5, 1.7, wallc, roofc, trim, rng, fmat='M_Trim', wall_mat=wall_mat, barge=trim,
                   set_back=0.25, arch=True)
    if rng.random() < 0.6:
        cx = rng.choice([-1, 1]) * (w / 2 - 1.0)
        chimney(kb, cx, -d * 0.62, H, zr + 0.6)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(zr + 0.2, 2), eave=round(H, 2), porch=0.0, awning=1.3, kind=kind,
                floors=floors, tris=kb_tris(o), doors=[[round(x, 3), 0.07] for x in door_x], signs=boards)
    return o, meta


def arcade_house(name, seed, w=10.5, d=10.0, lite=0):
    """Harbor Arcade (the approved storefront design): slate-blue clapboard under a front gable, white trim,
    a tall ground floor with a navy double door in the middle, a teal-and-cream awning, and two big display
    windows set into a 1.2 m deep bay so the game can light real cabinets behind clear glass (the shop-window
    rule WIN-2: a shallow lit display, never a fake room).  The sign band above the awning is left as a dark
    navy board: the game mounts the 'Harbor Arcade - Game Room' banner on it.  Upper floor: three windows,
    the middle one with purple shutters, two wall lanterns, and a louvred vent in the gable."""
    rng = random.Random(seed)
    gh, fh, floors = 4.6, 3.1, 2
    H = gh + fh * (floors - 1)
    bay = 1.2                                   # display recess depth
    wall_mat = 'M_Siding'
    wallc = through(wall_mat, '#7483AE')        # slate blue
    trim = through('M_Trim', '#FFF8EC')
    navy = hexc('#2C3263')
    purple = hexc('#5B3E8E')
    roofc = hexc('#3F4660')
    awn = ('#2F7F86', '#F7EEDC')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    # window bays: either side of the double door; z from the riser to under the sign band
    door_w, door_h = 1.9, 2.45
    wz0, wz1 = 0.62, 3.05
    bays = [(-w / 2 + 0.5, -door_w / 2 - 0.55), (door_w / 2 + 0.55, w / 2 - 0.5)]
    # the body: full-height box behind the bay, then the front skin around the openings (y 0 .. -bay)
    kb.rbox((0, -(bay + d) / 2, H / 2), (w, d - bay, H), wall_mat, wallc, r=0.1, segs=2)
    kb.rbox((0, -bay / 2, (wz1 + H) / 2), (w, bay, H - wz1), wall_mat, wallc, r=0.06, segs=1)                 # above the bays
    for (x0, x1) in bays:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz0 / 2), (x1 - x0, bay, wz0), wall_mat, wallc, r=0.04, segs=1)   # riser
    for (x0, x1) in [(-w / 2, bays[0][0]), (bays[0][1], bays[1][0]), (bays[1][1], w / 2)]:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz1 / 2), (x1 - x0, bay, wz1), wall_mat, wallc, r=0.04, segs=1)   # piers + door section
    kb.rbox((0, -d / 2, 0.15), (w + 0.12, d + 0.12, 0.3), 'M_Stone', through('M_Stone', '#D5C8B4'), r=0.04, segs=1)
    # corner boards and pilasters
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 - 0.07), 0.02, H / 2), (0.26, 0.14, H), 'M_Trim', trim, r=0.035, segs=1)
    for x in (bays[0][1] + 0.12, bays[1][0] - 0.12):
        kb.rbox((x, 0.06, wz1 / 2), (0.3, 0.14, wz1), 'M_Trim', trim, r=0.035, segs=1)
    # display bays: frame, riser panels, clear glass with mullions (the game dresses the inside)
    for (x0, x1) in bays:
        ww = x1 - x0; cx = (x0 + x1) / 2
        kb.rbox((cx, 0.04, wz0 - 0.04), (ww + 0.16, 0.2, 0.1), 'M_Trim', trim, r=0.03, segs=1)                 # sill
        kb.rbox((cx, 0.04, wz1 + 0.05), (ww + 0.16, 0.16, 0.12), 'M_Trim', trim, r=0.03, segs=1)               # head
        for sx in (x0, x1):
            kb.rbox((sx, 0.04, (wz0 + wz1) / 2), (0.12, 0.14, wz1 - wz0), 'M_Trim', trim, r=0.03, segs=1)
        np_ = max(2, int(round(ww / 1.3)))
        for k in range(1, np_):
            kb.fbox((x0 + k * ww / np_, 0.04, (wz0 + wz1) / 2), (0.07, 0.07, wz1 - wz0), 'M_Paint', navy)
        kb.fbox((cx, 0.04, wz1 - 0.55), (ww, 0.07, 0.07), 'M_Paint', navy)                                     # transom bar
        kb.glass(x0 + 0.06, x1 - 0.06, wz0, wz1, 0.01, 'M_GlassClear')
        for k in range(np_):
            px = x0 + (k + 0.5) * ww / np_
            kb.rbox((px, 0.05, wz0 / 2), (ww / np_ - 0.22, 0.04, wz0 - 0.2), 'M_Paint', shade(navy, 0.15), r=0.02, segs=1)
    # the double door (two leaves) with a shared transom and a stone step
    for s in (-1, 1):
        shop_door(kb, s * door_w / 4, 0.12, 0.0, navy, trim, w=door_w / 2 - 0.04, h=door_h)
    kb.rbox((0, 0.06, door_h + 0.86), (door_w + 0.5, 0.16, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    # sign band: a dark navy board the banner hangs on, framed in trim
    kb.rbox((0, 0.05, (wz1 + gh) / 2 + 0.12), (w - 0.5, 0.1, gh - wz1 - 0.12), 'M_Paint', navy, r=0.04, segs=1)
    kb.rbox((0, 0.08, gh - 0.02), (w - 0.3, 0.14, 0.1), 'M_Trim', trim, r=0.03, segs=1)
    # awning over the windows and door (its scallops clear 2.4 m)
    awning(kb, 0, w - 0.6, 3.35, 0.24, 1.1, awn)
    # floor band
    kb.rbox((0, 0.06, gh + 0.05), (w + 0.1, 0.16, 0.2), 'M_Trim', trim, r=0.04, segs=1)
    # upper floor: three windows, purple shutters on the middle one, lanterns above the outer ones
    z = gh + 0.7
    for k, x in enumerate((-w * 0.31, 0.0, w * 0.31)):
        window(kb, x, z, 1.15 if k != 1 else 1.25, 1.5, trim, mull=(2, 2), rng=rng, shutters=purple if k == 1 else None,
               box=wood('#9A6440') if k != 1 else None)
    for x in (-w * 0.155, w * 0.155):
        lantern(kb, x, z + 1.75, 0.0)
    side_windows(kb, w, d, [gh + 0.85, 1.4], trim, 'M_Trim', rng, back=True, sides=True)
    # front gable with a louvred vent
    pitch = 0.8
    zr = gable_roof(kb, 0, -d / 2, d, w, H, pitch, roofc, rng, rot=math.pi / 2, oe=0.4, og=0.45, fill=wallc, fill_mat=wall_mat,
                    barge=trim, barge_mat='M_Trim')
    kb.rbox((0, 0.06, H + 0.08), (w + 0.1, 0.16, 0.2), 'M_Trim', trim, r=0.04, segs=1)
    vz = H + (w / 2) * pitch * 0.5
    kb.rbox((0, 0.04, vz), (0.9, 0.12, 0.8), 'M_Trim', trim, r=0.03, segs=1)
    for k in range(5):
        kb.fbox((0, 0.12, vz - 0.28 + k * 0.14), (0.7, 0.05, 0.05), 'M_Paint', shade(wallc, -0.2))
    # potted shrubs either side of the door
    for s in (-1, 1):
        potted_plant(kb, s * (door_w / 2 + 0.32), 0.42, 0.0, rng, h=0.85, kind='bush')
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(zr + 0.2, 2), eave=round(H, 2), porch=0.0, awning=1.1, kind='shop',
                floors=floors, tris=kb_tris(o), doors=[[0.0, 0.07]],
                bays=[[round(x0, 3), round(x1, 3)] for x0, x1 in bays], bay_depth=bay, bay_z=[wz0, wz1], sign_z=[wz1, gh], venue=True)
    return o, meta


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


def restaurant_house(name, seed, w=8.0, d=14.0, lite=0):
    """Restaurant & Bar (the approved concept, RestaurantBar2.png): a two-storey slate-blue house with cream stone
    pilasters, cornices and window surrounds under a plum slate hip roof.  Ground floor: an arched double door in a
    cream surround between two big display windows (set into a 0.6 m bay behind clear glass so the game can light a
    shallow display in them: WIN-2), navy-and-cream striped awnings, wall lanterns.  Upper floor: three arched windows,
    iron balconies with potted plants on the outer two, trailing vines.  A raised arched pediment over the middle
    carries the crossed spoon-and-fork medallion.  The 'Restaurant & Bar' sign itself is mounted by the game (meta
    'sign': centre x, z, width, height) so its lettering can be a crisp texture."""
    rng = random.Random(seed)
    gh, fh, floors = 4.4, 3.3, 2
    H = gh + fh
    bay = 0.6
    wall_mat = 'M_Siding'
    wallc = through(wall_mat, '#5F7896')            # slate blue
    cream = through('M_Trim', '#F2E4CC')
    stone = through('M_Stone', '#E6D6BA')
    roofc = hexc('#4C4459')                         # plum slate
    iron = hexc(DARKIRON)
    doorc = wood('#8A5534')
    awn = ('#2E3A66', '#F6EEDB')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    door_w, door_h = 1.8, 2.95                     # arched double door (to the top of the arch)
    wz0, wz1 = 0.55, 2.95
    bays = [(-w / 2 + 0.45, -1.45), (1.45, w / 2 - 0.45)]
    # ---- body, the skin round the window bays, the stone plinth
    kb.rbox((0, -(bay + d) / 2, H / 2), (w, d - bay, H), wall_mat, wallc, r=0.1, segs=2)
    kb.rbox((0, -bay / 2, (wz1 + H) / 2), (w, bay, H - wz1), wall_mat, wallc, r=0.05, segs=1)
    for (x0, x1) in bays:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz0 / 2), (x1 - x0, bay, wz0), 'M_Stone', stone, r=0.04, segs=1)
    for (x0, x1) in [(-w / 2, bays[0][0]), (bays[0][1], bays[1][0]), (bays[1][1], w / 2)]:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz1 / 2), (x1 - x0, bay, wz1), wall_mat, wallc, r=0.04, segs=1)
    kb.rbox((0, -d / 2, 0.18), (w + 0.14, d + 0.14, 0.36), 'M_Stone', stone, r=0.04, segs=1)
    # ---- pilasters (cream stone, both floors) with capitals, the floor band and the cornice
    for x in (-w / 2 + 0.16, w / 2 - 0.16):
        kb.rbox((x, 0.04, H / 2), (0.36, 0.16, H), 'M_Trim', cream, r=0.04, segs=1)
        for zz in (gh - 0.12, H - 0.25):
            kb.rbox((x, 0.08, zz), (0.46, 0.22, 0.16), 'M_Trim', cream, r=0.03, segs=1)
    for x in (-1.22, 1.22):
        kb.rbox((x, 0.05, H / 2), (0.3, 0.14, H), 'M_Trim', cream, r=0.035, segs=1)
        kb.rbox((x, 0.09, gh - 0.12), (0.4, 0.2, 0.14), 'M_Trim', cream, r=0.03, segs=1)
    kb.rbox((0, 0.08, gh), (w + 0.12, 0.2, 0.18), 'M_Trim', cream, r=0.04, segs=1)                       # floor band
    kb.rbox((0, 0.12, H + 0.06), (w + 0.3, 0.3, 0.24), 'M_Trim', cream, r=0.05, segs=1)                  # cornice
    kb.rbox((0, 0.04, H - 0.14), (w + 0.1, 0.16, 0.1), 'M_Trim', shade(cream, -0.05), r=0.03, segs=1)
    if not kb.cheap:
        for k in range(int(w / 0.34)):                                                                 # dentils
            kb.fbox((-w / 2 + 0.2 + k * 0.34, 0.1, H - 0.08), (0.14, 0.08, 0.1), 'M_Trim', cream)
    # ---- the display windows: cream frame, a 3 x 3 muntin grid, clear glass (the game dresses the bay)
    for (x0, x1) in bays:
        ww = x1 - x0; cx = (x0 + x1) / 2
        kb.rbox((cx, 0.06, wz0 - 0.05), (ww + 0.3, 0.24, 0.12), 'M_Trim', cream, r=0.03, segs=1)            # sill
        kb.rbox((cx, 0.05, wz1 + 0.08), (ww + 0.3, 0.18, 0.18), 'M_Trim', cream, r=0.03, segs=1)            # head
        for sx in (x0 - 0.04, x1 + 0.04):
            kb.rbox((sx, 0.04, (wz0 + wz1) / 2), (0.14, 0.16, wz1 - wz0), 'M_Trim', cream, r=0.03, segs=1)
        frame = wood('#7A4A2B')
        for k in (1, 2):
            kb.fbox((x0 + k * ww / 3, 0.03, (wz0 + wz1) / 2), (0.06, 0.06, wz1 - wz0), 'M_Wood', frame)
            kb.fbox((cx, 0.03, wz0 + k * (wz1 - wz0) / 3), (ww, 0.06, 0.06), 'M_Wood', frame)
        kb.glass(x0 + 0.04, x1 - 0.04, wz0, wz1, 0.0, 'M_GlassClear')
        # striped awning over the window (its scallops clear 2.4 m)
        awning(kb, cx, ww + 0.45, wz1 + 0.72, 0.12, 0.85, awn)
    # ---- the arched double door in its cream surround, keystone and a stone step
    r = door_w / 2; zc = door_h - r
    for s in (-1, 1):
        x = s * door_w / 4
        kb.rbox((x, 0.0, (zc) / 2 + 0.02), (door_w / 2 - 0.03, 0.08, zc), 'M_Wood', doorc, r=0.02, segs=1)
        kb.glass(x - door_w * 0.17, x + door_w * 0.17, 1.15, zc - 0.12, 0.05, 'M_ShopWindow')
        for zz in (1.15, (1.15 + zc - 0.12) / 2, zc - 0.12):
            kb.fbox((x, 0.06, zz), (door_w * 0.36, 0.03, 0.05), 'M_Wood', shade(doorc, -0.15))
        kb.rbox((x, 0.05, 0.6), (door_w * 0.36, 0.03, 0.75), 'M_Wood', shade(doorc, 0.08), r=0.02, segs=1)
        kb.rod((s * 0.12, 0.1, 1.05), (s * 0.12, 0.1, 1.45), 0.022, 'M_Metal', hexc('#E2B95A'), n=6)
    kb.rcyl((0, -0.02, zc), r, 0.08, 'M_Wood', doorc, n=18, axis='y')
    kb.glass_poly([(x * r * 0.86, zc + y * r * 0.86) for x, y in [(math.cos(a), math.sin(a)) for a in [math.pi * k / 10 for k in range(11)]]], 0.04, 'M_ShopWindow')
    for k in range(1, 4):
        a = math.pi * k / 4
        kb.rod((0, 0.06, zc), (math.cos(a) * r * 0.86, 0.06, zc + math.sin(a) * r * 0.86), 0.018, 'M_Wood', shade(doorc, -0.15), n=4)
    kb.fbox((0, 0.06, zc), (door_w, 0.04, 0.05), 'M_Wood', shade(doorc, -0.15))
    t = 0.24
    for s in (-1, 1):
        kb.rbox((s * (r + t / 2), 0.04, zc / 2), (t, 0.18, zc), 'M_Trim', cream, r=0.03, segs=1)
    segs = 9
    for k in range(segs):
        a0 = math.pi * k / segs; a1 = math.pi * (k + 1) / segs
        q = [(math.cos(a0) * r, -0.05, zc + math.sin(a0) * r), (math.cos(a1) * r, -0.05, zc + math.sin(a1) * r),
             (math.cos(a1) * (r + t), -0.05, zc + math.sin(a1) * (r + t)), (math.cos(a0) * (r + t), -0.05, zc + math.sin(a0) * (r + t))]
        kb.prism(q, (0, 0.18, 0), 'M_Trim', cream)
    kb.rbox((0, 0.1, zc + r + t / 2), (0.3, 0.2, 0.36), 'M_Trim', shade(cream, -0.04), r=0.03, segs=1)       # keystone
    kb.rbox((0, 0.32, 0.06), (door_w + 0.7, 0.64, 0.12), 'M_Stone', stone, r=0.03, segs=1)                    # step
    # wall lanterns either side of the door
    for s in (-1, 1):
        lantern(kb, s * 1.22, 2.55, 0.12)
    # ---- upper floor: three arched windows; iron balconies with plants on the outer two, a flower box on the middle
    uz = gh + 0.55
    for k, x in enumerate((-2.62, 0.0, 2.62)):
        ww, hh = (1.2, 2.05) if k != 1 else (1.15, 1.85)
        z0 = uz if k != 1 else uz + 0.15
        kb.rbox((x, 0.03, z0 + hh / 2 - 0.05), (ww + 0.5, 0.08, hh + 0.35), 'M_Trim', cream, r=0.03, segs=1)        # stone surround
        window(kb, x, z0, ww, hh, wood('#7A4A2B'), y=0.07, fmat='M_Wood', mull=(2, 2), arch=True, sill=True, rng=rng, head=cream)
        if k == 1:
            flower_box(kb, x, z0 - 0.1, 0.08, ww + 0.35, rng, boxcol=wood('#7A4A2B'))
            continue
        # balcony: a stone slab on brackets, a curly iron railing, two potted plants
        bz = z0 - 0.12; bd = 0.62; bw = ww + 0.9
        kb.rbox((x, bd / 2, bz - 0.06), (bw, bd + 0.1, 0.14), 'M_Trim', cream, r=0.03, segs=1)
        for s in (-1, 1):
            kb.prism([(x + s * (bw / 2 - 0.15), 0.05, bz - 0.13), (x + s * (bw / 2 - 0.15), bd - 0.05, bz - 0.13), (x + s * (bw / 2 - 0.15), 0.05, bz - 0.5)], (0.1 * s, 0, 0), 'M_Trim', cream)
        top = bz + 0.92
        kb.rod((x - bw / 2 + 0.05, bd, top), (x + bw / 2 - 0.05, bd, top), 0.03, 'M_PaintedMetal', iron, n=5)
        kb.rod((x - bw / 2 + 0.05, bd, bz + 0.12), (x + bw / 2 - 0.05, bd, bz + 0.12), 0.022, 'M_PaintedMetal', iron, n=4)
        for s in (-1, 1):
            kb.rod((x + s * (bw / 2 - 0.05), 0.05, top), (x + s * (bw / 2 - 0.05), bd, top), 0.03, 'M_PaintedMetal', iron, n=5)
            kb.rod((x + s * (bw / 2 - 0.05), bd, bz), (x + s * (bw / 2 - 0.05), bd, top), 0.03, 'M_PaintedMetal', iron, n=5)
        nb = 7
        for j in range(1, nb):
            px = x - bw / 2 + 0.05 + j * (bw - 0.1) / nb
            kb.rod((px, bd, bz + 0.12), (px, bd, top), 0.012, 'M_PaintedMetal', iron, n=4)
            if not kb.cheap:
                # the scroll in each bay of the railing
                ccx = px - (bw - 0.1) / nb / 2
                for a in range(8):
                    a0 = a * math.pi / 4; a1 = (a + 1) * math.pi / 4
                    kb.rod((ccx + math.cos(a0) * 0.07, bd, bz + 0.52 + math.sin(a0) * 0.12), (ccx + math.cos(a1) * 0.07, bd, bz + 0.52 + math.sin(a1) * 0.12), 0.01, 'M_PaintedMetal', iron, n=3)
        for s in (-1, 1):
            potted_plant(kb, x + s * (bw / 2 - 0.3), bd * 0.5, bz + 0.02, rng, h=0.7, kind='bush', pot=hexc('#C97B5A'))
        # trailing vines over the balcony front
        g = hexc(rng.choice(LEAF))
        for j in range(9 if not kb.cheap else 5):
            px = x - bw / 2 + 0.15 + j * (bw - 0.3) / 8
            for q in range(rng.randint(1, 2)):
                kb.blob((px + rng.uniform(-0.06, 0.06), bd + 0.08, bz - 0.05 - q * 0.22), 0.13 * rng.uniform(0.8, 1.15), shade(g, rng.uniform(-0.1, 0.06)), scale=(1, 0.6, 1.1))
            if rng.random() < 0.45:
                kb.sphere((px, bd + 0.16, bz - 0.12 - rng.uniform(0, 0.4)), 0.05, 'M_LeafBlob', hexc(rng.choice(['#F59AB5', '#FFFFFF'])), subdiv=0)
    # wall lanterns between the upper windows (concept: either side of the middle bay)
    for s in (-1, 1):
        lantern(kb, s * 1.22, gh + 1.65, 0.1)
    # ---- side and back windows: arched on the sides (the street can see the west side), plain at the back
    for sx in (-1, 1):
        for yy in (-2.7, -6.5, -10.3):
            with kb.at(T(sx * w / 2, yy, 0) @ Rz(-sx * math.pi / 2)):
                window(kb, 0, 1.0, 1.1, 2.0, cream, mull=(2, 2), arch=True, rng=rng, simple=kb.cheap)
                window(kb, 0, gh + 0.6, 1.0, 1.75, cream, mull=(2, 2), arch=True, rng=rng, simple=True)
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        for x in (-2.4, 0.0, 2.4):
            window(kb, x, gh + 0.7, 1.0, 1.4, cream, mull=(2, 2), rng=rng, simple=True)
    # ---- hip roof, and the raised arched pediment with the spoon-and-fork medallion
    zr = hip_roof(kb, 0, -d / 2, w + 0.06, d, H + 0.18, 0.62, roofc, rng, rot=0.0, oe=0.26)
    pz = H + 0.15; pr = 1.45; pw = 3.3
    kb.rbox((0, -0.22, pz + 0.45), (pw, 0.5, 0.9), wall_mat, wallc, r=0.04, segs=1)
    kb.rcyl((0, -0.47, pz + 0.9), pr, 0.5, wall_mat, wallc, n=24, axis='y')
    for k in range(14):
        a0 = math.pi * k / 14; a1 = math.pi * (k + 1) / 14
        ri, ro = pr - 0.02, pr + 0.2
        q = [(math.cos(a0) * ri, -0.5, pz + 0.9 + math.sin(a0) * ri), (math.cos(a1) * ri, -0.5, pz + 0.9 + math.sin(a1) * ri),
             (math.cos(a1) * ro, -0.5, pz + 0.9 + math.sin(a1) * ro), (math.cos(a0) * ro, -0.5, pz + 0.9 + math.sin(a0) * ro)]
        kb.prism(q, (0, 0.58, 0), 'M_Trim', cream)
    for s in (-1, 1):
        kb.rbox((s * (pw / 2 + 0.05), -0.2, pz + 0.45), (0.3, 0.58, 0.95), 'M_Trim', cream, r=0.03, segs=1)
    kb.rbox((0, -0.18, pz + 0.04), (pw + 0.5, 0.6, 0.12), 'M_Trim', cream, r=0.03, segs=1)
    # medallion: a dark disc in a cream ring, a cream spoon and fork crossed on it
    mz = pz + 1.05; mr = 0.66
    kb.rcyl((0, 0.06, mz), mr + 0.08, 0.06, 'M_Trim', cream, n=28, axis='y')
    kb.rcyl((0, 0.11, mz), mr, 0.05, 'M_Paint', hexc('#3E2C26'), n=28, axis='y')
    utensil = hexc('#F4E6CC')
    for s, kind in ((1, 'spoon'), (-1, 'fork')):
        with kb.at(T(0, 0.17, mz) @ Ry(s * math.radians(42))):
            kb.rbox((0, 0, -0.16), (0.07, 0.04, 0.62), 'M_Paint', utensil, r=0.02, segs=1)                  # handle
            if kind == 'spoon':
                kb.sphere((0, 0, 0.27), 0.12, 'M_Paint', utensil, subdiv=2, scale=(0.95, 0.35, 1.4))
            else:
                kb.rbox((0, 0, 0.17), (0.2, 0.04, 0.08), 'M_Paint', utensil, r=0.02, segs=1)
                for j in range(4):
                    kb.rbox((-0.075 + j * 0.05, 0, 0.3), (0.028, 0.04, 0.24), 'M_Paint', utensil, r=0.01, segs=1)
    # ---- two potted shrubs flanking the window bays at the corners
    for s in (-1, 1):
        potted_plant(kb, s * (w / 2 - 0.15), 0.42, 0.0, rng, h=0.8, kind='bush')
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(zr + 0.4, 2), eave=round(H, 2), porch=0.0, awning=1.1, kind='venue',
                floors=floors, tris=kb_tris(o), doors=[[0.0, 0.07]],
                bays=[[round(x0, 3), round(x1, 3)] for x0, x1 in bays], bay_depth=bay, bay_z=[wz0, wz1],
                sign=[0.0, 3.9, 3.3, 1.18], sign_z=[3.31, 4.49], venue=True)
    return o, meta


def cafe_house(name, seed, w=12.5, d=17.6, lite=0):
    """Morning Tide Coffee House (the approved concept, CoffeeShop2.png): a terraced storefront between taller
    neighbours.  Ground floor: a dark walnut shopfront with two big display windows (set into a 0.6 m bay behind clear
    glass so the game can light a shallow display of cakes and bread in them: WIN-2) under caramel-and-cream striped
    awnings, walnut window boxes of greenery and yellow flowers below; a cream stucco portico in the middle with an
    arched walnut double door (glass panes, brass handles, a gold threshold), wall lanterns and a little canopy on dark
    brackets.  Above: a dark chocolate shingle mansard with two cream dormers (arched windows, flower boxes, trailing
    vines) and, between them, the arched cream frontispiece carrying the sign board with a gold coffee cup and sprigs
    of leaves in its arch.  The lettering itself is mounted by the game (meta 'sign': centre x, z, width, height,
    'sign_y': its plane) so it can be a crisp texture."""
    rng = random.Random(seed)
    H = 4.7                                        # the storefront storey, to the cornice (the mansard starts here)
    bay = 0.6
    wall_mat = 'M_Plaster'
    cream = through(wall_mat, '#F3E4C8')
    ctrim = through('M_Trim', '#F5E8D0')
    stone = through('M_Stone', '#D9CCB6')
    walnut = wood('#5E3A22'); walnut_d = wood('#46291A'); walnut_l = wood('#7A4D2E')
    roofc = hexc('#4B3529')
    board = hexc('#3B2418')
    gold = hexc('#E0AE4C')
    awn = ('#D4843A', '#FBF1E0')
    yellow = ['#FFD45E', '#FFE58A', '#FFF3C4', '#FFFFFF']
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    door_w, door_h = 1.9, 2.8                       # arched double door (to the top of the arch)
    wz0, wz1 = 0.62, 3.0
    px = 1.75                                       # half width of the portico
    bays = [(-w / 2 + 0.55, -px), (px, w / 2 - 0.55)]
    # ---- body behind the bays, the skin round the openings, the plinth
    kb.rbox((0, -(bay + d) / 2, H / 2), (w, d - bay, H), wall_mat, cream, r=0.08, segs=1)
    kb.rbox((0, -bay / 2, (wz1 + H) / 2), (w, bay, H - wz1), 'M_Wood', walnut, r=0.04, segs=1)                 # fascia over the windows
    for (x0, x1) in bays:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz0 / 2), (x1 - x0, bay, wz0), 'M_Wood', walnut, r=0.04, segs=1)      # riser
    for (x0, x1) in [(-w / 2, bays[0][0]), (bays[1][1], w / 2)]:
        kb.rbox(((x0 + x1) / 2, -bay / 2, wz1 / 2), (x1 - x0, bay, wz1), wall_mat, cream, r=0.04, segs=1)
    kb.rbox((0, -bay / 2, wz1 / 2), (2 * px, bay, wz1), wall_mat, cream, r=0.04, segs=1)                         # portico wall
    kb.rbox((0, -d / 2, 0.15), (w + 0.1, d + 0.1, 0.3), 'M_Stone', stone, r=0.04, segs=1)
    # ---- cream corner pilasters with capitals, the cornice, the walnut fascia band and its moulding
    for sx in (-1, 1):
        x = sx * (w / 2 - 0.22)
        kb.rbox((x, 0.06, H / 2), (0.44, 0.16, H), 'M_Trim', ctrim, r=0.04, segs=1)
        kb.rbox((x, 0.1, H - 0.38), (0.56, 0.24, 0.16), 'M_Trim', ctrim, r=0.03, segs=1)
        kb.rbox((x, 0.1, 0.2), (0.56, 0.24, 0.4), 'M_Stone', stone, r=0.03, segs=1)
    kb.rbox((0, 0.03, wz1 + 0.75), (w - 0.9, 0.1, 0.62), 'M_Wood', walnut_d, r=0.03, segs=1)                    # sign band behind the awnings
    kb.rbox((0, 0.07, wz1 + 1.1), (w - 0.8, 0.12, 0.08), 'M_Wood', walnut_l, r=0.02, segs=1)
    kb.rbox((0, 0.14, H - 0.06), (w + 0.2, 0.32, 0.2), 'M_Trim', ctrim, r=0.05, segs=1)                         # cornice
    kb.rbox((0, 0.06, H - 0.2), (w, 0.14, 0.1), 'M_Trim', shade(ctrim, -0.05), r=0.03, segs=1)
    if not kb.cheap:
        for k in range(int((w - 0.6) / 0.42)):                                                                 # dentils
            kb.fbox((-w / 2 + 0.5 + k * 0.42, 0.1, H - 0.3), (0.16, 0.08, 0.1), 'M_Trim', ctrim)
    # ---- the display windows: walnut frames, a 3 x 3 grid with a transom, clear glass (the game dresses the bay),
    # panelled risers, window boxes of greenery and yellow flowers, the striped awnings
    for (x0, x1) in bays:
        ww = x1 - x0; cx = (x0 + x1) / 2
        kb.rbox((cx, 0.08, wz0 - 0.05), (ww + 0.24, 0.26, 0.1), 'M_Wood', walnut_l, r=0.03, segs=1)            # sill
        kb.rbox((cx, 0.06, wz1 + 0.07), (ww + 0.24, 0.16, 0.16), 'M_Wood', walnut, r=0.03, segs=1)              # head
        for sx in (x0 - 0.05, x1 + 0.05):
            kb.rbox((sx, 0.05, (wz0 + wz1) / 2), (0.16, 0.16, wz1 - wz0), 'M_Wood', walnut, r=0.03, segs=1)
        for k in (1, 2):
            kb.fbox((x0 + k * ww / 3, 0.035, (wz0 + wz1) / 2), (0.07, 0.07, wz1 - wz0), 'M_Wood', walnut_d)
        for zz in (wz0 + (wz1 - wz0) * 0.36, wz1 - 0.62):
            kb.fbox((cx, 0.035, zz), (ww, 0.07, 0.07), 'M_Wood', walnut_d)
        kb.glass(x0 + 0.04, x1 - 0.04, wz0, wz1, 0.0, 'M_GlassClear')
        # risers: two raised panels
        for k in range(2):
            pxc = x0 + (k + 0.5) * ww / 2
            kb.rbox((pxc, 0.03, wz0 / 2 + 0.03), (ww / 2 - 0.3, 0.05, wz0 - 0.3), 'M_Wood', walnut_l, r=0.02, segs=1)
        # the window box on the riser: a walnut trough, puffy greenery, yellow and cream flowers
        kb.rbox((cx, 0.3, wz0 - 0.24), (ww - 0.2, 0.34, 0.3), 'M_Wood', walnut, r=0.05, segs=1)
        n = max(3, int(round(ww / 0.55)))
        g = hexc(rng.choice(LEAF))
        for k in range(n):
            bx = x0 + 0.1 + (k + 0.5) * (ww - 0.2) / n
            kb.blob((bx, 0.32, wz0 - 0.02), 0.25, shade(g, rng.uniform(-0.08, 0.05)), scale=((ww - 0.2) / n / 0.4, 0.72, 0.62))
        flowers_on(kb, [(x0 + 0.2 + k * (ww - 0.4) / 11 + rng.uniform(-0.03, 0.03), 0.42 + rng.uniform(0, 0.08), wz0 + 0.07 + rng.uniform(0, 0.12)) for k in range(12)],
                   rng, r=0.06, cols=yellow)
        # the awning (its scallops clear 2.4 m)
        awning(kb, cx, ww + 0.5, wz1 + 0.92, 0.12, 1.05, awn)
    # ---- the portico: cream pilasters, the arched walnut double door with glass, keystone, canopy on brackets
    r = door_w / 2; zc = door_h - r
    doorc = wood('#5A3420')
    for s in (-1, 1):
        x = s * door_w / 4
        kb.rbox((x, 0.0, zc / 2 + 0.02), (door_w / 2 - 0.03, 0.08, zc), 'M_Wood', doorc, r=0.02, segs=1)
        kb.glass(x - door_w * 0.17, x + door_w * 0.17, 1.0, zc - 0.1, 0.05, 'M_LampGlow')       # warm-lit panes (the concept's), aglow at night
        for zz in (1.0, 1.0 + (zc - 1.1) / 3, 1.0 + 2 * (zc - 1.1) / 3, zc - 0.1):
            kb.fbox((x, 0.06, zz), (door_w * 0.36, 0.03, 0.05), 'M_Wood', shade(doorc, -0.15))
        kb.fbox((x, 0.06, (1.0 + zc - 0.1) / 2), (0.04, 0.03, zc - 1.1), 'M_Wood', shade(doorc, -0.15))
        kb.rbox((x, 0.05, 0.52), (door_w * 0.36, 0.03, 0.62), 'M_Wood', shade(doorc, 0.08), r=0.02, segs=1)
        kb.rod((s * 0.11, 0.11, 0.95), (s * 0.11, 0.11, 1.55), 0.024, 'M_Metal', gold, n=6)                       # brass pulls
        for zz in (0.97, 1.53):
            kb.fbox((s * 0.11, 0.08, zz), (0.04, 0.06, 0.04), 'M_Metal', gold)
    kb.rcyl((0, -0.02, zc), r, 0.08, 'M_Wood', doorc, n=18, axis='y')
    kb.glass_poly([(x * r * 0.84, zc + y * r * 0.84) for x, y in [(math.cos(a), math.sin(a)) for a in [math.pi * k / 10 for k in range(11)]]], 0.04, 'M_LampGlow')
    for k in range(1, 4):
        a = math.pi * k / 4
        kb.rod((0, 0.06, zc), (math.cos(a) * r * 0.84, 0.06, zc + math.sin(a) * r * 0.84), 0.016, 'M_Wood', shade(doorc, -0.15), n=4)
    kb.fbox((0, 0.06, zc), (door_w, 0.04, 0.05), 'M_Wood', shade(doorc, -0.15))
    t = 0.22
    for s in (-1, 1):
        kb.rbox((s * (r + t / 2), 0.04, zc / 2), (t, 0.18, zc), 'M_Trim', ctrim, r=0.03, segs=1)
    segs = 9
    for k in range(segs):
        a0 = math.pi * k / segs; a1 = math.pi * (k + 1) / segs
        q = [(math.cos(a0) * r, -0.05, zc + math.sin(a0) * r), (math.cos(a1) * r, -0.05, zc + math.sin(a1) * r),
             (math.cos(a1) * (r + t), -0.05, zc + math.sin(a1) * (r + t)), (math.cos(a0) * (r + t), -0.05, zc + math.sin(a0) * (r + t))]
        kb.prism(q, (0, 0.18, 0), 'M_Trim', ctrim)
    kb.rbox((0, 0.1, zc + r + t / 2), (0.28, 0.2, 0.34), 'M_Trim', shade(ctrim, -0.04), r=0.03, segs=1)        # keystone
    kb.rbox((0, 0.3, 0.05), (door_w + 0.8, 0.6, 0.1), 'M_Stone', stone, r=0.03, segs=1)                         # step
    kb.rbox((0, 0.08, 0.105), (door_w + 0.1, 0.12, 0.012), 'M_Metal', gold, r=0.004, segs=1)                    # gold threshold
    for s in (-1, 1):                                                                                           # portico pilasters
        kb.rbox((s * (px - 0.2), 0.08, wz1 / 2 + 0.3), (0.4, 0.18, wz1 + 0.6), 'M_Trim', ctrim, r=0.04, segs=1)
        kb.rbox((s * (px - 0.2), 0.12, wz1 + 0.62), (0.52, 0.26, 0.14), 'M_Trim', ctrim, r=0.03, segs=1)
    # the canopy over the door: a cream ledge on two dark brackets, a little lamp under it
    cz = door_h + 0.42
    kb.rbox((0, 0.32, cz), (2.9, 0.64, 0.16), 'M_Trim', ctrim, r=0.05, segs=1)
    kb.rbox((0, 0.3, cz + 0.12), (3.0, 0.7, 0.08), 'M_Trim', shade(ctrim, -0.04), r=0.03, segs=1)
    for s in (-1, 1):
        kb.prism([(s * 1.1, 0.02, cz - 0.08), (s * 1.1, 0.55, cz - 0.08), (s * 1.1, 0.02, cz - 0.62)], (s * 0.14, 0, 0), 'M_Wood', walnut_d)
    kb.rcyl((0, 0.36, cz - 0.12), 0.09, 0.05, 'M_Metal', gold, n=10)
    kb.sphere((0, 0.36, cz - 0.15), 0.06, 'M_LampGlow', hexc(GLOW), subdiv=1)
    # wall lanterns on the portico, either side of the door
    for s in (-1, 1):
        lantern(kb, s * (px - 0.2), 2.3, 0.17)
    # ---- the mansard: dark chocolate shingles, a flat top; two cream dormers with arched windows and flower boxes
    pitch = 1.25
    zr = hip_roof(kb, 0, -d / 2, w, d, H, pitch, roofc, rng, rot=0.0, oe=0.3, trunc=2.6, top_col=hexc('#D9D0C2'))
    for s in (-1, 1):
        x = s * 3.95
        dormer(kb, x, 0.0, H, pitch, 1.75, 1.7, cream, roofc, walnut, rng, fmat='M_Wood', box=walnut, arch=True, set_back=0.5)
        # yellow flowers and trailing vines over the dormer's window box (the concept's)
        zs = H + 0.5 * pitch
        flowers_on(kb, [(x - 0.65 + k * 0.13 + rng.uniform(-0.02, 0.02), -0.5 + 0.45 + rng.uniform(0, 0.06), zs + 0.3 + rng.uniform(0, 0.1)) for k in range(11)],
                   rng, r=0.06, cols=yellow)
        g = hexc(rng.choice(LEAF))
        for j in range(6 if not kb.cheap else 3):
            vx = x - 0.7 + j * 0.28
            for q in range(rng.randint(1, 3)):
                kb.blob((vx + rng.uniform(-0.05, 0.05), -0.5 + 0.42, zs + 0.05 - q * 0.2), 0.11 * rng.uniform(0.8, 1.15), shade(g, rng.uniform(-0.1, 0.06)), scale=(1, 0.6, 1.15))
            if rng.random() < 0.6:
                kb.sphere((vx, -0.5 + 0.5, zs - 0.1 - rng.uniform(0, 0.3)), 0.045, 'M_LeafBlob', hexc(rng.choice(yellow)), subdiv=0)
    # ---- the frontispiece: an arched cream frame standing in the roof, the dark sign board with a gold rim,
    # and a gold coffee cup with steam and two sprigs of leaves in the arch
    fw, fz0, fz1, frz = 2.4, 3.95, 6.55, 1.0                     # half width, bottom, top of the straight sides, arch rise
    fb = -3.0                                                    # how far back it runs into the roof
    fy = 0.5                                                     # its face: proud of the cornice and the eave
    arch = lambda hw_, z_, rz_, n=16: [(math.cos(math.pi * k / n) * hw_, z_ + math.sin(math.pi * k / n) * rz_) for k in range(n + 1)]
    outline = [(-fw, fz0), (fw, fz0)] + arch(fw, fz1, frz)[0:] + [(-fw, fz0)]
    pts = [(fw, fz0)] + arch(fw, fz1, frz) + [(-fw, fz0)]
    kb.prism([(x, fy, z) for x, z in pts], (0, fb - fy, 0), wall_mat, cream)
    # a moulded rim round the arch and down the sides
    for k in range(16):
        a0 = math.pi * k / 16; a1 = math.pi * (k + 1) / 16
        ri, ro = 1.0, 1.0
        q = [(math.cos(a0) * (fw - 0.02), fy, fz1 + math.sin(a0) * (frz - 0.02)), (math.cos(a1) * (fw - 0.02), fy, fz1 + math.sin(a1) * (frz - 0.02)),
             (math.cos(a1) * (fw + 0.16), fy, fz1 + math.sin(a1) * (frz + 0.16)), (math.cos(a0) * (fw + 0.16), fy, fz1 + math.sin(a0) * (frz + 0.16))]
        kb.prism(q, (0, 0.14, 0), 'M_Trim', ctrim)
    for s in (-1, 1):
        kb.rbox((s * (fw + 0.07), fy + 0.04, (fz0 + fz1) / 2), (0.2, 0.16, fz1 - fz0), 'M_Trim', ctrim, r=0.03, segs=1)
        kb.rbox((s * (fw + 0.07), fy + 0.07, fz1), (0.3, 0.2, 0.14), 'M_Trim', ctrim, r=0.03, segs=1)
    kb.rbox((0, fy + 0.05, fz0 - 0.02), (2 * fw + 0.5, 0.2, 0.14), 'M_Trim', ctrim, r=0.03, segs=1)
    bw, bz0, bz1, brz = 2.02, 4.12, 6.35, 0.78
    sy = fy + 0.08
    bpts = [(bw, bz0)] + arch(bw, bz1, brz) + [(-bw, bz0)]
    kb.prism([(x, sy - 0.07, z) for x, z in bpts], (0, 0.07, 0), 'M_Paint', board)
    rim = [(-bw, bz0), (bw, bz0)] + arch(bw, bz1, brz) + [(-bw, bz0)]
    rim = [(bw, bz0)] + arch(bw, bz1, brz) + [(-bw, bz0), (bw, bz0)]
    for (a, b) in zip(rim[:-1], rim[1:]):
        kb.rod((a[0] * 0.965, sy + 0.012, (a[1] - (bz0 + bz1) / 2) * 0.97 + (bz0 + bz1) / 2), (b[0] * 0.965, sy + 0.012, (b[1] - (bz0 + bz1) / 2) * 0.97 + (bz0 + bz1) / 2), 0.022, 'M_Metal', gold, n=5)
    # the cup: saucer, a tapered cup, a ring handle, three curls of steam
    ez = bz1 + 0.06; ey = sy + 0.02
    kb.rcyl((0, ey + 0.1, ez), 0.36, 0.035, 'M_Metal', gold, n=20)
    kb.rcyl((0, ey + 0.1, ez + 0.035), 0.17, 0.27, 'M_Metal', gold, n=18, r2=0.23)
    kb.rcyl((0, ey + 0.1, ez + 0.3), 0.215, 0.02, 'M_Paint', hexc('#5A3420'), n=18)
    hcx, hcz = 0.27, ez + 0.19
    for k in range(10):
        a0 = -math.pi / 2 + math.pi * k / 9; a1 = -math.pi / 2 + math.pi * (k + 1) / 9
        if k == 9: break
        kb.rod((hcx + math.cos(a0) * 0.08, ey + 0.1, hcz + math.sin(a0) * 0.08), (hcx + math.cos(a1) * 0.08, ey + 0.1, hcz + math.sin(a1) * 0.08), 0.022, 'M_Metal', gold, n=5)
    for j, sx in enumerate((-0.09, 0.0, 0.09)):
        prev = None
        for k in range(7):
            p = (sx + math.sin(k * 1.1 + j) * 0.045, ey + 0.1, ez + 0.4 + k * 0.05)
            if prev: kb.rod(prev, p, 0.016, 'M_Metal', gold, n=4)
            prev = p
    # sprigs of leaves either side of the cup
    for s in (-1, 1):
        stem = [(s * (0.44 + 0.11 * k), ey + 0.04, ez + 0.06 + 0.06 * k - 0.008 * k * k) for k in range(6)]
        for (a, b) in zip(stem[:-1], stem[1:]):
            kb.rod(a, b, 0.012, 'M_Metal', gold, n=4)
        for k, p in enumerate(stem[1:]):
            for side in (-1, 1):
                with kb.at(T(p[0], p[1], p[2] + side * 0.05) @ Matrix.Rotation(s * side * 0.5, 4, 'Y')):
                    kb.sphere((0, 0, 0), 0.075, 'M_Metal', gold, subdiv=1, scale=(1.0, 0.3, 0.55))
    # ---- side walls (party walls) are plain; the back: a few windows and a back door
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        for x in (-3.6, 0.0, 3.6):
            window(kb, x, 1.2, 1.1, 1.6, ctrim, mull=(2, 2), rng=rng, simple=True)
        shop_door(kb, 4.9, 0.0, 0.0, wood('#6B4630'), ctrim, w=1.0, h=2.2)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(zr + 0.4, 2), eave=round(H, 2), porch=0.0, awning=1.05, kind='venue',
                floors=2, tris=kb_tris(o), doors=[[0.0, 0.07]],
                bays=[[round(x0, 3), round(x1, 3)] for x0, x1 in bays], bay_depth=bay, bay_z=[wz0, wz1],
                sign=[0.0, round((bz0 + bz1) / 2, 3), 3.84, 2.1], sign_y=round(sy + 0.004, 3), venue=True)
    return o, meta


SHOPROWS = [  # (w, d, floors, style)
    (6.0, 12.0, 3, 'front'), (7.5, 12.0, 2, 'hip'), (9.0, 13.0, 3, 'mansard'), (10.5, 12.0, 2, 'cross'),
    (12.0, 14.0, 3, 'side'), (14.0, 14.0, 2, 'cross'),
]


# ======================================================================= apartments (ref1)
def apartment(name, seed, w, d, floors, corner=1):
    """Cream-stone mixed-use block: rounded corner bay(s) with curved glass and wrap-around
    balconies, balconies full of plants, timber accents, flower vines, café / shop ground floor
    with awnings and a pergola, rooftop garden with a pergola and a little slate-roofed pavilion."""
    rng = random.Random(seed)
    gh = 4.2
    fh = 3.2
    H = gh + fh * (floors - 1)
    wallc = through('M_Plaster', rng.choice(['#F5E7CC', '#F3E2C4', '#F7ECD8']))
    bandc = through('M_Stone', '#EADCC2')
    timber = wood(rng.choice(['#B37B47', '#A86E3E']))
    trim = WHITE
    roofc = hexc(rng.choice(ROOFS))
    railc = hexc('#F4EFE6')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = True
    R = min(4.6, max(3.2, w * 0.18))
    corners = [1, -1] if corner == 0 else [corner]

    # --- massing: main box minus the rounded corner(s)
    xl = -w / 2 + (R if -1 in corners else 0)
    xr = w / 2 - (R if 1 in corners else 0)
    kb.rbox(((xl + xr) / 2, -d / 2, H / 2), (xr - xl, d, H), 'M_Plaster', wallc, r=0.1, segs=1)
    for cs in corners:
        x0, x1 = (xr, w / 2) if cs > 0 else (-w / 2, xl)
        kb.rbox(((x0 + x1) / 2, -(d + R) / 2, H / 2), (x1 - x0, d - R, H), 'M_Plaster', wallc, r=0.1, segs=1)
    kb.cbox((0, -d / 2, 0.15), (w + 0.1, d + 0.1, 0.3), 'M_Stone', bandc, r=0.04, segs=1)

    # --- rounded corner bays
    for cs in corners:
        cx = cs * (w / 2 - R)
        cy = -R
        a0, a1 = (0.0, math.pi / 2) if cs > 0 else (math.pi / 2, math.pi)
        nseg = 7

        def arc(r, ext=0.0, n=nseg):
            return [(cx + math.cos(a0 - ext + (a1 - a0 + 2 * ext) * k / n) * r, cy + math.sin(a0 - ext + (a1 - a0 + 2 * ext) * k / n) * r) for k in range(n + 1)]

        # inner core (closed quarter cylinder) to keep the silhouette solid
        core = [(cx, cy)] + arc(R - 0.15)
        kb.prism([(p[0], p[1], 0.3) for p in core], (0, 0, H - 0.3), 'M_Plaster', wallc)
        for f in range(floors):
            z0 = 0.3 if f == 0 else gh + (f - 1) * fh
            z1 = gh if f == 0 else z0 + fh
            pts = arc(R)
            gm = 'M_ShopWindow' if f == 0 else 'M_Window'
            for k in range(nseg):
                (xa, ya), (xb, yb) = pts[k], pts[k + 1]
                mx, my = (xa + xb) / 2, (ya + yb) / 2
                ang = math.atan2(my - cy, mx - cx)
                seg = math.hypot(xb - xa, yb - ya)
                with kb.at(T(mx, my, 0) @ Rz(ang - math.pi / 2)):
                    kb.glass(-seg / 2, seg / 2, z0 + 0.15, z1 - 0.35, 0.0, gm)
                kb.rod((xa, ya, z0), (xa, ya, z1), 0.05, 'M_Wood', timber, n=4)
            kb.rod((pts[-1][0], pts[-1][1], z0), (pts[-1][0], pts[-1][1], z1), 0.05, 'M_Wood', timber, n=6)
            if f == 0:
                continue
            # wrap-around balcony slab with a glass railing and a handrail
            Rb = R + 1.25
            slab = [(cx, cy)] + arc(Rb, ext=0.0, n=9)
            kb.prism([(p[0], p[1], z0 - 0.2) for p in slab], (0, 0, 0.26), 'M_Stone', bandc, r=0.06, segs=1)
            rp = arc(Rb - 0.1, n=9)
            for k in range(9):
                (xa, ya), (xb, yb) = rp[k], rp[k + 1]
                q = [(xa, ya, z0 + 0.1), (xb, yb, z0 + 0.1), (xb, yb, z0 + 1.0), (xa, ya, z0 + 1.0)]
                kb.face(q, 'M_GlassClear', (1, 1, 1, 1))
                kb.face(q[::-1], 'M_GlassClear', (1, 1, 1, 1))
                kb.rod((xa, ya, z0 + 1.05), (xb, yb, z0 + 1.05), 0.045, 'M_Wood', timber, n=4)
                if k % 3 == 0:
                    kb.rod((xa, ya, z0 + 0.06), (xa, ya, z0 + 1.05), 0.03, 'M_PaintedMetal', railc, n=4)
            kb.rod((rp[-1][0], rp[-1][1], z0 + 0.06), (rp[-1][0], rp[-1][1], z0 + 1.05), 0.03, 'M_PaintedMetal', railc, n=4)
            # plants on the balcony: a potted tree and flowers
            am = (a0 + a1) / 2
            for j, (aa, kind) in enumerate(((a0 + 0.25, 'tree'), (am + 0.15 * cs, 'flowers'), (a1 - 0.25, 'bush'))):
                if (f + j) % 3 == 0:
                    px, py = cx + math.cos(aa) * (R + 0.6), cy + math.sin(aa) * (R + 0.6)
                    potted_plant(kb, px, py, z0 + 0.06, rng, h=0.8 if kind == 'tree' else 0.75, kind=kind)
        # roof terrace on the bay
        Rt = R + 0.0
        top = [(cx, cy)] + arc(Rt + 0.15)
        kb.prism([(p[0], p[1], H) for p in top], (0, 0, 0.25), 'M_Stone', bandc, r=0.05, segs=1)

    # --- main front facade: floor bands, tall windows, balconies, timber panels
    fx0 = -w / 2 + (R if -1 in corners else 0) + 0.2
    fx1 = w / 2 - (R if 1 in corners else 0) - 0.2
    fw = fx1 - fx0
    nb = max(2, int(round(fw / 3.0)))
    bw = fw / nb
    balc_bays = set(rng.sample(range(nb), max(1, nb // 2)))
    wood_bays = set([b for b in range(nb) if b not in balc_bays and rng.random() < 0.5])
    for f in range(1, floors):
        z0 = gh + (f - 1) * fh
        kb.rbox(((fx0 + fx1) / 2, 0.12, z0 - 0.08), (fw + 0.36, 0.26, 0.24), 'M_Stone', bandc, r=0.05, segs=1)
        for b in range(nb):
            x = fx0 + (b + 0.5) * bw
            if b in wood_bays:
                kb.cbox((x, 0.04, z0 + fh / 2), (bw - 0.3, 0.08, fh - 0.3), 'M_Wood', timber, r=0.03, segs=1)
                for k in range(int((bw - 0.3) / 0.22)):
                    kb.fbox((x - (bw - 0.3) / 2 + 0.11 + k * 0.22, 0.09, z0 + fh / 2), (0.04, 0.03, fh - 0.4), 'M_Wood', shade(timber, -0.2), skip=('-y',))
                window(kb, x, z0 + 0.55, min(1.3, bw - 1.0), 1.9, timber, y=0.08, fmat='M_Wood', mull=(2, 2), rng=rng, sill=True)
            elif b in balc_bays:
                window(kb, x, z0 + 0.1, min(1.6, bw - 0.9), 2.35, timber, fmat='M_Wood', mull=(2, 3), sill=False)
                bd = 1.15
                kb.rbox((x, bd / 2, z0 - 0.05), (bw - 0.2, bd, 0.22), 'M_Stone', bandc, r=0.05, segs=1)
                q = [(x - bw / 2 + 0.15, bd - 0.08, z0 + 0.1), (x + bw / 2 - 0.15, bd - 0.08, z0 + 0.1), (x + bw / 2 - 0.15, bd - 0.08, z0 + 1.0), (x - bw / 2 + 0.15, bd - 0.08, z0 + 1.0)]
                kb.face(q, 'M_GlassClear', (1, 1, 1, 1)); kb.face(q[::-1], 'M_GlassClear', (1, 1, 1, 1))
                for s in (-1, 1):
                    q = [(x + s * (bw / 2 - 0.15), 0.0, z0 + 0.1), (x + s * (bw / 2 - 0.15), bd - 0.08, z0 + 0.1), (x + s * (bw / 2 - 0.15), bd - 0.08, z0 + 1.0), (x + s * (bw / 2 - 0.15), 0.0, z0 + 1.0)]
                    kb.face(q, 'M_GlassClear', (1, 1, 1, 1)); kb.face(q[::-1], 'M_GlassClear', (1, 1, 1, 1))
                kb.cbox((x, bd - 0.08, z0 + 1.04), (bw - 0.2, 0.1, 0.08), 'M_Wood', timber, r=0.03, segs=1)
                if (f + b) % 2:
                    potted_plant(kb, x - bw / 2 + 0.5, bd * 0.5, z0 + 0.06, rng, h=0.8, kind='tree' if (f + b) % 4 == 1 else 'flowers')
                # flower box hanging on the railing
                kb.cbox((x, bd + 0.02, z0 + 0.85), (bw * 0.5, 0.22, 0.22), 'M_Wood', wood('#9A6440'), r=0.04, segs=1)
                for k in range(2):
                    kb.blob((x - bw * 0.12 + k * bw * 0.24, bd + 0.05, z0 + 1.0), 0.2, hexc(rng.choice(LEAF)), scale=(1.6, 0.9, 0.7))
                flowers_on(kb, [(x - bw * 0.2 + k * bw * 0.13, bd + 0.15, z0 + 1.04 + (k % 2) * 0.07) for k in range(4)], rng, r=0.07)
            else:
                window(kb, x, z0 + 0.6, min(1.3, bw - 1.0), 1.8, trim, mull=(2, 2), rng=rng, box=wood('#9A6440') if (f + b) % 2 else None, arch=(f == floors - 1))
    # vertical stone pilasters at the facade ends
    for x in (fx0, fx1):
        kb.cbox((x, 0.08, H / 2), (0.4, 0.16, H), 'M_Stone', bandc, r=0.05, segs=1)

    # --- ground floor: café / shop fronts with awnings, pergola, planters
    nshop = max(1, int(round(fw / 6.0)))
    sw_ = fw / nshop
    doors = []
    for u in range(nshop):
        x0 = fx0 + u * sw_
        x1 = x0 + sw_
        cx = (x0 + x1) / 2
        acc = hexc(rng.choice(['#3E7461', '#2F5D7C', '#8F5C3A', '#B0503F', '#3F5672']))
        kb.glass(x0 + 0.3, x1 - 0.3, 0.55, gh - 0.9, 0.03, 'M_ShopWindow')
        for k in range(int((sw_ - 0.6) / 1.3) + 1):
            xx = x0 + 0.3 + k * (sw_ - 0.6) / max(1, int((sw_ - 0.6) / 1.3))
            kb.fbox((xx, 0.07, (0.55 + gh - 0.9) / 2), (0.1, 0.1, gh - 1.45), 'M_Wood', timber, skip=('-y',))
        kb.cbox((cx, 0.08, 0.3), (sw_ - 0.4, 0.16, 0.5), 'M_Wood', timber, r=0.03, segs=1)
        kb.cbox((cx, 0.12, gh - 0.55), (sw_ - 0.2, 0.24, 0.65), 'M_Paint', acc, r=0.05, segs=1)
        kb.cbox((cx, 0.17, gh - 0.55), (min(3.4, sw_ * 0.55), 0.06, 0.4), 'M_Paint', hexc('#FFF6E4'), r=0.03, segs=1)
        shop_door(kb, x1 - 1.1 if u % 2 == 0 else x0 + 1.1, 0.06, 0.06, shade(acc, -0.1), trim, w=1.1, h=2.2)
        doors.append([round(x1 - 1.1 if u % 2 == 0 else x0 + 1.1, 3), 0.13])
        awning(kb, cx - (0.5 if u % 2 == 0 else -0.5), sw_ - 2.0, gh - 0.95, 0.24, 1.35, rng.choice(AWNINGS))
        for s in (-1, 1):
            px = cx + s * (sw_ / 2 - 0.55)
            kb.cbox((px, 0.55, 0.3), (0.9, 0.5, 0.6), 'M_Stone', bandc, r=0.06, segs=1)
            kb.blob((px, 0.55, 0.72), 0.36, hexc(rng.choice(LEAF)), scale=(1.3, 0.8, 0.7))
            flowers_on(kb, [(px - 0.3 + k * 0.15, 0.62 + (k % 2) * 0.1, 0.85 + (k % 3) * 0.04) for k in range(0, 5, 2)], rng, r=0.08)
        lantern(kb, x0 + 0.3, 2.6, 0.06)
    # pergola at one end of the ground floor (wood beams with a flowering vine)
    ps = rng.choice([-1, 1]) if len(corners) == 1 else -1
    if (ps == 1 and 1 in corners) or (ps == -1 and -1 in corners):
        ps = -ps
    px0 = ps * (w / 2 - 0.2)
    pl = min(4.5, fw * 0.3)
    pxs = [px0, px0 - ps * pl]
    for xx in pxs:
        kb.cbox((xx, 2.2, 1.45), (0.22, 0.22, 2.9), 'M_Wood', timber, r=0.04, segs=1)
    for yy in (2.2,):
        kb.cbox(((pxs[0] + pxs[1]) / 2, yy, 2.95), (pl + 0.5, 0.2, 0.24), 'M_Wood', timber, r=0.04, segs=1)
    for k in range(6):
        xx = pxs[0] - ps * (k + 0.5) * pl / 6
        kb.cbox((xx, 1.2, 3.15), (0.12, 2.8, 0.16), 'M_Wood', timber, r=0.03, segs=1)
    for k in range(5):
        xx = pxs[0] - ps * (k + 0.3) * pl / 5
        kb.blob((xx, 1.6 + rng.uniform(-0.6, 0.6), 3.3), 0.4, hexc(rng.choice(LEAF)), scale=(1.2, 1.3, 0.55))
        flowers_on(kb, [(xx + rng.uniform(-0.3, 0.3), 1.6 + rng.uniform(-0.8, 0.8), 3.15 + rng.uniform(0, 0.25)) for _ in range(2)], rng, r=0.09,
                   cols=['#F59AB5', '#FF6F91', '#B49AF0'])
    vine(kb, pxs[0], 2.32, 0.3, 3.1, rng, axis=(0, 1, 0), out=(0, 1, 0), wiggle=0.08, step=0.5, r=0.24)
    # climbing flower vines up the facade
    for vx in rng.sample([fx0 + 0.45, fx1 - 0.45, fx0 + bw * 1.0], 2):
        vine(kb, vx, 0.0, 0.4, H - 0.2, rng, step=0.85, r=0.4)

    # --- sides and back: window grid
    side_lv = [gh + (f - 1) * fh + 0.75 for f in range(1, floors)]
    for sx in (-1, 1):
        y_front = -R if sx in corners else -0.6
        span = d + y_front
        n = max(1, int(round((span - 1.2) / (5.0 if floors < 5 else 6.0))))
        for z in side_lv:
            for k in range(n):
                yy = -d + 0.8 + (k + 0.5) * (span - 1.4) / n
                with kb.at(T(sx * w / 2, yy, 0) @ Rz(-sx * math.pi / 2)):
                    window(kb, 0, z, 1.2, 1.6, trim, simple=True)
        for k in range(n):
            yy = -d + 0.8 + (k + 0.5) * (span - 1.4) / n
            with kb.at(T(sx * w / 2, yy, 0) @ Rz(-sx * math.pi / 2)):
                kb.glass(-0.9, 0.9, 0.7, gh - 1.0, 0.02, 'M_ShopWindow')
        for f in range(1, floors):
            z0 = gh + (f - 1) * fh
            with kb.at(T(sx * w / 2, -d / 2 - R / 2, 0) @ Rz(-sx * math.pi / 2)):
                kb.cbox((0, 0.1, z0 - 0.08), (d - R - 0.5, 0.2, 0.22), 'M_Stone', bandc, r=0.05, segs=1)
    nbk = max(2, int(round(w / (5.0 if floors < 5 else 6.5))))
    for z in side_lv:
        for k in range(nbk):
            with kb.at(T(-w / 2 + (k + 0.5) * w / nbk, -d, 0) @ Rz(math.pi)):
                window(kb, 0, z, 1.2, 1.6, trim, simple=True)
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        kb.cbox((0, 0.05, 1.2), (1.4, 0.1, 2.4), 'M_Wood', wood('#8F5C3A'), r=0.03, segs=1)

    # --- roof: parapet, deck, planters, pergola, pavilion
    kb.cbox((0, -d / 2, H + 0.05), (w - 0.1, d - 0.1, 0.1), 'M_RoofFlat', hexc('#E6DED0'))
    px0, px1 = -w / 2, w / 2
    kb.cbox(((xl + xr) / 2, -0.15, H + 0.45), (xr - xl, 0.3, 0.9), 'M_Plaster', wallc, r=0.06, segs=1)
    kb.cbox((0, -d + 0.15, H + 0.45), (w, 0.3, 0.9), 'M_Plaster', wallc, r=0.06, segs=1)
    for sx in (-1, 1):
        y0 = -R if sx in corners else -0.3
        kb.cbox((sx * (w / 2 - 0.15), (y0 - d + 0.3) / 2, H + 0.45), (0.3, d + y0 - 0.3, 0.9), 'M_Plaster', wallc, r=0.06, segs=1)
    kb.rbox(((xl + xr) / 2, -0.12, H + 0.95), (xr - xl + 0.2, 0.42, 0.16), 'M_Stone', bandc, r=0.05, segs=1)
    kb.cbox((0, -d + 0.12, H + 0.95), (w + 0.2, 0.42, 0.16), 'M_Stone', bandc)
    for sx in (-1, 1):
        y0 = -R if sx in corners else -0.33
        kb.cbox((sx * (w / 2 - 0.12), (y0 - d + 0.33) / 2, H + 0.96), (0.42, d + y0 - 0.33, 0.14), 'M_Stone', bandc)
        kb.cbox((sx * (w / 2 + 0.02), (y0 - d + 0.15) / 2, H - 0.11), (0.2, d + y0 - 0.15, 0.28), 'M_Stone', bandc)
    ex0 = 0.12 if -1 not in corners else 0.0
    ex1 = 0.12 if 1 not in corners else 0.0
    kb.cbox(((xl - ex0 + xr + ex1) / 2, 0.05, H - 0.1), (xr - xl + ex0 + ex1 + 0.01, 0.2, 0.3), 'M_Stone', bandc)
    kb.cbox((0, -d - 0.05, H - 0.1), (w + 0.25, 0.2, 0.3), 'M_Stone', bandc)
    # rooftop garden: lawn, hedges and trees
    lgx = -(ps * (w / 2 - 4.2)) if len(corners) == 1 else 0.0
    kb.cbox((0, -d * 0.55, H + 0.16), (w * 0.62, d * 0.32, 0.14), 'M_Paint', hexc('#7DBA5E'))
    for sx in (-1, 1):
        y0 = -R if sx in corners else -0.6
        kb.rbox((sx * (w / 2 - 0.75), (y0 - d + 0.6) / 2, H + 0.5), (0.8, -y0 + d - 1.4, 0.75), 'M_LeafBlob', hexc('#5FAE4E'), r=0.25, segs=1)
    kb.rbox((0, -d + 0.75, H + 0.5), (w - 2.6, 0.8, 0.75), 'M_LeafBlob', hexc('#62B356'), r=0.25, segs=1)
    for k in range(3):
        potted_plant(kb, -w * 0.25 + k * w * 0.25, -d + 1.9, H + 0.1, rng, h=1.3, kind='tree')
    # glass railing round the bay terraces
    for cs in corners:
        cx = cs * (w / 2 - R); cy = -R
        a0, a1 = (0.0, math.pi / 2) if cs > 0 else (math.pi / 2, math.pi)
        rp = [(cx + math.cos(a0 + (a1 - a0) * k / 8) * (R - 0.05), cy + math.sin(a0 + (a1 - a0) * k / 8) * (R - 0.05)) for k in range(9)]
        for k in range(8):
            (xa, ya), (xb, yb) = rp[k], rp[k + 1]
            q = [(xa, ya, H + 0.25), (xb, yb, H + 0.25), (xb, yb, H + 1.1), (xa, ya, H + 1.1)]
            kb.face(q, 'M_GlassClear', (1, 1, 1, 1)); kb.face(q[::-1], 'M_GlassClear', (1, 1, 1, 1))
            kb.rod((xa, ya, H + 1.12), (xb, yb, H + 1.12), 0.045, 'M_Wood', timber, n=6)
        for k in (2, 6):
            px, py = cx + math.cos(a0 + (a1 - a0) * k / 8) * (R * 0.55), cy + math.sin(a0 + (a1 - a0) * k / 8) * (R * 0.55)
            potted_plant(kb, px, py, H + 0.25, rng, h=1.1, kind='tree')
    # planters along the front parapet
    n = max(2, int((xr - xl) / 3.0))
    for k in range(n):
        x = xl + (k + 0.5) * (xr - xl) / n
        kb.cbox((x, -0.75, H + 0.4), (1.8, 0.6, 0.5), 'M_Wood', wood('#9A6440'), r=0.05, segs=1)
        kb.blob((x, -0.75, H + 0.8), 0.45, hexc(rng.choice(LEAF)), scale=(2.0, 0.8, 0.8))
        flowers_on(kb, [(x - 0.6 + j * 0.4, -0.5, H + 0.9 + (j % 2) * 0.1) for j in range(4)], rng, r=0.09)
    # rooftop pergola over a little terrace
    pgx = ps * (w / 2 - 4.2) if len(corners) == 1 else 0.0
    pgy = -d * 0.42
    pgw, pgd = 5.0, 3.6
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.cbox((pgx + sx * pgw / 2, pgy + sy * pgd / 2, H + 1.3), (0.2, 0.2, 2.5), 'M_Wood', timber, r=0.04, segs=1)
    for sy in (-1, 1):
        kb.cbox((pgx, pgy + sy * pgd / 2, H + 2.6), (pgw + 0.6, 0.2, 0.24), 'M_Wood', timber, r=0.04, segs=1)
    for k in range(7):
        kb.cbox((pgx - pgw / 2 + k * pgw / 6, pgy, H + 2.8), (0.12, pgd + 0.6, 0.16), 'M_Wood', timber, r=0.03, segs=1)
    for k in range(4):
        kb.blob((pgx - pgw / 2 + 0.6 + k * 1.25, pgy + rng.uniform(-1, 1), H + 2.95), 0.45, hexc(rng.choice(LEAF)), scale=(1.3, 1.2, 0.5))
        flowers_on(kb, [(pgx - pgw / 2 + 0.6 + k * 1.25 + rng.uniform(-0.3, 0.3), pgy + rng.uniform(-1.2, 1.2), H + 2.9 + rng.uniform(0, 0.2)) for _ in range(2)], rng, r=0.09)
    kb.rcyl((pgx, pgy, H + 0.1), 0.6, 0.75, 'M_Wood', wood('#C08A5A'), n=12)
    for a in (0, math.pi):
        kb.cbox((pgx + math.cos(a) * 1.2, pgy, H + 0.35), (0.5, 0.5, 0.5), 'M_Wood', wood('#C08A5A'), r=0.08, segs=1)
    parasol(kb, pgx + pgw / 2 + 1.4, pgy, H + 0.1, hexc('#F6EEDC'), rng, r=1.1)
    # pavilion / stair house with a slate hip roof
    pvx = -pgx if pgx != 0 else -w / 2 + 3.5
    pvy = -d + 3.0
    kb.cbox((pvx, pvy, H + 1.4), (4.0, 3.4, 2.8), 'M_Plaster', wallc, r=0.08, segs=1)
    window(kb, pvx - 0.8, H + 0.9, 1.0, 1.4, timber, y=pvy + 1.7, fmat='M_Wood', mull=(2, 2), rng=rng)
    kb.cbox((pvx + 0.9, pvy + 1.72, H + 1.15), (0.9, 0.08, 2.0), 'M_Wood', wood('#9A6440'), r=0.03, segs=1)
    hip_roof(kb, pvx, pvy, 4.0, 3.4, H + 2.8, 0.75, roofc, rng, oe=0.35)
    potted_plant(kb, pvx + 1.6, pvy + 2.2, H + 0.1, rng, h=1.0, kind='tree')
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(H + 3.6, 2), eave=round(H + 0.9, 2), porch=2.35, awning=1.6,
                kind='apartment', floors=floors, tris=kb_tris(o), doors=doors)
    return o, meta


APARTMENTS = [  # (w, d, floors, corner: 1 right, -1 left, 0 both)
    (22.0, 22.0, 4, 1), (26.0, 22.0, 5, -1), (30.0, 22.0, 4, 0), (28.0, 16.0, 5, 1),
]


# ======================================================================= background rows (cheap)
def background_block(name, seed, n=5):
    """A cheap row of little storybook houses for the distant skyline (same row width as v0.6)."""
    rng = random.Random(seed)
    dims = []
    x = 0.0
    for i in range(n):        # replay the v0.6 draws so the row keeps its width
        w = rng.uniform(6, 9); d = rng.uniform(7, 9); h = rng.uniform(4.5, 8.5)
        rng.choice(range(12)); rng.choice(range(8))
        along = rng.random() < 0.5
        dims.append((x, w, d, h, along))
        x += w + rng.uniform(0.5, 3.0)
    srng = random.Random(seed * 3 + 11)
    kb = KB()
    for (x0, w, d, h, along) in dims:
        cx = x0 + w / 2
        col = through('M_Plaster', WALLS[srng.choice(list(WALLS))])
        roofc = hexc(srng.choice(ROOFS))
        kb.fbox((cx, -d / 2, h / 2), (w, d, h), 'M_Plaster', col, skip=('-z',))
        oe = 0.35
        if along:
            r = (d / 2) * 0.9
            for s in (1, -1):
                q = [(cx - w / 2 - 0.3, s * (d / 2 + oe) - d / 2, h - oe * 0.9), (cx + w / 2 + 0.3, s * (d / 2 + oe) - d / 2, h - oe * 0.9),
                     (cx + w / 2 + 0.3, -d / 2, h + r), (cx - w / 2 - 0.3, -d / 2, h + r)]
                kb.prism(q, (0, 0, 0.18), 'M_Paint', roofc)
            for sx in (-1, 1):
                kb.prism([(cx + sx * w / 2, 0, h), (cx + sx * w / 2, -d, h), (cx + sx * w / 2, -d / 2, h + r)], (-sx * 0.2, 0, 0), 'M_Plaster', col)
            if srng.random() < 0.6:
                kb.fbox((cx, -0.5, h + r * 0.45), (1.6, 1.4, 1.3), 'M_Plaster', col, skip=('-y', '-z'))
                kb.glass(cx - 0.45, cx + 0.45, h + r * 0.45 - 0.4, h + r * 0.45 + 0.3, 0.21)
                kb.prism([(cx - 1.0, 0.3, h + r * 0.45 + 0.6), (cx + 1.0, 0.3, h + r * 0.45 + 0.6), (cx, 0.3, h + r * 0.45 + 1.3)], (0, -1.5, 0), 'M_Paint', roofc)
        else:
            r = (w / 2) * 0.95
            for s in (1, -1):
                q = [(cx + s * (w / 2 + 0.3), oe, h - 0.3), (cx + s * (w / 2 + 0.3), -d - oe, h - 0.3), (cx, -d - oe, h + r), (cx, oe, h + r)]
                kb.prism(q, (0, 0, 0.18), 'M_Paint', roofc)
            for sy, y in ((1, 0.0), (-1, -d)):
                kb.prism([(cx - w / 2, y, h), (cx + w / 2, y, h), (cx, y, h + r)], (0, -sy * 0.2, 0), 'M_Plaster', col)
            kb.glass(cx - 0.4, cx + 0.4, h + 0.4, h + 1.4, 0.02)
            kb.fbox((cx, 0.06, h + 0.35), (1.0, 0.12, 0.1), 'M_Trim', WHITE)
        # windows and a door
        nwin = max(1, int(w / 2.3))
        floors = 2 if h > 6 else 1
        for fl in range(floors):
            for k in range(nwin):
                px = x0 + (k + 0.5) * w / nwin
                z = 1.0 + fl * 2.9
                if fl == 0 and k == nwin // 2:
                    kb.fbox((px, 0.03, 1.05), (1.0, 0.06, 2.1), 'M_Wood', wood('#9A6440'), skip=('-y',))
                    continue
                kb.glass(px - 0.45, px + 0.45, z, z + 1.3, 0.02)
                kb.fbox((px, 0.07, z - 0.06), (1.15, 0.14, 0.12), 'M_Trim', WHITE, skip=('-y', '-z'))
        if srng.random() < 0.5:
            aw = hexc(srng.choice(AWNINGS)[0])
            kb.prism([(x0 + 0.6, 0.0, 2.9), (x0 + w - 0.6, 0.0, 2.9), (x0 + w - 0.6, 1.0, 2.45), (x0 + 0.6, 1.0, 2.45)], (0, 0, 0.08), 'M_Canvas', aw)
        if srng.random() < 0.5:
            kb.fbox((cx + w * 0.25, -d * 0.6, h + 1.4), (0.6, 0.6, 2.4), 'M_RedBrick', through('M_RedBrick', '#C9735D'), skip=('-z',))
    o = kb.obj(name)
    return o, dict(w=round(x, 2), d=9, h=10, porch=0.0, kind='far', floors=1, tris=kb_tris(o))


# ======================================================================= House 1 (Design Team)
H1_W, H1_D = 9.4, 7.6              # walls
H1_BASE, H1_WALL = 0.5, 2.9        # floor level (porch deck top) and storey height
# openings as fractions of the interior (SidneyHousing.HouseOne mirrors them so the rooms match the facade, WIN-3);
# x is the house's own +x (east when it faces north), front wall first
H1_FRONT_WIN = 2.95                # the two front windows, either side of the door
H1_BACK_ARCH = 3.13                # the kitchen's arched window (east)
H1_BACK_WIN = -1.68                # the bedroom's double window (west); there is no back door


def house_one(name, seed, lite=0):
    """House 1, the Design Team's approved single-storey cottage (House1/front.png, back.png, overview layout.png):
    cream-white clapboard with white corner boards and frieze, a blue shingle hip roof with a cross gable over the
    entrance (white barge boards and a white king-post truss in the gable, a little ceiling light), white square
    columns on a cream stone stoop with three steps; a glazed wooden front door with brass handle between two wall
    lanterns; two double 12-pane windows with blue shutters and window boxes of white daisies; round shrubs and daisy
    bushes along the foundation; a white-painted chimney with a copper pot on the west side.  Back: a double 12-pane
    window (the bedroom, as on the floor plan and B.png) and an arched 12-pane window (the kitchen); no back door, deck
    or steps.  No side windows (the floor plan has none).  The porch (deck 1.95 m, three 0.32 m steps) is the same
    size as the other buildable cottages', so House 1 stands on every lot where they do."""
    rng = random.Random(seed)
    w, d, base = H1_W, H1_D, H1_BASE
    zt = base + H1_WALL
    siding = through('M_Siding', '#F3ECDF')
    white = through('M_Trim', '#FFFFFF')
    trim = through('M_Trim', '#FBF7EF')
    blue = hexc('#4E7DB5')                   # shutters
    roofc = hexc('#5579AA')                  # blue shingles
    stone = through('M_Stone', '#E4DACB')    # stoop and steps
    found = through('M_Stone', '#CFC6B8')
    doorc = wood('#9A5A2E')
    deckc = wood('#C68A55')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    # ---- body: foundation, clapboard walls, white skirt, corner boards, frieze
    kb.rbox((0, -d / 2, 0.2), (w + 0.1, d + 0.1, 0.4), 'M_Stone', found, r=0.04, segs=1)
    kb.rbox((0, -d / 2, base + (zt - base) / 2 - 0.1), (w, d, zt - base + 0.2), 'M_Siding', siding, r=0.08, segs=2)
    kb.rbox((0, -d / 2, base - 0.02), (w + 0.08, d + 0.08, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    for sx in (-1, 1):
        for sy in (0.0, -d):
            kb.rbox((sx * (w / 2 - 0.02), sy + (0.02 if sy == 0 else -0.02), (base + zt) / 2), (0.24, 0.24, zt - base), 'M_Trim', white, r=0.03, segs=1)
    for (cy, sx_, sy_) in ((0.04, w + 0.12, 0.12), (-d - 0.04, w + 0.12, 0.12)):
        kb.rbox((0, cy, zt - 0.14), (sx_, sy_, 0.28), 'M_Trim', white, r=0.03, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 + 0.04), -d / 2, zt - 0.14), (0.12, d + 0.12, 0.28), 'M_Trim', white, r=0.03, segs=1)

    # ---- the stoop: cream stone deck (1.95 m, top = floor level) and three steps, as every buildable cottage has
    deck_d, pw = 1.95, 2.8
    kb.rbox((0, deck_d / 2, base - 0.08), (pw, deck_d, 0.16), 'M_Stone', stone, r=0.03, segs=1)
    kb.rbox((0, deck_d / 2 - 0.05, (base - 0.16) / 2), (pw - 0.12, deck_d - 0.1, base - 0.16), 'M_Stone', shade(stone, -0.06), r=0.04, segs=1)
    for k in range(3):
        top = base * (3 - k) / 4
        kb.rbox((0, deck_d + (k + 0.5) * 0.32, top / 2), (1.8, 0.34, top), 'M_Stone', shade(stone, 0.04 - 0.03 * k), r=0.035, segs=1)
    # white square columns on the deck's front corners, a beam, and the cross gable over the door
    py = deck_d - 0.2
    ph = zt - base - 0.12
    for s in (-1, 1):
        px = s * (pw / 2 - 0.17)
        kb.rbox((px, py, base + 0.12), (0.34, 0.34, 0.24), 'M_Trim', white, r=0.03, segs=1)
        kb.rbox((px, py, base + ph / 2), (0.22, 0.22, ph), 'M_Trim', white, r=0.03, segs=1)
        kb.rbox((px, py, base + ph - 0.08), (0.3, 0.3, 0.16), 'M_Trim', white, r=0.03, segs=1)
        # corbel brackets where the gable meets the wall (front.png)
        kb.prism([(s * 1.55, 0.0, zt - 0.3), (s * 1.55, 0.0, zt - 0.05), (s * 1.55, 0.38, zt - 0.05)], (s * -0.14, 0, 0), 'M_Trim', white)
    kb.rbox((0, py, zt - 0.1), (pw + 0.3, 0.26, 0.24), 'M_Trim', white, r=0.03, segs=1)
    for s in (-1, 1):
        kb.fbox((s * (pw / 2 - 0.17), py / 2, zt - 0.1), (0.18, py, 0.2), 'M_Trim', white)
    gw = 3.5                                       # gable span across x
    gp = 0.95                                      # its pitch
    gl = deck_d + 3.3                              # from the porch front back until it is buried in the main roof
    gcy = deck_d + 0.05 - gl / 2
    zg = gable_roof(kb, 0, gcy, gl, gw, zt, gp, roofc, rng, rot=math.pi / 2, oe=0.3, og=0.25,
                    fill=siding, fill_mat='M_Siding', barge=white, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), course=0.38)
    # the gable's white trim: tie beam, king post and two braces, and a soffit with a little glowing ceiling light
    gy = deck_d + 0.1
    kb.rbox((0, gy, zt + 0.06), (gw + 0.2, 0.14, 0.2), 'M_Trim', white, r=0.03, segs=1)
    rise = gw / 2 * gp
    kb.rbox((0, gy, zt + rise * 0.45), (0.16, 0.14, rise * 0.82), 'M_Trim', white, r=0.03, segs=1)
    for s in (-1, 1):
        a = (s * 0.08, gy, zt + rise * 0.72); b = (s * gw * 0.32, gy, zt + 0.16)
        kb.rod(a, b, 0.065, 'M_Trim', white, n=4)
    kb.fbox((0, deck_d / 2, zt - 0.23), (pw + 0.2, deck_d, 0.04), 'M_Trim', trim)
    kb.rcyl((0, deck_d * 0.55, zt - 0.29), 0.13, 0.05, 'M_LampGlow', hexc(GLOW), n=12)

    # ---- front door: glazed wooden door (four lites over two panels) in a white casing, brass handle, lanterns
    dw, dh = 1.05, 2.2
    kb.rbox((0, 0.02, base + dh / 2), (dw, 0.08, dh), 'M_Wood', doorc, r=0.02, segs=1)
    gx0, gx1, gz0, gz1 = -dw * 0.34, dw * 0.34, base + dh * 0.5, base + dh * 0.9
    kb.glass(gx0, gx1, gz0, gz1, 0.07, 'M_ShopWindow')       # the only M_ShopWindow: SidneyHousing finds the door by it
    kb.fbox((0, 0.08, (gz0 + gz1) / 2), (0.06, 0.03, gz1 - gz0), 'M_Wood', shade(doorc, -0.12))
    kb.fbox((0, 0.08, (gz0 + gz1) / 2), (gx1 - gx0, 0.03, 0.06), 'M_Wood', shade(doorc, -0.12))
    for s in (-1, 1):
        kb.rbox((s * dw * 0.2, 0.07, base + dh * 0.22), (dw * 0.3, 0.03, dh * 0.3), 'M_Wood', shade(doorc, 0.08), r=0.015, segs=1)
    kb.rod((-dw * 0.36, 0.13, base + 0.95), (-dw * 0.36, 0.13, base + 1.2), 0.022, 'M_Metal', hexc('#E2B95A'), n=6)
    kb.sphere((-dw * 0.36, 0.14, base + 0.98), 0.045, 'M_Metal', hexc('#E2B95A'), subdiv=1)
    t = 0.14
    for s in (-1, 1):
        kb.rbox((s * (dw / 2 + t / 2), 0.05, base + (dh + t) / 2), (t, 0.12, dh + t), 'M_Trim', white, r=0.03, segs=1)
    kb.rbox((0, 0.05, base + dh + t / 2), (dw + 2 * t + 0.1, 0.14, t), 'M_Trim', white, r=0.03, segs=1)
    for s in (-1, 1):
        lantern(kb, s * 1.0, base + 1.55, 0.05)

    # ---- front windows: double 12-pane windows, blue shutters, window boxes of white daisies
    wz, ww, wh = base + 0.72, 1.6, 1.5
    for s in (-1, 1):
        window(kb, s * H1_FRONT_WIN, wz, ww, wh, white, mull=(4, 3), rng=rng, shutters=blue, box=wood('#A8683A'), boxwhite=True)
        # head trim (a little cornice over each window)
        kb.rbox((s * H1_FRONT_WIN, 0.07, wz + wh + 0.22), (ww + 0.5, 0.14, 0.12), 'M_Trim', white, r=0.03, segs=1)

    # ---- foundation planting: round shrubs by the steps, daisy bushes at the corners
    g = hexc('#5FAE4E')
    for s in (-1, 1):
        kb.blob((s * 1.95, 0.45, 0.42), 0.42, shade(g, 0.04), scale=(1, 0.9, 1.0))
        kb.blob((s * 4.2, 0.5, 0.36), 0.48, shade(g, -0.04), scale=(1.15, 0.9, 0.8))
        flowers_on(kb, [(s * 4.2 + math.cos(a) * 0.38, 0.5 + math.sin(a) * 0.3 + 0.1, 0.62 + 0.06 * (k % 2))
                        for k, a in enumerate([0.2, 1.1, 2.0, 2.9, 3.8, 4.7, 5.6])], rng, r=0.08, cols=['#FFFFFF'])
        for k in range(3):   # (tops at 0.29 m: clear of the step heights SidneyHousing reads the porch from)
            kb.blob((s * (2.4 + k * 0.55), 0.32, 0.15), 0.2, shade(g, rng.uniform(-0.06, 0.06)), scale=(1, 0.8, 0.7))

    # ---- sides: plain clapboard (the floor plan has no side windows)

    # ---- back (seen from behind: its own +x is the house's -x)
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        # the bedroom's double 12-pane window (no shutters or window box: the back is plain, as the arched one)
        window(kb, -H1_BACK_WIN, wz, ww, wh, white, mull=(4, 3), rng=rng)
        kb.rbox((-H1_BACK_WIN, 0.07, wz + wh + 0.22), (ww + 0.5, 0.14, 0.12), 'M_Trim', white, r=0.03, segs=1)
        # the kitchen's arched 12-pane window
        window(kb, -H1_BACK_ARCH, base + 0.62, 1.55, 1.75, white, mull=(4, 2), arch=True, rng=rng)
        for s in (-1, 1):
            kb.blob((s * 4.55, 0.35, 0.4), 0.45, shade(g, s * 0.03), scale=(0.8, 0.8, 0.9))
            flowers_on(kb, [(s * 4.55 + math.cos(a) * 0.3, 0.35 + math.sin(a) * 0.25 + 0.12, 0.66) for a in (0.4, 1.6, 2.8, 4.0, 5.2)], rng, r=0.07, cols=['#FFFFFF'])

    # ---- roof: blue shingle hip, and the white-painted chimney with a copper pot (west, towards the back)
    zr = hip_roof(kb, 0, -d / 2, w, d, zt, 0.55, roofc, rng, oe=0.27, course=0.36)   # eaves within the widest cottage's reach (5.15 m)
    cx, cy = -2.6, -d * 0.62
    ctop = zr + 0.9
    kb.rbox((cx, cy, (zt + ctop) / 2), (0.85, 0.85, ctop - zt), 'M_Stone', through('M_Stone', '#F1EDE6'), r=0.05, segs=2)
    kb.rbox((cx, cy, ctop - 0.04), (1.0, 1.0, 0.16), 'M_Trim', white, r=0.04, segs=1)
    kb.rcyl((cx, cy, ctop + 0.04), 0.16, 0.3, 'M_Metal', hexc('#9C5A3A'), n=10)
    kb.rcyl((cx, cy, ctop + 0.32), 0.2, 0.06, 'M_Metal', hexc('#8A4E33'), n=10)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(max(zr, zg) + 0.25, 2), eave=round(zt, 2), porch=round(deck_d + 3 * 0.32 + 0.01, 2),
                kind='house', floors=1, tris=kb_tris(o), doors=[[0.0, 0.08]], named=True, design='House 1',
                back=round(d + 0.3, 2))
    return o, meta


# ======================================================================= House 2 (Design Team)
# Two storeys and an attached one-car garage (House2/front.png, rear.png, groundflooroverview.png, secondflooroverview.png).
# Origin = centre of the whole front (house + garage) at ground level; the front faces +Y.  The garage is on the house's
# -x side (the right of front.png).  It is 13.1 m wide, so it is built on two neighbouring lots (SidHousePlot.partner).
# SidneyHousing.HouseTwo mirrors the openings inside (interior x = -model x), so rooms and facade match (WIN-3).
H2_MX0, H2_MX1 = -2.65, 6.55       # the two-storey main body
H2_GX0, H2_GX1 = -6.55, -2.65      # the garage
H2_D = 9.4                         # main body depth
H2_GY0, H2_GY1 = -0.3, -7.3        # garage front (set back 0.3 m) and back
H2_BASE, H2_WALL = 0.5, 2.9        # floor level (porch deck top) and storey height
H2_GARAGE_DOOR = (-4.6, 2.7)       # centre x and width of the garage door
H2_FRENCH = 0.1                    # the back French doors (centre x)
H2_GARAGE_DOOR_H = 2.3             # garage door height
H2_GARAGE_DOOR_NAME = 'Garage door'   # its own object in the FBX (SidGarageDoor swings it open)


def house_two(name, seed, lite=0):
    """House 2, the Design Team's approved two-storey family house with an attached garage.  Cream clapboard with cream
    trim, a slate blue-grey shingle roof: a hip over the main body with a cross gable over the living-room side (front
    and back), a lean-to porch roof along the whole front on cream craftsman columns with a little gable over the door,
    and a low hip over the garage.  Front: wooden door with lanterns either side on a wooden stoop with three steps and
    two potted hydrangeas; a double window with a flower box (living room) and a single window (gallery); upstairs a
    wide window with sage shutters and a flower box under the gable, and a single window over the gallery.  Garage:
    slate-teal sectional door with a row of lites.  Back: glazed French doors on a stone step between two lanterns and
    two potted topiaries, the kitchen window; upstairs the stitching room's double window under the gable and the
    hall's single window.  Side: the living room's and the stitching room's windows.  Hydrangea beds by the steps."""
    rng = random.Random(seed)
    base, d = H2_BASE, H2_D
    z1 = base + H2_WALL                      # first-floor ceiling / second-floor floor
    zt = base + 2 * H2_WALL                  # eave of the main body
    mw, mcx = H2_MX1 - H2_MX0, (H2_MX0 + H2_MX1) / 2
    gw, gcx = H2_GX1 - H2_GX0, (H2_GX0 + H2_GX1) / 2
    gd, gcy = H2_GY0 - H2_GY1, (H2_GY0 + H2_GY1) / 2
    siding = through('M_Siding', '#F2E2C4')
    trim = through('M_Trim', '#FBF4E6')
    white = through('M_Trim', '#FFFDF8')
    roofc = hexc('#56646B')
    sage = hexc('#5F7350')
    teal = hexc('#4E6468')
    stone = through('M_Stone', '#E2D6C2')
    found = through('M_Stone', '#CFC4B2')
    doorc = wood('#9A5A2E')
    deckc = wood('#C68A55')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1

    # ---- main body: foundation, two storeys of clapboard, skirt, corner boards, belt course, frieze
    kb.rbox((mcx, -d / 2, 0.2), (mw + 0.1, d + 0.1, 0.4), 'M_Stone', found, r=0.04, segs=1)
    kb.rbox((mcx, -d / 2, base + (zt - base) / 2 - 0.1), (mw, d, zt - base + 0.2), 'M_Siding', siding, r=0.08, segs=2)
    kb.rbox((mcx, -d / 2, base - 0.02), (mw + 0.08, d + 0.08, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    for sx in (H2_MX0, H2_MX1):
        for sy in (0.0, -d):
            kb.rbox((sx + (0.02 if sx < 0 else -0.02), sy + (0.02 if sy == 0 else -0.02), (base + zt) / 2), (0.24, 0.24, zt - base), 'M_Trim', trim, r=0.03, segs=1)
    for (cy, sy_) in ((0.04, 0.12), (-d - 0.04, 0.12)):
        kb.rbox((mcx, cy, zt - 0.14), (mw + 0.12, sy_, 0.28), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((mcx, cy, z1 + 0.05), (mw + 0.1, sy_, 0.16), 'M_Trim', trim, r=0.03, segs=1)       # belt course between the storeys
    for sx in (H2_MX0, H2_MX1):
        kb.rbox((sx + (-0.04 if sx < 0 else 0.04), -d / 2, zt - 0.14), (0.12, d + 0.12, 0.28), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((sx + (-0.04 if sx < 0 else 0.04), -d / 2, z1 + 0.05), (0.12, d + 0.1, 0.16), 'M_Trim', trim, r=0.03, segs=1)

    # ---- the garage: single storey on the -x side, hollow (a car parks inside), its floor at the ground (the driveway
    #      runs into it); its sectional door is a separate object (House2GarageDoor) hinged at its top edge
    gz = 3.0
    gx, gdw = H2_GARAGE_DOOR
    gdh = H2_GARAGE_DOOR_H
    wt = 0.15
    concrete = through('M_Stone', '#BDB6AC')
    inner = through('M_Siding', '#EADCC2')
    kb.rbox((gcx, gcy, 0.03), (gw - 0.04, gd - 0.04, 0.06), 'M_Stone', concrete, r=0.01, segs=1)                    # floor slab
    kb.rbox((H2_GX0 + wt / 2, gcy, gz / 2), (wt, gd, gz), 'M_Siding', siding, r=0.03, segs=1)                       # outer side wall
    kb.rbox((gcx, H2_GY1 + wt / 2, gz / 2), (gw, wt, gz), 'M_Siding', siding, r=0.03, segs=1)                       # back wall
    for (x0, x1) in ((H2_GX0, gx - gdw / 2), (gx + gdw / 2, H2_GX1)):                                              # front either side of the door
        kb.rbox(((x0 + x1) / 2, H2_GY0 - wt / 2, gz / 2), (x1 - x0, wt, gz), 'M_Siding', siding, r=0.02, segs=1)
    kb.rbox((gx, H2_GY0 - wt / 2, (gdh + 0.05 + gz) / 2), (gdw, wt, gz - gdh - 0.05), 'M_Siding', siding, r=0.02, segs=1)   # over the door
    # inside: lining, ceiling and a panel light, seen through the open door
    kb.fbox((H2_GX0 + wt + 0.01, gcy, gz / 2), (0.02, gd - 2 * wt, gz - 0.1), 'M_Siding', inner)
    kb.fbox((gcx, H2_GY1 + wt + 0.01, gz / 2), (gw - 2 * wt, 0.02, gz - 0.1), 'M_Siding', inner)
    kb.fbox((H2_GX1 - 0.01, gcy, gz / 2), (0.02, gd - 2 * wt, gz - 0.1), 'M_Siding', inner)
    kb.fbox((gcx, gcy, gz - 0.06), (gw - 0.1, gd - 0.1, 0.06), 'M_Trim', trim)
    kb.fbox((gcx, gcy - 1.0, gz - 0.1), (0.6, 1.4, 0.03), 'M_LampGlow', hexc(GLOW))
    # (no door from the garage into the house: the garage is a room of its own, entered from the driveway; 2026-11-11)
    for sx in (H2_GX0, H2_GX1 - 0.12):
        kb.rbox((sx + 0.06, H2_GY0 + 0.02, gz / 2), (0.3, 0.26, gz), 'M_Trim', trim, r=0.03, segs=1)       # pilasters
    kb.rbox((gcx, H2_GY0 + 0.06, gz - 0.2), (gw + 0.2, 0.2, 0.4), 'M_Trim', trim, r=0.03, segs=1)             # the beam over the door
    kb.rbox((H2_GX0 + 0.02, H2_GY1 - 0.02, gz / 2), (0.22, 0.22, gz), 'M_Trim', trim, r=0.03, segs=1)
    t = 0.14
    for s in (-1, 1):
        kb.rbox((gx + s * (gdw / 2 + t / 2), H2_GY0 + 0.05, (0.05 + gdh + t) / 2), (t, 0.12, gdh + t), 'M_Trim', trim, r=0.03, segs=1)
    kb.rbox((gx, H2_GY0 + 0.05, 0.05 + gdh + t / 2), (gdw + 2 * t, 0.12, t), 'M_Trim', trim, r=0.03, segs=1)
    zr_g = hip_roof(kb, gcx - 0.02, gcy, gw + 0.05, gd, gz, 0.42, roofc, rng, oe=0.3, course=0.36)

    # ---- the stoop: wooden deck (1.95 m, top = floor level) and three steps, as every buildable house has
    deck_d, pw = 1.95, 2.8
    kb.rbox((0, deck_d / 2, base - 0.08), (pw, deck_d, 0.16), 'M_Wood', deckc, r=0.03, segs=1)
    kb.rbox((0, deck_d / 2 - 0.05, (base - 0.16) / 2), (pw - 0.12, deck_d - 0.1, base - 0.16), 'M_Stone', stone, r=0.04, segs=1)
    for k in range(3):
        top = base * (3 - k) / 4
        kb.rbox((0, deck_d + (k + 0.5) * 0.32, top / 2), (1.8, 0.34, top), 'M_Wood', shade(deckc, 0.04 - 0.03 * k), r=0.035, segs=1)
    # the lean-to porch roof along the main front on cream craftsman columns (tapered shafts on square bases)
    py = deck_d - 0.12
    ze, zw = z1 - 0.15, z1 + 0.5             # roof edge over the columns, and where it meets the wall
    for cxl in (H2_MX1 - 0.3, 2.7, -1.23, 1.23, H2_MX0 + 0.25):
        on_deck = abs(cxl) < 1.3
        b0 = base if on_deck else 0.0
        kb.rbox((cxl, py, b0 + 0.35), (0.42, 0.42, 0.7), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((cxl, py, (b0 + 0.7 + ze) / 2), (0.26, 0.26, ze - b0 - 0.7), 'M_Trim', white, r=0.03, segs=1)
        kb.rbox((cxl, py, ze - 0.08), (0.36, 0.36, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    kb.rbox((mcx, py, ze + 0.08), (mw + 0.2, 0.26, 0.24), 'M_Trim', trim, r=0.03, segs=1)                   # the beam
    for cxl in (H2_MX1 - 0.3, 2.7, -1.23, 1.23, H2_MX0 + 0.25):
        kb.fbox((cxl, py / 2, ze + 0.08), (0.16, py, 0.18), 'M_Trim', trim)
    kb.fbox((mcx, py / 2, ze - 0.06), (mw, py, 0.04), 'M_Trim', trim)                                     # soffit
    import bldkit
    ox = 0.2
    bldkit._facet(kb, (H2_MX0 - ox, py + 0.35, ze + 0.02), (H2_MX1 + ox, py + 0.35, ze + 0.02), (H2_MX1 + ox, 0.02, zw), (H2_MX0 - ox, 0.02, zw), roofc, 0.16, 0.36, rng)
    # the little gable over the door, its white truss and a glowing ceiling light
    gwd, gp = 3.0, 0.9
    gl = deck_d + 0.6
    zg = gable_roof(kb, 0, deck_d + 0.25 - gl / 2, gl, gwd, ze + 0.12, gp, roofc, rng, rot=math.pi / 2, oe=0.25, og=0.2,
                    fill=siding, fill_mat='M_Siding', barge=white, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), course=0.34)
    gyf = deck_d + 0.3
    kb.rbox((0, gyf, ze + 0.2), (gwd + 0.2, 0.14, 0.2), 'M_Trim', white, r=0.03, segs=1)
    rise = gwd / 2 * gp
    kb.rbox((0, gyf, ze + 0.12 + rise * 0.45), (0.16, 0.14, rise * 0.8), 'M_Trim', white, r=0.03, segs=1)
    kb.rcyl((0, deck_d * 0.55, ze - 0.1), 0.13, 0.05, 'M_LampGlow', hexc(GLOW), n=12)

    # ---- front door: wooden, a glazed arched top light over two panels, cream casing, brass handle, two lanterns
    dw, dh = 1.05, 2.2
    kb.rbox((0, 0.02, base + dh / 2), (dw, 0.08, dh), 'M_Wood', doorc, r=0.02, segs=1)
    kb.glass(-dw * 0.32, dw * 0.32, base + dh * 0.55, base + dh * 0.9, 0.07, 'M_ShopWindow')     # the only M_ShopWindow: SidneyHousing finds the door by it
    kb.fbox((0, 0.08, base + dh * 0.725), (0.05, 0.03, dh * 0.35), 'M_Wood', shade(doorc, -0.12))
    kb.fbox((0, 0.08, base + dh * 0.725), (dw * 0.64, 0.03, 0.05), 'M_Wood', shade(doorc, -0.12))
    for s in (-1, 1):
        kb.rbox((s * dw * 0.2, 0.07, base + dh * 0.24), (dw * 0.3, 0.03, dh * 0.32), 'M_Wood', shade(doorc, 0.08), r=0.015, segs=1)
    kb.rod((dw * 0.36, 0.13, base + 0.95), (dw * 0.36, 0.13, base + 1.2), 0.022, 'M_Metal', hexc('#E2B95A'), n=6)
    for s in (-1, 1):
        kb.rbox((s * (dw / 2 + t / 2), 0.05, base + (dh + t) / 2), (t, 0.12, dh + t), 'M_Trim', white, r=0.03, segs=1)
    kb.rbox((0, 0.05, base + dh + t / 2), (dw + 2 * t + 0.1, 0.14, t), 'M_Trim', white, r=0.03, segs=1)
    for s in (-1, 1):
        lantern(kb, s * 0.95, base + 1.6, 0.05)

    # ---- front windows (interior x = -model x: SidneyHousing.HouseTwo has the same openings)
    wz, wh = base + 0.72, 1.45
    window(kb, 4.5, wz, 1.7, wh, white, mull=(4, 3), rng=rng, box=wood('#A8683A'))                 # living room
    window(kb, -1.6, wz, 0.8, wh, white, mull=(2, 3), rng=rng)                                    # gallery
    uz = z1 + 0.45
    window(kb, 4.2, uz + 0.35, 2.0, 1.3, white, mull=(6, 3), rng=rng, shutters=sage, box=wood('#A8683A'))   # bedroom, under the gable
    window(kb, -1.5, uz + 0.35, 0.8, 1.3, white, mull=(2, 3), rng=rng)                             # bedroom, over the gallery
    kb.rbox((4.2, 0.07, zt + 1.05), (0.5, 0.14, 0.7), 'M_Trim', white, r=0.04, segs=1)               # gable vent
    for k in range(3):
        kb.fbox((4.2, 0.15, zt + 0.85 + k * 0.2), (0.38, 0.03, 0.06), 'M_Trim', shade(white, -0.08))

    # ---- hydrangea beds either side of the steps, two potted hydrangeas on the stoop (all behind the deck's front)
    g = hexc('#5FAE4E')
    hyd = ['#9DB8E8', '#F2A9C4', '#FFFFFF', '#B9A5E6']
    for s in (-1, 1):
        for k in range(3):
            bx = s * (1.9 + k * 0.6)
            kb.blob((bx, 0.55, 0.32), 0.34, shade(g, rng.uniform(-0.06, 0.05)), scale=(1, 0.85, 0.85))
            flowers_on(kb, [(bx + math.cos(a) * 0.22, 0.55 + math.sin(a) * 0.18, 0.55) for a in (0.5, 1.9, 3.3, 4.7)], rng, r=0.11, cols=hyd)
        kb.rbox((s * 2.5, 1.15, 0.08), (1.9, 0.18, 0.16), 'M_Stone', stone, r=0.05, segs=1)           # edging stones (tops at 0.16 m: clear of the step heights SidneyHousing reads)
        potted_plant(kb, s * 1.05, 1.55, base, rng, h=0.85, kind='flowers', pot=hexc('#C97B5A'))

    # ---- back (seen from behind: its own +x is the house's -x)
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        fx, fw, fh = -H2_FRENCH, 1.5, 2.2
        for s in (-1, 1):
            cx = fx + s * fw / 4
            kb.glass(cx - fw / 4 + 0.1, cx + fw / 4 - 0.1, base + 0.12, base + fh - 0.1, 0.03, 'M_Window')
            kb.fbox((cx, 0.06, base + fh / 2), (0.04, 0.04, fh - 0.2), 'M_Trim', white)
            for k in range(1, 4):
                kb.fbox((cx, 0.06, base + 0.12 + k * (fh - 0.22) / 4), (fw / 2 - 0.2, 0.04, 0.04), 'M_Trim', white)
            kb.rbox((cx, 0.03, base + fh / 2), (fw / 2, 0.05, fh), 'M_Trim', white, r=0.01, segs=1)
            kb.rod((fx + s * 0.08, 0.1, base + 0.95), (fx + s * 0.08, 0.1, base + 1.2), 0.02, 'M_Metal', hexc('#E2B95A'), n=6)
            lantern(kb, fx + s * (fw / 2 + 0.45), base + 1.65, -0.15)
            # little clipped box balls either side (rear.png's topiaries, kept within 0.4 m of the wall: the lots are 13.2 m deep)
            kb.blob((fx + s * (fw / 2 + 0.45), 0.2, 0.2), 0.19, shade(hexc('#5FAE4E'), 0.04), scale=(1, 1, 1.05))
        for s in (-1, 1):
            kb.rbox((fx + s * (fw / 2 + t / 2), 0.05, base + (fh + t) / 2), (t, 0.12, fh + t), 'M_Trim', white, r=0.03, segs=1)
        kb.rbox((fx, 0.05, base + fh + t / 2), (fw + 2 * t + 0.1, 0.14, t), 'M_Trim', white, r=0.03, segs=1)
        kb.rbox((fx, 0.15, base / 2), (fw + 0.6, 0.3, base), 'M_Stone', stone, r=0.04, segs=1)             # the stone step (no deck: the lots are 13.2 m deep)
        window(kb, -4.2, wz, 1.7, wh, white, mull=(4, 3), rng=rng)                                    # kitchen
        window(kb, -3.8, uz + 0.35, 1.6, 1.3, white, mull=(4, 3), rng=rng)                            # stitching room, under the gable
        window(kb, 0.4, uz + 0.35, 0.8, 1.3, white, mull=(2, 3), rng=rng)                             # upstairs hall
        kb.rbox((-4.2, 0.07, zt + 1.05), (0.5, 0.14, 0.7), 'M_Trim', white, r=0.04, segs=1)
        for s in (-1, 1):
            kb.blob((-4.2 + s * 1.3, 0.2, 0.26), 0.2, shade(g, s * 0.03), scale=(1.4, 0.9, 1.0))
            flowers_on(kb, [(-4.2 + s * 1.3 + math.cos(a) * 0.2, 0.2 + math.sin(a) * 0.1, 0.42) for a in (0.4, 1.6, 2.8, 4.0, 5.2)], rng, r=0.07, cols=hyd)

    # ---- the +x side: the living room's window and, upstairs, the stitching room's
    with kb.at(T(H2_MX1, 0, 0) @ Rz(-math.pi / 2)):
        window(kb, 2.65, wz, 1.2, wh, white, mull=(2, 3), rng=rng)       # (local +x runs to the back here)
        window(kb, 7.2, uz + 0.35, 1.2, 1.3, white, mull=(2, 3), rng=rng)

    # ---- roofs: a hip over the main body with a cross gable over the living-room side, and a cream chimney
    zr = hip_roof(kb, mcx, -d / 2, mw, d, zt, 0.55, roofc, rng, oe=0.25, course=0.36)
    zx = gable_roof(kb, 4.2, -d / 2, d, 4.0, zt, 0.95, roofc, rng, rot=math.pi / 2, oe=0.3, og=0.2,
                    fill=siding, fill_mat='M_Siding', barge=white, barge_mat='M_Trim', course=0.36)
    chimney(kb, -1.2, -d * 0.66, zt - 0.4, zr + 0.75, col=through('M_Stone', '#E9DCC0'), mat='M_Stone')

    o = kb.obj(name)
    # the garage door: slate-teal panels in three rows and a row of lites, its own object with its origin on the hinge (the
    # top edge, on the garage's front face) so the game swings it up into the garage
    kd = KB()
    kd.cheap = lite >= 1
    dy = H2_GY0 - 0.08
    kd.rbox((gx, dy, 0.05 + gdh / 2), (gdw - 0.02, 0.06, gdh), 'M_Paint', teal, r=0.02, segs=1)
    for row in range(3):                     # raised panels, two per row, on both faces
        zc = 0.05 + 0.32 + row * 0.55
        for s in (-1, 1):
            for f in (1, -1):
                kd.rbox((gx + s * gdw / 4, dy + f * 0.035, zc), (gdw / 2 - 0.22, 0.02, 0.4), 'M_Paint', shade(teal, 0.06), r=0.01, segs=1)
    for k in range(4):                       # the row of lites along the top
        lx = gx - gdw / 2 + (k + 0.5) * gdw / 4
        kd.glass(lx - 0.26, lx + 0.26, 1.88, 2.2, dy + 0.04, 'M_Window')
        kd.fbox((lx, dy + 0.05, 2.04), (0.03, 0.03, 0.32), 'M_Paint', shade(teal, -0.1))
    door = kd.obj(H2_GARAGE_DOOR_NAME, parent=o)
    hinge = Vector((gx, dy, 0.05 + gdh))
    for v in door.data.vertices:
        v.co -= hinge
    door.location = hinge
    meta = dict(w=round(H2_MX1 - H2_GX0, 2), d=round(d, 2), h=round(max(zr, zx, zg) + 0.25, 2), eave=round(zt, 2),
                porch=round(deck_d + 3 * 0.32 + 0.01, 2), kind='house', floors=2, tris=kb_tris(o), doors=[[0.0, 0.08]],
                named=True, design='House 2', back=round(d + 0.4, 2), lots=2,
                drive=[round(gx - gdw / 2, 2), round(gx + gdw / 2, 2), round(H2_GY0, 2)], tris_door=kb_tris(door))
    return o, meta


# ======================================================================= House 3 (Design Team)
# The "large house" of House3/exteriorcomparison.png: two storeys of white board-and-batten under navy roofs, a timber-
# trussed front gable over an arched navy double door on a covered stone porch, a one-storey living-room wing with its
# own hip roof and chimney, and an attached one-car garage with a blue carriage door (fv.png, rearview.png,
# groundfloorplan.png, secondfloorplan.png).  Origin = centre of the whole front (house + garage) at ground level; the
# front faces +Y; the garage is on the -x side (the right of fv.png), the wing on the +x side.  14.6 m wide: like House 2
# it is a two-lot design (on Bevan Avenue 288 the corner lot is wide enough on its own).  SidneyHousing.HouseThree
# mirrors the openings inside (interior x = -model x), so rooms and facade match (WIN-3).
H3_MX0, H3_MX1 = -3.5, 7.3        # the main body (two storeys over -3.5..H3_UX1, the one-storey wing beyond)
H3_UX1 = 4.4                       # where the upper storey ends
H3_GX0, H3_GX1 = -7.3, -3.5        # the garage
H3_D = 8.5                         # main body depth (the back stays within 9.08 m: the town lot's frame)
H3_GY0, H3_GY1 = -0.2, -6.8        # garage front (set back 0.2 m) and back
H3_BASE, H3_WALL = 0.5, 2.9        # floor level (porch top) and storey height
H3_WING_TOP = 3.75                 # eave of the one-storey wing
H3_GARAGE_DOOR = (-5.4, 2.8)       # centre x and width of the garage door
H3_GARAGE_DOOR_H = 2.3
H3_FRENCH = 0.15                   # the back French doors (centre x)
H3_GARAGE_DOOR_NAME = 'Garage door'   # its own object in the FBX (SidGarageDoor swings it open)


def house_three(name, seed, lite=0):
    """House 3, the Design Team's approved large family house.  Front (fv.png): the living-room wing's triple window
    with black shutters and a flower box; a covered stone porch on timber posts with knee braces under a standing-seam
    lean-to roof; the arched navy double door between two lanterns, white hydrangeas in cream urns either side of the
    steps; upstairs the bedroom's wide window with a flower box under the timber-trussed gable, and a small shuttered
    window beside it; the garage's blue carriage door with a row of lites between two carriage lamps.  Lavender,
    hydrangea beds and boulders.  Back (rearview.png): French doors under a little lean-to on timber brackets between
    two lanterns, trellises with climbing roses on the kitchen wall over a raised stone bed, upstairs the stitching
    room's five-light window under the rear gable and the hall's window.  Sides: the living room's and the kitchen's
    windows on the wing, the stitching room's and the bedroom's upstairs.  Navy window frames in white casings."""
    rng = random.Random(seed)
    base, d = H3_BASE, H3_D
    z1 = base + H3_WALL                      # first-floor ceiling / second-floor floor
    zt = base + 2 * H3_WALL                  # eave of the main body
    siding = through('M_Siding', '#F3EFE6')
    batten = through('M_Siding', '#FBF8F2')
    trim = through('M_Trim', '#FFFDF8')
    navy = hexc('#2F3F5E')
    metal = hexc('#33435E')
    frame = hexc('#2C4366')
    timber = wood('#C98042')
    stone = through('M_Stone', '#DCCDB2')
    found = through('M_Stone', '#CDBFA8')
    doorc = hexc('#2F4A70')
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    t = 0.14
    course = 0.5 if kb.cheap else 0.36

    def beam(a, b, w, y, dep, col):
        """A timber in the x-z plane at y (front face), from a to b, w thick, dep deep (towards -y)."""
        ax, az = a; bx, bz = b
        L = math.hypot(bx - ax, bz - az)
        nx, nz = -(bz - az) / L * w / 2, (bx - ax) / L * w / 2
        kb.prism([(ax + nx, y, az + nz), (bx + nx, y, bz + nz), (bx - nx, y, bz - nz), (ax - nx, y, az - nz)], (0, -dep, 0), 'M_Wood', col)

    def win(x, z, w, h, mull, y=0.0, shutters=None, box=None):
        """A navy-framed window in a white casing (fv.png)."""
        window(kb, x, z, w, h, frame, y=y, fmat='M_Paint', mull=mull, rng=rng, shutters=shutters, box=box, sill=False, t=0.07)
        c = 0.12
        for (cx, cz, sw, sh) in ((x - w / 2 - 0.07 - c / 2, z + h / 2, c, h + 0.14 + 2 * c), (x + w / 2 + 0.07 + c / 2, z + h / 2, c, h + 0.14 + 2 * c),
                                 (x, z + h + 0.07 + c / 2, w + 0.14, c)):
            kb.fbox((cx, y + 0.05, cz), (sw, 0.1, sh), 'M_Trim', trim, skip=('-y',))
        kb.rbox((x, y + 0.09, z - 0.07 - 0.05), (w + 0.5, 0.18, 0.1), 'M_Trim', trim, r=0.03, segs=1)       # sill

    # ---- walls: foundation, the ground storey across the whole main body (the wing a little taller), the upper storey
    mw, mcx = H3_MX1 - H3_MX0, (H3_MX0 + H3_MX1) / 2
    uw, ucx = H3_UX1 - H3_MX0, (H3_MX0 + H3_UX1) / 2
    ww, wcx = H3_MX1 - H3_UX1, (H3_UX1 + H3_MX1) / 2
    kb.rbox((mcx, -d / 2, 0.25), (mw + 0.12, d + 0.12, 0.5), 'M_Stone', found, r=0.04, segs=1)
    kb.rbox((mcx, -d / 2, base + (z1 - base) / 2), (mw, d, z1 - base + 0.1), 'M_Siding', siding, r=0.06, segs=1)
    kb.rbox((wcx, -d / 2, (z1 + H3_WING_TOP) / 2), (ww, d, H3_WING_TOP - z1 + 0.05), 'M_Siding', siding, r=0.04, segs=1)
    kb.rbox((ucx, -d / 2, (z1 + zt) / 2 + 0.05), (uw, d, zt - z1 + 0.1), 'M_Siding', siding, r=0.06, segs=1)
    kb.rbox((mcx, -d / 2, base - 0.02), (mw + 0.08, d + 0.08, 0.14), 'M_Trim', trim, r=0.03, segs=1)                # skirt
    # corner boards (the -x corners to the eave, the wing's to its eave, the upper storey's +x corners above the wing)
    for sy in (0.0, -d):
        oy = 0.02 if sy == 0 else -0.02
        kb.rbox((H3_MX0 + 0.02, sy + oy, (base + zt) / 2), (0.22, 0.22, zt - base), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((H3_MX1 - 0.02, sy + oy, (base + H3_WING_TOP) / 2), (0.22, 0.22, H3_WING_TOP - base), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((H3_UX1 - 0.02, sy + oy, (H3_WING_TOP + zt) / 2), (0.22, 0.22, zt - H3_WING_TOP), 'M_Trim', trim, r=0.03, segs=1)
    # friezes under the eaves, front and back and at the ends; the belt course between the storeys
    for cy in (0.04, -d - 0.04):
        kb.rbox((ucx, cy, zt - 0.13), (uw + 0.1, 0.12, 0.26), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((wcx, cy, H3_WING_TOP - 0.13), (ww + 0.1, 0.12, 0.26), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((ucx, cy, z1 + 0.05), (uw + 0.1, 0.12, 0.16), 'M_Trim', trim, r=0.03, segs=1)
    for sx, top, out in ((H3_MX0, zt, -0.04), (H3_UX1, zt, 0.04), (H3_MX1, H3_WING_TOP, 0.04)):
        kb.rbox((sx + out, -d / 2, top - 0.13), (0.12, d + 0.1, 0.26), 'M_Trim', trim, r=0.03, segs=1)

    # ---- the garage: single storey on the -x side, hollow (a car parks inside), its floor at the ground (the driveway
    #      runs into it); its carriage door is a separate object hinged at its top edge
    gw, gcx = H3_GX1 - H3_GX0, (H3_GX0 + H3_GX1) / 2
    gd, gcy = H3_GY0 - H3_GY1, (H3_GY0 + H3_GY1) / 2
    gz = 3.0
    gx, gdw = H3_GARAGE_DOOR
    gdh = H3_GARAGE_DOOR_H
    wt = 0.15
    concrete = through('M_Stone', '#B9B3AA')
    inner = through('M_Siding', '#ECD9BC')
    kb.rbox((gcx, gcy, 0.03), (gw - 0.04, gd - 0.04, 0.06), 'M_Stone', concrete, r=0.01, segs=1)
    kb.rbox((H3_GX0 + wt / 2, gcy, gz / 2), (wt, gd, gz), 'M_Siding', siding, r=0.03, segs=1)
    kb.rbox((gcx, H3_GY1 + wt / 2, gz / 2), (gw, wt, gz), 'M_Siding', siding, r=0.03, segs=1)
    for (x0, x1) in ((H3_GX0, gx - gdw / 2), (gx + gdw / 2, H3_GX1)):
        kb.rbox(((x0 + x1) / 2, H3_GY0 - wt / 2, gz / 2), (x1 - x0, wt, gz), 'M_Siding', siding, r=0.02, segs=1)
    kb.rbox((gx, H3_GY0 - wt / 2, (gdh + 0.05 + gz) / 2), (gdw, wt, gz - gdh - 0.05), 'M_Siding', siding, r=0.02, segs=1)
    # inside (garage.png): warm lining, a ceiling with two panel lights and the opener's rail, seen through the open door
    kb.fbox((H3_GX0 + wt + 0.01, gcy, gz / 2), (0.02, gd - 2 * wt, gz - 0.1), 'M_Siding', inner)
    kb.fbox((gcx, H3_GY1 + wt + 0.01, gz / 2), (gw - 2 * wt, 0.02, gz - 0.1), 'M_Siding', inner)
    kb.fbox((H3_GX1 - 0.01, gcy, gz / 2), (0.02, gd - 2 * wt, gz - 0.1), 'M_Siding', inner)
    kb.fbox((gcx, gcy, gz - 0.06), (gw - 0.1, gd - 0.1, 0.06), 'M_Trim', trim)
    for ly in (-1.6, -3.4):
        kb.fbox((gcx, ly, gz - 0.1), (1.3, 0.35, 0.03), 'M_LampGlow', hexc(GLOW))
    kb.fbox((gx, (H3_GY0 + H3_GY1) / 2 - 0.4, gz - 0.16), (0.08, gd - 1.6, 0.06), 'M_PaintedMetal', hexc(DARKIRON))
    # stone piers at the front corners, a trim beam over the door, the casing
    for sx in (H3_GX0 + 0.2, H3_GX1 - 0.2):
        kb.rbox((sx, H3_GY0 + 0.05, 0.55), (0.46, 0.3, 1.1), 'M_Stone', stone, r=0.04, segs=1)
        kb.rbox((sx, H3_GY0 + 0.04, (1.1 + gz) / 2), (0.32, 0.24, gz - 1.1), 'M_Trim', trim, r=0.03, segs=1)
    kb.rbox((gcx, H3_GY0 + 0.06, gz - 0.2), (gw + 0.2, 0.2, 0.4), 'M_Trim', trim, r=0.03, segs=1)
    for s in (-1, 1):
        kb.rbox((gx + s * (gdw / 2 + t / 2), H3_GY0 + 0.05, (0.05 + gdh + t) / 2), (t, 0.12, gdh + t), 'M_Trim', trim, r=0.03, segs=1)
    kb.rbox((gx, H3_GY0 + 0.05, 0.05 + gdh + t / 2), (gdw + 2 * t, 0.12, t), 'M_Trim', trim, r=0.03, segs=1)
    for s in (-1, 1):                                                                                          # carriage lamps
        lx = gx + s * (gdw / 2 + 0.42)
        kb.rbox((lx, H3_GY0 + 0.05, 2.05), (0.12, 0.1, 0.5), 'M_Wood', timber, r=0.02, segs=1)
        lantern(kb, lx, 1.85, H3_GY0 + 0.04)
    hip_roof(kb, gcx - 0.02, gcy, gw + 0.05, gd, gz, 0.42, metal, rng, oe=0.3, course=0.9, rows=not kb.cheap)

    # ---- the porch: a stone deck (1.95 m, top = floor level) and three wide steps, as every buildable house has
    deck_d, pw = 1.95, 3.5
    kb.rbox((0, deck_d / 2, base / 2), (pw, deck_d, base), 'M_Stone', stone, r=0.03, segs=1)
    for k in range(3):
        top = base * (3 - k) / 4
        kb.rbox((0, deck_d + (k + 0.5) * 0.32, top / 2), (2.8 - 0.1 * k, 0.34, top), 'M_Stone', shade(stone, 0.03 - 0.03 * k), r=0.03, segs=1)
    # timber posts on stone piers with knee braces, a beam, and the standing-seam lean-to along the upper storey's front
    py = deck_d - 0.15
    ze, zw = z1 - 0.2, z1 + 0.45
    posts = (-3.2, -1.6, 1.6, 4.15)
    for cxl in posts:
        b0 = base if abs(cxl) < pw / 2 else 0.0
        kb.rbox((cxl, py, b0 + 0.35), (0.46, 0.46, 0.7), 'M_Stone', stone, r=0.04, segs=1)
        kb.rbox((cxl, py, (b0 + 0.7 + ze) / 2), (0.28, 0.28, ze - b0 - 0.7), 'M_Wood', timber, r=0.03, segs=1)
        for s in (-1, 1):
            if (cxl == posts[0] and s < 0) or (cxl == posts[-1] and s > 0):
                continue
            beam((cxl + s * 0.12, ze - 0.75), (cxl + s * 0.75, ze - 0.1), 0.14, py + 0.07, 0.14, timber)
    kb.rbox(((posts[0] + posts[-1]) / 2, py, ze + 0.06), (posts[-1] - posts[0] + 0.5, 0.3, 0.26), 'M_Wood', timber, r=0.03, segs=1)
    for cxl in posts:
        kb.fbox((cxl, py / 2, ze + 0.1), (0.16, py, 0.18), 'M_Wood', timber)
    kb.fbox(((posts[0] + posts[-1]) / 2, py / 2, ze - 0.03), (posts[-1] - posts[0] + 0.4, py, 0.04), 'M_Trim', trim)       # soffit
    import bldkit
    x0p, x1p = posts[0] - 0.35, H3_UX1 + 0.1
    bldkit._facet(kb, (x0p, py + 0.4, ze + 0.02), (x1p, py + 0.4, ze + 0.02), (x1p, 0.02, zw), (x0p, 0.02, zw), metal, 0.12, 0.9, rng, rows=False)
    if not kb.cheap:                                                         # the standing seams
        nseam = int((x1p - x0p) / 0.55)
        for k in range(1, nseam):
            sx = x0p + k * (x1p - x0p) / nseam
            kb.rod((sx, py + 0.4, ze + 0.16), (sx, 0.02, zw + 0.16), 0.02, 'M_Paint', shade(metal, 0.1), n=4)
    kb.rcyl((0, deck_d * 0.5, ze - 0.06), 0.13, 0.05, 'M_LampGlow', hexc(GLOW), n=12)

    # ---- the front door: navy double door with a round top, glazed above, between two lanterns (fv.png)
    dw, dh = 1.5, 2.45
    r = dw / 2
    zc = base + dh - r
    for s in (-1, 1):
        lx = s * dw / 4
        kb.rbox((lx, 0.02, base + (dh - r) / 2), (dw / 2 - 0.02, 0.08, dh - r), 'M_Paint', doorc, r=0.02, segs=1)
        kb.glass(lx - dw / 4 + 0.12, lx + dw / 4 - 0.12, base + 1.0, zc - 0.05, 0.07, 'M_ShopWindow')     # SidneyHousing finds the door by it
        kb.fbox((lx, 0.08, (base + 1.0 + zc) / 2), (0.04, 0.03, zc - base - 1.05), 'M_Paint', shade(doorc, -0.1))
        for zz in (base + 1.25, base + 1.55):
            kb.fbox((lx, 0.08, zz), (dw / 2 - 0.24, 0.03, 0.04), 'M_Paint', shade(doorc, -0.1))
        kb.rbox((lx, 0.07, base + 0.5), (dw / 2 - 0.26, 0.03, 0.6), 'M_Paint', shade(doorc, 0.07), r=0.015, segs=1)
        kb.rod((s * 0.07, 0.13, base + 1.0), (s * 0.07, 0.13, base + 1.3), 0.02, 'M_Metal', hexc('#E2B95A'), n=6)
    kb.rcyl((0, -0.02, zc), r, 0.08, 'M_Paint', doorc, n=16, axis='y')
    kb.glass_poly([(-r + 0.1, zc), (r - 0.1, zc)] + [(math.cos(math.pi * k / 8) * (r - 0.1), zc + math.sin(math.pi * k / 8) * (r - 0.1)) for k in range(1, 8)], 0.07, 'M_ShopWindow')
    segs = 7
    for k in range(segs):
        a0 = math.pi * k / segs; a1 = math.pi * (k + 1) / segs
        ri, ro = r, r + t
        q = [(math.cos(a0) * ri, -0.01, zc + math.sin(a0) * ri), (math.cos(a1) * ri, -0.01, zc + math.sin(a1) * ri),
             (math.cos(a1) * ro, -0.01, zc + math.sin(a1) * ro), (math.cos(a0) * ro, -0.01, zc + math.sin(a0) * ro)]
        kb.prism(q, (0, 0.14, 0), 'M_Trim', trim)
    for s in (-1, 1):
        kb.rbox((s * (r + t / 2), 0.05, base + (dh - r) / 2), (t, 0.14, dh - r), 'M_Trim', trim, r=0.03, segs=1)
        lantern(kb, s * 1.15, base + 1.7, 0.05)

    # ---- front windows (interior x = -model x: SidneyHousing.HouseThree has the same openings)
    wz, wh = base + 0.75, 1.45
    uz, uh = z1 + 0.8, 1.3
    win(5.75, wz, 1.8, wh, (6, 3), shutters=hexc('#2A2D33'), box=wood('#8A5A34'))      # living room (the wing)
    win(-2.1, wz, 1.0, wh, (2, 3))                                                       # gallery, beside the door
    win(0.3, uz, 2.6, uh, (8, 3), box=wood('#8A5A34'))                                   # bedroom, under the gable
    win(-2.4, uz, 0.8, uh, (2, 3), shutters=hexc('#2A2D33'), box=wood('#8A5A34'))      # bedroom, beside the gable

    # ---- beds: lavender, white hydrangeas and boulders before the wing and beside the porch (behind the deck's front)
    g = hexc('#5FAE4E')
    lav = ['#9C7BD6', '#8A6BC9', '#B39BE6']
    whites = ['#FFFFFF', '#F7F3E8']
    for k in range(5):
        bx = 2.3 + k * 1.0
        kb.blob((bx, 0.75, 0.3), 0.36, shade(g, rng.uniform(-0.06, 0.05)), scale=(1, 0.9, 0.85))
        if k % 2 == 0:
            flowers_on(kb, [(bx + math.cos(a) * 0.22, 0.75 + math.sin(a) * 0.2, 0.55) for a in ((0.5, 2.6, 4.7) if kb.cheap else (0.5, 1.9, 3.3, 4.7))], rng, r=0.095, cols=whites)
        else:
            for a in (0.3, 2.0, 3.6, 5.1):
                kb.blob((bx + math.cos(a) * 0.2, 0.75 + math.sin(a) * 0.16, 0.66), 0.07, hexc(rng.choice(lav)), scale=(0.8, 0.8, 3.0))
    for (bx, by, br) in ((6.6, 1.35, 0.42), (5.6, 1.45, 0.34), (3.0, 1.4, 0.3)):
        # (rounded enough that no flat top lies at a porch step's height: SidneyHousing.MeasureType reads the steps from them)
        kb.sphere((bx, by, 0.04), br, 'M_Stone', through('M_Stone', '#D8CAB2'), subdiv=1, scale=(1.4, 1.0, 0.78))
    for bx in (-2.6, -3.1):
        kb.blob((bx, 0.5, 0.28), 0.3, shade(g, 0.03), scale=(1, 0.85, 0.9))
        flowers_on(kb, [(bx + math.cos(a) * 0.18, 0.5 + math.sin(a) * 0.12, 0.48) for a in (0.6, 2.2, 3.8, 5.4)], rng, r=0.09, cols=whites)
    kb.blob((2.0, 0.5, 0.55), 0.3, shade(g, -0.05), scale=(0.8, 0.8, 1.8))           # a clipped cone by the steps
    for s in (-1, 1):                                                               # cream urns of white hydrangeas on the deck
        ux = s * 1.45
        kb.rcyl((ux, 1.55, base), 0.2, 0.42, 'M_Paint', hexc('#EFE8D9'), n=10, r2=0.27)
        kb.rcyl((ux, 1.55, base + 0.4), 0.3, 0.07, 'M_Paint', hexc('#E3DBCB'), n=10)
        kb.blob((ux, 1.55, base + 0.72), 0.32, shade(g, 0.02), scale=(1, 1, 0.75))
        flowers_on(kb, [(ux + math.cos(a) * 0.2, 1.55 + math.sin(a) * 0.2, base + 0.86) for a in ((0.3, 1.8, 3.3, 4.8) if kb.cheap else (0.3, 1.5, 2.7, 3.9, 5.1))], rng, r=0.095, cols=whites)

    # ---- back (seen from behind: its own +x is the house's -x)
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        fx, fw, fh = -H3_FRENCH, 1.6, 2.25
        for s in (-1, 1):
            cx = fx + s * fw / 4
            kb.glass(cx - fw / 4 + 0.1, cx + fw / 4 - 0.1, base + 0.12, base + fh - 0.1, 0.03, 'M_Window')
            kb.fbox((cx, 0.06, base + fh / 2), (0.04, 0.04, fh - 0.2), 'M_Paint', frame)
            for k in range(1, 4):
                kb.fbox((cx, 0.06, base + 0.12 + k * (fh - 0.22) / 4), (fw / 2 - 0.2, 0.04, 0.04), 'M_Paint', frame)
            kb.rbox((cx, 0.03, base + fh / 2), (fw / 2, 0.05, fh), 'M_Paint', frame, r=0.01, segs=1)
            kb.rod((fx + s * 0.08, 0.1, base + 0.95), (fx + s * 0.08, 0.1, base + 1.2), 0.02, 'M_Metal', hexc('#E2B95A'), n=6)
            lantern(kb, fx + s * (fw / 2 + 0.5), base + 1.75, -0.15)
            # potted white hydrangeas in blue pots (rearview.png), close to the wall: the lots are 13.2 m deep
            kb.rcyl((fx + s * (fw / 2 + 0.5), 0.28, base), 0.17, 0.34, 'M_Paint', hexc('#2F4F86'), n=8, r2=0.21)
            kb.blob((fx + s * (fw / 2 + 0.5), 0.28, base + 0.5), 0.24, shade(g, 0.04), scale=(1, 1, 0.8))
            flowers_on(kb, [(fx + s * (fw / 2 + 0.5) + math.cos(a) * 0.15, 0.28 + math.sin(a) * 0.12, base + 0.62) for a in ((0.4, 2.5, 4.6) if kb.cheap else (0.4, 2.0, 3.6, 5.2))], rng, r=0.09, cols=whites)
        for s in (-1, 1):
            kb.rbox((fx + s * (fw / 2 + t / 2), 0.05, base + (fh + t) / 2), (t, 0.12, fh + t), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((fx, 0.05, base + fh + t / 2), (fw + 2 * t + 0.1, 0.14, t), 'M_Trim', trim, r=0.03, segs=1)
        kb.rbox((fx, 0.15, base / 2), (fw + 1.6, 0.3, base), 'M_Stone', stone, r=0.04, segs=1)              # the stone step
        # a little standing-seam lean-to over the French doors on timber brackets (rearview.png's porch, within the lot depth)
        rz0, rz1, rd = base + fh + 0.45, base + fh + 0.25, 0.5
        bldkit._facet(kb, (fx - 1.6, rd, rz1), (fx + 1.6, rd, rz1), (fx + 1.6, 0.02, rz0), (fx - 1.6, 0.02, rz0), metal, 0.1, 0.9, rng, rows=False)
        for s in (-1, 1):
            kb.rbox((fx + s * 1.4, 0.07, rz1 - 0.4), (0.14, 0.12, 0.7), 'M_Wood', timber, r=0.02, segs=1)
            kb.rbox((fx + s * 1.4, rd / 2, rz1 - 0.05), (0.14, rd, 0.14), 'M_Wood', timber, r=0.02, segs=1)
        # the kitchen wall: two trellises of climbing white roses over a raised stone bed of lavender and hydrangeas
        for tx in (-3.3, -5.9):
            for k in range(4):
                if kb.cheap and k == 2:
                    continue
                kb.fbox((tx - 0.45 + k * 0.3, 0.05, 1.9), (0.04, 0.04, 2.3), 'M_Wood', timber)
            for k in range(5):
                if kb.cheap and k % 2:
                    continue
                kb.fbox((tx, 0.07, 0.95 + k * 0.48), (1.0, 0.04, 0.04), 'M_Wood', timber)
            for k in range(4 if kb.cheap else 6):
                kb.blob((tx + rng.uniform(-0.4, 0.4), 0.1, 1.0 + k * (0.57 if kb.cheap else 0.38)), 0.16, shade(g, rng.uniform(-0.05, 0.04)), scale=(1.2, 0.5, 1.0))
            flowers_on(kb, [(tx + rng.uniform(-0.45, 0.45), 0.18, 1.1 + k * (0.5 if kb.cheap else 0.33)) for k in range(4 if kb.cheap else 6)], rng, r=0.07, cols=whites)
        kb.rbox((-4.6, 0.22, 0.22), (4.6, 0.44, 0.44), 'M_Stone', stone, r=0.04, segs=1)
        nb = 5 if kb.cheap else 7
        for k in range(nb):
            bx = -6.7 + k * 4.2 / (nb - 1)
            if k % 2:
                for a in (0.5, 2.6, 4.4):
                    kb.blob((bx + math.cos(a) * 0.15, 0.22 + math.sin(a) * 0.08, 0.66), 0.06, hexc(rng.choice(lav)), scale=(0.8, 0.8, 3.0))
            else:
                kb.blob((bx, 0.22, 0.6), 0.22, shade(g, rng.uniform(-0.05, 0.05)), scale=(1.1, 0.8, 0.8))
                flowers_on(kb, [(bx + math.cos(a) * 0.14, 0.22 + math.sin(a) * 0.08, 0.76) for a in (0.4, 2.2, 4.0)], rng, r=0.08, cols=['#F4A7BE', '#FFFFFF'])
        win(-1.9, uz, 2.8, uh, (10, 3))                                                   # stitching room, under the rear gable
        win(2.5, uz, 1.2, uh, (4, 3))                                                     # upstairs hall, over the stairs

    # ---- the +x end: the wing's living-room and kitchen windows, and upstairs the stitching room's over the wing roof
    with kb.at(T(H3_MX1, 0, 0) @ Rz(-math.pi / 2)):
        win(2.35, wz, 1.4, wh, (2, 3))         # (local +x runs to the back here)
        win(6.45, wz, 1.6, wh, (3, 3))
    with kb.at(T(H3_UX1, 0, 0) @ Rz(-math.pi / 2)):
        win(6.55, uz, 1.0, uh, (2, 3))
    # ---- the -x end, upstairs over the garage roof: the bedroom's side window
    with kb.at(T(H3_MX0, 0, 0) @ Rz(math.pi / 2)):
        win(-2.05, uz, 1.2, uh, (2, 3))        # (local +x runs to the front here)

    # ---- roofs: a navy hip over the upper storey with the timber-trussed front gable and a rear gable, a hip over the
    #      wing with a white chimney, and the garage's (above)
    zr = hip_roof(kb, ucx, -d / 2, uw, d, zt, 0.55, navy, rng, oe=0.3, course=0.9 if kb.cheap else course)
    Lg = d / 2 + 0.3
    zg = gable_roof(kb, 0.3, -Lg / 2, Lg, 5.2, zt, 0.85, navy, rng, rot=math.pi / 2, oe=0.3, og=0.35,
                    fill=siding, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), course=0.7 if kb.cheap else course)
    zg2 = gable_roof(kb, 1.9, -d + Lg / 2, Lg, 4.2, zt, 0.85, navy, rng, rot=-math.pi / 2, oe=0.3, og=0.3,
                     fill=siding, fill_mat='M_Siding', barge=trim, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), course=course, rows=not kb.cheap)
    zw_ = hip_roof(kb, wcx + 0.1, -d / 2, ww + 0.2, d, H3_WING_TOP, 0.6, navy, rng, oe=0.3, course=course, rows=not kb.cheap)
    chimney(kb, 6.35, -4.6, H3_WING_TOP - 0.3, zr + 0.4, col=through('M_Siding', '#F6F3EC'), mat='M_Siding', cap=through('M_Stone', '#C9B79C'))
    # the gable's timber truss (fv.png): a collar beam with a boss, a king post, two raking struts and the brackets
    gy = 0.14
    half = 2.6
    kb.rbox((0.3, gy - 0.07, zt + 0.55), (2 * half - 0.5, 0.16, 0.22), 'M_Wood', timber, r=0.03, segs=1)
    kb.rbox((0.3, gy - 0.07, (zt + 0.55 + zg - 0.15) / 2), (0.2, 0.16, zg - 0.15 - zt - 0.55), 'M_Wood', timber, r=0.03, segs=1)
    for s in (-1, 1):
        beam((0.3 + s * 0.12, zt + 0.66), (0.3 + s * 1.45, zt + 0.55 + 1.3 * 0.85 * 1.0), 0.16, gy, 0.16, timber)
        beam((0.3 + s * (half - 0.15), zt - 0.75), (0.3 + s * (half - 0.15), zt + 0.45), 0.18, gy, 0.16, timber)
        beam((0.3 + s * (half - 0.15), zt - 0.35), (0.3 + s * (half + 0.25), zt + 0.05), 0.12, gy + 0.2, 0.16, timber)
    kb.rcyl((0.3, gy + 0.03, zt + 0.55), 0.17, 0.06, 'M_Wood', shade(timber, 0.08), n=10, axis='y')
    if not kb.cheap:                                    # board-and-batten in the gable, up to its slopes
        for k in range(-4, 5):
            bx = 0.3 + k * 0.52
            top = zt + (half - abs(bx - 0.3)) * 0.85 - 0.2
            if top > zt + 0.25:
                kb.fbox((bx, 0.015, (zt + 0.05 + top) / 2), (0.06, 0.03, top - zt - 0.05), 'M_Siding', batten, skip=('-y',))

    o = kb.obj(name)
    # the garage door: blue carriage panels four across (garage.png) with a row of lites and brass hinges, its own object
    # with its origin on the hinge (the top edge, on the garage's front face) so the game swings it up into the garage
    kd = KB()
    kd.cheap = lite >= 1
    dy = H3_GY0 - 0.08
    gcol = hexc('#3D5A86')
    kd.rbox((gx, dy, 0.05 + gdh / 2), (gdw - 0.02, 0.06, gdh), 'M_Paint', gcol, r=0.02, segs=1)
    for k in range(4):
        px = gx - gdw / 2 + (k + 0.5) * gdw / 4
        for f in ((1,) if kd.cheap else (1, -1)):
            for zc_ in (0.45, 1.15):
                kd.rbox((px, dy + f * 0.035, 0.05 + zc_), (gdw / 4 - 0.16, 0.02, 0.56), 'M_Paint', shade(gcol, 0.06), r=0.01, segs=1)
        kd.glass(px - gdw / 8 + 0.08, px + gdw / 8 - 0.08, 1.75, 2.2, dy + 0.04, 'M_Window')
        kd.fbox((px, dy + 0.05, 1.975), (0.03, 0.03, 0.45), 'M_Paint', shade(gcol, -0.1))
        kd.fbox((px, dy + 0.05, 1.975), (gdw / 4 - 0.16, 0.03, 0.03), 'M_Paint', shade(gcol, -0.1))
    for k in range(1, 4 if not kd.cheap else 1):
        hx = gx - gdw / 2 + k * gdw / 4
        for hz in (0.5, 1.3, 1.95):
            kd.fbox((hx, dy + 0.045, 0.05 + hz), (0.08, 0.02, 0.06), 'M_Metal', hexc('#D9B45A'))
    for s in (-1, 1):
        kd.rod((gx + s * 0.1, dy + 0.08, 0.95), (gx + s * 0.1, dy + 0.08, 1.25), 0.02, 'M_Metal', hexc('#D9B45A'), n=6)
    door = kd.obj(H3_GARAGE_DOOR_NAME, parent=o)
    hinge = Vector((gx, dy, 0.05 + gdh))
    for v in door.data.vertices:
        v.co -= hinge
    door.location = hinge
    meta = dict(w=round(H3_MX1 - H3_GX0, 2), d=round(d, 2), h=round(max(zr, zg, zg2, zw_) + 0.25, 2), eave=round(zt, 2),
                porch=round(deck_d + 3 * 0.32 + 0.01, 2), kind='house', floors=2, tris=kb_tris(o), doors=[[0.0, 0.08]],
                named=True, design='House 3', back=round(d + 0.55, 2), lots=2,
                drive=[round(gx - gdw / 2, 2), round(gx + gdw / 2, 2), round(H3_GY0, 2)], tris_door=kb_tris(door))
    return o, meta


# ======================================================================= NPC houses (Design Team)
# The two "NPC House Models" (npchouses/npc house1.png, npc house2.png, npchouses.png): the placeholder homes SidHousing
# stands on every residential lot no player lives on.  Not buildable, no interior.  Both are one storey with the buildable
# cottages' porch (deck 1.95 m at 0.5 m, three 0.32 m steps: front 2.92 m) centred on the walls, and they stay inside the
# buildable cottages' envelope (x within +-5.1 m, back within 8.35 m), so SidneyHousing.InstallNpcHouses can offer them on
# every lot whose own houses passed the scene checks.  Front view: the viewer's right is -x (as for House 2).
NPC_BASE, NPC_WALL = 0.5, 2.75
NPC_DECK = 1.95


def npc_gable(kb, cx, cy, L, D, zb, pitch, col, rng, rot=0.0, oe=0.45, og=0.4, course=0.44, fill=None, fill_mat='M_Siding',
              barge=None, barge_mat='M_Trim', ends=(True, True), fill_ends=(True, True), plain=0.3):
    """gable_roof with plain barge boards (plain = their depth) and no block where they meet at the ridge (npc house1.png)."""
    thick = 0.18
    zt = gable_roof(kb, cx, cy, L, D, zb, pitch, col, rng, rot=rot, oe=oe, og=og, thick=thick, course=course, fill=fill, fill_mat=fill_mat,
                    barge=None, ends=ends, fill_ends=fill_ends)
    if barge is None:
        return zt
    hd = D / 2
    ze = zb - oe * pitch
    with kb.at(T(cx, cy, 0) @ Rz(rot)):
        for k, xs in enumerate((-L / 2, L / 2)):
            if not ends[k]:
                continue
            sg = -1 if k == 0 else 1
            xe = xs + sg * (og - 0.02)
            for s in (1, -1):
                ye = s * (hd + oe + 0.02)
                poly = [(xe, ye, ze - 0.1), (xe, ye, ze - 0.1 + plain), (xe, 0, zt + thick + plain - 0.12), (xe, 0, zt + thick - 0.12)]
                kb.prism(poly, (sg * 0.16, 0, 0), barge_mat, barge, r=0.03, segs=1)
    return zt


def npc_stoop(kb, pw, stone, sw=1.8):
    """The cottages' stoop: a stone deck (top = the floor, 0.5 m) and three 0.32 m steps (front 2.92 m)."""
    base, deck_d = NPC_BASE, NPC_DECK
    kb.rbox((0, deck_d / 2, base - 0.08), (pw, deck_d, 0.16), 'M_Stone', stone, r=0.03, segs=1)
    kb.rbox((0, deck_d / 2 - 0.05, (base - 0.16) / 2), (pw - 0.12, deck_d - 0.1, base - 0.16), 'M_Stone', shade(stone, -0.06), r=0.04, segs=1)
    for k in range(3):
        top = base * (3 - k) / 4
        kb.rbox((0, deck_d + (k + 0.5) * 0.32, top / 2), (sw, 0.34, top), 'M_Stone', shade(stone, 0.04 - 0.03 * k), r=0.035, segs=1)


def npc_hydrangea(kb, x, y, z, rng, cols, r=0.38, heads=4):
    """A hydrangea: a round green bush with big round flower heads facing out (+y)."""
    g = hexc('#5E9E48')
    kb.blob((x, y, z + r * 0.75), r, shade(g, rng.uniform(-0.05, 0.05)), scale=(1.25, 0.9, 0.85))
    for k in range(heads):
        a = math.pi * (k + 0.5) / heads
        kb.sphere((x + math.cos(a) * r * 0.85, y + math.sin(a) * r * 0.35 + r * 0.3, z + r * (0.95 + 0.25 * math.sin(a)) + rng.uniform(-0.04, 0.06)),
                  r * 0.34, 'M_LeafBlob', hexc(rng.choice(cols)), subdiv=1)


def npc_shrub(kb, x, y, z, r, rng, g='#5FAE4E', flowers=None):
    kb.blob((x, y, z + r * 0.7), r, shade(hexc(g), rng.uniform(-0.06, 0.04)), scale=(1.1, 0.95, 0.85))
    if flowers:
        flowers_on(kb, [(x + math.cos(a) * r * 0.7, y + math.sin(a) * r * 0.45 + r * 0.25, z + r * (1.05 + 0.12 * (k % 2)))
                        for k, a in enumerate([0.3, 1.0, 1.7, 2.4, 2.9, 3.6, 5.3])], rng, r=0.075, cols=flowers)


def npc_vent(kb, x, z, y, col):
    """A louvred gable vent (a frame and four slats)."""
    kb.rbox((x, y + 0.03, z), (0.62, 0.08, 0.52), 'M_Trim', col, r=0.02, segs=1)
    for k in range(4):
        kb.fbox((x, y + 0.08, z - 0.17 + k * 0.115), (0.46, 0.05, 0.05), 'M_Trim', shade(col, -0.15))


def npc_trellis(kb, x, y, z0, z1, w, col, rng, flower_cols):
    """A timber trellis on a +y facing wall plane y (lattice of laths) with a climbing rose on it."""
    for k in range(4):
        kb.fbox((x - w / 2 + k * w / 3, y + 0.05, (z0 + z1) / 2), (0.05, 0.05, z1 - z0), 'M_Wood', col)
    for k in range(5):
        kb.fbox((x, y + 0.09, z0 + (k + 0.5) * (z1 - z0) / 5), (w, 0.04, 0.04), 'M_Wood', col)
    vine(kb, x, y, z0 + 0.1, z1 + 0.1, rng, flower_cols=flower_cols, wiggle=w * 0.3, step=0.42, r=0.2)


def npc_garden_cottage(name, seed, lite=0):
    """NPC House Model 1, "Garden Cottage" (npc house1.png): cream clapboard over a grey stone foundation, rust-orange
    corner boards and barge boards, a dark slate side-gabled roof with a front gable over the living-room wing (a louvred
    vent in it, a white-flowered climber up its corner) and a small second gable behind; the living room's shuttered
    window with a box of pink flowers; a covered entry under its own gable on orange posts with an arched header and a
    hanging lantern; a glazed four-lite timber door, potted topiaries on the stoop and at the foot of the steps; a small
    window on the other side; a cream stone-block chimney.  Back: two small windows and a wide one, a trellis with white
    roses.  Sides: two windows on the wing's side; a shuttered window, a vent and a trellis on the other.  Pink and white
    hydrangeas, round shrubs and boulders along the foundation."""
    rng = random.Random(seed)
    base = NPC_BASE
    w, d = 8.8, 7.6
    zt = base + NPC_WALL
    # the living-room wing (viewer's left in the front view): x range, front.  It stops 0.35 m short of the side wall, so its
    # roof runs back into the main roof behind the side gable instead of poking out of the side wall
    wx0, wx1, wf = 1.42, w / 2 - 0.35, 0.55
    siding = through('M_Siding', '#F6EDDA')
    orange = through('M_Trim', '#B45D2D')     # rust-brown timber trim (the board's barge boards, posts and frames)
    orange_d = through('M_Trim', '#934821')
    roofc = hexc('#3B4256')
    found = through('M_Stone', '#B7AFA3')
    stone = through('M_Stone', '#D9CFC0')
    doorc = wood('#B0602F')
    chim = through('M_Stone', '#E9D7B4')
    pinks = ['#F49AC1', '#F7B6D2', '#EE86B4']
    whites = ['#FFFFFF', '#FFF6DE', '#FBF3E2']
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    course = 0.5 if kb.cheap else 0.38

    # ---- body: stone foundation, cream clapboard, the wing stepping forward, rust corner boards
    kb.rbox((0, -d / 2, base / 2), (w + 0.12, d + 0.12, base), 'M_Stone', found, r=0.04, segs=1)
    # (the wing stands 2 cm proud of the side wall, so the two never share a face; its foundation is 1 cm lower than the
    # stoop's deck, so the installer never takes its top for part of the porch)
    wb = base - 0.01
    kb.rbox(((wx0 + wx1) / 2 + 0.01, (wf - 0.3) / 2, wb / 2), (wx1 - wx0 + 0.14, wf + 0.3 + 0.12, wb), 'M_Stone', found, r=0.04, segs=1)
    kb.rbox((0, -d / 2, (base + zt) / 2), (w, d, zt - base), 'M_Siding', siding, r=0.06, segs=1)
    kb.rbox(((wx0 + wx1) / 2 + 0.01, (wf - 0.3) / 2, (wb + zt) / 2), (wx1 - wx0 + 0.02, wf + 0.3, zt - wb), 'M_Siding', siding, r=0.06, segs=1)
    for (cx, cy) in ((-w / 2, 0.0), (-w / 2, -d), (w / 2, -d), (w / 2, 0.0), (wx1, wf), (wx0, wf)):
        kb.rbox((cx, cy, (base + zt) / 2), (0.22, 0.22, zt - base), 'M_Trim', orange, r=0.03, segs=1)
    # frieze boards under the eaves (front and back) in the rust trim
    kb.rbox(((wx0 - w / 2) / 2, 0.05, zt - 0.12), (w / 2 + wx0 + 0.1, 0.1, 0.22), 'M_Trim', orange, r=0.02, segs=1)
    kb.rbox(((wx1 + w / 2) / 2, 0.05, zt - 0.12), (w / 2 - wx1 + 0.1, 0.1, 0.22), 'M_Trim', orange, r=0.02, segs=1)
    kb.rbox(((wx0 + wx1) / 2, wf + 0.05, zt - 0.12), (wx1 - wx0 + 0.1, 0.1, 0.22), 'M_Trim', orange, r=0.02, segs=1)
    kb.rbox((0, -d - 0.05, zt - 0.12), (w + 0.1, 0.1, 0.22), 'M_Trim', orange, r=0.02, segs=1)

    # ---- roofs: the main side gable and the wing's tall front gable (no finial blocks: the board has plain barge boards)
    zr = npc_gable(kb, 0, -d / 2, w, d, zt, 0.78, roofc, rng, oe=0.45, og=0.32, course=course,
                    fill=siding, fill_mat='M_Siding', barge=orange, barge_mat='M_Trim', plain=0.3)
    wcx, wspan = (wx0 + wx1) / 2, wx1 - wx0
    wl = wf + 2.4                             # back until the main roof buries its ridge
    zw = npc_gable(kb, wcx, wf - wl / 2, wl, wspan, zt, 1.18, roofc, rng, rot=math.pi / 2, oe=0.08, og=0.32, course=course,
                    fill=siding, fill_mat='M_Siding', barge=orange, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), plain=0.3)
    npc_vent(kb, wcx, zt + 0.72, wf + 0.02, orange)

    # ---- the entry (npc house1.png): stoop, two stout rust posts carrying a cream gable whose face is cut by a round arch
    # trimmed in rust, a hanging lantern in the arch
    npc_stoop(kb, 2.8, stone)
    py = NPC_DECK - 0.2
    pspan = 2.6
    zb = zt - 0.1                                  # the porch gable's eaves
    px = pspan / 2 - 0.15
    for s in (-1, 1):
        kb.rbox((s * px, py, base + 0.1), (0.36, 0.36, 0.2), 'M_Stone', stone, r=0.03, segs=1)
        kb.rbox((s * px, py, (base + zb) / 2), (0.26, 0.26, zb - base), 'M_Trim', orange, r=0.03, segs=1)
        kb.fbox((s * px, py / 2, zb - 0.12), (0.18, py, 0.2), 'M_Trim', orange)
    # the arch face: cream spandrels between a semicircle (springing on the posts) and the eaves line, a rust band round it
    rx = px - 0.13
    spring = zb - 0.25 - rx
    yf = py + 0.13
    segs = 10
    for k in range(segs):
        a0, a1 = math.pi * k / segs, math.pi * (k + 1) / segs
        p0 = (math.cos(a0) * rx, spring + math.sin(a0) * rx)
        p1 = (math.cos(a1) * rx, spring + math.sin(a1) * rx)
        kb.prism([(p0[0], yf, p0[1]), (p1[0], yf, p1[1]), (p1[0], yf, zb), (p0[0], yf, zb)], (0, -0.24, 0), 'M_Siding', siding)
        # the rust band: from just inside the arch (it covers the cream face's curved underside: no two surfaces in one
        # place) to 10 cm outside it, deeper than the cream face on both sides
        r0, r1 = rx - 0.03, rx + 0.1
        i0 = (math.cos(a0) * r0, spring + math.sin(a0) * r0); i1 = (math.cos(a1) * r0, spring + math.sin(a1) * r0)
        q0 = (math.cos(a0) * r1, spring + math.sin(a0) * r1); q1 = (math.cos(a1) * r1, spring + math.sin(a1) * r1)
        kb.prism([(i0[0], yf + 0.03, i0[1]), (i1[0], yf + 0.03, i1[1]), (q1[0], yf + 0.03, q1[1]), (q0[0], yf + 0.03, q0[1])], (0, -0.3, 0), 'M_Trim', orange_d)
    kb.rbox((0, yf - 0.1, zb - 0.06), (pspan + 0.12, 0.3, 0.14), 'M_Trim', orange, r=0.02, segs=1)
    pl = NPC_DECK + 0.3 + 1.6
    zp = npc_gable(kb, 0, NPC_DECK + 0.1 - pl / 2, pl, pspan, zb, 0.7, roofc, rng, rot=math.pi / 2, oe=0.18, og=0.12, course=course,
                    fill=siding, fill_mat='M_Siding', barge=orange, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True), plain=0.26)
    # the porch ceiling: behind the arch face (it used to poke out under the beam)
    kb.fbox((0, (yf - 0.3) / 2, zb - 0.2), (pspan - 0.3, yf - 0.3, 0.04), 'M_Wood', wood('#D9A877'))
    # hanging lantern in the arch
    ly = NPC_DECK * 0.62
    kb.rod((0, ly, zb - 0.22), (0, ly, spring + rx - 0.25), 0.02, 'M_PaintedMetal', hexc(DARKIRON), n=4)
    kb.rbox((0, ly, spring + rx - 0.46), (0.22, 0.22, 0.3), 'M_LampGlow', hexc(GLOW), r=0.03, segs=1)
    kb.prism([(-0.17, ly - 0.17, spring + rx - 0.31), (0.17, ly - 0.17, spring + rx - 0.31), (0.17, ly + 0.17, spring + rx - 0.31), (-0.17, ly + 0.17, spring + rx - 0.31)],
             (0, 0, 0.07), 'M_PaintedMetal', hexc(DARKIRON))
    # the porch's side walls: cream cheeks between the posts and the house (the board's recessed entry)
    for s in (-1, 1):
        kb.rbox((s * (px + 0.02), py / 2 - 0.02, (base + zb) / 2 + 0.4), (0.12, py - 0.1, zb - base - 0.8), 'M_Siding', siding, r=0.02, segs=1)
    # the door: four lites over two panels, rust casing, brass knob
    dw, dh = 1.0, 2.15
    kb.rbox((0, 0.02, base + dh / 2), (dw, 0.08, dh), 'M_Wood', doorc, r=0.02, segs=1)
    gx0, gx1, gz0, gz1 = -dw * 0.32, dw * 0.32, base + dh * 0.52, base + dh * 0.9
    kb.glass(gx0, gx1, gz0, gz1, 0.07, 'M_ShopWindow')        # the only M_ShopWindow: the installer finds the door by it
    kb.fbox((0, 0.08, (gz0 + gz1) / 2), (0.06, 0.03, gz1 - gz0), 'M_Wood', shade(doorc, -0.15))
    kb.fbox((0, 0.08, (gz0 + gz1) / 2), (gx1 - gx0, 0.03, 0.06), 'M_Wood', shade(doorc, -0.15))
    for s in (-1, 1):
        kb.rbox((s * dw * 0.2, 0.07, base + dh * 0.24), (dw * 0.3, 0.03, dh * 0.32), 'M_Wood', shade(doorc, 0.08), r=0.015, segs=1)
    kb.sphere((-dw * 0.36, 0.13, base + 1.0), 0.05, 'M_Metal', hexc('#E2B95A'), subdiv=1)
    for s in (-1, 1):
        kb.rbox((s * (dw / 2 + 0.07), 0.05, base + (dh + 0.14) / 2), (0.14, 0.12, dh + 0.14), 'M_Trim', orange, r=0.03, segs=1)
    kb.rbox((0, 0.05, base + dh + 0.07), (dw + 0.38, 0.14, 0.14), 'M_Trim', orange, r=0.03, segs=1)
    # potted topiaries by the door and at the foot of the steps (the tall pots' tops at 0.48-0.53 m: above the step
    # heights the installer reads the porch from, below its deck)
    for s in (-1, 1):
        potted_plant(kb, s * 0.95, 0.5, base, rng, h=0.72, kind='bush', pot=hexc('#D9875F'))
        potted_plant(kb, s * 1.32, 2.42, 0.0, rng, h=1.12, kind='bush', pot=hexc('#D9875F'))

    # ---- front windows: the wing's shuttered living-room window with pink flowers, a small window on the other side
    wz, ww, wh = base + 0.72, 1.45, 1.42
    window(kb, wcx, wz, ww, wh, orange, y=wf, mull=(3, 2), rng=rng, shutters=orange_d)
    kb.rbox((wcx, wf + 0.07, wz + wh + 0.2), (ww + 0.45, 0.14, 0.12), 'M_Trim', orange, r=0.03, segs=1)
    kb.rbox((wcx, wf + 0.2, wz - 0.3), (ww + 0.25, 0.32, 0.28), 'M_Wood', wood('#A8683A'), r=0.04, segs=1)
    for k in range(6):
        px = wcx - (ww + 0.1) / 2 + (k + 0.5) * (ww + 0.1) / 6
        kb.blob((px, wf + 0.26, wz - 0.12), 0.17, shade(hexc('#5FAE4E'), rng.uniform(-0.06, 0.05)), scale=(1.1, 0.8, 0.75))
        kb.sphere((px + rng.uniform(-0.04, 0.04), wf + 0.36, wz - 0.02 + rng.uniform(0, 0.08)), 0.1, 'M_LeafBlob', hexc(rng.choice(pinks + ['#FFFFFF'])), subdiv=1)
    window(kb, -2.8, base + 0.95, 0.95, 1.0, orange, mull=(2, 2), rng=rng)
    # the climber up the wing's outer corner and along its barge board
    vine(kb, wx1 - 0.1, wf, base + 0.1, zt + 0.1, rng, flower_cols=tuple(whites), wiggle=0.12, step=0.3, r=0.16)
    for k in range(6):
        f = (k + 0.5) / 6
        p = (wx1 + 0.05 - f * 1.35, wf + 0.2, zt + 0.15 + f * 1.4 + rng.uniform(-0.06, 0.06))
        kb.blob(p, 0.16 + rng.uniform(-0.02, 0.03), shade(hexc('#5FAE4E'), rng.uniform(-0.08, 0.04)), scale=(1.1, 0.7, 0.85))
        if k % 2 == 0:
            kb.sphere((p[0] + rng.uniform(-0.06, 0.06), p[1] + 0.12, p[2] + 0.04), 0.065, 'M_LeafBlob', hexc(rng.choice(whites)), subdiv=0)

    # ---- front planting (all behind y 1.8: the steps are read from what lies in front of the deck)
    npc_hydrangea(kb, wx1 - 0.55, wf + 0.55, 0.0, rng, whites, r=0.4)
    npc_shrub(kb, wx1 + 0.2, wf + 0.3, 0.0, 0.38, rng)
    npc_hydrangea(kb, wx0 + 0.15, wf + 0.5, 0.0, rng, whites, r=0.3, heads=4)
    npc_hydrangea(kb, -2.75, 0.55, 0.0, rng, pinks, r=0.42)
    npc_shrub(kb, -w / 2 + 0.25, 0.5, 0.0, 0.42, rng)
    npc_shrub(kb, -1.75, 0.45, 0.0, 0.3, rng)
    for (bx, by, bs) in ((wx0 + 0.75, wf + 0.95, 0.26), (-3.6, 1.05, 0.22), (-1.95, 1.0, 0.2), (wx1 - 1.3, wf + 1.0, 0.18)):
        kb.rbox((bx, by, bs * 0.35), (bs * 1.5, bs * 1.2, bs * 0.8), 'M_Stone', through('M_Stone', '#C9C0B2'), r=0.07, segs=1)

    # ---- sides: two windows on the wing's side (+x); a shuttered window, the vent and a trellis on the other (-x)
    for yy, ww2 in ((-1.8, 1.25), (-5.3, 0.9)):
        with kb.at(T(w / 2, yy, 0) @ Rz(-math.pi / 2)):
            window(kb, 0, base + 0.85, ww2, 1.15, orange, mull=(2, 2), rng=rng)
    with kb.at(T(-w / 2, -3.8, 0) @ Rz(math.pi / 2)):
        window(kb, 0, base + 0.75, 1.3, 1.25, orange, mull=(2, 2), rng=rng, shutters=orange_d)
        npc_vent(kb, 0, zt + 1.5, 0.0, orange)
        npc_trellis(kb, -2.1, 0.0, base, zt - 0.4, 0.85, wood('#B47A4A'), rng, whites)
    npc_hydrangea(kb, -w / 2 - 0.3, -2.4, 0.0, rng, pinks, r=0.33, heads=3)
    npc_shrub(kb, -w / 2 - 0.28, -5.6, 0.0, 0.32, rng)
    npc_shrub(kb, w / 2 + 0.3, -3.6, 0.0, 0.34, rng, flowers=whites)

    # ---- back: a small window, the wide window, a trellis with white roses, a small window
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        window(kb, -2.9, base + 0.95, 0.9, 1.0, orange, mull=(2, 2), rng=rng)
        window(kb, -0.2, base + 0.7, 1.9, 1.35, orange, mull=(3, 2), rng=rng)
        window(kb, 2.9, base + 0.95, 0.9, 1.0, orange, mull=(2, 2), rng=rng)
        npc_trellis(kb, 1.55, 0.0, base, zt - 0.5, 0.9, wood('#B47A4A'), rng, whites)
        npc_hydrangea(kb, -3.7, 0.45, 0.0, rng, pinks, r=0.36, heads=4)
        npc_hydrangea(kb, 3.7, 0.45, 0.0, rng, pinks, r=0.4)
        npc_shrub(kb, 1.5, 0.45, 0.0, 0.3, rng, flowers=whites)
        npc_shrub(kb, -1.6, 0.45, 0.0, 0.32, rng)

    # ---- chimney: cream stone blocks with a dark cap, on the ridge right of the entry
    cx, cy = -2.3, -d / 2 + 0.55
    ctop = zr + 0.75
    zc0 = zr - 1.4                            # below this the stack stands inside the roof
    kb.rbox((cx, cy, (zt + zc0) / 2), (0.86, 0.78, zc0 - zt), 'M_Stone', chim, r=0.03, segs=1)
    z, k = zc0, 0
    while z < ctop - 0.05:                    # stone blocks in courses, the joints staggered
        hgt = min(0.3, ctop - z)
        cuts = (-0.45, 0.0, 0.45) if k % 2 == 0 else (-0.45, -0.22, 0.22, 0.45)
        for a, b in zip(cuts, cuts[1:]):
            kb.fbox((cx + (a + b) / 2, cy, z + hgt / 2), (b - a - 0.025, 0.82, hgt - 0.025), 'M_Stone', shade(chim, rng.uniform(-0.06, 0.04)))
        z += hgt
        k += 1
    kb.rbox((cx, cy, ctop + 0.05), (1.02, 0.94, 0.12), 'M_Stone', through('M_Stone', '#4A4E58'), r=0.03, segs=1)
    kb.rbox((cx, cy, ctop + 0.2), (0.7, 0.6, 0.2), 'M_Paint', hexc('#3E424C'), r=0.03, segs=1)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(ctop + 0.3, 2), eave=round(zt, 2), porch=round(NPC_DECK + 3 * 0.32 + 0.01, 2),
                kind='house', floors=1, tris=kb_tris(o), doors=[[0.0, 0.08]], named=True, npc=True, design='NPC House Model 1 (Garden Cottage)',
                back=round(d + 0.5, 2))
    return o, meta


def npc_harbour_townhouse(name, seed, lite=0):
    """NPC House Model 2, "Harbour Townhouse" (npc house2.png): steel-blue lap siding between cream corner pilasters
    under a cream frieze and bracketed cornice, a dark navy hip roof and a cream brick chimney; a centred cream portico
    (columns, an arched opening under a pediment) with a hanging lantern, navy glazed double doors with brass handles
    between two wall lanterns, wide cream steps between cheek blocks with potted topiaries; a cream-framed window either
    side with a box of pink flowers.  The house stands on a paved stone terrace with navy bollards and gold ropes at its
    corners and a round yellow-green tree either side.  Cream and pink hydrangeas and clipped shrubs along the walls.
    Back: three cream-framed windows.  Sides: one window each."""
    rng = random.Random(seed)
    base = NPC_BASE
    w, d = 8.0, 7.6
    zt = base + NPC_WALL + 0.1
    blue = through('M_Siding', '#5D7EA8')
    cream = through('M_Trim', '#F3E7D0')
    cream_d = through('M_Trim', '#E6D6BA')
    roofc = hexc('#363D58')
    navy = hexc('#2F3A5C')
    pave = through('M_Stone', '#D8CEC0')
    stone = through('M_Stone', '#EFE4D2')
    found = through('M_Stone', '#CFC4B4')
    brick = through('M_Stone', '#E7D3B4')
    gold = hexc('#D9AE4E')
    yellows = ['#FFF1B8', '#FBE7A2', '#FFFFFF', '#FFF6D6']
    pinks = ['#F49AC1', '#F7B6D2', '#EE86B4']
    kb = KB()
    kb.ao = ground_ao
    kb.cheap = lite >= 1
    course = 0.5 if kb.cheap else 0.38
    # ---- the paved terrace (top 0.1 m), from the back of the house to the foot of the steps
    tx = 4.95
    kb.rbox((0, (-d - 0.75 + 2.92) / 2, 0.05), (2 * tx, d + 0.75 + 2.92, 0.1), 'M_Stone', pave, r=0.03, segs=1)
    if not kb.cheap:
        for k in range(1, 4):
            yk = 2.92 - k * 0.72
            kb.fbox((0, yk, 0.101), (2 * tx - 0.1, 0.03, 0.004), 'M_Stone', shade(pave, -0.08))
    # ---- body: foundation, blue lap siding, cream pilasters, frieze and cornice
    kb.rbox((0, -d / 2, base / 2 + 0.05), (w + 0.14, d + 0.14, base - 0.1), 'M_Stone', found, r=0.03, segs=1)
    kb.rbox((0, -d / 2, (base + zt) / 2), (w, d, zt - base), 'M_Siding', blue, r=0.05, segs=1)
    for sx in (-1, 1):
        for sy in (0.0, -d):
            kb.rbox((sx * (w / 2 - 0.02), sy + (0.03 if sy == 0 else -0.03), (base + zt) / 2), (0.34, 0.3, zt - base), 'M_Trim', cream, r=0.03, segs=1)
            kb.rbox((sx * (w / 2 - 0.02), sy + (0.03 if sy == 0 else -0.03), zt - 0.15), (0.44, 0.38, 0.22), 'M_Trim', cream_d, r=0.03, segs=1)
    for (cy, sx_, sy_) in ((0.05, w + 0.16, 0.14), (-d - 0.05, w + 0.16, 0.14)):
        kb.rbox((0, cy, zt - 0.2), (sx_, sy_, 0.42), 'M_Trim', cream, r=0.03, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 + 0.05), -d / 2, zt - 0.2), (0.14, d + 0.16, 0.42), 'M_Trim', cream, r=0.03, segs=1)
    # the cornice with its brackets (front and back)
    for yy in (0.0, -d):
        sgn = 1 if yy == 0 else -1
        kb.rbox((0, yy + sgn * 0.2, zt + 0.06), (w + 0.7, 0.42, 0.12), 'M_Trim', cream, r=0.03, segs=1)
        if not kb.cheap:
            n = 9
            for k in range(n):
                bx = -w / 2 + 0.3 + k * (w - 0.6) / (n - 1)
                if abs(bx) < 1.9 and yy == 0:
                    continue
                kb.fbox((bx, yy + sgn * 0.14, zt - 0.06), (0.12, 0.2, 0.18), 'M_Trim', cream_d)
    zr = hip_roof(kb, 0, -d / 2, w, d, zt + 0.12, 0.5, roofc, rng, oe=0.38, course=course)

    # ---- the portico: cheek blocks, wide steps, columns, an arch under a pediment
    npc_stoop(kb, 3.0, stone, sw=2.3)
    for s in (-1, 1):      # cheek blocks (tops at 0.8 m: above the heights the installer reads the porch from)
        kb.rbox((s * 1.37, NPC_DECK + 0.48, 0.4), (0.42, 0.96, 0.8), 'M_Stone', stone, r=0.04, segs=1)
        kb.rbox((s * 1.37, NPC_DECK + 0.47, 0.83), (0.5, 0.98, 0.08), 'M_Stone', shade(stone, -0.05), r=0.02, segs=1)
    pspan, py = 3.0, NPC_DECK - 0.22
    ptop = zt - 0.05
    for s in (-1, 1):
        px = s * (pspan / 2 - 0.18)
        kb.rbox((px, py, base + 0.12), (0.4, 0.4, 0.24), 'M_Trim', cream_d, r=0.03, segs=1)
        kb.rcyl((px, py, base + 0.22), 0.14, ptop - base - 0.55, 'M_Trim', cream, n=10)
        kb.rbox((px, py, ptop - 0.25), (0.38, 0.38, 0.18), 'M_Trim', cream_d, r=0.03, segs=1)
        kb.rbox((s * (pspan / 2 - 0.18), 0.12, (base + ptop) / 2), (0.3, 0.16, ptop - base), 'M_Trim', cream, r=0.03, segs=1)    # pilasters
        kb.fbox((px, py / 2, ptop - 0.08), (0.24, py, 0.26), 'M_Trim', cream)
    kb.rbox((0, py, ptop), (pspan + 0.3, 0.42, 0.36), 'M_Trim', cream, r=0.03, segs=1)
    rx, spring = pspan / 2 - 0.36, ptop - 0.95
    for k in range(8):
        a0, a1 = math.pi * k / 8, math.pi * (k + 1) / 8
        p0 = (math.cos(a0) * rx, spring + math.sin(a0) * (ptop - 0.2 - spring))
        p1 = (math.cos(a1) * rx, spring + math.sin(a1) * (ptop - 0.2 - spring))
        kb.prism([(p0[0], py + 0.18, p0[1]), (p1[0], py + 0.18, p1[1]), (p1[0], py + 0.18, ptop), (p0[0], py + 0.18, ptop)], (0, -0.3, 0), 'M_Trim', cream)
    for s in (-1, 1):
        kb.prism([(s * rx, py + 0.18, spring - 0.05), (s * (rx + 0.2), py + 0.18, spring - 0.05), (s * (rx + 0.2), py + 0.18, ptop), (s * rx, py + 0.18, ptop)], (0, -0.3, 0), 'M_Trim', cream)
    pl = NPC_DECK + 0.3 + 1.0
    gable_roof(kb, 0, NPC_DECK + 0.25 - pl / 2, pl, pspan + 0.2, ptop + 0.18, 0.55, roofc, rng, rot=math.pi / 2, oe=0.22, og=0.2, course=course,
               fill=cream, fill_mat='M_Trim', barge=cream, barge_mat='M_Trim', ends=(False, True), fill_ends=(False, True))
    kb.fbox((0, NPC_DECK / 2, ptop - 0.28), (pspan - 0.2, NPC_DECK - 0.1, 0.04), 'M_Trim', cream_d)
    # hanging lantern in the arch
    lx = NPC_DECK * 0.55
    kb.rod((0, lx, ptop - 0.3), (0, lx, spring + 0.25), 0.02, 'M_PaintedMetal', hexc(DARKIRON), n=4)
    kb.rbox((0, lx, spring + 0.05), (0.24, 0.24, 0.34), 'M_LampGlow', hexc(GLOW), r=0.03, segs=1)
    kb.prism([(-0.19, lx - 0.19, spring + 0.22), (0.19, lx - 0.19, spring + 0.22), (0.19, lx + 0.19, spring + 0.22), (-0.19, lx + 0.19, spring + 0.22)],
             (0, 0, 0.08), 'M_PaintedMetal', hexc(DARKIRON))
    # navy double doors: six lites each over a panel, brass handles, a transom
    dw, dh = 1.5, 2.2
    for s in (-1, 1):
        cxd = s * dw / 4
        kb.rbox((cxd, 0.02, base + dh / 2), (dw / 2 - 0.02, 0.08, dh), 'M_Paint', navy, r=0.02, segs=1)
        kb.rbox((cxd, 0.07, base + dh * 0.2), (dw / 2 - 0.22, 0.03, dh * 0.24), 'M_Paint', shade(navy, 0.1), r=0.015, segs=1)
        kb.rod((s * 0.08, 0.13, base + 0.95), (s * 0.08, 0.13, base + 1.25), 0.022, 'M_Metal', gold, n=6)
    gz0, gz1 = base + dh * 0.42, base + dh * 0.92
    kb.glass(-dw / 2 + 0.12, dw / 2 - 0.12, gz0, gz1, 0.07, 'M_ShopWindow')    # the only M_ShopWindow: the installer finds the door by it
    for gx in (-dw / 2 + 0.12 + (dw - 0.24) * k / 4 for k in range(1, 4)):
        kb.fbox((gx, 0.08, (gz0 + gz1) / 2), (0.05 if abs(gx) > 0.05 else 0.09, 0.03, gz1 - gz0), 'M_Paint', shade(navy, -0.1))
    for gz in (gz0 + (gz1 - gz0) * k / 3 for k in range(1, 3)):
        kb.fbox((0, 0.08, gz), (dw - 0.24, 0.03, 0.05), 'M_Paint', shade(navy, -0.1))
    kb.rbox((0, 0.04, base + dh + 0.08), (dw + 0.3, 0.12, 0.16), 'M_Trim', cream, r=0.02, segs=1)
    for s in (-1, 1):
        kb.rbox((s * (dw / 2 + 0.08), 0.04, base + dh / 2), (0.16, 0.12, dh + 0.1), 'M_Trim', cream, r=0.02, segs=1)
        lantern(kb, s * (dw / 2 + 0.38), base + 1.55, 0.06)
        potted_plant(kb, s * 1.05, 0.62, base, rng, h=0.78, kind='bush', pot=hexc('#D9875F'))

    # ---- front windows: cream frames and casings, flower boxes of pink flowers
    wz, ww, wh = base + 0.72, 1.35, 1.45
    for s in (-1, 1):
        x = s * 2.65
        window(kb, x, wz, ww, wh, cream, mull=(2, 3), rng=rng)
        kb.rbox((x, 0.08, wz + wh + 0.24), (ww + 0.5, 0.16, 0.16), 'M_Trim', cream, r=0.03, segs=1)
        kb.rbox((x, 0.2, wz - 0.3), (ww + 0.25, 0.3, 0.26), 'M_Trim', cream_d, r=0.04, segs=1)
        for k in range(5):
            px = x - (ww + 0.1) / 2 + (k + 0.5) * (ww + 0.1) / 5
            kb.blob((px, 0.26, wz - 0.14), 0.16, shade(hexc('#5FAE4E'), rng.uniform(-0.06, 0.05)), scale=(1.1, 0.8, 0.75))
            kb.sphere((px + rng.uniform(-0.04, 0.04), 0.35, wz - 0.04 + rng.uniform(0, 0.08)), 0.1, 'M_LeafBlob', hexc(rng.choice(pinks + ['#FFFFFF'])), subdiv=1)
    # ---- planting on the terrace along the front (behind y 1.8)
    for s in (-1, 1):
        npc_hydrangea(kb, s * 2.65, 0.55, 0.1, rng, yellows, r=0.4)
        npc_shrub(kb, s * 3.75, 0.5, 0.1, 0.36, rng)
        npc_shrub(kb, s * 1.75, 0.45, 0.1, 0.26, rng)

    # ---- the bollards and their gold ropes, at the terrace's corners
    def bollard(x, y):
        kb.rcyl((x, y, 0.1), 0.09, 0.78, 'M_PaintedMetal', navy, n=6)
        kb.sphere((x, y, 0.92), 0.11, 'M_PaintedMetal', navy, subdiv=1)
        kb.rcyl((x, y, 0.62), 0.11, 0.05, 'M_Metal', gold, n=6)
    def rope(a, b):
        n = 3
        pts = []
        for k in range(n + 1):
            f = k / n
            pts.append((a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, 0.66 - 0.22 * math.sin(math.pi * f)))
        for p, q in zip(pts, pts[1:]):
            kb.rod(p, q, 0.025, 'M_Metal', gold, n=4)
    for s in (-1, 1):
        for (ya, yb) in ((2.75, 1.0), (-d - 0.55, -d + 1.0)):
            bollard(s * (tx - 0.12), ya); bollard(s * (tx - 0.12), yb)
            rope((s * (tx - 0.12), ya), (s * (tx - 0.12), yb))

    # ---- the round trees either side
    # (dx: towards the house; the canopy stays within x +-5.1 m, leaning in over the eaves as in npc house2.png)
    for s in (-1, 1):
        x, y = s * 4.55, -1.9
        kb.rod((x, y, 0.1), (x - s * 0.1, y, 3.0), 0.12, 'M_Wood', wood('#8E5B37'), n=8)
        g = hexc('#9DBE45')
        for (dx, dy, dz, rr) in ((0.3, 0.0, 3.75, 0.82), (-0.05, 0.45, 3.2, 0.5), (0.0, -0.5, 3.25, 0.52), (0.45, 0.55, 4.25, 0.55),
                                 (0.4, -0.5, 4.35, 0.55), (0.75, 0.0, 4.75, 0.5), (-0.05, 0.0, 4.25, 0.5)):
            kb.blob((x - s * dx, y + dy, dz), rr, shade(g, rng.uniform(-0.08, 0.05)), scale=(1, 1, 0.92))
        kb.rbox((x, y, 0.12), (0.5, 0.5, 0.04), 'M_Stone', shade(pave, -0.12), r=0.02, segs=1)

    # ---- sides: one window each, a hydrangea under it
    for s in (-1, 1):
        with kb.at(T(s * w / 2, -2.6, 0) @ Rz(-s * math.pi / 2)):
            window(kb, 0, wz, ww, wh, cream, mull=(2, 3), rng=rng)
            kb.rbox((0, 0.08, wz + wh + 0.24), (ww + 0.5, 0.16, 0.16), 'M_Trim', cream, r=0.03, segs=1)
            npc_hydrangea(kb, 0, 0.45, 0.1, rng, pinks if s > 0 else yellows, r=0.36, heads=4)
            npc_shrub(kb, -2.6, 0.4, 0.1, 0.3, rng)

    # ---- back: three windows, hydrangeas and shrubs
    with kb.at(T(0, -d, 0) @ Rz(math.pi)):
        for x in (-2.65, 0.0, 2.65):
            window(kb, x, wz, ww, wh, cream, mull=(2, 3), rng=rng)
            kb.rbox((x, 0.08, wz + wh + 0.24), (ww + 0.5, 0.16, 0.16), 'M_Trim', cream, r=0.03, segs=1)
        for x, cols in ((-3.5, pinks), (1.3, yellows)):
            npc_hydrangea(kb, x, 0.45, 0.1, rng, cols, r=0.36, heads=4)
        for x in (-2.4, -1.3, 0.0, 2.4, 3.5):
            npc_shrub(kb, x, 0.4, 0.1, 0.28, rng, flowers=pinks if x > 3 else None)

    # ---- chimney: cream brick, right of the entry towards the back
    cx, cy = -2.3, -d * 0.62
    ctop = zr + 1.0
    kb.rbox((cx, cy, (zt + ctop) / 2), (0.85, 0.85, ctop - zt), 'M_Stone', brick, r=0.04, segs=1)
    kb.rbox((cx, cy, ctop + 0.05), (1.0, 1.0, 0.14), 'M_Stone', through('M_Stone', '#F3E9D8'), r=0.03, segs=1)
    kb.rbox((cx, cy, ctop + 0.22), (0.6, 0.6, 0.22), 'M_Paint', hexc('#2F3448'), r=0.03, segs=1)
    o = kb.obj(name)
    meta = dict(w=round(w, 2), d=round(d, 2), h=round(ctop + 0.35, 2), eave=round(zt, 2), porch=round(NPC_DECK + 3 * 0.32 + 0.01, 2),
                kind='house', floors=1, tris=kb_tris(o), doors=[[0.0, 0.08]], named=True, npc=True, design='NPC House Model 2 (Harbour Townhouse)',
                back=round(d + 0.75, 2))
    return o, meta


# ======================================================================= export
def harbour_bungalow(name, lite=0):
    """Recover the existing shingled bungalow, including its porch, from the surveyed town."""
    import bmesh
    from mathutils import Matrix, Vector
    layout = json.load(open(OUT + '/Assets/Sidney/Resources/sidney_layout.json', encoding='utf-8'))
    lot = next(c for c in layout['colliders'] if c.get('relocatedKit') == name)
    cx, cy, cz = lot['c']
    w, h, d = lot['s']
    front, ground = cz - d / 2, cy - h / 2
    bpy.ops.import_scene.fbx(filepath=os.path.abspath(OUT + '/Assets/Sidney/Town/Sidney_-1_0.fbx'))
    obj = next(o for o in bpy.context.selected_objects if o.name.startswith('Buildings_'))
    mesh = obj.data
    mesh.transform(obj.matrix_world)
    obj.parent = None
    obj.matrix_world = Matrix.Identity(4)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    outside = [v for v in bm.verts if abs(v.co.x - cx) > w/2 + 0.6 or
               not front - lot['frontPad'] <= v.co.y <= front + d + 0.6]
    bmesh.ops.delete(bm, geom=outside, context='VERTS')
    if not bm.faces:
        raise ValueError('The source bungalow is missing from the surveyed lot')
    bm.to_mesh(mesh)
    bm.free()
    # The original porch faces south. Give the standalone model the same +Y front as the kit.
    mesh.transform(Matrix.Rotation(math.pi, 4, 'Z') @ Matrix.Translation(Vector((-cx, -front, -ground))))
    obj.name = mesh.name = name
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.object.material_slot_remove_unused()
    for slot in obj.material_slots:
        slot.material = bpy.data.materials.get(slot.material.name.split('.')[0]) or slot.material
    return obj, dict(w=w, d=d, h=h, porch=2.95, stepsX=2.052, back=d, kind='house', floors=1,
                     tris=kb_tris(obj), doors=[[2.052, 0.04]], named=True, npc=True,
                     design='Needle Street bungalow')


def jobs():
    J = []
    for i in range(12):
        J.append(('cozy_shop_%d' % i, lambda n, lite=0, i=i: shophouse(n, 1000 + i, lite=lite)))
    for i in range(10):
        J.append(('cozy_cottage_%d' % i, lambda n, lite=0, i=i: cottage(n, 2000 + i, lite=lite)))
    for i in range(6):
        J.append(('cozy_far_%d' % i, lambda n, lite=0, i=i: background_block(n, 3000 + i)))
    for i in range(len(HOUSES)):
        J.append(('cozy_house_%d' % i, lambda n, lite=0, i=i: house(n, i, lite=lite)))
    for i, (w, d, fl, st) in enumerate(SHOPROWS):
        J.append(('cozy_shoprow_%d' % i, lambda n, lite=0, i=i, w=w, d=d, fl=fl, st=st: shophouse(n, 7000 + i * 11, w, d, fl, kind='shoprow', style=st, lite=lite)))
    for i, (w, d, fl, c) in enumerate(APARTMENTS):
        J.append(('cozy_apartment_%d' % i, lambda n, lite=0, i=i, w=w, d=d, fl=fl, c=c: apartment(n, 9000 + i * 7, w, d, fl, corner=c)))
    J.append(('cozy_arcade_0', lambda n, lite=0: arcade_house(n, 1104, lite=lite)))     # Harbor Arcade (Beacon Avenue)
    J.append(('cozy_restaurant_0', lambda n, lite=0: restaurant_house(n, 1206, lite=lite)))   # Restaurant & Bar (Beacon Avenue)
    J.append(('cozy_cafe_0', lambda n, lite=0: cafe_house(n, 1311, lite=lite)))               # Morning Tide Coffee House (Beacon Avenue)
    J.append(('cozy_house_12', lambda n, lite=0: house_one(n, 1412, lite=lite)))              # House 1 (Design Team; Bevan Avenue 270, buildable)
    J.append(('cozy_house_13', lambda n, lite=0: house_two(n, 1513, lite=lite)))              # House 2 (Design Team; two lots, Oakville Avenue corner, buildable)
    J.append(('cozy_house_14', lambda n, lite=0: house_three(n, 1614, lite=lite)))            # House 3 (Design Team; two lots, Bevan Avenue 288 corner, buildable)
    J.append(('cozy_npc_0', lambda n, lite=0: npc_garden_cottage(n, 1715, lite=lite)))          # NPC House Model 1, Garden Cottage (placeholder on free lots)
    J.append(('cozy_npc_1', lambda n, lite=0: npc_harbour_townhouse(n, 1816, lite=lite)))       # NPC House Model 2, Harbour Townhouse (placeholder on free lots)
    J.append(('cozy_bungalow_0', harbour_bungalow))
    J.append(('cozy_grace_0', lambda n, lite=0: grace_house(n, 1917, lite=lite)))               # Grace's House (Design Team, ticket 14J; Needle Street, an NPC's home)
    return J


def build_budgeted(name, fn):
    """Build; if over the triangle budget, rebuild with lighter detail (lite 1, then 2)."""
    for lite in range(3):
        o, m = fn(name, lite=lite)
        if m['tris'] <= BUDGET[m['kind']] or lite == 2:
            m['lite'] = lite
            m['top'] = round(max(v.co.z for v in o.data.vertices), 2)
            return o, m
        for c in list(o.children):             # (a part of its own, House 2's garage door, goes too: its name stays free)
            cm = c.data
            bpy.data.objects.remove(c, do_unlink=True)
            bpy.data.meshes.remove(cm)
        me = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.meshes.remove(me)


BUDGET = {'shop': 10000, 'shoprow': 10000, 'cottage': 8000, 'house': 8000, 'apartment': 20000, 'far': 1500, 'venue': 22000, 'estate': 60000}

if __name__ == '__main__':
    reset()
    meta = {}
    if os.path.exists(META):
        try:
            meta = json.load(open(META))
        except Exception:
            meta = {}
    for name, fn in jobs():
        if ONLY and not any(name.startswith(p) for p in ONLY):
            continue
        clear_scene()
        o, m = build_budgeted(name, fn)
        if os.environ.get('SIDNEY_META_ONLY'):
            meta[name] = m
            continue
        export([o], TOWN + name + '.fbx')
        flag = '  OVER BUDGET' if m['tris'] > BUDGET[m['kind']] else ''
        print('%-20s w %5.2f d %5.2f h %5.2f porch %4.2f tris %6d%s' % (name, m['w'], m['d'], m['h'], m.get('porch', 0), m['tris'], flag))
        meta[name] = m
    os.makedirs(os.path.dirname(META), exist_ok=True)
    order = sorted(meta, key=lambda k: (k.rsplit('_', 1)[0], int(k.rsplit('_', 1)[1])))
    json.dump({k: meta[k] for k in order}, open(META + ('.check.json' if os.environ.get('SIDNEY_META_ONLY') else ''), 'w'), indent=1)
    print('exported buildings', len(meta), '->', META)
