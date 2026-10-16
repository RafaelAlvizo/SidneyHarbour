from pathlib import Path
import os,json
ROOT=Path(__file__).resolve().parent.parent
os.environ['TEMP']=os.environ['TMP']=str(ROOT/'LocalToolData/Temp')
import bpy
for name in ['poppy','finn','cedar']:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/Sidney/Expansion'/name/(name+'.fbx')))
    body=next(o for o in bpy.data.objects if o.type=='MESH')
    points=[body.matrix_world@v.co for v in body.data.vertices];height=max(v.z for v in points)
    crossed=[]
    for poly in body.data.polygons:
        v=[points[i]/height for i in poly.vertices]
        if min(p.x for p in v)<-.0001 and max(p.x for p in v)>.0001 and max(p.z for p in v)<.25:
            crossed.append({'face':poly.index,'points':[[round(c,4) for c in p] for p in v]})
    print(name,json.dumps(crossed),flush=True)
