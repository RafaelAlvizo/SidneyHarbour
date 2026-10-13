"""Bake CC0 library to a clean meter-scale rig, avoiding nested FBX axis transforms."""
import bpy,pathlib
from mathutils import Matrix
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(next((root/'ArtSource/City/Quaternius').rglob('UAL1_Standard.fbx'))))
source=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
names=['A_TPose','Idle_Loop','Walk_Loop','Jog_Fwd_Loop','Idle_Talking_Loop','Sitting_Idle_Loop','Sitting_Talking_Loop']
actions={a.name.split('|')[-1]:a for a in list(bpy.data.actions) if a.name.split('|')[-1] in names}
oldactions=list(bpy.data.actions);data=source.data.copy();data.transform(source.matrix_world)
rig=bpy.data.objects.new('HarborRig',data);bpy.context.collection.objects.link(rig);rig.animation_data_create();rig.matrix_world=Matrix.Identity(4)
bpy.context.view_layer.update()
for b in rig.pose.bones:b.rotation_mode='QUATERNION'
newactions=[]
for name in names:
 action=actions[name];source.animation_data.action=action;source.animation_data.action_slot=action.slots[0]
 result=bpy.data.actions.new(name);rig.animation_data.action=result;newactions.append(result)
 lo,hi=map(int,action.frame_range)
 for frame in range(lo,hi+1):
  bpy.context.scene.frame_set(frame);world=source.matrix_world.copy()
  for b in rig.pose.bones:
   desired=world@source.pose.bones[b.name].matrix
   if b.parent:
    parentpose=world@source.pose.bones[b.parent.name].matrix
    basis=b.bone.matrix_local.inverted()@b.parent.bone.matrix_local@parentpose.inverted()@desired
   else:basis=b.bone.matrix_local.inverted()@desired
   b.matrix_basis=basis
   b.keyframe_insert('location',frame=frame);b.keyframe_insert('rotation_quaternion',frame=frame);b.keyframe_insert('scale',frame=frame)
 result.use_fake_user=True;print('BAKED',name,hi-lo+1,flush=True)
source.animation_data_clear()
for o in list(bpy.context.scene.objects):
 if o!=rig:bpy.data.objects.remove(o,do_unlink=True)
for a in oldactions:bpy.data.actions.remove(a)
rig.animation_data.action=newactions[0];bpy.context.scene.frame_set(1)
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig
bpy.ops.export_scene.fbx(filepath=str(root/'Assets/Harbor/City/Animations/Residents.fbx'),use_selection=True,object_types={'ARMATURE'},add_leaf_bones=False,bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y')
bpy.ops.wm.save_as_mainfile(filepath=str(root/'ArtSource/City/Residents_Animations.blend'))
print('NORMALIZED_ANIMATIONS_READY',flush=True)
