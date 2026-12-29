"""The Star Theater's pictures: the big film picture and the posters outside, the framed posters inside and what the
screen shows when nothing is playing.

    python Tools/art_scripts/art/make_theater_textures.py [name ...]

Every picture can be replaced: put your own file in ArtSource/StarTheater/Images/ under the name below (.png or .jpg) and
run this again; it is cropped to shape and sized for the game.  Without one, the picture the team delivered in Dec 2026
(DELIVERED below) is used, and without that a stand-in is drawn here.
    camera.png     16:9  the movie camera at sunset (outside, left wing)
    ballerina.png  5:8   the ballerina poster (left of the doors, and inside)
    masks.png      5:8   the comedy and tragedy masks (right of the doors, and inside)
    inside1.png    5:8   a framed poster on the hall's wall
    inside2.png    5:8   a framed poster on the hall's wall
    idle.png       16:9  the screen between shows
Writes Assets/Sidney/StarTheater/Textures/T_TheaterPic_<Name>.png, and Idle to Assets/Sidney/Resources/StarTheater/Idle.png.
"""
import os, sys, math, random, unicodedata
from PIL import Image, ImageDraw, ImageFilter, ImageOps
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '../../..'))
SRC = os.path.join(ROOT, 'ArtSource/StarTheater/Images'); OUT = os.path.join(ROOT, 'Assets/Sidney/StarTheater/Textures'); RES = os.path.join(ROOT, 'Assets/Sidney/Resources/StarTheater')
SIZES = {'Camera': (1024, 576), 'Ballerina': (640, 1024), 'Masks': (640, 1024), 'Inside1': (640, 1024), 'Inside2': (640, 1024), 'Idle': (1920, 1080)}
SS = 2
# the pictures delivered on 28 Dec 2026, by what their file names begin with (accents left out)
DELIVERED = {'Camera': 'camara vintage proyectando', 'Ballerina': 'bailarina', 'Masks': 'mascaras', 'Inside1': 'camara vintage bajo', 'Inside2': 'silueta teatral', 'Idle': 'puerto al atardecer'}


def own_picture(name):
    plain = lambda f: unicodedata.normalize('NFKD', f).encode('ascii', 'ignore').decode().lower(); files = [f for f in sorted(os.listdir(SRC)) if f.lower().endswith(('.png', '.jpg', '.jpeg', '.webp'))]
    hit = [f for f in files if os.path.splitext(f)[0].lower() == name.lower()] or [f for f in files if plain(f).startswith(DELIVERED[name])]
    return os.path.join(SRC, hit[0]) if hit else None


