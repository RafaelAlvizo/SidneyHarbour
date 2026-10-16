from pathlib import Path
import os,json
ROOT=Path(__file__).resolve().parent.parent
os.environ['TEMP']=os.environ['TMP']=str(ROOT/'LocalToolData/Temp')
import bpy
out={}
for name in ['poppy','hazel','finn','cedar']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/Sidney/Expansion'/name/(name+'.fbx')))
    body=next(o for o in bpy.data.objects if o.type=='MESH');mesh=body.data
    points=[body.matrix_world@v.co for v in mesh.vertices]
    height=max(p.z for p in points)-min(p.z for p in points)
    adj=[[] for _ in points]
    for e in mesh.edges:
        a,b=e.vertices;adj[a].append(b);adj[b].append(a)
    seen=set();parts=[]
    for i in range(len(points)):
        if i in seen:continue
        stack=[i];seen.add(i);part=[]
        while stack:
            k=stack.pop();part.append(k)
            for j in adj[k]:
                if j not in seen:seen.add(j);stack.append(j)
        parts.append(part)
    parts.sort(key=len,reverse=True)
    rows=[{'index':i,'count':len(p),'bounds':[[round(min(points[v][a] for v in p)/height,4),round(max(points[v][a] for v in p)/height,4)] for a in range(3)]} for i,p in enumerate(parts)]
    out[name]=rows
    print(name,json.dumps(rows[:20]),flush=True)
(ROOT/'Reports/Sidney/MeshyExpansion/rig-islands.json').write_text(json.dumps(out,indent=2))
