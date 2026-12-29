"""The short welcome film the Star Theater shows until there is a programme in Firebase (Assets/StreamingAssets/StarTheater/
welcome.mp4): the idle picture and the theater's posters, gently moving, with the game's own evening music.  30 seconds,
1280 x 720, H.264 + AAC.  Needs ffmpeg.   python Tools/art_scripts/art/make_theater_welcome.py -- . <work folder>"""
import os, subprocess, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

args = sys.argv[sys.argv.index('--') + 1:]
root, work = args[0], args[1]
TEX = os.path.join(root, 'Assets', 'Sidney', 'StarTheater', 'Textures'); RES = os.path.join(root, 'Assets', 'Sidney', 'Resources')
FONT = os.path.join(RES, 'Fonts', 'Nunito-ExtraBold.ttf')
W, H, FPS, EACH, FADE = 1920, 1080, 30, 6.8, 1.0
CARDS = [(os.path.join(RES, 'StarTheater', 'Idle.png'), 'Welcome to', 'The Star Theater'), (os.path.join(TEX, 'T_TheaterPic_Camera.png'), 'Films, stories', 'and good company'),
         (os.path.join(TEX, 'T_TheaterPic_Ballerina.png'), 'Find a seat,', 'bring a friend'), (os.path.join(TEX, 'T_TheaterPic_Masks.png'), 'The next show', 'starts soon'),
         (os.path.join(RES, 'StarTheater', 'Idle.png'), 'Enjoy the show,', 'Sidney Harbour!')]
# (five cards of 6.8 s, overlapping by 1 s: 30 s in all)


def card(i, path, a, b):
    im = Image.open(path).convert('RGB')
    k = max(W / im.width, H / im.height); big = im.resize((round(im.width * k) + 1, round(im.height * k) + 1), Image.LANCZOS)
    x, y = (big.width - W) // 2, (big.height - H) // 2; bg = big.crop((x, y, x + W, y + H))
    if im.height > im.width:                         # a poster: whole, on its own blurred colours
        bg = bg.filter(ImageFilter.GaussianBlur(40)); p = im.resize((round(im.width * 940 / im.height), 940), Image.LANCZOS)
        bg.paste(p, (1180, 70)); cx = 600
    else: cx = W // 2
    shade = Image.new('L', (W, H), 0); d = ImageDraw.Draw(shade)
    f1, f2 = ImageFont.truetype(FONT, 78), ImageFont.truetype(FONT, 124 if cx == W // 2 else 108)
    cy = 540 if cx != W // 2 else 800
    for t, f, y in ((a, f1, cy - 90), (b, f2, cy + 30)): d.text((cx, y), t, font=f, fill=235, anchor='mm', stroke_width=10)
    bg.paste((44, 20, 22), (0, 0), shade.filter(ImageFilter.GaussianBlur(9)))
    d = ImageDraw.Draw(bg)
    d.text((cx, cy - 90), a, font=f1, fill=(247, 201, 104), anchor='mm'); d.text((cx, cy + 30), b, font=f2, fill=(255, 246, 228), anchor='mm')
    out = os.path.join(work, 'card%d.png' % i); bg.save(out); return out


os.makedirs(work, exist_ok=True)
cards = [card(i, *c) for i, c in enumerate(CARDS)]
cmd = ['ffmpeg', '-y', '-hide_banner', '-loglevel', 'error']
for c in cards: cmd += ['-i', c]
cmd += ['-i', os.path.join(RES, 'Audio', 'music_evening.ogg')]
n = round(EACH * FPS); f = []
for i in range(len(cards)):
    z = '1+0.07*on/%d' % n if i % 2 == 0 else '1.07-0.07*on/%d' % n
    f.append("[%d]scale=3840:2160,zoompan=z='%s':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d=%d:s=1280x720:fps=%d,format=yuv420p,setsar=1[v%d]" % (i, z, n, FPS, i))
last = 'v0'
for i in range(1, len(cards)):
    f.append('[%s][v%d]xfade=transition=fade:duration=%s:offset=%.3f[x%d]' % (last, i, FADE, i * (EACH - FADE), i)); last = 'x%d' % i
f.append('[%s]fade=t=in:d=0.6,fade=t=out:st=29.2:d=0.8[v]' % last)
f.append('[%d]atrim=0:30,afade=t=in:d=1,afade=t=out:st=27.5:d=2.5[a]' % len(cards))
out = os.path.join(root, 'Assets', 'StreamingAssets', 'StarTheater', 'welcome.mp4')
cmd += ['-filter_complex', ';'.join(f), '-map', '[v]', '-map', '[a]', '-t', '30', '-c:v', 'libx264', '-profile:v', 'high', '-level', '4.0', '-preset', 'slow', '-crf', '21', '-g', '30',
        '-pix_fmt', 'yuv420p', '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709', '-c:a', 'aac', '-b:a', '160k', '-movflags', '+faststart', out]
subprocess.run(cmd, check=True)
print(out, os.path.getsize(out))
