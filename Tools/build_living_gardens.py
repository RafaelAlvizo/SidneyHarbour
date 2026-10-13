"""Arrange free Poly Haven botanical scans into practical, instanced coastal planters."""
import pathlib
common=pathlib.Path(__file__).with_name('build_city_art.py').read_text(encoding='utf-8')
exec(common.split("building('terrace_stucco'")[0])
import shutil
texture_dir=ROOT/'Assets/Harbor/City/ScanTextures';texture_dir.mkdir(exist_ok=True)
manifest_path=ROOT/'Assets/Harbor/City/ScanMaterials.json';manifest=json.loads(manifest_path.read_text(encoding='utf-8'))
entries={m['name']:m for m in manifest['materials']};plants={}
for ident in ['flower_gazania','flower_ursinia','periwinkle_plant']:
 before=set(bpy.data.objects);folder=ROOT/'ArtSource/City/PolyHaven'/ident;bpy.ops.import_scene.gltf(filepath=str(folder/(ident+'.gltf')))
 objs=[o for o in bpy.data.objects if o not in before and o.type=='MESH'];o=min(objs,key=lambda x:abs(sum(len(f.vertices)-2 for f in x.data.polygons)-3500))
 for other in objs:
  if other!=o:bpy.data.objects.remove(other,do_unlink=True)
 bpy.context.view_layer.objects.active=o;o.select_set(True);bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
 tris=sum(len(p.vertices)-2 for p in o.data.polygons)
 if tris>4800:
  mod=o.modifiers.new('Planter plant budget','DECIMATE');mod.ratio=4800/tris;bpy.ops.object.modifier_apply(modifier=mod.name)
 for mat in o.data.materials:
  record={'name':mat.name,'diff':'','normal':'','alpha':ident+'_alpha_1k.png','cutout':True}
  for node in mat.node_tree.nodes:
   if node.type=='TEX_IMAGE' and node.image:
    p=pathlib.Path(bpy.path.abspath(node.image.filepath));target=texture_dir/p.name
    if p.exists():shutil.copy2(p,target);node.image.filepath=str(target)
    if '_diff_' in p.name:record['diff']=p.name
    if '_nor_' in p.name:record['normal']=p.name
  alpha=next(p for p in (folder/'textures').iterdir() if 'alpha' in p.name.lower() or 'opacity' in p.name.lower());shutil.copy2(alpha,texture_dir/record['alpha']);entries[mat.name]=record
 # Place the individual plant's root at zero, ready for shared duplication.
 points=[v.co.copy() for v in o.data.vertices];origin=Vector(((min(p.x for p in points)+max(p.x for p in points))/2,(min(p.y for p in points)+max(p.y for p in points))/2,min(p.z for p in points)))
 for v in o.data.vertices:v.co-=origin
 o.location=(0,0,0);o.hide_set(True);o.select_set(False);plants[ident]=o
 print('BOTANICAL_PROTOTYPE',ident,len(o.data.polygons),list(o.dimensions),flush=True)
def plant(ident,p,width,angle=0):
 source=plants[ident];o=source.copy();o.data=source.data.copy();bpy.context.collection.objects.link(o);o.parent=None;o.hide_set(False);o.location=coord(p);scale=min(width/max(source.dimensions.x,source.dimensions.y),.33/source.dimensions.z);o.scale=(scale,scale,scale);o.rotation_euler[2]=math.radians(angle);return o
b=start();box('Stone planter',(0,.23,0),(3.2,.46,1.1),'CitySandstone',.05);box('Soil',(0,.475,0),(3.03,.04,.94),'CityWood',.02)
for i in range(21):plant(['flower_gazania','periwinkle_plant','flower_ursinia'][i%3],(-1.28+(i%7)*.425,.49,-.32+(i//7)*.32),.40,37*i)
finish('sidney_flower_bed',b)
b=start();cylinder('Hanging basket',(0,.1,0),.27,.20,'CityIron',20)
for i in range(3):
 a=i*math.tau/3;beam('Basket hanger',(math.cos(a)*.25,.2,math.sin(a)*.25),(0,.88,0),.01,'CityIron')
for i in range(9):
 a=i*2.4;plant(['flower_gazania','periwinkle_plant','flower_ursinia'][i%3],(math.cos(a)*.15,.16,math.sin(a)*.15),.24,i*87)
finish('sidney_hanging_basket',b)
b=start();cylinder('Clay pot',(0,.15,0),.22,.30,'CityBrick',28);cylinder('Pot rim',(0,.30,0),.24,.075,'CityBrick',28)
for i in range(7):
 a=i*2.4;plant(['flower_gazania','periwinkle_plant','flower_ursinia'][i%3],(math.cos(a)*.11,.31,math.sin(a)*.11),.22,i*71)
finish('sidney_potted_flowers',b)
for i,o in enumerate(models):o.hide_set(False);o.location.x+=i*4
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Sidney_Living_Gardens.blend'))
manifest_path.write_text(json.dumps({'materials':list(entries.values())},indent=2),encoding='utf-8')
print('LIVING_GARDENS_READY',flush=True)
