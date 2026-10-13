"""Author the Sidney coastal collection in Blender; shared meshes, clean silhouettes, no generated images."""
import pathlib
common=pathlib.Path(__file__).with_name('build_city_art.py').read_text()
exec(common.split("building('terrace_stucco'")[0])
colors2={'CoastalBlue':(.19,.51,.72,1),'CoastalMint':(.43,.70,.58,1),'CoastalCoral':(.91,.43,.32,1),'CoastalYellow':(.98,.74,.26,1),'FlowerPink':(.92,.16,.47,1),'FlowerCream':(1,.92,.62,1),'FlowerPurple':(.49,.22,.72,1),'FlowerLeaf':(.20,.47,.17,1),'Cedar':(.59,.34,.17,1),'BookBlue':(.14,.38,.55,1),'Coffee':(.12,.05,.025,1),'FlagRed':(.86,.04,.055,1)}
for name,c in colors2.items():
 m=bpy.data.materials.new(name);m.diffuse_color=c;m.use_nodes=True;m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=c;M[name]=m
def sphere(name,p,s,mat,segments=12):
 bpy.ops.mesh.primitive_uv_sphere_add(segments=segments,ring_count=6,radius=1,location=coord(p));o=bpy.context.object;o.name=name;o.scale=(s[0],s[2],s[1]);o.data.materials.append(M[mat])
 for f in o.data.polygons:f.use_smooth=True
 return o
def torus(name,p,r,t,mat):
 bpy.ops.mesh.primitive_torus_add(major_radius=r,minor_radius=t,major_segments=32,minor_segments=8,location=coord(p));o=bpy.context.object;o.name=name;o.data.materials.append(M[mat]);return o
def cladding(w,y0,y1,z,mat='CityStucco'):
 for i in range(int((y1-y0)/.20)):
  box('Weatherboard course',(0,y0+i*.20,z),(w,.018,.035),mat,.003)
