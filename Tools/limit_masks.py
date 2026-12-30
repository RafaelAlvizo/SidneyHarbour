"""Keep the skin and hair colours off the clothes: a camel coat painted in the skin's colour, a cap over the hair.

Tools/prepare_character.py finds skin by its colour, so such clothes land in the skin channel (R) of the character's mask and
would change with the skin tone.  Colour cannot tell them apart; place can.  This pass, on the game's own files, clears the skin
channel everywhere but where the character is bare, as "skinZones" in Tools/characters.json says (all of it in fractions of the
character's height, read off the model standing in its T pose; what is left out is covered):

    "skinZones": { "neck": 0.63,            everything from this height up: the face, the ears, the neck
                   "arms": 0.40,            everything this far out from the middle: the hands (or the bare forearms)
                   "legs": [0.08, 0.22],    between these heights: bare legs
                   "hands": 0.35,           this far out there is nothing but skin: a fingertip the first pass missed is added
                   "throat": [0.56, 0.05] } down to this height, this far either side of the middle: an open collar

Where much cloth was taken for skin, the skin's own colour was measured on cloth too, and every skin tone comes out too light
or too dark: "skinAgain": true measures it again on the face alone.

A cap over the hair is taken for hair as a whole.  "hat": 0.80 clears the hair channel above that height wherever the paint is
not of the hair's own hue (a navy cap with cream trim over brown curls; it cannot part a brown cap from brown hair).

Blonde streaks as pale as the skin are left out of the hair by the two passes before, and stay blonde in dyed hair:

    "streaks": { "arms": 0.24,           only this near the middle (past it: the bare arms)
                 "floor": 0.46,          only from this height up
                 "face": [0.10, 0.82] }  not on the front, this far either side of the middle and below this height

adds what is yellower than skin there, and less yellow than a yellow cardigan.  With "dark": true it adds what is brown and
darker than skin instead (brown hair of several shades over clothes that are not brown); with "pale": true, silver and white
hair.  A third number in "face" moves the front's edge back, in fractions of the height (-1: the ears and all behind them too).

Small bare places the first pass missed stay pale under a deep skin tone (the ankles over a shoe, an open collar):

    "bare": [ [0.02, 0.08, 0.2] ]        between these heights, this far either side of the middle: what has the skin's
                                         colour, in light or shade, is added to the skin (a fourth number: only in front of
                                         that depth - a throat, not the tan collar behind it)

Hair over clothes of its own colour (brown hair on a brown leather jacket) is told by place alone:

    "lengths": [ [0.65, 0.67, -0.06, 0.07, -0.03], ... ]   between the first two heights, what lies behind the third number (depth:
                                         the front is positive), or further than the fourth either side of the middle and behind
                                         the fifth, is hair; below the top of the highest band nothing else is hair or beard

A white shirt under silver hair is taken for hair:

    "whites": [0.66, 0.80]               below this height, what is lighter than this is not hair (a third number: nor is
                                         anything further out than this); the hair's own colour is measured again without it

A lock that touches the eye can be taken for iris:

    "eyeLock": [0.075, 0.797]            further than this either side of the middle and above this height, on the head: iris
                                         paint that is not the black of the lashes is hair, and the iris's own colour is
                                         measured again (its lighter half) without it; a third number: and further out
                                         than this at any height of the head

Brown eyes under black lashes are found in part only:

    "iris": [0.041, 0.783]               the middle of the iris, beside the middle and in height: within "irisSize" (0.0205) of it
                                         all that is neither eye white nor lid is iris, and its own colour is measured again

Brows of another brown than the hair are found in specks only:

    "brows": [0.02, 0.10, 0.806, 0.85]   between these distances from the middle and these heights, on the front: all that is
                                         darker than skin is hair

A moustache taken for hair cannot be coloured apart from it:

    "moustache": [0.67, 0.745, 0.075]    between these heights, this far either side of the middle, on the front: hair there
                                         becomes beard, and the manifest says that the character has one

Grey locks and a grey beard, painted strand by strand over the skin or beside brown hair:

    "greys": { "tone": [0.56, 0.72],     how blue for its red the paint is where it begins to be grey, and where it is all grey:
                                         in between it is partly hair, so skin shows between the strands of a beard
               "hair": 0.75,             from this height up it is hair ...
               "eyes": [0.1, 0.75, 0.83],  ... but not on the front this far either side of the middle and between these heights
               "not": [[0.09, 0.13, 0.69, 0.76, 0, 0.03]],   (optional) nor in these boxes (earrings, ears): from and to beside the
                                         middle, in height, and in depth; a seventh number: only what is at least that blue for its red
                                         (a pearl, not the blonde curl behind it), or if negative, at most
                                         that blue (gold, not the grey lock beside it)
               "beard": [0.66, 0.75, 0.13] }   between these heights, this far either side, round the jaw: beard (the manifest
                                         then says that the character has one)

A character with none of these is left as it is.  Run it last, after prepare_character.py and complete_hair_masks.py.  But
for "hands", "lengths", "streaks", "bare", "eyeLock", "iris", "brows", "moustache" and "greys" it only ever clears: to widen a zone, run those two again
first.  numpy and Pillow, no Blender.

    python Tools/limit_masks.py [id ...] [--dry] [--preview out.png]     (the preview: before / after, deep skin and pink hair)
"""
import sys, json, argparse
import numpy as np
from PIL import Image
from complete_hair_masks import CH, LUMA, MANIFEST, REGISTRY, load, render, tint
from mask_rules import lengths, streaks, whites


