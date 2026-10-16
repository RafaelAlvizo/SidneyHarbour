"""Preserve the supplied Alex mesh, fit a humanoid rig and paint its semantic material regions."""
from pathlib import Path
import os
os.environ['OPENBLAS_NUM_THREADS']='1'
os.environ['OMP_NUM_THREADS']='2'
import bpy, math, sys, json
from mathutils import Vector

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / 'ArtSource/ImportedHero/main character 1 mesh.fbx'
REPORT = ROOT / 'Reports/Sidney/ImportedHero'
REPORT.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(SOURCE))
body = next(o for o in bpy.data.objects if o.type == 'MESH')
body.name = 'Alex_ImportedMesh'
mesh = body.data
original = [v.co.copy() for v in mesh.vertices]
SCALE = 1.45 / (max(v.z for v in original) - min(v.z for v in original))
BOTTOM = min(v.z for v in original)
for v in mesh.vertices:
    v.co = Vector((-v.co.x, -v.co.y, v.co.z - BOTTOM)) * SCALE
bpy.context.view_layer.objects.active = body
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
# Remove the source's faceted split normals and add sampling density for paint.
if mesh.has_custom_normals:
    bpy.ops.mesh.customdata_custom_splitnormals_clear()
if '--inspect' not in sys.argv:
    sub=body.modifiers.new('Paint sampling','SUBSURF'); sub.subdivision_type='SIMPLE'; sub.levels=1
    bpy.ops.object.modifier_apply(modifier=sub.name)
    mesh=body.data

adj = [[] for v in mesh.vertices]
for e in mesh.edges:
    a, b = e.vertices; adj[a].append(b); adj[b].append(a)
seen = set(); islands = []
for i in range(len(adj)):
    if i in seen: continue
    stack = [i]; seen.add(i); part = []
    while stack:
        k = stack.pop(); part.append(k)
        for j in adj[k]:
            if j not in seen: seen.add(j); stack.append(j)
    islands.append(part)
islands.sort(key=len, reverse=True)
island_of = {v: k for k, part in enumerate(islands) for v in part}
if '--inspect' not in sys.argv:
    for k,part in enumerate(islands):
        if k < 2: continue
        zs=[mesh.vertices[i].co.z for i in part]
        xs=[mesh.vertices[i].co.x for i in part]
        code=6 if min(zs)>.9 else 2 if min(zs)<.01 else 4 if min(abs(x) for x in xs)>.27 else 11 if max(zs)>.3 and min(zs)<.2 else 14 if max(zs)<.2 else 20
        for i in part: island_of[i]=code

def material(name, color):
    m = bpy.data.materials.new(name); m.diffuse_color = (*color, 1); m.use_nodes = True
    bsdf = m.node_tree.nodes.get('Principled BSDF'); bsdf.inputs['Base Color'].default_value = (*color, 1)
    bsdf.inputs['Roughness'].default_value = 0.65
    return m

def render(name, location, target):
    bpy.ops.object.camera_add(location=location)
    camera = bpy.context.object; camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type = 'ORTHO'; camera.data.ortho_scale = 1.70
    bpy.context.scene.camera = camera
    scene = bpy.context.scene; scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'; scene.cycles.samples = 16; scene.cycles.use_denoising = False
    scene.render.threads_mode = 'FIXED'; scene.render.threads = 2
    scene.render.resolution_x = 720; scene.render.resolution_y = 900; scene.render.resolution_percentage = 100
    if not scene.world: scene.world = bpy.data.worlds.new('Studio')
    scene.world.color = (0.5, 0.5, 0.5)
    scene.view_settings.view_transform = 'Standard'
    scene.render.image_settings.file_format = 'PNG'; scene.render.filepath = str(REPORT / (name + '.png'))
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera, do_unlink=True)

for loc, power, size in [((-2, 3, 4), 380, 4), ((2, 1, 2), 150, 3), ((0, -2, 3), 220, 3)]:
    bpy.ops.object.light_add(type='AREA', location=loc)
    light = bpy.context.object; light.data.energy = power; light.data.shape = 'DISK'; light.data.size = size
    light.rotation_euler = (Vector((0, 0, 0.7)) - light.location).to_track_quat('-Z', 'Y').to_euler()

