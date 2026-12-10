"""Ticket 14J, Grace's House (Dec 2026): the town data for Grace's House and the approved removals.

Idempotent: run it again and nothing changes.  Writes Assets/Sidney/Resources/sidney_layout.json and sidney_cozy.json and
the log Reports/Sidney/GraceHouse/data-plan.txt.

    python Tools/art_scripts/town/plan_grace_house.py -- <project root>

What it does (approved by the user on 2026-12-01, Reports/Sidney/GraceHouse/README.md):
  * the estate: a layout POI {"kind": "estate", "id": "grace"} (the kit, its pivot and yaw, the owner).  The kit's meta
    (sidney_buildings_meta.json cozy_grace_0 "site") gives the lot round it; SidneyPolish.GraceHouse builds it.
  * the storybook lot it replaces: colliders[] box (-60.65, 141.68) gets "open": true (BLD-8: cut, nothing built);
  * every layout prop on the estate's lot goes (the old front hedges, flowerbeds, shrubs, the two mailboxes, the street trees,
    the picnic table, the marina car park's column of cars there); the estate's own trees and mailbox are added;
  * the Pier Hotel: both of its old building boxes (-1, 100) and (7, 112) get "open": true;
  * the sea areas (layout "sea", SidneySeaAreas): the Port Sidney Marina (breakwater, docks) and the hotel's platform become
    open water.  Every prop inside goes (the moored boats, the breakwater boulders, its end light) except the riprap that lines
    the promenade's sea wall (boulders within 4.5 m of the promenade edge x = -15, or of the park shore);
  * the gangway ramp and rail colliders go; the map labels PIER HOTEL and PORT SIDNEY MARINA go;
  * the marina's references move to the promenade beside the estate ("Harbour Promenade"): the postcard POI, the taxi place's
    label and view (sidney_cozy.json places id "marina": the id stays, so taxi and job place indices and pc_marina flags stay).
"""
import json, math, os, sys

ROOT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else '.'
LAYOUT = os.path.join(ROOT, 'Assets/Sidney/Resources/sidney_layout.json')
COZY = os.path.join(ROOT, 'Assets/Sidney/Resources/sidney_cozy.json')
META = os.path.join(ROOT, 'Assets/Sidney/Resources/sidney_buildings_meta.json')
REPORT = os.path.join(ROOT, 'Reports/Sidney/GraceHouse/data-plan.txt')

PIVOT = (-48.75, 141.1)           # front gate on the east sidewalk of Needle Street
YAW = 270
KIT = 'cozy_grace_0'
LOT_BOX = (-60.65, 141.679)       # colliders[] of the storybook lot (cozy_cottage_8) the estate replaces
HOTEL = [(-1.0, 100.0), (7.0, 112.0)]
PROMENADE_X = -15.1

# open water: convex pieces (x, z), counter-clockwise seen from above (+y)
SEA = [
    {'id': 'port-sidney-marina', 'why': "Port Sidney Marina removed (ticket 14J, Grace's House, approved 2026-12-01): breakwater, docks and moorings",
     'pieces': [[[PROMENADE_X, 118.0], [140.0, 118.0], [140.0, 262.0], [PROMENADE_X, 262.0]]]},
    {'id': 'pier-hotel-platform', 'why': "the Pier Hotel's platform removed with it (ticket 14J, approved 2026-12-01): sand, lawns and paving north of the park shore",
     'pieces': [[[PROMENADE_X, 98.5], [6.6, 92.0], [6.6, 118.0], [PROMENADE_X, 118.0]],
                [[6.6, 92.0], [23.2, 80.0], [40.0, 80.0], [40.0, 118.0], [6.6, 118.0]]]},
]
LAND_EDGES = [((PROMENADE_X, 98.5), (PROMENADE_X, 262.0)), ((PROMENADE_X, 98.5), (6.6, 92.0)), ((6.6, 92.0), (23.2, 80.0))]
SEA_PROPS = {'boat', 'boat_small', 'boulder', 'beacon_light', 'driftwood', 'buoy'}

# the estate's own dressing (layout props): two garden trees, its mailbox by the gate
def world_point(x, z, pivot, yaw):
    angle = math.radians(yaw)
    sn, cs = math.sin(angle), math.cos(angle)
    return round(pivot[0] + cs*x + sn*z, 3), round(pivot[1] - sn*x + cs*z, 3)


