import bpy, math
from mathutils import Vector
def render(path, objs, w=1600, h=700, elev=0.45, side=0.35, ground=True, ortho=False, lens=50, dist=1.0, samples=24, sun_az=40, yd=-1.0):
    sc = bpy.context.scene
    x = 0.0
    for o in objs:
        mn = Vector((1e9,)*3); mx = -mn
        for c in o.bound_box:
            v = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
        o.location.x += x - mn.x
        x += (mx.x - mn.x) + 0.8
    bpy.context.view_layer.update()
    mn = Vector((1e9,)*3); mx = -mn
    for o in objs:
        for c in o.bound_box:
            v = o.matrix_world @ Vector(c); mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    if ground:
        bpy.ops.mesh.primitive_plane_add(size=1, location=((mn.x+mx.x)/2, (mn.y+mx.y)/2, 0)); g = bpy.context.object
        g.scale = ((mx.x-mn.x)*3+40, (mx.y-mn.y)*3+40, 1)
        m = bpy.data.materials.new('ground'); m.use_nodes=True; m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(0.45,0.7,0.35,1); g.data.materials.append(m)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'; sc.cycles.use_denoising = False
    sc.render.resolution_x = w; sc.render.resolution_y = h
    sc.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (0.62, 0.8, 1, 1); world.node_tree.nodes['Background'].inputs[1].default_value = 1.0
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(45), 0, math.radians(sun_az)); sun.data.energy = 3.5; sun.data.angle = math.radians(8)
    ctr = (mn + mx) / 2; size = (mx - mn).length
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    d = Vector((side, yd, elev)).normalized()
    if ortho:
        cam.data.type = 'ORTHO'; cam.data.ortho_scale = max(mx.x-mn.x, (mx.z-mn.z)*w/h) * 1.1
        cam.location = ctr + d * size * 2
    else:
        cam.data.lens = lens
        cam.location = ctr + d * size * 0.9 * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_end = size * 20
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
