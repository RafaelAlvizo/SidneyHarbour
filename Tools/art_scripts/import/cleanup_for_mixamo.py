"""Cleans an AI-generated character GLB for Mixamo (no modelling — only transforms, decimation, export).

  python cleanup_for_mixamo.py -- <raw.glb> <out.fbx> <preview dir> [--height 1.435] [--tris 20000] [--yaw 0]

* applies transforms, optional yaw so the character faces -Y in Blender (front view), which exports
  as +Z forward in Unity / Mixamo with axis_forward='-Z', axis_up='Y';
* welds the seam-split TRELLIS mesh, then decimates (collapse) to about --tris triangles keeping the
  original UVs and textures (--bake 1 instead re-unwraps and bakes colour + normals from the full mesh);
* scales to --height metres and puts the origin between the feet;
* unpacks the textures next to the FBX and embeds them in it;
* re-imports the FBX and renders front + side previews (Workbench, textured) to check it."""
import bpy, sys, os, time
import numpy as np
from mathutils import Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
raw, out_fbx, prev_dir = [os.path.abspath(x) for x in argv[:3]]
opt = {'--height': 1.435, '--tris': 25000, '--yaw': 0.0, '--tex': 2048, '--bake': 0}
for i, a in enumerate(argv):
    if a in opt: opt[a] = float(argv[i + 1])
t0 = time.time()
def log(*a): print('[cleanup %.1fs]' % (time.time() - t0), *a, flush=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=raw)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in bpy.data.objects: o.select_set(o.type == 'MESH')
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1: bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
# drop any empties / parents the importer created, keeping the world transform
mw = ob.matrix_world.copy(); ob.parent = None; ob.matrix_world = mw
for o in [o for o in bpy.data.objects if o != ob]: bpy.data.objects.remove(o)
ob.name = 'boy'; ob.data.name = 'boy'
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
if opt['--yaw']:
    ob.data.transform(Matrix.Rotation(np.radians(opt['--yaw']), 4, 'Z'))
me = ob.data; me.calc_loop_triangles()
log('imported', len(me.vertices), 'verts', len(me.loop_triangles), 'tris')
# TRELLIS splits the mesh at every UV seam (a triangle soup of tiny charts): weld it back together.
# UVs live per face-corner, so the original texture mapping is untouched.
import bmesh
bm = bmesh.new(); bm.from_mesh(me)
nv = len(bm.verts); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bm.to_mesh(me); bm.free(); me.update()
log('welded', nv, '->', len(me.vertices), 'verts')

# (optional) keep the full-detail original to re-bake the texture onto the reduced mesh
hi = None
if opt['--bake']:
    hi = ob.copy(); hi.data = ob.data.copy(); hi.name = 'boy_high'; bpy.context.scene.collection.objects.link(hi)
# decimate (collapse; on the welded mesh Blender keeps UV seams, so the texture stays put)
before = len(me.loop_triangles)
mod = ob.modifiers.new('Decimate', 'DECIMATE'); mod.decimate_type = 'COLLAPSE'
mod.ratio = min(1.0, opt['--tris'] / max(1, before)); mod.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=mod.name)
me = ob.data; me.calc_loop_triangles()
log('decimated', before, '->', len(me.loop_triangles), 'tris')

