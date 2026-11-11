"""Prepare the supplied character-closet exports for the game (bodies, hairstyles, masks, thumbnails).

The Meshy exports in "Assets/Character closet" are static, unrigged, single-shell meshes in an A pose
(Reports/Sidney/CharacterCloset/inventory.json).  This script makes them playable:

  bodies  each dressed chibi (10 men, 10 women) is scaled to the game's height; its upper arms, which the
          export joins to the sides of the body, are cut free (the fewest mesh edges that part the hanging
          arm from the body below the armpit) and the cut faces closed; it is skinned to the humanoid
          skeleton the game's animations use, on landmarks measured on that mesh (chin line, crotch, each
          arm traced as rings of its own), decimated to a game mesh with its original UVs, raised to a
          T pose for the bind, and exported with a HairAnchor bone at the centre of its skull.
          A mask texture marks skin (R) and irises (G) so the game can change skin and eye colour without
          touching the clothes.
  hairs   each wig (3 men's, 8 women's; folders 2 and 3 are the same file) is turned to face forward,
          fitted over the bald reference head of its sex, and stored in "skull units" (origin at the
          skull centre, 1 = skull radius) so it fits every body through that body's HairAnchor.

Output: Assets/Sidney/Avatars (FBX, textures, closet_manifest.json), thumbnails in
Assets/Sidney/Resources/Avatars/Thumbs, check renders in Reports/Sidney/CharacterCloset/prepared.
Then run SidneyHarbor.EditorTools.SidneyAvatars.Install in Unity (Docs/CHARACTER_CREATION.md).

    Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character_closet.py [bodies|hairs|all] [id ...] [--dry] [--nothumb] [--trace]
"""
import os, sys, json, math, time
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
os.environ['OPENBLAS_NUM_THREADS'] = '1'
os.environ['OMP_NUM_THREADS'] = '2'
(ROOT / 'LocalToolData/Temp').mkdir(parents=True, exist_ok=True)
import bpy, bmesh, numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

SOURCE = Path(os.environ.get('SIDNEY_CLOSET_SOURCE', r'D:\WORK\VIDEOGAMES\Assets\Character closet\AVATAR_3D_MESHY_corto\AVATAR 3D MESHY'))
OUT = ROOT / 'Assets/Sidney/Avatars'
THUMBS = ROOT / 'Assets/Sidney/Resources/Avatars/Thumbs'
REPORT = ROOT / 'Reports/Sidney/CharacterCloset/prepared'
for d in (OUT, THUMBS, REPORT): d.mkdir(parents=True, exist_ok=True)
HEIGHT = 1.40            # metres, feet to the top of the bald head (Alex is 1.45)
BODY_TRIS = 18000
HAIR_TRIS = 7000

# id (stable: saves and the network carry it), sex, name shown in the closet, source folder
BODIES = [
    ('m_autumn_oliver', 'm', 'Autumn layers', 'CHIBI 3D MEN/Autumn_Oliver'),
    ('m_dapper_gentleman', 'm', 'Burgundy blazer', 'CHIBI 3D MEN/Dapper_Little_Gentleman'),
    ('m_dapper_red_gentleman', 'm', 'Red blazer', 'CHIBI 3D MEN/Dapper_RED_Gentleman/Dapper_Little_Gentleman'),
    ('m_blue_explorer', 'm', 'Blue summer shirt', 'CHIBI 3D MEN/Little_Blue_Explorer'),
    ('m_little_explorer', 'm', 'Explorer cargo', 'CHIBI 3D MEN/Little_Explorer'),
    ('m_little_gentleman', 'm', 'Maroon sweater', 'CHIBI 3D MEN/Little_Gentleman'),
    ('m_hoodie_buddy', 'm', 'Grey hoodie', 'CHIBI 3D MEN/Little_Hoodie_Buddy'),
    ('m_little_maverick', 'm', 'Leather jacket', 'CHIBI 3D MEN/Little_Maverick'),
    ('m_plaid_pal', 'm', 'Plaid and denim', 'CHIBI 3D MEN/Plaid_Pal'),
    ('m_sunny_street_kid', 'm', 'Green overshirt', 'CHIBI 3D MEN/Sunny_Street_Kid'),
    ('f_button_boo', 'f', 'Cosy knit', 'CHIBI 3D WOMAN/Button_Boo'),
    ('f_chic_executive', 'f', 'Chic blazer', 'CHIBI 3D WOMAN/Chic_Little_Executive'),
    ('f_daisy_doll', 'f', 'Daisy dress', 'CHIBI 3D WOMAN/Daisy_Doll'),
    ('f_luna_boho_bloom', 'f', 'Boho lace dress', 'CHIBI 3D WOMAN/Luna_Boho_Bloom'),
    ('f_luna_punk', 'f', 'Leather and boots', 'CHIBI 3D WOMAN/Luna_Punk'),
    ('f_mila', 'f', 'Tee and denim', 'CHIBI 3D WOMAN/Mila'),
    ('f_pearl_eyed_poppy', 'f', 'Wide-leg evening', 'CHIBI 3D WOMAN/Pearl_Eyed_Poppy'),
    ('f_rosy_gold_star', 'f', 'Rose tracksuit', 'CHIBI 3D WOMAN/Rosy_Gold_Little_Star'),
    ('f_sienna_smiles', 'f', 'Teal tiered skirt', 'CHIBI 3D WOMAN/Sienna_Smiles'),
    ('f_stella_starling', 'f', 'Lilac cardigan', 'CHIBI 3D WOMAN/Stella_Starling'),
]
# Outfits held back from the game: a hand is welded to the trousers or the jacket hem in the export, and the weld
# drags a wing of cloth out whenever that arm lifts (prepared/<id>_tpose.png).  They are still prepared, so the
# check renders show the state; the installer leaves them out of the catalog.  Take an id out of this set once its
# export has the hands clear of the clothes.
HELD_BACK = {'f_pearl_eyed_poppy', 'f_stella_starling', 'm_dapper_red_gentleman'}
# the bald bodies are the fitting reference for the wigs of their sex (they are not offered as outfits)
REFERENCE = {'m': 'BODY BALD/Little_Bald_Buddy', 'f': 'BODY BALD/Tiny_Doll_Base'}
HAIRS = [
    ('m_auburn_whirl', 'm', 'Tousled auburn', 'HAIRSTYLE MEN/1menhair/Auburn_Whirl'),
    ('m_chestnut_waves', 'm', 'Chestnut waves', 'HAIRSTYLE MEN/2menhair/Chestnut_Waves'),
    ('m_sunlit_tousle', 'm', 'Sandy spikes', 'HAIRSTYLE MEN/3menhair/Sunlit_Tousle'),
    ('f_auburn_cascade', 'f', 'Long brunette', 'HAIRSTYLE WOMAN/1/Auburn_Cascade'),
    ('f_golden_bob', 'f', 'Side-swept bob', 'HAIRSTYLE WOMAN/2/Golden_Side_Swept_Bob'),
    ('f_midnight_bob', 'f', 'Midnight bob', 'HAIRSTYLE WOMAN/4/Midnight_Bob'),
    ('f_chocolate_cascades', 'f', 'Dark waves', 'HAIRSTYLE WOMAN/5/Chocolate_Cascades'),
    ('f_auburn_waves', 'f', 'Red waves', 'HAIRSTYLE WOMAN/6/Auburn_Waves'),
    ('f_golden_waves', 'f', 'Golden waves', 'HAIRSTYLE WOMAN/7/Golden_Waves'),
    ('f_curtain_bob', 'f', 'Sleek curtain bob', 'HAIRSTYLE WOMAN/8/Chestnut_Curtain_Bob'),
    ('f_chestnut_whorls', 'f', 'Chestnut curls', 'HAIRSTYLE WOMAN/9/Chestnut_Whorls'),
]
EXPORT = dict(use_selection=True, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='OFF',
              add_leaf_bones=False, object_types={'MESH', 'ARMATURE'}, use_mesh_modifiers=False, use_armature_deform_only=True,
              bake_anim=False, path_mode='STRIP', primary_bone_axis='Y', secondary_bone_axis='X')


# ------------------------------------------------------------------ helpers
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory = str(ROOT / 'LocalToolData/Temp')

def activate(obj):
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active = obj

def fbx_of(folder):
    return next((SOURCE / folder).glob('*.fbx'))

def import_mesh(folder, name):
    """The export's one mesh, transforms applied, turned to face +Y (the game's forward after export)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(fbx_of(folder)))
    obj = next(o for o in bpy.data.objects if o not in before and o.type == 'MESH')
    for o in [o for o in bpy.data.objects if o not in before and o is not obj]: bpy.data.objects.remove(o, do_unlink=True)
    activate(obj); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.rotation_euler.z = math.pi; bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.name = name; obj.data.name = name
    return obj

def coords(me):
    co = np.empty(len(me.vertices) * 3, dtype=np.float64); me.vertices.foreach_get('co', co); return co.reshape(-1, 3)

def set_coords(me, co):
    me.vertices.foreach_set('co', np.asarray(co, dtype=np.float64).ravel()); me.update()

def triangles(me):
    if len(me.loops) != 3 * len(me.polygons): raise RuntimeError('a triangulated export is expected')
    t = np.empty(len(me.loops), dtype=np.int64); me.loops.foreach_get('vertex_index', t); return t.reshape(-1, 3)

def loop_uvs(me):
    uv = np.empty(len(me.loops) * 2, dtype=np.float64); me.uv_layers.active.data.foreach_get('uv', uv); return uv.reshape(-1, 2)

def load_pixels(path, size, colour=True):
    """An image file resized to size x size: (image datablock, float array [h, w, 4] in the file's own encoding)."""
    im = bpy.data.images.load(str(path), check_existing=False)
    if not colour: im.colorspace_settings.name = 'Non-Color'
    if im.size[0] != size or im.size[1] != size: im.scale(size, size)
    px = np.empty(size * size * 4, dtype=np.float32); im.pixels.foreach_get(px)
    return im, px.reshape(size, size, 4)

def save_image(name, px, path, colour=True):
    h, w = px.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=px.shape[2] == 4 and bool((px[:, :, 3] < 1).any()))
    if not colour: im.colorspace_settings.name = 'Non-Color'
    full = np.ones((h, w, 4), dtype=np.float32); full[:, :, :px.shape[2]] = px
    im.pixels.foreach_set(full.ravel()); im.filepath_raw = str(path); im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)