def texel_places(v, t, uv, n):
    """Where on the model each texel lies (n, n, 3), and whether any triangle uses it."""
    at = np.zeros((n, n, 3), np.float32); has = np.zeros((n, n), bool)
    P = np.stack([uv[:, :, 0] * n, (1 - uv[:, :, 1]) * n], -1)
    for i in range(len(P)):
        ax, ay = P[i, :, 0], P[i, :, 1]
        x0, x1 = int(max(0, np.floor(ax.min()) - 2)), int(min(n - 1, np.ceil(ax.max()) + 2))
        y0, y1 = int(max(0, np.floor(ay.min()) - 2)), int(min(n - 1, np.ceil(ay.max()) + 2))
        den = (ay[1] - ay[2]) * (ax[0] - ax[2]) + (ax[2] - ax[1]) * (ay[0] - ay[2])
        if x1 < x0 or y1 < y0 or abs(den) < 1e-12: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        w0 = ((ay[1] - ay[2]) * (gx - ax[2]) + (ax[2] - ax[1]) * (gy - ay[2])) / den
        w1 = ((ay[2] - ay[0]) * (gx - ax[2]) + (ax[0] - ax[2]) * (gy - ay[2])) / den
        w = np.stack([w0, w1, 1 - w0 - w1], -1)
        inside = (w >= -1e-3).all(-1)
        # (the gutter round a triangle takes its nearest place too, so the texture's filtering shows no old edge; a texel
        # another triangle really owns is never overwritten by a gutter)
        reach = 2.0 * np.sqrt(((P[i] - np.roll(P[i], 1, 0)) ** 2).sum(-1).max()) / abs(den)
        near = (w >= -reach).all(-1)
        sub_has = has[y0:y1 + 1, x0:x1 + 1]; sub = at[y0:y1 + 1, x0:x1 + 1]
        put = inside | (near & ~sub_has & (np.abs(sub).sum(-1) == 0))
        c = np.clip(w, 0, 1); c /= c.sum(-1, keepdims=True)
        sub[put] = (c @ v[t[i]])[put]; sub_has[inside] = True
    return at, has


def bare(at, hgt, zones):
    x, z = np.abs(at[..., 0]) / hgt, at[..., 2] / hgt
    keep = z >= zones['neck']
    if 'arms' in zones: keep |= x >= zones['arms']
    if 'legs' in zones: keep |= (z >= zones['legs'][0]) & (z <= zones['legs'][1])
    if 'throat' in zones: keep |= (z >= zones['throat'][0]) & (x <= zones['throat'][1])
    return keep


def hat(at, hgt, col, ref, above):
    """Texels above the height that are not of the hair's hue: dark hair and its shine keep the hue, a hat has another."""
    def chroma(c): return c / np.maximum(c.sum(-1, keepdims=True), .06)
    off = np.abs(chroma(col) - chroma(np.asarray(ref, np.float32))).sum(-1)
    return (at[..., 2] / hgt >= above) & (off > .17)


