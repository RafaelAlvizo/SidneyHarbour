"""Preview renders for the storybook building kit.

  python prev_buildings.py -- <png> sheet <id> [<id> ...]      a row of buildings, 3/4 front view
  python prev_buildings.py -- <png> street <id> [<id> ...]     buildings side by side along a street
  python prev_buildings.py -- <png> night  <id> [<id> ...]     same street at night (window glow)
  python prev_buildings.py -- <png> close  <id>                one building, close 3/4 view

Materials approximate the Unity look: vertex colour x the material's palette tint (bldkit.MULT),
a little extra saturation (Sidney/Lit _Sat), interior-mapped windows shown as glassy panes that
glow warm at night."""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy
from mathutils import Vector
import make_buildings as MBD
from bldkit import MULT, reset

args = sys.argv[sys.argv.index('--') + 1:]
OUTPNG, MODE, IDS = args[0], args[1], args[2:]
NIGHT = MODE == 'night'


def build(i):
    for name, fn in MBD.jobs():
        if name == i:
            return MBD.build_budgeted(name, fn)
    raise KeyError(i)


def lin(c):
    return tuple(x ** 2.2 for x in c)


def setup_material(m):
    name = m.name.split('.')[0]
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bsdf.outputs[0], out.inputs[0])
    attr = nt.nodes.new('ShaderNodeVertexColor'); attr.layer_name = 'Col'
    bsdf.inputs['Roughness'].default_value = 0.65
    if name in ('M_Window', 'M_ShopWindow'):
        shop = name == 'M_ShopWindow'
        tc = nt.nodes.new('ShaderNodeTexCoord')
        sep = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(tc.outputs['UV'], sep.inputs[0])
        # a soft "room" gradient: brighter lower half (floor/furniture), darker top
        ramp = nt.nodes.new('ShaderNodeValToRGB'); nt.links.new(sep.outputs['Y'], ramp.inputs[0])
        if NIGHT:
            ramp.color_ramp.elements[0].color = (1.0, 0.62, 0.3, 1); ramp.color_ramp.elements[1].color = (0.9, 0.5, 0.22, 1)
            nt.links.new(ramp.outputs[0], bsdf.inputs['Emission Color']); bsdf.inputs['Emission Strength'].default_value = 3.0 if shop else 2.2
            bsdf.inputs['Base Color'].default_value = (0.02, 0.02, 0.02, 1)
        else:
            if shop:
                ramp.color_ramp.elements[0].color = (0.42, 0.33, 0.22, 1); ramp.color_ramp.elements[1].color = (0.28, 0.3, 0.3, 1)
            else:
                ramp.color_ramp.elements[0].color = (0.2, 0.2, 0.18, 1); ramp.color_ramp.elements[1].color = (0.12, 0.2, 0.26, 1)
            nt.links.new(ramp.outputs[0], bsdf.inputs['Emission Color']); bsdf.inputs['Emission Strength'].default_value = 0.9
            bsdf.inputs['Base Color'].default_value = (0.06, 0.1, 0.12, 1)
        bsdf.inputs['Roughness'].default_value = 0.08
        return
    if name == 'M_GlassClear':
        bsdf.inputs['Base Color'].default_value = (0.75, 0.9, 0.95, 1)
        bsdf.inputs['Alpha'].default_value = 0.22
        bsdf.inputs['Roughness'].default_value = 0.05
        try:
            m.surface_render_method = 'BLENDED'
        except Exception:
            pass
        return
    mult = lin(MULT.get(name, (1, 1, 1)))
    mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
    mix.inputs['Factor'].default_value = 1.0
    nt.links.new(attr.outputs['Color'], mix.inputs[6])
    mix.inputs[7].default_value = (*mult, 1)
    hs = nt.nodes.new('ShaderNodeHueSaturation'); hs.inputs['Saturation'].default_value = 1.12
    nt.links.new(mix.outputs[2], hs.inputs['Color'])
    nt.links.new(hs.outputs[0], bsdf.inputs['Base Color'])
    if name == 'M_LampGlow' and NIGHT:
        nt.links.new(hs.outputs[0], bsdf.inputs['Emission Color']); bsdf.inputs['Emission Strength'].default_value = 6.0
    if name in ('M_LeafBlob',):
        bsdf.inputs['Roughness'].default_value = 0.8
    if name in ('M_Paint',):
        bsdf.inputs['Roughness'].default_value = 0.55