def estate_props(pivot=PIVOT, yaw=YAW):
    props = []
    for kind, x, z, turn, size, species in [
        ('garden_tree', 9.6, 4.4, 30, 1.15, 'oak'), ('garden_tree', 7.0, -20.5, 80, 1.2, 'maple'),
        ('mailbox_post', 5.6, 5.7, 0, 1.0, None)
    ]:
        wx, wz = world_point(x, z, pivot, yaw)
        prop = {'id': kind, 'pos': [wx, 0.15, wz], 'yaw': (turn + yaw) % 360, 'scale': size}
        if species:
            prop['species'] = species
        props.append(prop)
    return props


def inside_convex(p, poly):
    x, z = p
    n = len(poly)
    for i in range(n):
        ax, az = poly[i]; bx, bz = poly[(i + 1) % n]
        if (bx - ax) * (z - az) - (bz - az) * (x - ax) < 0:
            return False
    return True


def in_sea(x, z):
    return any(inside_convex((x, z), pc) for a in SEA for pc in a['pieces'])


def seg_dist(p, a, b):
    ax, az = a; bx, bz = b; px, pz = p
    dx, dz = bx - ax, bz - az
    t = max(0.0, min(1.0, ((px - ax) * dx + (pz - az) * dz) / (dx * dx + dz * dz)))
    return math.hypot(px - (ax + t * dx), pz - (az + t * dz))


def near_land(x, z, d=4.5):
    return any(seg_dist((x, z), a, b) < d for a, b in LAND_EDGES)


