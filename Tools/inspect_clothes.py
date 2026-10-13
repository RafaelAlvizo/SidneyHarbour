import bpy,json
bpy.ops.wm.open_mainfile(filepath=r'D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor\ArtSource\City\ResidentFemale2.blend')
for o in bpy.context.scene.objects:
 if o.type in ['MESH','ARMATURE']:
  print('OBJECT',o.name,'parent',o.parent.name if o.parent else None,'matrix',list(map(list,o.matrix_world)),'inverse',list(map(list,o.matrix_parent_inverse)))
  if o.type=='ARMATURE':
   for b in o.data.bones:
    if any(n in b.name.lower() for n in ['foot','hand','arm','spine','neck']):print('BONE',b.name,list(b.head_local),list(b.tail_local))
