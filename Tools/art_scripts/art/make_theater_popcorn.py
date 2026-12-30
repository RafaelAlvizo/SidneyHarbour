"""The Star Theater's popcorn tub: the Meshy model made light enough for the game (Blender 5.2).

    blender -b --factory-startup -P Tools/art_scripts/art/make_theater_popcorn.py -- <repo root> [--preview <file.png>]

Takes the model in ArtSource/StarTheater/Meshy_AI_Popcorn*/ (2.7 million triangles, 94 MB), reduces it to about TRIS, gives it
a clean layout and bakes the original's colours onto it.  0.62 m high, the pivot at the middle of its base.
Writes Assets/Sidney/StarTheater/Models/theater_popcorn.fbx (material M_TheaterPopcorn), its line in theater.json, and
Textures/T_TheaterPopcorn.png.
"""
import bpy, sys, os, glob, json, math
from mathutils import Matrix, Vector
A = sys.argv[sys.argv.index('--') + 1:]; ROOT = os.path.abspath(A[0]); PREVIEW = A[A.index('--preview') + 1] if '--preview' in A else None
TRIS, SIZE, HEIGHT = 9000, 1024, 0.62
OUT = os.path.join(ROOT, 'Assets/Sidney/StarTheater')
src = glob.glob(os.path.join(ROOT, 'ArtSource/StarTheater/Meshy_AI_Popcorn*/**/*.fbx'), recursive=True)[0]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
sc = bpy.context.scene; high = [o for o in bpy.data.objects if o.type == 'MESH'][0]
high.data.transform(high.matrix_world); high.matrix_world = Matrix.Identity(4); high.parent = None
lo = Vector([min(v.co[i] for v in high.data.vertices) for i in range(3)]); hi = Vector([max(v.co[i] for v in high.data.vertices) for i in range(3)])
base = [v.co for v in high.data.vertices if v.co.z < lo.z + 0.03 * (hi.z - lo.z)]          # (centred on the tub, not on the kernels round it)
cx, cy = (min(c.x for c in base) + max(c.x for c in base)) / 2, (min(c.y for c in base) + max(c.y for c in base)) / 2
k = HEIGHT / (hi.z - lo.z); high.data.transform(Matrix.Scale(k, 4) @ Matrix.Translation((-cx, -cy, -lo.z)))
print('POPCORN source', len(high.data.polygons), 'faces; size', [round(d * k, 3) for d in hi - lo])
tex = os.path.join(os.path.dirname(src), os.path.basename(src)[:-4] + '.png')
def material(name, img):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; t = nt.nodes.new('ShaderNodeTexImage'); t.image = img; nt.nodes.active = t; return m, nt, t
m, nt, t = material('high', bpy.data.images.load(tex)); nt.nodes.clear()
t = nt.nodes.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(tex, check_existing=True); e = nt.nodes.new('ShaderNodeEmission'); o = nt.nodes.new('ShaderNodeOutputMaterial')
nt.links.new(t.outputs[0], e.inputs[0]); nt.links.new(e.outputs[0], o.inputs[0]); high.data.materials.clear(); high.data.materials.append(m)

low = high.copy(); low.data = high.data.copy(); low.name = low.data.name = 'theater_popcorn'; sc.collection.objects.link(low)
bpy.ops.object.select_all(action='DESELECT'); low.select_set(True); bpy.context.view_layer.objects.active = low
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.remove_doubles(threshold=0.0002); bpy.ops.object.mode_set(mode='OBJECT')
d = low.modifiers.new('d', 'DECIMATE'); d.ratio = TRIS / max(1, len(low.data.polygons)); d.use_collapse_triangulate = True; bpy.ops.object.modifier_apply(modifier='d')
while low.data.uv_layers: low.data.uv_layers.remove(low.data.uv_layers[0])
low.data.uv_layers.new(name='UVMap'); low.data.shade_smooth()
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004); bpy.ops.object.mode_set(mode='OBJECT')
img = bpy.data.images.new('T_TheaterPopcorn', SIZE, SIZE); low.data.materials.clear(); m2, nt2, t2 = material('M_TheaterPopcorn', img); low.data.materials.append(m2)
sc.render.engine = 'CYCLES'; sc.cycles.samples = 4; sc.cycles.device = 'CPU'; sc.view_settings.view_transform = 'Standard'
high.select_set(True); low.select_set(True); bpy.context.view_layer.objects.active = low; nt2.nodes.active = t2
bpy.ops.object.bake(type='EMIT', use_selected_to_active=True, cage_extrusion=0.012, max_ray_distance=0.03, margin=6)
png = os.path.join(OUT, 'Textures/T_TheaterPopcorn.png'); img.filepath_raw = png; img.file_format = 'PNG'; img.save()
nt2.links.new(t2.outputs[0], nt2.nodes['Principled BSDF'].inputs['Base Color']); nt2.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.6
bpy.data.objects.remove(high)
size = [round(v, 3) for v in low.dimensions]; print('POPCORN game', len(low.data.polygons), 'triangles; size', size)
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cozylib import export
if PREVIEW:
    from make_theater_view import view
    view(PREVIEW, (0, 0, 0.3), 1.0)
export([low], os.path.join(OUT, 'Models/theater_popcorn.fbx'))
path = os.path.join(OUT, 'Models/theater.json'); info = json.load(open(path))
info['theater_popcorn'] = dict(size=size, min=[round(min(v.co[i] for v in low.data.vertices), 3) for i in range(3)], tris=len(low.data.polygons), materials=['M_TheaterPopcorn'])
json.dump(info, open(path, 'w'), indent=1, sort_keys=True)
