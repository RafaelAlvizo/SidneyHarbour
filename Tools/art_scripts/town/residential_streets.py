"""Plan residential courts and access lanes against the surveyed asphalt and occupied lots."""
from pathlib import Path
import json
import math
import struct


def layout(town, survey, plots, surface):
    traffic = town['traffic']
    nodes, edges = traffic['nodes'], traffic['edges']
    x0, z0, res, nx, nz = struct.unpack_from('<fffii', surface, 4)

    def road(x, z):
        i, j = math.floor((x-x0)/res), math.floor((z-z0)/res)
        return 0 <= i < nx and 0 <= j < nz and surface[24+j*nx+i] == 1

    courts, lanes, homes = [], [], []
    occupied = []

    def reserve(x, z, width, depth, yaw=0):
        a = math.radians(yaw)
        w = abs(width*math.cos(a)) + abs(depth*math.sin(a))
        d = abs(width*math.sin(a)) + abs(depth*math.cos(a))
        occupied.append((x-w/2, z-d/2, x+w/2, z+d/2))

    for b in survey['colliders']:
        if 'c' in b and b['kind'] in ('solid', 'wall', 'rail', 'step'):
            x, _, z = b['c']
            width, _, depth = b['s']
            reserve(x, z, width, depth, b.get('yaw', 0))
    for p in plots['plots']:
        reserve(*p['center'], *p['size'], p['yaw'])
    for h in town['homes']:
        lot = h['lot']
        reserve(*lot['c'], *lot['s'], lot['yaw'])
    for b in town['buildings']:
        x, _, z = b['pos']
        w, d = b['size'][:2]
        angle = math.radians(b['yaw'])
        reserve(x-math.sin(angle)*d/2, z-math.cos(angle)*d/2, w, d, b['yaw'])
    for park in survey.get('parks', []):
        reserve(*park['center'], *park['size'])
    for prop in survey['props'] + town['props']:
        x, _, z = prop['pos']
        kind = prop['id']
        if 'tree' in kind: reserve(x, z, 1.4, 1.4)
        elif kind == 'hedge': reserve(x, z, prop.get('length',2), 1, prop['yaw'])
        elif kind in ('bench','sidney_lamp','mailbox_post','planter','boulder','flowerbed_long','picnic_table'):
            reserve(x, z, 1.5, 1.5)

    def clear(x, z, w, d, pad=.35):
        return not any(x+w/2+pad > l and x-w/2-pad < r and z+d/2+pad > b and z-d/2-pad < t for l,b,r,t in occupied)

    def home(street, x, z, width, depth, yaw):
        homes.append(dict(street=street, center=[x,z], size=[width,depth], yaw=yaw))
        reserve(x, z, width, depth, yaw)

    # Extend the lane graph to the actual end of each paved residential street.
    for source, (x, z) in list(nodes.items()):
        adjacent = [nodes[b if a == source else a] for a,b in edges if source in (a,b)]
        for direction in (-1, 1):
            if not any(abs(a-x)<1 and (b-z)*direction < -10 for a,b in adjacent): continue
            if any(abs(a-x)<1 and (b-z)*direction > 10 for a,b in adjacent): continue
            distance = 0
            while distance < 100 and road(x,z+distance*direction): distance += res
            if distance < 28 or distance >= 100: continue
            tip = round(z+(distance-res*.5)*direction,2)
            node = source + ('/north' if direction == 1 else '/south')
            nodes[node] = [x,round(tip-2.5*direction,2)]
            edges.append([source,node])
            street = min(survey['lots'], key=lambda p:(p['pos'][0]-x)**2+(p['pos'][1]-tip)**2)['street']
            courts.append(dict(node=node, source=source, tip=[x,tip], direction=direction))
            # Three façades enclose the court, with a walk and garden beyond the rounded turning head.
            for index, dx in enumerate((0,-15.4,15.4)):
                home(street, x+dx, round(tip+direction*(15.4 if index==0 else 14.1),2),
                     13.6 if index==0 else 14.1, 14, 180 if direction==1 else 0)

    for side in (-1, 1):
        row = sorted((c for c in courts if c['direction']==side),key=lambda c:c['tip'][0])
        for i in range(0,len(row)-1,2):
            x,a = row[i]['tip']; y,b = row[i+1]['tip']
            z = round((a+b)*.5+side*3.2,2)
            lanes.append(dict(a=[x,z],b=[y,z],outer=True))
            home('Garden Mews', (x+y)/2,z+side*11.2,14.2,14,180 if side==1 else 0)

    # Look for a service passage between adjacent parallel streets. Only use corridors
    # clear of the permanent inventory, plot reservations, hedges, trunks and other entrances.
    xs = sorted({c['tip'][0] for c in courts})
    for left,right in zip(xs,xs[1:]):
        rows = sorted(z for x,z in nodes.values() if x==left)
        for bottom,top in zip(rows,rows[1:]):
            if top-bottom < 35:continue
            mid = (bottom+top)/2
            for dz in (0,-2,2,-4,4,-6,6,-8,8,-10,10):
                z = round(mid+dz,2)
                a,b = left+4.8,right-4.8
                if not clear((a+b)/2,z,b-a,3.65):continue
                lanes.append(dict(a=[a,z],b=[b,z],outer=False))
                reserve((a+b)/2,z,b-a,3.65)
                for direction in (-1,1):
                    for fraction in (.3,.68):
                        x=round(a+(b-a)*fraction,2)
                        centre=round(z+direction*9.8,2)
                        if clear(x,centre,13.4,13.8,1):
                            home('Garden Lane',x,centre,13.4,13.8,180 if direction==1 else 0)
                break
    # Fill measured gaps along the other residential frontages as well. Small paired
    # lots alternate with more generous setback and spacing on the next block.
    for a,b in edges:
        x,z=nodes[a]; xx,zz=nodes[b]
        if abs(x-xx) > .1 or x not in xs: continue
        lo,hi=sorted((z,zz))
        for flank in (-1,1):
            for f in (.32,.52,.72):
                cz=round(lo+(hi-lo)*f,2)
                cx=round(x+flank*14.3,2)
                if not clear(cx,cz,13.8,13.2,.9): continue
                home('Residential lane',cx,cz,13.2,13.8,270 if flank==1 else 90)
                homes[-1]['infill']=True
    # Each side of the high street is divided by the actual cross streets and avenues.
    # Keep a pair of outer garden blocks. The remaining residential parcels share the
    # same compact frontage, including the blocks beyond the last junction.
    columns = sorted(set(xs) | {min(x for x, z in nodes.values()), max(x for x, z in nodes.values())})
    avenues = sorted({z for a,b in edges for x,z in [nodes[a]] if abs(z-nodes[b][1]) < .1})
    limits = [min(c['tip'][1] for c in courts)] + avenues + [max(c['tip'][1] for c in courts)]
    districts = []
    for j, (low, high) in enumerate(zip(limits, limits[1:])):
        for i, (left, right) in enumerate(zip(columns, columns[1:])):
            roomy = (i == 0 and j == 0) or (i == len(columns)-2 and j == len(limits)-2)
            districts.append(dict(min=[left, low], max=[right, high], roomy=roomy))
    town['residentialStreets'] = dict(courts=courts, alleys=lanes, homes=homes, districts=districts)


def apply_to_project(root):
    resources = root/'Assets/Sidney/Resources'
    get = lambda name: json.loads((resources/name).read_text())
    town = get('sidney_cozy.json')
    # Replanning published data is idempotent.
    for c in town.get('residentialStreets',{}).get('courts',[]):
        town['traffic']['nodes'].pop(c['node'],None)
        town['traffic']['edges'] = [e for e in town['traffic']['edges'] if c['node'] not in e]
    layout(town,get('sidney_layout.json'),get('sidney_plots.json'),(root/'Assets/Sidney/Town/Generated/surface_plan.bytes').read_bytes())
    (resources/'sidney_cozy.json').write_text(json.dumps(town),encoding='utf8')
    print({k:len(v) for k,v in town['residentialStreets'].items()})


if __name__ == '__main__':
    apply_to_project(Path(__file__).resolve().parents[3])