if '--inspect' in sys.argv:
    rows = []
    for k, part in enumerate(islands):
        rows.append({'island': k, 'vertices': len(part), 'bounds': [[min(mesh.vertices[v].co[axis] for v in part), max(mesh.vertices[v].co[axis] for v in part)] for axis in range(3)]})
    (REPORT / 'source-inspection.json').write_text(json.dumps(rows, indent=2))
    print('INSPECTION', len(mesh.vertices), 'vertices', len(islands), 'islands', flush=True)
    mesh.materials.append(material('Source clay', (0.7, 0.67, 0.6)))
    for p in mesh.polygons: p.use_smooth = True
    render('source-front', (0, 4, 0.75), (0, 0, 0.75))
    render('source-side', (4, 0, 0.75), (0, 0, 0.75))
    sys.exit(0)

# Paint the supplied sculpt. Its parts are welded, so assign materials to faces
# instead of replacing the geometry with the game's procedural character.
palette = {
    'Skin': '#E2BDA4', 'Hair': '#573622', 'Cream': '#E9DAB6',
    'Olive': '#687547', 'Leather': '#705039', 'Sole': '#CDBB94',
    'Eye': '#342117', 'Highlight': '#FFF5DB', 'Mouth': '#985947'
}
def rgb(value):
    return tuple(((int(value[i:i+2],16)/255 + .055)/1.055)**2.4 for i in (1,3,5))
for key, value in palette.items(): mesh.materials.append(material('Alex_' + key, rgb(value)))
mat_id = {name:i for i,name in enumerate(palette)}
hair_parts = {6,7,8,9,10,13,16,17}
for p in mesh.polygons:
    p.use_smooth = True
    center = sum((mesh.vertices[i].co for i in p.vertices), Vector()) / len(p.vertices)
    x,y,z = center; ax=abs(x); part=island_of[p.vertices[0]]
    color='Cream'
    if part == 0:
        color='Skin'
        if z > 1.07 + .03*math.cos(x*14) or (y < -.025 and z > 1.01) or (ax > .274 and z > 1.09): color='Hair'
        if y > .18 and ax < .020 and .926 < z < .937: color='Mouth'
    elif part in hair_parts: color='Hair'
    elif part in {4,5}: color='Skin'
    elif part in {11,12}: color='Skin' if z > .206 else 'Cream'
    elif part in {2,3}: color='Sole' if z < .047 else 'Leather'
    elif part in {14,15,18,19}: color='Cream'
    elif part == 1:
        if z < .445: color='Leather'
        elif z < .494: color='Olive'
        if z > .79 or (z > .755 and y < -.045): color='Olive'
        if ax > .245 and z < .625: color='Olive'
        if ax < .114 and .505 < z < .59 and y > .127: color='Olive'
        # Raised shoulder strap and the satchel on the character's left hip.
        if y > .095 and abs(x - (z-.695)*1.22) < .024 and .50 < z < .79: color='Leather'
        if x < -.14 and y > .025 and .40 < z < .61: color='Leather'
    p.material_index=mat_id[color]

# A fitted humanoid skeleton in the mesh's original A pose.
bone_defs=[
 ('Hips',None,(0,0,.48),(0,0,.54)),
 ('Spine','Hips',(0,0,.54),(0,0,.63)),
 ('Chest','Spine',(0,0,.63),(0,0,.71)),
 ('UpperChest','Chest',(0,0,.71),(0,0,.78)),
 ('Neck','UpperChest',(0,0,.78),(0,0,.855)),
 ('Head','Neck',(0,0,.855),(0,0,1.27))]
