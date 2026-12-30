"""Prepare a complete character for the game: rig, colour masks, textures, tile picture.

A character is ONE dressed mesh with its hair on (a static, unrigged Meshy export in an A pose or a T pose) listed
in Tools/characters.json.  Nothing is swapped on it in the game: players pick a character and may change its
hair, skin and eye colour.  This script makes the export playable:

  rig     the mesh is scaled to the character's height and measured (chin line, crotch, each arm traced as
          rings of its own, the legs); it is skinned to the 22-bone humanoid the game's animations use,
          decimated to a game mesh with its original UVs, raised to a T pose for the bind and exported.
          Everything that belongs to the head - hair, beard, whatever hangs below the chin line - is rigid
          on the Head bone, so hair never stretches or sinks into the face.
          A T-pose export (arms straight out: told by its width) has its arms traced along their length
          instead, needs no cut at the armpits, and gets its tile picture after the rig with the arms lowered.
          Long hair (it hangs below the shoulder joints) is rigid on the head down to the chin line and goes
          over to the body below it, so it stays on the shoulders and the back when the head turns.
  mask    one texture marking skin (R), irises (G) and hair with beard and brows (B), so the game's shader
          (Sidney/Avatar) can recolour each without touching the clothes.

Output: Assets/Sidney/Avatars/Characters/<id> (FBX, textures), Assets/Sidney/Avatars/characters_manifest.json,
the tile picture in Assets/Sidney/Resources/Avatars/Thumbs, check renders in Reports/Sidney/Characters/prepared.
Then run SidneyHarbor.EditorTools.SidneyAvatars.Install in Unity (Docs/CHARACTER_CREATION.md).

    Toolchain/bpy-venv/Scripts/python.exe Tools/prepare_character.py [id ...] [--dry] [--nothumb]

Or with an installed Blender, no venv needed (SIDNEY_CHARACTER_SOURCE is the folder the sources are in, when it is not sourceRoot):

    blender -b --factory-startup -P Tools/prepare_character.py -- [id ...] [--dry] [--nothumb] [--notint]

(--notint leaves out the pictures in other colours: Tools/limit_masks.py --preview shows them after the mask is finished.)

Per-character settings in characters.json (all optional but id, name, source):
  outfit      the outfit's name, on its card in the character screen
  outfitOf    the id of the character this row is another outfit of (left out for the character itself)
  height      metres from the soles to the top of the hair (default 1.5; Alex is 1.45)
  turn        degrees to turn the export so it faces forward (default 180: Meshy exports face -Y)
  neck        chin line as a fraction of the height, when the measured one is wrong
  crotch      crotch height as a fraction of the height (skirts, long coats)
  armpit      armpit height as a fraction of the height
  hair        false: the character has no hair to recolour (bald, hat, hood)
  eyes        false: the irises cannot be recoloured
  hairNear    true: the hair is nearly the skin's colour (pale blonde); tell them apart by all their shades, not by one
  eyeZone     [x0, x1, z0, z1]: look for the whites of the eyes only this far either side of the middle and between these heights
              (grey locks beside the face are as pale), in fractions of the height
  hairFloor   fraction of the height below which nothing counts as hair (default: 0.15 under the chin line)
  triangles   size of the game mesh (default 30000)
  mend        how far off a mended triangle's colour has to be (default 0.3): less for dark clothes that are close in colour
              (black trousers' paint on a charcoal jacket)
  pose        "T" or "A", when the width of the export does not tell (default: wider than 0.62 of its height = T)
  longHair    true / false, when the measure is wrong (default: T pose and 3 % of the hair below the shoulder joints)
  lengths     where hair lies over clothes of its own colour (Tools/limit_masks.py explains it; read here for the rig too)
  hairEnds    read by Tools/complete_hair_masks.py (run it after this script): follow long hair's ends down the back

Then run Tools/complete_hair_masks.py: this script's mask misses hair painted in shades other than the one it measures.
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
sys.path.insert(0, str(Path(__file__).resolve().parent))
from mask_rules import lengths, streaks, whites

REGISTRY = ROOT / 'Tools/characters.json'
OUT = ROOT / 'Assets/Sidney/Avatars'
THUMBS = ROOT / 'Assets/Sidney/Resources/Avatars/Thumbs'
REPORT = ROOT / 'Reports/Sidney/Characters/prepared'
for d in (OUT / 'Characters', THUMBS, REPORT): d.mkdir(parents=True, exist_ok=True)
HEIGHT = 1.5             # metres; set per character
BODY_TRIS = 30000
HAIR_CONTRAST = .65      # the same numbers as _HairContrast and _HairShine in Sidney/Avatar (check renders use the shader's arithmetic)
HAIR_SHINE = .35
LUMA = np.array([.299, .587, .114])
EXPORT = dict(use_selection=True, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='OFF',
              add_leaf_bones=False, object_types={'MESH', 'ARMATURE'}, use_mesh_modifiers=False, use_armature_deform_only=True,
              bake_anim=False, path_mode='STRIP', primary_bone_axis='Y', secondary_bone_axis='X')


# ------------------------------------------------------------------ helpers
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory = str(ROOT / 'LocalToolData/Temp')

def activate(obj):
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); bpy.context.view_layer.objects.active = obj

def import_mesh(fbx, name, turn):
    """The export's meshes as one object, transforms applied, turned to face +Y (the game's forward after export)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(fbx))
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == 'MESH']
    if not meshes: raise RuntimeError('no mesh in ' + str(fbx))
    for o in new:
        if o.type == 'ARMATURE': raise RuntimeError(str(fbx) + ' is already rigged: supply the unrigged export (the game makes its own skeleton)')
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes: o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1: bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    for o in [o for o in new if o is not obj and o.name in bpy.data.objects and o.type != 'MESH']: bpy.data.objects.remove(o, do_unlink=True)
    activate(obj); bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM'); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.rotation_euler.z = math.radians(turn); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(obj.data.loops) != 3 * len(obj.data.polygons):
        bm = bmesh.new(); bm.from_mesh(obj.data); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(obj.data); bm.free()
    obj.name = name; obj.data.name = name
    return obj

def coords(me):
    co = np.empty(len(me.vertices) * 3, dtype=np.float64); me.vertices.foreach_get('co', co); return co.reshape(-1, 3)

def set_coords(me, co):
    me.vertices.foreach_set('co', np.asarray(co, dtype=np.float64).ravel()); me.update()

def triangles(me):
    t = np.empty(len(me.loops), dtype=np.int64); me.loops.foreach_get('vertex_index', t); return t.reshape(-1, 3)

def edges_of(tris):
    return np.unique(np.sort(np.concatenate([tris[:, [0, 1]], tris[:, [1, 2]], tris[:, [2, 0]]]), 1), axis=0)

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
    if not colour: im.colorspace_settings.name = 'Non-Color'; im.alpha_mode = 'CHANNEL_PACKED'      # (alpha is data: it must not scale the other channels)
    full = np.ones((h, w, 4), dtype=np.float32); full[:, :, :px.shape[2]] = px
    im.pixels.foreach_set(full.ravel()); im.filepath_raw = str(path); im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)

def picture(name, px):
    """A colour picture as an image in memory (what save_image writes, without the trip over the disk)."""
    h, w = px.shape[:2]; im = bpy.data.images.new(name, w, h)
    full = np.ones((h, w, 4), dtype=np.float32); full[:, :, :3] = px[:, :, :3]
    im.pixels.foreach_set(full.ravel()); im.update()
    return im

def sample(px, uv):
    h, w = px.shape[:2]
    x = np.clip((uv[:, 0] % 1.0 * w).astype(np.int64), 0, w - 1); y = np.clip((uv[:, 1] % 1.0 * h).astype(np.int64), 0, h - 1)
    return px[y, x, :3]

def smooth(t):
    t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)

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
    """Lightness, saturation and two hue ratios (log red/green, log blue/green) that shade leaves alone."""
    v = rgb.max(-1); s = (v - rgb.min(-1)) / np.maximum(v, 1e-4)
    a = np.log((rgb[..., 0] + .02) / (rgb[..., 1] + .02)); b = np.log((rgb[..., 2] + .02) / (rgb[..., 1] + .02))
    return v, s, a, b

def far(v, a, b, ref):
    """How far colours are from a reference (v, a, b): hue counts most, lightness least (shade and highlights).
    About 1 = the same paint, above 2.5 = another colour."""
    return np.sqrt(((a - ref[1]) / .13) ** 2 + ((b - ref[2]) / .16) ** 2 + (np.log((v + .03) / (ref[0] + .03)) / .55) ** 2)

def colour_points(v, a, b):
    """Colours as points whose distances are those of far(): two hue ratios and the lightness."""
    return np.stack([a / .13, b / .16, np.log(v + .03) / .55], -1)

class Palette:
    """How much of a sample of colours lies near a colour: a 3-D histogram of colour_points, softened once.  Two of
    them (the hair seen at the back of the head, the skin seen on the face) tell hair of several shades from skin
    where one reference colour each cannot: pale blonde on fair skin, sandy hair, roots darker than the lengths."""
    BIN = .25
    def __init__(self, pts):
        self.lo = pts.min(0); self.shape = tuple(int(q) for q in np.ceil((pts.max(0) - self.lo) / self.BIN) + 1)
    def index(self, pts):
        i = np.clip(((pts - self.lo) / self.BIN).astype(np.int64), 0, np.array(self.shape) - 1)
        return i[..., 0], i[..., 1], i[..., 2]
    def density(self, pts):
        h = np.zeros(self.shape); np.add.at(h, self.index(pts), 1.0); h /= max(1, len(pts))
        for ax in range(3):
            p = np.pad(h, [(1, 1) if i == ax else (0, 0) for i in range(3)])
            cut = lambda s: tuple(s if i == ax else slice(None) for i in range(3))
            h = (p[cut(slice(0, -2))] + 2 * p[cut(slice(1, -1))] + p[cut(slice(2, None))]) / 4
        return h

def studio(scene, w, h, samples=24, transparent=False):
    scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = samples; scene.cycles.use_denoising = False
    scene.render.threads_mode = 'FIXED'; scene.render.threads = int(os.environ.get('SIDNEY_RENDER_THREADS', 3))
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

def light_copy(obj, faces=250000):
    """A lighter copy of the full mesh for the check pictures (Blender hands the whole mesh to the renderer again for each of
    some thirty pictures).  Only pictures are taken of it: everything measured, masked and rigged is the full mesh."""
    pic = obj.copy(); pic.data = obj.data.copy(); bpy.context.scene.collection.objects.link(pic)
    if len(pic.data.polygons) > faces:
        activate(pic); mod = pic.modifiers.new('Picture', 'DECIMATE'); mod.ratio = faces / len(pic.data.polygons); bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.hide_render = True
    return pic

def shoot_bones(path, obj, arm, centre, direction, span, w, h):
    """A check picture of the skeleton inside the body: the body as pale glass, every bone a stick with a ball at
    its joint.  (Each joint must sit inside the part it moves.)"""
    H = HEIGHT; bm = bmesh.new()
    for b in arm.data.bones:
        head = arm.matrix_world @ b.head_local; tail = arm.matrix_world @ b.tail_local; d = tail - head
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=.011 * H, matrix=Matrix.Translation(head))
        if d.length > 1e-5:
            m = Matrix.Translation((head + tail) / 2) @ Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
            bmesh.ops.create_cone(bm, cap_ends=True, segments=8, radius1=.006 * H, radius2=.002 * H, depth=d.length, matrix=m)
    me = bpy.data.meshes.new('bones'); bm.to_mesh(me); bm.free()
    sticks = bpy.data.objects.new('bones', me); bpy.context.scene.collection.objects.link(sticks)
    mat = bpy.data.materials.new('bones'); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
    em = nt.nodes.new('ShaderNodeEmission'); em.inputs['Color'].default_value = (1, .12, 0, 1); out = nt.nodes.new('ShaderNodeOutputMaterial')
    nt.links.new(em.outputs['Emission'], out.inputs['Surface']); me.materials.append(mat)
    old = list(obj.data.materials); image = None
    for m0 in old:
        for nd in (m0.node_tree.nodes if m0 and m0.use_nodes else []):
            if nd.type == 'TEX_IMAGE' and nd.image and image is None: image = nd.image
    glass = bpy.data.materials.new('glass'); glass.use_nodes = True; nt = glass.node_tree; nt.nodes.clear()
    em = nt.nodes.new('ShaderNodeEmission'); clear = nt.nodes.new('ShaderNodeBsdfTransparent'); mix = nt.nodes.new('ShaderNodeMixShader'); out = nt.nodes.new('ShaderNodeOutputMaterial')
    if image: tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = image; nt.links.new(tex.outputs['Color'], em.inputs['Color'])
    mix.inputs[0].default_value = .3
    nt.links.new(clear.outputs[0], mix.inputs[1]); nt.links.new(em.outputs[0], mix.inputs[2]); nt.links.new(mix.outputs[0], out.inputs['Surface'])
    obj.data.materials.clear(); obj.data.materials.append(glass)
    bpy.context.scene.cycles.transparent_max_bounces = 16
    shoot(path, centre, direction, span, w, h, 8)
    obj.data.materials.clear()
    for m0 in old: obj.data.materials.append(m0)
    bpy.data.objects.remove(sticks, do_unlink=True); bpy.data.materials.remove(glass); bpy.data.materials.remove(mat)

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
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = colour_path if isinstance(colour_path, bpy.types.Image) else bpy.data.images.load(str(colour_path), check_existing=False)
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    if normal_path is not None and Path(normal_path).exists():          # (the game mesh's fine relief, as the game shows it)
        nrm = nt.nodes.new('ShaderNodeTexImage'); nrm.image = bpy.data.images.load(str(normal_path), check_existing=False); nrm.image.colorspace_settings.name = 'Non-Color'
        bump = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(nrm.outputs['Color'], bump.inputs['Color']); nt.links.new(bump.outputs['Normal'], bsdf.inputs['Normal'])
    obj.data.materials.clear(); obj.data.materials.append(mat)
    return mat

def vertex_colour_material(obj, rgb):
    """An unlit material showing a colour a vertex (landmark and label check renders)."""
    me = obj.data
    if 'dbg' in me.color_attributes: me.color_attributes.remove(me.color_attributes['dbg'])
    att = me.color_attributes.new('dbg', 'FLOAT_COLOR', 'POINT')
    att.data.foreach_set('color', np.c_[rgb, np.ones(len(rgb))].astype(np.float32).ravel())
    mat = bpy.data.materials.new('dbg'); mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
    an = nt.nodes.new('ShaderNodeAttribute'); an.attribute_name = 'dbg'; em = nt.nodes.new('ShaderNodeEmission'); out = nt.nodes.new('ShaderNodeOutputMaterial')
    nt.links.new(an.outputs['Color'], em.inputs['Color']); nt.links.new(em.outputs['Emission'], out.inputs['Surface'])
    me.materials.clear(); me.materials.append(mat)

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

