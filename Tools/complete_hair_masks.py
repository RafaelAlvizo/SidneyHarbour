"""Complete the hair channel of the playable characters' colour masks, so a chosen hair colour covers ALL the hair.

Tools/prepare_character.py makes each character's mask (R skin, G iris, B hair with the brows, 1 - A beard) from the
one colour it measures for the hair.  Hair painted in several shades loses some of them: the pale front locks and
grey brows of Grandma Daisy and Cozy Grandpa (their hair stayed silver in front whatever colour was picked), the dark
ends of Autumn Charm's hair.  This pass runs AFTER prepare_character.py, on the game's own files (the FBX, the painted
texture and the mask), and adds to the hair channel what is plainly hair the first pass left out:

  * every texel that has the colours of the hair the mask already holds and NOT those of the skin, the irises or the
    clothes below the hair, on the part of the mesh joined to the hair (a chain of hair-coloured triangles);
  * the brows, even where the first pass took them for skin (hair-coloured patches just above the eyes);
  * locks the first pass took for skin (the temples, the undersides of curls): only plainly of the hair's colours
    (four times likelier than the skin's), only above the mouth, never round the eyes;
  * with "hairEnds": true in Tools/characters.json, the ends of long hair down the back below the hair's floor, down to
    "hairFloor" (looser colours there: the clothes below share the ends' dark shades).  Off by default: a necklace
    that runs behind the neck would join a blonde character's hair through it.

The whites of the eyes, the irises, the skin's own colours, earrings, necklaces and clothes are left as they were.
Only the hair channel grows (and the skin channel is cleared where a texel became hair); nothing is ever removed.
Run it once after prepare_character.py (a second run adds next to nothing).  No Unity, no Blender: numpy and Pillow.

    python Tools/complete_hair_masks.py [id ...]                 # every character in characters_manifest.json
    python Tools/complete_hair_masks.py --preview out.png [id ...]   # also: before / after heads in a strong blue
    python Tools/complete_hair_masks.py --dry [id ...]           # measure only, write nothing

The arithmetic of the preview is the shader's (Shaders/SidneyAvatar.shader): change both together.
"""
import sys, json, struct, zlib, argparse
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
CH = ROOT / 'Assets/Sidney/Avatars/Characters'
MANIFEST = ROOT / 'Assets/Sidney/Avatars/characters_manifest.json'
REGISTRY = ROOT / 'Tools/characters.json'
LUMA = np.array([.299, .587, .114])
HAIR_CONTRAST, HAIR_SHINE = .65, .35


# ------------------------------------------------------------------ binary FBX: the mesh, its triangles and UVs

def _fbx_node(f, ver):
    big = ver >= 7500
    hdr = f.read(25 if big else 13)
    end, nprops, _ = struct.unpack('<QQQ' if big else '<III', hdr[:-1])
    if end == 0: return None
    name = f.read(hdr[-1]).decode('ascii', 'replace')
    props = []
    for _ in range(nprops):
        t = f.read(1)
        if t == b'Y': props.append(struct.unpack('<h', f.read(2))[0])
        elif t == b'C': props.append(f.read(1) != b'\0')
        elif t == b'I': props.append(struct.unpack('<i', f.read(4))[0])
        elif t == b'F': props.append(struct.unpack('<f', f.read(4))[0])
        elif t == b'D': props.append(struct.unpack('<d', f.read(8))[0])
        elif t == b'L': props.append(struct.unpack('<q', f.read(8))[0])
        elif t in b'fdlib':
            n, enc, clen = struct.unpack('<III', f.read(12))
            raw = f.read(clen)
            if enc: raw = zlib.decompress(raw)
            props.append(np.frombuffer(raw, {b'f': '<f4', b'd': '<f8', b'l': '<i8', b'i': '<i4', b'b': 'u1'}[t], n))
        elif t in b'SR': props.append(f.read(struct.unpack('<I', f.read(4))[0]))
        else: raise ValueError('FBX property type %r' % t)
    kids = []
    while f.tell() < end:
        k = _fbx_node(f, ver)
        if k is None: break
        kids.append(k)
    f.seek(end)
    return name, props, kids

def _child(node, name):
    return next((k for k in node[2] if k[0] == name), None)