def missed_skin(at, hgt, col, ref, m, places):
    """Texels of the skin's own colour, in light or shade, inside the places listed."""
    x, z = np.abs(at[..., 0]) / hgt, at[..., 2] / hgt; ref = np.asarray(ref, np.float32)
    red = np.maximum(col[..., 0], .05)
    front = at[..., 1] / hgt
    alike = (np.abs(col[..., 1] / red - ref[1] / ref[0]) < .13) & (np.abs(col[..., 2] / red - ref[2] / ref[0]) < .17) & (col[..., 0] > .55 * ref[0])
    return alike & (m[..., 2] < .5) & np.any([(z >= a) & (z <= b) & (x <= w) & (front > (d[0] if d else -9)) for a, b, w, *d in places], 0)


def tone_of(texels):
    return [round(float(q), 4) for q in np.median(texels, 0)]


def gutter(out, before, owned, reach=12):
    """Unused texels take their nearest used neighbour's new value, a dozen texels out, so that no seam shows the old one from
    afar (mip maps); further out they stay as they were."""
    out = np.where(owned[..., None], out, before); known = owned.copy()
    for _ in range(reach):
        for ax, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
            take = np.roll(known, step, ax) & ~known
            out[take] = np.roll(out, step, ax)[take]; known = known | take
    return out


