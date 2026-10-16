import bpy, sys, mathutils
f = sys.argv[sys.argv.index('--')+1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=f)
for o in bpy.data.objects:
    s = f"{o.name} {o.type} loc={tuple(round(v,2) for v in o.location)} rot={tuple(round(v,2) for v in o.rotation_euler)} scale={tuple(round(v,3) for v in o.scale)}"
    if o.type=='MESH':
        me=o.data
        mn=[min(v.co[i] for v in me.vertices) for i in range(3)]; mx=[max(v.co[i] for v in me.vertices) for i in range(3)]
        s += f" v={len(me.vertices)} bbox={[round(x,2) for x in mn]}..{[round(x,2) for x in mx]} mats={[m.name for m in me.materials]} colattr={[c.name+':'+c.domain+':'+c.data_type for c in me.color_attributes]} uv={len(me.uv_layers)}"
    print(s)
