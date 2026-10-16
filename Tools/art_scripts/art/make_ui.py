"""Title-screen art: the clay 'Sidney Harbour' logo (Blender, Cycles, transparent) and flat UI
icons (numpy signed-distance shapes).  Output: <out>/Assets/Sidney/Resources/UI/*.png

    python make_ui.py -- <out dir> [logo] [icons]"""
import sys, os, math, zlib, struct
import numpy as np

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
UI = OUT + '/Assets/Sidney/Resources/UI/'
FONTS = os.path.join(os.path.dirname(__file__), '..', '..', '..', 'Assets', 'Sidney', 'Fonts')
WHAT = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []


def write_png(path, rgba):
    h, w, _ = rgba.shape
    raw = b''.join(b'\x00' + rgba[y].astype(np.uint8).tobytes() for y in range(h))
    def chunk(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


# ---------------------------------------------------------------- icons (white glyphs on transparent)
N = 128
yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
X = (xx + 0.5) / N * 2 - 1; Y = 1 - (yy + 0.5) / N * 2          # -1..1, y up


def circle(cx, cy, r): return np.hypot(X - cx, Y - cy) - r
def box(cx, cy, hw, hh, r=0.0):
    qx = np.abs(X - cx) - hw + r; qy = np.abs(Y - cy) - hh + r
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r
def poly(pts):
    """Signed distance to a convex polygon (counter-clockwise points)."""
    d = np.full(X.shape, -1e9, np.float32)
    for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1]):
        ex, ey = x1 - x0, y1 - y0; L = math.hypot(ex, ey); nx, ny = ey / L, -ex / L
        d = np.maximum(d, (X - x0) * nx + (Y - y0) * ny)
    return d
def rounded(d, r): return d - r
def union(*ds): return np.minimum.reduce(ds)
def sub(a, b): return np.maximum(a, -b)


def icon(name, d):
    a = np.clip(0.5 - d * N / 2, 0, 1)            # ~1px antialiasing
    img = np.zeros((N, N, 4), np.float32); img[..., :3] = 255; img[..., 3] = a * 255
    write_png(UI + 'icon_' + name + '.png', img)


def icons():
    icon('play', rounded(poly([(-0.42, -0.6), (0.62, 0.0), (-0.42, 0.6)]), 0.08))
    house = union(rounded(poly([(-0.72, 0.05), (0.0, 0.72), (0.72, 0.05)]), 0.06), box(0, -0.3, 0.5, 0.38, 0.06), box(0.42, 0.45, 0.09, 0.2, 0.03))
    icon('home', sub(house, box(0, -0.42, 0.14, 0.26, 0.06)))
    people = union(circle(-0.28, 0.32, 0.24), circle(0.32, 0.38, 0.2), box(-0.28, -0.38, 0.4, 0.3, 0.26), box(0.36, -0.3, 0.34, 0.3, 0.24))
    icon('people', people)
    a = np.arctan2(Y, X); r = np.hypot(X, Y)
    gear = r - (0.62 + 0.14 * np.clip(np.cos(a * 8) * 2.2, -1, 1))
    icon('gear', sub(rounded(gear, 0.02), circle(0, 0, 0.24)))
    door = union(box(-0.1, 0.0, 0.42, 0.7, 0.06))
    door = sub(door, box(-0.1, 0.0, 0.3, 0.58, 0.03))
    door = union(door, poly([(-0.4, -0.58), (0.05, -0.42), (0.05, 0.66), (-0.4, 0.58)]))
    door = sub(door, circle(-0.05, 0.0, 0.06))
    icon('door', union(door, rounded(poly([(0.42, -0.08), (0.72, 0.08), (0.42, 0.24)]), 0.02), box(0.36, 0.08, 0.18, 0.05)))
    car = union(box(0, -0.12, 0.8, 0.26, 0.16), box(-0.05, 0.25, 0.48, 0.22, 0.16))
    car = sub(car, box(-0.05, 0.27, 0.38, 0.13, 0.06))
    car = union(car, box(-0.05, 0.27, 0.03, 0.14))
    car = sub(car, union(circle(-0.45, -0.38, 0.2), circle(0.45, -0.38, 0.2)))
    icon('car', union(car, circle(-0.45, -0.38, 0.14), circle(0.45, -0.38, 0.14)))
    taxi = union(car, circle(-0.45, -0.38, 0.14), circle(0.45, -0.38, 0.14), box(-0.05, 0.6, 0.18, 0.09, 0.04))
    icon('taxi', taxi)
    pin = union(circle(0, 0.25, 0.5), poly([(-0.42, 0.0), (0.0, -0.85), (0.42, 0.0)]))
    icon('pin', sub(pin, circle(0, 0.25, 0.2)))
    icon('wave', sub(box(0, -0.2, 0.9, 0.35, 0.1), union(*[circle(-0.75 + i * 0.5, 0.22, 0.28) for i in range(4)])))
    # particle sprites and indicator arrow
    wingL = np.minimum(np.hypot((X + 0.42) / 0.5, (Y - 0.25) / 0.42) - 1, np.hypot((X + 0.32) / 0.36, (Y + 0.38) / 0.3) - 1) * 0.4
    wingR = np.minimum(np.hypot((X - 0.42) / 0.5, (Y - 0.25) / 0.42) - 1, np.hypot((X - 0.32) / 0.36, (Y + 0.38) / 0.3) - 1) * 0.4
    icon('butterfly', union(wingL, wingR, box(0, 0, 0.05, 0.5, 0.05)))
    icon('petal', np.hypot(X / 0.45, (Y + 0.05) / 0.75) - 1 + np.maximum(0, Y - 0.5) * 0.6)
    icon('arrow', rounded(poly([(-0.55, -0.5), (0.55, -0.5), (0.0, 0.7)]), 0.05))
    print('icons written')


