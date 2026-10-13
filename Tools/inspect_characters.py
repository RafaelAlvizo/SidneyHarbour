import bpy,pathlib,json
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
source=next((root/'ArtSource/City/Quaternius').rglob('Superhero_Male_FullBody.fbx'));bpy.ops.import_scene.fbx(filepath=str(source))
for o in bpy.context.scene.objects:
 print('CHAR_OBJECT',o.name,o.type,'DIM',list(o.dimensions),'POS',list(o.location),'SCALE',list(o.scale),flush=True)
 if o.type=='MESH':
  print('MATERIALS',[(m.name,[(n.image.name,n.image.filepath) for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image]) for m in o.data.materials],flush=True)
  print('GROUPS',[g.name for g in o.vertex_groups],flush=True)
 if o.type=='ARMATURE':print('BONES',[(b.name,list(b.head_local)) for b in o.data.bones][:30],flush=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
source=next((root/'ArtSource/City/Quaternius').rglob('UAL1_Standard.fbx'));bpy.ops.import_scene.fbx(filepath=str(source))
print('ANIMATIONS',[(a.name,a.frame_range[:]) for a in bpy.data.actions],flush=True)