if opt['--bake']:
    # ---- bake: fresh UVs on the reduced mesh, base colour transferred from the full-detail model
    tex_size = int(opt.get('--tex', 2048))
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    old_uv = me.uv_layers.active.name
    new_uv = me.uv_layers.new(name='UVMap_baked'); me.uv_layers.active = new_uv
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=np.radians(60), island_margin=0.004, area_weight=0.0, scale_to_bounds=True)
    # the head (top ~45% of a chibi) gets 2x the texture density, so eyes and mouth stay sharp
    bpy.ops.object.mode_set(mode='OBJECT')
    zs = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', zs); zs = zs.reshape(-1, 3)[:, 2]
    zcut = zs.min() + (zs.max() - zs.min()) * 0.55
    uv = me.uv_layers.active.data
    zcut = float(zcut)
    # scale head islands up, then repack everything (packing keeps the relative scale)
    head = [poly for poly in me.polygons if poly.center.z > zcut]
    for poly in head:
        for i in poly.loop_indices: uv[i].uv = uv[i].uv * 2.0
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin=0.004)
    bpy.ops.object.mode_set(mode='OBJECT')
    baked = bpy.data.images.new('boy_basecolor', tex_size, tex_size, alpha=False)
    mat = bpy.data.materials.new('boy'); mat.use_nodes = True
    nt = mat.node_tree; bsdf = nt.nodes['Principled BSDF']
    tn = nt.nodes.new('ShaderNodeTexImage'); tn.image = baked
    nt.links.new(tn.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.75; bsdf.inputs['Metallic'].default_value = 0.0
    nt.nodes.active = tn
    me.materials.clear(); me.materials.append(mat)
    # the source shows its base colour as pure emission, so no lighting is baked in
    for m in hi.data.materials:
        if not m or not m.node_tree: continue
        t = m.node_tree; src = None
        for n in t.nodes:
            if n.type == 'BSDF_PRINCIPLED' and n.inputs['Base Color'].links: src = n.inputs['Base Color'].links[0].from_socket
        out = next(n for n in t.nodes if n.type == 'OUTPUT_MATERIAL')
        em = t.nodes.new('ShaderNodeEmission')
        if src: t.links.new(src, em.inputs['Color'])
        t.links.new(em.outputs['Emission'], out.inputs['Surface'])
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 1
    hi.select_set(True); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.bake(type='EMIT', use_selected_to_active=True, cage_extrusion=0.03, max_ray_distance=0.09, margin=16)
    log('baked base colour', tex_size, 'px onto the reduced mesh')
    # tangent-space normal map from the full-detail model: the 25k mesh shades as smoothly as the original
    nimg = bpy.data.images.new('boy_normal', tex_size, tex_size, alpha=False); nimg.colorspace_settings.name = 'Non-Color'
    nt_n = nt.nodes.new('ShaderNodeTexImage'); nt_n.image = nimg; nt_n.interpolation = 'Linear'
    nm = nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(nt_n.outputs['Color'], nm.inputs['Color']); nt.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    nt.nodes.active = nt_n
    bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', use_selected_to_active=True, cage_extrusion=0.03, max_ray_distance=0.09, margin=16)
    log('baked normal map', tex_size, 'px')
    bpy.data.objects.remove(hi)
    me.uv_layers.remove(me.uv_layers[old_uv]); me.uv_layers.active = me.uv_layers['UVMap_baked']; me.uv_layers['UVMap_baked'].active_render = True
    for img in [i for i in bpy.data.images if i not in (baked, nimg)]: bpy.data.images.remove(img)

# scale to the player's height, origin at the feet (centre of the footprint, lowest point)
co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
mn, mx = co.min(0), co.max(0)
s = opt['--height'] / (mx[2] - mn[2])
centre = np.array([(mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2, mn[2]])
me.transform(Matrix.Scale(s, 4) @ Matrix.Translation(-centre))
me.update()
co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3)
log('scaled x%.3f, bbox' % s, co.min(0).round(3), co.max(0).round(3))
# the GLB's custom normals don't survive decimation (faceted look): recompute soft normals
bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
if me.has_custom_normals: bpy.ops.mesh.customdata_custom_splitnormals_clear()
for p in me.polygons: p.use_smooth = True
me.set_sharp_from_angle(angle=np.radians(60))

# textures: unpack to files next to the FBX, then embed them
tex_dir = os.path.join(os.path.dirname(out_fbx), 'textures'); os.makedirs(tex_dir, exist_ok=True)
for i, img in enumerate(bpy.data.images):
    if img.size[0] == 0: continue
    users = [n for m in me.materials if m and m.node_tree for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image == img]
    role = {'boy_basecolor': 'basecolor', 'boy_normal': 'normal'}.get(img.name, 'tex%d' % i)
    for n in users:
        for l in n.outputs['Color'].links:
            if l.to_node.type == 'NORMAL_MAP': role = 'normal'
            elif l.to_node.type in ('SEPARATE_COLOR', 'SEPRGB', 'SEPARATE_RGB'): role = 'metalrough'
            elif l.to_socket.name == 'Base Color': role = 'basecolor'
            else: role = l.to_node.type.lower()
    path = os.path.join(tex_dir, 'boy_%s.png' % role)
    img.filepath_raw = path; img.file_format = 'PNG'; img.save()
    img.filepath = path
    if img.packed_file: img.unpack(method='REMOVE')
    log('texture', img.name, tuple(img.size), '->', path)

bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
os.makedirs(os.path.dirname(out_fbx), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=False,
                         mesh_smooth_type='FACE', path_mode='COPY', embed_textures=True, use_mesh_modifiers=True)
log('exported', out_fbx, os.path.getsize(out_fbx) // 1024, 'KB')

# ---- verify: re-import the FBX and render front + side previews
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=out_fbx)
obs = [o for o in bpy.data.objects if o.type == 'MESH']
dg = bpy.context.evaluated_depsgraph_get()
tris = 0; pts = []
for o in obs:
    m = o.data; m.calc_loop_triangles(); tris += len(m.loop_triangles)
    c = np.empty(len(m.vertices) * 3, np.float32); m.vertices.foreach_get('co', c)
    M = np.array(o.matrix_world); pts.append(c.reshape(-1, 3) @ M[:3, :3].T + M[:3, 3])
p = np.concatenate(pts); h = p[:, 2].max() - p[:, 2].min()
log('re-imported: tris', tris, 'height %.3f m' % h, 'feet z %.3f' % p[:, 2].min(), 'images', [(i.name, tuple(i.size)) for i in bpy.data.images])
sc = bpy.context.scene
# Cycles (shows the normal map, unlike Workbench): soft key + fill + rim, light grey studio
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 48; sc.cycles.use_denoising = False
sc.render.resolution_x = 900; sc.render.resolution_y = 1100; sc.render.film_transparent = False
sc.view_settings.view_transform = 'Standard'
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.55, 0.56, 0.6, 1); world.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.9
for name, rot, energy in (('key', (np.radians(50), 0, np.radians(-35)), 3.2), ('fill', (np.radians(60), 0, np.radians(60)), 1.2), ('rim', (np.radians(-60), 0, np.radians(180)), 2.0)):
    ld = bpy.data.lights.new(name, 'SUN'); ld.energy = energy; ld.angle = np.radians(12)
    lo = bpy.data.objects.new(name, ld); lo.rotation_euler = rot; sc.collection.objects.link(lo)
cam_data = bpy.data.cameras.new('cam'); cam_data.type = 'ORTHO'; cam_data.ortho_scale = h * 1.2
cam = bpy.data.objects.new('cam', cam_data); sc.collection.objects.link(cam); sc.camera = cam
os.makedirs(prev_dir, exist_ok=True)
for name, pos, rot in (('front', (0, -6, h / 2), (np.radians(90), 0, 0)), ('side', (6, 0, h / 2), (np.radians(90), 0, np.radians(90)))):
    cam.location = pos; cam.rotation_euler = rot
    sc.render.filepath = os.path.join(prev_dir, 'boy_preview_%s.png' % name)
    bpy.ops.render.render(write_still=True)
    log('preview', sc.render.filepath)