def set_flag(me, name, values):
    """A number a vertex that survives cutting the mesh (bmesh keeps attributes)."""
    if name in me.attributes: me.attributes.remove(me.attributes[name])
    me.attributes.new(name, 'FLOAT', 'POINT').data.foreach_set('value', np.asarray(values, dtype=np.float32))

def get_flag(me, name):
    out = np.empty(len(me.vertices), dtype=np.float32); me.attributes[name].data.foreach_get('value', out); return out


# ------------------------------------------------------------------ measuring a body
def x_clusters(xs, gap):
    xs = np.sort(xs); cut = np.where(np.diff(xs) > gap)[0]
    starts = np.r_[0, cut + 1]; ends = np.r_[cut, len(xs) - 1]
    return [(xs[s], xs[e]) for s, e in zip(starts, ends)]

def band_of(co, z, half):
    return co[(co[:, 2] > z - half) & (co[:, 2] < z + half)]

class Slicer:
    """Horizontal outlines of the surface.  (Vertices alone will not do: flat cloth has triangles far larger than a
    slice is thick, and a slice through them looks like a gap.)"""
    def __init__(self, co, tris):
        self.co = co; self.tris = tris; tz = co[:, 2][tris]; self.lo = tz.min(1); self.hi = tz.max(1)
    def at(self, z):
        return slice_points(self.co, self.tris[(self.lo < z) & (self.hi > z)], z)

def measure(co, tris, cfg):
    """Landmarks of a character standing in an A pose, in metres (the mesh stands on z = 0, HEIGHT tall, facing +Y).
    Nothing here assumes a body type: the chin line is the narrowest place between the head and the shoulders, the
    crotch the highest place the legs are apart."""
    H = HEIGHT; L = {}; cut = Slicer(co, tris)
    zs = np.arange(.30, .86, .004) * H; w = np.full(len(zs), np.nan); wf = np.full(len(zs), np.nan); full = np.zeros(len(zs))
    for i, z in enumerate(zs):
        pts = cut.at(z)
        if not len(pts): continue
        full[i] = pts[:, 0].max() - pts[:, 0].min()
        mid = [c for c in x_clusters(pts[:, 0], .012 * H) if c[0] < 0 < c[1]]
        if mid: w[i] = mid[0][1] - mid[0][0]
        front = pts[pts[:, 1] > 0]                 # (the front half alone: without the hair that hangs behind the neck)
        mid = [c for c in x_clusters(front[:, 0], .012 * H) if c[0] < 0 < c[1]] if len(front) else []
        if mid: wf[i] = mid[0][1] - mid[0][0]
    # a T pose: the chin line is above the arms (below them the waist is a narrow place between two wide ones too)
    first = int(np.argmax(full)) + int(round(.03 / .004)) if full.max() > .62 * H else 0
    def narrowest(w):
        best = None
        for i in range(first, len(zs)):
            if np.isnan(w[i]) or np.nanmax(w[i:]) < 1.25 * w[i]: continue             # (wider above: the head)
            if not first and np.nanmax(w[:i + 1]) < 1.25 * w[i]: continue             # (wider below: the shoulders; in a T pose the arms are, just under the search)
            if best is None or w[i] < best[0]: best = (w[i], zs[i])
        return best
    best = narrowest(w)
    # long hair down the back and beside the neck leaves no narrow place in the whole outline: the front half has one
    if best is None or best[0] > .22 * H:
        seen = narrowest(wf)
        if seen is not None and (best is None or seen[0] < best[0]): best = seen
    if best is None and 'neck' not in cfg: raise RuntimeError('no chin line found between the head and the shoulders: set "neck" for this character in characters.json')
    L['neck_seen'] = float(best[1]) if best else 0.0
    L['neck'] = float(cfg['neck'] * H) if 'neck' in cfg else float(best[1])
    L['neck_width'] = float(best[0]) if best else 0.0
    crotch = None
    for z in np.arange(.8 * L['neck'], .08 * H, -.004 * H):
        pts = cut.at(z)
        if len(pts) < 8: continue
        cl = x_clusters(pts[:, 0], .012 * H)
        if len(cl) >= 2 and not any(c[0] < 0 < c[1] for c in cl) and any(c[1] < 0 for c in cl) and any(c[0] > 0 for c in cl): crotch = z; break
    L['crotch_seen'] = float(crotch) if crotch else 0.0
    L['crotch'] = float(cfg['crotch'] * H) if 'crotch' in cfg else float(np.clip(crotch if crotch else .45 * L['neck'], .25 * L['neck'], .65 * L['neck']))
    L['torso'] = L['neck'] - L['crotch']
    L['armpit_usual'] = float(cfg['armpit'] * H) if 'armpit' in cfg else L['neck'] - .45 * L['torso']
    # legs: the middle of each leg's own outline (the piece nearest the centre line: a hand may hang beside it) just
    # under the crotch, at the knee and at the ankle.  Under a skirt the legs are read where they first show apart
    # (below the hem): higher up the outline is the skirt's, and its middle is not the leg's.
    seen = L['crotch_seen'] if L['crotch_seen'] > 0 else L['crotch']
    for side, sign in (('Left', -1), ('Right', 1)):
        def centre(z):
            pts = cut.at(z); pts = pts[pts[:, 0] * sign > 0] if len(pts) else pts
            if len(pts) < 8: return (sign * .07 * H, 0.0)
            lo, hi = x_clusters(pts[:, 0] * sign, .012 * H)[0]
            leg = pts[(pts[:, 0] * sign >= lo) & (pts[:, 0] * sign <= hi)]
            return (sign * float(lo + hi) / 2, float((leg[:, 1].min() + leg[:, 1].max()) / 2))
        L[side + '_hip'] = centre(min(L['crotch'], seen) - .03 * H)
        L[side + '_ankle'] = centre(.055 * H); L[side + '_knee'] = centre(.5 * (L['crotch'] + .055 * H))
    # the head with its hair: a box
    head = co[co[:, 2] > L['neck'] + .02 * H]
    L['head_x'] = float((head[:, 0].min() + head[:, 0].max()) / 2); L['head_hw'] = float((head[:, 0].max() - head[:, 0].min()) / 2)
    L['head_y'] = float((head[:, 1].min() + head[:, 1].max()) / 2); L['head_hd'] = float((head[:, 1].max() - head[:, 1].min()) / 2)
    return L


