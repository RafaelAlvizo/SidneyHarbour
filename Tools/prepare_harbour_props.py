"""Game-sized hand tools. Run with the same bpy environment as prepare_character."""
from pathlib import Path
import os
import shutil
import math
import bpy
from mathutils import Matrix, Vector

root = Path(__file__).resolve().parents[1]
source = Path(os.getenv("SIDNEY_CHARACTER_SOURCE", "D:/WORK/VIDEOGAMES/Assets")) / "New assets"
out = root / "Assets/Sidney/Resources/Harbour"
out.mkdir(exist_ok=True, parents=True)
for i in (1, 2):
    shutil.copyfile(source / "major" / f"major {i}.png", out / f"mayor{i}.png")

# Grip centres in the original Meshy coordinates. The car pivots on the ground.
for name, pattern, budget, scale, pivot in [
    ("net", "Wooden_Bug_Net", 12000, .70, (.74, 0, -.415)),
    ("rod", "Whimsical_Fishing_Rod", 14000, .78, (.54, -.055, -.68)),
]:
    path = next(source.glob(f"Meshy_AI_{pattern}*/**/*.fbx"))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    body, = [o for o in bpy.data.objects if o.type == 'MESH']
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    body.data.transform(Matrix.Rotation(-math.pi/2, 4, 'Z') @ Matrix.Scale(scale, 4) @ Matrix.Translation(-Vector(pivot)))
    mod = body.modifiers.new('Game mesh', 'DECIMATE')
    mod.ratio = min(1, budget / len(body.data.polygons))
    mod.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    for face in body.data.polygons:
        face.use_smooth = True
    body.name = name
    body.data.materials.clear()
    shutil.copyfile(path.with_suffix(".png"), out / f"{name}_color.png")
    bpy.ops.export_scene.fbx(filepath=str(out / f"{name}.fbx"), use_selection=True,
        axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS', bake_anim=False, path_mode='STRIP')
    print(name, body.dimensions, len(body.data.polygons), flush=True)
