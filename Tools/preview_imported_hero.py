import os
os.environ['OPENBLAS_NUM_THREADS']='1'
os.environ['OMP_NUM_THREADS']='2'
import bpy, json
from pathlib import Path
from mathutils import Vector
root=Path(__file__).resolve().parent.parent
bpy.ops.wm.open_mainfile(filepath=str(root/'ArtSource/ImportedHero/Alex-rigged.blend'))
for obj in bpy.data.objects:
    if obj.type=='MESH':
        print(obj.name, len(obj.data.vertices), [(k.name,k.value) for k in obj.data.shape_keys.key_blocks] if obj.data.shape_keys else None,flush=True)
        if obj.data.shape_keys:
            for k in obj.data.shape_keys.key_blocks: k.value=0
scene=bpy.context.scene
scene.render.engine='CYCLES'; scene.cycles.samples=12; scene.cycles.use_denoising=False
scene.cycles.device='CPU'; scene.render.threads_mode='FIXED'; scene.render.threads=2
scene.render.resolution_x=512; scene.render.resolution_y=640; scene.render.resolution_percentage=100
scene.view_settings.view_transform='Standard'
bpy.ops.object.camera_add(location=(0,4,.75)); cam=bpy.context.object
cam.rotation_euler=(Vector((0,0,.75))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO'; cam.data.ortho_scale=1.7; scene.camera=cam
scene.render.filepath=str(root/'Reports/Sidney/ImportedHero/current-front.png')
bpy.ops.render.render(write_still=True)
