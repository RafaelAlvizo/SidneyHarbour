"""Use Itch's public zero-price download flow for Quaternius' CC0 Standard packs."""
import urllib.request,urllib.parse,http.cookiejar,re,json,pathlib,zipfile
ROOT=pathlib.Path(__file__).resolve().parents[1];dest=ROOT/'ArtSource/City/Quaternius';dest.mkdir(parents=True,exist_ok=True)
records=[]
for slug in ['universal-base-characters','universal-animation-library']:
 jar=http.cookiejar.CookieJar();client=urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar));client.addheaders=[('User-Agent','SidneyHarborDevelopment/2.0')]
 base='https://quaternius.itch.io/'+slug;html=client.open(base).read().decode();csrf=re.search(r'name="csrf_token" value="([^"]+)"',html).group(1)
 request=urllib.request.Request(base+'/download_url',data=urllib.parse.urlencode({'csrf_token':csrf}).encode(),headers={'Referer':base,'X-Requested-With':'XMLHttpRequest'})
 answer=json.loads(client.open(request).read());url=answer.get('url')
 if not url:raise RuntimeError('Free download page unavailable: '+slug)
 page=client.open(url).read().decode();(ROOT/'Reports'/(slug+'-download.html')).write_text(page,encoding='utf8')
 uploads=re.findall(r'data-upload_id="(\d+)"',page)
 print('FREE_DOWNLOAD_PAGE',slug,'uploads',len(uploads),flush=True)
 csrf=re.search(r'name="csrf_token" value="([^"]+)"',page).group(1)
 # Free download page exposes Standard only; reject a file explicitly marked paid.
 for upload in dict.fromkeys(uploads):
  pos=page.index('data-upload_id="'+upload+'"');section=page[max(0,pos-1200):pos+1800]
  if 'Standard' not in section and len(set(uploads))>1:continue
  req=urllib.request.Request(base+'/file/'+upload,data=urllib.parse.urlencode({'csrf_token':csrf}).encode(),headers={'Referer':url,'X-Requested-With':'XMLHttpRequest'})
  answer=json.loads(client.open(req).read());fileurl=answer.get('url')
  if not fileurl:raise RuntimeError('Public file URL unavailable')
  file=dest/(slug+'-standard.zip')
  if not file.exists():
   with client.open(fileurl,timeout=180) as response,file.open('wb') as output:
    while chunk:=response.read(1024*1024):output.write(chunk)
  out=dest/slug;out.mkdir(exist_ok=True)
  with zipfile.ZipFile(file) as z:
   for entry in z.infolist():
    target=(out/entry.filename).resolve()
    if not target.is_relative_to(out.resolve()):raise RuntimeError('Invalid archive path')
   z.extractall(out)
  records.append({'id':slug,'source':base,'license':'CC0-1.0','edition':'Standard (free)','archiveBytes':file.stat().st_size})
  print('CHARACTERS_READY',slug,file.stat().st_size,flush=True);break
(ROOT/'Reports/character-asset-sources.json').write_text(json.dumps(records,indent=2))
