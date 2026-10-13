"""A walkable blue-and-white pier shop inspired by the supplied Sidney waterfront references."""
import pathlib
common=pathlib.Path(__file__).with_name('build_city_art.py').read_text(encoding='utf-8')
exec(common.split("building('terrace_stucco'")[0])
m=bpy.data.materials.new('CoastalBlue');m.diffuse_color=(.19,.51,.72,1);M['CoastalBlue']=m
b=start();box('Shop floor',(0,.08,0),(8,.16,8),'CityWood')
box('Back wall',(0,2,-4),(8,4,.22),'CoastalBlue')
for side in [-1,1]:
 box('Side wall',(side*3.9,2,0),(.2,4,8),'CoastalBlue')
 box('Front panel base',(side*2.43,.58,4),(3.14,1.16,.22),'CoastalBlue')
 box('Front panel head',(side*2.43,3.64,4),(3.14,.72,.22),'CoastalBlue')
 for xx in [1.27,3.72]:box('Window pier',(side*xx,2.22,4),(.76,2.16,.22),'CoastalBlue')
 window(side*2.5,2.22,4.06,1.6,2.08)
 box('Door frame',(side*.88,1.43,4.10),(.12,2.86,.15),'CityTrim')
 box('White corner trim',(side*3.9,2,4.06),(.2,4,.14),'CityTrim')
 for y in [i*.19 for i in range(6)]:box('Coastal weatherboard',(side*2.43,y,4.13),(3.12,.022,.025),'CoastalBlue',.002)
box('Door transom',(0,3.42,4),(1.75,1.16,.22),'CityTrim')
box('Open door',(-.82,1.40,3.37),(.07,2.66,1.23),'CityGlass')
box('Ceiling',(0,3.89,0),(8,.13,8),'CityTrim');roof(8,8,4)
box('Fish market sign',(0,3.56,4.2),(5.4,.62,.15),'CityTrim')
finish('sidney_fish_market',b)
for o in models:o.hide_set(False)
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Sidney_Blue_Wharf_Market.blend'))
print('BLUE_WHARF_MARKET_READY',flush=True)