# ------------------------------------------------------------------ skin, iris and hair masks
def masks(obj, L, colour_px, mask_size, notes, arm_label, cfg):
    """Mask image [mask_size, mask_size, 3]: R = skin, G = iris, B = hair (with beard and brows); the reference
    colours of each (sRGB, None when the character has none); and per vertex what is hair."""
    me = obj.data; co = coords(me); tris = triangles(me); uv = loop_uvs(me); H = HEIGHT
    n = len(co); zn = L['neck']; x, y, z = co[:, 0], co[:, 1], co[:, 2]
    loop_v = tris.ravel(); first = np.unique(loop_v, return_index=True)[1]
    vcol = np.zeros((n, 3)); vcol[loop_v[first]] = sample(colour_px, uv[first]); v, s, a, b = hsv_bits(vcol)
    adj = edges_of(tris)
    head = z > zn + .02 * H
    hw, hd, hy = L['head_hw'], L['head_hd'], L['head_y']
    face = head & (y > hy + .25 * hd) & (z < zn + .8 * (H - zn))
    # ---- eyes: on each side of the face the eye white marks the eye
    white = (v > .72) & (s < .15)
    boxes = {}; notes['eyes'] = {}
    if cfg.get('eyes', True):
        for side, sign in (('Left', -1), ('Right', 1)):
            sx = x * sign
            Wm = face & white & (sx > .08 * hw) & (sx < .8 * hw)
            if 'eyeZone' in cfg: ez = cfg['eyeZone']; Wm &= (sx > ez[0] * H) & (sx < ez[1] * H) & (z > ez[2] * H) & (z < ez[3] * H)
            if Wm.sum() < 8: notes['eyes'][side] = 'no eye white found'; continue
            p = co[Wm]; d = np.linalg.norm(p - np.median(p, 0), axis=1); p = p[d < 2.5 * max(np.median(d), 1e-6)]     # (not a highlight in the hair)
            lo = np.percentile(p, 3, 0); hi = np.percentile(p, 97, 0)
            boxes[side] = ((lo + hi) / 2 * [sign, 1, 1], (hi[0] - lo[0]) / 2, (hi[2] - lo[2]) / 2)
            notes['eyes'][side] = {'centre': [round(float(q) / H, 4) for q in (lo + hi) / 2], 'half': [round(float((hi[0] - lo[0]) / 2 / H), 4), round(float((hi[2] - lo[2]) / 2 / H), 4)]}
        # a face is symmetric: both eyes take the mirrored average of the two readings (or the one that could be read)
        if boxes:
            centre = np.mean([bx[0] for bx in boxes.values()], 0); rx = max(bx[1] for bx in boxes.values()); rz = max(bx[2] for bx in boxes.values())
            rx = max(rx, .5 * rz); rz = max(rz, .5 * rx)
            L['eye'] = [float(q) for q in centre]; L['eye_rx'] = float(rx); L['eye_rz'] = float(rz); L['eye_r'] = float(max(rx, rz))
            notes['eyes']['used'] = {'centre': [round(float(q) / H, 4) for q in centre], 'half': [round(rx / H, 4), round(rz / H, 4)], 'read': len(boxes)}
    def in_eye_ellipse(sign, k):
        ex, ey, ez = L['eye']
        return face & ((((x - sign * ex) / (k * L['eye_rx'])) ** 2 + ((z - ez) / (k * L['eye_rz'])) ** 2) < 1) & (x * sign > 0)
    near_eye = np.zeros(n, bool)
    if 'eye' in L:
        for sign in (-1, 1): near_eye |= in_eye_ellipse(sign, 1.25)
    # ---- the skin's own colour: between and under the eyes (nose, cheeks), or the middle of the face
    if 'eye' in L:
        ex, ey, ez = L['eye']; er = L['eye_r']
        zone = face & ~near_eye & (np.abs(x) < .75 * abs(ex)) & (z > ez - 1.6 * er) & (z < ez + .6 * er)
    else: zone = face & (np.abs(x) < .4 * hw) & (z > zn + .2 * (H - zn)) & (z < zn + .5 * (H - zn))
    zone &= ~white & (v > .12)
    if zone.sum() < 30: raise RuntimeError('no face found to read the skin colour from')
    skin0 = (float(np.median(v[zone])), float(np.median(a[zone])), float(np.median(b[zone])))
    zone &= far(v, a, b, skin0) < 2.0             # (without a moustache, a nostril, a freckle)
    skin0 = (float(np.median(v[zone])), float(np.median(a[zone])), float(np.median(b[zone]))); s0 = float(np.median(s[zone]))
    d_skin = far(v, a, b, skin0)
    # the eye itself: its white, and the iris, pupil and lashes - everything that is not skin, followed along the
    # surface from the middle of the eye and never far beyond the white (so not a brow, not a lock of hair beside it)
    eye = np.zeros(n, bool)
    if 'eye' in L:
        for sign in (-1, 1):
            core = in_eye_ellipse(sign, .7) & ~white & (d_skin > 2.6)
            inner = grow(core, in_eye_ellipse(sign, 1.6) & ~white & (d_skin > 2.2), adj)
            eye |= inner | (in_eye_ellipse(sign, 1.3) & white)
        # The inside of the eye, clear of the line drawn round it: where an iris can be.  That line is as dark as a dark
        # iris, and its soft edge against the skin has every colour in between: only its place tells it apart - it
        # lies against the skin of the lids, the iris does not.  So: what is further from real skin (not the grey shade
        # on the eye white, which is nearly skin's colour but has none of its warmth) than the line is thick.
        from mathutils import kdtree
        near = np.zeros(n, bool)
        for sign in (-1, 1): near |= in_eye_ellipse(sign, 2.2)
        lids = np.where(near & ~eye & (d_skin < 1.6) & (s > .55 * s0))[0]
        iris_zone = np.zeros(n, bool)
        if len(lids) > 20:
            tree = kdtree.KDTree(len(lids))
            for i, vi in enumerate(lids): tree.insert(co[vi], i)
            tree.balance()
            line = float(cfg.get('eyeLine', .12)) * L['eye_r']
            for vi in np.where(eye)[0]:
                if tree.find(co[vi])[2] > line: iris_zone[vi] = True
        for _ in range(2):                         # (and a rim round it: the texture draws the exact edge)
            more = eye.copy(); more[adj[eye[adj[:, 0]], 1]] = True; more[adj[eye[adj[:, 1]], 0]] = True; eye = more & face
    else: iris_zone = np.zeros(n, bool)
    notes['eye_vertices'] = int(eye.sum())
    # ---- hair: the colour that covers the top and back of the head and is not skin
    crown = head & (z > zn + .5 * (H - zn)) & (y < hy)
    not_skin = crown & (d_skin > 2.6)
    has_hair = bool(cfg.get('hair', True)) and not_skin.sum() > .3 * max(1, crown.sum())
    hair = np.zeros(n, bool); hair0 = None; d_hair = np.full(n, 99.0); palette = False; Dh = Ds = pal = None
    if not has_hair and cfg.get('hair', True) and crown.sum() > 200:
        # Hair near the skin's own colour (sandy hair on fair skin): the crown itself says what colour the hair is,
        # and the hair is then told from the skin by the two palettes (below).
        c0 = (float(np.median(v[crown])), float(np.median(a[crown])), float(np.median(b[crown])))
        near = crown & (far(v, a, b, c0) < 2.0) & (d_skin > .8)
        if near.sum() > .3 * crown.sum(): not_skin = near; has_hair = palette = True
    if has_hair:
        hair0 = (float(np.median(v[not_skin])), float(np.median(a[not_skin])), float(np.median(b[not_skin])))
        keep = not_skin & (far(v, a, b, hair0) < 2.0)
        hair0 = (float(np.median(v[keep])), float(np.median(a[keep])), float(np.median(b[keep])))
        S = np.array([skin0[1] / .13, skin0[2] / .16, math.log(skin0[0] + .03) / .55])
        axis = np.array([hair0[1] / .13, hair0[2] / .16, math.log(hair0[0] + .03) / .55]) - S; span2 = float(axis @ axis)
        notes['hair_from_skin'] = round(math.sqrt(span2), 2)
        if span2 < 1.2 ** 2 and not cfg.get('hairNear'): has_hair = palette = False; hair0 = None; notes['hair'] = 'the hair is the colour of the skin: it cannot be told apart to recolour'
        elif span2 < 2.5 ** 2: palette = True
    if has_hair:
        def between(vv, aa, bb):
            """Where a colour lies from the skin's (0) to the hair's (1), and how far off that line it is.  A beard
            lighter than the hair, brows darker than it and the soft edge of a hairline all lie ON the line; lips,
            blush, cloth and metal lie off it."""
            q = np.stack([aa / .13, bb / .16, np.log(vv + .03) / .55], -1) - S
            f = (q @ axis) / span2
            return f, np.sqrt(np.maximum((q * q).sum(-1) - f * f * span2, 0))
        d_hair = far(v, a, b, hair0)
        fv, offv = between(v, a, b)
        family = (fv > .32) & (fv < 2.4) & (offv < 2.2) & ~eye
        # everything of the hair's family on the head (beard, moustache and brows too); a beard may reach a little below
        # the chin line; and what hangs lower than that is followed along the surface only over paint that is clearly
        # the hair's own, never below the floor
        floor = float(cfg['hairFloor'] * H) if 'hairFloor' in cfg else zn - .15 * H
        # The back of the head is hair whatever its colours.  Where a good part of it does not pass for the one hair
        # colour (pale lengths under darker roots, highlights near the skin's colour), one colour cannot say what
        # is hair: the palettes do.
        back = head & (y < hy - .2 * hd) & (z > zn + .3 * (H - zn))
        outside = float((~family[back]).mean()) if back.sum() > 200 else 0.0; notes['hair_outside_one_colour'] = round(outside, 3)
        if outside > .08: palette = True
        if 'hairPalette' in cfg: palette = bool(cfg['hairPalette'])
        if palette and back.sum() > 200:
            notes['hair_by_palette'] = True
            Q = colour_points(v, a, b); pal = Palette(Q)
            neck_front = (z < zn + .02 * H) & (z > zn - .04 * H) & (y > 0) & (np.abs(x) < .04 * H) & (d_skin < 3.0)       # (skin in shade)
            Dh = pal.density(Q[back & ~white]); Ds = pal.density(Q[zone | neck_front])
            ix = pal.index(Q); lh = Dh[ix]; ls = Ds[ix]
            hair_col = (lh > ls) & (lh > .02 * Dh.max()) & ~eye
            # what is joined to the hair at the back of the head, or is plainly not skin (the brows); a shadow on a
            # cheek may have one of the hair's colours too, and is neither
            on_head = grow((back | (head & (d_skin > 2.6))) & hair_col, hair_col & head, adj)
            # a patch of the head that looks like skin but is cut off from the face by hair is a pale strand: hair too
            cand = head & (d_skin < 2.6) & ~on_head & ~white & ~eye & (v > .2 * skin0[0])
            on_head |= cand & ~grow(zone & cand, cand, adj)
            # the lengths of long hair have shades the back of the head does not show (pale ends under darker roots):
            # the palette of all the hair on the head has them, and with it the hair is followed down
            Dh = pal.density(Q[on_head]); lh = Dh[ix]; hair_col = (lh > ls) & (lh > .02 * Dh.max()) & ~eye
            hair = grow(on_head, on_head | (hair_col & (z > floor)), adj)
            # Pale strands in the lengths down the back have the skin's own colours: one that lies between hair on both
            # sides is hair.  (A closing along the surface: the hair spreads half a strand's width over light-coloured
            # surface behind the body; where that front still faces more light surface - the back of a cardigan - it is
            # taken back again, ring by ring.  Dark cloth between the tips of the curls is never light: left alone.)
            e_med = float(np.median(np.linalg.norm(co[adj[::97, 0]] - co[adj[::97, 1]], axis=1)))
            rings = int(np.clip(math.ceil(.014 * H / max(e_med, 1e-6)), 2, 40))
            light = ((lh > .02 * Dh.max()) | (ls > .02 * Ds.max())) & ~eye
            region = light & ~head & (z > floor) & (y < -.02 * H) & (arm_label == 0)
            filled = hair.copy()
            for _ in range(rings):
                more = filled.copy(); more[adj[filled[adj[:, 0]], 1]] = True; more[adj[filled[adj[:, 1]], 0]] = True
                filled = hair | (more & region)
            for _ in range(rings):
                left = region & ~filled; front = np.zeros(n, bool)
                front[adj[left[adj[:, 0]], 1]] = True; front[adj[left[adj[:, 1]], 0]] = True
                filled &= ~front | hair
            notes['hair_strands_closed'] = int((filled & ~hair).sum()); hair = filled
            if '--trace' in sys.argv:
                Dz = pal.density(Q[zone]); lz = Dz[ix]
                regions = {'back lengths': ~head & (y < -.05 * H) & (z > floor) & (z < zn) & (np.abs(x) < .1 * H), 'neck front': neck_front,
                           'hands': (arm_label > 0) & (np.abs(x) > .3 * H), 'sleeves': (arm_label > 0) & (np.abs(x) > .15 * H) & (np.abs(x) < .25 * H), 'face zone': zone, 'head hair': on_head}
                for nm, sel in regions.items():
                    if sel.sum() == 0: print('TRACE', nm, 'empty'); continue
                    print('TRACE %-13s n %7d  hair_col %.2f  lh>ls %.2f  lh>face-only %.2f  lh>2%% %.2f  ls>2%% %.2f  d_skin med %.2f  rgb %s' % (
                        nm, sel.sum(), hair_col[sel].mean(), (lh > ls)[sel].mean(), (lh > lz)[sel].mean(), (lh > .02 * Dh.max())[sel].mean(), (ls > .02 * Ds.max())[sel].mean(),
                        float(np.median(d_skin[sel])), np.round(np.median(vcol[sel], 0), 2)), flush=True)
        else:
            palette = False; on_head = family & head
            hair = grow(on_head, on_head | (family & (z > zn - .03 * H)) | ((d_hair < 1.5) & ~eye & (z > floor)), adj)
        # no beard ("beard": false): what is of the hair's colours on the lower face and not joined to the hair beside
        # it - the line of the mouth, the lips, a nostril - is not hair either, so the hair's colour leaves it alone
        if not cfg.get('beard', True) and 'eye' in L:
            ex, ey, ez = L['eye']
            low_face = (y > hy + .25 * hd) & (z < ez - 1.0 * L['eye_rz']) & (np.abs(x) < abs(ex) + 3 * L['eye_rx'])
            hair = grow(hair & ~low_face, hair, adj)
        if 'lengths' in cfg:                       # (hair on a coat of its own colour: place tells them apart)
            decided, there = lengths(co, H, cfg['lengths']); hair = np.where(decided, there, hair)
        notes['hair_below_chin'] = int((hair & ~head).sum())
        if '--trace' in sys.argv:
            print('TRACE skin0', np.round(skin0, 3), 'hair0', np.round(hair0, 3), 'apart', notes['hair_from_skin'], 'hair verts', int(hair.sum()))
    notes['hair_vertices'] = int(hair.sum())
    # ---- skin: the head by colour; the body by growing over skin-coloured surface from the hands, bare legs and the
    # neck, never across an edge along which the texture stops looking like skin (cuffs, hems, watch straps)
    head_skin = head & (d_skin < 2.6) & ~hair & ~white & ~eye & (v > .2 * skin0[0])
    if palette:
        # a patch of the head that looks like skin but is cut off from the face by hair is a highlight in the hair
        face_skin = grow(zone & head_skin, head_skin, adj); hair |= head_skin & ~face_skin; head_skin = face_skin
        notes['hair_vertices'] = int(hair.sum())
    tight = (d_skin < 1.7) & (s > .55 * s0) & (v > .4 * skin0[0]) & ~hair
    # (skin is told by its palette too: cloth of nearly the skin's colour - a cream cardigan on fair skin - is not in it)
    if palette: tight &= (ls > lh) & (ls > .02 * Ds.max())
    t = np.array([.25, .5, .75]); blocked = []
    for i, j in ((0, 1), (1, 2), (2, 0)):
        ua = uv[i::3]; ub = uv[j::3]; okk = np.ones(len(tris), bool)
        for tt in t:
            cv, cs, ca, cb = hsv_bits(sample(colour_px, ua * (1 - tt) + ub * tt))
            okk &= (far(cv, ca, cb, skin0) < 2.0) & (cs > .45 * s0)
        blocked.append(np.sort(np.c_[tris[~okk, i], tris[~okk, j]], 1))
    blocked = np.unique(np.concatenate(blocked), axis=0)
    key = adj[:, 0] * n + adj[:, 1]; edge_ok = ~np.isin(key, blocked[:, 0] * n + blocked[:, 1])
    seed = head_skin & (z < zn + .07 * H)
    hands = tight & (arm_label > 0)
    legs_zone = (z < L['crotch'] + .03 * H) & tight
    leg_lab = components(legs_zone, adj[edge_ok])
    ids, counts = np.unique(leg_lab[leg_lab >= 0], return_counts=True)
    legs = np.isin(leg_lab, ids[counts >= max(60, int(.0015 * n))])        # (bare skin, not a buckle or a stripe of its colour)
    body_skin = grow(seed | hands | legs, (tight & ~head) | seed, adj, edge_ok)
    skin = head_skin | (head & eye) | (body_skin & ~head)       # (round the eyes the texture decides, texel by texel)
    notes['skin_vertices'] = int(skin.sum()); notes['hand_skin'] = int(hands.sum()); notes['leg_skin'] = int(legs.sum())
    # ---- per texel: the region from the vertices (a little generous where skin meets hair), the exact edge from the
    # texture
    def wider(m, rings):
        for _ in range(rings):
            more = m.copy(); more[adj[m[adj[:, 0]], 1]] = True; more[adj[m[adj[:, 1]], 0]] = True; m = more
        return m
    skin_zone = skin | (wider(skin & head, 2) & hair); hair_zone = hair | (wider(hair, 2) & skin)
    baked = bake_vertex_colour(obj, np.c_[skin_zone.astype(float), eye.astype(float), hair_zone.astype(float)], mask_size)
    k = colour_px.shape[0] // mask_size
    small = colour_px[:, :, :3].reshape(mask_size, k, mask_size, k, 3).mean((1, 3)) if k > 1 else colour_px[:, :, :3]
    tv, ts, ta, tb = hsv_bits(small)
    td_skin = far(tv, ta, tb, skin0)
    skin_like = smooth((3.0 - td_skin) / .8) * smooth((tv - .15 * skin0[0]) / (.1 * skin0[0]))
    # the beard and moustache: the hair on the front of the face below the eyes.  They get a channel of their own, so
    # the game can colour a beard apart from the hair (the brows stay with the hair).
    beard = np.zeros(n, bool)
    if has_hair and cfg.get('beard', True) and 'eye' in L:
        ex, ey, ez = L['eye']
        top = float(cfg['beardTop'] * H) if 'beardTop' in cfg else ez - 1.0 * L['eye_rz']
        beard = hair & (y > hy + .25 * hd) & (z < top) & (np.abs(x) < abs(ex) + 3 * L['eye_rx'])
    baked2 = bake_vertex_colour(obj, np.c_[wider(beard, 1).astype(float), iris_zone.astype(float), np.zeros(n)], mask_size)
    in_eye = smooth((baked[:, :, 1] - .35) / .3); in_iris = smooth((baked2[:, :, 1] - .35) / .3)
    # the white of the eye and its grey shade under the lid are never skin (very light skin is close to white)
    sclera = np.maximum(smooth((tv - .62) / .1) * smooth((.17 - ts) / .07), smooth((tv - .78) / .08) * smooth((.3 - ts) / .1))
    grey = np.maximum(sclera, smooth((tv - .3) / .1) * smooth((.2 - ts) / .08))        # (and its darker shade under the lid)
    lid = smooth((2.0 - td_skin) / .6)             # (only what is plainly the lid: a pale glint low in the iris is iris)
    # the iris: the inside of the eye that is neither the eye white, the highlight, the lid nor the black of the pupil
    iris_t = in_iris * (1 - grey) * (1 - lid * smooth((tv - .45 * skin0[0]) / .1)) * smooth((tv - .05) / .04)
    if not eye.any(): iris_t *= 0
    hair_t = np.zeros_like(iris_t); beard_t = np.zeros_like(iris_t); main = np.zeros(iris_t.shape, bool)
    if has_hair:
        tf, toff = between(tv, ta, tb)
        if palette:
            # where the hair is the vertices have said: in it every texel is hair but what is plainly of the skin's palette
            tix = pal.index(colour_points(tv, ta, tb)); tlh = Dh[tix]; tls = Ds[tix]
            skin_here = smooth((tls / (tlh + tls + 1e-12) - .5) / .25) * smooth(tls / (.02 * Ds.max()))
            # (and only where the skin's region reaches: a pale glint deep in the hair is hair)
            hair_t = (smooth((baked[:, :, 2] - .25) / .4) * (1 - skin_here * smooth((baked[:, :, 0] - .25) / .4)) * (1 - in_eye)).astype(np.float32)
            main = hair_t > .9
        else:
            hair_t = smooth((baked[:, :, 2] - .25) / .4) * smooth((tf - .22) / .2) * smooth((2.6 - toff) / .8) * (1 - in_eye)
            main = (hair_t > .9) & (tf > .8) & (tf < 1.2)          # (the hair itself, not a paler beard or darker brows)
    everything_hairy = hair_t.copy()
    skin_t = smooth((baked[:, :, 0] - .25) / .4) * skin_like * (1 - iris_t) * (1 - everything_hairy) * (1 - sclera)
    if beard.sum() > 40:
        zone_t = smooth((baked2[:, :, 0] - .3) / .4)
        if int((everything_hairy * zone_t > .5).sum()) > 500 * (mask_size / 1024) ** 2:
            beard_t = everything_hairy * zone_t; hair_t = everything_hairy * (1 - zone_t); main &= zone_t < .5
    notes['beard_vertices'] = int(beard.sum()); notes['beard_texels'] = int((beard_t > .5).sum())
    # RGB = skin, iris, hair; alpha = 1 - beard (an image without alpha reads as "no beard")
    out = np.zeros((mask_size, mask_size, 4), np.float32); out[:, :, 0] = skin_t; out[:, :, 1] = iris_t; out[:, :, 2] = hair_t; out[:, :, 3] = 1 - beard_t
    def ref(weight):
        return [float(np.median(small[:, :, i][weight])) for i in range(3)]
    w = skin_t > .9
    skin_ref = ref(w) if w.sum() > 60 else [float(q) for q in np.median(vcol[zone], 0)]
    # The iris colour the game measures a chosen colour against is the LIGHTER part of the iris when it has two (a dark
    # disc with a bright crescent, as cartoon eyes have): the crescent takes the chosen colour, the disc a deep shade
    # of it.  (Split where the two groups part best; one even group is all one colour.)
    iris_px = iris_t > .8; eye_ref = None
    if iris_px.sum() > 40:
        lum = small @ LUMA.astype(np.float32); q = np.sort(lum[iris_px]); best = None; light = iris_px
        for cut in np.linspace(q[int(.1 * len(q))], q[int(.9 * len(q))], 40):
            lo_part = q[q < cut]; hi_part = q[q >= cut]
            if len(lo_part) < .08 * len(q) or len(hi_part) < .08 * len(q): continue
            score = len(lo_part) * len(hi_part) * (hi_part.mean() - lo_part.mean()) ** 2
            if best is None or score > best[0]: best = (score, cut, float(lo_part.mean()), float(hi_part.mean()))
        if best and best[3] - best[2] > .3 * best[3]:
            light = iris_px & (lum >= best[1]); notes['iris_split'] = [round(float(q), 3) for q in (best[2], best[1], best[3])]
        eye_ref = ref(light)
        # where the iris runs right up to the line round the eye: what is there with the iris's own strong colour, and
        # lighter than the line, is iris too (the line's soft edge against the skin is pale and weak in colour)
        dark = best[2] if best and best[3] - best[2] > .3 * best[3] else .5 * float(np.median(q))
        edge = in_eye * (1 - in_iris) * (1 - grey) * (1 - lid) * smooth((ts - .5) / .15) * smooth((lum - 1.5 * dark) / max(1e-4, .8 * dark))
        iris_t = np.maximum(iris_t, edge)
        skin_t = smooth((baked[:, :, 0] - .25) / .4) * skin_like * (1 - iris_t) * (1 - everything_hairy) * (1 - sclera)
        out[:, :, 0] = skin_t; out[:, :, 1] = iris_t
    hair_ref = ref(main) if has_hair and main.sum() > 60 else None
    beard_ref = ref(beard_t > .9) if (beard_t > .9).sum() > 60 else None
    if not cfg.get('skin', True): out[:, :, 0] = 0          # ("skin": false - the skin keeps its own colour)
    notes['iris_texels'] = int(iris_px.sum()); notes['hair_texels'] = int((hair_t > .5).sum()); notes['skin_texels'] = int((skin_t > .5).sum())
    # The hair FOR THE RIG, with its shade: below the chin the undersides of the locks and the clefts between them are
    # painted darker than hair is taken to be above (they are not recoloured: a dark cleft stays dark), but they are
    # hair, and where a lock rests on a sleeve they must not be weighted as arm.  So: what is of the hair's own hue,
    # however dark, and lies within a lock's thickness of hair, along the surface.  (Never further: dark clothes
    # under dark hair stay clothes.)
    wide = hair.copy()
    if has_hair:
        if palette: shade = (lh > ls) & (lh > .004 * Dh.max())
        else: shade = (np.sqrt(((a - hair0[1]) / .13) ** 2 + ((b - hair0[2]) / .16) ** 2 + (np.log((v + .03) / (hair0[0] + .03)) / 1.1) ** 2) < 3.0) | (v < .08)
        shade &= (d_skin > 2.6) & ~eye & ~skin & (z > max(floor, L['crotch'] + .05 * H)) & (z < zn + .03 * H)
        e_med = float(np.median(np.linalg.norm(co[adj[::97, 0]] - co[adj[::97, 1]], axis=1)))
        for _ in range(int(np.clip(math.ceil(.035 * H / max(e_med, 1e-6)), 2, 60))):
            more = wide.copy(); more[adj[wide[adj[:, 0]], 1]] = True; more[adj[wide[adj[:, 1]], 0]] = True
            wide = hair | (more & shade)
        if 'lengths' in cfg: wide = np.where(decided, there, wide)
        notes['hair_shade_vertices'] = int((wide & ~hair).sum())
    # What place and colour say together ("streaks", "whites" in characters.json; the mask itself gets the same from
    # Tools/limit_masks.py).  The rig needs it here: an unseen lock beside an arm passes for the body, and a white shirt
    # taken for silver hair hides the sleeves; either way the shoulder joint would end up out at the elbow.
    if has_hair and 'streaks' in cfg:
        plain = np.c_[np.zeros((n, 3)), np.ones(n)]; plain[:, 1] = eye
        lock = streaks(co, H, vcol, plain, cfg['streaks']); notes['streak_vertices'] = int((lock & ~hair).sum()); hair = hair | lock; wide = wide | lock
    if has_hair and 'whites' in cfg:
        shirt = whites(co, H, vcol, cfg['whites']); notes['shirt_vertices'] = int((hair & shirt).sum()); hair = hair & ~shirt
        # (the shirt's folds, darker: patches of "hair" that hang on nothing above the shoulders)
        lab = components(hair, adj); top = np.zeros(lab.max() + 2); np.maximum.at(top, lab[hair], z[hair])
        hair = hair & (top[lab] > zn + .02 * H); wide = wide & hair
    return out, skin_ref, eye_ref, hair_ref, beard_ref, small, hair, wide