def hx(h, a=255): h = h.lstrip('#'); return (int(h[:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def grad(w, h, stops):
    im = Image.new('RGBA', (1, h)); st = [(p, hx(c)) for p, c in stops]
    for y in range(h):
        t = y / (h - 1)
        for (p0, c0), (p1, c1) in zip(st, st[1:]):
            if t <= p1:
                k = (t - p0) / max(1e-6, p1 - p0); im.putpixel((0, y), tuple(int(a + (b - a) * max(0, k)) for a, b in zip(c0, c1))); break
    return im.resize((w, h))


def star(d, cx, cy, r, fill, inner=0.5): d.polygon([(cx + math.sin(math.pi * k / 5) * (r if k % 2 == 0 else r * inner), cy - math.cos(math.pi * k / 5) * (r if k % 2 == 0 else r * inner)) for k in range(10)], fill=fill)


def over(im, fn, blur=0):
    lay = Image.new('RGBA', im.size, (0, 0, 0, 0)); fn(ImageDraw.Draw(lay))
    if blur:          # (blurred over its own colour, so no dark edge creeps in)
        a = lay.getchannel('A'); b = a.getbbox()
        if b: c = max(lay.crop(b).resize((64, 64), 0).getcolors(4096), key=lambda q: q[0] * (q[1][3] > 0))[1]; lay = Image.new('RGBA', im.size, c[:3] + (255,)); lay.putalpha(a.filter(ImageFilter.GaussianBlur(blur)))
    im.alpha_composite(lay)


def cloud(im, cx, cy, s, col, blur=3):
    def f(d):
        for dx, dy, r in ((-1.5, 0.1, .5), (-.8, -.25, .72), (0, -.5, .95), (.85, -.2, .7), (1.5, .12, .46)): d.ellipse([cx + (dx - r) * s, cy + (dy - r) * s, cx + (dx + r) * s, cy + (dy + r) * s], fill=col)
        d.rectangle([cx - 1.9 * s, cy + .3 * s, cx + 1.9 * s, cy + 2 * s], fill=(0, 0, 0, 0))
    over(im, f, blur)


def lighthouse(d, x, y, s, wall, band, lamp):
    d.polygon([(x - .5 * s, y), (x + .5 * s, y), (x + .3 * s, y - 3 * s), (x - .3 * s, y - 3 * s)], fill=wall)
    for a, b in ((.6, 1.15), (1.8, 2.3)): d.polygon([(x - (.5 - .2 * a / 3) * s, y - a * s), (x + (.5 - .2 * a / 3) * s, y - a * s), (x + (.5 - .2 * b / 3) * s, y - b * s), (x - (.5 - .2 * b / 3) * s, y - b * s)], fill=band)
    d.rectangle([x - .42 * s, y - 3.12 * s, x + .42 * s, y - 2.98 * s], fill=band); d.rectangle([x - .22 * s, y - 3.6 * s, x + .22 * s, y - 3.12 * s], fill=lamp); d.polygon([(x - .36 * s, y - 3.6 * s), (x + .36 * s, y - 3.6 * s), (x, y - 4.05 * s)], fill=band)


def sailboat(d, x, y, s, hull, sail):
    d.polygon([(x - s, y - .18 * s), (x + s, y - .18 * s), (x + .7 * s, y + .2 * s), (x - .75 * s, y + .2 * s)], fill=hull)
    d.polygon([(x - .05 * s, y - 2.3 * s), (x - .05 * s, y - .3 * s), (x - .85 * s, y - .3 * s)], fill=sail); d.polygon([(x + .08 * s, y - 2 * s), (x + .08 * s, y - .3 * s), (x + .7 * s, y - .3 * s)], fill=sail)


def limb(d, pts, w, fill):
    for (a, b, c), (e, f, g) in zip(pts, pts[1:]):
        for k in range(41):
            t = k / 40; r = (c + (g - c) * t) * w; x, y = a + (e - a) * t, b + (f - b) * t; d.ellipse([x - r, y - r, x + r, y + r], fill=fill)


def camera_pic(w, h):
    im = grad(w, h, [(0, '#6B3E93'), (.42, '#B0549F'), (.66, '#EE8E8C'), (.78, '#FFC48E'), (1, '#7A3C7E')])
    over(im, lambda d: d.polygon([(w * .39, h * .39), (w * 1.02, h * .06), (w * 1.02, h * .74)], fill=(255, 226, 150, 170)), 10); over(im, lambda d: d.polygon([(w * .39, h * .40), (w * 1.02, h * .18), (w * 1.02, h * .60)], fill=(255, 240, 190, 120)), 14)
    rng = random.Random(3)
    def city(d):
        x = w * .5
        while x < w:
            bw = w * rng.uniform(.018, .045); d.rectangle([x, h * rng.uniform(.62, .74), x + bw, h * .8], fill=hx('#7C3A78')); x += bw * 1.05
    over(im, city); over(im, lambda d: d.rectangle([0, h * .79, w, h], fill=hx('#5C2C68')))
    def cam(d):
        c = hx('#33203F')
        for sx in (-1, 0, 1): d.polygon([(w * .24 - 8, h * .55), (w * .24 + 8, h * .55), (w * (.24 + sx * .075) + 7, h * .97), (w * (.24 + sx * .075) - 7, h * .97)], fill=c)
        d.rounded_rectangle([w * .165, h * .37, w * .315, h * .57], 16, fill=c); d.polygon([(w * .315, h * .43), (w * .385, h * .37), (w * .385, h * .55), (w * .315, h * .50)], fill=c); d.rounded_rectangle([w * .13, h * .43, w * .17, h * .52], 8, fill=c)
        for cx, r in ((.195, .1), (.288, .1)):
            R = h * r; X, Y = w * cx, h * .27; d.ellipse([X - R, Y - R, X + R, Y + R], fill=c)
            for k in range(5): a = k * 1.2566; q = R * .24; px, py = X + math.cos(a) * R * .56, Y + math.sin(a) * R * .56; d.ellipse([px - q, py - q, px + q, py + q], fill=hx('#C9689F'))
            d.ellipse([X - R * .15, Y - R * .15, X + R * .15, Y + R * .15], fill=hx('#F2A05F'))
    over(im, cam); return im


def ballerina_pic(w, h):
    im = grad(w, h, [(0, '#8E4BA8'), (.45, '#DB6FA5'), (.75, '#F9A58F'), (1, '#8C4A92')])
    over(im, lambda d: d.ellipse([w * .14, h * .2, w * .86, h * .65], fill=(255, 224, 190, 120)), 40)
    over(im, lambda d: [star(d, w * x, h * y, w * r, (255, 240, 205, 235)) for x, y, r in ((.17, .16, .03), (.82, .14, .036), (.12, .42, .018), (.88, .37, .02), (.3, .09, .016), (.68, .08, .015))])
    over(im, lambda d: d.polygon([(0, h * .86), (w * .3, h * .82), (w, h * .87), (w, h), (0, h)], fill=hx('#6E3473')))
    c = hx('#35183F')
    def fig(d):
        P = lambda x, y, r=0: (w * x, h * y, r); W = w
        limb(d, [P(.505, .30, .022), P(.40, .235, .019), P(.375, .135, .014), P(.42, .085, .012)], W, c); limb(d, [P(.545, .30, .022), P(.67, .25, .018), P(.76, .19, .014), P(.80, .165, .011)], W, c)
        limb(d, [P(.525, .255, .020), P(.525, .29, .026)], W, c); d.ellipse([w * .47, h * .185, w * .58, h * .262], fill=c); d.ellipse([w * .515, h * .158, w * .585, h * .2], fill=c)
        d.polygon([(w * .475, h * .29), (w * .575, h * .29), (w * .557, h * .42), (w * .493, h * .42)], fill=c)
        d.polygon([(w * .49, h * .41), (w * .56, h * .41), (w * .76, h * .475), (w * .80, h * .505), (w * .70, h * .512), (w * .62, h * .53), (w * .52, h * .52), (w * .42, h * .53), (w * .33, h * .512), (w * .24, h * .50), (w * .29, h * .475)], fill=c)
        limb(d, [P(.52, .50, .036), P(.515, .66, .025), P(.525, .80, .017), P(.527, .865, .009)], W, c); limb(d, [P(.55, .50, .036), P(.68, .60, .026), P(.565, .69, .018), P(.535, .72, .011)], W, c)
    over(im, fig); return im


def mask_shape(d, cx, cy, s, col, dark, happy, rot):
    c, q = math.cos(rot), math.sin(rot); R = lambda p: (cx + (p[0] * c - p[1] * q) * s, cy + (p[0] * q + p[1] * c) * s); f = 1 if happy else -1
    d.polygon([R(p) for p in [(-.85, -.62), (-.45, -.74), (0, -.62), (.45, -.74), (.85, -.62), (.86, -.1), (.72, .38), (.42, .78), (0, 1), (-.42, .78), (-.72, .38), (-.86, -.1)]], fill=col)
    for e in (-1, 1): d.polygon([R((e * .38 + .22 * math.cos(a), -.16 - f * .17 * math.sin(a))) for a in [math.pi * k / 12 for k in range(13)]], fill=dark)
    y = .22 if happy else .72; d.polygon([R((.5 * math.cos(a), y + f * .4 * math.sin(a))) for a in [math.pi * k / 14 for k in range(15)]] + [R((-.3, y + f * .1)), R((0, y + f * .15)), R((.3, y + f * .1))], fill=dark)


def masks_pic(w, h):
    im = grad(w, h, [(0, '#B4232F'), (.5, '#9C1C2C'), (1, '#6E1424')])
    over(im, lambda d: d.ellipse([w * .05, h * .22, w * .95, h * .78], fill=(255, 120, 90, 80)), 50)
    def f(d):
        g = hx('#F3C46A'); d.rounded_rectangle([w * .06, h * .04, w * .94, h * .96], 24, outline=g, width=6)
        mask_shape(d, w * .62, h * .56, w * .235, hx('#E3A852'), hx('#6E1424'), False, .2); mask_shape(d, w * .37, h * .42, w * .26, hx('#FFE3AC'), hx('#7E1828'), True, -.18)
        for x, y, r in ((.5, .16, .055), (.3, .19, .03), (.7, .19, .03), (.5, .83, .04), (.36, .81, .022), (.64, .81, .022)): star(d, w * x, h * y, w * r, g)
    over(im, f); return im


def inside1_pic(w, h):
    im = grad(w, h, [(0, '#2E4A7C'), (.45, '#7F7FB4'), (.66, '#F6B48C'), (.68, '#3D6D93'), (1, '#1F3F63')])
    over(im, lambda d: d.ellipse([w * .32, h * .47, w * .68, h * .47 + w * .36], fill=(255, 226, 160, 255))); over(im, lambda d: d.rectangle([0, h * .665, w, h], fill=hx('#2F5C84')))
    def f(d):
        for k in range(9): y = h * (.69 + k * .03); q = w * (.18 - k * .012); d.rounded_rectangle([w * .5 - q, y, w * .5 + q, y + 6], 3, fill=(255, 219, 160, 150))
        sailboat(d, w * .5, h * .74, w * .21, hx('#7A2A33'), hx('#FFF6E4'))
        for x, y, r in ((.2, .1, .03), (.8, .13, .036), (.5, .07, .024), (.12, .26, .016), (.88, .29, .018)): star(d, w * x, h * y, w * r, hx('#FFE9B0'))
    over(im, f); return im


def inside2_pic(w, h):
    im = grad(w, h, [(0, '#1E2B55'), (.5, '#5A4C8C'), (.8, '#E58F8A'), (1, '#3A2A55')])
    over(im, lambda d: [d.polygon([(w * .52, h * .333), (w * x, h * a), (w * x, h * b)], fill=(255, 235, 170, 120)) for x, a, b in ((-.05, .16, .34), (1.05, .30, .47))], 5)
    def f(d):
        d.ellipse([-w * .25, h * .76, w * 1.25, h * 1.25], fill=hx('#33264E')); lighthouse(d, w * .52, h * .8, w * .205, hx('#FFF1DC'), hx('#C5343F'), hx('#FFE48F'))
        for x, y, r in ((.2, .09, .03), (.82, .1, .024), (.62, .06, .017), (.34, .2, .014), (.9, .23, .016)): star(d, w * x, h * y, w * r, hx('#FFE9B0'))
    over(im, f); return im


def idle_pic(w, h):
    im = grad(w, h, [(0, '#6E62A8'), (.3, '#A07BB8'), (.55, '#F2A79E'), (.74, '#FFDBA4'), (1, '#FFDBA4')]); hz = int(h * .76)
    over(im, lambda d: d.ellipse([w * .39, h * .52, w * .61, h * .52 + w * .22], fill=(255, 238, 190, 190)), 24)
    for x, y, s, a in ((.13, .47, .045, 210), (.86, .43, .055, 215), (.3, .60, .03, 170), (.70, .61, .034, 170)): cloud(im, w * x, h * y, w * s, (255, 205, 190, a), 5)
    over(im, lambda d: d.polygon([(0, hz), (0, h * .70), (w * .10, h * .66), (w * .22, h * .69), (w * .34, h * .665), (w * .48, h * .715), (w * .60, h * .69), (w * .76, h * .655), (w * .9, h * .69), (w, h * .67), (w, hz)], fill=hx('#B98BB0')))
    sea = grad(w, h - hz, [(0, '#C795B2'), (.3, '#8C7DB4'), (1, '#54508F')]); im.paste(sea, (0, hz)); rng = random.Random(5)
    def sparkle(d):
        for k in range(150): y = hz + (h - hz) * rng.random() ** 1.3; x = w * (.5 + rng.gauss(0, .1 + .25 * (y - hz) / (h - hz))); q = w * rng.uniform(.004, .016); d.rounded_rectangle([x - q, y, x + q, y + h * .004], 3, fill=(255, 228, 182, rng.randint(70, 190)))
    over(im, sparkle)
    def land(d):
        c, c2 = hx('#5F4C86'), hx('#4E3E74')
        d.polygon([(w, h * .80), (w, h * .66), (w * .93, h * .675), (w * .86, h * .705), (w * .80, h * .745), (w * .765, h * .775), (w * .80, h * .795)], fill=c); lighthouse(d, w * .862, h * .712, h * .058, hx('#F4DCD0'), hx('#A24B73'), hx('#FFF0AE'))
        # the wharf with its little houses
        for k in range(8): x = w * (.02 + k * .036); d.rectangle([x, h * .765, x + w * .006, h * .83], fill=c2)
        d.rectangle([0, h * .755, w * .285, h * .772], fill=c)
        for x, bw, bh in ((.015, .05, .07), (.075, .042, .095), (.125, .055, .062), (.19, .04, .08)):
            d.rectangle([w * x, h * (.756 - bh), w * (x + bw), h * .757], fill=c); d.polygon([(w * (x - .006), h * (.757 - bh)), (w * (x + bw + .006), h * (.757 - bh)), (w * (x + bw / 2), h * (.713 - bh))], fill=c2)
            for j in range(2): X = w * (x + bw * (.22 + .4 * j)); d.rounded_rectangle([X, h * (.772 - bh), X + w * .009, h * (.794 - bh)], 3, fill=hx('#FFDf9A'))
        sailboat(d, w * .365, h * .82, h * .042, c2, hx('#FBE3DC')); sailboat(d, w * .655, h * .795, h * .028, c2, hx('#F3D3D6'))
    over(im, land)
    def emblem(d, a=255):
        star(d, w * .5, h * .24, h * .15, (255, 243, 196, a), .52)
        up = [(w * .5 + math.cos(t) * w * .085, h * .40 + math.sin(t) * h * .035) for t in [math.pi * k / 24 for k in range(25)]]
        for (x0, y0), (x1, y1) in zip(up, up[1:]):
            d.polygon([(x0, y0 - h * .034), (x1, y1 - h * .034), (x1, y1 + h * .034), (x0, y0 + h * .034)], fill=(255, 243, 196, a))
        for x, y, r in ((.37, .22, .02), (.635, .20, .022), (.41, .11, .012), (.60, .10, .011)): d.polygon([(w * x, h * (y - r * 1.4)), (w * x + h * r * .3, h * (y - r * .3)), (w * x + h * r, h * y), (w * x + h * r * .3, h * (y + r * .3)), (w * x, h * (y + r * 1.4)), (w * x - h * r * .3, h * (y + r * .3)), (w * x - h * r, h * y), (w * x - h * r * .3, h * (y - r * .3))], fill=(255, 250, 225, a))
    over(im, lambda d: emblem(d, 190), 26); over(im, emblem)
    def holes(d):
        for k in range(8):
            t = math.pi * (k + .5) / 8; x, y = w * .5 + math.cos(t) * w * .085, h * .40 + math.sin(t) * h * .035; q = w * .0072 * (.35 + .65 * math.sin(t)); d.rounded_rectangle([x - q, y - h * .017, x + q, y + h * .017], 4, fill=hx('#B58AB5'))
        for k in range(20):
            t = math.pi * (k + .5) / 20; x, y = w * .5 + math.cos(t) * w * .085, h * .40 + math.sin(t) * h * .035; q = w * .002 * (.4 + .6 * math.sin(t))
            for o in (-.0265, .0265): d.rectangle([x - q, y + h * (o - .0035), x + q, y + h * (o + .0035)], fill=hx('#B58AB5'))
    over(im, holes); over(im, lambda d: star(d, w * .5, h * .24, h * .118, (255, 226, 140, 255), .52)); return im


DRAW = {'Camera': camera_pic, 'Ballerina': ballerina_pic, 'Masks': masks_pic, 'Inside1': inside1_pic, 'Inside2': inside2_pic, 'Idle': idle_pic}
if __name__ == '__main__':
    only = [a.lower() for a in sys.argv[1:]]; os.makedirs(OUT, exist_ok=True); os.makedirs(RES, exist_ok=True); os.makedirs(SRC, exist_ok=True)
    for name, (w, h) in SIZES.items():
        if only and name.lower() not in only: continue
        own = own_picture(name)
        if own: im = ImageOps.fit(Image.open(own).convert('RGB'), (w, h), Image.LANCZOS)
        else: im = DRAW[name](w * SS, h * SS).convert('RGB').resize((w, h), Image.LANCZOS)
        im.save(os.path.join(RES, 'Idle.png') if name == 'Idle' else os.path.join(OUT, 'T_TheaterPic_' + name + '.png')); print(name, 'yours: ' + os.path.basename(own) if own else 'stand-in')
