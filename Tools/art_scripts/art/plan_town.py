"""Plans the 'cozy' additions to the Sidney layout: fills the empty downtown parking lots
with shop-houses and pocket gardens, adds cottages along empty residential frontages,
backyard life, a background skyline outside the playable area, the traffic network,
taxi stands, bunting and string lights.  Writes Resources/sidney_cozy.json and a
debug top-down image."""
import json, math, random, sys
import numpy as np
from PIL import Image, ImageDraw

LAYOUT = '/home/claude/sh/Assets/Sidney/Resources/sidney_layout.json'
MAP = '/mnt/user-data/uploads/SidneyHarbor/Assets/Sidney/Resources/sidney_map.png'
META = __import__('os').path.join(__import__('os').path.dirname(__file__), '..', '..', '..', 'Assets', 'Sidney', 'Resources', 'sidney_buildings_meta.json')
OUT = sys.argv[1] if len(sys.argv) > 1 else '/home/claude/sh/Assets/Sidney/Resources/sidney_cozy.json'
L = json.load(open(LAYOUT))
meta = json.load(open(META))
rng = random.Random(4242)

AVENUES = {'Mount Baker Ave': 160, 'Sidney Ave': 80, 'Beacon Ave': 0, 'Bevan Ave': -80, 'Oakville Ave': -160}
STREETS = {'Fourth St': -305, 'Third St': -235, 'Second St': -165, 'First St': -95}
XB = [(-371.5, -312.5), (-297.0, -242.5), (-227.0, -172.5), (-157.0, -102.5), (-87.0, -34.0)]
AV_WEST, AV_EAST = -372.0, -40.0

# ---------------------------------------------------------------- occupancy grid
RES = 0.5
GX0, GZ0, GX1, GZ1 = -420.0, -300.0, 220.0, 260.0
NX, NZ = int((GX1 - GX0) / RES), int((GZ1 - GZ0) / RES)
occ = np.zeros((NZ, NX), dtype=np.uint8)


def cell(x, z):
    return int((x - GX0) / RES), int((z - GZ0) / RES)


def mark_rect(cx, cz, sx, sz, yaw_deg=0.0, margin=0.0, val=1):
    yaw = math.radians(yaw_deg)
    hx, hz = sx / 2 + margin, sz / 2 + margin
    r = math.hypot(hx, hz)
    i0, j0 = cell(cx - r, cz - r); i1, j1 = cell(cx + r, cz + r)
    i0, j0 = max(0, i0), max(0, j0); i1, j1 = min(NX - 1, i1), min(NZ - 1, j1)
    if i1 < i0 or j1 < j0:
        return
    xs = GX0 + (np.arange(i0, i1 + 1) + 0.5) * RES
    zs = GZ0 + (np.arange(j0, j1 + 1) + 0.5) * RES
    X, Z = np.meshgrid(xs, zs)
    dx, dz = X - cx, Z - cz
    # Unity yaw rotates +Z toward +X: local = R(-yaw) * d
    lx = dx * math.cos(yaw) - dz * math.sin(yaw)
    lz = dx * math.sin(yaw) + dz * math.cos(yaw)
    m = (np.abs(lx) <= hx) & (np.abs(lz) <= hz)
    sub = occ[j0:j1 + 1, i0:i1 + 1]
    sub[m] = np.maximum(sub[m], val)


def rect_free(cx, cz, sx, sz, yaw_deg=0.0, margin=0.0):
    yaw = math.radians(yaw_deg)
    hx, hz = sx / 2 + margin, sz / 2 + margin
    r = math.hypot(hx, hz)
    i0, j0 = cell(cx - r, cz - r); i1, j1 = cell(cx + r, cz + r)
    if i0 < 0 or j0 < 0 or i1 >= NX or j1 >= NZ:
        return False
    xs = GX0 + (np.arange(i0, i1 + 1) + 0.5) * RES
    zs = GZ0 + (np.arange(j0, j1 + 1) + 0.5) * RES
    X, Z = np.meshgrid(xs, zs)
    dx, dz = X - cx, Z - cz
    lx = dx * math.cos(yaw) - dz * math.sin(yaw)
    lz = dx * math.sin(yaw) + dz * math.cos(yaw)
    m = (np.abs(lx) <= hx) & (np.abs(lz) <= hz)
    return not occ[j0:j1 + 1, i0:i1 + 1][m].any()


