"""Regenerate only coastal building exteriors, preserving final botanical assets."""
import pathlib
source=pathlib.Path(__file__).with_name('build_cozy_art.py').read_text(encoding='utf-8')
exec(source.split("shell('shopfront',12,10,1,True)")[0]+"shell('shopfront',12,10,1,True)")
for i,o in enumerate(models):o.hide_set(False);o.location.x+=i*15
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Sidney_Coastal_Architecture.blend'))
print('COASTAL_ARCHITECTURE_READY',flush=True)