def sample(px, uv):
    h, w = px.shape[:2]
    x = np.clip((uv[:, 0] % 1.0 * w).astype(np.int64), 0, w - 1); y = np.clip((uv[:, 1] % 1.0 * h).astype(np.int64), 0, h - 1)
    return px[y, x, :3]

def smooth(t):
    t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)

def sphere_fit(p):
    """Least-squares sphere through points: centre, radius."""
    A = np.c_[2 * p, np.ones(len(p))]; b = (p ** 2).sum(1)
    s = np.linalg.lstsq(A, b, rcond=None)[0]
    return s[:3], float(np.sqrt(s[3] + (s[:3] ** 2).sum()))

def grow(seed, allowed, edges, edge_ok=None):
    """Flood from seed vertices across mesh edges whose two ends are both allowed (and that are not blocked)."""
    a, b = edges[:, 0], edges[:, 1]
    ok = allowed[a] & allowed[b]
    if edge_ok is not None: ok &= edge_ok
    a = a[ok]; b = b[ok]
    on = seed & allowed
    while True:
        new = on.copy(); new[b[on[a]]] = True; new[a[on[b]]] = True
        if new.sum() == on.sum(): return on
        on = new

def components(mask, edges):
    """Label connected pieces of the masked vertices (-1 elsewhere)."""
    lab = np.where(mask, np.arange(len(mask)), -1)
    a, b = edges[:, 0], edges[:, 1]; ok = mask[a] & mask[b]; a = a[ok]; b = b[ok]
    while True:
        lo = np.minimum(lab[a], lab[b]); new = lab.copy()
        np.minimum.at(new, a, lo); np.minimum.at(new, b, lo)
        if np.array_equal(new, lab): return lab
        lab = new

def hsv_bits(rgb):
    v = rgb.max(-1); s = (v - rgb.min(-1)) / np.maximum(v, 1e-4)
    a = np.log((rgb[..., 0] + .02) / (rgb[..., 1] + .02)); b = np.log((rgb[..., 2] + .02) / (rgb[..., 1] + .02))
    return v, s, a, b

def studio(scene, w, h, samples=24, transparent=False):
    scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = samples; scene.cycles.use_denoising = False
    scene.render.threads_mode = 'FIXED'; scene.render.threads = 3
    scene.render.resolution_x = w; scene.render.resolution_y = h; scene.render.resolution_percentage = 100
    scene.render.film_transparent = transparent; scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA' if transparent else 'RGB'
    scene.view_settings.view_transform = 'Standard'
    if not scene.world: scene.world = bpy.data.worlds.new('Studio')
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes['Background']; bg.inputs[0].default_value = (1, 1, 1, 1); bg.inputs[1].default_value = .85
    if not any(o.type == 'LIGHT' for o in scene.objects):
        bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), 0, math.radians(150))); bpy.context.object.data.energy = 1.6

def shoot(path, centre, direction, span, w, h, samples=24, transparent=False):
    scene = bpy.context.scene; studio(scene, w, h, samples, transparent)
    bpy.ops.object.camera_add(location=Vector(centre) + Vector(direction).normalized() * 6)
    cam = bpy.context.object; cam.rotation_euler = (Vector(centre) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = span; scene.camera = cam
    scene.render.filepath = str(path); bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)

def flat_material(obj, image_path):
    """An unlit material showing a texture (for mask previews)."""
    mat = bpy.data.materials.new('preview'); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images.load(str(image_path), check_existing=False)
    em = nt.nodes.new('ShaderNodeEmission'); out = nt.nodes.new('ShaderNodeOutputMaterial')
    nt.links.new(tex.outputs['Color'], em.inputs['Color']); nt.links.new(em.outputs['Emission'], out.inputs['Surface'])
    obj.data.materials.clear(); obj.data.materials.append(mat)

def lit_material(obj, colour_path, normal_path=None):
    mat = bpy.data.materials.new(obj.name + '_Mat'); mat.use_nodes = True; nt = mat.node_tree
    bsdf = nt.nodes['Principled BSDF']; bsdf.inputs['Roughness'].default_value = .7
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images.load(str(colour_path), check_existing=False)
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    obj.data.materials.clear(); obj.data.materials.append(mat)
    return mat

def bake_vertex_colour(obj, rgb, size):
    """Per-vertex values rasterised into the mesh's UV layout: float array [size, size, 3]."""
    me = obj.data
    if 'bakecol' in me.color_attributes: me.color_attributes.remove(me.color_attributes['bakecol'])
    att = me.color_attributes.new('bakecol', 'FLOAT_COLOR', 'POINT')
    att.data.foreach_set('color', np.c_[rgb, np.ones(len(rgb))].astype(np.float32).ravel())
    img = bpy.data.images.new('bake', size, size, alpha=False, float_buffer=True); img.colorspace_settings.name = 'Non-Color'
    mat = bpy.data.materials.new('bake'); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
    an = nt.nodes.new('ShaderNodeAttribute'); an.attribute_type = 'GEOMETRY'; an.attribute_name = 'bakecol'
    em = nt.nodes.new('ShaderNodeEmission'); out = nt.nodes.new('ShaderNodeOutputMaterial'); tex = nt.nodes.new('ShaderNodeTexImage')
    tex.image = img; nt.nodes.active = tex
    nt.links.new(an.outputs['Color'], em.inputs['Color']); nt.links.new(em.outputs['Emission'], out.inputs['Surface'])
    old = list(me.materials); me.materials.clear(); me.materials.append(mat)
    scene = bpy.context.scene; scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = 1
    scene.render.bake.margin = 6; scene.render.bake.use_clear = True
    activate(obj); bpy.ops.object.bake(type='EMIT')
    px = np.empty(size * size * 4, dtype=np.float32); img.pixels.foreach_get(px)
    me.materials.clear()
    for m in old: me.materials.append(m)
    bpy.data.images.remove(img); bpy.data.materials.remove(mat); me.color_attributes.remove(me.color_attributes['bakecol'])
    return px.reshape(size, size, 4)[:, :, :3]


# ------------------------------------------------------------------ measuring a body
def x_clusters(xs, gap):
    xs = np.sort(xs); cut = np.where(np.diff(xs) > gap)[0]
    starts = np.r_[0, cut + 1]; ends = np.r_[cut, len(xs) - 1]
    return [(xs[s], xs[e]) for s, e in zip(starts, ends)]

def measure(co):
    """Landmarks of a chibi in the A pose, in metres (the mesh already stands on z = 0, HEIGHT tall, facing +Y)."""
    H = HEIGHT; L = {}
    # neck: where the middle of the body is narrowest between the chest and the cheeks
    best = None
    for z in np.arange(.40, .50, .004) * H:
        sl = co[(co[:, 2] > z - .006 * H) & (co[:, 2] < z + .006 * H)]
        mid = [c for c in x_clusters(sl[:, 0], .012 * H) if c[0] < 0 < c[1]]
        if not mid: continue
        w = mid[0][1] - mid[0][0]
        if best is None or w < best[0]: best = (w, z)
    L['neck_seen'] = float(best[1]); L['neck'] = float(np.clip(best[1], .44 * H, .47 * H)); L['neck_width'] = float(best[0])
    head = co[co[:, 2] > L['neck']]
    L['head_mid'] = float((L['neck'] + H) / 2)
    dome = head[head[:, 2] > L['head_mid']]
    c, r = sphere_fit(dome); L['skull'] = [float(v) for v in c]; L['skull_r'] = r
    # crotch: the highest slice in which the two legs are apart at the centre line
    crotch = None
    for z in np.arange(.30, .10, -.004) * H:
        sl = co[(co[:, 2] > z - .004 * H) & (co[:, 2] < z + .004 * H)]
        cl = x_clusters(sl[:, 0], .012 * H)
        if len(cl) >= 2 and not any(c[0] < 0 < c[1] for c in cl) and any(c[1] < 0 for c in cl) and any(c[0] > 0 for c in cl): crotch = z; break
    L['crotch_seen'] = float(crotch) if crotch else 0.0
    L['crotch'] = float(np.clip(crotch if crotch else .25 * H, .21 * H, .29 * H))
    # legs: the centre of each ankle and each knee-height slice
    for side, sign in (('Left', -1), ('Right', 1)):
        def centre(z):
            sl = co[(co[:, 2] > z - .01 * H) & (co[:, 2] < z + .01 * H) & (co[:, 0] * sign > .01 * H) & (np.abs(co[:, 0]) < .2 * H)]
            return (float(sl[:, 0].mean()), float(sl[:, 1].mean())) if len(sl) > 8 else (sign * .085 * H, 0.0)
        L[side + '_ankle'] = centre(.055 * H); L[side + '_knee'] = centre(.5 * (L['crotch'] + .055 * H))
    return L


