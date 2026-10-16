import sys, bpy
import addon_utils
from io_scene_fbx import parse_fbx
def dump(path):
    root, ver = parse_fbx.parse(path)
    out=[]
    def walk(e, depth=0):
        name = e.id.decode() if isinstance(e.id,bytes) else e.id
        if name in ('GlobalSettings','Properties70','P','Model'):
            if name=='P':
                key = e.props[0].decode() if isinstance(e.props[0],bytes) else e.props[0]
                if any(k in key for k in ('Axis','Scale','Lcl','PreRotation','UnitScale')): out.append(('  '*depth)+str([p.decode() if isinstance(p,bytes) else p for p in e.props]))
        for c in e.elems: walk(c, depth+1)
    walk(root)
    print(path, ver); print('\n'.join(out[:40]))
for p in sys.argv[sys.argv.index('--')+1:]: dump(p)
