"""Six dressed CC0 residents, native-rig animation baking and authored wave/cheer actions."""
import pathlib
source=pathlib.Path(__file__).with_name('build_residents.py').read_text(encoding='utf-8')
source=source.replace("import bpy,bmesh,pathlib,shutil,json","import bpy,bmesh,pathlib,shutil,json,math\nfrom mathutils import Quaternion")
source=source.replace("for sex,hairname in [('Male','Hair_SimpleParted'),('Female','Hair_Buns')]:", "for index,sex,hairname in [(0,'Male','Hair_SimpleParted'),(1,'Female','Hair_Buns'),(2,'Male','Hair_Buzzed'),(3,'Female','Hair_Long'),(4,'Male','Hair_SimpleParted'),(5,'Female','Hair_BuzzedFemale')]:\n key='Resident'+sex+('' if index<2 else str(index//2+1))")
source=source.replace("for v in body.data.vertices:\n  if .15<v.co.z<1.51 and abs(v.co.x)<.52:v.co+=v.normal*(.021 if v.co.z>1.005 else .014)","exec(pathlib.Path(__file__).with_name('sculpt_cozy_clothes.py').read_text(encoding='utf-8'))\n sculpt_clothes(body,rig,index)")
source=source.replace("wanted=['Idle_Loop','Walk_Loop','Jog_Fwd_Loop','Idle_Talking_Loop','Sitting_Idle_Loop','Sitting_Talking_Loop']", "wanted=['Idle_Loop','Walk_Loop','Jog_Fwd_Loop','Idle_Talking_Loop','Sitting_Idle_Loop','Sitting_Talking_Loop','Dance_Loop','PickUp_Table','Idle_Torch_Loop','Sitting_Enter','Sitting_Exit']")
source=source.replace("rig.name='Armature';rig.animation_data.action=baked[0];bpy.context.scene.frame_set(1)",'''# Author social gestures against each final rig using two-bone IK, then bake.
 rig.name='Armature';rig.animation_data.action=baked[0];bpy.context.scene.frame_set(1)
 idle={p.name:(p.location.copy(),p.rotation_quaternion.copy()) for p in rig.pose.bones}
 idle_hands={side:rig.pose.bones['hand_'+side].head.copy() for side in ['l','r']}
 for gesture in ['Wave','Cheer']:
  action=bpy.data.actions.new(gesture);rig.animation_data.action=action;targets=[]
  sides=['r'] if gesture=='Wave' else ['r','l']
  for side in sides:
   target=bpy.data.objects.new('Gesture target',None);bpy.context.collection.objects.link(target);targets.append(target)
   ik=rig.pose.bones['lowerarm_'+side].constraints.new('IK');ik.target=target;ik.chain_count=2;ik.use_stretch=False
   for frame in range(1,92,3):
    t=(frame-1)/90;blend=min(1,t*5,(1-t)*5);sign=-1 if side=='r' else 1
    home=idle_hands[side]
    raised=Vector((sign*(.46+.045*math.sin(t*math.tau*3)), -.10, 1.80+(.08*math.sin(t*math.tau*2) if gesture=='Cheer' else 0)))
    target.location=rig.matrix_world @ home.lerp(raised,blend);target.keyframe_insert('location',frame=frame)
  for frame in range(1,92,3):
   for p in rig.pose.bones:
    p.location=idle[p.name][0];p.rotation_quaternion=idle[p.name][1]
    if p.name=='Head':p.rotation_quaternion=idle[p.name][1] @ Quaternion((0,0,1),.06*math.sin(frame*.12))
    p.keyframe_insert('location',frame=frame);p.keyframe_insert('rotation_quaternion',frame=frame)
  bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig
  bpy.ops.nla.bake(frame_start=1,frame_end=91,step=1,only_selected=False,visual_keying=True,clear_constraints=True,use_current_action=True,bake_types={'POSE'})
  action=rig.animation_data.action;action.name=gesture;action.use_fake_user=True;baked.append(action)
  for target in targets:bpy.data.objects.remove(target,do_unlink=True)
 rig.animation_data.action=baked[0];bpy.context.scene.frame_set(1)
 # Resolve source textures for the editable .blend, independently of Unity remapping.
 for im in bpy.data.images:
  if im.source=='FILE':
   candidate=TEX/pathlib.Path(im.filepath.replace('\\\\','/')).name
   if candidate.exists():im.filepath=str(candidate)
''')
source=source.replace("('Resident'+sex+'.fbx')","(key+'.fbx')").replace("('Resident'+sex+'.blend')","(key+'.blend')").replace("{'model':sex,","{'model':key,")
exec(compile(source,str(pathlib.Path(__file__)), 'exec'))
