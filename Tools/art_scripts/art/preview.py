import bpy, sys, math, mathutils, os
args = sys.argv[sys.argv.index('--')+1:]
out = args[0]; files = args[1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
x = 0
for f in files:
    before = set(bpy.data.objects)
    if f.endswith('.blend'):
        with bpy.data.libraries.load(f) as (src, dst): dst.objects = src.objects
        for o in dst.objects: sc.collection.objects.link(o)
    elif f.endswith('.fbx'): bpy.ops.import_scene.fbx(filepath=f)
    else: bpy.ops.import_scene.gltf(filepath=f)
    new = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in new if o.parent is None]
    # bounds
    mn = mathutils.Vector((1e9,)*3); mx = -mn
    for o in new:
        if o.type == 'MESH':
            for c in o.bound_box:
                w = o.matrix_world @ mathutils.Vector(c); mn = mathutils.Vector(map(min, mn, w)); mx = mathutils.Vector(map(max, mx, w))
    w = mx.x - mn.x
    for r in roots: r.location.x += x - mn.x
    x += w + 1.0
sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.device = 'CPU'
sc.render.resolution_x = int(args[0].split('@')[1]) if '@' in out else 1600; sc.render.resolution_y = 600
out = out.split('@')[0]
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (0.75, 0.85, 1, 1); world.node_tree.nodes['Background'].inputs[1].default_value = 0.8
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun); sun.rotation_euler = (math.radians(50), 0, math.radians(30)); sun.data.energy = 3
# camera framing all
mn = mathutils.Vector((1e9,)*3); mx = -mn
for o in sc.objects:
    if o.type == 'MESH':
        for c in o.bound_box:
            w = o.matrix_world @ mathutils.Vector(c); mn = mathutils.Vector(map(min, mn, w)); mx = mathutils.Vector(map(max, mx, w))
ctr = (mn + mx) / 2; size = (mx - mn).length
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = max(mx.x - mn.x, (mx.z - mn.z) * 2.7) * 1.08
d = mathutils.Vector((0.0, -1.0, 0.55)).normalized()
cam.location = ctr + d * size * 2; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
cam.data.clip_end = size * 10
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
print('rendered', out)
