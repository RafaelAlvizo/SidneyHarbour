"""Refine Kenney's CC0 car kit in Blender: proportions, bevels, physical materials, rolling pivots."""
import bpy,pathlib,math,json
from mathutils import Vector,Matrix
ROOT=pathlib.Path(__file__).resolve().parents[1];OUT=ROOT/'Assets/Harbor/Resources/City'
SRC=ROOT/'ArtSource/City/Kenney/Models/FBX format'
records=[]
for ident,length in [('sedan',4.4),('suv',4.5),('van',4.8),('delivery',4.9),('hatchback-sports',3.9),('sedan-sports',4.5)]:
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 bpy.ops.import_scene.fbx(filepath=str(SRC/(ident+'.fbx')))
 meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];body=next(o for o in meshes if o.name=='body')
 allpts=[o.matrix_world@Vector(v) for o in meshes for v in o.bound_box];size=Vector([max(v[i] for v in allpts)-min(v[i] for v in allpts) for i in range(3)])
 stretch=Vector((1.88/size.x,length/size.y,1.05))
 for o in meshes:
  mw=o.matrix_world.copy();o.parent=None;o.matrix_world=mw
  # Atlas colour -> named physically shaded materials. Preserve creator-authored colour regions.
  uv=o.data.uv_layers.active;material=o.data.materials[0];image=next(n.image for n in material.node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
  if not pathlib.Path(image.filepath).exists():image.filepath=str(SRC/'Textures/colormap.png');image.reload()
  pixels=list(image.pixels);iw,ih=image.size;newmats={};mapping=[]
  for poly in o.data.polygons:
   u=sum((uv.data[i].uv for i in poly.loop_indices),Vector((0,0)))/len(poly.loop_indices)
   x=min(iw-1,max(0,int(u.x*iw)));y=min(ih-1,max(0,int(u.y*ih)));c=pixels[(y*iw+x)*4:(y*iw+x)*4+3]
   if 'wheel' in o.name:key='CityRubber' if max(c)<.4 else 'CityChrome'
   elif c[2]>.98 and c[1]>.9 and c[0]>.80:key='CityGlass'
   elif c[0]>.97 and .65<c[1]<.9 and c[2]<.4:key='CityLight'
   elif c[0]>.75 and c[1]<.31:key='CityTail'
   elif max(c)<.35:key='CityRubber'
   elif max(c)-min(c)<.17:key='CityChrome'
   else:key='CityPaint'
   if key not in newmats:
    m=bpy.data.materials.get(key) or bpy.data.materials.new(key);m.diffuse_color=(*c,1);newmats[key]=m
   mapping.append(key)
  o.data.materials.clear()
  for m in newmats.values():o.data.materials.append(m)
  ids={k:i for i,k in enumerate(newmats)}
  for f,k in zip(o.data.polygons,mapping):f.material_index=ids[k]
  bpy.context.view_layer.objects.active=o;o.select_set(True);bpy.ops.object.transform_apply(location=False,rotation=True,scale=True);o.select_set(False)
  # Scale pivot positions to wheelbase; keep wheels circular.
  if 'wheel' in o.name:
   o.name='Wheel_'+o.name;o.location=Vector([o.location[i]*stretch[i] for i in range(3)])
   for v in o.data.vertices:v.co*=1.08
  else:
   o.location=Vector([o.location[i]*stretch[i] for i in range(3)])
   for v in o.data.vertices:v.co=Vector([v.co[i]*stretch[i] for i in range(3)])
  bevel=o.modifiers.new('Soft coachwork edges','BEVEL');bevel.width=.018;bevel.segments=3;bevel.limit_method='ANGLE'
  o.modifiers.new('Weighted panel normals','WEIGHTED_NORMAL')
 # Ground the tires. Kenney forward is -Y in Blender, exported +Z in Unity.
 low=min((o.matrix_world@Vector(v)).z for o in meshes for v in o.bound_box)
 for o in meshes:o.location.z-=low
 for o in list(bpy.context.scene.objects):
  if o.type=='EMPTY':bpy.data.objects.remove(o,do_unlink=True)
 bpy.ops.object.select_all(action='SELECT')
 bpy.ops.export_scene.fbx(filepath=str(OUT/('cozy_car_'+ident+'.fbx')),use_selection=True,object_types={'MESH'},bake_anim=False,add_leaf_bones=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True)
 bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/City'/('CozyCar_'+ident+'.blend')))
 records.append({'id':ident,'length':length,'source':'Kenney Car Kit CC0','vertices':sum(len(o.data.vertices) for o in meshes)})
 print('COZY_CAR_READY',ident,flush=True)
(ROOT/'Reports/cozy-car-budget.json').write_text(json.dumps(records,indent=2))
