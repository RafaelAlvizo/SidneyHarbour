"""Spreads the town's places out (SH-087, Dec 2026, approved by the project owner): four of the venues that stood shoulder
to shoulder on Beacon Avenue move to a lot of their own on a nearby street, and a small garden takes each lot they leave.

* PLACES gives each of the four its lot (centre, width x depth, facing: the same form as a neighbour home's lot), the
  street it faces, and where its front wall stands on the lot.  The rest of the shop POI (door, inside, pos) keeps its
  place relative to the front.  The POI gains "street" (ST-6: a shop with no "street" stands on Beacon Avenue) and "lot"
  (no neighbour home is planned there: plan_neighbour_homes.py, run here at the end).
* GARDENS are the lots left on Beacon Avenue: a park (paving with raised lawns, as the Stitchery Garden) with benches,
  trees and flower beds, and an "open" collider, so a rebuild still cuts the old building out (BLD-8).

Writes sidney_layout.json, sidney_cozy.json and Reports/Sidney/PlaceDistribution/plan.txt.  Idempotent.
Run with any python 3:  python plan_places.py -- <project root> [--dry]
Then SidneyHarbor.EditorTools.SidneyPlaceDistribution.Install (the saved scene) and PlayerOnly.
"""
import json, math, os, sys
sys.dont_write_bytecode = True
import plan_neighbour_homes as homes

# front: metres from the lot's front edge back to the building's front wall; along: metres to the building's right of the
# lot's middle (seen from the street: to the left)
PLACES = {
    # (each lot reaches as far back as its building; the setbacks keep planters, benches and cafe tables off the pavement)
    'library':   {'street': 'Sidney Ave', 'lot': {'c': [-193.25, 62.25], 's': [13.5, 19.5], 'yaw': 0},   'front': 1.2, 'along': 0.0},
    'arcade':    {'street': 'Fourth St',  'lot': {'c': [-321.5, 46.0],  's': [17.0, 17.0], 'yaw': 90},   'front': 2.5, 'along': 0.0},
    'stitchery': {'street': 'Third St',   'lot': {'c': [-217.25, -46.0], 's': [17.0, 19.5], 'yaw': 270}, 'front': 1.0, 'along': 0.0},
    'cafe':      {'street': 'Bevan Ave',  'lot': {'c': [-53.3, -61.4],  's': [14.5, 21.2], 'yaw': 180},  'front': 2.2, 'along': 0.0},
}
# the lots they left, seen from Beacon Avenue: x range, side of the avenue (+1 north), the old buildings' cut (as the venue
# lots had it: 1.6 m in front; the Stitchery's eaves; "shopDoor", where the shop's door was: a rebuild keeps the storefronts
# beside it decorative, SidneyPolish.NewShops)
GARDENS = [
    {'id': 'beacon-garden-south', 'name': 'Tidewater Garden', 'x': [-126.0, -103.35], 'side': -1, 'cuts': [([-119.8, -21.5], [12.5, 18.5], {'shopDoor': [-119.8, 0.15, -12.48]}), ([-108.45, -21.5], [10.8, 18.5], {'shopDoor': [-108.45, 0.15, -12.48]})]},
    {'id': 'beacon-garden-east', 'name': 'Thimble Garden', 'x': [-78.05, -69.95], 'side': 1, 'cuts': [([-74.425, 22.2], [9.35, 19.2], {'eaveCut': 0.01, 'eaveMinY': 3.9, 'shopDoor': [-74.0, 0.15, 13.4]})]},
    {'id': 'beacon-garden-west', 'name': 'Lantern Garden', 'x': [-195.05, -184.55], 'side': 1, 'cuts': [([-189.8, 21.5], [12.0, 18.5], {'shopDoor': [-189.8, 0.15, 12.43]})]},
]
GARDEN_FRONT, GARDEN_BACK, GROUND = 12.9, 30.0, 0.18
WALK = 2.6                      # the path between the lawns (the Stitchery Garden's)


def r3(v):
    v = round(v, 3)
    return 0.0 if v == 0 else v


def place(poi, spec):
    """Carry the POI's points rigidly from the front they belong to now to the new one."""
    old = poi['front']
    (ofx, ofz), (orx, orz) = homes.rot(poi['yaw'] + 180)
    yaw = spec['lot']['yaw']
    (fx, fz), (rx, rz) = homes.rot(yaw)
    (cx, cz), (_, depth) = spec['lot']['c'], spec['lot']['s']
    out = depth / 2 - spec['front']
    nx, nz = cx + fx * out + rx * spec['along'], cz + fz * out + rz * spec['along']
    for key in ('pos', 'door', 'inside', 'front'):
        x, y, z = poi[key]
        dx, dz = x - old[0], z - old[2]
        u, v = dx * orx + dz * orz, dx * ofx + dz * ofz            # to the right, forward
        poi[key] = [r3(nx + rx * u + fx * v), y, r3(nz + rz * u + fz * v)] if key != 'front' else None
    poi['front'] = [r3(nx), old[1], r3(nz)]
    poi['yaw'] = (yaw + 180) % 360
    poi['street'] = spec['street']
    poi['lot'] = spec['lot']