def tinted(small, mask, refs, skin=None, eye=None, hair=None, beard=None):
    """The arithmetic of the game's shader (Sidney/Avatar) on the texture, for check renders.  sRGB in and out."""
    c = small.astype(np.float64).copy(); m = mask.astype(np.float64)
    if skin is not None and refs['skin']:
        t = np.clip(c * np.array(skin) / np.maximum(np.array(refs['skin']), .08), 0, 1)
        c = c + (t - c) * m[:, :, 0:1]
    luma = c @ LUMA
    if eye is not None and refs['eye']:
        t = np.clip(np.array(eye) * np.clip(luma / max(float(np.array(refs['eye']) @ LUMA), .06), 0, 2.4)[:, :, None], 0, 1)
        c = c + (t - c) * m[:, :, 1:2]
    for chosen, key, weight in ((hair, 'hair', m[:, :, 2:3]), (beard, 'beard', 1 - m[:, :, 3:4])):
        if chosen is None or not refs.get(key): continue
        l = np.clip(luma / max(float(np.array(refs[key]) @ LUMA), .05), .05, 4.0) ** HAIR_CONTRAST
        t = np.clip(np.array(chosen) * np.minimum(l, 1)[:, :, None] + (1 - np.array(chosen)) * (np.clip(l - 1, 0, 1) * HAIR_SHINE)[:, :, None], 0, 1)
        c = c + (t - c) * weight
    return c.astype(np.float32)


# ------------------------------------------------------------------ the simplified mesh's texture
def vertex_paint(me, px):
    """Where in the texture each vertex is painted (at one of its corners), and the colour there."""
    loop_v = triangles(me).ravel(); used, first = np.unique(loop_v, return_index=True); uv = np.zeros((len(me.vertices), 2)); uv[used] = loop_uvs(me)[first]
    return uv, sample(px, uv)

def mend_texture(obj, src_co, src_uv, src_col, px, off=.3):
    """Simplifying the mesh lets some triangles run across the edge of their patch of the texture: they show a sliver of
    whatever is painted beside it (a streak of skin on the back of a jacket).  A triangle that shows a colour the full mesh has
    nowhere near takes one point of the cloth that is really there instead.  Places of several colours (an eye, a flower) are left as
    they are.  Returns how many were mended."""
    from mathutils import kdtree
    me = obj.data; co = coords(me); tris = triangles(me); uv = loop_uvs(me).reshape(-1, 3, 2).copy()
    tree = kdtree.KDTree(len(src_co))
    for i, q in enumerate(src_co): tree.insert(q, i)
    tree.balance()
    at_v = np.array([src_col[[k for _, k, _ in tree.find_n(q, 4)]].mean(0) for q in co])
    bary = np.array([(a, b, 8 - a - b) for a in range(9) for b in range(9 - a)]) / 8.0
    shown = sample(px, np.einsum('kb,nbd->nkd', bary, uv).reshape(-1, 2)).reshape(len(tris), len(bary), 3)
    gap = np.abs(shown[:, :, None] - at_v[tris][:, None]).sum(-1).min(2)            # (a first look, against the corners only)
    mended = 0; size = float(np.ptp(src_co[:, 2]))
    for i in np.where((gap > .3).mean(1) > .04)[0]:
        near = set()
        for q in bary[::2]:                                          # (the cloth itself, not the trousers just under the jacket)
            found = tree.find_n(q @ co[tris[i]], 8); near.update(k for _, k, far in found if far <= max(1.5 * found[0][2], .003 * size))
        near = np.array(sorted(near)); true = src_col[near]; middle = np.median(true, 0)
        foreign = np.abs(shown[i][:, None] - true[None]).sum(-1).min(1) > off
        other = np.abs(np.median(shown[i], 0) - middle).sum() > off             # (a dark patch of trousers on a grey jacket)
        if (foreign.mean() < .04 and not other) or (np.abs(true - middle).sum(1) > .5).mean() > .25: continue
        uv[i] = src_uv[near[np.argmin(np.abs(true - middle).sum(1))]]; mended += 1
    me.uv_layers.active.data.foreach_set('uv', uv.ravel()); me.update()
    return mended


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
    """Some exports join each upper arm to the side of the body (a neck of surface from the forearm up to the armpit),
    so a raised arm would drag a web of chest with it.  Where that is so, cut each arm free along that neck, from where
    it already hangs apart up to the armpit, and close both cut faces.  An arm that hangs free up to its armpit needs
    no cut.  Returns True when both arms are free."""
    H = HEIGHT; me = obj.data; done = {}
    co = coords(me); tris = triangles(me)
    usual = L['armpit_usual']
    free = {sd: bool(chains[sd]['seen_top'] >= usual - .07 * H) for sd in ('Left', 'Right')}
    notes['arms_seen_top'] = {sd: round(chains[sd]['seen_top'] / H, 4) for sd in free}
    if all(free.values()):
        notes['arm_cut'] = {sd: {'free_already': True, 'seen_top': round(chains[sd]['seen_top'] / H, 4)} for sd in free}
        return True
    # both arms are measured first: they mirror each other, so one line and one armpit height serve both
    z0 = min(chains[sd]['seen_top'] for sd in ('Left', 'Right')) - .02 * H
    tops = []; pool = []
    for side, sign in (('Left', -1), ('Right', 1)):
        rows = []
        for z in np.arange(z0, L['neck'] - .1 * L['torso'], .004 * H):
            pinch = find_pinch(slice_points(co, tris, z), sign)
            rows.append((z, np.nan, 9, 0) if pinch is None else (z, pinch[0], pinch[1], pinch[2]))
        rows = np.array(rows)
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
        # the armpit: the higher of the two readings, never far from where an armpit is
        apex = float(np.clip(max(tops) + .002 * H, usual - .25 * L['torso'], usual + .03 * H))
        pts = np.concatenate(pool)
        if len(pts) >= 6:
            b, a = np.polyfit(pts[:, 0], pts[:, 1], 1)                   # distance out = a + b * height
            if not -.65 < b < .08: b = -.25; a = float(np.median(pts[:, 1] - b * pts[:, 0]))
            line = (float(a), float(b), float(np.median(pts[:, 3])))
    for side, sign in (('Left', -1), ('Right', 1)):
        if free[side]: done[side] = {'free_already': True}; continue
        try:
            if line is None: raise RuntimeError('no neck between arm and body was found')
            a, b = line[0], line[1]
            co = coords(me); tris = triangles(me); m = len(tris); n = len(co)
            cen = co[tris].mean(1); u = cen[:, 0] * sign
            # (an earlier cut renumbered the vertices: trace the arms again)
            if any('cut_edges' in d for d in done.values()): chains, label = arm_chains(co, edges_of(tris), L, {})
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
            normal = Vector((sign, 0, -b)).normalized()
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
            done[side] = {'failed': str(e)}
            try: bm.free()
            except Exception: pass
    notes['arm_cut'] = done
    return all('failed' not in d for d in done.values())


def hair_islands(co, edges, hair, L, arms, floor):
    """Long hair: the bits of surface INSIDE the hair that were not read as hair - the dark clefts between two locks,
    a shadow under a curl.  They are hair all the same: left as body they would be weighted as whatever the lock lies
    on, and where that is an arm they would leave with it, as dark splinters.  They are what the rest of the body
    cannot be reached from without crossing hair: the body below the hair, the head and the arms beyond the armpits
    are followed over everything that is not hair, and what is left over, and touches hair, is an island."""
    H = HEIGHT; x, z = co[:, 0], co[:, 2]; zn = L['neck']
    out = arms['Left']['pit'][0] + 2 * arms['Left']['radius'] if arms['Left'].get('tpose') else .3 * H
    known = ~hair & ((z < floor - .01 * H) | (z > zn + .03 * H) | (np.abs(x) > out))
    left = ~hair & ~grow(known, ~hair, edges)
    a, b = edges[:, 0], edges[:, 1]; beside = np.zeros(len(co), bool); beside[a[hair[b]]] = True; beside[b[hair[a]]] = True
    return grow(left & beside, left, edges)

