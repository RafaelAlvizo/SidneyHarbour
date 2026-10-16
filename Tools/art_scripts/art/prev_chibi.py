"""Preview render of chibi characters in a row, arms relaxed, on a neutral grey studio backdrop
(like the reference sheet ref2.png).
    python prev_chibi.py -- <out.png> [--view front|three|back|face] [--w 2000 --h 900] ids...
ids may be cast ids, folk_N, hero_boy / hero_girl, or 'player:<style>' for a player hairstyle."""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy, mathutils
from mathutils import Vector
import make_characters as mc
from cozylib import reset

args = sys.argv[sys.argv.index('--') + 1:]
out = args[0]; rest = args[1:]
opts = {'view': 'front', 'w': '2000', 'h': '900', 'samples': '40', 'arms': '68'}
ids = []
i = 0
while i < len(rest):
    if rest[i].startswith('--'): opts[rest[i][2:]] = rest[i + 1]; i += 2
    else: ids.append(rest[i]); i += 1
W, H = int(opts['w']), int(opts['h'])
reset()
specs = {s['id']: s for s in mc.all_specs()}
try:
    import make_heroes as mh
    for h in mh.HEROES: specs[h['id']] = h
except Exception as e:
    print('no heroes', e); mh = None


def build(cid):
    if cid.startswith('player:'):
        st = cid.split(':')[1]
        arm = mc.player_with_hairstyles()
        for o in arm.children:
            if o.name.startswith('Hair_') and o.name != 'Hair_' + st: bpy.data.objects.remove(o, do_unlink=True)
        return arm
    if cid.startswith('hero') and mh: return mh.build(specs[cid])
    arm = mc.build(specs[cid])
    for o in list(arm.children):            # the far-distance LOD copy would double up in a close render
        if o.name.endswith('_LOD1'): bpy.data.objects.remove(o, do_unlink=True)
    return arm


objs = []
for k, cid in enumerate(ids):
    arm = build(cid)
    print('tris', cid, mc.tri_count(arm, True))
    ang = float(opts['arms'])
    for side, sg in (('Left', 1), ('Right', -1)):
        pb = arm.pose.bones[side + 'UpperArm']; pb.rotation_mode = 'QUATERNION'
        M = arm.data.bones[side + 'UpperArm'].matrix_local.to_3x3()
        pb.rotation_quaternion = mathutils.Quaternion(M.inverted() @ Vector((0, 1, 0)), math.radians(-ang) * sg)
        pb = arm.pose.bones[side + 'LowerArm']; pb.rotation_mode = 'QUATERNION'
        M = arm.data.bones[side + 'LowerArm'].matrix_local.to_3x3()
        pb.rotation_quaternion = mathutils.Quaternion(M.inverted() @ Vector((0, 0, 1)), math.radians(12) * sg)
    if opts.get('pose') == 'bend':
        def rot(bn, axis, deg):
            pb = arm.pose.bones[bn]; pb.rotation_mode = 'QUATERNION'
            M = arm.data.bones[bn].matrix_local.to_3x3()
            pb.rotation_quaternion = mathutils.Quaternion(M.inverted() @ Vector(axis), math.radians(deg)) @ pb.rotation_quaternion
        rot('LeftUpperLeg', (1, 0, 0), 40); rot('LeftLowerLeg', (1, 0, 0), -70)
        rot('RightUpperLeg', (1, 0, 0), -25); rot('RightLowerLeg', (1, 0, 0), -30)
        rot('LeftLowerArm', (0, 0, 1), -80); rot('RightLowerArm', (0, 0, 1), 95)
        rot('RightUpperArm', (1, 0, 0), 40); rot('Head', (1, 0, 0), 12); rot('Spine', (0, 0, 1), 10)
    arm.location.x = -(k - (len(ids) - 1) / 2) * 0.9
    objs.append(arm)
bpy.context.view_layer.update()

sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = int(opts['samples']); sc.cycles.device = 'CPU'
try: sc.cycles.use_denoising = True
except Exception: pass
sc.render.resolution_x = W; sc.render.resolution_y = H
sc.view_settings.view_transform = 'Standard'
for m in bpy.data.materials:
    if m.node_tree and 'Principled BSDF' in m.node_tree.nodes:
        b = m.node_tree.nodes['Principled BSDF']
        b.inputs['Roughness'].default_value = 0.22 if m.name == 'CH_Face' else 0.55
        try: b.inputs['Coat Weight'].default_value = 0.15 if m.name != 'CH_Face' else 0.6
        except Exception: pass
tints = mc.materials_json([specs['player']])
for m in bpy.data.materials:        # the player is tinted by material colour in game (vertex colours are white)
    if m.name in tints and m.node_tree and m.name.endswith(('_player', '_player_top', '_player_bottom')):
        nt = m.node_tree; vc = [n for n in nt.nodes if n.type == 'VERTEX_COLOR'][0]
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'; mix.inputs[0].default_value = 1.0
        col = tints[m.name]['color']; mix.inputs[7].default_value = (*[c ** 2.2 for c in col], 1)
        nt.links.new(vc.outputs['Color'], mix.inputs[6]); nt.links.new(mix.outputs[2], nt.nodes['Principled BSDF'].inputs['Base Color'])
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
bg = world.node_tree.nodes['Background']; bg.inputs[0].default_value = (0.40, 0.39, 0.39, 1); bg.inputs[1].default_value = 0.75
bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0)); g = bpy.context.object
gm = bpy.data.materials.new('ground'); gm.use_nodes = True
gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.27, 0.265, 0.265, 1); gm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
g.data.materials.append(gm)
# backdrop wall
bpy.ops.mesh.primitive_plane_add(size=60, location=(0, -4, 0), rotation=(math.radians(90), 0, 0)); wall = bpy.context.object; wall.data.materials.append(gm)
key = bpy.data.objects.new('key', bpy.data.lights.new('key', 'AREA')); sc.collection.objects.link(key)
key.data.energy = 420; key.data.size = 4.0; key.location = (-2.5, 4.0, 4.0)
key.rotation_euler = (Vector((0, 0, 1.0)) - key.location).to_track_quat('-Z', 'Y').to_euler()
fill = bpy.data.objects.new('fill', bpy.data.lights.new('fill', 'AREA')); sc.collection.objects.link(fill)
fill.data.energy = 140; fill.data.size = 5.0; fill.location = (3.5, 3.0, 1.6)
fill.rotation_euler = (Vector((0, 0, 0.9)) - fill.location).to_track_quat('-Z', 'Y').to_euler()
rim = bpy.data.objects.new('rim', bpy.data.lights.new('rim', 'AREA')); sc.collection.objects.link(rim)
rim.data.energy = 160; rim.data.size = 3.0; rim.location = (1.5, -3.0, 3.0)
rim.rotation_euler = (Vector((0, 0, 1.0)) - rim.location).to_track_quat('-Z', 'Y').to_euler()

n = len(ids); span = (n - 1) * 0.9 + 0.9
view = opts['view']
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 70
if view == 'face':
    tgt = Vector((0, 0, 1.08)); fov_h = span * 1.05
    d = Vector((0.0, 1, 0.08)).normalized()
else:
    tgt = Vector((0, 0, 0.74)); fov_h = max(span * 1.08, 1.7 * W / H)
    d = {'front': Vector((0, 1, 0.12)), 'three': Vector((0, 1, 0.16)), 'back': Vector((0, 1, 0.15)), 'side': Vector((0, 1, 0.12))}[view].normalized()
rotz = {'three': -38, 'back': 180, 'side': -90}.get(view, 0)
if rotz:
    for a in objs: a.rotation_euler.z = math.radians(rotz)
    bpy.context.view_layer.update()
sensor = cam.data.sensor_width
dist = fov_h / 2 / math.tan(math.atan(sensor / 2 / cam.data.lens))
if view == 'face': dist = fov_h / 2 / math.tan(math.atan(sensor / 2 / cam.data.lens))
cam.location = tgt + d * dist
cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_end = 100
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
print('rendered', out)
