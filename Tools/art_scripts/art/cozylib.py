"""Shared helpers for the Sidney Harbour cozy art pipeline (Blender 5.x, bpy module).

Conventions (match the existing Unity import rules):
  * Blender native: Z up, metres, the "front" of a prop faces +Y.
  * Export: FBX, axis_forward=-Z, axis_up=Y, bake_space_transform (mesh data in Y-up).
  * Colour lives in the vertex colour layer "Col" (sRGB).  Alpha = ambient occlusion.
  * Material names map onto the shared Unity materials (sidney_materials.json).
"""
import bpy, bmesh, math, random, colorsys
from mathutils import Vector, Matrix


def hexc(h, a=1.0):
    h = h.lstrip('#')
    return (int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, a)


def shade(c, f, a=None):
    """Lighten (f>0) or darken (f<0) an sRGB colour."""
    r, g, b = c[:3]
    if f >= 0:
        r, g, b = r + (1 - r) * f, g + (1 - g) * f, b + (1 - b) * f
    else:
        r, g, b = r * (1 + f), g * (1 + f), b * (1 + f)
    return (r, g, b, c[3] if a is None and len(c) > 3 else (a if a is not None else 1))


def hue_shift(c, dh=0.0, ds=0.0, dv=0.0):
    h, s, v = colorsys.rgb_to_hsv(*c[:3])
    r, g, b = colorsys.hsv_to_rgb((h + dh) % 1, min(1, max(0, s + ds)), min(1, max(0, v + dv)))
    return (r, g, b, c[3] if len(c) > 3 else 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


class MB:
    """Mesh builder: accumulates faces with a material name, a vertex colour and UVs."""

    def __init__(self):
        self.bm = bmesh.new()
        self.col = self.bm.loops.layers.color.new('Col')
        self.uv = self.bm.loops.layers.uv.new('UVMap')
        self.mats = []

    def mi(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    # --------------------------------------------------------------- raw faces
    def face(self, pts, mat, color, uvs=None, smooth=False, out=None):
        vs = [self.bm.verts.new(Vector(p)) for p in pts]
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.normal_update()
        if out is not None and f.normal.dot(Vector(out)) < 0:
            f.normal_flip()
            if uvs:
                uvs = list(reversed(uvs))
        f.material_index = self.mi(mat)
        f.smooth = smooth
        n = f.normal if f.normal.length > 0 else Vector((0, 0, 1))
        for i, l in enumerate(f.loops):
            l[self.col] = color if len(color) == 4 else (*color, 1)
            l[self.uv].uv = uvs[i] if uvs else box_uv(l.vert.co, n)
        return f

    def quad(self, a, b, c, d, mat, color, uvs=None):
        return self.face([a, b, c, d], mat, color, uvs)

    # --------------------------------------------------------------- merge a temp bmesh
    def merge(self, tmp, mat, color, matrix=None, smooth=False, colfn=None, uvfn=None):
        """Copy all faces of a temp bmesh in.  colfn(world_co, normal) -> colour per loop."""
        if matrix is not None:
            bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        tmp.normal_update()
        vmap = {}
        for v in tmp.verts:
            vmap[v] = self.bm.verts.new(v.co)
        for f in tmp.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = self.mi(mat)
            nf.smooth = smooth
            for l, ol in zip(nf.loops, f.loops):
                c = colfn(ol.vert.co, ol.vert.normal if smooth else f.normal) if colfn else color
                l[self.col] = c if len(c) == 4 else (*c, 1)
                l[self.uv].uv = uvfn(ol.vert.co) if uvfn else box_uv(ol.vert.co, f.normal)
        tmp.free()

    # --------------------------------------------------------------- primitives
    def box(self, c, s, mat, color, bevel=0.0, segs=2, rot=0.0, smooth=None, colfn=None, faces=None):
        tmp = bmesh.new()
        bmesh.ops.create_cube(tmp, size=1.0)
        bmesh.ops.scale(tmp, vec=Vector(s), verts=tmp.verts)
        if faces is not None:   # remove faces not wanted, by normal direction keys
            keep = set(faces)
            dead = [f for f in tmp.faces if key_of(f.normal) not in keep]
            bmesh.ops.delete(tmp, geom=dead, context='FACES')
        if bevel > 0:
            bw = min(bevel, min(s) * 0.49)
            bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bw, segments=segs, profile=0.5, affect='EDGES', clamp_overlap=True)
        m = Matrix.Translation(Vector(c)) @ Matrix.Rotation(rot, 4, 'Z')
        self.merge(tmp, mat, color, m, smooth=(bevel > 0) if smooth is None else smooth, colfn=colfn)

    def cyl(self, c, r, h, mat, color, n=10, r2=None, caps=True, rot=None, smooth=True, colfn=None):
        tmp = bmesh.new()
        bmesh.ops.create_cone(tmp, cap_ends=caps, cap_tris=False, segments=n, radius1=r, radius2=r if r2 is None else r2, depth=h)
        m = Matrix.Translation(Vector(c) + Vector((0, 0, h / 2)))
        if rot is not None:
            m = Matrix.Translation(Vector(c)) @ rot @ Matrix.Translation((0, 0, h / 2))
        self.merge(tmp, mat, color, m, smooth=smooth, colfn=colfn)

    def sphere(self, c, r, mat, color, subdiv=2, scale=(1, 1, 1), smooth=True, colfn=None, jitter=0.0, rng=None):
        tmp = bmesh.new()
        bmesh.ops.create_icosphere(tmp, subdivisions=subdiv, radius=r)
        if jitter > 0:
            rng = rng or random
            for v in tmp.verts:
                v.co *= 1 + rng.uniform(-jitter, jitter)
        m = Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*scale, 1))
        self.merge(tmp, mat, color, m, smooth=smooth, colfn=colfn)

    def tube(self, pts, r, mat, color, n=6, smooth=True):
        """A simple tube following a polyline (branches, rails, chains)."""
        for a, b in zip(pts[:-1], pts[1:]):
            a, b = Vector(a), Vector(b)
            d = b - a
            if d.length < 1e-4:
                continue
            rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
            self.cyl(a, r, d.length, mat, color, n=n, caps=False, rot=rot, smooth=smooth)

    # --------------------------------------------------------------- finish
    def obj(self, name, parent=None):
        me = bpy.data.meshes.new(name)
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        for mname in self.mats:
            me.materials.append(material(mname))
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        if parent:
            o.parent = parent
        return o


