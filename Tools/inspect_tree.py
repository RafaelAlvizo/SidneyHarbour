import bpy,json,pathlib,collections,array,time
root=pathlib.Path(r'D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor')
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.gltf(filepath=str(root/'ArtSource/PolyHaven/jacaranda_tree/jacaranda_tree.gltf'))
for obj in bpy.context.scene.objects:
 if obj.type!='MESH':continue
 print('TREE_MESH',obj.name,len(obj.data.vertices),len(obj.data.polygons),[m.name for m in obj.data.materials],list(obj.dimensions),flush=True)
 mesh=obj.data
 if not any('leaves' in m.name for m in mesh.materials):continue
 n=len(mesh.vertices);parent=array.array('i',range(n))
 def find(i):
  while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
  return i
 for edge in mesh.edges:
  a,b=edge.vertices;ra,rb=find(a),find(b)
  if ra!=rb:parent[ra]=rb
 counts=collections.Counter(find(i) for i in range(n))
 print('LEAF_COMPONENTS',len(counts),'SIZES',collections.Counter(counts.values()).most_common(20),flush=True)