# ---------------------------------------------------------------- logo (Blender)
def logo():
    import bpy
    from mathutils import Vector
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    def mat(name, hexs, rough=0.5, sss=0.0):
        h = hexs.lstrip('#'); c = tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
        c = tuple(x ** 2.2 for x in c) + (1,)
        m = bpy.data.materials.new(name); m.use_nodes = True
        b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = c; b.inputs['Roughness'].default_value = rough
        if sss > 0:
            b.inputs['Subsurface Weight'].default_value = sss; b.inputs['Subsurface Radius'].default_value = (0.2, 0.1, 0.08)
        return m
    font = bpy.data.fonts.load(os.path.join(FONTS, 'Nunito-ExtraBold.ttf'))
    def text(body, y, size, col, offset=0.0, ext=0.06, bev=0.03, z=0.0, spacing=1.0):
        cu = bpy.data.curves.new(body + str(offset), 'FONT'); cu.body = body; cu.font = font; cu.size = size
        cu.align_x = 'CENTER'; cu.align_y = 'CENTER'; cu.offset = offset; cu.extrude = ext; cu.bevel_depth = bev; cu.bevel_resolution = 4
        cu.space_character = spacing
        o = bpy.data.objects.new(body, cu); sc.collection.objects.link(o); o.location = (0, y, z); o.data.materials.append(col)
        return o
    brown = mat('brown', '#6B3E24', 0.55); cream = mat('cream', '#FFF3DC', 0.45, 0.15); blue = mat('blue', '#A8DAEA', 0.45, 0.1)
    sea = mat('sea', '#4C9ED3', 0.35); foam = mat('foam', '#FFFFFF', 0.4); white = mat('white', '#FBF8F2', 0.5); red = mat('red', '#D9493E', 0.5)
    green = mat('green', '#6FA34E', 0.6); green2 = mat('green2', '#4E8A45', 0.6); orange = mat('orange', '#F09A3E', 0.5); grey = mat('grey', '#A9B1B8', 0.6)
    pink = mat('pink', '#F28AA2', 0.5); wood = mat('wood', '#9A6440', 0.6)
    # lettering: a fat brown outline behind cream / pale-blue clay letters
    text('Sidney', 0.62, 1.55, brown, ext=0.02, bev=0.085, z=-0.12, spacing=1.04)
    text('Harbour', -0.72, 1.45, brown, ext=0.02, bev=0.085, z=-0.12, spacing=1.04)
    text('Sidney', 0.62, 1.55, cream, ext=0.07, bev=0.04, z=0.06, spacing=1.04)
    text('Harbour', -0.72, 1.45, blue, ext=0.07, bev=0.04, z=0.06, spacing=1.04)
    # waves: a chunky blue ribbon with a white crest along the bottom
    import bmesh
    def ribbon(name, y0, y1, amp, freq, x0, x1, matl, depth, z):
        bm = bmesh.new(); steps = 120; top = []; bot = []
        for i in range(steps + 1):
            x = x0 + (x1 - x0) * i / steps
            top.append(bm.verts.new((x, y1 + amp * math.sin(x * freq), z))); bot.append(bm.verts.new((x, y0 + amp * 0.3 * math.sin(x * freq * 0.5 + 1), z)))
        for i in range(steps):
            bm.faces.new([bot[i], bot[i + 1], top[i + 1], top[i]])
        me = bpy.data.meshes.new(name); bm.to_mesh(me); o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
        sol = o.modifiers.new('s', 'SOLIDIFY'); sol.thickness = depth
        bev = o.modifiers.new('b', 'BEVEL'); bev.width = depth * 0.4; bev.segments = 3
        o.data.materials.append(matl); return o
    ribbon('wave_back', -1.72, -1.42, 0.07, 5.0, -2.9, 2.9, brown, 0.1, -0.12)
    ribbon('wave', -1.64, -1.44, 0.07, 5.0, -2.75, 2.75, sea, 0.12, 0.0)
    ribbon('crest', -1.47, -1.44, 0.07, 5.0, -2.6, 2.6, foam, 0.14, 0.02)
    # little sailboat bobbing on the waves (left)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-2.55, -1.32, 0.12)); hull = bpy.context.object; hull.scale = (0.5, 0.12, 0.12)
    m = hull.modifiers.new('b', 'BEVEL'); m.width = 0.05; m.segments = 3; hull.data.materials.append(white)
    for pts, matl in ((((-2.6, -1.25), (-2.6, -0.6), (-2.28, -1.25)), white), (((-2.66, -1.25), (-2.66, -0.75), (-2.88, -1.25)), white)):
        bm = bmesh.new(); vs = [bm.verts.new((x, y, 0.12)) for x, y in pts]; bm.faces.new(vs)
        me = bpy.data.meshes.new('sail'); bm.to_mesh(me); o = bpy.data.objects.new('sail', me); sc.collection.objects.link(o)
        o.modifiers.new('s', 'SOLIDIFY').thickness = 0.04; o.data.materials.append(matl)
    bpy.ops.mesh.primitive_cylinder_add(radius=0.02, depth=0.8, location=(-2.63, -0.9, 0.12)); bpy.context.object.data.materials.append(wood)
    # lighthouse beside 'Sidney' (right)
    lx, ly = 2.55, 0.25
    bpy.ops.mesh.primitive_cone_add(radius1=0.2, radius2=0.14, depth=0.9, location=(lx, ly, 0.1)); lh = bpy.context.object; lh.data.materials.append(white)
    for k, z in enumerate((-0.1, 0.2)):
        bpy.ops.mesh.primitive_cone_add(radius1=0.19 - k * 0.025, radius2=0.175 - k * 0.025, depth=0.13, location=(lx, ly + z, 0.1)); o = bpy.context.object
        o.rotation_euler = (math.radians(-90), 0, 0); o.data.materials.append(red)
    lh.rotation_euler = (math.radians(-90), 0, 0)
    bpy.ops.mesh.primitive_cylinder_add(radius=0.13, depth=0.16, location=(lx, ly + 0.53, 0.1)); o = bpy.context.object; o.rotation_euler = (math.radians(-90), 0, 0); o.data.materials.append(mat('glow', '#FFE59A', 0.3))
    bpy.ops.mesh.primitive_cone_add(radius1=0.17, radius2=0.0, depth=0.17, location=(lx, ly + 0.69, 0.1)); o = bpy.context.object; o.rotation_euler = (math.radians(-90), 0, 0); o.data.materials.append(red)
    # a gull perched on the 'S'
    gx, gy = -1.68, 1.2
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.16, location=(gx, gy, 0.12)); o = bpy.context.object; o.scale = (1.4, 0.85, 0.9); o.data.materials.append(white)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.1, location=(gx + 0.2, gy + 0.14, 0.12)); bpy.context.object.data.materials.append(white)
    bpy.ops.mesh.primitive_cone_add(radius1=0.035, radius2=0.0, depth=0.14, location=(gx + 0.34, gy + 0.13, 0.12)); o = bpy.context.object; o.rotation_euler = (0, math.radians(90), 0); o.data.materials.append(orange)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.12, location=(gx - 0.07, gy + 0.02, 0.2)); o = bpy.context.object; o.scale = (1.5, 0.55, 0.4); o.rotation_euler = (0, 0, math.radians(12)); o.data.materials.append(grey)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.018, location=(gx + 0.24, gy + 0.17, 0.21)); bpy.context.object.data.materials.append(brown)
    # leaves and flowers tucked around the left of the sign
    import random
    rng = random.Random(4)
    for k in range(9):
        a = math.radians(110 + k * 22); r = 0.25 + rng.random() * 0.15
        x, y = -2.85 + math.cos(a) * r * 0.6, 0.0 + math.sin(a) * r * 1.6
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.18, location=(x, y, 0.0)); o = bpy.context.object
        o.scale = (1.0, 0.5, 0.25); o.rotation_euler = (0, 0, a); o.data.materials.append(green if k % 2 else green2)
    for (x, y) in ((-2.75, 0.4), (-2.9, -0.35)):
        for k in range(5):
            a = k * math.tau / 5
            bpy.ops.mesh.primitive_uv_sphere_add(radius=0.07, location=(x + math.cos(a) * 0.08, y + math.sin(a) * 0.08, 0.14)); bpy.context.object.data.materials.append(pink)
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.05, location=(x, y, 0.18)); bpy.context.object.data.materials.append(mat('yellow', '#FFD45E'))
    for o in sc.objects:
        if o.type == 'MESH':
            for p in o.data.polygons: p.use_smooth = True
    # light, camera, render
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(35), math.radians(-25), math.radians(20)); sun.data.energy = 3.2; sun.data.angle = math.radians(20)
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (1, 0.97, 0.93, 1); world.node_tree.nodes['Background'].inputs[1].default_value = 0.9
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6.6; cam.location = (0, -0.08, 10); cam.rotation_euler = (0, 0, 0)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 48; sc.cycles.device = 'CPU'; sc.render.film_transparent = True
    sc.render.resolution_x = 1600; sc.render.resolution_y = 896; sc.view_settings.view_transform = 'Standard'
    sc.render.image_settings.color_mode = 'RGBA'
    os.makedirs(UI, exist_ok=True)
    sc.render.filepath = UI + 'logo.png'
    bpy.ops.render.render(write_still=True)
    print('logo written')


if __name__ == '__main__':
    if not WHAT or 'icons' in WHAT: icons()
    if not WHAT or 'logo' in WHAT: logo()
