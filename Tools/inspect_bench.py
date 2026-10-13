import bpy,pathlib,collections
from mathutils import Vector
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(root/'Assets/Harbor/Resources/Models/painted_wooden_bench.fbx'))
levels=collections.Counter()
for o in bpy.context.scene.objects:
 if o.type!='MESH':continue
 for p in o.data.polygons:
  n=o.matrix_world.to_3x3()@p.normal;n.normalize()
  if n.y>.97:levels[round((o.matrix_world@p.center).y,2)]+=p.area
 print('BENCH',list(o.dimensions),list(o.location),list(o.rotation_euler),flush=True)
print('SEAT_LEVELS',levels.most_common(15),flush=True)
