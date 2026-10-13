import pathlib,json
r=pathlib.Path(__file__).resolve().parents[1];records=[]
for p in (r/'ArtSource/PolyHaven').glob('*/*.gltf'):
    d=json.loads(p.read_text())
    def image(entry):
        if not entry:return ''
        idx=d['textures'][entry['index']]['source'];return pathlib.PurePosixPath(d['images'][idx]['uri']).name
    for m in d['materials']:
        records.append({'name':m['name'],'diff':image(m.get('pbrMetallicRoughness',{}).get('baseColorTexture')),'normal':image(m.get('normalTexture')),'cutout':m.get('alphaMode','OPAQUE')!='OPAQUE'})
p=r/'Assets/Harbor/ScanMaterials.json';p.write_text(json.dumps({'materials':records},indent=2))
print(p)