for sign,side in [(-1,'Left'),(1,'Right')]:
    bone_defs += [
      (side+'Shoulder','UpperChest',(sign*.035,0,.755),(sign*.15,0,.755)),
      (side+'UpperArm',side+'Shoulder',(sign*.15,0,.755),(sign*.235,-.028,.655)),
      (side+'LowerArm',side+'UpperArm',(sign*.235,-.028,.655),(sign*.30,-.052,.565)),
      (side+'Hand',side+'LowerArm',(sign*.30,-.052,.565),(sign*.365,-.06,.48)),
      (side+'UpperLeg','Hips',(sign*.10,0,.48),(sign*.10,-.008,.29)),
      (side+'LowerLeg',side+'UpperLeg',(sign*.10,-.008,.29),(sign*.135,0,.115)),
      (side+'Foot',side+'LowerLeg',(sign*.135,0,.115),(sign*.14,.105,.055)),
      (side+'Toes',side+'Foot',(sign*.14,.105,.055),(sign*.14,.177,.045))]
bpy.ops.object.armature_add()
arm=bpy.context.object; arm.name='Alex'; bpy.ops.object.mode_set(mode='EDIT')
arm.data.edit_bones.remove(arm.data.edit_bones[0])
for name,parent,head,tail in bone_defs:
    b=arm.data.edit_bones.new(name); b.head=head; b.tail=tail
    if parent: b.parent=arm.data.edit_bones[parent]
    b.align_roll(Vector((0,1,0)))
bpy.ops.object.mode_set(mode='OBJECT')
groups={name:body.vertex_groups.new(name=name) for name,_,_,_ in bone_defs}
def blend(a,b,t): return {a:1-max(0,min(1,t)),b:max(0,min(1,t))}
def smooth(a,b,t):
    t=max(0,min(1,(t-a)/(b-a))); return t*t*(3-2*t)
def segment_distance(point,start,end):
    delta=end-start; return (point-(start+delta*max(0,min(1,(point-start).dot(delta)/delta.length_squared)))).length
all_weights=[]
for v in mesh.vertices:
    x,y,z=v.co; ax=abs(x); part=island_of[v.index]; side='Left' if x<0 else 'Right'
    if part==0 or part in hair_parts: weights={'Head':1}
    elif part in {4,5}: weights={side+'Hand':1}
    elif part in {2,3,14,15,18,19}: weights={side+'Foot':1}
    elif part in {11,12}:
        weights=blend(side+'LowerLeg',side+'UpperLeg',(z-.265)/.07)
    elif part==1 and z < .445:
        weights=blend(side+'UpperLeg','Hips',(z-.39)/.065)
    elif z < .58: weights=blend('Hips','Spine',(z-.49)/.09)
    elif z < .70: weights=blend('Spine','Chest',(z-.58)/.12)
    else: weights=blend('Chest','UpperChest',(z-.70)/.08)
    if part==1 and z>=.445:
        p=Vector((ax,z)); shoulder=Vector((.15,.755)); elbow=Vector((.235,.655)); wrist=Vector((.30,.565))
        upper=segment_distance(p,shoulder,elbow); lower=segment_distance(p,elbow,wrist)
        arm_distance=max(0,min(upper,lower)-.045)
        torso_distance=max(0,ax-.125)
        arm_weight=1/(1+math.exp(max(-50,min(50,(arm_distance-torso_distance)*80))))
        arm_weight*=smooth(.48,.58,z)
        if x<0: arm_weight*=1-smooth(.025,.075,y)*(1-smooth(.59,.66,z))*smooth(.13,.19,ax)
        arm_mix=blend(side+'UpperArm',side+'LowerArm',smooth(.69,.60,z))
        weights={k:w*(1-arm_weight) for k,w in weights.items()}
        for k,w in arm_mix.items(): weights[k]=weights.get(k,0)+w*arm_weight
    all_weights.append(weights)
# Blend across the connected clothing surface so welded seam triangles cannot
# jump abruptly from a torso bone to an arm bone.
for iteration in range(8):
    updated=list(all_weights)
    for i in islands[1]:
        ws={k:w*.5 for k,w in all_weights[i].items()}
        for neighbor in adj[i]:
            for k,w in all_weights[neighbor].items(): ws[k]=ws.get(k,0)+w*.5/len(adj[i])
        updated[i]=ws
    all_weights=updated
