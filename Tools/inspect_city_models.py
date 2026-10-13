import bpy,pathlib
from mathutils import Vector
root=pathlib.Path(__file__).resolve().parents[1]
for name in ['terrace_stucco','shopfront','harbor_sedan','market_stall']:
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 bpy.ops.import_scene.fbx(filepath=str(root/'Assets/Harbor/Resources/City'/(name+'.fbx')))
 for o in bpy.context.scene.objects:
  if o.type=='MESH':print('MODEL',name,o.name,'ROT',list(o.rotation_euler),'DIM',list(o.dimensions),'LOC',list(o.location),flush=True)
