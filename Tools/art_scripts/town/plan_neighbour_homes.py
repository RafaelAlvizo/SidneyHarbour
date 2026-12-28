"""Plans the neighbour homes that replace every storefront off Beacon Avenue (Beacon Avenue consolidation, Nov 2026).

Sidney Harbour keeps its shops on Beacon Avenue only.  The downtown blocks between Beacon Avenue and Sidney / Bevan
Avenue were filled with shop-houses (plan_town.py: rows facing the outer avenue, block ends facing the cross streets),
and the waterfront walkway south of Beacon Avenue had mixed-use apartment blocks with shop ground floors.  This
planner puts residential houses there instead, on lots of their own:

* every `cozy_shop*` building in sidney_cozy.json is taken out (none of them stands on Beacon Avenue);
* each downtown block gets a row of homes along its outer avenue (Sidney Avenue on the north blocks, Bevan Avenue on
  the south ones) and one home at each block end that meets a cross street (First to Fourth Street), facing it;
* the waterfront lots (layout colliders with "homes": true, cut and left open by SidneyRebuild) get a row of homes
  facing the waterfront walkway, clear of the ends of Bevan and Oakville Avenue;
* the homes are the Design Team's NPC designs (sidney_plots.json "npcTypes": Garden Cottage cozy_npc_0, Harbour
  Townhouse cozy_npc_1), alternating along each street side as SidHousing.NpcType does on the residential lots;
* each lot is a rectangle from the back of the pavement (8.0 m from the street centre line, like the housing plots)
  17 m deep; the porch front sits 3.0 m behind the lot front (BLD-3), the house in the middle of the lot's width;
* the pocket garden of each block shrinks to the ground the homes leave free; its dressing keeps its distance from
  the edge it stood by (planters in the corners, trees along the edges) and its string lights are drawn again;
* a lot the data gives to a venue off Beacon Avenue (a shop POI's "lot" in sidney_layout.json: plan_places.py, SH-087)
  gets no home; the homes beside it keep their designs and places, and the gardens and dressing give way to it too;
* any other town dressing (layout or cozy props) standing inside a home's lot is taken out of the data (LOT-4).

Writes sidney_cozy.json ("homes", "buildings", "grass", "props", "lights"), sidney_layout.json (props), and
Reports/Sidney/BeaconConsolidation/plan.txt + prop-moves.json (the old -> new positions of the dressing the saved-scene
install moves; a rebuild reads the data alone).  Idempotent: the shop-houses are already gone, and the homes, the
gardens and the moved dressing are planned again from the same rules (a second run changes nothing).

Run with any python 3:  python plan_neighbour_homes.py -- <project root> [--dry]
plan_town.py calls plan(...) on its own output, so a regenerated cozy town gets the same homes.
"""
import json, math, os, sys
from infill_streets import bounds as street_bounds

AVENUE_Z = {'Sidney Ave': 80.0, 'Bevan Ave': -80.0}
STREETS = {'Fourth St': -305.0, 'Third St': -235.0, 'Second St': -165.0, 'First St': -95.0}
# the downtown blocks (plan_town.py XB / LOTS): x ranges, outer-avenue side +1 (north) / -1 (south)
XB = [(-371.5, -312.5), (-297.0, -242.5), (-227.0, -172.5), (-157.0, -102.5), (-87.0, -34.0)]
SOUTH_EAST_X1 = -48.0
LOT_FRONT = 8.0          # lot front edge from a street's centre line (plots sit at 7.95-8.0 m, LOT-1)
LOT_DEPTH = 17.0
SETBACK = 3.0            # porch front behind the lot front (BLD-3: 2.5-6 m)
MIN_LOT_W = 12.5         # a design's full width (10.1 m with its terrace) plus 1.2 m each side
INNER = 37.0             # the downtown blocks' inner edge (the Beacon Avenue lots end at |z| 36.5)
WATERFRONT_FRONT = -21.5  # the waterfront walkway's paving starts at x -20.5 (surface plan)
WATERFRONT_BACK = -40.0
AVENUE_CLEAR = 8.0       # a waterfront home's lot keeps this far from an avenue's centre line where its road ends
DRESSING = {'park_tree', 'garden_tree', 'street_tree', 'wild_tree', 'shrub', 'bench', 'picnic_table', 'planter', 'planter_large',
            'flowerbed_round', 'flowerbed_long', 'boulder', 'bin', 'a_board', 'mailbox_post', 'hedge'}