def garden(g):
    """The park entry and its dressing.  Local frame: u along the avenue from the lot's west edge, v from the front back."""
    x0, x1 = g['x']; side = g['side']; w = x1 - x0; d = GARDEN_BACK - GARDEN_FRONT
    at = lambda u, v: [r3(x0 + u), r3(side * (GARDEN_FRONT + v))]
    lawns, props = [], []

    def lawn(u0, u1, v0, v1):
        lawns.append({'c': at((u0 + u1) / 2, (v0 + v1) / 2), 's': [r3(u1 - u0), r3(v1 - v0)]})

    def prop(id, u, v, yaw, scale=1, **more):
        x, z = at(u, v)
        props.append(dict({'id': id, 'pos': [x, GROUND, z], 'yaw': yaw, 'scale': scale}, **more))

    paths = 1 if w < 15 else 2
    col = (w - paths * WALK) / (paths + 1)                         # lawn columns, one more than the paths
    kinds = ['cherry', 'maple', 'oak']
    for c in range(paths + 1):
        u0 = c * (col + WALK); u1 = u0 + col; um = (u0 + u1) / 2
        gap = 6.2 if c % 2 == 0 else 9.0                           # a break in the lawn for a bench beside the path
        lawn(u0, u1, 0.6, gap - 1.4); lawn(u0, u1, gap + 1.4, d)
        inner = 1 if c == 0 else -1                                # towards the (first) path
        prop('bench', (u1 - 0.75) if inner > 0 else (u0 + 0.75), gap, 90 if inner > 0 else 270)
        prop('garden_tree', um, 2.6, 24 + 50 * c, 0.72, species=kinds[c % 3])
        prop('garden_tree', um, d - 2.6, 175 - 40 * c, 0.8, species=kinds[(c + 1) % 3])
        prop('flowerbed_long', um, gap + 3.4, 90 if col < 4 else 0, 0.7)
        prop('shrub', um, gap - 2.4 if gap > 8 else d - 5.2, 40 + 30 * c, 0.66)
        prop('flowerbed_round', um, gap, 0, 0.55) if col > 4 else None
    park = {'id': g['id'], 'name': g['name'], 'pave': True, 'center': at(w / 2, d / 2), 'size': [r3(w), r3(d)], 'lawns': lawns}
    return park, props


def plan(layout, log):
    for id, spec in PLACES.items():
        poi = next(p for p in layout['pois'] if p.get('kind') == 'shop' and p.get('id') == id and p.get('venue'))
        was = poi['front']
        place(poi, spec)
        log.append('%s: front (%.2f, %.2f) -> (%.2f, %.2f), %s, building facing %d' % (poi['label'], was[0], was[2], poi['front'][0], poi['front'][2], spec['street'], spec['lot']['yaw']))
    for g in GARDENS:
        park, props = garden(g)
        layout['parks'] = [p for p in layout['parks'] if p['id'] != g['id']] + [park]
        (cx, cz), (sx, sz) = park['center'], park['size']
        area = (cx - sx / 2, cz - sz / 2, cx + sx / 2, cz + sz / 2)
        keep = [p for p in layout['props'] if not (p['id'] in homes.DRESSING and homes.inside(area, p['pos'][0], p['pos'][2]))]
        log.append('%s: %.1f x %.1f m, %d lawns, %d pieces' % (g['name'], sx, sz, len(park['lawns']), len(props)))
        layout['props'] = keep + props
        for (x, z), (w, d), more in g['cuts']:
            box = dict({'c': [x, 8.75, z], 's': [w, 17.2, d], 'yaw': 180 if g['side'] > 0 else 0, 'kind': 'solid', 'open': True, 'frontPad': 1.6}, **more)
            layout['colliders'] = [c for c in layout['colliders'] if not (c.get('open') and c.get('c') == box['c'])] + [box]


def main():
    root = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else '.'
    dry = '--dry' in sys.argv
    res = os.path.join(root, 'Assets', 'Sidney', 'Resources')
    path = {k: os.path.join(res, 'sidney_%s.json' % k) for k in ('cozy', 'layout', 'buildings_meta', 'plots')}
    data = {k: json.load(open(p, encoding='utf-8')) for k, p in path.items()}
    before = {k: json.dumps(data[k]) for k in ('cozy', 'layout')}
    log = []
    plan(data['layout'], log)
    homes.plan(data['cozy'], data['layout'], data['buildings_meta'], data['plots'], log)
    log.append('data ' + ('changed' if any(json.dumps(data[k]) != before[k] for k in before) else 'unchanged (a second run changes nothing)'))
    if not dry:
        rep = os.path.join(root, 'Reports', 'Sidney', 'PlaceDistribution')
        os.makedirs(rep, exist_ok=True)
        open(os.path.join(rep, 'plan.txt'), 'w', encoding='utf-8').write('\n'.join(log) + '\n')
        open(path['cozy'], 'w', encoding='utf-8').write(json.dumps(data['cozy']))
        open(path['layout'], 'w', encoding='utf-8').write(json.dumps(data['layout'], separators=(',', ':')))
    print('\n'.join(log))


if __name__ == '__main__':
    main()
