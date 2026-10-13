"""Download a small, auditable set of CC0 surface scans from Poly Haven."""
import concurrent.futures, json, pathlib, urllib.request
ROOT = pathlib.Path(__file__).resolve().parents[1]
DEST = ROOT / 'Assets' / 'Harbor' / 'Textures'
DEST.mkdir(parents=True, exist_ok=True)
def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent':'SidneyHarborDevelopment/1.0'}), timeout=120).read()
def fetch(asset):
    meta = json.loads(get('https://api.polyhaven.com/files/' + asset))
    entries=[]
    for channel in ['Diffuse','nor_gl','Rough']:
        if channel not in meta: continue
        variants=meta[channel]['1k']
        fmt='jpg' if 'jpg' in variants else 'png'
        entry=variants[fmt]
        path=DEST / (asset+'_'+channel+'.'+fmt)
        if not path.exists(): path.write_bytes(get(entry['url']))
        entries.append({'file':str(path.relative_to(ROOT)), 'url':entry['url']})
    print(asset, len(entries), flush=True)
    return {'asset':asset,'source':'https://polyhaven.com/a/'+asset,'license':'CC0-1.0','files':entries}
if __name__=='__main__':
    ids=['wood_floor_deck','white_plaster_02','cobblestone_floor_08','red_brick_03','denim_fabric']
    records=[]
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        jobs={pool.submit(fetch,a):a for a in ids}
        for job in concurrent.futures.as_completed(jobs):
            try: records.append(job.result())
            except Exception as exc: print('FAILED', jobs[job], repr(exc), flush=True)
    (ROOT/'Reports'/'asset-sources.json').write_text(json.dumps(records,indent=2))
