import bpy,pathlib
root=pathlib.Path(__file__).resolve().parents[1]
paths=[next((root/'ArtSource/City/Quaternius').rglob('Superhero_Female_FullBody.fbx')),root/'Assets/Harbor/Resources/Characters/ResidentFemale.fbx',next((root/'ArtSource/City/Quaternius').rglob('UAL1_Standard.fbx'))]
for path in paths:
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 bpy.ops.import_scene.fbx(filepath=str(path));print('FILE',path,flush=True)
 arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
 print('ARM',arm.name,'ROT',list(arm.rotation_euler),'SCALE',list(arm.scale),flush=True)
 for name in ['Head','pelvis','foot_l']:
  b=arm.data.bones.get(name);print('BONE',name,'LOCAL',list(b.head_local),'WORLD',list(arm.matrix_world@b.head_local),flush=True)
 if 'UAL' in path.name:
  for a in bpy.data.actions:
   if a.name.endswith('|Idle_Loop'):
    arm.animation_data.action=a;bpy.context.scene.frame_set(10);print('ANIM',a.name,flush=True)
    for name in ['Head','pelvis','foot_l']:
     b=arm.pose.bones[name];print('POSE',name,'WORLD',list(arm.matrix_world@b.head),flush=True)
