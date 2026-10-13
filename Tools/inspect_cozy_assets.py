import bpy,pathlib,json
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(root/'ArtSource/City/Kenney/Models/FBX format/sedan.fbx'))
for o in bpy.context.scene.objects:
 print('CAR',o.name,o.type,list(o.dimensions),list(o.rotation_euler),flush=True)
 if o.type=='MESH':
  print('MATS',[(m.name,list(m.diffuse_color)) for m in o.data.materials],flush=True)
  print('BOUNDS',[(min(v.co[i] for v in o.data.vertices),max(v.co[i] for v in o.data.vertices)) for i in range(3)],flush=True)
  for m in o.data.materials:
   if m.use_nodes:print('NODES',[(n.name,n.image.filepath if n.type=='TEX_IMAGE' and n.image else '') for n in m.node_tree.nodes],flush=True)
