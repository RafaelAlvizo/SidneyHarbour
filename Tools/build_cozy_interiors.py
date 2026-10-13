"""Small, distinct shop furnishings authored at real-world scale."""
import pathlib
source=pathlib.Path(__file__).with_name('build_cozy_art.py').read_text(encoding='utf-8')
exec(source.split("M['ShopGlazing']")[0])
b=start()
for x in [-1.30,1.30]:box('Cabinet side',(x,1.02,0),(.10,2.04,.46),'Cedar')
for row in range(4):
 y=.18+row*.49;box('Kitchen shelf',(0,y,0),(2.7,.08,.48),'Cedar')
 for i in range(8):
  x=-1.13+i*.32
  if row==0:
   for j in range(4):cylinder('Stacked saucer',(x,y+.07+j*.025,.015),.105,.024,'CityTrim',16)
  elif row==1:
   cylinder('Coffee cup',(x,y+.115,0),.075,.15,'CityTrim',16);torus('Cup handle',(x+.086,y+.14,0),.035,.013,'CityTrim').rotation_euler[0]=math.pi/2
  elif row==2:
   box('Roastery bag',(x,y+.18,0),(.22,.30,.18),'CityFabric');box('Bag label',(x,y+.17,.095),(.16,.12,.01),'CoastalBlue',.002)
  else:
   cylinder('Tea caddy',(x,y+.19,0),.095,.30,'CoastalMint',16);cylinder('Caddy lid',(x,y+.35,0),.10,.035,'CityChrome',16)
finish('cozy_cafe_shelf',b)
b=start();box('Retail cabinet',(0,.5,0),(3.6,1,.8),'CityStucco');box('Retail worktop',(0,1.03,0),(3.75,.09,.98),'Cedar')
for x in [-1.14,0,1.14]:
 box('Cabinet panel',(x,.5,.415),(1.06,.82,.035),'CityWood');beam('Brass handle',(x-.12,.77,.46),(x+.12,.77,.46),.013,'CityChrome')
box('Till',(1.1,1.23,0),(.30,.3,.28),'CityIron',.035);box('Paper bag',(-.90,1.23,0),(.33,.34,.20),'CityFabric');torus('Bag handle',(-.90,1.44,0),.08,.01,'Cedar').rotation_euler[0]=math.pi/2
finish('cozy_retail_counter',b)
b=start()
for x in [-1.1,1.1]:
 beam('Clothes rail upright',(x,0,0),(x,1.84,0),.035,'CityChrome');beam('Clothes rail foot',(x,.03,-.35),(x,.03,.35),.04,'CityIron')
beam('Hanging rail',(-1.1,1.84,0),(1.1,1.84,0),.034,'CityChrome')
for i in range(8):
 x=-.88+i*.25;beam('Hanger',(x,1.75,-.19),(x,1.61,.19),.012,'Cedar')
 box('Folded linen scarf',(x,1.21,0),(.045,.92,.39),['CoastalBlue','CoastalMint','CoastalCoral','CityFabric'][i%4],.022)
finish('cozy_clothes_rail',b)
for i,o in enumerate(models):o.hide_set(False);o.location.x+=i*5
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Sidney_Shop_Furnishings.blend'))
print('SHOP_FURNISHINGS_READY',flush=True)