def key_of(n):
    ax = max(range(3), key=lambda i: abs(n[i]))
    return ('+' if n[ax] > 0 else '-') + 'xyz'[ax]


def box_uv(co, n, scale=0.5):
    ax = max(range(3), key=lambda i: abs(n[i]))
    if ax == 0:
        return (co.y * scale, co.z * scale)
    if ax == 1:
        return (co.x * scale, co.z * scale)
    return (co.x * scale, co.y * scale)


_mats = {}


def material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    # preview colour from vertex colours, so Cycles previews look right
    nt = m.node_tree
    bsdf = nt.nodes.get('Principled BSDF')
    attr = nt.nodes.new('ShaderNodeVertexColor')
    attr.layer_name = 'Col'
    nt.links.new(attr.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 0.7
    if name in ('M_Window', 'M_ShopWindow', 'M_CarGlass', 'M_GlassClear'):
        bsdf.inputs['Roughness'].default_value = 0.1
    if name in ('M_Emissive', 'M_LampGlow', 'M_CarLight'):
        bsdf.inputs['Emission Strength'].default_value = 1.0
        nt.links.new(attr.outputs['Color'], bsdf.inputs['Emission Color'])
    return m


def export(objs, path):
    import os
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
        for c in o.children_recursive:
            c.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                             apply_scale_options='FBX_SCALE_UNITS', mesh_smooth_type='OFF', colors_type='SRGB',
                             add_leaf_bones=False, object_types={'MESH', 'EMPTY'}, use_mesh_modifiers=True,
                             path_mode='STRIP', embed_textures=False)


def clear_scene():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def ao_by_height(z0, z1, lo=0.72):
    """Alpha (AO) ramp: darker at z0, 1 at z1."""
    def f(z):
        t = max(0.0, min(1.0, (z - z0) / max(1e-4, z1 - z0)))
        return lo + (1 - lo) * t
    return f
