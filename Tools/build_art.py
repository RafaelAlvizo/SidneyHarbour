"""Authored, metre-scale harbor props. Run with Blender --background --python."""
import bpy, math, random, pathlib, json, shutil, sys
from mathutils import Vector
ROOT=pathlib.Path(__file__).resolve().parents[1]
OUT=ROOT/'Assets'/'Harbor'/'Resources'/'Models'
OUT.mkdir(parents=True,exist_ok=True)
SRC=ROOT/'ArtSource'; SRC.mkdir(exist_ok=True)
random.seed(481)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
M={}
colors={'Cream':(.8,.74,.59,1),'Sage':(.30,.39,.32,1),'Teal':(.075,.22,.23,1),'Wood':(.34,.20,.105,1),'Oak':(.52,.34,.17,1),'Roof':(.115,.15,.16,1),'Iron':(.065,.082,.083,1),'Brass':(.52,.34,.12,1),'Glass':(.13,.23,.25,1),'Linen':(.72,.67,.55,1),'Terracotta':(.5,.21,.13,1),'Leaf':(.16,.25,.09,1),'Petal':(.58,.40,.62,1),'Paper':(.86,.80,.64,1),'White':(.87,.85,.75,1),'Coral':(.55,.24,.17,1),'Stone':(.48,.46,.39,1)}
for n,c in colors.items():
    m=bpy.data.materials.new(n); m.diffuse_color=c; m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF'); bs.inputs['Base Color'].default_value=c
    bs.inputs['Roughness'].default_value=.67
    if n in ['Brass','Iron']: bs.inputs['Metallic'].default_value=.7
    M[n]=m
def coord(p): return (p[0],-p[2],p[1])
def cube(n,p,s,mat,bev=.02):
    bpy.ops.mesh.primitive_cube_add(size=1,location=coord(p)); o=bpy.context.object; o.name=n
    o.dimensions=(s[0],s[2],s[1]); bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    o.data.materials.append(M[mat])
    if bev:
        mod=o.modifiers.new('Worn edges','BEVEL'); mod.width=bev; mod.segments=2
        bpy.context.view_layer.objects.active=o; bpy.ops.object.modifier_apply(modifier=mod.name)
        o.modifiers.new('Weighted normals','WEIGHTED_NORMAL')
    return o
def cyl(n,p,r,d,mat,verts=16):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts,radius=r,depth=d,location=coord(p)); o=bpy.context.object; o.name=n; o.data.materials.append(M[mat])
    be=o.modifiers.new('Edge','BEVEL'); be.width=.012; be.segments=2; bpy.ops.object.modifier_apply(modifier=be.name)
    for f in o.data.polygons: f.use_smooth=True
    return o
def sphere(n,p,s,mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16,ring_count=8,location=coord(p)); o=bpy.context.object; o.name=n; o.scale=(s[0],s[2],s[1]); o.data.materials.append(M[mat])
    for f in o.data.polygons:f.use_smooth=True
    return o
def beam(n,a,b,r,mat):
    aa,bb=Vector(coord(a)),Vector(coord(b)); v=bb-aa
    o=cyl(n,(0,0,0),r,v.length,mat); o.location=(aa+bb)/2; o.rotation_euler=v.to_track_quat('Z','Y').to_euler(); return o
def start():
    bpy.ops.object.select_all(action='DESELECT')
    return set(bpy.data.objects)
all_models=[]
def finish(n,before):
    objs=[o for o in bpy.data.objects if o not in before and o.type=='MESH']
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]
    bpy.ops.object.convert(target='MESH'); bpy.ops.object.join(); o=bpy.context.object; o.name=n
    bpy.context.scene.cursor.location=(0,0,0); bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    # Smart UVs for architectural meshes. PBR repetition is adjusted by material.
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(island_margin=.015); bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.export_scene.fbx(filepath=str(OUT/(n+'.fbx')),use_selection=True,object_types={'MESH'},add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True)
    all_models.append(o); o.hide_set(True)
    print('AUTHORED',n,len(o.data.polygons),flush=True)