# roads + sidewalks
for z in AVENUES.values():
    hw = 13.4 if z == 0 else 7.6
    mark_rect((AV_WEST + AV_EAST) / 2, z, AV_EAST - AV_WEST + 6, hw * 2)
for x in STREETS.values():
    mark_rect(x, 0, 14.6, 440)
# existing buildings & solid colliders
for c in L['colliders']:
    if 'c' in c:
        mark_rect(c['c'][0], c['c'][2], c['s'][0], c['s'][2], c.get('yaw', 0), margin=0.8)
    elif 'line' in c:
        (ax, az), (bx, bz) = c['line']
        mx, mz = (ax + bx) / 2, (az + bz) / 2
        ln = math.hypot(bx - ax, bz - az)
        mark_rect(mx, mz, 0.6, ln, math.degrees(math.atan2(bx - ax, bz - az)), margin=0.3)
PROP_R = {'street_tree': 2.2, 'garden_tree': 2.2, 'park_tree': 3, 'wild_tree': 2.5, 'shrub': 1.0, 'mailbox_post': 0.6, 'bench': 1.2,
          'picnic_table': 1.4, 'sidney_lamp': 0.6, 'hedge': 1.0, 'boulder': 1.0, 'planter': 0.8, 'a_board': 0.6, 'bin': 0.5}
LOTS = []
for d in range(2):
    for (x0, x1) in XB:
        if d == 0:
            LOTS.append((x0, x1, 36.0, 72.0, 1))
        else:
            LOTS.append((x0, x1 if x1 < -40 else -48.0, -72.5, -38.0, -1))


def in_lot(x, z, pad=0.5):
    for (x0, x1, za, zb, s) in LOTS:
        if x0 - pad <= x <= x1 + pad and min(za, zb) - pad <= z <= max(za, zb) + pad:
            return True
    return False


removed_props = []
for p in L['props']:
    x, _, z = p['pos']
    if p['id'] == 'parked_car' and in_lot(x, z, 1.0):
        removed_props.append([round(x, 2), round(z, 2)])
        continue
    if p['id'] == 'flowerbed_long':
        mark_rect(x, z, 8.4, 2.0, p.get('yaw', 0), 0.3)
        continue
    if p['id'] == 'parked_car':
        mark_rect(x, z, 2.2, 4.8, p.get('yaw', 0), 0.3)
        continue
    r = PROP_R.get(p['id'])
    if r:
        mark_rect(x, z, r * 2, r * 2)

# keep the shoreline / east of the town clear
mark_rect(100, 0, 260, 600)

buildings, props, grass = [], [], []
SHOPS = sorted([k for k in meta if k.startswith('cozy_shop')])
COTS = sorted([k for k in meta if k.startswith('cozy_cottage')])


def place_building(bid, fx, fz, yaw, m, margin=0.4):
    """fx,fz = centre of the front wall; the footprint extends 'back' (away from the street)."""
    w, d = m['w'], m['d']
    yr = math.radians(yaw)
    fwd = (math.sin(yr), math.cos(yr))
    cx, cz = fx - fwd[0] * d / 2, fz - fwd[1] * d / 2
    extra_front = m.get('porch', 0.0)
    cx2, cz2 = fx - fwd[0] * (d - extra_front) / 2, fz - fwd[1] * (d - extra_front) / 2
    if not rect_free(cx2, cz2, w, d + extra_front, yaw, margin):
        return False
    mark_rect(cx2, cz2, w, d + extra_front, yaw, margin)
    buildings.append({'id': bid, 'pos': [round(fx, 2), 0, round(fz, 2)], 'yaw': yaw, 'size': [w, d, round(m['h'], 2)]})
    return True


