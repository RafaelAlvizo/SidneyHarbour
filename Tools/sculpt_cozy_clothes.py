"""Shape relaxed clothes on the original weighted mesh, without layered skin surfaces."""
import bpy, bmesh, math
from mathutils import Vector
from mathutils.kdtree import KDTree

def sculpt_clothes(body, rig, variant):
    # FBX duplicates vertices at UV seams. Weld before smoothing so seams do not
    # inflate into the little ridges visible in the first character preview.
    bm=bmesh.new();bm.from_mesh(body.data)
    bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.00003)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(body.data);bm.free();body.data.update()
    verts=body.data.vertices
    adjacency=[set() for _ in verts]
    for edge in body.data.edges:
        a,b=edge.vertices;adjacency[a].add(b);adjacency[b].add(a)
    original=[v.co.copy() for v in verts]
    weights=[[(g.group,g.weight) for g in v.groups] for v in verts]
    def bind(mesh_object):
        mesh_object.parent=body.parent
        mesh_object.matrix_parent_inverse=body.matrix_parent_inverse.copy()
        mesh_object.matrix_basis=body.matrix_basis.copy()
        for vg in body.vertex_groups:mesh_object.vertex_groups.new(name=vg.name)
        kd=KDTree(len(original))
        for i,p in enumerate(original):kd.insert(p,i)
        kd.balance()
        for v in mesh_object.data.vertices:
            near=kd.find_n(v.co,4);total=sum(1/max(.008,d)**2 for _,_,d in near);groups={}
            for _,i,d in near:
                factor=(1/max(.008,d)**2)/total
                for group,w in weights[i]:groups[group]=groups.get(group,0)+w*factor
            for group,w in groups.items():mesh_object.vertex_groups[group].add([v.index],w,'REPLACE')
        arm=mesh_object.modifiers.new('Resident rig','ARMATURE');arm.object=rig
    # Relax muscular anatomy into a soft sweatshirt and everyday trousers.
    for iteration in range(24):
        coords=[v.co.copy() for v in verts]
        for i,v in enumerate(verts):
            p=original[i]
            if .17<p.z<1.49 and abs(p.x)<.53 and adjacency[i]:
                boundary=min(1,(p.z-.17)/.10,(1.49-p.z)/.09,(.53-abs(p.x))/.10)
                average=sum((coords[j] for j in adjacency[i]),Vector())/len(adjacency[i])
                v.co=coords[i].lerp(average,.52*max(0,boundary))
    body.data.update()
    for i,v in enumerate(verts):
        p=original[i]
        if .16<p.z<1.50 and abs(p.x)<.54:
            fade=max(0,min(1,(p.z-.16)/.06,(1.50-p.z)/.08,(.54-abs(p.x))/.10))
            v.co+=v.normal*(.012 if p.z<1.005 else .022)*fade
            if 1.015<p.z<1.40 and abs(p.x)<.25:
                v.co.x*=1.08
                # A sweatshirt hangs across the waist rather than following abs.
                if v.co.y<0:v.co.y=min(v.co.y,-.105)
            if variant>=4 and .3<p.z<1.4 and abs(p.x)<.35:v.co.x*=1.075
    # Rounded shoes with a continuous toe box; weights transfer from the feet.
    for side in [-1,1]:
        indices=[i for i,p in enumerate(original) if p.z<.17 and p.x*side>0]
        points=[original[i] for i in indices]
        if not points:continue
        cx=(min(p.x for p in points)+max(p.x for p in points))/2
        ymin=min(p.y for p in points)-.015;ymax=max(p.y for p in points)+.012
        cy=(ymin+ymax)/2;length=(ymax-ymin)/2
        radius=(max(p.x for p in points)-min(p.x for p in points))/2+.012
        vs=[];faces=[];n=16
        for z,sx,sy in [(.012,.90,.98),(.045,1,1),(.115,.96,.98),(.18,.76,.69)]:
            for k in range(n):
                a=k*math.tau/n;vs.append((cx+math.cos(a)*radius*sx,cy+math.sin(a)*length*sy,z))
        for row in range(3):
            for k in range(n):faces.append((row*n+k,row*n+(k+1)%n,(row+1)*n+(k+1)%n,(row+1)*n+k))
        faces.extend([tuple(range(n-1,-1,-1)),tuple(range(3*n,4*n))])
        mesh=bpy.data.meshes.new('Everyday shoes');mesh.from_pydata(vs,[],faces);mesh.update()
        shoe=bpy.data.objects.new('Canvas shoe',mesh);bpy.context.collection.objects.link(shoe)
        shoe.data.materials.append(next(m for m in body.data.materials if m.name.startswith('ResidentShoes')))
        bind(shoe)
        for f in mesh.polygons:f.use_smooth=True
    # A continuous, deliberately cut sweatshirt surface replaces painted muscle
    # groups. Union the torso and sleeves before transferring native skin weights.
    vs=[];faces=[];n=24
    def loft(rings):
        start=len(vs)
        for center,u,v in rings:
            for k in range(n):
                a=k*math.tau/n;vs.append(Vector(center)+Vector(u)*math.cos(a)+Vector(v)*math.sin(a))
        for row in range(len(rings)-1):
            for k in range(n):faces.append((start+row*n+k,start+row*n+(k+1)%n,start+(row+1)*n+(k+1)%n,start+(row+1)*n+k))
        faces.extend([tuple(start+k for k in range(n-1,-1,-1)),tuple(start+(len(rings)-1)*n+k for k in range(n))])
    breadth=1.065 if variant>=4 else 1
    loft([((0,.035,z),(rx*breadth,0,0),(0,ry,0)) for z,rx,ry in [(.975,.185,.13),(1.025,.198,.139),(1.14,.194,.142),(1.28,.217,.147),(1.42,.225,.144),(1.465,.191,.112),(1.535,.067,.068)]])
    for side in [-1,1]:
        loft([((side*x,.055,1.418),(0,r,0),(0,0,r)) for x,r in [(.16,.113),(.25,.111),(.35,.095),(.45,.082),(.56,.069),(.57,.061)]])
    mesh=bpy.data.meshes.new('Coastal sweatshirt');mesh.from_pydata(vs,[],faces);mesh.update()
    shirt=bpy.data.objects.new('Coastal sweatshirt',mesh);bpy.context.collection.objects.link(shirt)
    bm=bmesh.new();bm.from_mesh(mesh);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(mesh);bm.free()
    bpy.context.view_layer.objects.active=shirt;shirt.select_set(True)
    remesh=shirt.modifiers.new('Tailored connected surface','REMESH');remesh.mode='VOXEL';remesh.voxel_size=.014;remesh.use_smooth_shade=True;bpy.ops.object.modifier_apply(modifier=remesh.name)
    smooth=shirt.modifiers.new('Relax fabric','SMOOTH');smooth.factor=.7;smooth.iterations=6;bpy.ops.object.modifier_apply(modifier=smooth.name)
    decimate=shirt.modifiers.new('Clothing budget','DECIMATE');decimate.ratio=.55;bpy.ops.object.modifier_apply(modifier=decimate.name)
    shirt.data.materials.append(next(m for m in body.data.materials if m.name.startswith('ResidentShirt')));bind(shirt)
    for face in shirt.data.polygons:face.use_smooth=True
    # Skin below the shoes cannot poke through the toe box.
    bm=bmesh.new();bm.from_mesh(body.data)
    shirt_slots={i for i,m in enumerate(body.data.materials) if m.name.startswith('ResidentShirt')}
    bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index in shirt_slots or all(v.co.z<.145 for v in f.verts)],context='FACES')
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(body.data);bm.free()
    for face in body.data.polygons:face.use_smooth=True
    if body.data.has_custom_normals:body.data.normals_split_custom_set([(0,0,0)]*len(body.data.loops))
