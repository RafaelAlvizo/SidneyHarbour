"""Blender source library for the expanded harbor: architecture, vehicles and civic props."""
import bpy,math,random,pathlib,json
from mathutils import Vector
ROOT=pathlib.Path(__file__).resolve().parents[1];OUT=ROOT/'Assets/Harbor/Resources/City';OUT.mkdir(parents=True,exist_ok=True)
SRC=ROOT/'ArtSource/City';SRC.mkdir(parents=True,exist_ok=True)
random.seed(752)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
colors={'CityStucco':(.76,.73,.65,1),'CityBrick':(.47,.29,.20,1),'CitySandstone':(.7,.64,.48,1),'CityRoof':(.13,.16,.17,1),'CityTrim':(.87,.84,.72,1),'CityWood':(.28,.22,.15,1),'CityIron':(.055,.064,.066,1),'CityGlass':(.085,.14,.16,1),'CityInterior':(.38,.30,.19,1),'CityPaint':(.16,.30,.32,1),'CityRubber':(.035,.037,.038,1),'CityChrome':(.48,.49,.49,1),'CityLight':(.92,.82,.62,1),'CityTail':(.5,.025,.016,1),'CityFabric':(.66,.60,.45,1),'CityLeaf':(.19,.30,.12,1),'CityWater':(.07,.25,.27,1)}
M={};models=[]
for name,color in colors.items():
 m=bpy.data.materials.new(name);m.diffuse_color=color;m.use_nodes=True;m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=color;m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value=.6;M[name]=m
def coord(p):return (p[0],-p[2],p[1])
def box(name,p,size,mat,bevel=.018):
 bpy.ops.mesh.primitive_cube_add(size=1,location=coord(p));o=bpy.context.object;o.name=name;o.dimensions=(size[0],size[2],size[1]);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);o.data.materials.append(M[mat])
 if bevel:
  b=o.modifiers.new('Soft construction edges','BEVEL');b.width=bevel;b.segments=2;bpy.ops.object.modifier_apply(modifier=b.name);o.modifiers.new('Corner normals','WEIGHTED_NORMAL')
 return o
def cylinder(name,p,r,h,mat,vertices=20):
 bpy.ops.mesh.primitive_cylinder_add(vertices=vertices,radius=r,depth=h,location=coord(p));o=bpy.context.object;o.name=name;o.data.materials.append(M[mat]);b=o.modifiers.new('Rounded rim','BEVEL');b.width=min(.018,r*.12);b.segments=2;bpy.ops.object.modifier_apply(modifier=b.name)
 for f in o.data.polygons:f.use_smooth=True
 return o
def beam(name,a,b,r,mat):
 a,b=Vector(coord(a)),Vector(coord(b));o=cylinder(name,(0,0,0),r,(b-a).length,mat);o.location=(a+b)*.5;o.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler();return o
def mesh(name,verts,faces,mat):
 m=bpy.data.meshes.new(name);m.from_pydata([coord(v) for v in verts],[],faces);m.update();o=bpy.data.objects.new(name,m);bpy.context.collection.objects.link(o);o.data.materials.append(M[mat]);return o
def start():bpy.ops.object.select_all(action='DESELECT');return set(bpy.data.objects)
def finish(name,before,join=True):
 objects=[o for o in bpy.data.objects if o not in before and o.type=='MESH'];bpy.ops.object.select_all(action='DESELECT')
 for o in objects:o.select_set(True)
 bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.convert(target='MESH')
 if join:bpy.ops.object.join();objects=[bpy.context.object];objects[0].name=name
 for o in objects:
  bpy.context.view_layer.objects.active=o
  bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
  if join:bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
 bpy.ops.export_scene.fbx(filepath=str(OUT/(name+'.fbx')),use_selection=True,object_types={'MESH'},bake_anim=False,add_leaf_bones=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True,path_mode='AUTO')
 for o in objects:o.hide_set(True)
 models.extend(objects);print('CITY_ART',name,sum(len(o.data.polygons) for o in objects),flush=True)