def shell(name,w,d,style=0,shop=False):
 b=start();h=6.5 if shop else (6.3 if style==0 else 8.1);wall='CityBrick' if style==2 else 'CityStucco'
 if shop:
  box('Upper storey',(0,5.02,0),(w,3.0,d),wall)
  for side in [-1,1]:
   box('Side wall',(side*(w/2-.13),1.77,0),(.26,3.54,d),wall)
   box('Front window base',(side*(w/4+.58),.40,d/2),((w-2.3)/2,.8,.24),wall)
   box('Shopfront glazing',(side*(w/4+.58),1.89,d/2+.02),((w-2.45)/2,2.15,.025),'ShopGlazing' if 'ShopGlazing' in M else 'CityGlass',.002)
   for xx in [side*1.18,side*(w/2-.06)]:box('Storefront frame',(xx,1.76,d/2+.08),(.14,3.52,.18),'CityTrim')
  box('Back wall',(0,1.77,-d/2),(w,3.54,.24),wall)
  box('Interior floor',(0,.08,0),(w,.16,d),'CityWood')
  box('Ceiling',(0,3.45,0),(w,.18,d),'CityTrim')
  box('Door transom',(0,3.05,d/2+.05),(2.3,.68,.16),'CityTrim')
  # Door opens inward to a genuine 2.2 metre opening.
  box('Open glass door',(-1.09,1.42,d/2-.65),(.06,2.65,1.22),'CityGlass',.008)
  box('Door edge',(-1.09,1.42,d/2-1.28),(.07,2.68,.06),'CityChrome',.008)
  box('Door pull',(-1.03,1.24,d/2-.95),(.06,.4,.035),'CityChrome',.007)
  for side in [-1,1]:
   for k in range(12):
    x=side*(1.33+k*(w/2-1.42)/12)
    aw=box('Canvas awning',(x,3.18,d/2+.65),((w/2-1.4)/12+.006,.05,1.2),'CityTrim' if k%2==0 else 'CityPaint',.004);aw.rotation_euler[0]=math.radians(10)
    box('Valance',(x,3.0,d/2+1.23),((w/2-1.4)/12,.24,.035),'CityTrim' if k%2==0 else 'CityPaint',.006)
  box('Store fascia',(0,3.95,d/2+.10),(w-.35,.70,.16),'CityPaint')
  for x in [-w*.33,0,w*.33]:window(x,5.35,d/2+.05,2.1,1.45)
 else:
  box('House walls',(0,h/2,0),(w,h,d),wall)
  box('Foundation',(0,.19,0),(w+.12,.38,d+.10),'CitySandstone')
  for floor in range(2):
   y=1.7+floor*3.0
   for x in [-w*.28,w*.28]:window(x,y,d/2+.02,1.65,1.7,style==1 and floor==1)
  box('Private front door',(0,1.4,d/2+.1),(1.32,2.65,.12),'CityPaint')
  box('Door window',(0,1.9,d/2+.18),(.76,.82,.03),'CityGlass',.002)
  for y in [.44,.9]:box('Door inset',(0,y,d/2+.19),(.95,.32,.02),'CityWood')
  sphere('Door handle',(.46,1.21,d/2+.25),(.035,.035,.07),'CityChrome')
  box('Porch landing',(0,.12,d/2+.85),(w+.5,.24,1.7),'Cedar')
  if style==0:
   box('Porch roof',(0,3,d/2+.75),(w+.5,.16,1.7),'CityRoof')
   for x in [-w/2+.3,w/2-.3]:box('Porch post',(x,1.5,d/2+1.30),(.15,3,.15),'CityTrim')
  for s in [-1,1]:
   box('Corner board',(s*(w/2-.08),h/2,d/2+.09),(.16,h,.1),'CityTrim')
   for y in [1.7,4.7]:
    for z in [-2,2]:
     box('Side sash',(s*(w/2+.014),y,z),(.035,1.6,1.45),'CityGlass',.002)
     for dz in [-.78,.78]:box('Side sash jamb',(s*(w/2+.075),y,z+dz),(.12,1.85,.09),'CityTrim',.01)
     for dy in [-.88,.88]:box('Side sash sill',(s*(w/2+.09),y+dy,z),(.22,.12,1.77),'CityTrim',.01)
     box('Side sash rail',(s*(w/2+.075),y+.1,z),(.10,.055,1.53),'CityTrim',.004)
     box('Side sash mullion',(s*(w/2+.075),y,z),(.10,1.6,.055),'CityTrim',.004)
  for y in [1.7,4.7]:
   for x in [-w*.28,w*.28]:
    before=set(bpy.data.objects);window(x,y,d/2+.02,1.65,1.7)
    for o in set(bpy.data.objects)-before:o.location.y=-o.location.y;o.rotation_euler[2]+=math.pi
 if style==0 and not shop:roof(w,d,h)
 else:
  box('Flat roof',(0,h+.04,0),(w+.32,.2,d+.35),'CityRoof')
  for zz in [-d/2,d/2]:box('Parapet coping',(0,h+.25,zz),(w+.4,.40,.22),'CityTrim')
  for xx in [-w/2,w/2]:box('Parapet coping',(xx,h+.25,0),(.22,.40,d),'CityTrim')
  if style==1:
   for j in range(12):box('Cedar accent',(w/2+.035,h*.45,-d/2+.4+j*.38),(.05,h*.84,.18),'Cedar',.004)
 box('Cornice',(0,h-.05,0),(w+.25,.17,d+.25),'CityTrim')
 finish(name,b)
M['ShopGlazing']=bpy.data.materials.new('ShopGlazing');M['ShopGlazing'].diffuse_color=(.60,.80,.86,.15)
shell('townhouse',7.4,8.4,0)
shell('terrace_stucco',8,8.4,1)
shell('terrace_brick',8,8.4,2)
shell('shopfront',12,10,1,True)

def flower(p,col,r=.085):
 x,y,z=p;beam('Flower stem',(x,y-.22,z),(x,y,z),.009,'FlowerLeaf')
 for j in range(5):
  a=j*math.tau/5;o=sphere('Petal',(x+math.cos(a)*r*.72,y,z+math.sin(a)*r*.72),(r*.7,.028,r*.43),col,8);o.rotation_euler[2]=a
 sphere('Pollen',(x,y+.018,z),(.03,.025,.03),'CoastalYellow',8)
