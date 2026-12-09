"""Preview sheets for the storybook nature & street props.

    python prev_nature.py -- <project root> [sheet ...]     sheets: trees shrubs street small scene
Writes PNGs to <root>/Reports/Sidney/art_preview/nature/."""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
import bpy
from mathutils import Vector
from cozylib import reset, hexc
from cozynature import preview_materials, tris
import make_nature as N
import make_street_props as S

ROOT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
OUTD = os.path.join(ROOT, 'Reports', 'Sidney', 'art_preview', 'nature')
os.makedirs(OUTD, exist_ok=True)
SHEETS = sys.argv[sys.argv.index('--') + 2:] if '--' in sys.argv else []


def bounds(objs):
    mn = Vector((1e9,) * 3); mx = -mn
    for o in objs:
        for oo in [o] + list(o.children_recursive):
            if oo.type != 'MESH':
                continue
            for c in oo.bound_box:
                v = oo.matrix_world @ Vector(c)
                mn = Vector(map(min, mn, v)); mx = Vector(map(max, mx, v))
    return mn, mx


def row(objs, gap=0.8, y=0.0):
    x = 0.0
    for o in objs:
        bpy.context.view_layer.update()
        mn, mx = bounds([o])
        o.location.x += x - mn.x
        o.location.y += y
        x += (mx.x - mn.x) + gap
    bpy.context.view_layer.update()


def ground(c, size, col=(0.47, 0.72, 0.33, 1)):
    bpy.ops.mesh.primitive_plane_add(size=1, location=(c.x, c.y, 0))
    g = bpy.context.object
    g.scale = (size, size, 1)
    m = bpy.data.materials.new('ground'); m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = col
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
    g.data.materials.append(m)
    return g


def shoot(path, objs, w=1800, h=800, view=(0.35, -1.0, 0.42), lens=50, dist=1.0, samples=48, sun=(50, 0, 35), target=None, gnd=True, fit=0.9, ortho=False):
    sc = bpy.context.scene
    preview_materials()
    leaf = bpy.data.materials.get('M_LeafSprays')
    if leaf:
        nodes = leaf.node_tree.nodes
        texture = nodes.new('ShaderNodeTexImage')
        texture.image = bpy.data.images.load(os.path.join(ROOT, 'Assets/Sidney/Textures/T_TreeSprays.png'), check_existing=True)
        shader = nodes.get('Principled BSDF')
        leaf.node_tree.links.new(texture.outputs['Color'], shader.inputs['Base Color'])
        leaf.node_tree.links.new(texture.outputs['Alpha'], shader.inputs['Alpha'])
    mn, mx = bounds(objs)
    ctr = (mn + mx) / 2 if target is None else Vector(target)
    size = (mx - mn).length
    if gnd:
        ground(ctr, size * 6 + 60)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'
    try:
        sc.cycles.use_denoising = True
    except Exception:
        pass
    sc.render.resolution_x = w; sc.render.resolution_y = h
    sc.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    bg = world.node_tree.nodes['Background']
    bg.inputs[0].default_value = (0.55, 0.75, 1.0, 1); bg.inputs[1].default_value = 0.9
    s = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sc.collection.objects.link(s)
    s.rotation_euler = tuple(math.radians(a) for a in sun); s.data.energy = 3.6; s.data.angle = math.radians(6)
    s.data.color = (1.0, 0.93, 0.82)
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); sc.collection.objects.link(cam); sc.camera = cam
    d = Vector(view).normalized()
    cam.data.lens = lens
    cam.location = ctr + d * size * fit * dist
    if ortho:
        cam.data.type = 'ORTHO'
        cam.data.ortho_scale = max(mx.x - mn.x, (mx.z - mn.z) * w / h) * 1.06
        cam.location = ctr + d * size * 2
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.clip_end = size * 30
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print('wrote', path)


def report(objs):
    for o in objs:
        print('  %-22s tris %5d' % (o.name, tris(o)))


def sheet_trees():
    reset()
    objs = []
    for sp, cnt in [('maple', 3), ('oak', 2), ('cherry', 3), ('arbutus', 2), ('plum', 2), ('autumn', 1), ('fir', 3)]:
        for i in range(cnt):
            objs.append(N.coastal_tree('tree_%s_%d' % (sp, i), sp, sum(map(ord, sp)) * 31 + i * 977, i))
    report(objs)
    row(objs, gap=0.4)
    shoot(os.path.join(OUTD, 'trees.png'), objs, w=2400, h=800, view=(0.0, -1.0, 0.22), ortho=True)


def sheet_trees_close():
    reset()
    objs = [N.coastal_tree('m', 'maple', sum(map(ord, 'maple')) * 31, 0), N.coastal_tree('c', 'cherry', sum(map(ord, 'cherry')) * 31, 0),
            N.coastal_tree('f', 'fir', sum(map(ord, 'fir')) * 31, 0)]
    row(objs, gap=0.6)
    shoot(os.path.join(OUTD, 'trees_close.png'), objs, w=1800, h=900, view=(0.0, -1.0, 0.3), ortho=True)