def window(x,y,z,w=1.4,h=1.75,balcony=False):
 box('Recess shadow',(x,y,z),(w+.16,h+.18,.10),'CityIron',.01)
 box('Window panes',(x,y,z+.075),(w,h,.035),'CityGlass',.004)
 # Different depths in the recess catch light and read as actual sash windows.
 for s in [-1,1]:box('Jamb',(x+s*(w/2+.06),y,z+.10),(.10,h+.27,.14),'CityTrim')
 for s in [-1,1]:box('Lintel sill',(x,y+s*(h/2+.08),z+.16),(w+.36,.13,.32),'CitySandstone')
 box('Center mullion',(x,y,z+.12),(.055,h,.06),'CityTrim',.006)
 box('Meeting rail',(x,y+.08,z+.13),(w,.055,.055),'CityTrim',.006)
 for s in [-1,1]:box('Linen curtain',(x+s*w*.36,y,z+.10),(w*.17,h*.93,.014),'CityFabric',.006)
 if balcony:
  box('Balcony slab',(x,y-h*.5-.15,z+.53),(w+1.0,.13,1.06),'CitySandstone')
  for j in range(11):beam('Baluster',(x-w*.5-.30+j*(w+.60)/10,y-h*.5-.1,z+1.02),(x-w*.5-.30+j*(w+.60)/10,y-h*.5+.70,z+1.02),.014,'CityIron')
  beam('Balcony handrail',(x-w*.5-.4,y-h*.5+.72,z+1.02),(x+w*.5+.4,y-h*.5+.72,z+1.02),.032,'CityIron')
def roof(w,d,y):
 h=w*.25
 for s in [-1,1]:
  verts=[(0,y+h,-d*.5-.3),(0,y+h,d*.5+.3),(s*(w*.5+.35),y,d*.5+.3),(s*(w*.5+.35),y,-d*.5-.3)]
  o=mesh('Slate slope',verts,[(0,1,2,3) if s>0 else (3,2,1,0)],'CityRoof');sol=o.modifiers.new('Roof thickness','SOLIDIFY');sol.thickness=.11
  beam('Gutter',(s*(w*.5+.27),y,-d*.5-.35),(s*(w*.5+.27),y,d*.5+.35),.075,'CityIron')
  for k in range(11):
   t=(k+.3)/11;beam('Tile course',(s*w*.5*t,y+h*(1-t)+.04,-d*.5-.29),(s*w*.5*t,y+h*(1-t)+.04,d*.5+.29),.018,'CityRoof')
 for s in [-1,1]:mesh('Gable',[(-w*.5,y,s*d*.5),(w*.5,y,s*d*.5),(0,y+h,s*d*.5)],[(0,1,2),(2,1,0)],'CityStucco')
 beam('Ridge cap',(0,y+h+.04,-d*.5-.4),(0,y+h+.04,d*.5+.4),.11,'CityRoof')
 box('Chimney',(w*.27,y+h,-d*.21),(.64,2.0,.72),'CityBrick');box('Chimney coping',(w*.27,y+h+1.06,-d*.21),(.81,.16,.87),'CitySandstone')
def building(name,w,d,floors,brick=False,shop=False):
 before=start();wall='CityBrick' if brick else 'CityStucco';height=3.1*floors
 box('Masonry',(0,height*.5,d*-.03),(w,height,d),wall,.035);box('Foundation',(0,.20,0),(w+.16,.4,d+.15),'CitySandstone')
 for f in range(floors+1):box('String course',(0,.15+f*3.1,d*.5+.05),(w+.3,.15,.24),'CitySandstone')
 for x in [-w*.5+.16,w*.5-.16]:
  for j in range(int(height/.42)):box('Corner quoin',(x,.35+j*.42,d*.5+.07),(.35,.32,.15),'CitySandstone',.015)
 for floor in range(floors):
  y=1.65+floor*3.1
  if floor==0:
   box('Door reveal',(0,1.43,d*.5+.05),(1.55,2.65,.18),'CityIron')
   box('Painted door',(0,1.38,d*.5+.17),(1.34,2.50,.07),'CityPaint')
   for py in [.57,1.35,2.04]:box('Door panel',(0,py,d*.5+.22),(1.05,.51,.04),'CityWood')
   beam('Door handle',(.46,1.22,d*.5+.27),(.46,1.4,d*.5+.27),.021,'CityChrome')
   box('Threshold',(0,.15,d*.5+.42),(1.75,.3,.9),'CitySandstone')
   for x in [-w*.29,w*.29]:window(x,y,d*.5+.06,w*.27 if shop else 1.55,2 if shop else 1.65)
  else:
   for x in [-w*.30,0,w*.30]:window(x,y,d*.5+.06,1.5,1.8,balcony=floor==1 and x==0)
  # Side windows add depth when viewed down cross streets.
  for side in [-1,1]:
   for zz in [-d*.25,d*.23]:
    pane=box('Side window',(side*(w*.5+.022),y,zz),(.04,1.65,1.25),'CityGlass',.008)
    for v in [-1,1]:box('Side sill',(side*(w*.5+.1),y+v*.91,zz),(.24,.14,1.5),'CitySandstone')
 if shop:
  box('Shop fascia',(0,2.87,d*.5+.21),(w-.55,.65,.18),'CityPaint')
  for j in range(20):
   o=box('Striped canvas',(-w*.47+j*w*.0495,2.45,d*.5+.88),(w*.049,.055,1.48),'CityFabric' if j%2==0 else 'CityPaint',.003);o.rotation_euler[0]=math.radians(12)
   box('Valance',(-w*.47+j*w*.0495,2.20,d*.5+1.59),(w*.049,.22,.04),'CityFabric' if j%2==0 else 'CityPaint',.003)
 for s in [-1,1]:beam('Downpipe',(s*(w*.5-.17),.3,d*.5+.21),(s*(w*.5-.17),height,d*.5+.21),.037,'CityIron')
 box('Cornice',(0,height,0),(w+.45,.22,d+.4),'CityTrim');roof(w,d,height+.13);finish(name,before)
