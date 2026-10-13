import bpy,pathlib,collections
from mathutils import Vector
root=pathlib.Path(r'D:\WORK\VIDEOGAMES\SidneyHarbor\SidneyHarbor')
bpy.ops.wm.read_factory_settings(use_empty=True)
folder=root/'ArtSource/City/Kenney/Models/FBX format';bpy.ops.import_scene.fbx(filepath=str(folder/'sedan.fbx'))
for o in bpy.context.scene.objects:
 if o.type!='MESH':continue
 uv=o.data.uv_layers.active;mat=o.data.materials[0];im=next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE' and n.image);im.filepath=str(folder/'Textures/colormap.png');im.reload();px=list(im.pixels);iw,ih=im.size;cs={}
 for f in o.data.polygons:
  u=sum((uv.data[i].uv for i in f.loop_indices),Vector((0,0)))/len(f.loop_indices);x=min(iw-1,max(0,int(u.x*iw)));y=min(ih-1,max(0,int(u.y*ih)));c=tuple(round(v,3) for v in px[(y*iw+x)*4:(y*iw+x)*4+3]);p=o.matrix_world@f.center
  cs.setdefault(c,[]).append(list(p))
 print('OBJECT',o.name,'COLOR_GROUPS',[(c,len(ps),[round(sum(p[j] for p in ps)/len(ps),3) for j in range(3)]) for c,ps in cs.items()])