PROP_R = {'street_tree': 1.0, 'garden_tree': 0.8, 'park_tree': 1.0, 'wild_tree': 0.8, 'shrub': 0.6, 'mailbox_post': 0.3, 'bench': 0.9,
          'picnic_table': 1.2, 'sidney_lamp': 0.3, 'boulder': 0.8, 'planter': 0.5, 'planter_large': 0.6, 'a_board': 0.4, 'bin': 0.3,
          'flowerbed_round': 1.2, 'flowerbed_long': 1.2, 'parked_car': 2.4}


def rot(yaw):
    r = math.radians(yaw)
    return (math.sin(r), math.cos(r)), (math.cos(r), -math.sin(r))      # forward (+z local), right (+x local) in x/z


def lot_rect(lot):
    """World axis-aligned rectangle (x0, z0, x1, z1) of a lot (yaw is a multiple of 90)."""
    (cx, cz), (w, d) = lot['c'], lot['s']
    if int(round(lot['yaw'])) % 180 == 0:
        return (cx - w / 2, cz - d / 2, cx + w / 2, cz + d / 2)
    return (cx - d / 2, cz - w / 2, cx + d / 2, cz + w / 2)


def inside(r, x, z, pad=0.0):
    return r[0] - pad <= x <= r[2] + pad and r[1] - pad <= z <= r[3] + pad


def overlap(a, b, pad=0.0):
    return a[0] < b[2] + pad and b[0] < a[2] + pad and a[1] < b[3] + pad and b[1] < a[3] + pad


def obb_rect(cx, cz, w, d, yaw):
    """Axis-aligned bounds of a w x d box centred at cx, cz turned by yaw."""
    r = math.radians(yaw)
    hx = abs(math.cos(r)) * w / 2 + abs(math.sin(r)) * d / 2
    hz = abs(math.sin(r)) * w / 2 + abs(math.cos(r)) * d / 2
    return (cx - hx, cz - hz, cx + hx, cz + hz)


def building_rect(b, meta):
    """Footprint of a kit building (pivot = front wall centre, +z out of the front; porch in front)."""
    m = meta.get(b['id'], {})
    w = b['size'][0] if 'size' in b else m.get('w', 8)
    d = b['size'][1] if 'size' in b else m.get('d', 8)
    porch = m.get('porch', 0.0)
    (fx, fz), _ = rot(b['yaw'])
    x, _, z = b['pos']
    mid = (d - porch) / 2                         # from the pivot, backwards: the box spans -d .. +porch along forward
    return obb_rect(x - fx * mid, z - fz * mid, w, d + porch, b['yaw'])


def subtract(intervals, a, b):
    out = []
    for (u, v) in intervals:
        if b <= u or a >= v:
            out.append((u, v)); continue
        if a > u: out.append((u, a))
        if b < v: out.append((b, v))
    return out


