import bpy,pathlib
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(next((root/'ArtSource/City/Quaternius').rglob('UAL1_Standard.fbx'))))
a=next(a for a in bpy.data.actions if a.name.endswith('|Idle_Loop'))
print('ACTION',a.name,'SLOTS',[(s.identifier,s.name) for s in a.slots],flush=True)
for layer in a.layers:
 for strip in layer.strips:
  for bag in strip.channelbags:
   print('CHANNELS',[(c.data_path,c.array_index) for c in bag.fcurves][:24],flush=True)