def bbox(objs):
    mn = Vector((1e9,) * 3); mx = -mn
    for o in objs:
        for c in o.bound_box:
            v = o.matrix_world @ Vector(c)
            mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    return mn, mx


def plane(name, x0, x1, y0, y1, z, col):
    bpy.ops.mesh.primitive_plane_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, z))
    g = bpy.context.object; g.name = name
    g.scale = (x1 - x0, y1 - y0, 1)
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*lin(col), 1)
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
    g.data.materials.append(m)
    return g


def render(path, objs, cam_dir, lens=40, dist=1.0, w=1800, h=900, target=None, samples=40):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'
    try:
        sc.cycles.use_denoising = True
    except Exception:
        pass
    sc.render.resolution_x = w; sc.render.resolution_y = h
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    bg = world.node_tree.nodes['Background']
    if NIGHT:
        bg.inputs[0].default_value = (0.03, 0.05, 0.12, 1); bg.inputs[1].default_value = 0.6
    else:
        bg.inputs[0].default_value = (0.55, 0.75, 1.0, 1); bg.inputs[1].default_value = 0.85
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(50), 0, math.radians(215))
    sun.data.energy = 0.25 if NIGHT else 3.6
    sun.data.color = (0.6, 0.7, 1.0) if NIGHT else (1.0, 0.93, 0.82)
    sun.data.angle = math.radians(6)
    mn, mx = bbox(objs)
    ctr = target if target is not None else (mn + mx) / 2
    size = (mx - mn).length
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    d = Vector(cam_dir).normalized()
    cam.data.lens = lens
    cam.location = ctr + d * size * dist
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    cam.data.clip_end = size * 20
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


reset()
objs = []
x = 0.0
metas = []
gap = 1.2 if MODE in ('street', 'night') else 3.0
for i in IDS:
    o, m = build(i)
    o.location.x = x + m['w'] / 2
    x += m['w'] + gap
    objs.append(o); metas.append(m)
    print(i, m)
bpy.context.view_layer.update()
for mat in bpy.data.materials:
    setup_material(mat)
mn, mx = bbox(objs)
if MODE in ('street', 'night'):
    plane('grass', mn.x - 60, mx.x + 60, -80, 80, -0.02, (0.47, 0.69, 0.35))
    plane('walk', mn.x - 60, mx.x + 60, 0.0, 3.5, 0.0, (0.89, 0.84, 0.76))
    plane('road', mn.x - 60, mx.x + 60, 3.5, 12.5, 0.005, (0.44, 0.45, 0.52))
    plane('walk2', mn.x - 60, mx.x + 60, 12.5, 16.0, 0.0, (0.89, 0.84, 0.76))
    ctr = Vector(((mn.x + mx.x) / 2, -3.0, (mx.z) * 0.3))
    render(OUTPNG, objs, (-0.12, 1.0, 0.36), lens=35, dist=0.78, w=2200, h=900, target=ctr)
elif MODE.startswith('cam:'):
    # cam:x,y,z:tx,ty,tz  (relative to the first building's origin)
    _, cp, tp = MODE.split(':')
    cp = Vector([float(v) for v in cp.split(',')]) + objs[0].location
    tp = Vector([float(v) for v in tp.split(',')]) + objs[0].location
    plane('grass', mn.x - 60, mx.x + 60, -80, 80, -0.02, (0.47, 0.69, 0.35))
    dvec = (cp - tp)
    sz = (mx - mn).length
    render(OUTPNG, objs, dvec, lens=35, dist=dvec.length / sz, w=1200, h=900, target=tp)
elif MODE == 'close':
    plane('grass', mn.x - 60, mx.x + 60, -80, 80, -0.02, (0.47, 0.69, 0.35))
    plane('walk', mn.x - 60, mx.x + 60, 0.0, 3.5, 0.0, (0.89, 0.84, 0.76))
    render(OUTPNG, objs, (-0.55, 1.0, 0.35), lens=40, dist=1.15, w=1400, h=1100)
else:
    plane('grass', mn.x - 60, mx.x + 60, -80, 80, -0.02, (0.47, 0.69, 0.35))
    render(OUTPNG, objs, (-0.2, 1.0, 0.4), lens=40, dist=0.85, w=2200, h=900)