def main():
    log = []
    raw = open(LAYOUT, encoding='utf-8').read()
    L = json.loads(raw)
    meta = json.load(open(META, encoding='utf-8'))
    site = meta[KIT]['site']                       # model frame x0, x1, y0 (back), y1 (front)
    px, pz = PIVOT
    corners = [world_point(x, z, PIVOT, YAW) for x in site[:2] for z in site[2:]]
    xs, zs = zip(*corners)
    sx0, sx1, sz0, sz1 = min(xs), max(xs), min(zs), max(zs)
    log.append('estate site (world): x %.2f..%.2f, z %.2f..%.2f' % (sx0, sx1, sz0, sz1))

    def in_site(x, z, m=0.0):
        return sx0 - m <= x <= sx1 + m and sz0 - m <= z <= sz1 + m

    # ---- colliders: the storybook lot and the hotel become open; the gangway's ramp and rail go
    for c in L['colliders']:
        if 'c' not in c:
            continue
        x, _, z = c['c']
        if c.get('kind', 'solid') == 'solid' and (abs(x - LOT_BOX[0]) < 0.05 and abs(z - LOT_BOX[1]) < 0.05 or any(abs(x - hx) < 0.05 and abs(z - hz) < 0.05 for hx, hz in HOTEL)):
            if not c.get('open'):
                c['open'] = True
                log.append('collider (%.2f, %.2f) %s: "open": true' % (x, z, 'x'.join(str(v) for v in c['s'])))
            # the Pier Hotel's entrance canopy and its posts stand 4.5 m in front of its box (the town-wide pad is 2.4 m)
            if abs(x - HOTEL[0][0]) < 0.05 and abs(z - HOTEL[0][1]) < 0.05 and c.get('frontPad') != 5.0:
                c['frontPad'] = 5.0
                log.append('collider (%.2f, %.2f): "frontPad": 5.0 (the hotel entrance canopy)' % (x, z))
    before = len(L['colliders'])
    def gangway(c):
        if c.get('kind') == 'ramp' and 'c' in c and abs(c['c'][0] + 7.5) < 0.1 and abs(c['c'][2] - 160) < 0.1:
            return True
        if c.get('kind') == 'rail' and 'line' in c and all(abs(p[1] - 161.6) < 0.05 and -15.1 <= p[0] <= 0.1 for p in c['line']):
            return True
        return False
    for c in [c for c in L['colliders'] if gangway(c)]:
        log.append('collider removed: the marina gangway %s %s' % (c.get('kind'), c.get('c') or c.get('line')))
    L['colliders'] = [c for c in L['colliders'] if not gangway(c)]

    # ---- props: the estate's lot, and the sea areas
    kept, gone = [], []
    own = estate_props()
    previous = next((p for p in L['pois'] if p.get('id') == 'grace' and p.get('kind') == 'estate'), None)
    old_props = estate_props((previous['pos'][0], previous['pos'][2]), previous['yaw']) if previous else []
    def matches(p, props):
        return any(q['id'] == p['id'] and abs(q['pos'][0] - p['pos'][0]) < 0.05 and abs(q['pos'][2] - p['pos'][2]) < 0.05 for q in props)
    for p in L['props']:
        x, _, z = p['pos']
        if (in_site(x, z) or matches(p, old_props)) and not matches(p, own):
            gone.append(('estate lot', p)); continue
        if in_sea(x, z) and p['id'] in SEA_PROPS and not (p['id'] == 'boulder' and near_land(x, z)):
            gone.append(('open water', p)); continue
        kept.append(p)
    for why, p in gone:
        log.append('prop removed (%s): %s at (%.2f, %.2f)' % (why, p['id'], p['pos'][0], p['pos'][2]))
    left_in_sea = [p for p in kept if in_sea(p['pos'][0], p['pos'][2])]
    for p in left_in_sea:
        log.append('prop kept in the open water: %s at (%.2f, %.2f, y %.2f)%s' % (p['id'], p['pos'][0], p['pos'][2], p['pos'][1], ' (riprap along the shore)' if p['id'] == 'boulder' else ''))
    for q in estate_props():
        if not any(k['id'] == q['id'] and abs(k['pos'][0] - q['pos'][0]) < 0.05 and abs(k['pos'][2] - q['pos'][2]) < 0.05 for k in kept):
            kept.append(q); log.append('prop added: %s at (%.2f, %.2f)' % (q['id'], q['pos'][0], q['pos'][2]))
    L['props'] = kept

    # ---- POIs: the estate, and the marina postcard on the promenade
    est = [p for p in L['pois'] if p.get('kind') == 'estate' and p.get('id') == 'grace']
    poi = {'kind': 'estate', 'id': 'grace', 'label': "Grace's House", 'owner': 'grace', 'kit': KIT, 'pos': [px, 0, pz], 'yaw': YAW,
           'street': 'Needle Street'}
    if not est:
        L['pois'].append(poi); log.append("POI added: estate grace (Grace's House) at (%.2f, %.2f) yaw %d" % (px, pz, YAW))
    elif est[0] != poi:
        est[0].clear(); est[0].update(poi); log.append('POI updated: estate grace')
    for p in L['pois']:
        if p.get('kind') == 'postcard' and p.get('id') == 'marina':
            want = {'pos': [-18.5, 0.15, 136.0], 'yaw': 90, 'label': 'Harbour Promenade'}
            if any(p.get(k) != v for k, v in want.items()):
                log.append('POI postcard marina: %s -> Harbour Promenade at (-18.5, 136)' % p.get('label')); p.update(want)

    # ---- labels
    n = len(L['labels'])
    L['labels'] = [l for l in L['labels'] if l.get('text') not in ('PIER HOTEL', 'PORT SIDNEY MARINA')]
    if len(L['labels']) != n:
        log.append('map labels removed: PIER HOTEL, PORT SIDNEY MARINA')

    # ---- sea areas
    if L.get('sea') != SEA:
        L['sea'] = SEA; log.append('layout "sea": %s' % ', '.join(a['id'] for a in SEA))

    out = json.dumps(L, separators=(',', ':'), ensure_ascii=False)
    if out != raw:
        open(LAYOUT, 'w', encoding='utf-8', newline='').write(out); log.append('wrote ' + LAYOUT)
    else:
        log.append('sidney_layout.json unchanged')

    # ---- sidney_cozy.json: the taxi place keeps its id and stand; its name and view follow the promenade
    craw = open(COZY, encoding='utf-8').read()
    C = json.loads(craw)
    for pl in C.get('places', []):
        if pl.get('id') == 'marina':
            want = {'label': 'Harbour Promenade', 'look': [-14, 140]}
            if any(pl.get(k) != v for k, v in want.items()):
                pl.update(want); log.append('cozy place marina: label Harbour Promenade, looks at (-14, 140)')
    cout = json.dumps(C, ensure_ascii=False)
    if cout != craw:
        open(COZY, 'w', encoding='utf-8', newline='').write(cout); log.append('wrote ' + COZY)
    else:
        log.append('sidney_cozy.json unchanged')

    os.makedirs(os.path.dirname(REPORT), exist_ok=True)
    open(REPORT, 'w', encoding='utf-8').write('\n'.join(log) + '\n')
    print('\n'.join(log))


if __name__ == '__main__':
    main()
