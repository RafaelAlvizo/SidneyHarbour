import bpy, sys, glob, os
for f in sys.argv[sys.argv.index('--')+1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f)
    v = sum(len(o.data.vertices) for o in bpy.data.objects if o.type=='MESH')
    print(os.path.basename(f), v)
