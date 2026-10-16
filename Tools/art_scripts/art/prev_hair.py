import sys, os, math; sys.path.insert(0, os.path.dirname(__file__))
from make_characters import *
import bpy
PREV_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Reports', 'Sidney', 'art_preview', 'characters')  # (prev_chibi.py is the newer, fuller previewer)
from mathutils import Vector
reset()
args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
styles = args[1:] or ['shoulder', 'bob', 'pixie', 'bun', 'curly', 'ponytail']
objs = []
for i, st in enumerate(styles):
    s = resolve_patterns(dict(CAST[-1], id='p_' + st, hair=st, hair_color='#9A948B'))
    arm, body = make_character(s)
    arm.location.x = i * 0.75
    objs.append(arm)
bpy.context.view_layer.update()
top = max((o.matrix_world @ Vector(c)).z for a in objs for o in a.children for c in o.bound_box)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = False
sc.render.resolution_x = 2000; sc.render.resolution_y = 1000; sc.view_settings.view_transform = 'Standard'
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (0.62, 0.8, 1, 1)
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
sun.rotation_euler = (math.radians(50), 0, math.radians(200)); sun.data.energy = 3.5
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; n = len(styles); cam.data.ortho_scale = 0.75 * n
cx = 0.75 * (n - 1) / 2
for name, yd in (('front', 1), ('back', -1), ('side', 0)):
    if yd == 0: d = Vector((1, 0.15, 0.12)).normalized()
    else: d = Vector((0.25 * yd, yd, 0.15)).normalized()
    # hair renders: two rows top=front-ish
    cam.location = Vector((cx, 0, top - 0.25)) + d * 10
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    if yd == 0:
        # side: view one at a time is messy; shift cam
        pass
    sc.render.filepath = os.path.join(PREV_DIR, 'hair_%s.png' % name)
    bpy.ops.render.render(write_still=True)
