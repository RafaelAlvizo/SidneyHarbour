"""Fetch public CC0 assets from their original publisher; retain URLs and source files."""
import pathlib,json,urllib.request,concurrent.futures
ROOT=pathlib.Path(__file__).resolve().parents[1]
HEADERS={'User-Agent':'SidneyHarborDevelopment/2.0'}
def get(url):return urllib.request.urlopen(urllib.request.Request(url,headers=HEADERS),timeout=180).read()
def download(url,path):
 path.parent.mkdir(parents=True,exist_ok=True)
 if not path.exists():path.write_bytes(get(url))
def model(asset):
 meta=json.loads(get('https://api.polyhaven.com/files/'+asset));entry=meta['gltf']['1k']['gltf'];dest=ROOT/'ArtSource/City/PolyHaven'/asset
 for name,info in [(asset+'.gltf',entry),*entry.get('include',{}).items()]:download(info['url'],dest/name)
 # Opacity is separately available when the glTF's diffuse JPG has no alpha.
 for channel,variants in meta.items():
  if ('alpha' in channel.lower() or 'opacity' in channel.lower()) and '1k' in variants:
   fmt='png' if 'png' in variants['1k'] else next(iter(variants['1k']));download(variants['1k'][fmt]['url'],dest/'textures'/(channel+'_1k.'+fmt))
 print('MODEL',asset,flush=True);return {'id':asset,'type':'model','source':'https://polyhaven.com/a/'+asset,'license':'CC0-1.0','download':entry['url']}
def texture(asset):
 meta=json.loads(get('https://api.polyhaven.com/files/'+asset));files=[]
 for channel in ['Diffuse','nor_gl','Rough']:
  v=meta[channel]['2k'];fmt='jpg' if 'jpg' in v else 'png';entry=v[fmt]
  dest=ROOT/'Assets/Harbor/City/Textures'/(asset+'_'+channel+'.'+fmt);download(entry['url'],dest);files.append(entry['url'])
 print('TEXTURE',asset,flush=True);return {'id':asset,'type':'texture','source':'https://polyhaven.com/a/'+asset,'license':'CC0-1.0','files':files}
def sky():
 asset='kloofendal_48d_partly_cloudy_puresky';meta=json.loads(get('https://api.polyhaven.com/files/'+asset));entry=meta['hdri']['2k']['hdr']
 download(entry['url'],ROOT/'Assets/Harbor/City/Textures/HarborSky.hdr');print('HDRI',asset,flush=True)
 return {'id':asset,'type':'hdri','source':'https://polyhaven.com/a/'+asset,'license':'CC0-1.0','download':entry['url']}
if __name__=='__main__':
 jobs=[];records=[]
 with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
  for a in ['wooden_picnic_table','outdoor_table_chair_set_01','fire_hydrant','street_lamp_01','shrub_01','fern_02','coast_rocks_02','dutch_ship_medium']:jobs.append(pool.submit(model,a))
  for a in ['asphalt_02','grass_ground','brick_wall_004' if False else 'brick_wall_04','grey_roof_tiles','concrete_pavement','sandstone_brick_wall_01']:jobs.append(pool.submit(texture,a))
  jobs.append(pool.submit(sky))
  for job in concurrent.futures.as_completed(jobs):
   try:records.append(job.result())
   except Exception as e:print('DOWNLOAD_FAILED',repr(e),flush=True)
 (ROOT/'Reports/city-asset-sources.json').write_text(json.dumps(records,indent=2))