# Small objects contain all visible hardware, not just blockout shapes.
b=start()
cube('Table top',(0,.79,0),(1.75,.09,.82),'Oak')
for x in [-.72,.72]:
 for z in [-.29,.29]: cube('Tapered leg',(x,.38,z),(.065,.76,.065),'Wood',.012)
cube('Apron',(0,.66,0),(1.5,.14,.63),'Wood')
cube('Machine base',(.12,.885,.03),(.66,.055,.31),'Teal',.035)
cube('Machine pillar',(.34,1.08,.045),(.18,.39,.24),'Teal',.07)
cube('Machine head',(.06,1.27,.045),(.68,.20,.22),'Teal',.07)
cube('Needle head',(-.22,1.12,.045),(.13,.24,.17),'Teal',.04)
cyl('Needle',(-.23,.99,.06),.005,.17,'Iron',8)
cyl('Thread spool',(.19,1.43,.03),.038,.11,'Coral')
cyl('Spool bottom',(.19,1.377,.03),.046,.012,'Wood')
cyl('Spool top',(.19,1.487,.03),.046,.012,'Wood')
beam('Thread guide',(.19,1.48,.03),(-.20,1.36,.03),.0018,'Linen')
beam('Thread path',(-.20,1.36,.03),(-.23,.91,.06),.0018,'Linen')
cube('Needle plate',(-.23,.918,.06),(.20,.009,.17),'Iron',.01)
beam('Presser bar',(-.17,1.14,.02),(-.17,.932,.02),.009,'Brass')
cube('Presser foot',(-.20,.931,.02),(.072,.008,.029),'Iron',.002)
cube('Maker badge',(.08,1.275,-.07),(.17,.055,.006),'Brass',.005)
for x in [-.26,.27]:sphere('Body screw',(x,1.28,-.069),(.008,.008,.004),'Iron')
o=cyl('Stitch regulator',(.33,1.075,-.089),.046,.027,'Brass',24);o.rotation_euler[0]=math.pi/2
o=cyl('Handwheel',(.49,1.23,.045),.12,.075,'Iron'); o.rotation_euler[1]=math.pi/2
o=cyl('Wheel hub',(.534,1.23,.045),.041,.03,'Brass',24);o.rotation_euler[1]=math.pi/2
for i in range(8):
 a=i*math.pi/4;beam('Wheel spoke',(.532,1.23,.045),(.532,1.23+math.sin(a)*.094,.045+math.cos(a)*.094),.005,'Brass')
cube('Fabric',(-.39,.844,-.13),(.7,.014,.43),'Linen',.006)
for i in range(15):cube('Running stitch',(-.7+i*.04,.853,-.30),(.016,.002,.002),'Teal',0)
# Dressmaker scissors and a small ruler beside the machine.
for z in [-.18,-.10]:
 bpy.ops.mesh.primitive_torus_add(major_radius=.032,minor_radius=.007,major_segments=20,minor_segments=6,location=coord((.58,.844,z)));bpy.context.object.data.materials.append(M['Brass'])
beam('Scissor blade',(.55,.846,-.18),(.37,.846,-.105),.005,'Iron');beam('Scissor blade',(.55,.846,-.10),(.37,.846,-.175),.005,'Iron')
cube('Ruler',(.42,.845,-.31),(.54,.01,.05),'Wood',.001)
for i in range(24):cube('Ruler mark',(.16+i*.022,.852,-.319),(.002,.002,.022 if i%5==0 else .013),'Paper',0)
for x in [-.67,-.53,-.39]: cyl('Notions',(x,.92,.24),.028,.13,'Coral')
finish('sewing_desk',b)

