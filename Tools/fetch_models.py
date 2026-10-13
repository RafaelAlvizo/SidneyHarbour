import concurrent.futures,json,pathlib,urllib.request
ROOT=pathlib.Path(__file__).resolve().parents[1]
def get(url):
    return urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'SidneyHarborDevelopment/1.0'}),timeout=120).read()
def fetch(asset):
    meta=json.loads(get('https://api.polyhaven.com/files/'+asset))
    entry=meta['gltf']['1k']['gltf']
    dest=ROOT/'ArtSource'/'PolyHaven'/asset
    dest.mkdir(parents=True,exist_ok=True)
    for path, info in [(asset+'.gltf',entry),*entry.get('include',{}).items()]:
        f=dest/path
        f.parent.mkdir(parents=True,exist_ok=True)
        if not f.exists(): f.write_bytes(get(info['url']))
    print('Downloaded',asset,flush=True)
    return {'asset':asset,'source':'https://polyhaven.com/a/'+asset,'license':'CC0-1.0','download':entry['url']}
if __name__=='__main__':
    records=[]
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as p:
        futures={p.submit(fetch,a):a for a in ['sofa_03','potted_plant_02','jacaranda_tree','painted_wooden_bench','mid_century_lounge_chair']}
        for f in concurrent.futures.as_completed(futures):
            try: records.append(f.result())
            except Exception as e: print('FAILED',futures[f],repr(e),flush=True)
    (ROOT/'Reports'/'model-sources.json').write_text(json.dumps(records,indent=2))