def free_arms_from_hair(obj, label, hair, notes, colour_px=None):
    """T pose, long hair: where a lock rests on an arm the export joins the two surfaces.  The hair never moves with an
    arm, so the triangles across that join would be drawn out, by an arm lowered from the T pose, into strips hanging
    from the hair down to the elbow.  Cut the two apart along the join and close both cut faces (as separate_arms
    does for an arm joined to the body).  The marks a vertex carries (hair, which arm) are kept as attributes, since
    the cut renumbers the vertices: 'head_part' and 'arm_label'.  Returns the number of edges cut."""
    t0 = time.time()
    me = obj.data; tris = triangles(me); arm_v = label > 0
    f_hair = hair[tris].any(1); f_arm = arm_v[tris].any(1) & ~f_hair
    bridge = np.where(f_hair & arm_v[tris].any(1))[0]             # hair's faces that reach onto an arm
    set_flag(me, 'arm_label', label.astype(np.float32))
    if len(bridge) == 0: return 0
    bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
    lay_h = bm.verts.layers.float['head_part']; lay_a = bm.verts.layers.float['arm_label']; uv = bm.loops.layers.uv.active
    flawed = {e for e in bm.edges if len(e.link_faces) != 2}          # the odd flaw the export already has
    bridges = [bm.faces[i] for i in bridge.tolist()]
    cut = set(); arm_side = set(); hair_side = set()
    for f in bridges:
        for e in f.edges:
            if len(e.link_faces) != 2: continue
            g = e.link_faces[1] if e.link_faces[0] is f else e.link_faces[0]
            if f_arm[g.index]: cut.add(e); arm_side.add(g); hair_side.add(f)
    if len(cut) < 3: bm.free(); return 0
    bmesh.ops.split_edges(bm, edges=list(cut))
    # the hair's side of the cut has its own copies of the arm's vertices now, and a spot of sleeve that shows in the
    # middle of a lock is no arm either: what has nothing but hair round it is hair
    for f in bridges:
        for v in f.verts:
            if v[lay_h] < .5 and all(f_hair[g.index] for g in v.link_faces): v[lay_a] = 0; v[lay_h] = 1
    # Close the cut, EACH SIDE BY ITSELF (one face over the whole gap would join the two again): every lip gets a point
    # of its own in its middle and a fan of triangles from its edges to that point.  A lip that runs from one end of
    # the join to the other is closed between its two ends as well: where the join ends, the two lids then hinge on
    # that line like a shell, so the surface stays whole however far the arm is lowered.
    print('FREE split done', len(cut), 'edges', '%.0fs' % (time.time() - t0), flush=True)
    rim = {e for f in (hair_side | arm_side) for e in f.edges if len(e.link_faces) == 1 and e not in flawed}
    def runs_of(edges):
        edges = set(edges); out = []
        while edges:
            first = edges.pop(); run = [first]; todo = [first]
            while todo:
                e = todo.pop()
                for v in e.verts:
                    for g in v.link_edges:
                        if g in edges: edges.discard(g); run.append(g); todo.append(g)
            out.append(run)
        return out
    caps = 0; lips = 0
    for side, hairy in ((arm_side, False), (hair_side, True)):
        for run in runs_of([e for e in rim if e.link_faces[0] in side]):
            if len(run) < 3: continue
            # each edge as the new face must run along it: against the way the face beside it does
            pairs = []; ref = None; seen_uv = []
            for e in run:
                beside = e.link_faces[0]
                for lp in beside.loops:
                    if lp.edge is e:
                        pairs.append((lp.link_loop_next.vert, lp.vert))
                        if ref is None or (hairy and lp.vert[lay_h] >= .5): ref = lp[uv].uv.copy()
                    if not hairy or lp.vert[lay_h] >= .5: seen_uv.append(tuple(lp[uv].uv))
            # the lid's one colour: the cloth's own, not the shade the hair cast on it where it lay (the lighter of
            # what is painted along the lip); for the hair's lid a middling shade of the hair there
            if colour_px is not None and seen_uv:
                seen_uv = np.array(seen_uv); luma = sample(colour_px, seen_uv) @ LUMA
                ref = Vector(seen_uv[np.argsort(luma)[int((.5 if hairy else .8) * (len(luma) - 1))]])
            seen = {}
            for u, w in pairs: seen[u] = seen.get(u, 0) + 1; seen[w] = seen.get(w, 0) + 1
            middle = Vector((0, 0, 0))
            for v in seen: middle += v.co
            labels = [v[lay_a] for v in seen if v[lay_a] > 0]
            hub = bm.verts.new(middle / len(seen))
            hub[lay_h] = 1.0 if hairy else 0.0; hub[lay_a] = 0.0 if hairy or not labels else max(set(labels), key=labels.count)
            starts = {u for u, w in pairs}; stops = {w for u, w in pairs}
            first = [v for v in starts if v not in stops]; last = [v for v in stops if v not in starts]
            if len(first) == 1 and len(last) == 1: pairs.append((last[0], first[0]))        # (the straight line between the two ends)
            for u, w in pairs:
                try: face = bm.faces.new((u, w, hub))
                except ValueError: continue
                for lp in face.loops: lp[uv].uv = ref
                face.smooth = True; caps += 1
            lips += 1
    print('FREE caps done', lips, 'lips', caps, 'triangles', '%.0fs' % (time.time() - t0), flush=True)
    bm.to_mesh(me); bm.free(); me.update()
    notes['arms_freed_from_hair'] = {'cut_edges': len(cut), 'lips_closed': lips, 'cap_triangles': caps}
    return len(cut)


# ------------------------------------------------------------------ rig
def arm_chains(co, edges, L, notes, ceiling=None):
    """Each arm, found slice by slice: below the armpit a horizontal band of the surface cuts the arm as a ring of
    its own, apart from the body's.  Returns per side the ring centres (the arm's axis), the armpit and fingertip
    heights, and a per-vertex label (1 left arm, 2 right arm) that never mistakes a hand for the hip beside it."""
    H = HEIGHT; n = len(co); label = np.zeros(n, np.int8)
    rows = {'Left': [], 'Right': []}; step = .005 * H; half = .012 * H
    top_of_search = (ceiling if ceiling else L['neck'] - .1 * L['torso']) - .005 * H
    for zc in np.arange(.5 * L['crotch'], top_of_search, step):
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
            if k['c'][0] * sign < .09 * H or k['r'] > .065 * H: continue
            core = k['v'][np.abs(co[k['v'], 2] - zc) <= step * .5 + 1e-9]
            rows[side].append((zc, k['c'][0], k['c'][1], k['r'], core, k['v']))
    arms = {}
    for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
        r = rows[side]
        if len(r) < 8: raise RuntimeError(side + ' arm was not found apart from the body: the export needs its arms held away from the body (an A pose)')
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
    # A hand welded to the clothes beside it cannot be followed along the surface: it is marked by its shape instead -
    # what lies round the arm's own line, continued down to where the fingertips are, on the side away from the body.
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
    both = max(arms['Left']['top'], arms['Right']['top']); usual = L['armpit_usual']
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; z = A['z']
        A['seen_top'] = A['top']; A['top'] = both
        if A['top'] < usual - .05 * H: A['top'] = usual
        upper = z > A['bottom'] + .5 * (A['seen_top'] - A['bottom'])
        A['fx'] = np.polyfit(z[upper], A['cx'][upper], 1); A['fy'] = np.polyfit(z[upper], A['cy'][upper], 1)
    # The shoulder joint lies inside the shoulder, on the arm's own line continued up past the armpit: one arm radius
    # under where the top of the shoulder passes over that line - where the arm's axis runs once the arm is raised to
    # a T pose (measured on a T-pose export of the same design).  (At the armpit itself the arm would hinge like a
    # flipper: the sleeve's cap would stay behind and a raised hand would barely reach the chin.)
    # The two sides mirror each other, so one height serves both: the line and the outline are averaged.
    top = arms['Left']['top']; over = None
    for zz in np.arange(top + .004 * H, L['neck'], .004 * H):
        line = np.mean([sign * np.polyval(arms[sd]['fx'], zz) for sd, sign in (('Left', -1), ('Right', 1))])
        reach = []
        for sign in (-1, 1):
            sl = co[(np.abs(co[:, 2] - zz) < .006 * H) & (co[:, 0] * sign > 0)]
            if len(sl) >= 4: reach.append((sl[:, 0] * sign).max())
        if not reach or np.mean(reach) < line: over = zz; break
    if over is None: over = L['neck'] - .02 * H
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; z = A['z']; r = A['radius']; fx = A.pop('fx'); fy = A.pop('fy')
        def at(zz, fx=fx, fy=fy, A=A):
            if zz > A['seen_top']: return np.array([np.polyval(fx, zz), np.polyval(fy, zz), zz])
            return np.array([np.interp(zz, A['z'], A['cx']), np.interp(zz, A['z'], A['cy']), zz])
        A['shoulder_top'] = float(over)
        zj = float(np.clip(over - r, A['top'] + .7 * r, A['top'] + 6 * r))
        J = at(zj)
        # inside the body: at least most of an arm's radius in from the outline at that height (a puffed sleeve leans
        # the arm's line outward), never inside the neck
        sl = co[(np.abs(co[:, 2] - zj) < .008 * H) & (co[:, 0] * sign > 0)]
        if len(sl) >= 4: J[0] = sign * min(sign * J[0], float((sl[:, 0] * sign).max()) - .4 * r)
        J[0] = sign * float(np.clip(sign * J[0], .07 * H, .2 * H))
        tipz = A['bottom'] - half
        A.update(shoulder=J, elbow=at(zj - .42 * (zj - tipz)), wrist=at(zj - .72 * (zj - tipz)), end=at(tipz) if tipz >= z.min() else np.array([A['cx'][0], A['cy'][0], tipz]))
    # the two arms mirror each other: average the joints so one noisy trace cannot twist the shoulders
    for key in ('shoulder', 'elbow', 'wrist', 'end'):
        l = arms['Left'][key] * [-1, 1, 1]; r = arms['Right'][key]; m = (l + r) / 2
        arms['Left'][key] = m * [-1, 1, 1]; arms['Right'][key] = m.copy()
    notes['arms'] = {s: {'top': round(A['seen_top'] / H, 4), 'bottom': round(A['bottom'] / H, 4), 'radius': round(A['radius'] / H, 4), 'shoulder_top': round(A['shoulder_top'] / H, 4),
                         'shoulder': [round(float(v) / H, 4) for v in A['shoulder']]} for s, A in arms.items()}
    return arms, label

JOINT_OUT = .4           # T pose: the shoulder joint, in arm radii outward of the armpit (on the arm's own line)