# ---------------------------------------------------------------- downtown lots
# Named venues: the first building at a block end becomes a dedicated kit with the same footprint (the id
# changes, the placement and the random sequence do not).  (lot index, end) -> kit id; end 1 is the east end.
VENUES = {}
# Lots left clear: the first building at these block ends is planned (so the random sequence does not change) and
# then left out.  (8, 1) is the Harbor Arcade's former lot (block between Beacon Ave and Bevan Ave, First St end):
# the arcade moved to Beacon Avenue in Nov 2026 (shop POI "arcade" with "venue": "cozy_arcade_0" in
# sidney_layout.json), and the lot is kept free for its residential replacement.
CLEARED = {(8, 1)}
FIRST_AT = {}
for li, (x0, x1, za, zb, s) in enumerate(LOTS):
    zout = zb if s > 0 else za          # edge along the outer avenue
    zin = za if s > 0 else zb
    yaw = 0 if s > 0 else 180
    # row of shop-houses facing the avenue
    x = x0 + 0.6
    k = rng.randrange(len(SHOPS))
    while True:
        bid = SHOPS[k % len(SHOPS)]; k += rng.randint(1, 3)
        m = meta[bid]
        if x + m['w'] > x1 - 0.6:
            break
        fx = x + m['w'] / 2 if s > 0 else x + m['w'] / 2
        if place_building(bid, fx, zout - 0.6 * s, yaw, m, margin=0.15):
            x += m['w'] + rng.uniform(0.2, 1.2)
        else:
            x += 2.0
    # buildings at the two block ends, facing the cross streets
    for end, ex, eyaw in ((0, x0 + 0.6, -90), (1, x1 - 0.6, 90)):
        zz = zout - s * 14.5
        for n in range(2):
            bid = rng.choice(SHOPS + COTS[:4]); m = meta[bid]
            fz = zz - s * m['w'] / 2
            if abs(fz - zin) < m['w'] / 2 + 1:
                break
            if place_building(bid, ex, fz, eyaw, m, margin=0.3):
                FIRST_AT.setdefault((li, end), len(buildings) - 1)
                zz = fz - s * (m['w'] / 2 + 0.8)
            else:
                zz -= s * 3
    # pocket garden in the middle: lawn patch + trees, benches, flowers, string lights
    gx0, gx1 = x0 + 14, x1 - 14
    gz0, gz1 = sorted([zin + 1.5 * s, zout - 14.0 * s])
    if gx1 - gx0 > 8 and gz1 - gz0 > 6:
        grass.append({'c': [round((gx0 + gx1) / 2, 2), round((gz0 + gz1) / 2, 2)], 's': [round(gx1 - gx0, 2), round(gz1 - gz0, 2)]})
        mark_rect((gx0 + gx1) / 2, (gz0 + gz1) / 2, gx1 - gx0, gz1 - gz0)
        cxm, czm = (gx0 + gx1) / 2, (gz0 + gz1) / 2
        props.append({'id': 'flowerbed_round', 'pos': [cxm, 0, czm], 'yaw': 0, 'scale': 0.8})
        for t in range(4):
            tx = gx0 + 2.5 + t * (gx1 - gx0 - 5) / 3
            for tz in (gz0 + 1.8, gz1 - 1.8):
                if rng.random() < 0.75:
                    props.append({'id': 'park_tree', 'species': rng.choice(['maple', 'cherry', 'cherry', 'oak']), 'pos': [round(tx, 2), 0, round(tz, 2)], 'yaw': rng.randint(0, 359), 'scale': round(rng.uniform(0.8, 1.0), 2)})
        for bx in (cxm - 6, cxm + 6):
            props.append({'id': 'bench', 'pos': [round(bx, 2), 0, round(czm - 3.2, 2)], 'yaw': 180 if s > 0 else 0, 'scale': 1})
            props.append({'id': 'bench', 'pos': [round(bx, 2), 0, round(czm + 3.2, 2)], 'yaw': 0 if s > 0 else 180, 'scale': 1})
        props.append({'id': 'picnic_table', 'pos': [round(gx0 + 3, 2), 0, round(czm, 2)], 'yaw': 90, 'scale': 1})
        props.append({'id': 'picnic_table', 'pos': [round(gx1 - 3, 2), 0, round(czm, 2)], 'yaw': 90, 'scale': 1})
        for px in (gx0 + 0.8, gx1 - 0.8):
            for pz in (gz0 + 0.8, gz1 - 0.8):
                props.append({'id': 'planter_large', 'pos': [round(px, 2), 0, round(pz, 2)], 'yaw': 0, 'scale': 0.8})

