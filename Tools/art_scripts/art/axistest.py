import bpy, bmesh
bpy.ops.wm.read_factory_settings(use_empty=True)
me=bpy.data.meshes.new('t'); bm=bmesh.new()
for co in [(0,2,0),(1,0,0),(0,0,1)]: bm.verts.new(co)
bm.faces.new(bm.verts); bm.to_mesh(me)
o=bpy.data.objects.new('t',me); bpy.context.scene.collection.objects.link(o)
for fwd in ['-Z','Z']:
    bpy.ops.export_scene.fbx(filepath=f'/tmp/t{fwd}.fbx', axis_forward=fwd, axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', use_selection=False)
for fwd in ['-Z','Z']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f'/tmp/t{fwd}.fbx')
    o=bpy.data.objects[0]
    print(fwd, o.rotation_euler[:], [tuple(round(c,2) for c in v.co) for v in o.data.vertices], o.scale[:])