def fbx_mesh(path):
    """Vertices (n,3; z up), triangles (m,3) and their corner UVs (m,3,2) of the FBX's mesh."""
    with open(path, 'rb') as f:
        if f.read(21) != b'Kaydara FBX Binary  \0': raise ValueError(str(path) + ' is not a binary FBX')
        f.read(2); ver = struct.unpack('<I', f.read(4))[0]
        nodes = []
        while True:
            n = _fbx_node(f, ver)
            if n is None: break
            nodes.append(n)
    objects = next(n for n in nodes if n[0] == 'Objects')
    geo = next(k for k in objects[2] if k[0] == 'Geometry' and _child(k, 'Vertices'))
    v = _child(geo, 'Vertices')[1][0].reshape(-1, 3)
    idx = _child(geo, 'PolygonVertexIndex')[1][0].astype(np.int64)
    layer = _child(geo, 'LayerElementUV')
    uv = _child(layer, 'UV')[1][0].reshape(-1, 2)
    direct = _child(layer, 'ReferenceInformationType')[1][0] == b'IndexToDirect'
    per_corner = _child(layer, 'MappingInformationType')[1][0] == b'ByPolygonVertex'
    uvi = _child(layer, 'UVIndex')[1][0] if direct else None
    corners, start = [], 0
    for e in np.nonzero(idx < 0)[0]:
        for i in range(start + 1, e):
            corners.append((start, i, i + 1))
        start = e + 1
    corners = np.array(corners)
    tri = np.where(idx < 0, ~idx, idx)[corners]
    key = corners if per_corner else tri
    return v, tri, uv[uvi[key]] if direct else uv[key]


# ------------------------------------------------------------------ helpers

def raster_ids(uv, n):
    """The triangle that owns each texel (-1: none)."""
    ids = np.full((n, n), -1, np.int32)
    P = np.stack([uv[:, :, 0] * n, (1 - uv[:, :, 1]) * n], -1)
    for i in range(len(P)):
        ax, ay = P[i, :, 0], P[i, :, 1]
        x0, x1 = int(max(0, np.floor(ax.min()))), int(min(n - 1, np.ceil(ax.max())))
        y0, y1 = int(max(0, np.floor(ay.min()))), int(min(n - 1, np.ceil(ay.max())))
        if x1 < x0 or y1 < y0: continue
        den = (ay[1] - ay[2]) * (ax[0] - ax[2]) + (ax[2] - ax[1]) * (ay[0] - ay[2])
        if abs(den) < 1e-12: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        w0 = ((ay[1] - ay[2]) * (gx - ax[2]) + (ax[2] - ax[1]) * (gy - ay[2])) / den
        w1 = ((ay[2] - ay[0]) * (gx - ax[2]) + (ax[0] - ax[2]) * (gy - ay[2])) / den
        e = -.5 / max(1.0, abs(den)) ** .5          # (half a texel of slack, so thin triangles still own texels)
        inside = (w0 >= e) & (w1 >= e) & (1 - w0 - w1 >= e)
        sub = ids[y0:y1 + 1, x0:x1 + 1]
        sub[inside & (sub < 0)] = i
    return ids

def triangles_by_vertex(t):
    by_v = [[] for _ in range(int(t.max()) + 1)]
    for i, tri in enumerate(t):
        for x in tri: by_v[x].append(i)
    return by_v

def grow(seed, allowed, t, by_v):
    """The triangles joined to the seed through allowed ones (sharing a vertex)."""
    out = seed.copy(); stack = list(np.nonzero(seed)[0])
    while stack:
        i = stack.pop()
        for x in t[i]:
            for j in by_v[x]:
                if allowed[j] and not out[j]: out[j] = True; stack.append(j)
    return out

Q = 24
def colour_bins(c):
    k = np.clip((c * Q).astype(int), 0, Q - 1)
    return (k[..., 0] * Q + k[..., 1]) * Q + k[..., 2]

def histogram(keys):
    h = np.bincount(keys, None, Q ** 3).reshape(Q, Q, Q).astype(np.float64); o = h.copy()
    for ax in range(3): o += .5 * (np.roll(h, 1, ax) + np.roll(h, -1, ax))
    return (o / max(o.sum(), 1)).ravel()


# ------------------------------------------------------------------ the pass

