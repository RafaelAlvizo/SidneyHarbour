"""Preview sheets for the vehicles & boats pass.  Emulates the Unity side a little: shared
material tints (sidney_materials.json colour x vertex colour), single-sided (culled) faces and
the transparent Sidney/Glass.

    python prev_vehicles.py -- <out dir> player|cars|boats|ids <id> ... [--w 2000 --h 700]
"""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy
from mathutils import Vector
from cozylib import reset

TINT = {
    'M_CarTail': (0.75, 0.12, 0.1), 'M_Rubber': (0.22, 0.22, 0.24), 'M_CarLight': (0.95, 0.95, 0.93),
    'M_LampGlow': (1.0, 0.9, 0.72), 'M_Wood': (0.86, 0.68, 0.5), 'M_Canvas': (0.97, 0.94, 0.9),
    'M_PaintedMetal': (0.85, 0.85, 0.85), 'M_Metal': (0.9, 0.9, 0.9), 'M_Trim': (0.97, 0.97, 0.97),
}


def fix_materials():
    for m in bpy.data.materials:
        if not m.use_nodes or m.name in ('ground',):
            continue
        nt = m.node_tree
        bsdf = nt.nodes.get('Principled BSDF')
        out = nt.nodes.get('Material Output')
        if bsdf is None or out is None:
            continue
        attr = [n for n in nt.nodes if n.type == 'VERTEX_COLOR']
        if attr and m.name in TINT:
            mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
            mix.inputs['Factor'].default_value = 1.0
            nt.links.new(attr[0].outputs['Color'], mix.inputs['A'])
            mix.inputs['B'].default_value = (*TINT[m.name], 1)
            nt.links.new(mix.outputs['Result'], bsdf.inputs['Base Color'])
            if m.name == 'M_LampGlow':
                nt.links.new(mix.outputs['Result'], bsdf.inputs['Emission Color'])
                bsdf.inputs['Emission Strength'].default_value = 0.35
        if m.name in ('M_CarLight',):
            bsdf.inputs['Emission Strength'].default_value = 0.15
        bsdf.inputs['Roughness'].default_value = 0.45
        geo = nt.nodes.new('ShaderNodeNewGeometry')
        tr = nt.nodes.new('ShaderNodeBsdfTransparent')
        mixs = nt.nodes.new('ShaderNodeMixShader')
        if m.name == 'M_GlassClear':
            gl = nt.nodes.new('ShaderNodeBsdfGlossy'); gl.inputs['Roughness'].default_value = 0.05
            gl.inputs['Color'].default_value = (0.75, 0.9, 0.95, 1)
            fr = nt.nodes.new('ShaderNodeLayerWeight'); fr.inputs['Blend'].default_value = 0.2
            add = nt.nodes.new('ShaderNodeMath'); add.operation = 'ADD'; add.use_clamp = True
            add.inputs[1].default_value = 0.08
            nt.links.new(fr.outputs['Fresnel'], add.inputs[0])
            nt.links.new(add.outputs[0], mixs.inputs['Fac'])
            nt.links.new(tr.outputs[0], mixs.inputs[1]); nt.links.new(gl.outputs[0], mixs.inputs[2])
        else:
            nt.links.new(geo.outputs['Backfacing'], mixs.inputs['Fac'])
            nt.links.new(bsdf.outputs[0], mixs.inputs[1]); nt.links.new(tr.outputs[0], mixs.inputs[2])
        nt.links.new(mixs.outputs[0], out.inputs['Surface'])


def bounds(objs):
    mn = Vector((1e9,) * 3); mx = -mn
    for o in objs:
        for oo in [o] + [c for c in o.children_recursive if c.type == 'MESH']:
            for c in oo.bound_box:
                v = oo.matrix_world @ Vector(c); mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    return mn, mx


