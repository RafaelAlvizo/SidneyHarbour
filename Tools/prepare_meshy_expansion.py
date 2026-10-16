"""Prepare the supplied Meshy meshes on D:, preserving UVs and original PBR maps.
Dense props are simplified, the T-pose people receive a fitted humanoid rig,
and paint masks isolate coloured car panels / boat hull from other details.
"""
from pathlib import Path
import os, math, json, shutil, sys
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT/'LocalToolData/Temp')
os.environ['OPENBLAS_NUM_THREADS'] = '1'
os.environ['OMP_NUM_THREADS'] = '2'
import bpy, numpy as np
from mathutils import Vector, Matrix
OUT = ROOT/'Assets/Sidney/Expansion'
REPORT = ROOT/'Reports/Sidney/MeshyExpansion'
OUT.mkdir(parents=True, exist_ok=True)
SPECS = [
    ('poppy', 'Coffee_Shop_Cutie', 1.48, 0),
    ('hazel', 'Grandma_Gardener', 1.42, 0),
    ('finn', 'Little_Angler', 1.30, 0),
    ('cedar', 'The_Kindly_Craftsman', 1.55, 0),
    ('buddy', 'Bandana_Buddy', .9, 22000),
    ('roadtrip', 'Cozy_Road_Trip', 3.5, 36000),
    ('harborboat', 'Harbor_Haven', 7.0, 44000),
    ('cottage', 'part-segmentation', 10.0, 68000),
]

def activate(obj):
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

def bounds(objects):
    points=[o.matrix_world @ Vector(c) for o in objects for c in o.bound_box]
    return (Vector([min(p[a] for p in points) for a in range(3)]), Vector([max(p[a] for p in points) for a in range(3)]))

# Arm joints of each T-pose export, in units of height, measured from the source renders and
# the vertex profile (Reports/Sidney/QualityPass/rig-notes.md): the shoulder joint sits just
# inside the armpit, the wrist at the sleeve cuff / start of the hand, the elbow between them.
# Quality pass (Oct 2026): the earlier rig derived these from fixed fractions of the fingertip
# reach (elbow .62, wrist .84) with the upper arm starting deep inside the chest (.115), so the
# arms bent mid-sleeve and mid-palm, and the sleeves were skinned half to the torso.
ARM_JOINTS={'poppy':(.135,.175,.215),'hazel':(.15,.22,.29),'finn':(.15,.24,.33),'cedar':(.16,.25,.335)}