# ------------------------------------------------------------------ skin and iris masks
def masks(obj, L, colour_px, mask_size, notes, arm_label=None):
    """Mask image [mask_size, mask_size, 3]: R = skin, G = iris; plus the reference skin and iris colours (sRGB)."""
    me = obj.data; co = coords(me); tris = triangles(me); uv = loop_uvs(me); H = HEIGHT
    n = len(co)
    loop_v = tris.ravel(); first = np.unique(loop_v, return_index=True)[1]
    vcol = sample(colour_px, uv[first]); v, s, a, b = hsv_bits(vcol)
    adj_edges = np.unique(np.sort(np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]]), 1), axis=0)
    C = np.array(L['skull']); R = L['skull_r']
    # the bald scalp is certainly skin: its colour is the reference
    scalp = (co[:, 2] > C[2] + .55 * R) & (v > .3)
    a0 = float(np.median(a[scalp])); b0 = float(np.median(b[scalp])); v0 = float(np.median(v[scalp]))
    da = a - a0; db = b - b0
    head = co[:, 2] > L['neck'] + .035 * H
    loose = (v > .26) & (s > .12) & (da > -.38) & (da < .5) & (db > -.2) & (db < .42)          # blush, lips and shade included
    # eyes: on each side of the face, the eye white marks the eye; the iris is the disc of colour inside it
    white = (v > .68) & (s < .22); dark = v < .22
    face = (co[:, 1] > C[1] + .45 * R) & (co[:, 2] > C[2] - .75 * R) & (co[:, 2] < C[2] + .35 * R)
    eye = np.zeros(n, bool); notes['eyes'] = {}; iris_samples = []
    for side, sign in (('Left', -1), ('Right', 1)):
        sx = co[:, 0] * sign
        Wm = face & white & (sx > .08 * R) & (sx < .8 * R)
        if Wm.sum() < 8: notes['eyes'][side] = 'no eye white found'; continue
        # the eye white lies on both sides of the iris: its middle is the eye's middle, its reach the eye's size.
        # Everything inside is "eye"; the texture then says, texel by texel, what in there is iris.
        cw = np.median(co[Wm], 0); rw = float(np.percentile(np.linalg.norm(co[Wm] - cw, axis=1), 85))
        inside = face & (np.linalg.norm(co - cw, axis=1) < 1.05 * rw)
        cand = inside & ~white & ~(loose & (v > .5)) & (v > .12)
        if cand.sum() < 12: notes['eyes'][side] = 'no iris found'; continue
        eye |= inside
        iris_samples.append(np.c_[a[cand], b[cand], s[cand], v[cand]])
        notes['eyes'][side] = {'centre': [round(float(q) / H, 4) for q in cw], 'radius': round(1.05 * rw / H, 4)}
    # a face is symmetric: both eyes take the mirrored average of the two readings (or the one that could be read),
    # so a stray highlight or an earring on one side cannot shrink or shift that eye
    got = [(k, e) for k, e in notes['eyes'].items() if isinstance(e, dict)]
    if got:
        centre = np.mean([np.array(e['centre']) * ([-1, 1, 1] if k == 'Left' else [1, 1, 1]) for k, e in got], 0) * H
        radius = max(e['radius'] for k, e in got) * H
        eye = np.zeros(n, bool)
        for sign in (-1, 1): eye |= face & (np.linalg.norm(co - centre * [sign, 1, 1], axis=1) < radius)
        notes['eyes']['used'] = {'centre': [round(float(q) / H, 4) for q in centre], 'radius': round(radius / H, 4), 'read': len(got)}
    eye_region = eye; notes['eye_vertices'] = int(eye.sum())
    head_skin = head & loose & ~white & ~dark & ~eye_region
    # the body's skin has the colours the face has (a little wider), never the clothes' greys, whites or darks
    ma = float(np.median(da[head_skin])); mb = float(np.median(db[head_skin]))
    la, ha, lb, hb = ma - .09, ma + .22, mb - .14, mb + .14          # shade is redder, cloth of a similar tan is yellower
    tight = (v > .3) & (s > .2) & (da > la) & (da < ha) & (db > lb) & (db < hb)
    # skin: the head by colour; the body by growing over skin-coloured surface from the neck, the hands and bare legs,
    # never across an edge along which the texture stops looking like skin (cuffs, hems, watch straps)
    t = np.array([.25, .5, .75])
    blocked = []
    for i, j in ((0, 1), (1, 2), (2, 0)):
        ua = uv[i::3]; ub = uv[j::3]
        okk = np.ones(len(tris), bool)
        for tt in t:
            c = sample(colour_px, ua * (1 - tt) + ub * tt); cv, cs, ca, cb = hsv_bits(c)
            okk &= (cv > .26) & (cs > .15) & (ca - a0 > la - .02) & (ca - a0 < ha + .03) & (cb - b0 > lb - .03) & (cb - b0 < hb + .03)
        bad = ~okk
        blocked.append(np.sort(np.c_[tris[bad, i], tris[bad, j]], 1))
    blocked = np.unique(np.concatenate(blocked), axis=0)
    key = adj_edges[:, 0] * n + adj_edges[:, 1]; edge_ok = ~np.isin(key, blocked[:, 0] * n + blocked[:, 1])
    seed = head_skin & (co[:, 2] < L['neck'] + .07 * H)
    hands = np.zeros(n, bool)
    for side in ('Left', 'Right'):
        if side + '_hand_seed' in L:
            d = np.linalg.norm(co - np.array(L[side + '_hand_seed']), axis=1); hands |= (d < .035 * H) & tight
    legs_zone = (co[:, 2] < L['crotch'] + .03 * H) & tight
    leg_lab = components(legs_zone, adj_edges[edge_ok])
    ids, counts = np.unique(leg_lab[leg_lab >= 0], return_counts=True)
    legs = np.isin(leg_lab, ids[counts >= 60])
    if arm_label is not None: hands |= tight & (arm_label > 0)
    body_skin = grow(seed | hands | legs, tight & ~head | seed, adj_edges, edge_ok)
    skin = head_skin | (head & eye_region) | (body_skin & ~head)       # (round the eyes the texture decides, texel by texel)
    notes['skin_vertices'] = int(skin.sum()); notes['hand_seeds'] = int(hands.sum()); notes['leg_skin'] = int(legs.sum())
    baked = bake_vertex_colour(obj, np.c_[skin.astype(float), eye_region.astype(float), head.astype(float)], mask_size)
    # per texel: the region from the vertices, the exact edge from the texture
    k = colour_px.shape[0] // mask_size
    small = colour_px[:, :, :3].reshape(mask_size, k, mask_size, k, 3).mean((1, 3)) if k > 1 else colour_px[:, :, :3]
    tv, ts, ta, tb = hsv_bits(small); tda = ta - a0; tdb = tb - b0
    skin_like = smooth((tv - .2) / .1) * smooth((ts - .08) / .06) * smooth((tda + .44) / .08) * smooth((.55 - tda) / .08) * smooth((tdb + .26) / .08) * smooth((.48 - tdb) / .08)
    body_like = smooth((tv - .24) / .08) * smooth((ts - .14) / .08) * smooth((tda - la + .05) / .06) * smooth((ha + .06 - tda) / .06) * smooth((tdb - lb + .05) / .06) * smooth((hb + .05 - tdb) / .06)
    skin_t = smooth((baked[:, :, 0] - .25) / .4) * (skin_like * smooth((baked[:, :, 2] - .3) / .4) + body_like * (1 - smooth((baked[:, :, 2] - .3) / .4)))
    # the iris: inside the disc, and neither the eye white beside it (nor its grey shade), the lid's skin, the lashes
    # nor the highlight
    isat = float(np.median(np.concatenate(iris_samples), 0)[2]) if iris_samples else .4
    iris_t = smooth((baked[:, :, 1] - .3) / .4) * (1 - smooth((tv - .78) / .08) * smooth((.3 - ts) / .1)) * (1 - skin_like * smooth((tv - .45) / .1)) \
        * smooth((tv - .09) / .05) * smooth((ts - .7 * min(.18, .6 * isat)) / .05)
    if int(((iris_t > .8) & (tv > .12)).sum()) <= 1200:
        # a grey or near-black iris has no colour to tell it by: take it by where it is and how light it is instead -
        # inside the eye's disc, darker than the eye white and its shade, and not the lid's skin.  (Lashes and the
        # pupil fall inside too: they are black, and a tint leaves black black.)
        iris_t = smooth((baked[:, :, 1] - .3) / .4) * (1 - smooth((tv - .5) / .1) * smooth((.34 - ts) / .1)) * (1 - skin_like * smooth((tv - .4) / .1))
        notes['iris_by_shape'] = True
    skin_t *= 1 - iris_t
    out = np.zeros((mask_size, mask_size, 3), np.float32); out[:, :, 0] = skin_t; out[:, :, 1] = iris_t
    w = skin_t > .9
    skin_ref = [float(np.median(small[:, :, i][w])) for i in range(3)] if w.sum() > 100 else [float(x) for x in np.median(vcol[scalp], 0)]
    w = (iris_t > .8) & (tv > .12)          # (the iris itself, not the pupil)
    eye_ref = [float(np.median(small[:, :, i][w])) for i in range(3)] if w.sum() > 40 else [.35, .22, .14]
    notes['iris_texels'] = int(w.sum()); notes['skin_ref'] = [round(x, 3) for x in skin_ref]; notes['eye_ref'] = [round(x, 3) for x in eye_ref]
    return out, skin_ref, eye_ref, small


# ------------------------------------------------------------------ freeing the arms
def slice_points(co, tris, z):
    """Points where the surface crosses the height z."""
    d = co[tris][:, :, 2] - z; out = []
    for a, b, c in ((0, 1, 2), (1, 2, 0), (2, 0, 1)):
        m = (d[:, a] * d[:, b] < 0) & (d[:, a] * d[:, c] < 0)
        ta = d[m, a] / (d[m, a] - d[m, b]); tb = d[m, a] / (d[m, a] - d[m, c])
        p = co[tris[m, a]] + (co[tris[m, b]] - co[tris[m, a]]) * ta[:, None]
        q = co[tris[m, a]] + (co[tris[m, c]] - co[tris[m, a]]) * tb[:, None]
        out += [p, q, (p + q) / 2, p * .75 + q * .25, p * .25 + q * .75]
    return np.concatenate(out) if out else np.zeros((0, 3))

def find_pinch(pts, sign):
    """In one horizontal outline: where the arm's lobe joins the body's (the thinnest place between them, front to
    back).  Returns (distance out from the centre line, thickness there / the arm's thickness) or None."""
    H = HEIGHT; w = .004 * H
    u = pts[:, 0] * sign; sel = u > .03 * H
    if sel.sum() < 30: return None
    u = u[sel]; y = pts[sel, 1]; k = (u / w).astype(int); nb = k.max() + 1
    top = np.full(nb, -np.inf); bot = np.full(nb, np.inf)
    np.maximum.at(top, k, y); np.minimum.at(bot, k, y)
    t = np.where(np.isfinite(top), top - bot, 0.0)
    t = np.convolve(t, [.25, .5, .25], 'same')
    if nb < 12: return None
    outer = np.arange(nb) > .55 * nb
    ia = int(np.where(outer)[0][np.argmax(t[outer])])                 # the arm's thickest place
    lo = int(.3 * nb)
    if ia - lo < 2: return None
    ip = lo + int(np.argmin(t[lo:ia])); thick = float(t[ip]); armt = float(t[ia])
    if armt < .02 * H: return None
    return (ip + .5) * w, thick / armt, armt