# ---------------------------------------------------------------- residential frontages
RES_ROWS = [(92.0, 152.0), (168.0, 214.0), (-152.0, -92.0), (-212.0, -168.0)]
for (za, zb) in RES_ROWS:
    for (x0, x1) in XB:
        if x1 > -40:
            x1 = -40
        # cottages facing the cross streets, along the block ends
        for ex, eyaw in ((x0 + 1.0, -90), (x1 - 1.0, 90)):
            z = za + 3
            while z < zb - 3:
                bid = rng.choice(COTS); m = meta[bid]
                fz = z + m['w'] / 2
                if fz + m['w'] / 2 > zb - 2:
                    break
                if place_building(bid, ex - (math.sin(math.radians(eyaw)) * m.get('porch', 0)), fz, eyaw, m, margin=0.8):
                    z = fz + m['w'] / 2 + rng.uniform(3, 6)
                else:
                    z += 2
        # infill along the avenue frontages
        for zf, yaw in ((za + 0.5, 180), (zb - 0.5, 0)):
            x = x0 + 2
            while x < x1 - 2:
                bid = rng.choice(COTS); m = meta[bid]
                fz = zf + (m.get('porch', 0) if yaw == 180 else -m.get('porch', 0))
                fx = x + m['w'] / 2
                if fx + m['w'] / 2 > x1 - 1:
                    break
                if place_building(bid, fx, fz, yaw, m, margin=1.5):
                    x = fx + m['w'] / 2 + 3
                else:
                    x += 1.5
        # backyard life: shrubs, trees, flower beds, a few picnic tables
        for n in range(16):
            px, pz = rng.uniform(x0 + 3, x1 - 3), rng.uniform(za + 3, zb - 3)
            kind = rng.choices(['shrub', 'garden_tree', 'flowerbed_long', 'picnic_table', 'planter', 'bench'], [5, 4, 2, 1, 2, 1])[0]
            size = {'shrub': 2.2, 'garden_tree': 4.4, 'flowerbed_long': 8.6, 'picnic_table': 2.6, 'planter': 1.6, 'bench': 2.2}[kind]
            yaw = rng.choice([0, 90, 180, 270])
            if rect_free(px, pz, size, 2.4 if kind == 'flowerbed_long' else size, yaw, 0.3):
                mark_rect(px, pz, size, 2.4 if kind == 'flowerbed_long' else size, yaw, 0.3)
                e = {'id': kind, 'pos': [round(px, 2), 0, round(pz, 2)], 'yaw': yaw, 'scale': 1, 'variant': rng.randint(0, 5)}
                if kind == 'garden_tree':
                    e['species'] = rng.choice(['maple', 'cherry', 'oak', 'autumn', 'fir'])
                    e['scale'] = round(rng.uniform(0.75, 1.0), 2)
                props.append(e)

# ---------------------------------------------------------------- background skyline (outside the bounds)
far = []
FARS = sorted([k for k in meta if k.startswith('cozy_far')])
def far_row(x0, z0, x1, z1, yaw, rows=3, gap=14):
    n = 0
    for r in range(rows):
        t = 0.0
        ln = math.hypot(x1 - x0, z1 - z0)
        dx, dz = (x1 - x0) / ln, (z1 - z0) / ln
        nx, nz = -math.sin(math.radians(yaw)), -math.cos(math.radians(yaw))
        while t < ln:
            bid = rng.choice(FARS); m = meta[bid]
            fx = x0 + dx * t + nx * r * gap; fz = z0 + dz * t + nz * r * gap
            far.append({'id': bid, 'pos': [round(fx, 1), 0, round(fz, 1)], 'yaw': yaw, 'row': r})
            # trees between rows
            for k in range(3):
                tt = t + rng.uniform(0, m['w'])
                far.append({'id': 'tree', 'species': rng.choice(['maple', 'oak', 'fir', 'fir', 'cherry']), 'pos': [round(x0 + dx * tt + nx * (r * gap + 9), 1), 0, round(z0 + dz * tt + nz * (r * gap + 9), 1)], 'yaw': rng.randint(0, 359)})
            t += m['w'] + rng.uniform(4, 10)
            n += 1
    return n

# west edge of town (beyond the meadow), facing east (+X): the street runs north-south
far_row(-430, -290, -430, 280, 90, rows=4)
# north and south edges, facing the town
far_row(-410, 285, 10, 285, 180, rows=3)
far_row(-410, -300, -20, -300, 0, rows=3)

# ---------------------------------------------------------------- traffic network
nodes, edges = {}, []
def nid(x, z):
    k = '%d,%d' % (round(x), round(z))
    nodes[k] = [x, z]
    return k
