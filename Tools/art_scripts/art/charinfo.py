import bpy, sys
f = sys.argv[sys.argv.index('--')+1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)
for o in bpy.data.objects:
    print(o.name, o.type, 'parent=', o.parent.name if o.parent else None, 'rot', tuple(round(x,2) for x in o.rotation_euler), 'scale', tuple(round(x,3) for x in o.scale))
    if o.type == 'ARMATURE':
        for b in o.data.bones: print('   bone', b.name, 'parent', b.parent.name if b.parent else None, tuple(round(x,2) for x in b.head_local), tuple(round(x,2) for x in b.tail_local))
    if o.type == 'MESH': print('   mats', [m.name for m in o.data.materials], 'v', len(o.data.vertices), 'groups', len(o.vertex_groups))
