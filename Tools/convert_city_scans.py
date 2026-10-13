import bpy,pathlib,json,shutil,math
from mathutils import Vector
root=pathlib.Path(__file__).resolve().parents[1];dest=root/'Assets/Harbor/Resources/City';textures=root/'Assets/Harbor/City/ScanTextures';textures.mkdir(parents=True,exist_ok=True)
materials={};report=[]
for folder in (root/'ArtSource/City/PolyHaven').iterdir():
 source=folder/(folder.name+'.gltf')
 if not source.exists():continue
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 bpy.ops.import_scene.gltf(filepath=str(source));objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
 foliage=folder.name in ['shrub_01','fern_02']
 for o in objects:
  bpy.context.view_layer.objects.active=o;tris=sum(len(p.vertices)-2 for p in o.data.polygons);budget=18000 if foliage else 24000
  if tris>budget:
   mod=o.modifiers.new('Game geometry','DECIMATE');mod.ratio=budget/tris;bpy.ops.object.modifier_apply(modifier=mod.name)
  for material in o.data.materials:
   if not material:continue
   entry={'name':material.name,'diff':'','normal':'','alpha':'','cutout':False}
   if material.use_nodes:
    for node in material.node_tree.nodes:
     if node.type!='TEX_IMAGE' or not node.image:continue
     p=pathlib.Path(bpy.path.abspath(node.image.filepath));target=textures/p.name
     if p.exists() and not target.exists():shutil.copy2(p,target)
     node.image.filepath=str(target)
     if '_diff_' in p.name:entry['diff']=p.name
     if '_nor_' in p.name:entry['normal']=p.name
   for p in (folder/'textures').glob('*'):
    if 'alpha' in p.name or 'opacity' in p.name:
     if not (textures/p.name).exists():shutil.copy2(p,textures/p.name)
     if material.name in p.name:entry['alpha']=p.name;entry['cutout']=True
   materials[material.name]=entry
 # Center the downloaded scan at ground level, preserving all object transforms.
 points=[o.matrix_world@Vector(v) for o in objects for v in o.bound_box]
 origin=Vector(((min(p.x for p in points)+max(p.x for p in points))*.5,(min(p.y for p in points)+max(p.y for p in points))*.5,min(p.z for p in points)))
 for o in objects:o.location-=origin
 bpy.ops.object.select_all(action='DESELECT')
 for o in objects:o.select_set(True)
 bpy.ops.export_scene.fbx(filepath=str(dest/(folder.name+'.fbx')),use_selection=True,object_types={'MESH'},add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True,path_mode='AUTO')
 record={'asset':folder.name,'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in objects)};report.append(record);print('SCAN_READY',record,flush=True)
(root/'Assets/Harbor/City/ScanMaterials.json').write_text(json.dumps({'materials':list(materials.values())},indent=2))
(root/'Reports/city-mesh-budget.json').write_text(json.dumps(report,indent=2))