b=start()
for x in [-.65,.65]: cube('Upright',(x,1.20,0),(.12,2.4,.12),'Wood')
cube('Back',(0,1.6,0),(1.55,1.26,.09),'Oak')
for x in [-.78,.78]:cube('Frame',(x,1.6,-.075),(.07,1.35,.1),'Teal')
for y in [.94,2.26]:cube('Frame',(0,y,-.075),(1.62,.07,.1),'Teal')
for x,y,a in [(-.41,1.83,.08),(.25,1.9,-.07),(-.28,1.32,-.04),(.43,1.36,.08)]:
 o=cube('Letter',(x,y,-.071),(.44,.39,.008),'Paper',0); o.rotation_euler[1]=a
 sphere('Pin',(x,y+.15,-.085),(.014,.014,.014),'Brass')
cube('Cap',(0,2.33,0),(1.86,.13,.45),'Teal')
finish('commission_board',b)

b=start()
for x in [-.42,.42]:
 for z in [-.2,.2]: cube('Leg',(x,.24,z),(.055,.48,.055),'Wood')
cube('Top',(0,.52,0),(1,.08,.57),'Oak',.03)
cube('Drawer',(0,.40,-.15),(.84,.18,.2),'Sage')
sphere('Pull',(0,.40,-.268),(.027,.023,.017),'Brass')
finish('side_table',b)

b=start()
cyl('Foot',(0,.03,0),.18,.055,'Brass',24); cyl('Stem',(0,.73,0),.025,1.4,'Brass')
bpy.ops.mesh.primitive_cone_add(vertices=32,radius1=.34,radius2=.18,depth=.39,location=coord((0,1.53,0)))
bpy.context.object.data.materials.append(M['Linen'])
cyl('Finial',(0,1.75,0),.025,.06,'Brass')
finish('floor_lamp',b)

b=start()
cube('Base',(0,.02,0),(1.9,.04,1.3),'Linen',.012)
for x in range(7):
 for z in range(5):cube('Patch',(-.81+x*.27,.046,-.5+z*.25),(.266,.009,.246),['Teal','Coral','Cream','Sage'][(x+z*2)%4],.002)
for z in [-.66,.66]:
 for x in range(30):cube('Fringe',(-.87+x*.06,.02,z),(.023,.012,.10),'Linen',0)
finish('patchwork_rug',b)

b=start()
cyl('Pot',(0,.19,0),.19,.36,'Terracotta',20)
cyl('Rim',(0,.355,0),.21,.055,'Terracotta',20)
cyl('Earth',(0,.372,0),.17,.015,'Wood',20)
for i in range(18):
 a=i*2.4; r=random.uniform(.07,.21); h=random.uniform(.55,.83)
 beam('Stem',(0,.37,0),(math.cos(a)*r,h,math.sin(a)*r),.008,'Leaf')
 sphere('Leaf',(math.cos(a)*r,h-.07,math.sin(a)*r),(.07,.12,.035),'Leaf')
 for j in range(4):sphere('Flower',(math.cos(a)*r+.02*math.cos(j*1.57),h,math.sin(a)*r+.02*math.sin(j*1.57)),(.035,.023,.035),'Petal')
finish('lavender_pot',b)

b=start()
cyl('Base',(0,.08,0),.18,.16,'Iron'); cyl('Post',(0,.48,0),.095,.75,'Iron')
cyl('Top',(0,.88,0),.14,.1,'Iron')
for y in [.3,.35,.4]:
 bpy.ops.mesh.primitive_torus_add(major_radius=.105,minor_radius=.018,major_segments=24,minor_segments=8,location=coord((0,y,0))); bpy.context.object.data.materials.append(M['Linen'])
finish('bollard',b)

b=start()
cyl('Foot',(0,.06,0),.23,.12,'Iron'); cyl('Pole',(0,1.7,0),.055,3.25,'Iron')
cube('Lantern base',(0,3.25,0),(.40,.075,.4),'Iron')
cube('Lantern glass',(0,3.49,0),(.29,.42,.29),'Paper')
for x in [-.17,.17]:
 for z in [-.17,.17]:beam('Cage',(x,3.26,z),(x*.75,3.74,z*.75),.014,'Iron')
bpy.ops.mesh.primitive_cone_add(vertices=4,radius1=.34,radius2=.045,depth=.24,location=coord((0,3.84,0)),rotation=(0,0,math.pi/4)); bpy.context.object.data.materials.append(M['Iron'])
finish('street_lamp',b)

