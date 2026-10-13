import pathlib,urllib.request,json
r=pathlib.Path(__file__).resolve().parents[1]
dest=r/'Assets/Harbor/ScanTextures'
def get(url):return urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'SidneyHarborDevelopment/1.0'}),timeout=90).read()
def walk(node):
    if isinstance(node,dict):
        if 'url' in node:
            url=node['url'];name=url.rsplit('/',1)[-1]
            if ('opacity' in name.lower() or 'alpha' in name.lower()) and '_1k.' in name and name.endswith('.png'):
                path=dest/name
                if not path.exists():path.write_bytes(get(url));print(name,flush=True)
        for v in node.values():walk(v)
for asset in ['jacaranda_tree','sofa_03','potted_plant_02']:
    data=json.loads(get('https://api.polyhaven.com/files/'+asset));walk(data)