def sheet_shrubs():
    reset()
    objs = [N.shrub('shrub_%d' % i, 40 + i, flowers=(i != 1), tone=i) for i in range(3)]
    h = N.hedge('hedge'); h.scale.x = 4.0
    objs += [h, N.planter('planter'), N.planter_large('planter_large'), N.flowerbed_long('flowerbed_long'), N.flowerbed_round('flowerbed_round'),
             N.furn_vase_flowers('furn_vase_flowers')]
    report(objs)
    row(objs, gap=0.5)
    shoot(os.path.join(OUTD, 'shrubs_beds.png'), objs, w=2400, h=800, view=(0.0, -1.0, 0.45), ortho=True)


def sheet_small():
    reset()
    objs = [N.grass_tuft('grass_tuft_%d' % i, i) for i in range(3)] + [N.flower_clump('flower_clump_%d' % i, i) for i in range(3)]
    objs += [N.rock_round('rock_round_%d' % i, i) for i in range(2)] + [N.boulder('boulder_%d' % i, 90 + i) for i in range(2)]
    objs += [S.bollard()]
    report(objs)
    row(objs, gap=0.25)
    shoot(os.path.join(OUTD, 'small_props.png'), objs, w=2200, h=700, view=(0.0, -1.0, 0.4), ortho=True)


def sheet_street():
    reset()
    objs = [S.BUILD[k]() for k in ('bench', 'furn_garden_bench', 'sidney_lamp', 'sidney_lamp_basket', 'bin', 'a_board', 'mailbox_post', 'bollard', 'traffic_light')]
    report(objs)
    row(objs, gap=0.5)
    shoot(os.path.join(OUTD, 'street_props.png'), objs, w=2400, h=900, view=(0.15, -1.0, 0.3), ortho=True)


def sheet_benches_back():
    reset()
    objs = [S.BUILD[k]() for k in ('bench', 'furn_garden_bench')]
    row(objs, gap=0.6)
    shoot(os.path.join(OUTD, 'benches_from_plusY.png'), objs, w=1400, h=700, view=(0.3, 1.0, 0.45), lens=50, dist=1.1)


def sheet_scene():
    """A little street corner: lawn, path, trees, hedges, bench, lamp, flowers, tufts."""
    import random
    reset()
    rng = random.Random(4)
    objs = []

    def put(o, x, y, rz=0.0, sx=1.0):
        o.location = (x, y, 0); o.rotation_euler.z = rz; o.scale.x *= sx; objs.append(o); return o
    # path
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, -1.5, 0.01)); p = bpy.context.object; p.scale = (40, 3.2, 1)
    m = bpy.data.materials.new('path'); m.use_nodes = True; m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.82, 0.62, 0.5, 1); p.data.materials.append(m)
    put(N.coastal_tree('t1', 'maple', 1, 0), -9, 5)
    put(N.coastal_tree('t2', 'cherry', 2, 1), -2.5, 7)
    put(N.coastal_tree('t3', 'oak', 3, 0), 6, 8)
    put(N.coastal_tree('t4', 'fir', 4, 0), 13, 10)
    put(N.coastal_tree('t5', 'maple', 5, 2), 15, 4)
    put(N.coastal_tree('t6', 'autumn', 6, 0), -15, 9)
    put(N.hedge('h1'), -9.5, 1.2, 0, 8)
    put(N.hedge('h2'), 9.5, 1.2, 0, 8)
    put(S.bench(), 0.3, 1.0, math.pi)
    put(S.sidney_lamp_basket(), 3.4, 0.6)
    put(S.sidney_lamp_basket(), -4.2, 0.6)
    put(S.bin(), 1.9, 0.9)
    put(S.mailbox_post(), 6.0, 0.4)
    for i, x in enumerate((-6.0, -2.4, 2.6, 7.5)):
        put(S.bollard(), x, -3.4)
    put(N.shrub('s1', 40, True, 0), -1.4, 2.6)
    put(N.shrub('s2', 42, True, 2), 1.8, 2.8)
    put(N.planter('pl'), 5.0, 2.6)
    put(N.flowerbed_round('fr'), 9.5, 6.0)
    for i in range(26):
        k = i % 6
        o = N.grass_tuft('g%d' % i, k % 3) if k < 3 else N.flower_clump('f%d' % i, k % 3)
        put(o, rng.uniform(-13, 14), rng.uniform(2.0, 9), rng.uniform(0, 6))
    put(N.rock_round('r1', 0), -12, 1.0)
    for o in objs:
        o.location.z = 0
    bpy.context.view_layer.update()
    report([o for o in objs if o.name in ('t1', 't2', 'h1')])
    shoot(os.path.join(OUTD, 'scene.png'), objs, w=1900, h=1000, view=(0.25, -1.0, 0.42), lens=40, dist=0.62, target=(1.0, 3.0, 2.2), samples=64)


ALL = {'trees': sheet_trees, 'trees_close': sheet_trees_close, 'shrubs': sheet_shrubs, 'small': sheet_small, 'street': sheet_street,
       'benches': sheet_benches_back, 'scene': sheet_scene}
for k in (SHEETS or list(ALL)):
    ALL[k]()
