"""Dress and export CC0 Quaternius rigs; keep editable Blender source."""
import bpy,bmesh,pathlib,shutil,json
from mathutils import Vector
ROOT=pathlib.Path(__file__).resolve().parents[1]
SRC=ROOT/'ArtSource/City/Quaternius'
OUT=ROOT/'Assets/Harbor/Resources/Characters';OUT.mkdir(parents=True,exist_ok=True)
TEX=ROOT/'Assets/Harbor/City/CharacterTextures';TEX.mkdir(parents=True,exist_ok=True)
base=next(SRC.rglob('Base Characters'))
for f in (base/'Textures').glob('*.png'):shutil.copy2(f,TEX/f.name)
for f in (base/'Textures/Normals Unity - Godot').glob('*.png'):shutil.copy2(f,TEX/f.name)
def mat(name,color):
 m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True;m.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value=(*color,1);return m
def clothing(body,name,lo,hi,arm,color,inflate):
 o=body.copy();o.data=body.data.copy();bpy.context.collection.objects.link(o);o.name=name
 bm=bmesh.new();bm.from_mesh(o.data)
 bad=[]
 for f in bm.faces:
  p=f.calc_center_median()
  if not(lo<=p.z<=hi and abs(p.x)<=arm):bad.append(f)
 bmesh.ops.delete(bm,geom=bad,context='FACES');bm.to_mesh(o.data);bm.free()
 for v in o.data.vertices:v.co+=v.normal*inflate
 o.data.materials.clear();o.data.materials.append(mat(name,color))
 for p in o.data.polygons:p.material_index=0;p.use_smooth=True
 sol=o.modifiers.new('Stitched hem thickness','SOLIDIFY');sol.thickness=.004
 bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=sol.name)
 return o
report=[]
for sex,hairname in [('Male','Hair_SimpleParted'),('Female','Hair_Buns')]:
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 for oldaction in list(bpy.data.actions):bpy.data.actions.remove(oldaction)
 bpy.ops.import_scene.fbx(filepath=str(base/'Unity'/('Superhero_'+sex+'_FullBody.fbx')))
 rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE');body=max((o for o in bpy.context.scene.objects if o.type=='MESH'),key=lambda o:len(o.data.vertices))
 for o in bpy.context.scene.objects:
  if o.type=='MESH':
   for m in o.data.materials:
    m.name='ResidentSkin' if 'Superhero' in m.name else ('ResidentEyes' if 'Eye' in m.name else 'ResidentHair')
 # Keep the original skinned topology and weights. Dress its surface directly,
 # with a small cloth allowance, rather than duplicating deforming skin layers.
 clothing_mats=[mat('ResidentShirt',(.24,.40,.39)),mat('ResidentTrousers',(.18,.23,.29)),mat('ResidentShoes',(.12,.10,.085))]
 slots=[]
 for m in clothing_mats:slots.append(len(body.data.materials));body.data.materials.append(m)
 for f in body.data.polygons:
  p=sum((body.data.vertices[i].co for i in f.vertices),Vector())/len(f.vertices)
  if p.z<.15:f.material_index=slots[2]
  elif p.z<1.005:f.material_index=slots[1]
  elif p.z<1.545 and abs(p.x)<.54:f.material_index=slots[0]
 for v in body.data.vertices:
  if .15<v.co.z<1.51 and abs(v.co.x)<.52:v.co+=v.normal*(.021 if v.co.z>1.005 else .014)
 before=set(bpy.context.scene.objects)
 hs=next(p for p in SRC.rglob(hairname+'.fbx') if 'Rigged to Head Bone' in str(p))
 bpy.ops.import_scene.fbx(filepath=str(hs))
 added=set(bpy.context.scene.objects)-before
 for o in added:
  if o.type=='MESH':
   bpy.context.view_layer.objects.active=o
   for mod in list(o.modifiers):
    if mod.type=='ARMATURE':bpy.ops.object.modifier_apply(modifier=mod.name)
   mw=o.matrix_world.copy();o.parent=rig;o.parent_type='BONE';o.parent_bone='Head';o.matrix_world=mw
   for m in o.data.materials:m.name='ResidentHair'
 for o in added:
  if o.type=='ARMATURE':bpy.data.objects.remove(o,do_unlink=True)
 # Bake the actual resident rig in Blender. Generic playback in Unity keeps
 # the mesh's bind pose intact and avoids a second retargeting pass.
 before=set(bpy.context.scene.objects)
 bpy.ops.import_scene.fbx(filepath=str(next(SRC.rglob('UAL1_Standard.fbx'))))
 added=set(bpy.context.scene.objects)-before
 source=next(o for o in added if o.type=='ARMATURE')
 source_actions=list(bpy.data.actions)
 wanted=['Idle_Loop','Walk_Loop','Jog_Fwd_Loop','Idle_Talking_Loop','Sitting_Idle_Loop','Sitting_Talking_Loop']
 actions={a.name.split('|')[-1]:a for a in source_actions}
 baked=[];rig.animation_data_create()
 for bone in rig.pose.bones:bone.rotation_mode='QUATERNION'
 height_ratio=rig.data.bones['pelvis'].head_local.z/source.data.bones['pelvis'].head_local.z
 for name in wanted:
  action=actions[name];source.animation_data.action=action;source.animation_data.action_slot=action.slots[0]
  result=bpy.data.actions.new(name);rig.animation_data.action=result;baked.append(result)
  lo,hi=map(int,action.frame_range)
  for frame in range(lo,hi+1):
   bpy.context.scene.frame_set(frame)
   for bone in rig.pose.bones:
    src=source.pose.bones.get(bone.name)
    if not src:continue
    loc,rot,sc=src.matrix_basis.decompose();bone.rotation_quaternion=rot
    bone.location=loc*height_ratio if bone.name in ['root','pelvis'] else Vector()
    bone.scale=(1,1,1)
    bone.keyframe_insert('rotation_quaternion',frame=frame);bone.keyframe_insert('location',frame=frame)
  result.use_fake_user=True;print('RESIDENT_CLIP',sex,name,flush=True)
 source.animation_data_clear()
 for obj in added:bpy.data.objects.remove(obj,do_unlink=True)
 for action in source_actions:bpy.data.actions.remove(action)
 rig.name='Armature';rig.animation_data.action=baked[0];bpy.context.scene.frame_set(1)
 bpy.ops.object.select_all(action='SELECT')
 bpy.ops.export_scene.fbx(filepath=str(OUT/('Resident'+sex+'.fbx')),use_selection=True,add_leaf_bones=False,bake_anim=True,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_simplify_factor=0,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',path_mode='STRIP',use_mesh_modifiers=True)
 bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/City'/('Resident'+sex+'.blend')))
 report.append({'model':sex,'vertices':sum(len(o.data.vertices) for o in bpy.context.scene.objects if o.type=='MESH')})
anim=ROOT/'Assets/Harbor/City/Animations';anim.mkdir(exist_ok=True)
# Run normalize_animations.py separately to produce the game animation rig.
(ROOT/'Reports/resident-mesh-budget.json').write_text(json.dumps(report,indent=2))
print('RESIDENTS_READY',flush=True)