def thinnest_cut(n_faces, pairs, source, sink):
    """Fewest shared edges that part the source faces from the sink faces (max-flow / min-cut on the faces, one unit an
    edge).  pairs: [k, 2] neighbouring faces.  Returns a boolean array: the faces on the source's side."""
    nbrs = [[] for _ in range(n_faces)]
    for a, b in pairs.tolist(): nbrs[a].append(b); nbrs[b].append(a)
    flow = {}; starts = np.where(source)[0].tolist(); is_sink = sink.tolist()
    while True:
        prev = [-2] * n_faces
        for i in starts: prev[i] = -1
        queue = starts; found = -1
        while queue and found < 0:
            nxt = []
            for i in queue:
                for j in nbrs[i]:
                    if prev[j] == -2 and flow.get((i, j), 0) < 1:
                        prev[j] = i
                        if is_sink[j]: found = j; break
                        nxt.append(j)
                if found >= 0: break
            queue = nxt
        if found < 0: return np.array([q != -2 for q in prev])
        j = found
        while prev[j] != -1:
            i = prev[j]; flow[(i, j)] = flow.get((i, j), 0) + 1; flow[(j, i)] = flow.get((j, i), 0) - 1; j = i

def separate_arms(obj, L, chains, label, notes):
    """The exports join each upper arm to the side of the body (a neck of surface from the forearm up to the armpit),
    so a raised arm would drag a web of chest with it.  Cut each arm free along that neck, from where it already
    hangs apart up to the armpit, and close both cut faces.  Returns True when both arms were cut."""
    H = HEIGHT; me = obj.data; done = {}
    # both arms are measured first: they mirror each other, so one line and one armpit height serve both
    co = coords(me); tris = triangles(me)
    z0 = min(chains[sd]['seen_top'] for sd in ('Left', 'Right')) - .02 * H
    table = {}; tops = []; pool = []
    for side, sign in (('Left', -1), ('Right', 1)):
        rows = []
        for z in np.arange(z0, L['neck'], .004 * H):
            pinch = find_pinch(slice_points(co, tris, z), sign)
            rows.append((z, np.nan, 9, 0) if pinch is None else (z, pinch[0], pinch[1], pinch[2]))
        rows = np.array(rows); table[side] = rows
        if '--trace' in sys.argv: print('PINCH', side, ' '.join('%.3f:%.3f/%.2f' % (r[0] / H, r[1] / H, r[2]) for r in rows), flush=True)
        lobe = rows[:, 2] < .88
        if not lobe.any(): continue
        last = int(np.argmax(lobe))
        for i in range(last, len(rows)):
            if lobe[i]: last = i
            elif i - last > 4: break
        tops.append(float(rows[last, 0]))
        pool.append(rows[lobe & (rows[:, 0] <= rows[last, 0]) & np.isfinite(rows[:, 1])])
    line = None
    if tops:
        # the armpit: the higher of the two readings, never above the chin line nor far below it
        apex = float(np.clip(max(tops) + .002 * H, L['neck'] - .07 * H, L['neck'] - .005 * H))
        pts = np.concatenate(pool)
        if len(pts) >= 6:
            b, a = np.polyfit(pts[:, 0], pts[:, 1], 1)                   # distance out = a + b * height
            if not -.65 < b < .08: b = -.25; a = float(np.median(pts[:, 1] - b * pts[:, 0]))
            line = (float(a), float(b), float(np.median(pts[:, 3])))
    for side, sign in (('Left', -1), ('Right', 1)):
        try:
            if line is None: raise RuntimeError('no neck between arm and body was found')
            co = coords(me); tris = triangles(me); m = len(tris); n = len(co)
            cen = co[tris].mean(1); u = cen[:, 0] * sign
            # (the first cut renumbered the vertices: trace the arms again for the second)
            if done: chains, label = arm_chains(co, np.unique(np.sort(np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]]), 1), axis=0), L, {})
            code = chains[side]['code']
            # the part of the surface the cut may run through: this side, below the armpit, from the hand up
            region = (cen[:, 2] < apex) & (cen[:, 2] > .1 * H) & (u > .03 * H)
            source = region & (label[tris] == code).all(1)                # the rings of the arm that already hang free
            sink = region & (u < .06 * H)                                 # the middle of the body
            if source.sum() < 20 or sink.sum() < 20: raise RuntimeError('no free part of the arm to start the cut from')
            keys = np.concatenate([np.sort(tris[:, [i, j]], 1) for i, j in ((0, 1), (1, 2), (2, 0))]); keys = keys[:, 0] * n + keys[:, 1]
            order = np.argsort(keys, kind='stable'); same = keys[order][1:] == keys[order][:-1]
            pairs = np.c_[order[:-1][same] % m, order[1:][same] % m]
            pairs = pairs[region[pairs[:, 0]] & region[pairs[:, 1]]]
            local = np.cumsum(region) - 1
            side_of = thinnest_cut(int(region.sum()), local[pairs], source[region], sink[region])
            arm_mask = np.zeros(m, bool); arm_mask[np.where(region)[0][side_of]] = True
            bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
            flawed = {e for e in bm.edges if len(e.link_faces) != 2}      # the odd flaw the export already has
            arm_faces = {bm.faces[i] for i in np.where(arm_mask)[0]}
            slab = {bm.faces[i] for i in np.where(region)[0]}
            point = Vector((sign * (a + b * apex), 0, apex)); normal = Vector((sign, 0, -b)).normalized()
            cut = [e for e in bm.edges if len(e.link_faces) == 2 and all(f in slab for f in e.link_faces) and (e.link_faces[0] in arm_faces) != (e.link_faces[1] in arm_faces)]
            if len(cut) < 6: raise RuntimeError('the cut found no surface')
            bmesh.ops.split_edges(bm, edges=cut)
            rim = [e for e in bm.edges if len(e.link_faces) == 1 and e not in flawed]
            arm_rim = [e for e in rim if e.link_faces[0] in arm_faces]; body_rim = [e for e in rim if e.link_faces[0] not in arm_faces]
            def runs_of(edges):
                """Connected runs of rim edges: (edges, end vertices) - no ends for a closed loop."""
                edges = set(edges); out = []
                while edges:
                    first = edges.pop(); run = [first]; todo = [first]
                    while todo:
                        e = todo.pop()
                        for v in e.verts:
                            for g in v.link_edges:
                                if g in edges: edges.discard(g); run.append(g); todo.append(g)
                    count = {}
                    for e in run:
                        for v in e.verts: count[v] = count.get(v, 0) + 1
                    out.append((run, frozenset(v for v, k in count.items() if k == 1)))
                return out
            uv = bm.loops.layers.uv.active; old = set(bm.faces); caps = 0; closing = {}
            for lips in (runs_of(arm_rim), runs_of(body_rim)):
                for run, ends in lips:
                    extra = []
                    if len(ends) == 2:
                        if ends not in closing: closing[ends] = bm.edges.get(tuple(ends)) or bm.edges.new(tuple(ends))
                        extra = [closing[ends]]
                    elif len(ends) != 0: raise RuntimeError('the cut is not one line from front to back (%d ends)' % len(ends))
                    made = bmesh.ops.triangle_fill(bm, edges=run + extra, use_beauty=True, use_dissolve=False, normal=normal)
                    caps += sum(1 for g in made['geom'] if isinstance(g, bmesh.types.BMFace))
            if caps == 0: raise RuntimeError('the cut faces could not be closed')
            # the new faces take the colour of the cloth or skin at their rim (one texel a triangle: they have no texture of their own)
            for face in [fc for fc in bm.faces if fc not in old]:
                ref = None
                for lp in face.loops:
                    for other in lp.vert.link_loops:
                        if other.face in old: ref = other[uv].uv.copy(); break
                    if ref is not None: break
                if ref is not None:
                    for lp in face.loops: lp[uv].uv = ref
                face.smooth = True
            bmesh.ops.triangulate(bm, faces=[fc for fc in bm.faces if len(fc.verts) > 3])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
            bm.to_mesh(me); bm.free(); me.update()
            done[side] = {'armpit': round(apex / H, 4), 'cut_edges': len(cut), 'cap_triangles': caps}
        except Exception as e:
            done[side] = {'failed': str(e), 'free_already': bool(chains[side]['seen_top'] >= L['neck'] - .11 * H)}
            try: bm.free()
            except Exception: pass
    notes['arm_cut'] = done
    return all('failed' not in d or d.get('free_already') for d in done.values())