for z in AVENUES.values():
    xs = [AV_WEST] + sorted(STREETS.values()) + [AV_EAST if z != 0 else -32.0]
    for a, b in zip(xs[:-1], xs[1:]):
        edges.append([nid(a, z), nid(b, z)])
for x in STREETS.values():
    zs = sorted(AVENUES.values())
    for a, b in zip(zs[:-1], zs[1:]):
        edges.append([nid(x, a), nid(x, b)])
# Keep stable node IDs while fitting turns to the existing street and buildings.
# The marina's pedestrian forecourt starts at x=-53; the southeast apartment
# projects into the former x=-40 turnaround. Neither needs a geometry rebuild.
nodes['-40,160'] = [-55.0, 160]
nodes['-40,-80'] = [-48.0, -80]
# Western nodes were on the exact asphalt boundary; leave room for the body
# corners beyond the centre path during a U-turn.
for z in AVENUES.values():
    nodes['%d,%d' % (round(AV_WEST), round(z))] = [AV_WEST + 2.0, z]
# Residential streets filtered at the middle of the block. The two ends keep a turning head;
# walking and cycling can continue between the planters.
courts = []
for a, b in [('-305,-160','-305,-80'), ('-165,80','-165,160')]:
    edges.remove([a, b])
    ax, az = nodes[a]; bx, bz = nodes[b]
    head_a = nid(ax, az + 34)
    head_b = nid(bx, bz - 34)
    edges.extend([[a, head_a], [head_b, b]])
    courts.append([head_a, head_b])

# Narrower streets (Nov 2026): every kerb moves in towards the centreline by kerbInset (Beacon Avenue by beaconKerbInset)
# and the pavement moves in with it (SidneySurface.Narrow; the scanned surface_plan.bytes keeps the old widths).  The
# lanes moved in too, so a car parked at the wider kerb of a residential street still leaves the lane clear.
traffic = {'courts': courts, 'nodes': nodes, 'edges': edges, 'lane': 1.35, 'beaconLane': 2.6, 'kerbInset': 0.5, 'beaconKerbInset': 1.5,
           'roundabout': [-26.0, 0.0, 7.5]}

# ---------------------------------------------------------------- taxi stands & places
home = next(p for p in L['pois'] if p['kind'] == 'home')
places = [
    {'id': 'home', 'label': 'Bevan Avenue', 'stand': [-121.0, -85.8], 'yaw': 90, 'look': [-114.0, -94.0]},
    {'id': 'beacon', 'label': 'Beacon Avenue Shops', 'stand': [-101.0, -11.0], 'yaw': 90, 'look': [-100.0, -20.0]},
    {'id': 'plaza', 'label': 'Beacon Plaza & Noticeboard', 'stand': [-42.0, 11.0], 'yaw': 270, 'look': [-10.0, 0.0]},
    {'id': 'park', 'label': 'Beacon Park Bandshell', 'stand': [-31.0, 40.0], 'yaw': 180, 'look': [-5.0, 30.0]},
    {'id': 'wharf', 'label': 'Fish Market & Wharf', 'stand': [-36.0, -11.5], 'yaw': 90, 'look': [10.0, 0.0]},
    {'id': 'pier', 'label': 'Fishing Pier', 'stand': [-44.0, -73.5], 'yaw': 90, 'look': [0.0, -80.0]},
    {'id': 'marina', 'label': 'Port Sidney Marina', 'stand': [-38.0, 160.0], 'yaw': 90, 'look': [-14.0, 175.0]},
    {'id': 'library', 'label': 'Sidney Booktown', 'stand': [-160.0, -11.0], 'yaw': 90, 'look': [-152.0, -20.0]},
]
player_car = {'pos': [-121.5, -83.7], 'yaw': 90}      # at the kerb of the narrowed Bevan Avenue
for pl in places + [{'stand': player_car['pos']}]:
    sx, sz = pl['stand']
    for p in L['props']:
        if p['id'] == 'parked_car' and math.hypot(p['pos'][0] - sx, p['pos'][2] - sz) < 7.5:
            removed_props.append([round(p['pos'][0], 2), round(p['pos'][2], 2)])

# ---------------------------------------------------------------- bunting & string lights
bunting = []
for x in np.arange(-360, -40, 22):
    bunting.append([[round(float(x), 1), 6.2, -9.5], [round(float(x), 1), 6.2, 9.5]])       # across Beacon Ave