def arm_chains_t(co, edges, L, notes, hair=None):
    """The arms of a character standing in a T pose (arms straight out to the sides), found slice by slice along
    their length: outward of the armpit a band of the surface across the arm is a ring of its own; where the band
    first reaches down the side of the body the arm has met it - the armpit.  Hair that hangs over the shoulders is
    left out when it is known (it moves with the head, and it would join the arm to the body early).
    Returns what arm_chains returns: per side the joints and the arm's radius, and the per-vertex label."""
    H = HEIGHT; n = len(co); label = np.zeros(n, np.int8); step = .005 * H; half = .012 * H; zn = L['neck']
    solid = np.ones(n, bool) if hair is None else ~hair
    zone = solid & (co[:, 2] > L['crotch'] + .35 * L['torso']) & (co[:, 2] < zn - .005 * H)
    arms = {}
    for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
        pick = np.where(zone & (co[:, 0] * sign > .03 * H))[0]
        if len(pick) < 200: raise RuntimeError(side + ' arm was not found')
        remap = np.full(n, -1, np.int64); remap[pick] = np.arange(len(pick))
        e = remap[edges[(remap[edges[:, 0]] >= 0) & (remap[edges[:, 1]] >= 0)]]
        p = co[pick]; u = p[:, 0] * sign; tip = float(u.max()); rows = []; stop = None; missed = 0
        for uc in np.arange(tip - half, .04 * H, -step):
            band = (u > uc - half) & (u < uc + half)
            lab = components(band, e); ids, counts = np.unique(lab[lab >= 0], return_counts=True)
            comps = []
            for l, c in zip(ids, counts):
                if c < 14: continue
                v = np.where(lab == l)[0]; q = p[v]
                comps.append(dict(v=v, zlo=float(q[:, 2].min()), zhi=float(q[:, 2].max()), ylo=float(q[:, 1].min()), yhi=float(q[:, 1].max())))
            if rows:
                cz = float(np.median([r_[2] for r_ in rows[-6:]])); cy = float(np.median([r_[1] for r_ in rows[-6:]]))
                rr = max(.02 * H, float(np.percentile([r_[3] for r_ in rows], 75)))
                big = max(rr, max(r_[3] for r_ in rows[-6:]))
                lo_ok = cz - big - .9 * rr; hi_ok = cz + big + 1.2 * rr
                # (what lies about the arm's own line: not a wisp of hair hanging behind it at the same height)
                touching = [k for k in comps if k['zhi'] > cz - rr and k['zlo'] < cz + rr and k['yhi'] > cy - rr and k['ylo'] < cy + rr]
                # (out at the hand it can only be a thumb held low, never the body)
                if uc < .6 * tip and any(k['zlo'] < lo_ok or k['zhi'] > hi_ok for k in touching):
                    if len(rows) < 8: raise RuntimeError(side + ' arm is joined to something %.2f of the height out from the centre line: in a T pose the arms must be clear of the body, the clothes and the hair' % (uc / H))
                    stop = uc; break
                comps = touching
            if not comps:
                missed += 1
                if missed > 4 and rows: stop = uc; break
                continue
            missed = 0
            v = np.concatenate([k['v'] for k in comps]); q = p[v]; cen = q.mean(0)
            rows.append((uc, float(cen[1]), float(cen[2]), float(np.linalg.norm((q - cen)[:, 1:], axis=1).mean()), pick[v[np.abs(u[v] - uc) <= step * .5 + 1e-9]]))
        if len(rows) < 12: raise RuntimeError(side + ' arm was not found apart from the body: a T pose needs both arms straight out to the sides')
        for r_ in rows: label[r_[4]] = code
        label[pick[u > tip - half - step]] = code                       # (the fingertips)
        U = np.array([r_[0] for r_ in rows])[::-1]; CY = np.array([r_[1] for r_ in rows])[::-1]; CZ = np.array([r_[2] for r_ in rows])[::-1]; R = np.array([r_[3] for r_ in rows])[::-1]
        pit_u = float(U[0] - half - .5 * step)
        arms[side] = dict(tpose=True, code=code, U=U, CY=CY, CZ=CZ, tip=tip, pit_u=pit_u, radius=float(np.median(R[:max(3, 2 * len(R) // 3)])))
    # the two arms mirror each other: one armpit, one radius and one line serve both.  (Hair that covers one armpit
    # lets that side's slices run on too far in: the armpit further out is the one that was seen.)
    pit_u = max(arms[sd]['pit_u'] for sd in arms); r = float(np.mean([arms[sd]['radius'] for sd in arms])); tip = float(np.mean([arms[sd]['tip'] for sd in arms]))
    span = tip - pit_u; fits = {}
    for sd in arms:
        A = arms[sd]; mid = (A['U'] > pit_u + .25 * span) & (A['U'] < pit_u + .75 * span)
        if mid.sum() < 4: mid = np.ones(len(A['U']), bool)
        fits[sd] = (np.polyfit(A['U'][mid], A['CY'][mid], 1), np.polyfit(A['U'][mid], A['CZ'][mid], 1))
    fy = np.mean([fits[sd][0] for sd in fits], 0); fz = np.mean([fits[sd][1] for sd in fits], 0)
    ju = pit_u + JOINT_OUT * r; zj = float(np.polyval(fz, ju)); pit_z = float(np.polyval(fz, pit_u)) - r
    tops = []
    for sign in (-1, 1):
        sl = co[zone & (np.abs(co[:, 0] * sign - ju) < .008 * H)]
        if len(sl) >= 4: tops.append(float(sl[:, 2].max()))
    shoulder_top = float(np.mean(tops)) if tops else zj + r
    zj = float(np.clip(zj, pit_z + .5 * r, max(pit_z + .5 * r, shoulder_top - .6 * r)))
    # Out beyond the armpit nothing but the arm is at this height.  A thumb or a finger that the slices showed as a piece
    # of its own, off the arm's line, belongs to the hand all the same (left unmarked it would stay behind with the
    # chest when the arm moves, and draw the hand out into a spike).  Up to the wrist only what lies round the arm's
    # own line is taken: a lock of hair that was not recognised may hang beside the upper arm.
    wrist_u = ju + .72 * (tip - ju)
    for side, sign, code in (('Left', -1, 1), ('Right', 1, 2)):
        uu = co[:, 0] * sign
        near = np.hypot(co[:, 1] - np.polyval(fy, uu), co[:, 2] - np.polyval(fz, uu)) < 2.2 * r
        whole = zone & (label == 0) & (uu > pit_u + 1.5 * r) & (near | (uu > wrist_u))
        label[whole] = code; notes[side + '_hand_completed'] = int(whole.sum())
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]
        def at(uu, A=A, sign=sign):
            if uu < A['U'][0]: return np.array([sign * uu, float(np.polyval(fy, uu)), float(np.polyval(fz, uu)) + (zj - float(np.polyval(fz, ju))) * max(0.0, 1 - (uu - ju) / max(1e-6, A['U'][0] - ju))])
            return np.array([sign * uu, float(np.interp(uu, A['U'], A['CY'])), float(np.interp(uu, A['U'], A['CZ']))])
        A.update(radius=r, pit=(pit_u, pit_z), shoulder_top=shoulder_top, seen_top=pit_z, top=pit_z, bottom=pit_z,
                 shoulder=np.array([sign * ju, float(np.polyval(fy, ju)), zj]), elbow=at(ju + .42 * (tip - ju)), wrist=at(ju + .72 * (tip - ju)), end=at(A['tip']))
    for key in ('shoulder', 'elbow', 'wrist', 'end'):
        l = arms['Left'][key] * [-1, 1, 1]; rgt = arms['Right'][key]; m = (l + rgt) / 2
        arms['Left'][key] = m * [-1, 1, 1]; arms['Right'][key] = m.copy()
    notes['arms'] = {s: {'pose': 'T', 'tip': round(A['tip'] / H, 4), 'armpit_out': round(A['pit_u'] / H, 4), 'armpit': [round(pit_u / H, 4), round(pit_z / H, 4)], 'radius': round(r / H, 4),
                         'shoulder_top': round(shoulder_top / H, 4), 'shoulder': [round(float(v) / H, 4) for v in A['shoulder']]} for s, A in arms.items()}
    return arms, label

BONES = ['Hips', 'Spine', 'Chest', 'UpperChest', 'Neck', 'Head']
for _s in ('Left', 'Right'): BONES += [_s + b for b in ('Shoulder', 'UpperArm', 'LowerArm', 'Hand', 'UpperLeg', 'LowerLeg', 'Foot', 'Toes')]

def skeleton(co, L, arms):
    """Bone heads and tails (metres) for the measured body.  The names are Unity's human bone names."""
    H = HEIGHT; zc = L['crotch']; zn = L['neck']; span = zn - zc
    # ONE frontal plane for the hips, the spine, both shoulders and both legs (y = 0: the middle of the hips, where
    # the mesh was centred).  Unity takes the body's upright from the hip joints and the shoulder joints of this bind
    # pose: shoulders set a few centimetres behind the hips read as a body leaning back, and every animation then
    # pitches the whole character forward to make up for it (it stoops, and sitting hardly bends the knees).
    # (Alex and the town's people have exactly this layout.)
    y0 = 0.0
    hips_z = zc + .03 * H
    # POSTURE.  A humanoid clip stores no bone rotations: Unity works the pose out again for each skeleton, keeping the
    # body upright by the line from the hip joints to the shoulder joints.  So three things in the bind pose decide how
    # far every animation tips the hips, and they are laid out as Alex's are (measured with SidneyRigLab on bare
    # skeletons; with these the hips match Alex's within half a degree standing, walking, sitting and landing):
    #   - the spine's joints at 22 %, 55 % and 84 % of the way from the hips up to the shoulder joints;
    #   - each collarbone 41.8 % of that height long, ending at the shoulder joint (so its inner end sits near the
    #     breastbone, wherever the shoulder joint is: a short collarbone tips the whole body back);
    #   - everything in one frontal plane (above).
    # The legs' spread, the arms' length, the neck, the head and the feet do not change the posture.
    shoulder_z = float(np.mean([arms[sd]['shoulder'][2] for sd in ('Left', 'Right')])); reach = max(shoulder_z - hips_z, .1 * H)
    sp = [hips_z, hips_z + .22 * reach, hips_z + .55 * reach, hips_z + .84 * reach, zn - .012 * H, zn + .012 * H]
    defs = [('Hips', None, (0, y0, sp[0]), (0, y0, sp[1])), ('Spine', 'Hips', (0, y0, sp[1]), (0, y0, sp[2])),
            ('Chest', 'Spine', (0, y0, sp[2]), (0, y0, sp[3])), ('UpperChest', 'Chest', (0, y0, sp[3]), (0, y0, sp[4])),
            ('Neck', 'UpperChest', (0, y0, sp[4]), (0, y0, sp[5])), ('Head', 'Neck', (0, y0, sp[5]), (0, y0, sp[5] + .2 * H))]
    knee_z = .5 * (zc + .055 * H)
    for side, sign in (('Left', -1), ('Right', 1)):
        A = arms[side]; J = A['shoulder']
        # The hip joint is the middle of the thigh where it leaves the body, and the leg is ONE straight line from there
        # through the knee to the ankle, in the frontal plane, the foot pointing straight forward.
        #  - A hip joint outside the thigh (the average of knee and ankle is, on legs that stand apart) swings the
        #    trouser leg about a point beside it: legs that come together overlap and pinch at the crotch.
        #  - Unity reads the bind pose as its T pose and works out which way a knee bends from these three points: a
        #    knee off the line from hip to ankle turns the whole leg about its length, so the walk crosses the legs.
        hx = float(np.mean([abs(L[sd + '_hip'][0]) for sd in ('Left', 'Right')])); ax = float(np.mean([abs(L[sd + '_ankle'][0]) for sd in ('Left', 'Right')]))
        hx = float(np.clip(hx, .04 * H, .13 * H)); ax = float(np.clip(ax, hx, hx + .035 * H)); ly = y0
        hip_z = hips_z - .005 * H; t = (hip_z - knee_z) / (hip_z - .055 * H)
        hip = (sign * hx, ly, hip_z); kx = sign * (hx + (ax - hx) * t); ax = sign * ax; ky = ay = ly
        J = np.array([J[0], y0, J[2]])
        defs += [(side + 'Shoulder', 'UpperChest', (float(J[0]) - sign * .418 * reach, J[1], J[2]), tuple(J)),
                 (side + 'UpperArm', side + 'Shoulder', tuple(J), tuple(A['elbow'])),
                 (side + 'LowerArm', side + 'UpperArm', tuple(A['elbow']), tuple(A['wrist'])),
                 (side + 'Hand', side + 'LowerArm', tuple(A['wrist']), tuple(A['end'])),
                 (side + 'UpperLeg', 'Hips', hip, (kx, ky, knee_z)),
                 (side + 'LowerLeg', side + 'UpperLeg', (kx, ky, knee_z), (ax, ay, .055 * H)),
                 (side + 'Foot', side + 'LowerLeg', (ax, ay, .055 * H), (ax, ay + .085 * H, .018 * H)),
                 (side + 'Toes', side + 'Foot', (ax, ay + .085 * H, .018 * H), (ax, ay + .13 * H, .018 * H))]
    return defs, sp, knee_z

def skin_weights(obj, co, edges, L, arms, label, sp, knee_z, head_part, long_hair=False):
    """Weights on the full-resolution mesh (the decimation that follows carries them along).  head_part: the vertices
    that belong to the head wherever they are (hair, beard): they move with the Head bone only.
    long_hair: hair that hangs down over the shoulders and the back.  Above the chin line it is rigid on the head as
    all hair is; below it the hair goes over to the body it lies on (by its height, like the body under it), so a
    turning head does not swing it through the shoulders like a board.  The arms never move it."""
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
        A = arms[side]; J = np.array([A['shoulder'][0], 0.0, A['shoulder'][2]]); r = A['radius']
        d = A['elbow'] - J; d /= np.linalg.norm(d)
        rel = co - J; s = rel @ d
        # below the armpit the arm is the rings that hang free; above it, the cap of the shoulder: what lies outward of
        # the joint (the armhole), fading in across it
        ring = (label == A['code']) & ~head_part
        if A.get('tpose'):
            # T pose: the arm lies along x.  The armhole is a plane from the armpit up through the joint; the arm's
            # weight fades in across it, on the rings and on the cap of the shoulder alike (one even slope).
            pit = np.array(A['pit']); up = np.array([sign * J[0], J[2]]) - pit
            if up[1] < .5 * r or abs(up[0]) > up[1]: up = np.array([0.0, 1.0])
            up /= np.linalg.norm(up)
            out = (x * sign - sign * J[0]) * up[1] - (z - J[2]) * up[0]
            # (the cap of the shoulder only: further out than the armpit the arm is what was traced as arm, nothing else)
            cap_zone = (z >= pit[1] - .004 * H) & (x * sign > 0) & (x * sign < pit[0] + 2 * r) & (z < zn - .01 * H) & (out > -.6 * r) & ~head_part & ~ring
            member = ring | cap_zone
            on = member * smooth((out + .6 * r) / (1.2 * r))
            uu = x * sign; uw = sign * A['wrist'][0]; ue = sign * A['elbow'][0]
            hand = smooth((uu - (uw - .012 * H)) / (.024 * H)); fore = (1 - hand) * smooth((uu - (ue - .016 * H)) / (.032 * H)); upper = 1 - hand - fore
        else:
            # the armhole: a plane from the armpit (the inner side of the highest ring that hangs free) up through the joint -
            # it leans in towards the neck, as a sleeve's seam does
            pit = np.array([abs(float(A['cx'][-1])) - float(A['rad'][-1]), A['seen_top']]); up = np.array([sign * J[0], J[2]]) - pit
            if up[1] < .5 * r or abs(up[0]) > up[1]: up = np.array([0.0, 1.0])
            up /= np.linalg.norm(up)
            out = (x * sign - sign * J[0]) * up[1] - (z - J[2]) * up[0]
            cap_zone = (z >= A['seen_top'] - .004 * H) & (x * sign > 0) & (z < zn - .01 * H) & (out > -.6 * r) & ~head_part & ~ring
            member = ring | cap_zone
            on = np.where(ring, 1.0, cap_zone * smooth((out + .6 * r) / (1.2 * r)))
            zw = A['wrist'][2]; ze = A['elbow'][2]
            hand = 1 - band(zw - .012 * H, zw + .012 * H); fore = (1 - hand) * (1 - band(ze - .016 * H, ze + .016 * H)); upper = 1 - hand - fore
        W *= (1 - on)[:, None]
        W[:, idx[side + 'Hand']] += on * hand; W[:, idx[side + 'LowerArm']] += on * fore; W[:, idx[side + 'UpperArm']] += on * upper
        # the top of the shoulder leans on the clavicle so a lowered arm rounds off instead of folding
        cap = member * (1 - smooth(np.abs(s) / (1.3 * r))) * smooth((z - (J[2] - .4 * r)) / (.5 * r)) * .3
        W *= (1 - cap)[:, None]; W[:, idx[side + 'Shoulder']] += cap
    # relax across the surface so no triangle jumps between bones (the head, with all its hair, stays rigid)
    a, b = edges[:, 0], edges[:, 1]; deg = np.bincount(np.r_[a, b], minlength=n).astype(float)[:, None]
    rigid = (z > zn + .03 * H) | head_part
    if long_hair:
        # (the arms and the legs left the hair alone: what it has here is the body's own weights for its height)
        shoulder_z = float(np.mean([arms[sd]['shoulder'][2] for sd in ('Left', 'Right')])); r = float(np.mean([arms[sd]['radius'] for sd in ('Left', 'Right')]))
        hw = smooth((z - (shoulder_z - .5 * r)) / max(1e-5, zn + .02 * H - (shoulder_z - .5 * r)))
        hang = head_part & (hw < 1)
        W[hang] *= (1 - hw[hang])[:, None]; W[hang, idx['Head']] += hw[hang]
        rigid &= ~hang
    W[rigid] = 0; W[rigid, idx['Head']] = 1
    for _ in range(6):
        acc = np.zeros_like(W); np.add.at(acc, a, W[b]); np.add.at(acc, b, W[a])
        new = .5 * W + .5 * acc / np.maximum(deg, 1); new[rigid] = W[rigid]; W = new
    order = np.argsort(-W, 1)[:, :4]; top = np.take_along_axis(W, order, 1); top /= top.sum(1, keepdims=True); top = np.round(top, 2)
    for bone, nm in enumerate(BONES):
        g = obj.vertex_groups.new(name=nm)
        for k in range(4):
            sel = (order[:, k] == bone) & (top[:, k] > 0)
            for wv in np.unique(top[sel, k]): g.add(np.where(sel & (top[:, k] == wv))[0].tolist(), float(wv), 'REPLACE')

def read_weights(obj):
    """Vertex groups as a matrix [vertices, groups] and the group names."""
    names = [g.name for g in obj.vertex_groups]; W = np.zeros((len(obj.data.vertices), len(names)))
    for v in obj.data.vertices:
        for g in v.groups: W[v.index, g.group] = g.weight
    return names, W

def write_weights(obj, names, W):
    """Replace the vertex groups: at most four bones a vertex, summing to one."""
    for g in list(obj.vertex_groups): obj.vertex_groups.remove(g)
    order = np.argsort(-W, 1)[:, :4]; top = np.take_along_axis(W, order, 1); top = top / np.maximum(top.sum(1, keepdims=True), 1e-9); top = np.round(top, 3)
    for bone, nm in enumerate(names):
        g = obj.vertex_groups.new(name=nm)
        for k in range(4):
            sel = (order[:, k] == bone) & (top[:, k] > 0)
            for wv in np.unique(top[sel, k]): g.add(np.where(sel & (top[:, k] == wv))[0].tolist(), float(wv), 'REPLACE')

def soften_joints(obj, L, arms, notes):
    """On the game mesh: spread the weights across the surface round each armpit and across the seat of the trousers.
    The weights come from the full-resolution mesh, where six rounds of blending reach two centimetres: at the armpit
    that leaves the sleeve's underside wholly on the arm right beside cloth wholly on the body, and a raised arm
    stretches the triangles between them into a flat web.  Here the same blending reaches as far as real cloth gives:
    the side of the body follows a raised arm a little, the sleeve's underside stays behind a little.  The head, with
    all its hair, keeps to its own bone."""
    H = HEIGHT; me = obj.data; names, W = read_weights(obj); co = coords(me); tris = triangles(me); edges = edges_of(tris)
    n = len(co); a, b = edges[:, 0], edges[:, 1]; deg = np.bincount(np.r_[a, b], minlength=n).astype(float)[:, None]
    head = names.index('Head'); rigid = (W[:, head] > .98) | (co[:, 2] > L['neck'] + .03 * H)
    # long hair that lies on the shoulders keeps the weights it was given (it must not follow an arm beside it)
    kept = (get_flag(me, 'head_part') > .5) if notes.get('long_hair') else np.zeros(n, bool)
    reach = np.zeros(n)
    for side in ('Left', 'Right'):
        A = arms[side]; r = A['radius']; J = A['shoulder']
        if A.get('tpose'): pit = np.array([np.sign(J[0]) * A['pit'][0], 0.0, A['pit'][1]])
        else: pit = np.array([J[0] - np.sign(J[0]) * .6 * r, 0.0, A['seen_top']])
        d = np.sqrt(((co - pit)[:, [0, 2]] ** 2).sum(1))                 # (front to back the armpit is a line)
        reach = np.maximum(reach, smooth((4.5 * r - d) / (2.5 * r)))
    seat = smooth((.06 * H - np.abs(co[:, 2] - (L['crotch'] + .01 * H))) / (.04 * H))
    reach = np.maximum(reach, .6 * seat); reach[rigid | kept] = 0
    for _ in range(10):
        acc = np.zeros_like(W); np.add.at(acc, a, W[b]); np.add.at(acc, b, W[a])
        W = W + (acc / np.maximum(deg, 1) - W) * (.6 * reach)[:, None]
    W[rigid] = 0; W[rigid, head] = 1
    write_weights(obj, names, W)
    notes['softened_vertices'] = int((reach > .05).sum())

def hang_long_hair(obj, L, arms, notes):
    """On the game mesh: long hair takes its weights again, by the rule alone - the head's down to the chin line, below
    it the spine's by its height, never an arm's or a leg's.  (Making the game mesh blends neighbours into one vertex:
    a lock that lay against a sleeve came out partly on the arm, and an arm lowered from the T pose then drew it out
    into a spike down to the elbow.)"""
    H = HEIGHT; me = obj.data; names, W = read_weights(obj); z = coords(me)[:, 2]; zn = L['neck']; sp = L['spine']
    hairy = get_flag(me, 'head_part') > .5
    def band(lo, hi): return smooth((z - lo) / max(1e-5, hi - lo))
    t1 = band(sp[1] - .03 * H, sp[1] + .03 * H); t2 = band(sp[2] - .03 * H, sp[2] + .03 * H); t3 = band(sp[3] - .03 * H, sp[3] + .03 * H)
    shoulder_z = float(np.mean([arms[sd]['shoulder'][2] for sd in ('Left', 'Right')])); r = float(np.mean([arms[sd]['radius'] for sd in ('Left', 'Right')]))
    lo = shoulder_z - .5 * r; hw = smooth((z - lo) / max(1e-5, zn + .02 * H - lo))
    col = {nm: names.index(nm) for nm in ('Hips', 'Spine', 'Chest', 'UpperChest', 'Head')}; new = np.zeros_like(W)
    new[:, col['Hips']] = (1 - t1) * (1 - hw); new[:, col['Spine']] = t1 * (1 - t2) * (1 - hw); new[:, col['Chest']] = t2 * (1 - t3) * (1 - hw)
    new[:, col['UpperChest']] = t3 * (1 - hw); new[:, col['Head']] = hw
    notes['long_hair_reweighted'] = int((hairy & (np.abs(W - new).sum(1) > .05)).sum())
    W[hairy] = new[hairy]; write_weights(obj, names, W)

def heat_weights(obj, arm, L, notes):
    """Blender's bone-heat weights on the game mesh, kept only where they are sound: every vertex weighted, and the
    head with all its hair on the Head bone.  False (and the measured weights stay) when the solver gives up."""
    H = HEIGHT; me = obj.data; names0, W0 = read_weights(obj); co = coords(me)
    rigid = (get_flag(me, 'head_part') > .5) | (co[:, 2] > L['neck'] + .03 * H)
    for g in list(obj.vertex_groups): obj.vertex_groups.remove(g)
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    try: bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    except Exception as e: notes['heat'] = 'failed: ' + str(e)
    for m in list(obj.modifiers): obj.modifiers.remove(m)
    names1, W1 = read_weights(obj)
    got = W1.sum(1) > .5 if W1.size else np.zeros(len(co), bool)
    if got.mean() < .97:
        notes['heat'] = notes.get('heat', 'unweighted vertices: %.0f %%' % (100 * (1 - got.mean())))
        write_weights(obj, names0, W0); return False
    W = np.zeros((len(co), len(BONES)))
    for j, nm in enumerate(names1):
        if nm in BONES: W[:, BONES.index(nm)] = W1[:, j]
    miss = ~got
    if notes.get('long_hair'): W[rigid] = 0; miss = miss | rigid; rigid = co[:, 2] > L['neck'] + .03 * H     # (long hair keeps its measured weights)
    for j, nm in enumerate(names0):
        if nm in BONES: W[miss, BONES.index(nm)] = W0[miss, j]
    W[rigid] = 0; W[rigid, BONES.index('Head')] = 1
    write_weights(obj, list(BONES), W)
    notes['heat'] = 'ok (%d vertices kept their measured weights)' % int(miss.sum())
    return True

def build_armature(obj, defs, L=None, arms=None, notes=None, heat=False):
    """The skeleton, bound in the A pose the mesh was made in, then raised to an exact T pose for the bind."""
    bpy.ops.object.armature_add(); arm = bpy.context.object; arm.name = 'Armature'
    bpy.ops.object.mode_set(mode='EDIT'); arm.data.edit_bones.remove(arm.data.edit_bones[0])
    for name, parent, head, tail in defs:
        b = arm.data.edit_bones.new(name); b.head = Vector(head); b.tail = Vector(tail)
        if parent: b.parent = arm.data.edit_bones[parent]
        b.align_roll(Vector((0, 1, 0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    if L is not None:
        if not (heat and heat_weights(obj, arm, L, notes)): soften_joints(obj, L, arms, notes)
        if notes.get('long_hair'): hang_long_hair(obj, L, arms, notes)
        obj.parent = None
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
    for pb in arm.pose.bones: pb.matrix_basis = Matrix.Identity(4)
    for name, (axis, deg) in spec.items():
        pb = arm.pose.bones[name]; bpy.context.view_layer.update()
        m = pb.matrix.copy(); loc = m.translation.copy(); m = Matrix.Rotation(math.radians(deg), 4, Vector(axis)) @ m; m.translation = loc
        pb.matrix = m
    bpy.context.view_layer.update()

IDLE = {'LeftUpperArm': ((0, 1, 0), -68), 'RightUpperArm': ((0, 1, 0), 68), 'LeftLowerArm': ((0, 0, 1), -18), 'RightLowerArm': ((0, 0, 1), 18)}
STRIDE = {'LeftUpperArm': ((0, 1, 0), -66), 'RightUpperArm': ((0, 1, 0), 66), 'LeftUpperLeg': ((1, 0, 0), 34), 'RightUpperLeg': ((1, 0, 0), -30),
          'LeftLowerLeg': ((1, 0, 0), -10), 'RightLowerLeg': ((1, 0, 0), -38), 'Spine': ((1, 0, 0), -6)}
SIT = {'LeftUpperArm': ((0, 1, 0), -60), 'RightUpperArm': ((0, 1, 0), 60), 'LeftUpperLeg': ((1, 0, 0), 84), 'RightUpperLeg': ((1, 0, 0), 84),
       'LeftLowerLeg': ((1, 0, 0), -80), 'RightLowerLeg': ((1, 0, 0), -80)}
LOOK = {'LeftUpperArm': ((0, 1, 0), -68), 'RightUpperArm': ((0, 1, 0), 68), 'Head': ((0, 0, 1), 38), 'Neck': ((1, 0, 0), 12)}
REACH = {'LeftUpperArm': ((0, 1, 0), 55), 'RightUpperArm': ((0, 1, 0), -68), 'LeftLowerArm': ((0, 1, 0), 30)}
HOLD = {'LeftUpperArm': ((0, -1, -1), 90), 'RightUpperArm': ((0, 1, 1), 90)}       # (both arms forward and down, as when sitting or driving: nothing of the hair may come with them)
TILE = {'LeftUpperArm': ((0, 1, 0), -58), 'RightUpperArm': ((0, 1, 0), 58), 'LeftLowerArm': ((0, 1, 0), -10), 'RightLowerArm': ((0, 1, 0), 10)}     # (standing at ease, for the tile picture)

# colours for the check renders (the game's own lists are in SidAppearance.cs)
CHECK_HAIR = {'black': (.12, .10, .10), 'blonde': (.87, .70, .40), 'ginger': (.74, .36, .16), 'white': (.93, .92, .90), 'blue': (.25, .45, .78), 'pink': (.90, .50, .68)}
CHECK_SKIN = {'porcelain': (1.0, .86, .78), 'tan': (.83, .55, .37), 'deep': (.44, .27, .17)}
CHECK_EYES = {'blue': (.25, .50, .77), 'green': (.31, .56, .29), 'grey': (.49, .54, .59), 'amber': (.79, .54, .17)}


def source_fbx(cfg, root):
    p = Path(cfg['source'])
    if not p.is_absolute(): p = Path(root) / p
    if p.is_dir():
        # the textured export: the .fbx that has its painted texture (<same name>.png) beside it
        found = [f for f in sorted(p.glob('*.fbx')) if f.with_suffix('.png').exists()]
        if not found: raise RuntimeError('no .fbx with its colour texture (<same name>.png) in ' + str(p))
        if len(found) > 1: raise RuntimeError('several textured .fbx in ' + str(p) + ': name the file in "source"')
        p = found[0]
    if not p.exists(): raise RuntimeError('missing source ' + str(p))
    return p


def prepare(cfg, root, dry, thumbs):
    global HEIGHT
    t0 = time.time(); reset(); notes = {}
    cid = cfg['id']; HEIGHT = H = float(cfg.get('height', 1.5))
    src = source_fbx(cfg, root)
    colour_src = src.with_suffix('.png')
    if not colour_src.exists(): raise RuntimeError('the painted colour texture must lie beside the model as ' + colour_src.name)
    obj = import_mesh(src, cid + '_Body', float(cfg.get('turn', 180))); me = obj.data
    # stand it on the ground at its height, the body's middle on the centre line
    co = coords(me); lo = co.min(0); hi = co.max(0); scale = H / (hi[2] - lo[2])
    co = (co - [0, 0, lo[2]]) * scale
    mids = []
    for f in np.arange(.05, .6, .02):
        sl = band_of(co, f * H, .006 * H)
        if len(sl) > 20: mids.append((sl[:, 0].min() + sl[:, 0].max()) / 2)
    co[:, 0] -= float(np.median(mids))
    # the feet stand evenly about the centre line: lopsided hair or the swing of a skirt can pull the outline's middle
    # aside, and the skeleton (which is symmetric) would then run beside the legs
    feet = x_clusters(band_of(co, .055 * H, .006 * H)[:, 0], .012 * H)
    if len(feet) == 2 and feet[0][1] < feet[1][0]:
        off = float(feet[0][0] + feet[0][1] + feet[1][0] + feet[1][1]) / 4
        if .004 * H < abs(off) < .03 * H: co[:, 0] -= off; notes['centred_on_feet'] = round(off / H, 4)
    hipsl = co[(co[:, 2] > .25 * H) & (co[:, 2] < .35 * H) & (np.abs(co[:, 0]) < .1 * H)]
    co[:, 1] -= (hipsl[:, 1].min() + hipsl[:, 1].max()) / 2
    set_coords(me, co)
    for p in me.polygons: p.use_smooth = True
    # the pose of the export: arms straight out to the sides (T) or hanging away from the body (A)
    tpose = str(cfg.get('pose', 'T' if co[:, 0].max() - co[:, 0].min() > .62 * H else 'A')).upper() == 'T'
    notes['pose'] = 'T' if tpose else 'A'
    if tpose:
        # A T pose shows whether the body stands straight: both hands reach equally far from the middle of the feet.
        # An export whose upper body sits a few centimetres to one side of its legs is straightened (sheared sideways,
        # from the knees up to the arms; the head goes with the shoulders), so that the skeleton - which is symmetric -
        # fits the legs and the arms alike.  Otherwise one shoulder joint would lie in the neck and the other out in the sleeve.
        lean = float(co[:, 0].max() + co[:, 0].min()) / 2
        if .012 * H < abs(lean) < .05 * H:
            wide = np.abs(co[:, 0] - lean) > .8 * (co[:, 0].max() - co[:, 0].min()) / 2
            z1 = float(np.median(co[wide, 2])); z0 = .3 * z1
            co[:, 0] -= lean * smooth((co[:, 2] - z0) / (z1 - z0)); set_coords(me, co); notes['straightened'] = round(lean / H, 4)
    L = measure(co, triangles(me), cfg)
    print('MEASURE', cid, notes['pose'], {k: (round(q / H, 4) if isinstance(q, float) else [round(float(t) / H, 4) for t in q]) for k, q in L.items()}, flush=True)
    out = OUT / 'Characters' / cid; out.mkdir(parents=True, exist_ok=True)
    cim, cpx = load_pixels(colour_src, 2048)
    colour_path = out / (cid + '_color.png')
    if not dry or not colour_path.exists():
        cim.filepath_raw = str(colour_path); cim.file_format = 'PNG'; cim.save()
    bpy.data.images.remove(cim)
    npath = src.with_name(src.stem + '_normal.png')
    if npath.exists() and (not dry or not (out / (cid + '_normal.png')).exists()):
        nim, _ = load_pixels(npath, 1024, colour=False); nim.filepath_raw = str(out / (cid + '_normal.png')); nim.file_format = 'PNG'; nim.save(); bpy.data.images.remove(nim)
    tris = triangles(me); edges = edges_of(tris)
    arms, label = arm_chains_t(co, edges, L, notes) if tpose else arm_chains(co, edges, L, notes)
    mask, skin_ref, eye_ref, hair_ref, beard_ref, small, hair, hair_wide = masks(obj, L, cpx, 2048, notes, label, cfg)
    save_image('mask', mask, out / (cid + '_mask.png'), colour=False)
    refs = {'skin': skin_ref, 'eye': eye_ref, 'hair': hair_ref, 'beard': beard_ref}
    set_flag(me, 'head_part', hair.astype(np.float32))
    if tpose:
        # again, now that the hair is known: where it hangs over the shoulders it must not pass for the body
        arms, label = arm_chains_t(co, edges, L, notes, hair)
        L['armpit_usual'] = arms['Left']['pit'][1]
    # long hair: a good part of it hangs below the shoulder joints (or "longHair" says so)
    shoulder_z = float(np.mean([arms[sd]['shoulder'][2] for sd in ('Left', 'Right')]))
    hangs = int((hair & (co[:, 2] < shoulder_z)).sum()); notes['hair_below_shoulders'] = hangs
    long_hair = bool(cfg['longHair']) if 'longHair' in cfg else bool(tpose and hangs > .03 * max(1, int(hair.sum())))
    if long_hair: notes['long_hair'] = True
    if long_hair and tpose:
        # (long hair is rigged with its shade, and the arms are traced once more without it)
        hair = hair_wide; set_flag(me, 'head_part', hair.astype(np.float32))
        arms, label = arm_chains_t(co, edges, L, notes, hair); L['armpit_usual'] = arms['Left']['pit'][1]
    c = (0, 0, H * .5); head_c = (0, 0, L['neck'] + .42 * (H - L['neck'])); head_span = 1.5 * (H - L['neck'])

    # ---- check renders on the full-resolution mesh: landmarks, the mask, and every kind of recolouring
    col = np.full((len(co), 3), .72); col[label == 1] = (1, .1, .1); col[label == 2] = (.1, .8, .1); col[hair] = (.85, .45, 1)
    for zline, tone in ((L['neck'], (0, 0, 1)), (L['crotch'], (1, 0, 1)), (L['armpit_usual'], (0, .8, .9))): col[np.abs(co[:, 2] - zline) < .004 * H] = tone
    if tpose:
        # (a T pose: the armpits are places along the arms - light blue; the shoulder joints - yellow)
        col[(np.abs(np.abs(co[:, 0]) - arms['Left']['pit'][0]) < .004 * H) & (co[:, 2] > L['crotch'])] = (0, .8, .9)
        col[(np.abs(np.abs(co[:, 0]) - abs(arms['Left']['shoulder'][0])) < .003 * H) & (np.abs(co[:, 2] - arms['Left']['shoulder'][2]) < .03 * H)] = (1, .9, 0)
    vertex_colour_material(obj, col); pic = light_copy(obj)
    shoot(REPORT / (cid + '_landmarks_front.png'), c, (0, 1, 0), H * 1.1, 400, 500, 4)
    shoot(REPORT / (cid + '_landmarks_side.png'), c, (1, 0, 0), H * 1.1, 400, 500, 4)
    shoot(REPORT / (cid + '_landmarks_back.png'), c, (0, -1, 0), H * 1.1, 400, 500, 4)
    prev = small.copy(); lum = small.mean(2, keepdims=True)
    for ch, tone, ref in ((0, (.25, .45, 1.0), skin_ref), (1, (.1, 1.0, .2), eye_ref), (2, (1.0, .2, .9), hair_ref), (3, (1.0, .6, .1), beard_ref)):
        if ref is None: continue
        m = mask[:, :, ch:ch + 1] if ch < 3 else 1 - mask[:, :, 3:4]
        prev = prev * (1 - m) + m * np.array(tone) * np.clip(lum / max(.05, float(np.mean(ref))), 0, 2)
    save_image('prev', np.clip(prev, 0, 1), REPORT / (cid + '_maskpreview.png'))
    flat_material(pic, REPORT / (cid + '_maskpreview.png'))
    shoot(REPORT / (cid + '_mask_front.png'), c, (0, 1, 0), H * 1.1, 400, 500, 4)
    shoot(REPORT / (cid + '_mask_back.png'), c, (0, -1, 0), H * 1.1, 400, 500, 4)
    shoot(REPORT / (cid + '_mask_face.png'), head_c, (0, 1, 0), head_span, 640, 640, 4)
    shoot(REPORT / (cid + '_mask_head_side.png'), head_c, (1, .3, .1), head_span, 640, 640, 4)
    checks = [('hair_' + k, dict(hair=v)) for k, v in CHECK_HAIR.items() if hair_ref] + [('skin_' + k, dict(skin=v)) for k, v in CHECK_SKIN.items()] \
        + [('eyes_' + k, dict(eye=v)) for k, v in CHECK_EYES.items() if eye_ref]
    if beard_ref: checks += [('beard_blonde_hair_black', dict(hair=CHECK_HAIR['black'], beard=CHECK_HAIR['blonde'])), ('beard_black_hair_ginger', dict(hair=CHECK_HAIR['ginger'], beard=CHECK_HAIR['black']))]
    if hair_ref and eye_ref: checks.append(('all_changed', dict(hair=CHECK_HAIR['blonde'], beard=CHECK_HAIR['blonde'] if beard_ref else None, skin=CHECK_SKIN['deep'], eye=CHECK_EYES['blue'])))
    checks.append(('eyes_teal_skin_tan', dict(skin=CHECK_SKIN['tan'], eye=(.18, .61, .59), hair=CHECK_HAIR['black'] if hair_ref else None, beard=CHECK_HAIR['black'] if beard_ref else None)))
    if '--notint' not in sys.argv:
        for tag, kw in checks:
            shade = picture('tint', tinted(small, mask, refs, **kw)); mat = lit_material(pic, shade)
            shoot(REPORT / (cid + '_tint_' + tag + '.png'), head_c, (.25, 1, .08), head_span, 520, 520, 12)
            if tag.startswith('skin') or tag == 'all_changed': shoot(REPORT / (cid + '_tint_' + tag + '_body.png'), c, (.2, 1, .08), H * 1.1, 400, 500, 12)
            if tag.startswith('eyes') and 'eye' in L: shoot(REPORT / (cid + '_tint_' + tag + '_close.png'), (0, 0, L['eye'][2]), (0, 1, 0), 7 * L['eye_r'], 700, 420, 16)
            bpy.data.materials.remove(mat); bpy.data.images.remove(shade)
    pic_mesh = pic.data; bpy.data.objects.remove(pic, do_unlink=True); bpy.data.meshes.remove(pic_mesh); obj.hide_render = False; activate(obj)
    lit_material(obj, colour_path)
    # (the tile shows the character standing at ease: a T-pose export is pictured after the rig, with its arms lowered)
    if thumbs and not tpose: shoot(THUMBS / (cid + '.png'), c, (.35, 1, .12), H * 1.1, 512, 640, 48, True)

    # ---- rig
    if tpose:
        free = True; notes['arm_cut'] = {sd: {'free_already': True, 'pose': 'T'} for sd in ('Left', 'Right')}
        if long_hair:
            # Beyond the armpits nothing but the arms is at their height: what was not traced as arm there rests on
            # them, and is hair (a lock's dark underside, a curl standing off the sleeve).
            resting = ~hair & (label == 0) & (np.abs(co[:, 0]) > arms['Left']['pit'][0] + 1.5 * arms['Left']['radius']) & (co[:, 2] > L['crotch'] + .35 * L['torso'])
            notes['hair_resting_on_arms'] = int(resting.sum()); hair = hair | resting
            inside = hair_islands(co, edges, hair, L, arms, float(cfg['hairFloor'] * H) if 'hairFloor' in cfg else L['neck'] - .15 * H)
            notes['hair_islands'] = int(inside.sum())
            hair = hair | inside; label = np.where(inside, 0, label).astype(np.int8); set_flag(me, 'head_part', hair.astype(np.float32))
        if long_hair and free_arms_from_hair(obj, label, hair, notes, cpx):
            co = coords(me); tris = triangles(me); edges = edges_of(tris)
            label = np.round(get_flag(me, 'arm_label')).astype(np.int8)
        if 'arm_label' in me.attributes: me.attributes.remove(me.attributes['arm_label'])
    else:
        free = separate_arms(obj, L, arms, label, notes)
        co = coords(me); tris = triangles(me); edges = edges_of(tris)
        for key in [k for k in notes if k.endswith('_arm_touches_body')]: del notes[key]       # (what counts is the arm after the cut)
        tops = [d['armpit'] * H for d in notes['arm_cut'].values() if 'armpit' in d]
        arms, label = arm_chains(co, edges, L, notes, max(tops) if tops else None)
    head_part = get_flag(me, 'head_part') > .5
    # game mesh: the face keeps more of its triangles
    face = smooth((co[:, 1] - (L['head_y'] + .2 * L['head_hd'])) / (.2 * L['head_hd'])) * (co[:, 2] > L['neck']) * (co[:, 2] < L['neck'] + .75 * (H - L['neck']))
    vg = obj.vertex_groups.new(name='decimate')
    w = 1 - .8 * face
    for q in np.unique(np.round(w, 1)): vg.add(np.where(np.round(w, 1) == q)[0].tolist(), float(q), 'REPLACE')
    source_tris = len(me.polygons)
    defs, sp, knee_z = skeleton(co, L, arms); L['spine'] = [float(q) for q in sp]
    skin_weights(obj, co, edges, L, arms, label, sp, knee_z, head_part, long_hair)
    target = int(cfg.get('triangles', BODY_TRIS)); full = (co, *vertex_paint(me, cpx))
    if source_tris > target:
        activate(obj); mod = obj.modifiers.new('Game mesh', 'DECIMATE'); mod.ratio = target / source_tris; mod.use_collapse_triangulate = True
        mod.vertex_group = 'decimate'; mod.vertex_group_factor = 2.0
        bpy.ops.object.modifier_apply(modifier=mod.name)
        notes['texture_mended'] = mend_texture(obj, *full, cpx, cfg.get('mend', .3)); print('MENDED', cid, notes['texture_mended'], flush=True)
    obj.vertex_groups.remove(obj.vertex_groups['decimate'])
    for p in me.polygons: p.use_smooth = True
    arm = build_armature(obj, defs, L, arms, notes, heat='--heat' in sys.argv or cfg.get('weights') == 'heat')
    row = {'id': cid, 'name': cfg['name'], 'outfit': cfg.get('outfit', ''), 'outfitOf': cfg.get('outfitOf', ''), 'source': str(cfg['source']), 'height': H, 'source_triangles': source_tris, 'triangles': len(me.polygons),
           'vertices': len(me.vertices), 'neck': round(L['neck'] / H, 4), 'neckSeen': round(L['neck_seen'] / H, 4), 'crotch': round(L['crotch'] / H, 4),
           'crotchSeen': round(L['crotch_seen'] / H, 4), 'armsFree': bool(free) and not any(k.endswith('_arm_touches_body') for k in notes),
           'hasSkin': bool(cfg.get('skin', True)), 'hasIris': bool(eye_ref is not None and notes.get('iris_texels', 0) > 200), 'hasHair': hair_ref is not None, 'hasBeard': beard_ref is not None,
           'skinRef': [round(v, 4) for v in skin_ref], 'eyeRef': [round(v, 4) for v in (eye_ref or [.3, .2, .1])], 'hairRef': [round(v, 4) for v in (hair_ref or [.3, .2, .1])], 'beardRef': [round(v, 4) for v in (beard_ref or hair_ref or [.3, .2, .1])],
           'notes': notes}
    if not dry:
        obj.data.materials[0].name = cid + '_Mat'
        bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
        bpy.ops.export_scene.fbx(filepath=str(out / (cid + '.fbx')), **EXPORT)
    # acceptance poses, rendered after the export so the bind stays a T pose
    shoot(REPORT / (cid + '_tpose.png'), c, (0, 1, .05), H * 1.35, 500, 500, 6)
    shoot(REPORT / (cid + '_tpose_back.png'), c, (0, -1, .05), H * 1.35, 500, 500, 6)
    pose(arm, IDLE); shoot(REPORT / (cid + '_idle.png'), c, (.25, 1, .1), H * 1.15, 400, 500, 6); shoot(REPORT / (cid + '_idle_back.png'), c, (-.25, -1, .1), H * 1.15, 400, 500, 6)
    pose(arm, STRIDE); shoot(REPORT / (cid + '_stride.png'), c, (1, .35, .1), H * 1.15, 400, 500, 6)
    pose(arm, SIT); shoot(REPORT / (cid + '_sit.png'), c, (1, .5, .15), H * 1.15, 400, 500, 6)
    pose(arm, LOOK); shoot(REPORT / (cid + '_look.png'), c, (.25, 1, .1), H * 1.15, 400, 500, 6); shoot(REPORT / (cid + '_look_back.png'), c, (-.4, -1, .15), H * 1.15, 400, 500, 6)
    pose(arm, REACH); shoot(REPORT / (cid + '_reach.png'), c, (.1, 1, .1), H * 1.35, 500, 500, 6)
    pose(arm, HOLD); shoot(REPORT / (cid + '_hold.png'), c, (.7, 1, .15), H * 1.15, 400, 500, 6); shoot(REPORT / (cid + '_hold_back.png'), c, (-.7, -1, .15), H * 1.15, 400, 500, 6)
    # the same pose in numbers: triangles an edge of which grows by more than 2 % of the height (a few at each armpit
    # are cloth giving; dozens are something following the arms that should not - hair, or a part left behind)
    rest_co = coords(me); game_tris = triangles(me); posed_co = coords(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data)
    def longest_edges(q): return np.max(np.stack([np.linalg.norm(q[game_tris[:, i]] - q[game_tris[:, j]], axis=1) for i, j in ((0, 1), (1, 2), (2, 0))]), 0)
    row['notes']['stretched_arms_forward'] = int((longest_edges(posed_co) - longest_edges(rest_co) > .02 * H).sum())
    print('STRETCH', cid, row['notes']['stretched_arms_forward'], flush=True)
    if '--bones' in sys.argv or tpose:
        # the skeleton over the body in its bind pose (front and side): every joint must sit inside its part
        pose(arm, {})
        shoot_bones(REPORT / (cid + '_skeleton_front.png'), obj, arm, c, (0, 1, 0), H * 1.1, 520, 650)
        shoot_bones(REPORT / (cid + '_skeleton_side.png'), obj, arm, c, (1, 0, 0), H * 1.1, 520, 650)
    if thumbs and tpose:
        lit_material(obj, colour_path, out / (cid + '_normal.png'))
        pose(arm, TILE); shoot(THUMBS / (cid + '.png'), c, (.35, 1, .12), H * 1.1, 512, 640, 48, True)
        lit_material(obj, colour_path); pose(arm, {})
    print('CHARACTER', json.dumps(row, default=float), '%.0fs' % (time.time() - t0), flush=True)
    return row


if __name__ == '__main__':
    # (run by Blender itself - blender -b --factory-startup -P Tools/prepare_character.py -- [id ...] - only what follows "--" is ours)
    ids = [a for a in (sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]) if not a.startswith('--')]
    dry = '--dry' in sys.argv; thumbs = '--nothumb' not in sys.argv
    registry = json.loads(REGISTRY.read_text())
    root = os.environ.get('SIDNEY_CHARACTER_SOURCE', registry.get('sourceRoot', '.'))
    order = [c['id'] for c in registry['characters']]
    if len(set(order)) != len(order): raise SystemExit('characters.json: two characters share an id')
    unknown = [i for i in ids if i not in order]
    if unknown: raise SystemExit('not in characters.json: ' + ', '.join(unknown))
    manifest_path = OUT / 'characters_manifest.json'
    manifest = json.loads(manifest_path.read_text()) if manifest_path.exists() else {'characters': []}
    failed = []
    for cfg in registry['characters']:
        if ids and cfg['id'] not in ids: continue
        try: row = prepare(cfg, root, dry, thumbs)
        except Exception as e:
            import traceback; traceback.print_exc(); failed.append(cfg['id']); print('FAILED', cfg['id'], e, flush=True); continue
        if manifest_path.exists(): manifest = json.loads(manifest_path.read_text())      # (read again: another character may have been prepared meanwhile)
        manifest['characters'] =[r for r in manifest['characters'] if r['id'] != row['id'] and r['id'] in order] + [row]
        manifest['characters'].sort(key=lambda r: order.index(r['id']))
        if not dry: manifest_path.write_text(json.dumps(manifest, indent=1, default=float))
    print('DONE' if not failed else 'DONE with failures: ' + ', '.join(failed), flush=True)
    if failed: sys.exit(1)