# ------------------------------------------------------------------ rig
def arm_chains(co, edges, L, notes, ceiling=None):
    """Each arm, found slice by slice: below the armpit a horizontal band of the surface cuts the arm as a ring of
    its own, apart from the body's.  Returns per side the ring centres (the arm's axis), the armpit and fingertip
    heights, and a per-vertex label (1 left arm, 2 right arm) that never mistakes a hand for the hip beside it."""
    H = HEIGHT; n = len(co); label = np.zeros(n, np.int8)
    rows = {'Left': [], 'Right': []}; step = .005 * H; half = .012 * H
    for zc in np.arange(.17 * H, (ceiling if ceiling else L['neck']) - .005 * H, step):
        band = (co[:, 2] > zc - half) & (co[:, 2] < zc + half)
        lab = components(band, edges); ids, counts = np.unique(lab[lab >= 0], return_counts=True)
        comps = []
        for l, c in zip(ids, counts):
            if c < 14: continue
            v = np.where(lab == l)[0]; p = co[v]; cen = p.mean(0)
            comps.append(dict(v=v, c=cen, lo=p[:, 0].min(), hi=p[:, 0].max(), n=c, r=float(np.linalg.norm((p - cen)[:, :2], axis=1).mean())))
        central = [k for k in comps if k['lo'] < 0 < k['hi']]
        central = max(central, key=lambda k: k['n']) if central else None
        for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
            cands = sorted([k for k in comps if k is not central and k['c'][0] * sign > 0], key=lambda k: k['c'][0] * sign)
            if not cands or (central is None and len(cands) < 2): continue          # below the crotch the inner ring is the leg
            k = cands[-1]
            if k['c'][0] * sign < .11 * H or k['r'] > .065 * H: continue
            core = k['v'][np.abs(co[k['v'], 2] - zc) <= step * .5 + 1e-9]
            rows[side].append((zc, k['c'][0], k['c'][1], k['r'], core, k['v']))
    arms = {}
    for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
        r = rows[side]
        if len(r) < 8: raise RuntimeError(side + ' arm was not found apart from the body')
        # the longest unbroken run of rings (a bracelet may hide a slice or two)
        runs = [[r[0]]]
        for a in r[1:]:
            if a[0] - runs[-1][-1][0] <= 2.1 * step: runs[-1].append(a)
            else: runs.append([a])
        k = max(range(len(runs)), key=lambda i: len(runs[i])); run = list(runs[k])
        for nxt in runs[k + 1:]:
            if nxt[0][0] - run[-1][0] > 8.1 * step or abs(nxt[0][1] - run[-1][1]) > .035 * H or abs(nxt[0][2] - run[-1][2]) > .035 * H: break
            run += nxt
        for a in run: label[a[4]] = code
        z = np.array([a[0] for a in run]); cx = np.array([a[1] for a in run]); cy = np.array([a[2] for a in run]); rad = np.array([a[3] for a in run])
        arms[side] = dict(z=z, cx=cx, cy=cy, rad=rad, rings=[a[5] for a in run], top=float(z.max()), bottom=float(z.min()), radius=float(np.median(rad[len(rad) // 3:])), code=code)
        # fingertips and slices a bracelet hid: whatever is joined to those rings below the place the arm meets the body
        below = co[:, 2] < z.max() - .003 * H
        lab = components(below, edges); mine = lab[(label == code) & below]
        if len(mine):
            vals, cnt = np.unique(mine, return_counts=True); piece = lab == vals[np.argmax(cnt)]
            if piece.sum() < .12 * n: label[piece] = code
            else: notes[side + '_arm_touches_body'] = True; arms[side]['welded'] = True
    # A hand welded to the clothes beside it (wide trousers, a long cardigan) cannot be followed along the surface:
    # it is marked by its shape instead - what lies round the arm's own line, continued down to where the fingertips
    # are (the other arm's, when that one hangs free), on the side away from the body.  The cut that frees the arm
    # then has the hand on the arm's side and goes round the weld, instead of through the wrist.
    for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
        A = arms[side]
        if not A.get('welded'): continue
        other = arms['Right' if side == 'Left' else 'Left']; r = A['radius']; z = A['z']
        free_tip = co[label == other['code'], 2].min() if not other.get('welded') and (label == other['code']).any() else None
        tip = float(free_tip) if free_tip is not None else A['bottom'] - 2.4 * r
        tip = float(np.clip(tip, A['bottom'] - 3.2 * r, A['bottom']))
        lower = z <= np.percentile(z, 60)
        if lower.sum() >= 3: fx = np.polyfit(z[lower], A['cx'][lower], 1); fy = np.polyfit(z[lower], A['cy'][lower], 1)
        else: fx = np.array([0, A['cx'][0]]); fy = np.array([0, A['cy'][0]])
        ax = np.polyval(fx, co[:, 2]); ay = np.polyval(fy, co[:, 2])
        sel = (label == 0) & (co[:, 2] < A['bottom'] + step) & (co[:, 2] > tip - .15 * r) & (np.hypot(co[:, 0] - ax, co[:, 1] - ay) < 1.3 * r) & ((co[:, 0] - ax) * sign > -.25 * r)
        label[sel] = code; notes[side + '_hand_by_shape'] = int(sel.sum())
        A['bottom'] = min(A['bottom'], tip + half)
    # where the arm meets the body, and its joints.  An arm whose sleeve is joined to the body higher up than
    # the slices could see apart is continued along its own line to the usual armpit height.
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; z = A['z']; r = A['radius']
        usual = L['neck'] - .075 * H
        A['seen_top'] = A['top']
        if A['top'] < usual - .05 * H: A['top'] = usual
        upper = z > A['bottom'] + .5 * (A['seen_top'] - A['bottom'])
        fx = np.polyfit(z[upper], A['cx'][upper], 1); fy = np.polyfit(z[upper], A['cy'][upper], 1)
        def at(zz, fx=fx, fy=fy, A=A):
            if zz > A['seen_top']: return np.array([np.polyval(fx, zz), np.polyval(fy, zz), zz])
            return np.array([np.interp(zz, A['z'], A['cx']), np.interp(zz, A['z'], A['cy']), zz])
        zj = A['top'] + .7 * r
        J = at(zj)
        # never inside the neck or past the outside of the arm
        J[0] = sign * float(np.clip(sign * J[0], .07 * H, .2 * H))
        tipz = A['bottom'] - half
        A.update(shoulder=J, elbow=at(zj - .42 * (zj - tipz)), wrist=at(zj - .72 * (zj - tipz)), end=at(tipz) if tipz >= z.min() else np.array([A['cx'][0], A['cy'][0], tipz]))
    # the two arms mirror each other: average the joints so one noisy trace cannot twist the shoulders
    for key in ('shoulder', 'elbow', 'wrist', 'end'):
        l = arms['Left'][key] * [-1, 1, 1]; r = arms['Right'][key]; m = (l + r) / 2
        arms['Left'][key] = m * [-1, 1, 1]; arms['Right'][key] = m.copy()
    notes['arms'] = {s: {'top': round(A['seen_top'] / H, 4), 'bottom': round(A['bottom'] / H, 4), 'radius': round(A['radius'] / H, 4),
                         'shoulder': [round(float(v) / H, 4) for v in A['shoulder']]} for s, A in arms.items()}
    return arms, label

BONES = ['Hips', 'Spine', 'Chest', 'UpperChest', 'Neck', 'Head']
for _s in ('Left', 'Right'): BONES += [_s + b for b in ('Shoulder', 'UpperArm', 'LowerArm', 'Hand', 'UpperLeg', 'LowerLeg', 'Foot', 'Toes')]

def skeleton(co, L, arms):
    """Bone heads and tails (metres) for the measured body."""
    H = HEIGHT; zc = L['crotch']; zn = L['neck']; span = zn - zc
    y0 = float(np.median(co[(co[:, 2] > zc) & (co[:, 2] < zn) & (np.abs(co[:, 0]) < .08 * H), 1]))
    hips_z = zc + .03 * H
    sp = [hips_z, zc + .30 * span, zc + .52 * span, zc + .72 * span, zn - .012 * H, zn + .012 * H]
    defs = [('Hips', None, (0, y0, sp[0]), (0, y0, sp[1])), ('Spine', 'Hips', (0, y0, sp[1]), (0, y0, sp[2])),
            ('Chest', 'Spine', (0, y0, sp[2]), (0, y0, sp[3])), ('UpperChest', 'Chest', (0, y0, sp[3]), (0, y0, sp[4])),
            ('Neck', 'UpperChest', (0, y0, sp[4]), (0, y0, sp[5])), ('Head', 'Neck', (0, y0, sp[5]), (0, y0, sp[5] + .2 * H)),
            ('HairAnchor', 'Head', tuple(L['skull']), tuple(np.array(L['skull']) + [0, 0, L['skull_r']]))]
    knee_z = .5 * (zc + .055 * H)
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; J = A['shoulder']; kx, ky = L[side + '_knee']; ax, ay = L[side + '_ankle']
        # The leg is ONE straight vertical line, hip - knee - ankle, and the foot points straight forward.  Unity reads
        # the bind pose as its T pose and works out which way a knee bends from these three points: a knee a little to
        # the side of (or behind) the line from hip to ankle turns the whole leg about its length, so the walk crosses
        # the legs and plants the toes in the ground.  (Alex and the town's people have exactly this layout.)
        lx = sign * float(np.clip(.5 * (abs(kx) + abs(ax)), .05 * H, .13 * H)); ly = float(np.clip(ky, y0 - .03 * H, y0 + .03 * H))
        kx = ax = lx; ky = ay = ly
        hip = (lx, ly, hips_z - .005 * H)
        defs += [(side + 'Shoulder', 'UpperChest', (sign * .03 * H, J[1], J[2]), tuple(J)),
                 (side + 'UpperArm', side + 'Shoulder', tuple(J), tuple(A['elbow'])),
                 (side + 'LowerArm', side + 'UpperArm', tuple(A['elbow']), tuple(A['wrist'])),
                 (side + 'Hand', side + 'LowerArm', tuple(A['wrist']), tuple(A['end'])),
                 (side + 'UpperLeg', 'Hips', hip, (kx, ky, knee_z)),
                 (side + 'LowerLeg', side + 'UpperLeg', (kx, ky, knee_z), (ax, ay, .055 * H)),
                 (side + 'Foot', side + 'LowerLeg', (ax, ay, .055 * H), (ax, ay + .085 * H, .018 * H)),
                 (side + 'Toes', side + 'Foot', (ax, ay + .085 * H, .018 * H), (ax, ay + .13 * H, .018 * H))]
    return defs, sp, knee_z

def skin_weights(obj, co, edges, L, arms, label, sp, knee_z):
    """Weights on the full-resolution mesh (the decimation that follows carries them along)."""
    H = HEIGHT; n = len(co); idx = {nm: i for i, nm in enumerate(BONES)}; W = np.zeros((n, len(BONES)))
    x, y, z = co[:, 0], co[:, 1], co[:, 2]; zc = L['crotch']; zn = L['neck']
    def band(lo, hi): return smooth((z - lo) / max(1e-5, hi - lo))
    t1 = band(sp[1] - .03 * H, sp[1] + .03 * H); t2 = band(sp[2] - .03 * H, sp[2] + .03 * H)
    t3 = band(sp[3] - .03 * H, sp[3] + .03 * H); t4 = band(zn - .035 * H, zn - .005 * H); t5 = band(zn - .008 * H, zn + .022 * H)
    W[:, idx['Hips']] = 1 - t1; W[:, idx['Spine']] = t1 * (1 - t2); W[:, idx['Chest']] = t2 * (1 - t3)
    W[:, idx['UpperChest']] = t3 * (1 - t4); W[:, idx['Neck']] = t4 * (1 - t5); W[:, idx['Head']] = t5
    # legs: below the crotch each side follows its leg; a skirt and the seam between the legs share both thighs
    leg = 1 - band(zc - .02 * H, zc + .045 * H)
    right = smooth((x + .03 * H) / (.06 * H))
    kn = 1 - band(knee_z - .025 * H, knee_z + .025 * H); an = 1 - band(.05 * H, .085 * H)
    W *= (1 - leg)[:, None]
    for side, sw in (('Left', 1 - right), ('Right', right)):
        f = leg * sw
        W[:, idx[side + 'UpperLeg']] = f * (1 - kn); W[:, idx[side + 'LowerLeg']] = f * kn * (1 - an); W[:, idx[side + 'Foot']] = f * an
    # arms: the labelled rings below the armpit, and above it whatever lies round the arm's own line past the joint
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; J = A['shoulder']; r = A['radius']
        d = A['elbow'] - J; d /= np.linalg.norm(d)
        rel = co - J; s = rel @ d; lateral = np.linalg.norm(rel - s[:, None] * d, axis=1)
        member = (label == A['code']) | ((z >= A['seen_top'] - .004 * H) & (x * sign > 0) & (lateral < 1.75 * r) & (z < zn - .01 * H) & (s > -1.2 * r))
        on = member * smooth((s + .55 * r) / (1.1 * r))
        zw = A['wrist'][2]; ze = A['elbow'][2]
        hand = 1 - band(zw - .012 * H, zw + .012 * H); fore = (1 - hand) * (1 - band(ze - .016 * H, ze + .016 * H)); upper = 1 - hand - fore
        W *= (1 - on)[:, None]
        W[:, idx[side + 'Hand']] += on * hand; W[:, idx[side + 'LowerArm']] += on * fore; W[:, idx[side + 'UpperArm']] += on * upper
        # the top of the shoulder leans on the clavicle so a lowered arm rounds off instead of folding
        cap = member * (1 - smooth(np.abs(s) / (1.3 * r))) * smooth((z - (J[2] - .4 * r)) / (.5 * r)) * .3
        W *= (1 - cap)[:, None]; W[:, idx[side + 'Shoulder']] += cap
    # relax across the surface so no triangle jumps between bones (the head stays rigid)
    a, b = edges[:, 0], edges[:, 1]; deg = np.bincount(np.r_[a, b], minlength=n).astype(float)[:, None]
    rigid = z > zn + .03 * H
    for _ in range(6):
        acc = np.zeros_like(W); np.add.at(acc, a, W[b]); np.add.at(acc, b, W[a])
        new = .5 * W + .5 * acc / np.maximum(deg, 1); new[rigid] = W[rigid]; W = new
    W[rigid] = 0; W[rigid, idx['Head']] = 1
    order = np.argsort(-W, 1)[:, :4]; top = np.take_along_axis(W, order, 1); top /= top.sum(1, keepdims=True); top = np.round(top, 2)
    for bone, nm in enumerate(BONES):
        g = obj.vertex_groups.new(name=nm)
        for k in range(4):
            sel = (order[:, k] == bone) & (top[:, k] > 0)
            for wv in np.unique(top[sel, k]): g.add(np.where(sel & (top[:, k] == wv))[0].tolist(), float(wv), 'REPLACE')

def build_armature(obj, defs):
    """The skeleton, bound in the A pose the mesh was made in, then raised to an exact T pose for the bind."""
    bpy.ops.object.armature_add(); arm = bpy.context.object; arm.name = 'Armature'
    bpy.ops.object.mode_set(mode='EDIT'); arm.data.edit_bones.remove(arm.data.edit_bones[0])
    for name, parent, head, tail in defs:
        b = arm.data.edit_bones.new(name); b.head = Vector(head); b.tail = Vector(tail)
        if parent: b.parent = arm.data.edit_bones[parent]
        b.align_roll(Vector((0, 1, 0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    # at most four bones a vertex, summing to one (the decimation blended neighbours)
    activate(obj); bpy.ops.object.vertex_group_limit_total(group_select_mode='ALL', limit=4); bpy.ops.object.vertex_group_normalize_all(group_select_mode='ALL', lock_active=False)
    obj.parent = arm; mod = obj.modifiers.new('Humanoid skin', 'ARMATURE'); mod.object = arm
    bpy.context.view_layer.objects.active = arm
    for side, sign in (('Left', -1), ('Right', 1)):
        for nm in ('UpperArm', 'LowerArm', 'Hand'):
            pb = arm.pose.bones[side + nm]; bpy.context.view_layer.update()
            rot = (pb.tail - pb.head).rotation_difference(Vector((sign, 0, 0)))
            m = pb.matrix.copy(); loc = m.translation.copy(); m = rot.to_matrix().to_4x4() @ m; m.translation = loc
            pb.matrix = m; bpy.context.view_layer.update()
    activate(obj); bpy.ops.object.modifier_apply(modifier=mod.name)
    activate(arm); bpy.ops.object.mode_set(mode='POSE'); bpy.ops.pose.armature_apply(selected=False); bpy.ops.object.mode_set(mode='OBJECT')
    mod = obj.modifiers.new('Humanoid skin', 'ARMATURE'); mod.object = arm
    return arm

def pose(arm, spec):
    """spec: {bone: (axis, degrees)} rotations in the armature's space about each bone's head."""
    for name, (axis, deg) in spec.items():
        pb = arm.pose.bones[name]; bpy.context.view_layer.update()
        m = pb.matrix.copy(); loc = m.translation.copy(); m = Matrix.Rotation(math.radians(deg), 4, Vector(axis)) @ m; m.translation = loc
        pb.matrix = m
    bpy.context.view_layer.update()

IDLE = {'LeftUpperArm': ((0, 1, 0), -68), 'RightUpperArm': ((0, 1, 0), 68), 'LeftLowerArm': ((0, 0, 1), -18), 'RightLowerArm': ((0, 0, 1), 18)}
STRIDE = {'LeftUpperArm': ((0, 1, 0), -66), 'RightUpperArm': ((0, 1, 0), 66), 'LeftUpperLeg': ((1, 0, 0), 34), 'RightUpperLeg': ((1, 0, 0), -30),
          'LeftLowerLeg': ((1, 0, 0), -10), 'RightLowerLeg': ((1, 0, 0), -38), 'Head': ((0, 0, 1), 28), 'Spine': ((1, 0, 0), -6)}
SIT = {'LeftUpperArm': ((0, 1, 0), -60), 'RightUpperArm': ((0, 1, 0), 60), 'LeftUpperLeg': ((1, 0, 0), 84), 'RightUpperLeg': ((1, 0, 0), 84),
       'LeftLowerLeg': ((1, 0, 0), -80), 'RightLowerLeg': ((1, 0, 0), -80)}


def prepare_body(bid, sex, title, folder, dry, thumbs):
    t0 = time.time(); reset(); notes = {}
    obj = import_mesh(folder, bid + '_Body'); me = obj.data
    co = coords(me); lo = co.min(0); hi = co.max(0); scale = HEIGHT / (hi[2] - lo[2])
    co = (co - [0, 0, lo[2]]) * scale
    hipsl = co[(co[:, 2] > .2 * HEIGHT) & (co[:, 2] < .3 * HEIGHT)]
    top = co[co[:, 2] > .6 * HEIGHT]
    co -= [(top[:, 0].min() + top[:, 0].max()) / 2, (hipsl[:, 1].min() + hipsl[:, 1].max()) / 2, 0]
    set_coords(me, co)
    for p in me.polygons: p.use_smooth = True
    L = measure(co)
    src = fbx_of(folder)
    out = OUT / 'Bodies' / bid; out.mkdir(parents=True, exist_ok=True)
    cim, cpx = load_pixels(src.with_suffix('.png'), 2048)
    colour_path = out / (bid + '_color.png')
    if not dry or not colour_path.exists():
        cim.filepath_raw = str(colour_path); cim.file_format = 'PNG'; cim.save()
    bpy.data.images.remove(cim)
    tris = triangles(me)
    edges = np.unique(np.sort(np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]]), 1), axis=0)
    arms, label = arm_chains(co, edges, L, notes)
    for side in ('Left', 'Right'): L[side + '_hand_seed'] = [float(v) for v in arms[side]['end'] + [0, 0, .02 * HEIGHT]]
    if '--trace' in sys.argv:
        att = me.color_attributes.new('dbg', 'FLOAT_COLOR', 'POINT')
        col = np.full((len(co), 4), .7, np.float32); col[:, 3] = 1; col[label == 1] = (1, .1, .1, 1); col[label == 2] = (.1, .8, .1, 1)
        col[np.abs(co[:, 2] - L['neck']) < .004 * HEIGHT] = (0, 0, 1, 1); col[np.abs(co[:, 2] - L['crotch']) < .004 * HEIGHT] = (1, 0, 1, 1)
        att.data.foreach_set('color', col.ravel())
        mat = bpy.data.materials.new('dbg'); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
        an = nt.nodes.new('ShaderNodeAttribute'); an.attribute_name = 'dbg'; em = nt.nodes.new('ShaderNodeEmission'); o2 = nt.nodes.new('ShaderNodeOutputMaterial')
        nt.links.new(an.outputs['Color'], em.inputs['Color']); nt.links.new(em.outputs['Emission'], o2.inputs['Surface'])
        me.materials.clear(); me.materials.append(mat)
        shoot(REPORT / (bid + '_labels_front.png'), (0, 0, HEIGHT * .5), (0, 1, 0), HEIGHT * 1.1, 300, 375, 4)
        shoot(REPORT / (bid + '_labels_side.png'), (0, 0, HEIGHT * .5), (1, 0, 0), HEIGHT * 1.1, 300, 375, 4)
    mask, skin_ref, eye_ref, small = masks(obj, L, cpx, 1024, notes, label)
    save_image('mask', mask, out / (bid + '_mask.png'), colour=False)
    npath = src.with_name(src.stem + '_normal.png')
    if npath.exists() and (not dry or not (out / (bid + '_normal.png')).exists()):
        nim, _ = load_pixels(npath, 1024, colour=False); nim.filepath_raw = str(out / (bid + '_normal.png')); nim.file_format = 'PNG'; nim.save(); bpy.data.images.remove(nim)
    # mask preview: skin recoloured blue, irises green, on the full-resolution mesh
    prev = small.copy(); m = mask[:, :, 0:1]; g = mask[:, :, 1:2]
    lum = small.mean(2, keepdims=True)
    prev = prev * (1 - m) + m * np.array([.25, .45, 1.0]) * (lum / max(.05, float(np.mean(skin_ref))))
    prev = prev * (1 - g) + g * np.array([.1, 1.0, .2]) * np.clip(lum / max(.05, float(np.mean(eye_ref))), 0, 2)
    save_image('prev', np.clip(prev, 0, 1), REPORT / (bid + '_maskpreview.png'))
    lit_material(obj, colour_path)
    if thumbs:
        c = (0, 0, HEIGHT * .5)
        shoot(THUMBS / (bid + '.png'), c, (.35, 1, .12), HEIGHT * 1.12, 320, 400, 40, True)
    flat_material(obj, REPORT / (bid + '_maskpreview.png'))
    shoot(REPORT / (bid + '_mask_front.png'), (0, 0, HEIGHT * .5), (0, 1, 0), HEIGHT * 1.1, 300, 375, 4)
    shoot(REPORT / (bid + '_mask_back.png'), (0, 0, HEIGHT * .5), (0, -1, 0), HEIGHT * 1.1, 300, 375, 4)
    lit_material(obj, colour_path)
    cut = separate_arms(obj, L, arms, label, notes)
    co = coords(me); tris = triangles(me)
    edges = np.unique(np.sort(np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]]), 1), axis=0)
    for key in [k for k in notes if k.endswith('_arm_touches_body')]: del notes[key]       # (what counts is the arm after the cut)
    tops = [d['armpit'] * HEIGHT for d in notes['arm_cut'].values() if 'armpit' in d]
    arms, label = arm_chains(co, edges, L, notes, max(tops) if tops else None)
    # game mesh: the face keeps more of its triangles
    C = np.array(L['skull']); R = L['skull_r']
    face = smooth((co[:, 1] - (C[1] + .1 * R)) / (.3 * R)) * (co[:, 2] > L['neck']) * (co[:, 2] < C[2] + .5 * R)
    vg = obj.vertex_groups.new(name='decimate')
    w = 1 - .8 * face
    for q in np.unique(np.round(w, 1)): vg.add(np.where(np.round(w, 1) == q)[0].tolist(), float(q), 'REPLACE')
    source_tris = len(me.polygons)
    defs, sp, knee_z = skeleton(co, L, arms)
    skin_weights(obj, co, edges, L, arms, label, sp, knee_z)
    activate(obj); mod = obj.modifiers.new('Game mesh', 'DECIMATE'); mod.ratio = BODY_TRIS / source_tris; mod.use_collapse_triangulate = True
    mod.vertex_group = 'decimate'; mod.vertex_group_factor = 2.0
    bpy.ops.object.modifier_apply(modifier=mod.name); obj.vertex_groups.remove(obj.vertex_groups['decimate'])
    for p in me.polygons: p.use_smooth = True
    arm = build_armature(obj, defs)
    row = {'id': bid, 'sex': sex, 'name': title, 'source': folder, 'height': HEIGHT, 'source_triangles': source_tris, 'triangles': len(me.polygons),
           'vertices': len(me.vertices), 'skull': [round(v, 5) for v in L['skull']], 'skullRadius': round(L['skull_r'], 5),
           'neck': round(L['neck'], 4), 'crotch': round(L['crotch'], 4), 'crotchSeen': round(L['crotch_seen'], 4),
           'heldBack': bid in HELD_BACK, 'armsCut': bool(cut), 'armsFree': not any(k.endswith('_arm_touches_body') for k in notes), 'hasIris': bool(notes.get('iris_texels', 0) > 1200), 'skinRef': [round(v, 4) for v in skin_ref], 'eyeRef': [round(v, 4) for v in eye_ref], 'notes': notes}
    if not dry:
        obj.data.materials[0].name = bid + '_Mat'
        bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.fbx(filepath=str(out / (bid + '.fbx')), **EXPORT)
    # acceptance poses, rendered after the export so the bind stays a T pose
    c = (0, 0, HEIGHT * .5)
    shoot(REPORT / (bid + '_tpose.png'), c, (0, 1, .05), HEIGHT * 1.25, 300, 375, 6)
    pose(arm, IDLE); shoot(REPORT / (bid + '_idle.png'), c, (.25, 1, .1), HEIGHT * 1.15, 300, 375, 6)
    pose(arm, {k: v for k, v in STRIDE.items() if 'Arm' not in k}); shoot(REPORT / (bid + '_stride.png'), c, (1, .35, .1), HEIGHT * 1.15, 300, 375, 6)
    for pb in arm.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    pose(arm, SIT); shoot(REPORT / (bid + '_sit.png'), c, (1, .5, .15), HEIGHT * 1.15, 300, 375, 6)
    print('BODY', json.dumps(row), '%.0fs' % (time.time() - t0), flush=True)
    return row


# ------------------------------------------------------------------ hair
def reference_head(sex):
    """The bald body of a sex at game scale: its mesh object, landmarks and a BVH of the surface."""
    obj = import_mesh(REFERENCE[sex], 'Reference_' + sex); me = obj.data
    co = coords(me); lo = co.min(0); hi = co.max(0); scale = HEIGHT / (hi[2] - lo[2])
    co = (co - [0, 0, lo[2]]) * scale
    hipsl = co[(co[:, 2] > .2 * HEIGHT) & (co[:, 2] < .3 * HEIGHT)]; top = co[co[:, 2] > .6 * HEIGHT]
    co -= [(top[:, 0].min() + top[:, 0].max()) / 2, (hipsl[:, 1].min() + hipsl[:, 1].max()) / 2, 0]
    set_coords(me, co)
    for p in me.polygons: p.use_smooth = True
    L = measure(co)
    bvh = BVHTree.FromPolygons(co.tolist(), triangles(me).tolist())
    return obj, L, bvh

def directions(n=420):
    """Roughly even directions over the sphere (Fibonacci)."""
    i = np.arange(n) + .5; phi = np.arccos(1 - 2 * i / n); th = np.pi * (1 + 5 ** .5) * i
    return np.c_[np.cos(th) * np.sin(phi), np.sin(th) * np.sin(phi), np.cos(phi)]

def cast(bvh, origin, dirs, far=1e3):
    out = np.full(len(dirs), np.nan); o = Vector(origin)
    for i, d in enumerate(dirs):
        hit = bvh.ray_cast(o, Vector(d), far)
        if hit[0] is not None: out[i] = hit[3]
    return out

# Slimming a wig.  The exports are thick shells (the hollow inside is far smaller than the outside and is not the
# shape of a head), so a wig sized for its inside to clear the scalp stands a third of a head off it all round: a
# helmet.  Instead the wig is made a little smaller, and its thickness over the scalp is pressed down: the more it
# stands off, the more it gives, up to a ceiling.  Locks keep their order and their paint; lengths below the head
# are not shortened (below the skull's centre the pressing is sideways only).
HAIR_SIZE = .90          # the wig's size after fitting
HAIR_GAP = .04           # skull radii the inside keeps off the scalp
HAIR_GIVE = .55          # how much of the thickness is kept near the scalp
HAIR_MOST = .50          # skull radii: the most the hair stands off the scalp
HANG_FROM = -.80         # skull units below the skull's centre where long hair starts to follow the chest
HANG_SPAN = 1.0
HANG_PIVOT = (0, -.2, -.95)

def slim_hair(co, C, R, head_bvh):
    """Hair vertices (game scale, on the reference head) pressed towards the scalp.  Returns them and a note."""
    p = C + (co - C) * HAIR_SIZE; n = len(p)
    axis = np.c_[np.full(n, C[0]), np.full(n, C[1]), np.minimum(p[:, 2], C[2])]
    v = p - axis; r = np.linalg.norm(v, axis=1); nrm = v / np.maximum(r, 1e-9)[:, None]
    rho = np.full(n, R)
    for i in range(n):
        hit = head_bvh.ray_cast(Vector(axis[i]), Vector(nrm[i]), 3 * R)
        if hit[0] is not None: rho[i] = hit[3]
    rho = np.clip(rho, .8 * R, 1.08 * R)                      # (ears and the neck do not shape the hair)
    low = smooth((-.55 - (p[:, 2] - C[2]) / R) / .5)           # below the chin: a plain column a little narrower than the head
    rho = rho * (1 - low) + .8 * R * low
    g = HAIR_GAP * R; M = HAIR_MOST * R
    t = r - rho
    t2 = np.where(t >= g, g + M * (1 - np.exp(-HAIR_GIVE * np.maximum(t - g, 0) / M)), .5 * g + .5 * g * np.exp(np.minimum(t - g, 0) / (.5 * g)))
    out = axis + nrm * (rho + t2)[:, None]
    note = {'before': round(float(np.percentile(t[p[:, 2] > C[2]], 95) / R), 3), 'after': round(float(np.percentile(t2[p[:, 2] > C[2]], 95) / R), 3)}
    return out, note

def prepare_hair(hid, sex, title, folder, ref, dry, thumbs):
    t0 = time.time(); head_obj, L, head_bvh = ref
    C = np.array(L['skull']); R = L['skull_r']
    obj = import_mesh(folder, hid + '_Hair'); me = obj.data
    co = coords(me); tris = triangles(me)
    bvh = BVHTree.FromPolygons(co.tolist(), tris.tolist())
    lo = co.min(0); hi = co.max(0); size = hi - lo
    dirs = directions()
    # the hollow the head goes in: seen from a point inside, the cap is near and regular in every upward direction
    best = None; widest = float(max(size[0], size[1]))
    for fz in (.45, .52, .58, .64, .70, .76, .82):
        for fy in (.34, .42, .5, .58, .66):
            p = np.array([(lo[0] + hi[0]) / 2, lo[1] + fy * size[1], lo[2] + fz * size[2]])
            up = dirs[dirs[:, 2] > .35]; d = cast(bvh, p, up, 4 * size.max())
            if np.isnan(d).mean() > .15: continue
            pts = p + up[~np.isnan(d)] * d[~np.isnan(d)][:, None]
            c, r = sphere_fit(pts); res = float(np.abs(np.linalg.norm(pts - c, axis=1) - r).mean() / r)
            # a real hollow: the probe sits inside the sphere it sees, and that sphere is head-sized for the wig
            if np.linalg.norm(c - p) > .7 * r or not .16 * widest < r < .5 * widest: continue
            if best is None or res < best[0]: best = (res, c, r)
    if best is None: raise RuntimeError(hid + ': no hollow found for the head')
    _, cw, rw = best
    # which way the face looks: the side of the hollow that is open below the brow
    escape = {}
    for name, v in (('+y', (0, 1)), ('-y', (0, -1)), ('+x', (1, 0)), ('-x', (-1, 0))):
        cone = np.array([[v[0] * math.cos(e) * math.cos(a) - v[1] * math.sin(a) * math.cos(e), v[1] * math.cos(e) * math.cos(a) + v[0] * math.sin(a) * math.cos(e), math.sin(e)]
                         for e in np.radians([-35, -25, -15, -5]) for a in np.radians([-20, -10, 0, 10, 20])])
        d = cast(bvh, cw, cone, 6 * rw); escape[name] = float((np.isnan(d) | (d > 2.2 * rw)).mean())
    facing = max(escape, key=escape.get)
    turn = {'+y': 0, '-y': math.pi, '+x': math.pi / 2, '-x': -math.pi / 2}[facing]
    if turn:
        rot = np.array(Matrix.Rotation(turn, 3, 'Z')); co = co @ rot.T; cw = rot @ cw
        bvh = BVHTree.FromPolygons(co.tolist(), tris.tolist())
    # fit: scale and place the wig so its inside sits just off the scalp over the top and back of the head
    cover = dirs[(dirs[:, 2] > -.15) & (dirs[:, 1] < .25)]
    head_d = cast(head_bvh, C, cover, 3)
    gap0 = .012 * R
    def cost(prm):
        s, tx, ty, tz = prm
        origin = (C - np.array([tx, ty, tz])) / s
        d = cast(bvh, origin, cover, 50) * s
        miss = np.isnan(d) | np.isnan(head_d)
        g = np.where(miss, 0, d - head_d - gap0)
        c = np.where(g < 0, 30 * g * g, g * g)
        return float(c[~miss].mean() / (R * R) + .6 * miss.mean()), float((g[~miss] < -gap0).mean()), float(np.median(g[~miss]) + gap0), float(miss.mean())
    # (a wig is between two and four and a half skull radii wide: the scale may only move within that)
    s_lo = 2.0 * R / widest; s_hi = 4.5 * R / widest
    trials = []
    for k0 in (.7, .85, 1.0, 1.2, 1.45):
        s0 = float(np.clip(k0 * R / rw, s_lo, s_hi)); prm = np.array([s0, *(C - s0 * cw)]); stepv = np.array([.08 * s0, .06 * R, .06 * R, .06 * R])
        fbest = cost(prm)[0]
        for it in range(60):
            improved = False
            for k in range(4):
                for sgn in (1, -1):
                    trial = prm.copy(); trial[k] += sgn * stepv[k]
                    if not s_lo <= trial[0] <= s_hi or abs(trial[1]) > .12 * R: continue
                    f = cost(trial)[0]
                    if f < fbest - 1e-7: fbest = f; prm = trial; improved = True; break
            if not improved:
                stepv *= .5
                if stepv[0] < .002 * s0: break
        trials.append((fbest, prm))
    prm = min(trials, key=lambda q: q[0])[1]
    f, poke, gap, miss = cost(prm); s = prm[0]; t = prm[1:]
    co = co * s + t                           # at game scale on the reference head
    co, slim = slim_hair(co, C, R, head_bvh)
    unit = (co - C) / R                       # skull units
    set_coords(me, unit)
    for p in me.polygons: p.use_smooth = True
    source_tris = len(me.polygons)
    activate(obj); mod = obj.modifiers.new('Game mesh', 'DECIMATE'); mod.ratio = HAIR_TRIS / source_tris; mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    for p in me.polygons: p.use_smooth = True
    # long hair: what hangs below the chin is skinned to a second bone, which the game keeps with the chest
    # (SidAvatarBody), so it lies on the back when the head nods or turns instead of swinging out like a board
    u = coords(me); hang_arm = None
    if u[:, 2].min() < HANG_FROM - 1.2:          # (hair that reaches the shoulders or lower)
        wgt = smooth((HANG_FROM - u[:, 2]) / HANG_SPAN)
        for name, w in (('HairRoot', 1 - wgt), ('HairHang', wgt)):
            g = obj.vertex_groups.new(name=name); q = np.round(w, 2)
            for wv in np.unique(q):
                if wv > 0: g.add(np.where(q == wv)[0].tolist(), float(wv), 'REPLACE')
        bpy.ops.object.armature_add(); hang_arm = bpy.context.object; hang_arm.name = 'HairRig'
        bpy.ops.object.mode_set(mode='EDIT'); hang_arm.data.edit_bones.remove(hang_arm.data.edit_bones[0])
        b0 = hang_arm.data.edit_bones.new('HairRoot'); b0.head = Vector((0, 0, 0)); b0.tail = Vector((0, 0, .5)); b0.align_roll(Vector((0, 1, 0)))
        b1 = hang_arm.data.edit_bones.new('HairHang'); b1.head = Vector(HANG_PIVOT); b1.tail = Vector(HANG_PIVOT) + Vector((0, 0, .5)); b1.parent = b0; b1.align_roll(Vector((0, 1, 0)))
        bpy.ops.object.mode_set(mode='OBJECT')
        obj.parent = hang_arm; mod = obj.modifiers.new('Hang', 'ARMATURE'); mod.object = hang_arm
    src = fbx_of(folder); out = OUT / 'Hair' / hid; out.mkdir(parents=True, exist_ok=True)
    colour_path = out / (hid + '_color.png')
    if not dry or not colour_path.exists():
        cim, _ = load_pixels(src.with_suffix('.png'), 1024); cim.filepath_raw = str(colour_path); cim.file_format = 'PNG'; cim.save(); bpy.data.images.remove(cim)
        npath = src.with_name(src.stem + '_normal.png')
        if npath.exists():
            nim, _ = load_pixels(npath, 1024, colour=False); nim.filepath_raw = str(out / (hid + '_normal.png')); nim.file_format = 'PNG'; nim.save(); bpy.data.images.remove(nim)
    lit_material(obj, colour_path); obj.data.materials[0].name = hid + '_Mat'
    u = coords(me)
    row = {'id': hid, 'sex': sex, 'name': title, 'source': folder, 'facing': facing, 'escape': {k: round(v, 2) for k, v in escape.items()},
           'scale': round(float(s), 4), 'poke': round(poke, 3), 'gap': round(gap / R, 4), 'uncovered': round(miss, 3),
           'source_triangles': source_tris, 'triangles': len(me.polygons), 'vertices': len(me.vertices), 'hangs': hang_arm is not None, 'slim': slim,
           'boundsLo': [round(float(v), 3) for v in u.min(0)], 'boundsHi': [round(float(v), 3) for v in u.max(0)]}
    if not dry:
        bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True)
        if hang_arm: hang_arm.select_set(True); bpy.context.view_layer.objects.active = hang_arm
        else: bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.fbx(filepath=str(out / (hid + '.fbx')), **({**EXPORT, 'use_armature_deform_only': False} if hang_arm else {**EXPORT, 'object_types': {'MESH'}}))
    # on the reference head, at game scale, for the check renders and the thumbnail
    if hang_arm:
        obj.modifiers.clear(); obj.parent = None; bpy.data.objects.remove(hang_arm, do_unlink=True)
    set_coords(me, coords(me) * R + C)
    head_obj.hide_render = False
    c = (0, 0, C[2] - .15 * R)
    if thumbs: shoot(THUMBS / (hid + '.png'), (0, 0, C[2] - .35 * R), (.35, 1, .1), 4.7 * R, 320, 320, 40, True)
    for tag, d in (('front', (0, 1, .05)), ('side', (1, 0, .05)), ('back', (0, -1, .05)), ('quarter', (.7, .7, .3))):
        shoot(REPORT / (hid + '_' + tag + '.png'), c, d, 4.4 * R, 300, 300, 6)
    bpy.data.objects.remove(obj, do_unlink=True)
    print('HAIR', json.dumps(row), '%.0fs' % (time.time() - t0), flush=True)
    return row