def render(path, objs, w=1800, h=650, d=(0.55, -1.0, 0.42), lens=50, dist=1.0, samples=24, gap=0.7, rows=None,
           ground=(0.42, 0.40, 0.38), sky=(0.55, 0.53, 0.52), water=False, sun_az=-35):
    sc = bpy.context.scene
    bpy.context.view_layer.update()
    rows = rows or [objs]
    yoff = 0.0
    for row in rows:
        x = 0.0
        rowdepth = 0.0
        for o in row:
            mn, mx = bounds([o])
            o.location.x += x - mn.x
            o.location.y += yoff
            x += (mx.x - mn.x) + gap
            rowdepth = max(rowdepth, mx.y - mn.y)
            bpy.context.view_layer.update()
        yoff -= rowdepth + gap * 3
    # centre rows on x
    for row in rows:
        mn, mx = bounds(row)
        for o in row:
            o.location.x -= (mn.x + mx.x) / 2
    bpy.context.view_layer.update()
    mn, mx = bounds(objs)
    bpy.ops.mesh.primitive_plane_add(size=1, location=((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, 0 if not water else -0.05))
    g = bpy.context.object
    g.scale = ((mx.x - mn.x) * 4 + 60, (mx.y - mn.y) * 4 + 60, 1)
    m = bpy.data.materials.new('ground'); m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*((0.12, 0.42, 0.62) if water else ground), 1)
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.3 if water else 0.8
    g.data.materials.append(m)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'; sc.cycles.use_denoising = False
    sc.cycles.max_bounces = 4; sc.cycles.transparent_max_bounces = 16
    sc.render.resolution_x = w; sc.render.resolution_y = h
    sc.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (*sky, 1); world.node_tree.nodes['Background'].inputs[1].default_value = 1.2
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(42), 0, math.radians(sun_az)); sun.data.energy = 3.2; sun.data.angle = math.radians(12)
    sun.data.color = (1.0, 0.93, 0.82)
    ctr = (mn + mx) / 2; size = (mx - mn).length
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    dv = Vector(d).normalized()
    cam.data.lens = lens
    hf = 2 * math.atan(18 / lens); vf = 2 * math.atan(18 / lens * h / w)
    ext_x = (mx.x - mn.x) / 2 * 1.06; ext_z = math.hypot(mx.z - mn.z, (mx.y - mn.y) * abs(dv.z)) / 2 * 1.15
    D = max(ext_x / math.tan(hf / 2), ext_z / math.tan(vf / 2)) + (mx.y - mn.y) / 2
    cam.location = ctr + dv * D * dist
    cam.rotation_euler = (-dv).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_end = size * 20
    fix_materials()
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print('rendered', path)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:]
    outdir = args[0]; mode = args[1]; rest = args[2:]
    W = int(rest[rest.index('--w') + 1]) if '--w' in rest else 2000
    H = int(rest[rest.index('--h') + 1]) if '--h' in rest else 720
    rest = [r for i, r in enumerate(rest) if not r.startswith('--') and not (i > 0 and rest[i - 1] in ('--w', '--h'))]
    os.makedirs(outdir, exist_ok=True)
    reset()
    if mode == 'player':
        import make_player_car as mp
        objs = []
        for yaw in (205, 90, -28, 180):        # camera sits at -Y: 180 shows the nose
            o = mp.car(); o.rotation_euler.z = math.radians(yaw)
            objs.append(o)
        render(os.path.join(outdir, 'player_car.png'), objs, w=W, h=H, d=(0.0, -1.0, 0.32), lens=60, dist=1.0, gap=0.9)
    elif mode == 'cars':
        import make_vehicles as mv
        ids = rest or (['car_%d' % i for i in range(12)] + ['vehicle_taxi', 'vehicle_delivery'])
        objs = [mv.build(i) for i in ids]
        for o in objs:
            o.rotation_euler.z = math.radians(180 + 30)
        half = (len(objs) + 1) // 2
        rows = [objs[:half], objs[half:]] if len(objs) > 5 else [objs]
        render(os.path.join(outdir, 'cars.png' if not rest else 'cars_' + '_'.join(rest) + '.png'), objs, w=W, h=H, d=(0.0, -1.0, 0.55), lens=50, dist=1.0, gap=0.8, rows=rows)
    elif mode == 'boats':
        import make_boats as mbt
        ids = rest or mbt.ALL
        objs = [mbt.build(i) for i in ids]
        for o in objs:
            o.rotation_euler.z = math.radians(180 + 60)
        half = (len(objs) + 1) // 2
        rows = [objs[:half], objs[half:]] if len(objs) > 4 else [objs]
        render(os.path.join(outdir, 'boats.png' if not rest else 'boats_' + '_'.join(rest) + '.png'), objs, w=W, h=H, d=(0.15, -1.0, 0.45), lens=50, dist=1.0, gap=1.5, rows=rows, water=True, sky=(0.62, 0.78, 0.95))
    elif mode == 'views':
        import make_vehicles as mv
        import make_player_car as mp
        objs = []
        for i in rest:
            for yaw in (205, -28):
                o = mp.car() if i == 'vehicle_player' else mv.build(i)
                o.rotation_euler.z = math.radians(yaw)
                objs.append(o)
        render(os.path.join(outdir, 'views_' + '_'.join(rest) + '.png'), objs, w=W, h=H, d=(0.0, -1.0, 0.36), lens=60, dist=1.0, gap=0.6)