for i,weights in enumerate(all_weights):
    best=sorted(weights.items(),key=lambda item:item[1],reverse=True)[:4]; total=sum(w for _,w in best)
    for name,w in best:
        if w>0: groups[name].add([i],w/total,'REPLACE')
body.parent=arm
mod=body.modifiers.new('Alex humanoid skin','ARMATURE'); mod.object=arm

# Raise the fitted arms to an exact T pose and bake that as the bind pose. The
# original sculpt proportions and all disconnected details remain intact.
bpy.context.view_layer.objects.active=arm
for side,sign in [('Left',-1),('Right',1)]:
    for name in ['UpperArm','LowerArm','Hand']:
        pb=arm.pose.bones[side+name]
        bpy.context.view_layer.update()
        direction=pb.tail-pb.head
        rotation=direction.rotation_difference(Vector((sign,0,0)))
        mat=pb.matrix.copy(); loc=mat.translation.copy()
        mat=rotation.to_matrix().to_4x4() @ mat; mat.translation=loc
        pb.matrix=mat; bpy.context.view_layer.update()
bpy.context.view_layer.objects.active=body
bpy.ops.object.modifier_apply(modifier=mod.name)
bpy.context.view_layer.objects.active=arm
bpy.ops.object.mode_set(mode='POSE'); bpy.ops.pose.armature_apply(selected=False); bpy.ops.object.mode_set(mode='OBJECT')
mod=body.modifiers.new('Alex humanoid skin','ARMATURE'); mod.object=arm
mesh=body.data

# Compress the sculpted eyes into curved eyelid lines; use the runtime's shared
# blink channel so idle blinking also works in the selector and wardrobe.
# The face and fringe are welded in the source. Keep that sculpt stationary;
# the fitted eye inserts below form the lids without pulling hair onto the face.

# The source's eye bulges have no separate iris surfaces. Add small fitted eye
# inserts and catchlights, bound to the same head and blink channel.
eyes=[]
for sign in [-1,1]:
    hit,loc,normal,idx=body.ray_cast(Vector((sign*.123,.8,1.033)),Vector((0,-1,0)))
    front=loc.y if hit else .24
    for kind,center,size in [
        ('Eye',(sign*.123,front+.008,1.033),(.047,.018,.061)),
        ('Highlight',(sign*.123-.013,front+.025,1.055),(.011,.005,.014))]:
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24,ring_count=16,location=center)
        eye=bpy.context.object; eye.name='Alex_'+kind; eye.scale=size
        bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
        eye.data.materials.append(mesh.materials[mat_id[kind]])
        for p in eye.data.polygons: p.use_smooth=True
        eye.vertex_groups.new(name='Head').add(list(range(len(eye.data.vertices))),1,'REPLACE')
        eye.parent=arm; m=eye.modifiers.new('Head skin','ARMATURE'); m.object=arm
        eye.shape_key_add(name='Basis'); key=eye.shape_key_add(name='SidneyBlink'); key.value=0
        for v in eye.data.vertices: key.data[v.index].co.z=1.024+(v.co.z-1.033)*.055
        eyes.append(eye)

# FBX materials are also persisted as a tiny Unity palette manifest.
out=ROOT/'Assets/Sidney/Characters/Imported'; out.mkdir(parents=True,exist_ok=True)
(out/'alex-palette.json').write_text(json.dumps(palette,indent=2))
bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); arm.select_set(True)
for eye in eyes: eye.select_set(True)
bpy.context.view_layer.objects.active=arm
bpy.ops.export_scene.fbx(filepath=str(out/'hero_explorer.fbx'),use_selection=True,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',add_leaf_bones=False,object_types={'MESH','ARMATURE'},use_mesh_modifiers=False,use_armature_deform_only=True,bake_anim=False,path_mode='STRIP',primary_bone_axis='Y',secondary_bone_axis='X')
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/ImportedHero/Alex-rigged.blend'))
if '--skip-render' not in sys.argv:
    render('alex-painted-front',(0,4,.75),(0,0,.75))
    render('alex-painted-side',(4,0,.75),(0,0,.75))
print('EXPORTED Alex: original mesh, 22 humanoid bones, skin weights, 9 materials, SidneyBlink',flush=True)