# ------------------------------------------------------------------ main
if __name__ == '__main__':
    argv = [a for a in sys.argv[1:] if not a.startswith('--')]
    what = argv[0] if argv and argv[0] in ('bodies', 'hairs', 'all') else 'all'
    ids = [a for a in argv if a not in ('bodies', 'hairs', 'all')]
    dry = '--dry' in sys.argv; thumbs = '--nothumb' not in sys.argv
    manifest_path = OUT / 'closet_manifest.json'
    manifest = json.loads(manifest_path.read_text()) if manifest_path.exists() else {'height': HEIGHT, 'bodies': [], 'hairs': []}
    def put(kind, row):
        manifest[kind] = [r for r in manifest[kind] if r['id'] != row['id']] + [row]
        order = [b[0] for b in (BODIES if kind == 'bodies' else HAIRS)]
        manifest[kind].sort(key=lambda r: order.index(r['id']) if r['id'] in order else 999)
        if not dry: manifest_path.write_text(json.dumps(manifest, indent=1))
    if what in ('bodies', 'all'):
        for bid, sex, title, folder in BODIES:
            if ids and bid not in ids: continue
            put('bodies', prepare_body(bid, sex, title, folder, dry, thumbs))
    if what in ('hairs', 'all'):
        for sex in ('m', 'f'):
            todo = [h for h in HAIRS if h[1] == sex and (not ids or h[0] in ids)]
            if not todo: continue
            reset(); ref = reference_head(sex)
            lit_material(ref[0], fbx_of(REFERENCE[sex]).with_suffix('.png'))
            for hid, _, title, folder in todo: put('hairs', prepare_hair(hid, sex, title, folder, ref, dry, thumbs))
    print('DONE', flush=True)