def settle(out, v, t, uv, owned):
    """Triangles that prepare_character.py mended show one point of the texture, which no other triangle may be using: nothing
    above has seen it.  It takes the value of the triangles round the mended one."""
    n = out.shape[0]; a, b = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]; one = np.abs(a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]) < 1e-12
    def texel(q): return np.clip(((1 - q[:, 1]) * n).astype(int), 1, n - 2), np.clip((q[:, 0] * n).astype(int), 1, n - 2)
    mid = v[t].mean(1); at = texel(uv.mean(1)); known = out[at]; whole = np.where(~one)[0]; done = 0
    for i in np.where(one)[0]:
        r, c = at[0][i], at[1][i]; free = ~owned[r - 1:r + 2, c - 1:c + 2]
        near = whole[np.argpartition(((mid[whole] - mid[i]) ** 2).sum(1), 12)[:12]]
        out[r - 1:r + 2, c - 1:c + 2][free] = np.median(known[near], 0); done += int(free[1, 1])
    return done


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('--settle', action='store_true', help='only the last step, for a mask that is finished: see settle()')
    ap.add_argument('ids', nargs='*'); ap.add_argument('--dry', action='store_true'); ap.add_argument('--preview')
    a = ap.parse_args()
    manifest = {c['id']: c for c in json.load(open(MANIFEST, encoding='utf-8'))['characters']}
    registry = {c['id']: c for c in json.load(open(REGISTRY, encoding='utf-8'))['characters']}
    rows, refs = [], {}
    for cid in a.ids or list(manifest):
        if a.settle:
            v, t, uv, col, m, mode = load(cid); print(cid, 'mended triangles', settle(m, v, t, uv, texel_places(v, t, uv, m.shape[0])[1]), flush=True)
            if not a.dry: Image.fromarray((np.clip(m if mode == 'RGBA' else m[..., :3], 0, 1) * 255 + .5).astype(np.uint8), mode).save(CH / cid / (cid + '_mask.png'), optimize=True)
            continue
        cfg = registry.get(cid, {}); zones = cfg.get('skinZones')
        if not zones and 'hat' not in cfg and 'streaks' not in cfg and 'bare' not in cfg and 'moustache' not in cfg and 'eyeLock' not in cfg and 'iris' not in cfg and 'brows' not in cfg and 'whites' not in cfg and 'lengths' not in cfg and 'greys' not in cfg: print(cid, '(nothing to limit)'); continue
        v, t, uv, col, m, mode = load(cid); hgt = v[:, 2].max()
        at, owned = texel_places(v, t, uv, m.shape[0])
        out = m.copy()
        if cfg.get('skinAgain'):
            manifest[cid]['skinRef'] = tone_of(col[owned & (m[..., 0] > .9) & (at[..., 1] > 0) & (at[..., 2] / hgt > zones['neck'] + .03)])
            refs.setdefault(cid, {})['skinRef'] = manifest[cid]['skinRef']; print(cid, 'skin', manifest[cid]['skinRef'])
        if zones: out[..., 0] = np.where(bare(at, hgt, zones), m[..., 0], 0)
        if zones and 'hands' in zones: out[..., 0] = np.where(np.abs(at[..., 0]) / hgt >= zones['hands'], 1, out[..., 0])
        if 'hairFloor' in cfg: out[..., 2] = np.where(at[..., 2] / hgt < cfg['hairFloor'] - .02, 0, m[..., 2])       # (a brown speck on the clothes far below the hair)
        if 'lengths' in cfg:
            decided, there = lengths(at, hgt, cfg['lengths']); decided &= owned
            out[..., 2] = np.where(decided, there, out[..., 2]); out[..., 0] = np.where(decided & there, 0, out[..., 0]); out[..., 3] = np.where(decided, 1, out[..., 3])
        if 'hat' in cfg: out[..., 2] = np.where(hat(at, hgt, col, manifest[cid]['hairRef'], cfg['hat']), 0, out[..., 2])
        if 'whites' in cfg:
            shirt = whites(at, hgt, col, cfg['whites'])
            out[..., 2] = np.where(shirt, 0, out[..., 2])
            refs.setdefault(cid, {})['hairRef'] = tone_of(col[owned & (out[..., 2] > .9)])
        if 'streaks' in cfg:
            add = streaks(at, hgt, col, m, cfg['streaks']) & owned
            out[..., 2] = np.where(add, 1, out[..., 2]); out[..., 0] = np.where(add, 0, out[..., 0])
        if 'bare' in cfg: out[..., 0] = np.where(missed_skin(at, hgt, col, manifest[cid]['skinRef'], m, cfg['bare']) & owned, 1, out[..., 0])
        if 'eyeLock' in cfg:
            x, z = np.abs(at[..., 0]) / hgt, at[..., 2] / hgt; aside, up, away = (list(cfg['eyeLock']) + [9])[:3]
            lock = owned & (((x > aside) & (z > up)) | ((x > away) & (z > .7))) & (out[..., 1] > 0) & (col.max(-1) > .25)
            out[..., 2] = np.where(lock, 1, out[..., 2]); out[..., 1] = np.where(lock, 0, out[..., 1]); out[..., 0] = np.where(lock, 0, out[..., 0])
            iris = owned & (out[..., 1] > .8); light = col @ LUMA; iris &= light > np.median(light[iris])
            refs.setdefault(cid, {})['eyeRef'] = tone_of(col[iris]); print(cid, 'iris', refs[cid]['eyeRef'], 'lock texels', int(lock.sum()))
        if 'iris' in cfg:
            ix, iz = cfg['iris']; size = cfg.get('irisSize', .0205); x, z = np.abs(at[..., 0]) / hgt, at[..., 2] / hgt; blue = col[..., 2] / np.maximum(col[..., 0], .05)
            disc = owned & (at[..., 1] > 0) & (np.hypot(x - ix, z - iz) < size) & (col.max(-1) < .62) & ((blue < .75) | (col.max(-1) < .25))
            out[..., 1] = np.where(disc, 1, out[..., 1]); out[..., 0] = np.where(disc, 0, out[..., 0]); out[..., 2] = np.where(disc, 0, out[..., 2])
            light = col @ LUMA; refs.setdefault(cid, {})['eyeRef'] = tone_of(col[disc & (light > np.median(light[disc]))]); print(cid, 'iris', refs[cid]['eyeRef'], int(disc.sum()))
        if 'brows' in cfg:
            x0, x1, z0, z1 = cfg['brows']; x, z = np.abs(at[..., 0]) / hgt, at[..., 2] / hgt
            brow = owned & (at[..., 1] > 0) & (x >= x0) & (x <= x1) & (z >= z0) & (z <= z1) & (col[..., 0] < .6)
            out[..., 2] = np.where(brow, 1, out[..., 2]); out[..., 0] = np.where(brow, 0, out[..., 0]); out[..., 1] = np.where(brow, 0, out[..., 1])
        if 'moustache' in cfg:
            low, high, w = cfg['moustache']; x, y, z = np.abs(at[..., 0]) / hgt, at[..., 1], at[..., 2] / hgt
            lip = owned & (y > 0) & (z >= low) & (z <= high) & (x <= w) & (np.maximum(out[..., 2], 1 - out[..., 3]) > .1)
            out[..., 3] = np.where(lip, 1 - np.maximum(out[..., 2], 1 - m[..., 3]), out[..., 3]); out[..., 2] = np.where(lip, 0, out[..., 2])
            stray = owned & ~lip & (out[..., 3] < 1)                       # (a white collar taken for the beard)
            out[..., 3] = np.where(stray, 1, out[..., 3])
            refs.setdefault(cid, {}).update(hasBeard=True, beardRef=tone_of(col[lip & (out[..., 3] < .1)]))
            print(cid, 'moustache texels', int(lip.sum()), 'elsewhere', int(stray.sum()), flush=True)
        if 'greys' in cfg:
            g = cfg['greys']; x, y, z = np.abs(at[..., 0]) / hgt, at[..., 1] / hgt, at[..., 2] / hgt
            blue = col[..., 2] / np.maximum(col[..., 0], .05); w = np.clip((blue - g['tone'][0]) / (g['tone'][1] - g['tone'][0]), 0, 1) * owned * ~((col.max(-1) < .22) & (y > 0) & (x < .12) & (z < .81))     # (black beside the eye: a lash)
            ex, e0, e1 = g['eyes']; never = (y > 0) & (x < ex) & (z > e0) & (z < e1)
            for x0, x1, z0, z1, y0, y1, *pale in g.get('not', []):
                box = (x > x0) & (x < x1) & (z > z0) & (z < z1) & (y > y0) & (y < y1); pale = pale[0] if pale else 0
                never |= box & ((blue > pale) if pale >= 0 else (blue < -pale))
                out[..., 0] = np.where(box & (blue < .52) & (col[..., 1] / np.maximum(col[..., 0], .05) > .78), 0, out[..., 0])          # (gold is no skin)
            locks = (z >= g['hair']) & ~never & (out[..., 1] < .3); out[..., 2] = np.where(never, 0, out[..., 2])
            out[..., 2] = np.where(locks, np.maximum(out[..., 2], w), out[..., 2])
            if 'beard' in g:
                low, high, half = g['beard']; chin = (y > -.07) & ((y > 0) | (out[..., 2] < .5)) & ((y > .07) | (x > .065) | (z > low + .022)) & (col.max(-1) > .3) & (z >= low) & (z < high) & (x <= half)
                w = np.where(chin, np.maximum(w, out[..., 2]), 0); out[..., 2] = np.where(chin, 0, out[..., 2]); out[..., 3] = np.where(chin, 1 - w, out[..., 3])
                refs.setdefault(cid, {}).update(hasBeard=True, beardRef=tone_of(col[chin & (w > .9)])); print(cid, 'beard texels', int((w > .5).sum()), refs[cid]['beardRef'])
            out[..., 0] = np.minimum(out[..., 0], 1 - np.maximum(out[..., 2], 1 - out[..., 3]))
        out = gutter(out, m, owned); settle(out, v, t, uv, owned)
        for ch, what in ((0, 'skin'), (2, 'hair')): print(cid, what, 'texels', int((m[..., ch] > .5).sum()), '->', int((out[..., ch] > .5).sum()), flush=True)
        if not a.dry:
            img = (np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)
            if img[..., 3].min() < 255: mode = 'RGBA'                       # (a mask that had no beard until now)
            Image.fromarray(img if mode == 'RGBA' else img[..., :3], mode).save(CH / cid / (cid + '_mask.png'), optimize=True)
        if a.preview:
            ref = np.maximum(np.array(manifest[cid]['skinRef']), .08); tiles = []
            for q in (m, out):
                tex = col + (np.clip(col * np.array((.44, .27, .17)) / ref, 0, 1) - col) * q[..., :1]
                tex = tint(tex, q, (.89, .5, .68), np.array(manifest[cid]['hairRef']))
                tiles += [render(v, t, uv, tex.astype(np.float32), s, -.01, hgt + .01, 480) for s in (1, -1)]
            rows.append(np.concatenate(tiles, 1))
    if refs and not a.dry:
        whole = json.load(open(MANIFEST, encoding='utf-8'))
        for c in whole['characters']:
            c.update(refs.get(c['id'], {}))
            if not c['hasBeard']: c['beardRef'] = c['hairRef']
        MANIFEST.write_text(json.dumps(whole, indent=1))
    if rows: Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(a.preview); print('preview', a.preview)

if __name__ == '__main__':
    main()