def rig(body, name, height):
    # All four exports are already in a T pose. Proportions are in units of height.
    shoulder={'poppy':.54,'hazel':.535,'finn':.515,'cedar':.585}[name]
    head={'poppy':.63,'hazel':.61,'finn':.60,'cedar':.65}[name]
    pit,elbow,wrist=ARM_JOINTS[name]
    defs=[('Hips',None,(0,0,.30),(0,0,.36)),('Spine','Hips',(0,0,.36),(0,0,.45)),
          ('Chest','Spine',(0,0,.45),(0,0,shoulder-.025)),('UpperChest','Chest',(0,0,shoulder-.025),(0,0,shoulder)),
          ('Neck','UpperChest',(0,0,shoulder),(0,0,head)),('Head','Neck',(0,0,head),(0,0,.88))]
    arm_extent=max(abs(v.co.x) for v in body.data.vertices)/height
    for sign,side in [(-1,'Left'),(1,'Right')]:
        defs += [(side+'Shoulder','UpperChest',(sign*.035,0,shoulder),(sign*pit,0,shoulder)),
          (side+'UpperArm',side+'Shoulder',(sign*pit,0,shoulder),(sign*elbow,0,shoulder)),
          (side+'LowerArm',side+'UpperArm',(sign*elbow,0,shoulder),(sign*wrist,0,shoulder)),
          (side+'Hand',side+'LowerArm',(sign*wrist,0,shoulder),(sign*arm_extent,0,shoulder)),
          (side+'UpperLeg','Hips',(sign*.075,0,.30),(sign*.075,0,.17)),
          (side+'LowerLeg',side+'UpperLeg',(sign*.075,0,.17),(sign*.075,0,.055)),
          (side+'Foot',side+'LowerLeg',(sign*.075,0,.055),(sign*.075,.065,.025)),
          (side+'Toes',side+'Foot',(sign*.075,.065,.025),(sign*.075,.115,.025))]
    # 'Armature', not the character id: the model root already carries the id, and two
    # transforms with one name made an ambiguous humanoid skeleton description in Unity.
    bpy.ops.object.armature_add(); arm=bpy.context.object; arm.name='Armature'
    bpy.ops.object.mode_set(mode='EDIT'); arm.data.edit_bones.remove(arm.data.edit_bones[0])
    for bone,parent,start,end in defs:
        b=arm.data.edit_bones.new(bone); b.head=Vector(start)*height; b.tail=Vector(end)*height
        if parent: b.parent=arm.data.edit_bones[parent]
        b.align_roll(Vector((0,1,0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    groups={n:body.vertex_groups.new(name=n) for n,_,_,_ in defs}
    def blend(a,b,t):
        t=max(0,min(1,t)); return {a:1-t,b:t}
    # Meshy exports retain separate connected pieces for hair, face, hands,
    # clothes and shoes. Classify whole pieces before assigning joint weights:
    # the tips of hair overlap the sleeves in height, and aprons overlap legs.
    adj=[[] for _ in body.data.vertices]
    for edge in body.data.edges:
        a,b=edge.vertices;adj[a].append(b);adj[b].append(a)
    seen=set(); kinds={}
    for v in body.data.vertices:
        if v.index in seen:continue
        todo=[v.index];seen.add(v.index);part=[]
        while todo:
            i=todo.pop();part.append(i)
            for j in adj[i]:
                if j not in seen:seen.add(j);todo.append(j)
        coords=[body.data.vertices[i].co/height for i in part]
        lo=Vector([min(p[a] for p in coords) for a in range(3)])
        hi=Vector([max(p[a] for p in coords) for a in range(3)])
        if hi.z>.74 or lo.z>.64:kind='head'
        elif lo.z<.20 and hi.z<.45:kind='legs'
        elif lo.x>.19 or hi.x<-.19:kind='arm'
        else:kind='torso'
        for i in part:kinds[i]=kind
    # The inner cuffs slightly cross the centre plane in the source mesh.
    # Determine each lower leg from connectivity, not the sign of one vertex:
    # a +0.7 mm vertex on the left cuff must still follow the left leg.
    leg_side={};seen=set()
    eligible={v.index for v in body.data.vertices if kinds[v.index]=='legs' and v.co.z/height<.245}
    for first in eligible:
        if first in seen:continue
        todo=[first];seen.add(first);part=[]
        while todo:
            i=todo.pop();part.append(i)
            for j in adj[i]:
                if j in eligible and j not in seen:seen.add(j);todo.append(j)
        xs=[body.data.vertices[i].co.x/height for i in part]
        if min(xs)<-.03 and max(xs)>.03:
            raise RuntimeError(name+': lower legs need separate semantic regions')
        side='Left' if sum(xs)<0 else 'Right'
        for i in part:leg_side[i]=side
    def smooth(t):
        t=max(0,min(1,t));return t*t*(3-2*t)
    def mix(a,b,t):
        return {k:a.get(k,0)*(1-t)+b.get(k,0)*t for k in a.keys()|b.keys()}
    weights=[]
    for v in body.data.vertices:
        x,y,z=v.co/height;ax=abs(x);side=leg_side.get(v.index,'Left' if x<0 else 'Right');kind=kinds[v.index]
        if kind=='head':w={'Head':1}
        elif kind=='legs':
            if z<.09:w={side+'Foot':1}
            elif z<.245:w=blend(side+'LowerLeg',side+'UpperLeg',smooth((z-.135)/.065))
            else:w=blend(side+'UpperLeg','Hips',smooth((z-.27)/.09))
        else:
            # Torso chain. The neck only takes the middle of the collar, never the shoulder tops
            # (a head turn used to drag the shoulders along).
            if z<.43:w=blend('Hips','Spine',smooth((z-.33)/.10))
            elif z<shoulder-.03:w=blend('Spine','Chest',smooth((z-.43)/(shoulder-.03-.43)))
            else:w=blend('Chest','UpperChest',smooth((z-(shoulder-.03))/.05))
            w=mix(w,{'Neck':1},smooth((z-shoulder-.01)/.06)*(1-smooth((ax-.045)/.04)))
            # Shoulder tops follow the clavicle a little, so a lowered arm rounds the shoulder off.
            if z>shoulder-.02 and ax<pit:
                w=mix(w,{side+'Shoulder':1},.55*smooth((ax-.06)/max(.01,pit-.06)))
            # Skirts, dresses and aprons below the hips share the thighs' swing (they were rigid).
            if z<.31:
                s=smooth((x+.04)/.08)
                w=mix(w,{'LeftUpperLeg':1-s,'RightUpperLeg':s},.5*smooth((.31-z)/.12))
            # The arm: everything beyond the shoulder joint at arm height is arm, whether it is a
            # separate hand/forearm piece or the sleeve of the shirt. Flared hems below the armpit
            # stay with the body.
            arm_w=blend(side+'UpperArm',side+'LowerArm',smooth((ax-(elbow-.015))/.03))
            arm_w=mix(arm_w,{side+'Hand':1},smooth((ax-(wrist-.008))/.016))
            arm_t=1 if kind=='arm' else smooth((ax-(pit-.025))/.035)*smooth((z-(shoulder-.10))/.03)
            w=mix(w,arm_w,arm_t)
        weights.append(w)
    # Relax only the narrow armpit / shoulder seam of the shirt, without mixing separate hair/face
    # or apron/leg pieces, so no triangle there jumps from body to arm.
    for _ in range(2):
        new=list(weights)
        for v in body.data.vertices:
            x,y,z=v.co/height; i=v.index
            if kinds[i]!='torso' or not (pit-.045<abs(x)<pit+.03 and z>shoulder-.11) or not adj[i]: continue
            w={k:f*.6 for k,f in weights[i].items()}
            for j in adj[i]:
                for k,f in weights[j].items(): w[k]=w.get(k,0)+f*.4/len(adj[i])
            new[i]=w
        weights=new
    for i,w in enumerate(weights):
        top=sorted(w.items(),key=lambda p:p[1],reverse=True)[:4]; total=sum(v for _,v in top)
        for bone,value in top:
            if value>0: groups[bone].add([i],value/total,'REPLACE')
    body.parent=arm; mod=body.modifiers.new('Humanoid skin','ARMATURE');mod.object=arm
    return arm

def dog_rig(body):
    defs=[('Dog_Body',None,(0,0,.4),(0,.25,.45)),('Dog_Head','Dog_Body',(0,.27,.5),(0,.38,.73)),
          ('Dog_Tail','Dog_Body',(0,-.44,.5),(0,-.58,.77))]
    for side,x in [('L',-.19),('R',.19)]:
        for end,y in [('F',.34),('R',-.36)]:
            defs.append(('Dog_'+end+side,'Dog_Body',(x,y,.34),(x,y,.04)))
    bpy.ops.object.armature_add();arm=bpy.context.object;arm.name='BuddyRig'
    bpy.ops.object.mode_set(mode='EDIT');arm.data.edit_bones.remove(arm.data.edit_bones[0])
    for name,parent,start,end in defs:
        bone=arm.data.edit_bones.new(name);bone.head=start;bone.tail=end
        if parent:bone.parent=arm.data.edit_bones[parent]
        bone.align_roll(Vector((0,1,0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    groups={n:body.vertex_groups.new(name=n) for n,_,_,_ in defs}
    for v in body.data.vertices:
        x,y,z=v.co
        if y<-.40 and z>.48:weights={'Dog_Tail':1}
        elif z>.44 and y>.15:weights={'Dog_Head':1}
        elif z<.42:
            leg='Dog_'+('F' if y>0 else 'R')+('L' if x<0 else 'R')
            f=max(0,min(1,(.43-z)/.15));weights={leg:f,'Dog_Body':1-f}
        else:weights={'Dog_Body':1}
        for name,w in weights.items():
            if w>0:groups[name].add([v.index],w,'REPLACE')
    body.parent=arm;mod=body.modifiers.new('Buddy skin','ARMATURE');mod.object=arm
    return arm

def paint_mask(obj, name, height):
    mesh=obj.data
    if not mesh.uv_layers: return
    tex=bpy.data.images.load(str(OUT/name/(name+'_basecolor.png')),check_existing=True)
    pixels=np.asarray(tex.pixels[:],dtype=np.float32).reshape(tex.size[1],tex.size[0],4)
    color=mesh.color_attributes.new(name='PaintMask',type='FLOAT_COLOR',domain='CORNER')
    for p in mesh.polygons:
        for li in p.loop_indices:
            uv=mesh.uv_layers.active.data[li].uv
            r,g,b,_=pixels[min(tex.size[1]-1,int(uv.y*tex.size[1]))%tex.size[1],min(tex.size[0]-1,int(uv.x*tex.size[0]))%tex.size[0]]
            z=mesh.vertices[mesh.loops[li].vertex_index].co.z/height
            if name=='roadtrip': mask=float(g>r*1.13 and g>b*1.10 and .22<z<.71)
            else: mask=float(b>r*1.18 and g>r*1.10)
            color.data[li].color=(mask,mask,mask,1)

# Wheel axles of the 3.5 m long export (+Y forward in Blender): circle fits of the tread at four depths
# agree within 3 mm, and the tyre runs from |x| .58 to .84. (The earlier pivots at y 1.04/-1.02, z .335
# were 3-7 cm off the axle, so the wheels wobbled as they spun.)
AXLES={'F':(1.089,.3155),'R':(-.9375,.315)};WHEEL_X=.71

def wheels(obj):
    # The four whole wheels (tyre, both rims and hubcaps) are cut out of the full-resolution export, with their
    # original UVs, before decimation. Tyre and wheel arch are one welded surface, but each wheel is a solid of
    # revolution: its (|x|, r) profile is taken from the lower wedge, where nothing else is near the tyre, and
    # every face whose corners all lie on that profile belongs to the wheel. Arch, sill and floor never touch
    # the profile; a wider centroid cut on the decimated mesh dragged arch panels into the spinning wheel.
    mesh=obj.data;co=np.empty(len(mesh.vertices)*3,np.float32);mesh.vertices.foreach_get('co',co);co=co.reshape(-1,3)
    tris=np.empty(len(mesh.loops),np.int32);mesh.loops.foreach_get('vertex_index',tris)
    if len(mesh.loops)!=3*len(mesh.polygons): raise RuntimeError('Wheel separation expects a triangulated export')
    tris=tris.reshape(-1,3);on=np.zeros(len(co),bool);cell=.003
    normal=np.empty(len(mesh.polygons)*3,np.float32);mesh.polygons.foreach_get('normal',normal);normal=normal.reshape(-1,3)
    centre=co[tris].mean(1);flat=np.zeros(len(tris),bool)
    for sx in (-1,1):
        for cy,cz in AXLES.values():
            # .53: the axle rod and the tip of the inner hub dome stay with the body, so a steered wheel does not
            # swing a stub of axle about under the car.
            ax=co[:,0]*sx;r=np.hypot(co[:,1]-cy,co[:,2]-cz);angle=np.degrees(np.arctan2(co[:,2]-cz,co[:,1]-cy))
            # The tread is up to 1.5 cm out of round: measure its groove-bottom radius per 10 degrees and compare
            # every angle to the lower wedge (rims and hubs, below r .18, are round and are not corrected).
            band=(ax>.64)&(ax<.78)&(r>.27)&(r<.35);sector=((angle+180)//10).astype(int)%36
            groove=np.array([np.percentile(r[band&(sector==i)],10) for i in range(36)])
            groove=(np.roll(groove,1)+groove+np.roll(groove,-1))/3;at=np.arange(36)*10-175
            shift=np.interp(angle,np.r_[at-360,at,at+360],np.tile(groove,3))-np.median(groove[2:16])
            r=r-shift*np.clip((r-.18)/.07,0,1)
            near=(ax>.53)&(ax<.95)&(r<.40);ix=np.clip(((ax-.45)/cell).astype(int),0,199);ir=np.clip((r/cell).astype(int),0,149)
            profile=np.zeros((200,150),bool);free=near&(angle>-160)&(angle<-20);profile[ix[free],ir[free]]=True
            grown=profile.copy()
            for a in range(-2,3):
                for b in range(-2,3):grown|=np.roll(np.roll(profile,a,0),b,1)
            on|=near&grown[ix,ir]
            # The floor sheet runs at axle height beside the inner rim, inside the profile. Unlike the wheel, it is
            # not a surface of revolution: there its normal points around the axle instead of across it.
            dy=centre[:,1]-cy;dz=centre[:,2]-cz;rc=np.hypot(dy,dz)
            around=np.abs(normal[:,2]*dy-normal[:,1]*dz)/np.maximum(rc,1e-6)
            # (Tread blocks also have faces pointing around the axle, so the test stops below the tread.)
            inboard=centre[:,0]*sx;flat|=(inboard>.45)&((inboard<.575)|((inboard<.62)&(rc<.27)))&(rc>.04)&(rc<.40)&(around>.7)
    selected=on[tris].all(1)&~flat
    # Keep only the four wheel-sized pieces: stray slivers of hub or arch that touch a profile stay with the body.
    label=np.arange(len(co));pairs=np.r_[tris[selected][:,[0,1]],tris[selected][:,[1,2]]]
    while True:
        low=np.minimum(label[pairs[:,0]],label[pairs[:,1]]);new=label.copy()
        np.minimum.at(new,pairs[:,0],low);np.minimum.at(new,pairs[:,1],low);new=new[new]
        if np.array_equal(new,label):break
        label=new
    piece=np.where(selected,label[tris[:,0]],-1);ids,counts=np.unique(piece[selected],return_counts=True)
    biggest=ids[np.argsort(-counts)[:4]];selected&=np.isin(piece,biggest)
    if sorted(counts)[-4]<20000: raise RuntimeError('Wheel separation found fewer than four wheels')
    # Vertex and edge selection must follow the faces exactly, or the separated wheels take loose body vertices.
    vsel=np.zeros(len(co),bool);vsel[tris[selected].ravel()]=True
    edges=np.empty(len(mesh.edges)*2,np.int32);mesh.edges.foreach_get('vertices',edges);edges=edges.reshape(-1,2)
    activate(obj);bpy.context.tool_settings.mesh_select_mode=(False,False,True)
    mesh.vertices.foreach_set('select',vsel);mesh.edges.foreach_set('select',vsel[edges].all(1));mesh.polygons.foreach_set('select',selected)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.separate(type='SELECTED');bpy.ops.object.mode_set(mode='OBJECT')
    cut=[o for o in bpy.context.selected_objects if o!=obj]
    if len(cut)!=1: raise RuntimeError('Wheel separation failed')
    activate(cut[0]);bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.separate(type='LOOSE');bpy.ops.object.mode_set(mode='OBJECT')
    parts=[]
    for o in list(bpy.context.selected_objects):
        if len(o.data.polygons)>1000:parts.append(o)
        else:bpy.data.objects.remove(o,do_unlink=True)  # a stray edge between two wheel vertices
    if len(parts)!=4: raise RuntimeError('Wheel separation gave %d pieces'%len(parts))
    for wheel in parts:
        c=sum((v.co for v in wheel.data.vertices),Vector())/len(wheel.data.vertices)
        side='L' if c.x<0 else 'R';end='F' if c.y>0 else 'R'
        wheel.name='Wheel_'+end+side
        pivot=Vector(((-1 if side=='L' else 1)*WHEEL_X,*AXLES[end]))
        for v in wheel.data.vertices: v.co-=pivot
        wheel.location=pivot
    return sorted(parts,key=lambda o:o.name)

def render(name, meshes, suffix='-prepared', view=None):
    lo,hi=bounds(meshes);center=(lo+hi)/2;size=max(hi-lo)
    scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=12;scene.cycles.use_denoising=False
    scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=720;scene.render.resolution_y=720;scene.render.resolution_percentage=100
    scene.world=bpy.data.worlds.new('Studio');scene.world.color=(.5,.5,.5)
    scene.view_settings.view_transform='AgX'
    bpy.ops.object.camera_add(location=center+Vector(view or ((2,4,1.7) if name in ['roadtrip','harborboat','cottage','buddy'] else (0,4,.2)))*size)
    camera=bpy.context.object;camera.rotation_euler=(center-camera.location).to_track_quat('-Z','Y').to_euler()
    camera.data.type='ORTHO';camera.data.ortho_scale=size*1.3;scene.camera=camera
    for offset,power in [((-3,4,5),450),((3,2,3),180),((0,-3,4),260)]:
        bpy.ops.object.light_add(type='AREA',location=center+Vector(offset)*size)
        light=bpy.context.object;light.data.energy=power*size*size;light.data.size=size*3
        light.rotation_euler=(center-light.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(REPORT/(name+suffix+'.png'));bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera,do_unlink=True)

reports=[]
for name,match,size,budget in SPECS:
    if len(sys.argv)>1 and name not in sys.argv[1:]: continue
    print('PREPARE',name,flush=True)
    source=next((ROOT/'ArtSource/MeshyExpansion').rglob('*'+match+'*.fbx'))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.temporary_directory=str(ROOT/'LocalToolData/Temp')
    bpy.ops.import_scene.fbx(filepath=str(source))
    meshes=[o for o in bpy.data.objects if o.type=='MESH']
    initial=sum(len(o.data.polygons) for o in meshes)
    for o in meshes:
        activate(o);bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
        o.rotation_euler.z= -math.pi/2 if name in ['roadtrip','harborboat'] else math.pi
        bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    lo,hi=bounds(meshes)
    scale=size/(hi.y-lo.y if name in ['roadtrip','harborboat','cottage'] else hi.z-lo.z)
    origin=Vector(((lo.x+hi.x)/2,(lo.y+hi.y)/2,lo.z))
    for o in meshes:
        for v in o.data.vertices: v.co=(v.co-origin)*scale
    # The wheels are cut at source resolution, then body and wheels are decimated by the same ratio.
    if name=='roadtrip':meshes+=wheels(meshes[0])
    for o in meshes:
        if budget:
            activate(o);mod=o.modifiers.new('Game mesh','DECIMATE');mod.ratio=min(1,budget/initial)
            mod.use_collapse_triangulate=True;bpy.ops.object.modifier_apply(modifier=mod.name)
        for p in o.data.polygons:p.use_smooth=True
    out=OUT/name;out.mkdir(parents=True,exist_ok=True)
    if name!='cottage':
        for kind,suffix in [('basecolor',''),('normal','_normal'),('roughness','_roughness'),('metallic','_metallic')]:
            shutil.copy2(source.with_name(source.stem+suffix+'.png'),out/(name+'_'+kind+'.png'))
        metal=bpy.data.images.load(str(out/(name+'_metallic.png')));rough=bpy.data.images.load(str(out/(name+'_roughness.png')))
        metal.colorspace_settings.name=rough.colorspace_settings.name='Non-Color'
        pixels=np.asarray(metal.pixels[:],dtype=np.float32).reshape(-1,4);pixels[:,3]=1-np.asarray(rough.pixels[:],dtype=np.float32).reshape(-1,4)[:,0]
        packed=bpy.data.images.new('Metallic smoothness',*metal.size,alpha=True);packed.colorspace_settings.name='Non-Color'
        packed.pixels.foreach_set(pixels.ravel());packed.filepath_raw=str(out/(name+'_metallic_smoothness.png'));packed.file_format='PNG';packed.save()
        for o in meshes:
            if not o.name.startswith('Wheel_'):o.name=name+'_OriginalMesh'
            o.data.materials[0].name=name+'_Original'
            if name in ['roadtrip','harborboat']:paint_mask(o,name,(hi.z-lo.z)*scale)
    else:
        palette=[('plaster',(.84,.72,.53)),('roof',(.14,.30,.31)),('wood',(.32,.16,.07)),('stone',(.44,.47,.42)),('garden',(.24,.43,.16)),('flowers',(.70,.30,.33))]
        mats=[]
        for label,col in palette:
            m=bpy.data.materials.new('cottage_'+label);m.diffuse_color=(*col,1);m.use_nodes=True
            m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(*col,1);mats.append(m)
        height=(hi.z-lo.z)*scale
        # Semantic segments: canopy, extension, planter, chimney, dormer, garden,
        # stepping stone, post, table, door, planter, balcony, pot, wall, roof,
        # shrub, path, exterior walls, porch and landscaped base.
        part_materials=[2,0,4,0,1,4,3,2,2,2,3,0,4,3,1,4,3,0,2,4]
        for o in meshes:
            for m in mats:o.data.materials.append(m)
            part=int(o.name.replace('model_part',''))
            for p in o.data.polygons:
                p.material_index=part_materials[part]
    arm=None
    if not budget:arm=rig(meshes[0],name,size)
    if name=='buddy':arm=dog_rig(meshes[0])
    if name=='harborboat':
        # Waterline, not the lowest point of the keel, is the scene origin.
        for o in meshes:
            for v in o.data.vertices:v.co.z-=.65
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes:o.select_set(True)
    if arm:arm.select_set(True)
    bpy.context.view_layer.objects.active=arm or meshes[0]
    bpy.ops.export_scene.fbx(filepath=str(out/(name+'.fbx')),use_selection=True,axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_UNITS',mesh_smooth_type='OFF',add_leaf_bones=False,object_types={'MESH','ARMATURE'},use_mesh_modifiers=False,use_armature_deform_only=True,bake_anim=False,path_mode='STRIP',primary_bone_axis='Y',secondary_bone_axis='X')
    row={'id':name,'source':str(source.relative_to(ROOT)),'source_triangles':initial,'game_triangles':sum(len(o.data.polygons) for o in meshes),'bones':len(arm.data.bones) if arm else 0,'meshes':[o.name for o in meshes],'temporary_colors':name=='cottage'}
    reports.append(row);(REPORT/(name+'-manifest.json')).write_text(json.dumps(row,indent=2))
    if not budget:
        # Review deformations in a relaxed pose, after exporting the T-pose bind.
        for side,sign in [('Left',-1),('Right',1)]:
            bone=arm.pose.bones[side+'UpperArm'];matrix=bone.matrix.copy()
            direction=(matrix.to_3x3()@Vector((0,1,0))).normalized()
            turn=direction.rotation_difference(Vector((sign*.18,0,-1)).normalized())
            location=matrix.translation.copy();matrix=turn.to_matrix().to_4x4()@matrix;matrix.translation=location;bone.matrix=matrix
            bone=arm.pose.bones[side+'UpperLeg'];matrix=bone.matrix.copy()
            direction=(matrix.to_3x3()@Vector((0,1,0))).normalized()
            turn=direction.rotation_difference(Vector((sign*.22,0,-1)).normalized())
            location=matrix.translation.copy();matrix=turn.to_matrix().to_4x4()@matrix;matrix.translation=location;bone.matrix=matrix
            # a relaxed elbow, as in the idle: the forearm swings 25 degrees forward
            bpy.context.view_layer.update()
            bone=arm.pose.bones[side+'LowerArm'];matrix=bone.matrix.copy()
            location=matrix.translation.copy();matrix=Matrix.Rotation(math.radians(25),4,Vector((1,0,0)))@matrix;matrix.translation=location;bone.matrix=matrix
        bpy.context.view_layer.update()
    render(name,meshes)
    if not budget: render(name,meshes,'-prepared-side',(2.6,3.2,.35))
    print('READY',json.dumps(row),flush=True)
