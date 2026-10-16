import bpy, sys
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=sys.argv[-1])
o=[o for o in bpy.data.objects if o.type=='MESH'][0]; me=o.data
for mi,m in enumerate(me.materials):
    zs=[me.vertices[v].co.z for p in me.polygons if p.material_index==mi for v in p.vertices]
    print(m.name, round(min(zs),2), round(max(zs),2))