def flowers(name,basket=False):
 b=start()
 if basket:
  cylinder('Basket',(0,.14,0),.31,.28,'CityIron',20)
  for i in range(3):
   a=i*math.tau/3;beam('Basket hanger',(math.cos(a)*.29,.22,math.sin(a)*.29),(0,.83,0),.012,'CityIron')
  for i in range(35):
   a=i*2.4;r=.42*math.sqrt(i/35);x=math.cos(a)*r;z=math.sin(a)*r;y=.45-r*.4+random.uniform(-.03,.06);sphere('Leaves',(x,y-.1,z),(.12,.07,.12),'FlowerLeaf',8);flower((x,y,z),['FlowerPink','FlowerCream','FlowerPurple'][i%3],.062)
 else:
  box('Planter',(0,.23,0),(3.2,.46,1.1),'CitySandstone',.07);box('Earth',(0,.48,0),(3,.03,.92),'Coffee',.02)
  for i in range(54):
   x=-1.37+(i%18)*.16;z=-.34+(i//18)*.34;y=.69+random.random()*.16;sphere('Foliage',(x,y-.1,z),(.16,.09,.14),'FlowerLeaf',8);flower((x,y,z),['FlowerPink','FlowerCream','FlowerPurple'][i%3])
 finish(name,b)
flowers('sidney_flower_bed');flowers('sidney_hanging_basket',True)

b=start();cylinder('Cedar piling',(0,.59,0),.16,1.18,'Cedar');cylinder('Blue cap',(0,1.20,0),.182,.13,'CoastalBlue');cylinder('Blue foot',(0,.10,0),.18,.20,'CoastalBlue')
for y in [.89,.94,.99]:torus('Coiled rope',(0,y,0),.17,.022,'CityFabric')
finish('sidney_bollard',b)
b=start()
for j in range(24):
 t=j/24;u=(j+1)/24;beam('Nautical rope',(t*6,.85-.20*math.sin(t*math.pi),0),(u*6,.85-.20*math.sin(u*math.pi),0),.027,'CityFabric')
finish('sidney_rope',b)

def chair(x,z,angle):
 def rot(p):return (x+p[0]*math.cos(angle)+p[2]*math.sin(angle),p[1],z-p[0]*math.sin(angle)+p[2]*math.cos(angle))
 for a in [-.21,.21]:
  for c in [-.21,.21]:beam('Chair leg',rot((a,.03,c)),rot((a*.83,.46,c*.83)),.018,'CityIron')
 for j in range(6):
  o=box('Chair seat',rot((0,.48,-.20+j*.08)),(.48,.035,.065),'Cedar',.008);o.rotation_euler[2]=-angle
 for a in [-.22,.22]:beam('Chair back',rot((a,.43,-.22)),rot((a,.91,-.28)),.019,'CityIron')
 for y in [.64,.75,.86]:
  o=box('Chair back slat',rot((0,y,-.25)),(.48,.075,.035),'Cedar',.01);o.rotation_euler[2]=-angle
b=start();cylinder('Bistro top',(0,.77,0),.59,.045,'Cedar',32);cylinder('Table leg',(0,.38,0),.042,.74,'CityIron')
for a in [0,math.pi/2,math.pi,math.pi*1.5]:beam('Table foot',(0,.09,0),(.43*math.cos(a),.03,.43*math.sin(a)),.025,'CityIron')
chair(0,-.90,0);chair(0,.90,math.pi)
cylinder('Bud vase',(0,.86,0),.055,.14,'CoastalBlue');flower((0,1.07,0),'FlowerPink',.06)
finish('cozy_bistro_set',b)

for style,name in enumerate(['cozy_bookcase','cozy_fabric_shelf','cozy_grocer_shelf']):
 b=start();box('Shelf back',(0,1.12,-.23),(2.8,2.24,.07),'Cedar')
 for x in [-1.4,1.4]:box('Shelf side',(x,1.12,0),(.08,2.24,.55),'CityTrim')
 for k in range(5):
  y=.12+k*.49;box('Shelf plank',(0,y,0),(2.8,.055,.6),'CityTrim')
  for j in range(12 if style==0 else 7):
   x=-1.27+j*(.215 if style==0 else .39);c=['CoastalBlue','CoastalCoral','CoastalMint','CoastalYellow','FlowerPurple'][((j*3+k)%5)]
   if style==0:
    h=.24+random.random()*.17;book=box('Book spine',(x,y+h/2+.04,.03),(.16,h,.32),c,.005);book.rotation_euler[1]=random.uniform(-.09,.09);box('Spine foil',(x,y+h*.8,.195),(.09,.014,.004),'CityTrim',0)
   elif style==1:
    for s in range(3):box('Folded fabric',(x,y+.06+s*.09,.015),(.33,.08,.46),c,.018)
   else:
    box('Produce crate',(x,y+.12,0),(.34,.22,.43),'Cedar')
    for v in range(3):sphere('Fresh produce',(x-.08+v*.08,y+.28,0),(.065,.07,.075),c,10)
 finish(name,b)
b=start();box('Checkout counter',(0,.50,0),(3.6,1,.82),'CityStucco');box('Oak countertop',(0,1.03,0),(3.75,.08,.98),'Cedar')
for j in range(22):box('Counter reed',(-1.70+j*.162,.51,.43),(.075,.89,.07),'Cedar',.015)
box('Espresso machine',(-.8,1.30,0),(.78,.45,.47),'CityChrome',.065);box('Machine fascia',(-.8,1.39,.24),(.67,.19,.025),'CityIron')
for x in [-1.02,-.60]:
 beam('Portafilter',(x,1.23,.25),(x,1.23,.43),.033,'CityIron');cylinder('Cup',(x,1.15,.28),.057,.10,'CityTrim');torus('Cup handle',(x+.067,1.18,.28),.033,.012,'CityTrim').rotation_euler[0]=math.pi/2
box('Pastry display',(.84,1.21,0),(1.12,.29,.64),'CityGlass',.02)
for j in range(4):sphere('Bun',(.47+j*.23,1.14,.1),(.10,.065,.10),'CoastalYellow')
box('Register',(1.55,1.25,-.1),(.27,.33,.25),'CityIron',.025)
finish('cozy_cafe_counter',b)
b=start();box('Florist worktop',(0,.94,0),(2.9,.11,.90),'Cedar')
for x in [-1.28,1.28]:box('Workbench leg',(x,.46,0),(.12,.92,.65),'CityTrim')
for x in [-.95,0,.95]:
 cylinder('Flower bucket',(x,1.14,0),.19,.33,'CityChrome')
 for j in range(8):a=j*2.4;flower((x+math.cos(a)*.19,1.52+random.random()*.12,math.sin(a)*.18),['FlowerPink','FlowerCream','FlowerPurple'][int(x+1)])
finish('cozy_florist_counter',b)

# The blue building on the pier is the strongest waterfront landmark in the supplied references.
b=start();box('Fish market cottage',(0,2.0,0),(8,4,6),'CoastalBlue');roof(8,6,4.0)
for x in [-3.85,3.85]:box('White corner trim',(x,2,3.06),(.22,4,.14),'CityTrim')
for y in [i*.19 for i in range(21)]:box('Coastal weatherboards',(0,y,3.03),(7.8,.025,.02),'CoastalBlue',.002)
for x in [-2.5,2.5]:window(x,2.2,3.06,1.6,1.8)
box('Market door',(0,1.45,3.08),(1.45,2.8,.12),'CityTrim');box('Door glass',(0,1.82,3.16),(1.12,1.8,.03),'CityGlass',.003)
box('Fish market sign',(0,3.52,3.19),(5.4,.62,.15),'CityTrim')
finish('sidney_fish_market',b)
b=start();cylinder('Bandshell stage',(0,.2,0),4.5,.4,'CitySandstone',48)
for i in range(24):
 a=i*math.pi/24;c=(i+1)*math.pi/24
 mesh('Bandshell arch',[(math.cos(a)*4.5,.4+math.sin(a)*4.1,-1.8),(math.cos(c)*4.5,.4+math.sin(c)*4.1,-1.8),(math.cos(c)*4.5,.4+math.sin(c)*4.1,1.2),(math.cos(a)*4.5,.4+math.sin(a)*4.1,1.2)],[(0,1,2,3),(3,2,1,0)],'CityTrim')
for i in range(11):
 a=(i+.5)*math.pi/11;beam('Shell rib',(math.cos(a)*4.45,.4+math.sin(a)*4.05,-1.8),(math.cos(a)*4.45,.4+math.sin(a)*4.05,1.2),.045,'Cedar')
finish('sidney_bandshell',b)

b=start();cylinder('Flagpole',(0,3,0),.035,6,'CityChrome');sphere('Pole finial',(0,6.02,0),(.07,.07,.07),'CityChrome')
for i in range(18):
 x=.03+i*.085;n=x+.085;z=.07*math.sin(i*.45)
 mesh('Canadian flag',[(x,4.8,z),(n,4.8,.07*math.sin((i+1)*.45)),(n,5.60,.07*math.sin((i+1)*.45)),(x,5.60,z)],[(0,1,2,3),(3,2,1,0)],'FlagRed' if i<4 or i>=14 else 'CityTrim')
leaf=[(0,.32),(.07,.13),(.15,.19),(.12,.03),(.29,.11),(.25,-.02),(.31,-.055),(.11,-.18),(.13,-.25),(.025,-.22),(.02,-.34),(-.02,-.34),(-.025,-.22),(-.13,-.25),(-.11,-.18),(-.31,-.055),(-.25,-.02),(-.29,.11),(-.12,.03),(-.15,.19),(-.07,.13)]
mesh('Maple leaf',[(.79+x,5.22+y,.10) for x,y in leaf],[tuple(range(len(leaf))),tuple(reversed(range(len(leaf))))],'FlagRed')
finish('sidney_canada_flag',b)

b=start();sphere('Gull body',(0,0,0),(.11,.10,.23),'CityTrim');sphere('Gull head',(0,.07,.21),(.067,.065,.07),'CityTrim');mesh('Gull beak',[(-.035,.065,.26),(.035,.065,.26),(0,.065,.37),(0,.035,.29)],[(0,1,2),(0,2,3),(1,3,2)],'CoastalYellow')
for s in [-1,1]:mesh('Gull wing',[(s*.05,.025,.12),(s*.62,.11,-.05),(s*.48,.055,-.16),(s*.09,0,-.14)],[(0,1,2,3),(3,2,1,0)],'CityTrim')
finish('sidney_gull',b)
b=start()
for z in [-.55,.55]:
 o=torus('Bicycle tire',(0,.36,z),.33,.03,'CityRubber');o.rotation_euler[1]=math.pi/2
 o=torus('Bicycle rim',(0,.36,z),.29,.012,'CityChrome');o.rotation_euler[1]=math.pi/2
 for i in range(12):a=i*math.tau/12;beam('Spoke',(0,.36,z),(0,.36+math.sin(a)*.29,z+math.cos(a)*.29),.003,'CityChrome')
for a,c in [((0,.36,-.55),(0,.35,0)),((0,.35,0),(0,.80,-.20)),((0,.80,-.20),(0,.36,-.55)),((0,.35,0),(0,.81,.38)),((0,.81,.38),(0,.80,-.2)),((0,.81,.38),(0,.36,.55))]:beam('Bicycle frame',a,c,.025,'CoastalCoral')
box('Bicycle saddle',(0,.88,-.2),(.20,.06,.26),'CityIron',.025);beam('Handle stem',(0,.80,.38),(0,1.03,.36),.022,'CityChrome');beam('Handlebar',(-.27,1.03,.36),(.27,1.03,.36),.019,'CityIron')
finish('sidney_bicycle',b)
b=start();box('A board face',(0,.76,0),(.76,1.13,.055),'CityPaint')
for s in [-1,1]:
 for x in [-.42,.42]:beam('A board legs',(x,.01,s*.28),(x,1.4,0),.037,'Cedar')
box('Board header',(0,1.38,0),(.91,.08,.10),'Cedar');finish('sidney_a_board',b)
b=start();beam('Fishing rod',(0,0,0),(0,1.9,.40),.012,'CityIron');beam('Cork grip',(0,0,0),(0,.32,.067),.025,'Cedar');o=cylinder('Reel',(0,.23,.10),.06,.07,'CityChrome');o.rotation_euler[1]=math.pi/2;finish('sidney_fishing_rod',b)

for i,o in enumerate(models):o.hide_set(False);o.location.x+=(i%8)*18;o.location.y+=(i//8)*18
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Sidney_ByTheSea_Collection.blend'))
print('COZY_COLLECTION_READY',flush=True)