building('terrace_stucco',8,8.4,3)
building('terrace_brick',8,8.4,3,True)
building('townhouse',7.4,8.6,2)
building('shopfront',12,10,2,False,True)
building('warehouse',15,13,2,True,True)

# Cars use a shaped shell, separate rolling wheels, trim, lights and number plates.
def car(name,van=False):
 b=start();length=4.6 if not van else 5.1;width=1.82
 # Cross sections run nose to tail, with a sloped bonnet and roof line.
 zs=[-length*.5,-length*.38,-.85,.85,length*.35,length*.5]
 tops=[.67,.86,1.44 if not van else 1.85,1.46 if not van else 1.85,.83,.66]
 verts=[]
 for z,h in zip(zs,tops):
  for x,y in [(-width*.47,.34),(-width*.51,.69),(-width*.42,h),(width*.42,h),(width*.51,.69),(width*.47,.34)]:verts.append((x,y,z))
 faces=[tuple(range(5,-1,-1)),tuple(range(30,36))]
 for j in range(5):
  for k in range(6):faces.append((j*6+k,j*6+(k+1)%6,(j+1)*6+(k+1)%6,(j+1)*6+k))
 body=mesh('Bodywork',verts,faces,'CityPaint');be=body.modifiers.new('Coachwork radii','BEVEL');be.width=.13;be.segments=3;bpy.context.view_layer.objects.active=body;bpy.ops.object.modifier_apply(modifier=be.name);body.modifiers.new('Body normals','WEIGHTED_NORMAL')
 # Windows sit above the belt line, with a slightly recessed dark interior.
 for side in [-1,1]:
  for z0,z1 in [(-.78,-.03),(.08,.77)]:
   h=1.70 if van else 1.35
   mesh('Side glass',[(side*.925,.89,z0),(side*.815,h,z0+.06),(side*.815,h,z1-.05),(side*.925,.89,z1)],[(0,1,2,3),(3,2,1,0)],'CityGlass')
  box('Door handle',(side*.94,.85,.31),(.025,.035,.20),'CityChrome',.01)
  box('Wing mirror',(side*1.0,1.0,-.80),(.17,.13,.23),'CityPaint',.04)
  box('Sill',(side*.9,.35,0),(.08,.07,3.45),'CityIron')
 top=1.87 if van else 1.48
 mesh('Windshield',[(-.74,1.03,-1.55),(-.72,top,-.84),(.72,top,-.84),(.74,1.03,-1.55)],[(0,1,2,3),(3,2,1,0)],'CityGlass')
 mesh('Rear glass',[(-.74,1.03,1.55),(.74,1.03,1.55),(.72,top,.84),(-.72,top,.84)],[(0,1,2,3),(3,2,1,0)],'CityGlass')
 for end in [-1,1]:
  box('Bumper',(0,.49,end*(length*.5+.025)),(1.73,.13,.13),'CityChrome',.035)
  box('Number plate',(0,.62,end*(length*.5+.073)),(.46,.13,.02),'CityTrim',.008)
  for side in [-1,1]:box('Headlamp' if end<0 else 'Tail lamp',(side*.61,.74,end*(length*.48)),(.37,.19,.12),'CityLight' if end<0 else 'CityTail',.045)
 for j in range(7):box('Front grille',(-.34+j*.113,.71,-length*.5-.01),(.047,.15,.04),'CityIron',.006)
 # Merge fixed shell only, then create wheel pivots at their physical centers.
 shell=[o for o in bpy.data.objects if o not in b and o.type=='MESH'];bpy.ops.object.select_all(action='DESELECT')
 for o in shell:o.select_set(True)
 bpy.context.view_layer.objects.active=shell[0];bpy.ops.object.convert(target='MESH');bpy.ops.object.join();bpy.context.object.name='Body'
 for side in [-1,1]:
  for end in [-1,1]:
   p=(side*.87,.37,end*1.41);tire=cylinder('Wheel_'+str(side)+'_'+str(end),p,.35,.21,'CityRubber',32);tire.rotation_euler[1]=math.pi/2
   hub=cylinder('Alloy', (side*.994,.37,end*1.41),.235,.022,'CityChrome',24);hub.rotation_euler[1]=math.pi/2
   bpy.ops.object.select_all(action='DESELECT');tire.select_set(True);hub.select_set(True);bpy.context.view_layer.objects.active=tire;bpy.ops.object.convert(target='MESH');bpy.ops.object.join()
 finish(name,b,False)
