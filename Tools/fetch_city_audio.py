import pathlib,re,urllib.request,json
root=pathlib.Path(__file__).resolve().parents[1];out=root/'Assets/Harbor/Resources/Audio';records=[]
def get(url):return urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'Mozilla/5.0 SidneyHarborAssetDownload'}),timeout=60).read()
for name,page in [('harbor_field','https://freesound.org/people/clif_creates/sounds/254125/'),('park_field','https://freesound.org/people/nick121087/sounds/234315/')]:
 html=get(page).decode();assert 'Creative Commons 0' in html
 urls=re.findall(r'https://cdn\.freesound\.org/previews/[^\s"<>]+-hq\.mp3',html);url=urls[0];data=get(url);(out/(name+'.mp3')).write_bytes(data)
 records.append({'name':name,'source':page,'download':url,'license':'CC0 1.0','bytes':len(data)})
page='https://opengameart.org/content/racing-car-engine-sound-loops';html=get(page).decode();assert 'CC0' in html
url=re.findall(r'https://opengameart.org/sites/default/files/loop_0\.wav',html)[0];data=get(url);(out/'car_idle.wav').write_bytes(data);records.append({'name':'car_idle','source':page,'download':url,'license':'CC0 1.0','author':'domasx2','bytes':len(data)})
(root/'Reports/city-audio-sources.json').write_text(json.dumps(records,indent=2));print(records)