for x in np.arange(-365, -45, 16):
    for s in (-1, 1):
        bunting.append([[round(float(x), 1), 5.0, 12.2 * s], [round(float(x) + 16, 1), 5.0, 12.2 * s]])  # along the shop fronts
lights = []
for g in grass:
    (cx, cz), (sx, sz) = g['c'], g['s']
    for k in range(3):
        x = cx - sx / 2 + (k + 0.5) * sx / 3
        lights.append([[round(x, 1), 4.2, cz - sz / 2 + 0.5], [round(x, 1), 4.2, cz + sz / 2 - 0.5]])

for key, venue in VENUES.items():
    if key in FIRST_AT and venue in meta:
        buildings[FIRST_AT[key]]['id'] = venue
for key in CLEARED:
    if key in FIRST_AT:
        buildings[FIRST_AT[key]] = None
buildings = [b for b in buildings if b]
out = {'buildings': buildings, 'props': props, 'grass': grass, 'remove': removed_props, 'far': far,
       'traffic': traffic, 'places': places, 'playerCar': player_car, 'bunting': bunting, 'lights': lights}
# Beacon Avenue consolidation (Nov 2026): the shops stand on Beacon Avenue only.  The shop-houses planned above keep the
# random sequence and the gardens' ground as they were; the homes planner then takes them out and puts neighbour homes
# on their ground (Tools/art_scripts/town/plan_neighbour_homes.py, which also trims the pocket gardens and their lights).
sys.path.insert(0, __import__('os').path.join(__import__('os').path.dirname(__file__), '..', 'town'))
import plan_neighbour_homes
plan_neighbour_homes.plan(out, json.loads(json.dumps(L)), meta, json.load(open(__import__('os').path.join(__import__('os').path.dirname(META), 'sidney_plots.json'))))
json.dump(out, open(OUT, 'w'))
print('buildings', len(buildings), 'props', len(props), 'grass', len(grass), 'far', len(far), 'removed', len(removed_props),
      'nodes', len(nodes), 'edges', len(edges), 'bunting', len(bunting))

# ---------------------------------------------------------------- debug image
im = Image.open(MAP).convert('RGB'); W, H = im.size
def w2p(x, z): return ((x + 420) / 640 * W, (260 - z) / 560 * H)
d = ImageDraw.Draw(im)
for b in buildings:
    w, dd, h = b['size']; yr = math.radians(b['yaw']); fx, _, fz = b['pos']
    fwd = (math.sin(yr), math.cos(yr)); rt = (math.cos(yr), -math.sin(yr))
    pts = []
    for (a, c) in ((-w / 2, 0), (w / 2, 0), (w / 2, -dd), (-w / 2, -dd)):
        pts.append(w2p(fx + rt[0] * a + fwd[0] * c, fz + rt[1] * a + fwd[1] * c))
    d.polygon(pts, fill=(250, 170, 190) if 'shop' in b['id'] else (170, 210, 250), outline=(80, 40, 60))
    d.line([w2p(fx - rt[0] * w / 2, fz - rt[1] * w / 2), w2p(fx + rt[0] * w / 2, fz + rt[1] * w / 2)], fill=(255, 0, 0), width=3)
for g in grass:
    (cx, cz), (sx, sz) = g['c'], g['s']
    d.rectangle([w2p(cx - sx / 2, cz + sz / 2), w2p(cx + sx / 2, cz - sz / 2)], outline=(0, 160, 0), width=3)
for p in props:
    x, _, z = p['pos']; px, pz = w2p(x, z)
    d.ellipse([px - 3, pz - 3, px + 3, pz + 3], fill=(0, 120, 0))
for a, b in edges:
    d.line([w2p(*nodes[a]), w2p(*nodes[b])], fill=(255, 220, 0), width=2)
for pl in places:
    px, pz = w2p(*pl['stand']); d.rectangle([px - 6, pz - 6, px + 6, pz + 6], fill=(255, 200, 0), outline=(0, 0, 0))
px, pz = w2p(*player_car['pos']); d.rectangle([px - 6, pz - 6, px + 6, pz + 6], fill=(0, 220, 200), outline=(0, 0, 0))
im.save('/home/claude/art/out/plan.png')