def load(cid):
    v, t, uv = fbx_mesh(CH / cid / (cid + '.fbx'))
    col = np.asarray(Image.open(CH / cid / (cid + '_color.png')).convert('RGB'), np.float32) / 255
    mask_img = Image.open(CH / cid / (cid + '_mask.png'))
    m = np.asarray(mask_img.convert('RGBA'), np.float32) / 255
    return v, t, uv, col, m, mask_img.mode

def complete(cid, entry, cfg):
    """The completed mask (H,W,4 floats) and what was measured."""
    v, t, uv, col, m, mode = load(cid)
    n, nt, hgt = m.shape[0], len(t), v[:, 2].max()
    if col.shape[:2] != m.shape[:2]: col = np.asarray(Image.fromarray((col * 255).astype(np.uint8)).resize((n, n)), np.float32) / 255
    ids = raster_ids(uv, n); has = ids >= 0; tid = np.where(has, ids, 0)
    C = v[t].mean(1); cz = C[:, 2]

    def per_triangle(x):
        s = np.bincount(tid[has], x[has], nt); c = np.bincount(tid[has], None, nt)
        return s / np.maximum(c, 1), c
    hair_t, texels = per_triangle(np.maximum(m[..., 2], 1 - m[..., 3]))
    iris_t, _ = per_triangle(m[..., 1])
    luma = col @ LUMA
    bright_t, _ = per_triangle((luma > .72).astype(np.float32))
    is_hair = (hair_t > .5) & (texels > 0)
    if not is_hair.any(): return None, {'skipped': 'no hair in the mask'}
    floor = np.percentile(cz[is_hair], 1) - .01 * hgt        # the lowest the first pass found hair
    ends = bool(cfg.get('hairEnds', False))
    low = min(floor, float(cfg['hairFloor']) * hgt) if ends and 'hairFloor' in cfg else floor
    by_v = triangles_by_vertex(t)

    # the eyes: round each, the whites and lashes (never hair); just above each, the brow
    iris = (iris_t > .3) & (cz > floor)
    if not iris.any(): return None, {'skipped': 'no irises in the mask'}
    near_eye = np.zeros(nt, bool); brow = np.zeros(nt, bool)
    for side in (C[:, 0] < 0, C[:, 0] >= 0):
        P = C[iris & side]
        if len(P) < 3: continue
        c0 = np.median(P, 0); P = P[np.linalg.norm(P - c0, axis=1) < .04 * hgt]    # (a stray texel of iris paint is not the eye)
        if len(P) < 3: continue
        c0 = np.median(P, 0)
        rx = max(np.percentile(np.abs(P[:, 0] - c0[0]), 95), .004); rz = max(np.percentile(np.abs(P[:, 2] - c0[2]), 95), .004)
        face = np.sign(np.median(P[:, 1]) - np.median(v[:, 1][v[:, 2] > floor]))
        dx = (C[:, 0] - c0[0]) / rx; dz = (C[:, 2] - c0[2]) / rz
        ahead = (C[:, 1] - c0[1]) * face > -2.5 * rx
        near_eye |= (dx ** 2 + dz ** 2 < 2.2 ** 2) & ahead
        brow |= (np.abs(dx) < 2.6) & (dz > 1.1) & (dz < 4.5) & ahead
    sclera = grow(iris, (bright_t > .5) & ~is_hair & near_eye, t, by_v) & ~iris

    # colours: the hair the mask holds, against what is surely not hair (skin, irises, everything below the hair)
    keys = colour_bins(col)
    below = np.where(has, cz[tid], 9) < floor
    Hh = histogram(keys[(m[..., 2] > .9) & has])
    Hn = histogram(keys[has & ((m[..., 0] > .5) | (m[..., 1] > .5) | below) & ~brow[tid]])     # (brows the first pass took for skin)
    p_hair, p_not = Hh[keys], Hn[keys]
    hairish = (p_hair > 2 * p_not) & (p_hair > 2e-6) & ((m[..., 0] < .5) | brow[tid]) & (m[..., 1] < .5)
    # locks the first pass took for skin: plainly the hair's colours, above the mouth, not the lashes
    eye_z = float(np.median(cz[iris]))
    upper = cz > eye_z - .35 * (eye_z - entry['neck'] * hgt)
    hairish |= (p_hair > 4 * p_not) & (p_hair > 2e-6) & (m[..., 0] >= .5) & (m[..., 1] < .5) & ~(near_eye[tid] & (luma < .3)) & upper[tid]

    # the back of the body: facing backwards and behind the neck (a big head's middle is in front of the chest)
    neck_z = entry['neck'] * hgt
    band = (np.abs(v[:, 2] - neck_z) < .03 * hgt) & (np.abs(v[:, 0]) < .06 * hgt)
    neck_y = float(np.median(v[:, 1][band & (np.abs(v[:, 1] - np.median(v[:, 1][band])) < .08 * hgt)])) if band.any() else float(np.median(v[:, 1]))
    front = np.sign(np.median(C[iris][:, 1]) - neck_y) or 1.0
    Pt = v[t]; nrm = np.cross(Pt[:, 1] - Pt[:, 0], Pt[:, 2] - Pt[:, 0]); nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-12)
    if np.median(nrm[iris][:, 1]) * front < 0: nrm = -nrm                      # (the winding: the irises face the front)
    behind = (nrm[:, 1] * front < -.3) & ((C[:, 1] - neck_y) * front < 0)
    if ends:
        hairish |= (p_hair > .5 * p_not) & (p_hair > 2e-6) & (m[..., 0] < .5) & (m[..., 1] < .5) & has & behind[tid] \
                   & (np.where(has, cz[tid], 0) > low) & ~near_eye[tid]

    hairish_t, _ = per_triangle(hairish.astype(np.float32))
    allowed = (hairish_t > .5) & ((cz > floor) | ((cz > low) & behind)) & (iris_t < .2) & ~sclera & (texels > 0)
    grown = grow(is_hair | (allowed & brow), allowed | is_hair, t, by_v)
    add = has & hairish & grown[tid] & ~is_hair[tid]
    add |= has & hairish & grown[tid] & (m[..., 2] < .5) & (m[..., 3] > .5)    # (ragged edges inside a lock the first pass found)

    # a texel or two into the gutter round what was added, so the texture's filtering shows no old colour at the seams
    a = add.astype(np.float32)
    for _ in range(2):
        a = np.maximum(a, np.maximum.reduce([np.roll(a, 1, 0), np.roll(a, -1, 0), np.roll(a, 1, 1), np.roll(a, -1, 1)]) * ~has)
    out = m.copy()
    out[..., 2] = np.maximum(m[..., 2], a)
    out[..., 0] = np.where(add, 0, m[..., 0])
    notes = dict(hair_texels=int((m[..., 2] > .5).sum()), added_texels=int(add.sum()),
                 added_share=round(float(add.sum()) / max(1, int((m[..., 2] > .5).sum())), 4),
                 joined_triangles=int((grown & ~is_hair).sum()), floor=round(float(floor / hgt), 3))
    if ends: notes['ends_floor'] = round(float(low / hgt), 3)
    return (out, mode), notes