b=start()
cube('Mailbox pole',(0,.6,0),(.1,1.2,.1),'Wood')
cube('Mailbox',(0,1.23,0),(.42,.38,.5),'Teal',.13)
cube('Slot',(0,1.3,-.255),(.25,.028,.012),'Iron',.003)
cube('Door',(0,1.18,-.25),(.31,.15,.016),'Teal')
sphere('Knob',(0,1.17,-.269),(.014,.014,.014),'Brass')
finish('mailbox',b)

b=start()
verts=[]; faces=[]
# A clinker hull with a pointed bow and open interior.
for y,w in [(-1.7,.08),(-1.3,.54),(-.5,.7),(.5,.68),(1.25,.47),(1.65,.22)]:
 for x,h in [(-w,.55),(-w*.68,.12),(w*.68,.12),(w,.55)]:verts.append(coord((x,h,y)))
for j in range(5):
 for k in range(3):faces.append((j*4+k,j*4+k+1,(j+1)*4+k+1,(j+1)*4+k))
mesh=bpy.data.meshes.new('Hull');mesh.from_pydata(verts,[],faces);mesh.update();o=bpy.data.objects.new('Hull',mesh);bpy.context.collection.objects.link(o);o.data.materials.append(M['Teal'])
sol=o.modifiers.new('Planking','SOLIDIFY');sol.thickness=.04
for z in [-.8,.0,.8]:cube('Seat',(0,.43,z),(1.05,.06,.22),'Oak')
beam('Mast',(0,.4,0),(0,3.0,0),.033,'Wood')
verts=[coord((.04,2.85,0)),coord((.04,.95,0)),coord((.04,1.02,1.3))]
mesh=bpy.data.meshes.new('Sail');mesh.from_pydata(verts,[],[(0,1,2),(2,1,0)]);o=bpy.data.objects.new('Sail',mesh);bpy.context.collection.objects.link(o);o.data.materials.append(M['Linen'])
finish('sailing_dinghy',b)

# Keep the original editable library outside Unity's asset import directory.
for i,o in enumerate(all_models):o.hide_set(False);o.location.x=i*3
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'SidneyHarbor_Props.blend'))
if '--original-only' in sys.argv:sys.exit(0)

# Convert purchased/downloaded geometry once; preserve scan UVs and texture names.
report=[]
for folder in (SRC/'PolyHaven').iterdir():
    gltf=folder/(folder.name+'.gltf')
    if not gltf.exists():continue
    if folder.name=='jacaranda_tree':continue # Tools/optimize_tree.py preserves whole foliage islands.
    bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.gltf(filepath=str(gltf))
    meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
    # Poly Haven includes high-resolution meshes and sometimes alternatives; cap each import.
    for o in meshes:
        bpy.context.view_layer.objects.active=o
        tris=sum(len(p.vertices)-2 for p in o.data.polygons)
        cap=18000 if 'tree' in folder.name else 14000
        if tris>cap:
            mod=o.modifiers.new('Game mesh','DECIMATE');mod.ratio=cap/tris
            bpy.ops.object.modifier_apply(modifier=mod.name)
        for m in o.data.materials:
            if m and m.use_nodes:
                for node in m.node_tree.nodes:
                    if node.type=='TEX_IMAGE' and node.image:
                        source=pathlib.Path(bpy.path.abspath(node.image.filepath))
                        if source.exists():
                            target=ROOT/'Assets'/'Harbor'/'ScanTextures'/source.name;target.parent.mkdir(exist_ok=True)
                            if not target.exists():shutil.copy2(source,target)
                            node.image.filepath=str(target)
        o.select_set(True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes:o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT/(folder.name+'.fbx')),use_selection=True,object_types={'MESH'},add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',bake_space_transform=True,path_mode='AUTO')
    report.append({'asset':folder.name,'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in meshes)})
    print('CONVERTED',report[-1],flush=True)
(ROOT/'Reports'/'mesh-budget.json').write_text(json.dumps(report,indent=2))
