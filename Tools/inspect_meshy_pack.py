"""Inspect only the project's preserved copies; all output is on D:."""
import os
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
os.environ['OPENBLAS_NUM_THREADS'] = '1'
os.environ['OMP_NUM_THREADS'] = '2'
import bpy, json
from mathutils import Vector
REPORT = ROOT / 'Reports/Sidney/MeshyExpansion'
REPORT.mkdir(parents=True, exist_ok=True)
reports=[]
for path in sorted((ROOT/'ArtSource/MeshyExpansion').rglob('*.fbx')):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory = str(ROOT/'LocalToolData/Temp')
    bpy.ops.import_scene.fbx(filepath=str(path))
    meshes=[o for o in bpy.data.objects if o.type=='MESH']
    points=[o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    lo=Vector([min(v[a] for v in points) for a in range(3)])
    hi=Vector([max(v[a] for v in points) for a in range(3)])
    record={'file':str(path.relative_to(ROOT)), 'bounds':[list(lo),list(hi)],
        'meshes':[{'name':o.name,'vertices':len(o.data.vertices),'faces':len(o.data.polygons),
                   'uv_layers':len(o.data.uv_layers),'materials':[m.name if m else None for m in o.data.materials],
                   'bounds':[list(o.matrix_world @ Vector(c)) for c in (o.bound_box[0],o.bound_box[6])]} for o in meshes],
        'armatures':[o.name for o in bpy.data.objects if o.type=='ARMATURE'],
        'images':[{'name':i.name,'size':list(i.size),'path':i.filepath,'packed':bool(i.packed_file)} for i in bpy.data.images]}
    reports.append(record)
    (REPORT/'inventory.json').write_text(json.dumps(reports,indent=2))
    print(path.stem, 'meshes',len(meshes),'vertices',sum(len(o.data.vertices) for o in meshes),'bounds',list(hi-lo),flush=True)
    scene=bpy.context.scene
    scene.render.engine='CYCLES';scene.cycles.samples=8;scene.cycles.use_denoising=False
    scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=640;scene.render.resolution_y=640;scene.render.resolution_percentage=100
    scene.view_settings.view_transform='AgX'
    scene.world=bpy.data.worlds.new('Studio');scene.world.use_nodes=True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.35,.35,.35,1)
    scene.world.node_tree.nodes['Background'].inputs[1].default_value=.6
    center=(lo+hi)/2; size=max(hi-lo)
    prop=any(n in path.stem for n in ['Road_Trip','Harbor_Haven','segmentation','Buddy'])
    direction=Vector((2,-4,1.7) if prop else (0,-4,.25))
    bpy.ops.object.camera_add(location=center+direction*size)
    camera=bpy.context.object;camera.rotation_euler=(center-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.type='ORTHO';camera.data.ortho_scale=size*1.3;scene.camera=camera
    for offset,power in [((-3,-4,5),500),((3,-2,3),200),((0,3,4),300)]:
        bpy.ops.object.light_add(type='AREA',location=center+Vector(offset)*size)
        light=bpy.context.object;light.data.energy=power*size*size;light.data.shape='DISK';light.data.size=size*3
        light.rotation_euler=(center-light.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(REPORT/(path.stem+'.png'))
    bpy.ops.render.render(write_still=True)
