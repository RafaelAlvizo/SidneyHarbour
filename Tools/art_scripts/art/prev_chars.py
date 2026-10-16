import sys, os, math; sys.path.insert(0, os.path.dirname(__file__))
from make_characters import *
from render_lib import render
import bpy
PREV_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Reports', 'Sidney', 'art_preview', 'characters')  # (prev_chibi.py is the newer, fuller previewer)
reset()
ids = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else None
specs = [resolve_patterns(dict(s)) for s in CAST] + [resolve_patterns(folk(i)) for i in range(10)]
objs = []
for s in specs:
    if ids and s['id'] not in ids: continue
    arm, body = make_character(s)
    # relaxed pose: arms down
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='POSE')
    for side, sg in (('Left', 1), ('Right', -1)):
        pb = arm.pose.bones[side + 'UpperArm']; pb.rotation_mode = 'XYZ'; pb.rotation_euler = (0, 0, 0)
        # rotate around the bone's local axis that swings it down
    bpy.ops.object.mode_set(mode='OBJECT')
    objs.append(arm)
# apply a simple arms-down pose via world rotation of pose bones
for arm in objs:
    for side, sg in (('Left', 1), ('Right', -1)):
        pb = arm.pose.bones[side + 'UpperArm']
        pb.rotation_mode = 'QUATERNION'
        # bone y-axis points along the arm; rotate about bone's local Z/X to bring it down
        import mathutils
        M = arm.data.bones[side + 'UpperArm'].matrix_local.to_3x3()
        axis_world = mathutils.Vector((0, 1, 0))  # swing around world Y (front axis)
        ang = math.radians(-72) * sg
        axis_local = M.inverted() @ axis_world
        pb.rotation_quaternion = mathutils.Quaternion(axis_local, ang)
bpy.context.view_layer.update()
render(os.path.join(PREV_DIR, 'chars.png'), objs, w=1800, h=640, elev=0.08, side=0.0, lens=50, dist=1.1, samples=24, yd=1.0, sun_az=200, ground=True)