def fill(intervals, min_w=MIN_LOT_W):
    """Equal lots along each free interval."""
    lots = []
    for (u, v) in intervals:
        n = int((v - u) // min_w)
        for k in range(n):
            lots.append((u + k * (v - u) / n, u + (k + 1) * (v - u) / n))
    return lots


def plan(cozy, layout, meta, plots, log=None, moves=None):
    log = log if log is not None else []
    moves = moves if moves is not None else []
    designs = [t for t in plots.get('npcTypes', [])]
    if len(designs) < 2:
        raise SystemExit('sidney_plots.json has no NPC designs ("npcTypes")')
    b0 = {t['prefab']: t for t in designs}
    # ---- 1. every shop-house goes (they all stand off Beacon Avenue: the Beacon storefronts are layout lots)
    shops = [b for b in cozy['buildings'] if b['id'].startswith('cozy_shop')]
    for b in shops:
        if abs(b['pos'][2]) < 30:
            raise SystemExit('a cozy shop-house stands on Beacon Avenue (%s at %s): not expected' % (b['id'], b['pos']))
    cozy['buildings'] = [b for b in cozy['buildings'] if not b['id'].startswith('cozy_shop')]
    log.append('shop-houses taken out of sidney_cozy.json: %d' % len(shops))
    # the obstacles a home must keep clear of: the buildings that stay, the layout's solid boxes that stay
    keep_rects = [(b['id'], building_rect(b, meta)) for b in cozy['buildings']]
    homes_layout = [c for c in layout['colliders'] if c.get('homes')]
    streets = [street_bounds(s) for s in layout.get('infillStreets', [])]
    solid = [('street', rect) for rect in streets]
    for c in layout['colliders']:
        if 'c' not in c or c.get('homes') or c.get('open') or c.get('kind', 'solid') != 'solid':
            continue
        if c['s'][1] < 1.0:
            continue
        solid.append(('collider', obb_rect(c['c'][0], c['c'][2], c['s'][0], c['s'][2], c.get('yaw', 0))))

    homes = []

    def add_home(street, lot_c, lot_w, yaw, side_key, was, depth=LOT_DEPTH):
        (fx, fz), _ = rot(yaw)
        lot = {'c': [round(lot_c[0], 3), round(lot_c[1], 3)], 's': [round(lot_w, 3), depth], 'yaw': yaw}
        homes.append({'street': street, 'lot': lot, 'yaw': yaw, 'side': side_key, 'was': was})

    # ---- 2. the downtown blocks
    for s, avenue in ((1, 'Sidney Ave'), (-1, 'Bevan Ave')):
        za = AVENUE_Z[avenue]
        front = za - s * LOT_FRONT                     # lot front edge along the avenue
        back = front - s * LOT_DEPTH
        band = (min(front, back), max(front, back))
        for bi, (x0, x1) in enumerate(XB):
            if s < 0 and x1 > SOUTH_EAST_X1:
                x1 = SOUTH_EAST_X1
            west_street = next((n for n, x in STREETS.items() if abs(x - (x0 - 7.75)) < 1.5), None)
            east_street = next((n for n, x in STREETS.items() if abs(x - (x1 + 7.75)) < 1.5), None)
            rx0 = STREETS[west_street] + LOT_FRONT if west_street else x0
            rx1 = STREETS[east_street] - LOT_FRONT if east_street else x1
            # the avenue row: free x intervals of the band
            free = [(rx0, rx1)]
            for name, r in keep_rects + solid:
                if r[1] < band[1] and r[3] > band[0] and r[0] < rx1 and r[2] > rx0:
                    free = subtract(free, r[0] - 0.5, r[2] + 0.5)
            row = fill(free)
            yaw = 0 if s > 0 else 180
            for (u, v) in row:
                add_home(avenue, ((u + v) / 2, (front + back) / 2), v - u, yaw, avenue, 'shop-house row')
            # the block ends that meet a cross street: one home facing it
            zin = s * INNER
            zb = (min(zin, back), max(zin, back))
            for street, sgn in ((west_street, -1), (east_street, 1)):
                if not street:
                    continue
                fx_ = STREETS[street] - sgn * LOT_FRONT             # lot front along the cross street
                bx_ = fx_ - sgn * LOT_DEPTH
                # A street across the back of a deep yard only shortens the yard.
                for left, low, right, high in streets:
                    if low < zb[1] and high > zb[0]:
                        if fx_ < left <= bx_: bx_ = left - 0.5
                        if bx_ <= right < fx_: bx_ = right + 0.5
                xr = (min(fx_, bx_), max(fx_, bx_))
                freez = [zb]
                for name, r in keep_rects + solid:
                    if r[0] < xr[1] and r[2] > xr[0] and r[1] < zb[1] and r[3] > zb[0]:
                        freez = subtract(freez, r[1] - 0.5, r[3] + 0.5)
                for (u, v) in fill(freez):
                    add_home(street, ((fx_ + bx_) / 2, (u + v) / 2), v - u, 90 if sgn > 0 else -90, street + (' north' if s > 0 else ' south'), 'shop-house block end', round(abs(bx_ - fx_), 3))

    # ---- 3. the waterfront lots south of Beacon Avenue (old apartment blocks)
    if homes_layout:
        zs = []
        for c in homes_layout:
            r = obb_rect(c['c'][0], c['c'][2], c['s'][0], c['s'][2], c.get('yaw', 0))
            zs.append((r[1], r[3]))
        z0, z1 = min(z for z, _ in zs), max(z for _, z in zs)
        free = [(z0, z1)]
        for n, za in (('Bevan Ave', -80.0), ('Oakville Ave', -160.0)):
            free = subtract(free, za - AVENUE_CLEAR, za + AVENUE_CLEAR)
        band = (WATERFRONT_BACK, WATERFRONT_FRONT)
        for name, r in keep_rects + solid:
            if r[0] < band[1] and r[2] > band[0]:
                for (u, v) in list(free):
                    if r[1] < v and r[3] > u:
                        free = subtract(free, r[1] - 0.5, r[3] + 0.5)
        for (u, v) in fill(free):
            add_home('Waterfront Walkway', ((WATERFRONT_FRONT + WATERFRONT_BACK) / 2, (u + v) / 2), v - u, 90, 'Waterfront', 'waterfront apartment lot')
    # the lot depth along the waterfront is the strip between the walkway and the residential blocks
    for h in homes:
        if h['street'] == 'Waterfront Walkway':
            h['lot']['s'][1] = round(WATERFRONT_FRONT - WATERFRONT_BACK, 3)

    # ---- 4. designs (alternating along each street side, west->east / south->north) and the house on its lot
    by_side = {}
    for h in homes:
        by_side.setdefault(h['side'], []).append(h)
    out = []
    for side in sorted(by_side):
        hs = sorted(by_side[side], key=lambda h: (h['lot']['c'][0], h['lot']['c'][1]))
        for k, h in enumerate(hs):
            t = designs[k % 2]
            lot = h['lot']; yaw = h['yaw']
            (fx, fz), (rx, rz) = rot(yaw)
            d = lot['s'][1]
            lfx, lfz = lot['c'][0] + fx * d / 2, lot['c'][1] + fz * d / 2        # middle of the lot front
            porch = t['porch']['steps'][-1][3] if t.get('porch') else 2.92
            px, pz = lfx - fx * (SETBACK + porch), lfz - fz * (SETBACK + porch)
            bx0, bx1, bz0, bz1, _ = t['bounds']
            if lot['s'][0] < (bx1 - bx0) + 2.0 or SETBACK + porch - bz0 > d - 0.5:
                log.append('REVIEW lot at %s does not fit %s' % (lot['c'], t['prefab']))
            out.append({'id': t['prefab'], 'type': t['id'], 'pos': [round(px, 3), 0, round(pz, 3)], 'yaw': yaw,
                        'street': h['street'], 'lot': lot, 'was': h['was']})
    # Surveyed east-side frontages. The porch, including a retained house's original steps,
    # sits the same distance behind the sidewalk as the homes elsewhere in town.
    for street in layout.get('infillStreets', []):
        row = street.get('eastHomes')
        if not row:
            continue
        start, end = row['frontage']
        depth = row['depth']
        width = (end - start) / len(row['designs'])
        sidewalk = street_bounds(street)[2]
        for index, kit in enumerate(row['designs']):
            z = round(start + (index + 0.5) * width, 3)
            lot = {'c': [round(sidewalk + depth / 2, 3), z], 's': [round(width, 3), depth], 'yaw': 270}
            out.append({'id': kit, 'type': b0[kit]['id'] if kit in b0 else kit,
                        'pos': [round(sidewalk + SETBACK + meta[kit]['porch'], 3), 0, z], 'yaw': 270,
                        'street': street['name'], 'lot': lot, 'was': 'waterfront residential lot'})
    # a venue's lot takes the place of the home planned there (the others keep the design they had)
    venue_lots = [lot_rect(p['lot']) for p in layout['pois'] if p.get('lot')]
    homes = [h for h in out if not any(overlap(lot_rect(h['lot']), v, -3.0) for v in venue_lots)]
    log.append('home lots given to venues: %d' % (len(out) - len(homes)))
    # a venue deeper than a home's lot reaches the side of the lot round the corner: that lot is as much narrower, its home
    # in the middle of what is left
    for h in homes:
        for v in venue_lots:
            r = lot_rect(h['lot'])
            if not overlap(r, v, -0.01):
                continue
            k = 0 if h['yaw'] % 180 == 0 else 1                    # the axis along the home's street
            low, high = (v[k + 2], r[k + 2]) if (v[k] + v[k + 2]) < (r[k] + r[k + 2]) else (r[k], v[k])
            lot = dict(h['lot'], c=list(h['lot']['c']), s=[round(high - low, 3), h['lot']['s'][1]])
            shift = round((low + high) / 2 - lot['c'][k], 3)
            lot['c'][k] = round(lot['c'][k] + shift, 3)
            h['lot'] = lot
            h['pos'][2 * k] = round(h['pos'][2 * k] + shift, 3)
            if lot['s'][0] < MIN_LOT_W:
                log.append('REVIEW lot at %s is too narrow beside a venue' % lot['c'])
            log.append('%s lot at %s: %.2f m wide beside a venue' % (h['street'], lot['c'], lot['s'][0]))

    # ---- 5. the pocket gardens give way, their dressing keeps its distance from the edges it stood by
    lots = [lot_rect(h['lot']) for h in homes] + venue_lots
    grass_new, garden_maps = [], []
    for g in cozy['grass']:
        (cx, cz), (sx, sz) = g['c'], g['s']
        old = (cx - sx / 2, cz - sz / 2, cx + sx / 2, cz + sz / 2)
        new = list(old)
        for r in streets + lots:
            if not overlap(old, r):
                continue
            # trim along the axis the lot reaches in by the least, on the lot's side of the garden
            pen_x = min(new[2], r[2]) - max(new[0], r[0])
            pen_z = min(new[3], r[3]) - max(new[1], r[1])
            if pen_x <= 0 or pen_z <= 0:
                continue
            gcx, gcz = (new[0] + new[2]) / 2, (new[1] + new[3]) / 2
            if pen_x < pen_z:
                if (r[0] + r[2]) / 2 < gcx: new[0] = r[2] + 0.5
                else: new[2] = r[0] - 0.5
            else:
                if (r[1] + r[3]) / 2 < gcz: new[1] = r[3] + 0.5
                else: new[3] = r[1] - 0.5
        new = tuple(new)
        if new[2] - new[0] < 6 or new[3] - new[1] < 5:
            log.append('pocket garden at %s too small after the homes (%.1f x %.1f): taken out' % (g['c'], new[2] - new[0], new[3] - new[1]))
            garden_maps.append((old, None))
            continue
        if new != old:
            log.append('pocket garden at (%.1f, %.1f) %.1f x %.1f -> (%.1f, %.1f) %.1f x %.1f' % (cx, cz, sx, sz, (new[0] + new[2]) / 2, (new[1] + new[3]) / 2, new[2] - new[0], new[3] - new[1]))
        grass_new.append({'c': [round((new[0] + new[2]) / 2, 2), round((new[1] + new[3]) / 2, 2)], 's': [round(new[2] - new[0], 2), round(new[3] - new[1], 2)]})
        garden_maps.append((old, new))
    cozy['grass'] = grass_new

    def remap(x, z, old, new):
        def axis(p, a0, a1, b0, b1):
            if p - a0 <= 4.0: return b0 + (p - a0)
            if a1 - p <= 4.0: return b1 - (a1 - p)
            return min(max(p, b0 + 4.0), b1 - 4.0)
        return axis(x, old[0], old[2], new[0], new[2]), axis(z, old[1], old[3], new[1], new[3])

    props_out, moved, dropped = [], 0, 0
    for p in cozy['props']:
        x, _, z = p['pos']
        gm = next(((o, n) for o, n in garden_maps if inside(o, x, z, 0.1)), None)
        if gm and gm[1] is None:
            dropped += 1; log.append('  dressing %s at (%.1f, %.1f) goes with its garden' % (p['id'], x, z)); continue
        if gm and gm[0] != gm[1]:
            nx, nz = remap(x, z, gm[0], gm[1])
            if abs(nx - x) > 0.01 or abs(nz - z) > 0.01:
                moves.append({'id': p['id'], 'from': [x, z], 'to': [round(nx, 2), round(nz, 2)]})
                p = dict(p); p['pos'] = [round(nx, 2), p['pos'][1], round(nz, 2)]; moved += 1
                x, z = nx, nz
        r = PROP_R.get(p['id'], 0.5)
        if any(inside(l, x, z, r) for l in lots):
            dropped += 1; log.append('  cozy dressing %s at (%.1f, %.1f) stood in a home lot: taken out' % (p['id'], x, z)); continue
        props_out.append(p)
    cozy['props'] = [p for p in props_out if not any(inside(r, p['pos'][0], p['pos'][2], 0.8) for r in streets)]
    cozy['bunting'] = [span for span in cozy['bunting'] if not any(inside(r, p[0], p[2], 0.5) for r in streets for p in span)]
    log.append('pocket garden dressing moved with its garden: %d; cozy dressing taken out: %d' % (moved, dropped))
    # string lights: drawn again over each garden (plan_town.py: three spans across it)
    lights = []
    for g in cozy['grass']:
        (cx, cz), (sx, sz) = g['c'], g['s']
        for k in range(3):
            x = cx - sx / 2 + (k + 0.5) * sx / 3
            lights.append([[round(x, 1), 4.2, round(cz - sz / 2 + 0.5, 2)], [round(x, 1), 4.2, round(cz + sz / 2 - 0.5, 2)]])
    cozy['lights'] = lights

    # ---- 6. layout dressing inside a home's lot (LOT-4: out of the data, not deleted on every build)
    lp_out, lp_drop = [], 0
    for p in layout['props']:
        x, _, z = p['pos']
        r = PROP_R.get(p['id'], 0.5)
        if p['id'] in DRESSING and any(inside(l, x, z, r * 0.5) for l in lots):
            lp_drop += 1; log.append('  layout %s at (%.1f, %.1f) stood in a home lot: taken out' % (p['id'], x, z)); continue
        if p['id'] not in DRESSING and p['id'] != 'parked_car' and any(inside(l, x, z, -0.3) for l in lots):     # (parked cars: TownEnvironment.Parking seats them on the streets)
            log.append('REVIEW layout %s at (%.1f, %.1f) stands in a home lot (not dressing, left)' % (p['id'], x, z))
        lp_out.append(p)
    layout['props'] = lp_out
    log.append('layout dressing taken out of home lots: %d' % lp_drop)

    # ---- 7. checks: lots never overlap one another, a building, a solid box or a street
    for i, a in enumerate(lots):
        for j in range(i + 1, len(lots)):
            if overlap(a, lots[j], -0.01):
                log.append('REVIEW lots %d and %d overlap' % (i, j))
        for name, r in keep_rects + solid:
            if overlap(a, r, -0.05):
                log.append('REVIEW lot %d %s overlaps %s %s' % (i, [round(v, 1) for v in a], name, [round(v, 1) for v in r]))
    cozy['homes'] = homes
    log.append('homes: %d (%s)' % (len(homes), ', '.join('%s %d' % (s, sum(1 for h in homes if h['street'] == s)) for s in sorted(set(h['street'] for h in homes)))))
    log.append('designs: ' + ', '.join('%s %d' % (d, sum(1 for h in homes if h['id'] == d)) for d in sorted(set(h['id'] for h in homes))))
    return homes


def main():
    root = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else '.'
    dry = '--dry' in sys.argv
    res = os.path.join(root, 'Assets', 'Sidney', 'Resources')
    paths = {k: os.path.join(res, 'sidney_%s.json' % k) for k in ('cozy', 'layout', 'buildings_meta', 'plots')}
    cozy = json.load(open(paths['cozy'], encoding='utf-8'))
    layout = json.load(open(paths['layout'], encoding='utf-8'))
    meta = json.load(open(paths['buildings_meta'], encoding='utf-8'))
    plots = json.load(open(paths['plots'], encoding='utf-8'))
    log, moves = [], []
    plan(cozy, layout, meta, plots, log, moves)
    rep = os.path.join(root, 'Reports', 'Sidney', 'BeaconConsolidation')
    os.makedirs(rep, exist_ok=True)
    open(os.path.join(rep, 'plan.txt' if not dry else 'plan-dry.txt'), 'w', encoding='utf-8').write('\n'.join(log) + '\n')
    if not dry:
        if moves or not os.path.exists(os.path.join(rep, 'prop-moves.json')):
            json.dump(moves, open(os.path.join(rep, 'prop-moves.json'), 'w'), indent=1)
        open(paths['cozy'], 'w', encoding='utf-8').write(json.dumps(cozy))                    # the files' own formats
        open(paths['layout'], 'w', encoding='utf-8').write(json.dumps(layout, separators=(',', ':')))
    print('\n'.join(l for l in log if not l.startswith('  ')))


if __name__ == '__main__':
    main()
