"""Preserve entire foliage islands instead of collapsing their UV-mapped triangles."""
import bpy,pathlib,array,collections,json,numpy as np
root=pathlib.Path(r'D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor')
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.gltf(filepath=str(root/'ArtSource/PolyHaven/jacaranda_tree/jacaranda_tree.gltf'))
original=[o for o in bpy.context.scene.objects if o.type=='MESH'][0];mesh=original.data
parent=array.array('i',range(len(mesh.vertices)))
def find(i):
 while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
 return i
for edge in mesh.edges:
 a,b=edge.vertices;ra,rb=find(a),find(b)
 if ra!=rb:parent[ra]=rb
roots=np.fromiter((find(i) for i in range(len(mesh.vertices))),dtype=np.int32)
xyz=np.empty(len(mesh.vertices)*3,dtype=np.float32);mesh.vertices.foreach_get('co',xyz);xyz=xyz.reshape(-1,3)
source_uv=np.empty(len(mesh.loops)*2,dtype=np.float32);mesh.uv_layers.active.data.foreach_get('uv',source_uv);source_uv=source_uv.reshape(-1,2)
source_normals=np.empty(len(mesh.vertices)*3,dtype=np.float32);mesh.vertices.foreach_get('normal',source_normals);source_normals=source_normals.reshape(-1,3)
objects=[];counts={}
for slot,material in enumerate(mesh.materials):
 leaves='leaves' in material.name
 polys=[p for p in mesh.polygons if p.material_index==slot and (not leaves or (int(roots[p.vertices[0]])*2654435761%100)<8)]
 old_indices=np.array([v for p in polys for v in p.vertices],dtype=np.int32)
 unique,inverse=np.unique(old_indices,return_inverse=True)
 positions=xyz[unique].copy()
 if leaves:
  # Fewer complete leaf clusters with slightly expanded silhouettes retain canopy coverage.
  group,group_index=np.unique(roots[unique],return_inverse=True);count=np.bincount(group_index)
  centers=np.column_stack([np.bincount(group_index,weights=positions[:,axis])/count for axis in range(3)])
  positions=centers[group_index]+(positions-centers[group_index])*2.25
 out=bpy.data.meshes.new(material.name+'_Game');out.from_pydata(positions.tolist(),[],inverse.reshape(-1,3).tolist());out.update()
 uv=out.uv_layers.new(name='UVMap');loops=np.array([i for p in polys for i in p.loop_indices]);uv.data.foreach_set('uv',source_uv[loops].ravel())
 out.materials.append(material)
 o=bpy.data.objects.new(material.name+'_Game',out);bpy.context.collection.objects.link(o);o.matrix_world=original.matrix_world.copy();objects.append(o)
 for p in out.polygons:p.use_smooth=True
 bpy.context.view_layer.objects.active=o
 if not leaves:
  cap=20000 if 'branches' in material.name else 10000
  mod=o.modifiers.new('Trunk and branch budget','DECIMATE');mod.ratio=min(1,cap/len(out.polygons));bpy.ops.object.modifier_apply(modifier=mod.name)
 for node in material.node_tree.nodes:
  if node.type=='TEX_IMAGE' and node.image:
   old=pathlib.Path(bpy.path.abspath(node.image.filepath));target=root/'Assets/Harbor/ScanTextures'/old.name
   if target.exists():node.image.filepath=str(target)
 counts[material.name]=len(o.data.polygons)
 print('PRESERVED',material.name,len(o.data.polygons),flush=True)
bpy.ops.object.select_all(action='DESELECT')
for o in objects:o.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(root/'Assets/Harbor/Resources/Models/jacaranda_tree.fbx'),use_selection=True,object_types={'MESH'},add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True,path_mode='AUTO')
(root/'Reports/tree-budget.json').write_text(json.dumps(counts,indent=2))
print('TREE_READY',sum(counts.values()),flush=True)
