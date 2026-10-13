import bpy,math,pathlib
from mathutils import noise,Vector
root=pathlib.Path(__file__).resolve().parents[1]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
verts=[];faces=[];nx,nz=90,45
for j in range(nz+1):
 for i in range(nx+1):
  x=(i/nx-.5)*370;z=(j/nz-.5)*175
  edge=max(0,1-(x/193)**2-(z/90)**2)
  n=noise.fractal(Vector((x*.018,z*.018,5.4)),1,2,4)
  h=-7+edge*(33+19*n+8*math.sin(x*.025))
  verts.append((x,-z,h))
for j in range(nz):
 for i in range(nx):
  a=j*(nx+1)+i;faces.append((a,a+nx+1,a+nx+2,a+1))
mesh=bpy.data.meshes.new('Eroded sandstone shore');mesh.from_pydata(verts,[],faces);mesh.update()
o=bpy.data.objects.new('Harbor headland',mesh);bpy.context.collection.objects.link(o)
for name in ['CityGrass','CitySandstone']:
 m=bpy.data.materials.new(name);m.diffuse_color=(.22,.29,.13,1) if name=='CityGrass' else (.37,.35,.26,1);mesh.materials.append(m)
for p in mesh.polygons:p.use_smooth=True;p.material_index=1 if p.center.z<3 or abs(p.normal.z)<.85 else 0
bpy.context.view_layer.objects.active=o;o.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(root/'Assets/Harbor/Resources/City/harbor_headland.fbx'),use_selection=True,object_types={'MESH'},bake_anim=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True)
bpy.ops.wm.save_as_mainfile(filepath=str(root/'ArtSource/City/Harbor_Headland.blend'))
