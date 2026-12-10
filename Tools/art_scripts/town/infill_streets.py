"""Fit new north-south streets into the existing surveyed avenues."""
def bounds(street):
    x = street['x']
    reach = street['roadHalf'] + street['sidewalk']
    return x - reach, street['avenues'][0], x + reach, street['avenues'][-1]


def connect(traffic, street):
    nodes, edges = traffic['nodes'], traffic['edges']
    x = street['x']
    junctions = []
    for z in street['avenues']:
        key = '%g,%g' % (x, z)
        if key not in nodes:
            # Reuse the old turnaround at the end of Mount Baker. A short dead-end
            # inside an intersection would never have room for a turning car.
            end = street.get('endNode') if z == street['avenues'][-1] else None
            if end:
                key = end
                nodes[key] = [x, z]
            else:
                edge = next(e for e in edges if all(nodes[n][1] == z for n in e)
                            and min(nodes[n][0] for n in e) < x < max(nodes[n][0] for n in e))
                i = edges.index(edge)
                nodes[key] = [x, z]
                edges[i:i + 1] = [[edge[0], key], [key, edge[1]]]
        junctions.append(key)
    for a, b in zip(junctions, junctions[1:]):
        if [a, b] not in edges and [b, a] not in edges:
            edges.append([a, b])
