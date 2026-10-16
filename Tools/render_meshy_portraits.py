"""Render conversation portraits directly from the supplied 3D models."""
import os
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent
os.environ['TEMP']=os.environ['TMP']=str(ROOT/'LocalToolData/Temp')
os.environ['OPENBLAS_NUM_THREADS']='1'
import bpy
from mathutils import Vector
for name,match in [('poppy','Coffee_Shop_Cutie'),('hazel','Grandma_Gardener'),('finn','Little_Angler'),('cedar','The_Kindly_Craftsman')]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory=str(ROOT/'LocalToolData/Temp')
    source=next((ROOT/'ArtSource/MeshyExpansion').rglob('*'+match+'*.fbx'))
    bpy.ops.import_scene.fbx(filepath=str(source))
    scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=24;scene.cycles.use_denoising=False
    scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=512;scene.render.resolution_y=512;scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new('Portrait');scene.world.color=(.35,.4,.42)
    scene.view_settings.view_transform='AgX';target=Vector((0,0,.23))
    bpy.ops.object.camera_add(location=(0,-3,.25));cam=bpy.context.object;cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.type='ORTHO';cam.data.ortho_scale=.64;scene.camera=cam
    for pos,power in [((-2,-3,4),240),((2,-1,1),100),((0,2,2),200)]:
        bpy.ops.object.light_add(type='AREA',location=pos);light=bpy.context.object;light.data.energy=power;light.data.size=3
        light.rotation_euler=(target-light.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(ROOT/'Assets/Sidney/Resources/Portraits'/(name+'.png'))
    bpy.ops.render.render(write_still=True)
    print('PORTRAIT',name,flush=True)
