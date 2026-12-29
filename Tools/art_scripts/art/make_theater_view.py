"""A quick picture of whatever is in the open Blender scene (used by make_theater_popcorn.py --preview)."""
import bpy, math
from mathutils import Vector


def view(path, look, size, px=700):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = True; sc.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('w'); w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (1, 0.93, 0.85, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 0.7; sc.world = w
    s = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); s.data.energy = 2.2; s.rotation_euler = (math.radians(45), 0, math.radians(150)); sc.collection.objects.link(s)
    c = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(c); sc.camera = c; c.location = Vector(look) + Vector((0.5, 2.0, 0.8)) * size
    c.rotation_euler = (Vector(look) - c.location).to_track_quat('-Z', 'Y').to_euler(); c.data.angle = math.radians(26); sc.render.resolution_x = sc.render.resolution_y = px; sc.render.filepath = path; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(s); bpy.data.objects.remove(c)
