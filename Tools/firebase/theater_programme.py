"""Prepares the Star Theater's programme for Firebase.  It only reads the films and writes a file on this computer; nothing is
sent anywhere.  You import the file yourself in the Firebase console (Docs/THEATER.md).

  python Tools/firebase/theater_programme.py films.txt programme.json [--gap 10] [--start now|2026-12-31T19:00:00-08:00]

films.txt has one film a line:   Title | https://address/of/the/film.mp4
Needs ffprobe (part of ffmpeg), which reads each film's true length and format over the web."""
import argparse, datetime, json, re, subprocess, sys

ap = argparse.ArgumentParser(); ap.add_argument('films'); ap.add_argument('out'); ap.add_argument('--gap', type=float, default=10); ap.add_argument('--start', default='now')
a = ap.parse_args()
start = datetime.datetime.now(datetime.timezone.utc) if a.start == 'now' else datetime.datetime.fromisoformat(a.start)
if start.tzinfo is None: sys.exit('--start needs a time zone, for example 2026-12-31T19:00:00-08:00')
videos, bad = {}, 0
for n, line in enumerate(open(a.films, encoding='utf-8-sig'), 1):
    line = line.strip()
    if not line or line.startswith('#'): continue
    if '|' not in line: sys.exit('line %d: write it as  Title | https://address.mp4' % n)
    title, url = (p.strip() for p in line.rsplit('|', 1))
    if not url.startswith('https://'): print('line %d: %s: the address must start with https://' % (n, title)); bad += 1; continue
    r = subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration:stream=codec_type,codec_name,width,height,pix_fmt', '-of', 'json', url], capture_output=True, text=True, timeout=90)
    if r.returncode: print('line %d: %s: could not be opened (%s)' % (n, title, r.stderr.strip()[-160:])); bad += 1; continue
    d = json.loads(r.stdout); v = next((s for s in d['streams'] if s['codec_type'] == 'video'), None); s = next((s for s in d['streams'] if s['codec_type'] == 'audio'), None)
    notes = []
    if not v or v['codec_name'] != 'h264': print('line %d: %s: the video is %s, it must be H.264' % (n, title, v['codec_name'] if v else 'missing')); bad += 1; continue
    if v.get('pix_fmt') not in ('yuv420p', 'yuvj420p'): notes.append('colour format %s may not play everywhere, use yuv420p' % v.get('pix_fmt'))
    if v['height'] > 1080: notes.append('%d x %d is larger than the screen needs, 1920 x 1080 loads faster' % (v['width'], v['height']))
    if abs(v['width'] / v['height'] - 16 / 9) > 0.02: notes.append('not 16:9, it will show with black bars')
    if s and s['codec_name'] != 'aac': notes.append('sound is %s, use AAC' % s['codec_name'])
    key = re.sub(r'[^a-z0-9]+', '_', title.lower()).strip('_')[:40] or 'film'
    while key in videos: key += '_2'
    videos[key] = dict(title=title, url=url, seconds=round(float(d['format']['duration']), 2), order=len(videos) + 1, active=True)
    print('%-40s %7.1f s  %dx%d  %s' % (title, videos[key]['seconds'], v['width'], v['height'], '; '.join(notes)))
if bad: sys.exit('%d line(s) need fixing; nothing was written' % bad)
json.dump(dict(enabled=True, startedAt=int(start.timestamp() * 1000), loop=True, gap=a.gap, videos=videos), open(a.out, 'w', encoding='utf-8'), indent=2, ensure_ascii=False)
print('wrote', a.out)