# ------------------------------------------------------------------ preview (the shader's arithmetic)

def tint(c, m, chosen, ref):
    l = np.clip((c @ LUMA) / max(float(np.dot(ref, LUMA)), .05), .05, 4.0) ** HAIR_CONTRAST
    chosen = np.array(chosen)
    hair = np.clip(chosen * np.minimum(l, 1)[..., None] + (1 - chosen) * (np.clip(l - 1, 0, 1) * HAIR_SHINE)[..., None], 0, 1)
    out = c + (hair - c) * m[..., 2:3]
    return out + (hair - out) * (1 - m[..., 3:4])

def render(v, t, uv, tex, toward, zlo, zhi, size=360):
    """Orthographic picture of the mesh between two heights, seen from +y (toward = 1) or -y (toward = -1)."""
    H, W = tex.shape[:2]
    keep = (v[t][:, :, 2].max(1) > zlo) & (v[t][:, :, 2].min(1) < zhi)
    tt, tuv = t[keep], uv[keep]; P = v[tt]
    xs = -P[:, :, 0] * toward; ys = P[:, :, 2]; depth = P[:, :, 1] * toward
    sel = v[(v[:, 2] > zlo) & (v[:, 2] < zhi)]
    span = max(np.ptp(sel[:, 0]), zhi - zlo) * 1.04; cx = -(sel[:, 0].min() + sel[:, 0].max()) / 2 * toward; cy = (zlo + zhi) / 2
    px = (xs - cx) / span * size + size / 2; py = (cy - ys) / span * size + size / 2
    img = np.full((size, size, 3), .85, np.float32); zb = np.full((size, size), -1e9)
    for i in range(len(tt)):
        ax, ay, d = px[i], py[i], depth[i]
        x0, x1 = int(max(0, np.floor(ax.min()))), int(min(size - 1, np.ceil(ax.max())))
        y0, y1 = int(max(0, np.floor(ay.min()))), int(min(size - 1, np.ceil(ay.max())))
        if x1 < x0 or y1 < y0: continue
        den = (ay[1] - ay[2]) * (ax[0] - ax[2]) + (ax[2] - ax[1]) * (ay[0] - ay[2])
        if abs(den) < 1e-12: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        w0 = ((ay[1] - ay[2]) * (gx - ax[2]) + (ax[2] - ax[1]) * (gy - ay[2])) / den
        w1 = ((ay[2] - ay[0]) * (gx - ax[2]) + (ax[0] - ax[2]) * (gy - ay[2])) / den
        w2 = 1 - w0 - w1
        z = w0 * d[0] + w1 * d[1] + w2 * d[2]
        sub = zb[y0:y1 + 1, x0:x1 + 1]
        ok = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4) & (z > sub)
        if not ok.any(): continue
        u = w0 * tuv[i, 0, 0] + w1 * tuv[i, 1, 0] + w2 * tuv[i, 2, 0]
        vv = w0 * tuv[i, 0, 1] + w1 * tuv[i, 1, 1] + w2 * tuv[i, 2, 1]
        sub[ok] = z[ok]
        img[y0:y1 + 1, x0:x1 + 1][ok] = tex[np.clip(((1 - vv) * H).astype(int), 0, H - 1)[ok], np.clip((u * W).astype(int), 0, W - 1)[ok]]
    return img

