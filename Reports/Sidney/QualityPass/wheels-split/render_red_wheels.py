import sys, math
from pathlib import Path
import bpy
from mathutils import Vector
fbx, out = sys.argv[-2], Path(sys.argv[-1]); out.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
red = bpy.data.materials.new('red'); red.use_nodes = True
red.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.9, .05, .05, 1)
red.diffuse_color = (.9, .05, .05, 1)
grey = bpy.data.materials.new('grey'); grey.use_nodes = True; grey.diffuse_color = (.6, .6, .6, 1)
grey.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.6, .6, .6, 1)
spin = float(sys.argv[-3])
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    o.data.materials.clear(); o.data.materials.append(red if o.name.startswith('Wheel') else grey)
    print(o.name, len(o.data.polygons), tuple(round(v, 3) for v in o.matrix_world.translation))
    if o.name.startswith('Wheel') and spin:
        # spin about the wheel axle (world X) and steer the fronts, as the game does
        o.rotation_mode = 'XYZ'
        steer = math.radians(30) if '_F' in o.name else 0
        o.matrix_world = o.matrix_world @ __import__('mathutils').Matrix.Rotation(0, 4, 'X')
        loc = o.matrix_world.translation.copy()
        from mathutils import Matrix
        o.matrix_world = Matrix.Translation(loc) @ Matrix.Rotation(steer, 4, 'Z') @ Matrix.Rotation(math.radians(spin), 4, 'X') @ Matrix.Translation(-loc) @ o.matrix_world
sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
sc.render.resolution_x = sc.render.resolution_y = 900
sc.world = bpy.data.worlds.new('w'); sc.world.color = (.15, .15, .15)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)]); c = (lo+hi)/2
for name, d, scale, target in [('side', (-1, 0, 0), 4.0, c), ('below', (0, 0, -1), 4.0, c), ('front34', (-1, 1.2, -.15), 2.2, None), ('wheelclose', (-1, .3, .05), 1.0, None), ('under34', (-.6, .8, -1), 2.5, None), ('rl_under', (.5, .25, -1), 1.1, 'RL'), ('fl_under', (.5, -.25, -1), 1.1, 'FL'), ('rl_back', (-.3, -1, -.1), 1.1, 'RL')]:
    tgt = target if not isinstance(target, str) and target is not None else None
    if isinstance(target, str):
        tgt = bpy.data.objects['Wheel_'+target].matrix_world.translation.copy()
    elif tgt is None:
        w = [o for o in meshes if o.name.startswith('Wheel') and o.matrix_world.translation.x < 0 and o.matrix_world.translation.y > 0][0]
        tgt = w.matrix_world.translation.copy()
    bpy.ops.object.camera_add(location=tgt + Vector(d).normalized()*8)
    cam = bpy.context.object; cam.rotation_euler = (tgt - cam.location).to_track_quat('-Z', 'Y' if d != (0, 0, -1) else 'X').to_euler()
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = scale; sc.camera = cam
    sc.render.filepath = str(out/f'{name}.png'); bpy.ops.render.render(write_still=True)