car('harbor_sedan');car('harbor_van',True)

b=start()
for x in [-2.3,2.3]:
 for z in [-1.7,1.7]:cylinder('Column',(x,1.75,z),.115,3.5,'CityTrim')
box('Gazebo platform',(0,.12,0),(5.7,.24,4.5),'CitySandstone');roof(5.4,4.2,3.4)
for s in [-1,1]:
 beam('Handrail',(-2.3,1.05,s*1.7),(2.3,1.05,s*1.7),.06,'CityWood')
 for j in range(17):beam('Spindle',(-2.2+j*.275,.25,s*1.7),(-2.2+j*.275,1.0,s*1.7),.025,'CityTrim')
finish('park_gazebo',b)
b=start()
cylinder('Lower basin',(0,.22,0),2.4,.44,'CitySandstone',64);cylinder('Water',(0,.47,0),2.2,.035,'CityWater',64)
for r,y in [(2.3,.48),(1.1,1.15),(.6,1.82)]:
 bpy.ops.mesh.primitive_torus_add(major_radius=r,minor_radius=.09,major_segments=48,minor_segments=8,location=coord((0,y,0)));bpy.context.object.data.materials.append(M['CitySandstone'])
cylinder('Pedestal',(0,.94,0),.23,1.6,'CitySandstone');cylinder('Upper dish',(0,1.1,0),1.12,.16,'CitySandstone',48);cylinder('Crown',(0,1.75,0),.6,.15,'CitySandstone',48)
finish('park_fountain',b)
b=start()
for x in [-1.8,1.8]:box('Support',(x,1.45,0),(.10,2.9,.10),'CityIron')
box('Shelter roof',(0,2.9,0),(4.1,.13,1.7),'CityIron');box('Back glass',(0,1.6,.7),(3.8,2.45,.04),'CityGlass')
box('Seat',(0,.53,.34),(3.35,.10,.46),'CityWood');box('Seat back',(0,.9,.57),(3.35,.6,.05),'CityWood')
finish('bus_shelter',b)
b=start()
for x in [-.7,.7]:box('Stall leg',(x,1.25,0),(.08,2.5,.08),'CityWood')
box('Market counter',(0,.83,0),(1.7,.12,.9),'CityWood')
for i in range(10):box('Market canopy',(-.84+i*.187,2.5,0),(.184,.05,1.6),'CityFabric' if i%2==0 else 'CityPaint')
for x in [-.5,0,.5]:
 box('Produce crate',(x,1,0),(.44,.24,.62),'CityWood')
 for j in range(6):
  bpy.ops.mesh.primitive_uv_sphere_add(segments=10,ring_count=6,radius=.08,location=coord((x-.10+(j%2)*.20,1.17,-.18+(j//2)*.18)));bpy.context.object.data.materials.append(M['CityTail'] if x<0 else M['CityLeaf'])
finish('market_stall',b)

# Seat dimensions match the baked resident poses (0.50 m seat, facing +Z).
b=start()
for side in [-1,1]:
 for z in [-.18,.18]:box('Bench leg',(side*.78,.24,z),(.055,.48,.055),'CityIron',.009)
 box('Seat support',(side*.78,.45,0),(.065,.06,.56),'CityIron',.009)
 box('Back support',(side*.78,.71,-.27),(.055,.60,.055),'CityIron',.009)
 box('Arm rest',(side*.88,.71,.02),(.065,.06,.57),'CityWood',.018)
 box('Arm support',(side*.88,.59,.23),(.035,.25,.035),'CityIron',.007)
for j in range(7):box('Seat slat',(0,.48,-.235+j*.078),(1.91,.045,.063),'CityWood',.01)
for j in range(5):box('Back slat',(0,.62+j*.09,-.29),(1.91,.065,.045),'CityWood',.01)
finish('public_bench',b)

for i,o in enumerate(models):o.hide_set(False);o.location.x+=i*18
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'SidneyHarbor_City.blend'))
print('CITY_SOURCE_READY',flush=True)