def preview_row(cid, entry, before, after):
    v, t, uv, col, _, _ = load(cid)
    hgt = v[:, 2].max(); ref = np.array(entry['hairRef'])
    iris = before[..., 1] > .5
    c = uv.mean(1); n = before.shape[0]
    on_iris = iris[np.clip(((1 - c[:, 1]) * n).astype(int), 0, n - 1), np.clip((c[:, 0] * n).astype(int), 0, n - 1)]
    toward = 1 if v[t[on_iris]][:, :, 1].mean() > np.median(v[:, 1]) else -1
    zlo = (entry['neck'] - .04) * hgt
    tiles = []
    for m in (before, after):
        tex = tint(col, m, (.15, .3, .85), ref)
        tiles += [render(v, t, uv, tex, toward, zlo, hgt + .01), render(v, t, uv, tex, -toward, zlo, hgt + .01)]
    return np.concatenate(tiles, 1)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('ids', nargs='*')
    ap.add_argument('--dry', action='store_true', help='measure only, write nothing')
    ap.add_argument('--preview', help='a PNG of the heads before / after, front and back, hair in a strong blue')
    a = ap.parse_args()
    manifest = {c['id']: c for c in json.load(open(MANIFEST, encoding='utf-8'))['characters']}
    registry = {c['id']: c for c in json.load(open(REGISTRY, encoding='utf-8'))['characters']}
    rows = []
    for cid in a.ids or list(manifest):
        if cid not in manifest: sys.exit(cid + ' is not in ' + str(MANIFEST))
        entry = manifest[cid]
        if not entry.get('hasHair', True): print(cid, '(no hair colour)'); continue
        before = load(cid)[4]
        result, notes = complete(cid, entry, registry.get(cid, {}))
        print(cid, json.dumps(notes), flush=True)
        if result is None: continue
        out, mode = result
        if not a.dry:
            img = (np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)
            Image.fromarray(img if mode == 'RGBA' else img[..., :3], 'RGBA' if mode == 'RGBA' else 'RGB').save(CH / cid / (cid + '_mask.png'), optimize=True)
        if a.preview: rows.append(preview_row(cid, entry, before, out))
    if a.preview and rows:
        Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(a.preview)
        print('preview', a.preview)

if __name__ == '__main__':
    main()
