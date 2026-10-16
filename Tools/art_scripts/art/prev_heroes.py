"""Preview render of the two heroes from the front, three-quarter and back, arms relaxed.
    python prev_heroes.py -- <out.png> [w h]"""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy, mathutils
import make_heroes as mh
from cozylib import reset
from render_lib import render

args = sys.argv[sys.argv.index('--') + 1:]
out = args[0]
W = int(args[1]) if len(args) > 1 else 2000
H = int(args[2]) if len(args) > 2 else 760
reset()
objs = []
for spec in mh.HEROES:
    for yaw in (0, 35, 90, 180):
        arm = mh.hero_boy(spec) if spec['id'] == 'hero_boy' else mh.hero_girl(spec)
        for side, sg in (('Left', 1), ('Right', -1)):
            pb = arm.pose.bones[side + 'UpperArm']; pb.rotation_mode = 'QUATERNION'
            M = arm.data.bones[side + 'UpperArm'].matrix_local.to_3x3()
            axis_local = M.inverted() @ mathutils.Vector((0, 1, 0))
            pb.rotation_quaternion = mathutils.Quaternion(axis_local, math.radians(-68) * sg)
        arm.rotation_euler = (0, 0, math.radians(180 + yaw))       # face the camera (-Y)
        objs.append(arm)
bpy.context.view_layer.update()
render(out, objs, w=W, h=H, elev=0.12, side=0.0, lens=55, dist=1.05, samples=28, yd=-1.0, sun_az=-30, ground=True)
print('rendered', out)
