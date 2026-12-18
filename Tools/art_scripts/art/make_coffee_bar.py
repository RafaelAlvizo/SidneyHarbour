"""Morning Tide coffee bar art (the café cashier job's barista screen, SidCoffeeBar).

Draws every picture of the bar in the clean, soft vector look of the house chores (cream, warm wood, thin brown
outline), supersampled and downsampled for smooth edges, into Assets/Sidney/Resources/CoffeeBar.

    python Tools/art_scripts/art/make_coffee_bar.py [repo root] [--preview]

Every picture is drawn in the bar's design pixels (the 1840 x 850 stage of SidCoffeeBar) and saved at 2x (the
backdrop at about 1.1x), so the numbers below are the same numbers the C# layout uses.  The mug overlays (liquid,
cocoa, latte art, whipped cream) share the mug's canvas so they line up by being placed in the same rect.
--preview also writes LocalToolData/CoffeeBarArt/mockup.png, the stage laid out roughly as the game does.
--only=platter,plate redraws just those (the backdrop alone takes minutes).
"""
import math
import os
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

SS = 3                      # supersampling
OUTLINE = (107, 74, 54, 255)
CREAM = (255, 248, 236, 255)


def hexc(h, a=255):
    h = h.lstrip('#')
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def mix(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(4))


class Art:
    """A picture w x h design px, saved at `scale` x.  Draw with design coordinates; layers keep objects apart so
    each can get its own outline."""

    def __init__(self, w, h, scale=2.0):
        self.w, self.h, self.scale = w, h, scale
        self.k = scale * SS
        self.size = (int(round(w * self.k)), int(round(h * self.k)))
        self.img = Image.new('RGBA', self.size, (0, 0, 0, 0))

    def P(self, *v):
        return [x * self.k for x in v]

    # ---------------------------------------------------------------- masks
    def mask(self):
        return Image.new('L', self.size, 0)

    def m_ellipse(self, cx, cy, rx, ry, m=None):
        m = m or self.mask()
        ImageDraw.Draw(m).ellipse(self.P(cx - rx, cy - ry, cx + rx, cy + ry), fill=255)
        return m

    def m_rrect(self, x0, y0, x1, y1, r, m=None):
        m = m or self.mask()
        ImageDraw.Draw(m).rounded_rectangle(self.P(x0, y0, x1, y1), radius=r * self.k, fill=255)
        return m

    def m_poly(self, pts, m=None):
        m = m or self.mask()
        ImageDraw.Draw(m).polygon([(x * self.k, y * self.k) for x, y in pts], fill=255)
        return m

    def m_line(self, pts, width, m=None):
        m = m or self.mask()
        d = ImageDraw.Draw(m)
        sp = [(x * self.k, y * self.k) for x, y in pts]
        d.line(sp, fill=255, width=int(width * self.k), joint='curve')
        r = width * self.k / 2
        for x, y in (sp[0], sp[-1]):
            d.ellipse((x - r, y - r, x + r, y + r), fill=255)
        return m

    @staticmethod
    def union(*ms):
        out = ms[0].copy()
        for m in ms[1:]:
            out = ImageChops.lighter(out, m)
        return out

    @staticmethod
    def minus(a, b):
        return ImageChops.subtract(a, b)

    @staticmethod
    def inter(a, b):
        return ImageChops.multiply(a, b)

    # ---------------------------------------------------------------- fills
    def grad(self, top, bottom, y0, y1, horizontal=False):
        g = Image.new('RGBA', self.size)
        n = self.size[0] if horizontal else self.size[1]
        a0, a1 = (y0 * self.k, y1 * self.k)
        col = Image.new('RGBA', (n, 1)) if horizontal else Image.new('RGBA', (1, n))
        px = col.load()
        for i in range(n):
            t = 0 if a1 == a0 else min(1, max(0, (i - a0) / (a1 - a0)))
            c = mix(top, bottom, t)
            if horizontal:
                px[i, 0] = c
            else:
                px[0, i] = c
        return col.resize(self.size)

    def paint(self, m, fill, layer=None):
        """Fill mask m with a colour or an RGBA image onto the layer (or the picture)."""
        target = layer if layer is not None else self.img
        src = fill if isinstance(fill, Image.Image) else Image.new('RGBA', self.size, fill)
        a = src.getchannel('A')
        src = src.copy()
        src.putalpha(ImageChops.multiply(a, m))
        target.alpha_composite(src)
        return target

    def layer(self):
        return Image.new('RGBA', self.size, (0, 0, 0, 0))

    def outline(self, layer, width=2.2, color=OUTLINE):
        """Draws the layer onto the picture with an outline around its silhouette."""
        a = layer.getchannel('A').point(lambda v: 255 if v > 40 else 0)
        n = int(width * self.k)
        n += 1 - n % 2
        grown = a.filter(ImageFilter.MaxFilter(n)) if n > 2 else a
        grown = grown.filter(ImageFilter.GaussianBlur(self.k * 0.35))
        ol = Image.new('RGBA', self.size, color)
        ol.putalpha(ImageChops.multiply(grown, Image.new('L', self.size, color[3])))
        self.img.alpha_composite(ol)
        self.img.alpha_composite(layer)

    def shadow(self, m, offset=(0, 6), blur=10, alpha=60):
        sh = m.filter(ImageFilter.GaussianBlur(blur * self.k))
        sh = ImageChops.offset(sh, int(offset[0] * self.k), int(offset[1] * self.k))
        s = Image.new('RGBA', self.size, (60, 36, 20, 255))
        s.putalpha(sh.point(lambda v: v * alpha // 255))
        self.img.alpha_composite(s)

    def line(self, pts, color, width, layer=None):
        self.paint(self.m_line(pts, width), color, layer)

    def save(self, path, size=None):
        out = self.img.resize(size or (int(round(self.w * self.scale)), int(round(self.h * self.scale))), Image.LANCZOS)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        out.save(path, optimize=True)
        return out


# =========================================================================================== pieces
def backdrop(out):
    """The back bar seen from behind the counter: cream subway tiles, a shelf of beans and cups, two pendant lamps,
    the pick-up window on the right (the customer shows in it) and the wooden counter top below."""
    W, H = 1840, 850
    a = Art(W, H, 2048 / W)
    wall = a.mask(); ImageDraw.Draw(wall).rectangle((0, 0, *a.size), fill=255)
    a.paint(wall, a.grad(hexc('#FBF1E2'), hexc('#EFDCC1'), 0, 600))
    # subway tiles
    tiles = a.layer()
    d = ImageDraw.Draw(tiles)
    tw, th = 92, 40
    for row in range(0, 16):
        y = 8 + row * th
        off = (row % 2) * tw / 2
        for col in range(-1, W // tw + 2):
            x = col * tw + off
            d.rounded_rectangle(a.P(x + 3, y + 3, x + tw - 3, y + th - 3), radius=7 * a.k, outline=(214, 190, 160, 120), width=int(2 * a.k))
    a.img.alpha_composite(tiles)
    # a warm glow under each lamp
    for lx in (640, 1110):
        g = a.m_ellipse(lx, 250, 300, 210).filter(ImageFilter.GaussianBlur(60 * a.k))
        a.paint(g, (255, 226, 170, 120))
    # wainscot just above the counter
    a.paint(a.m_rrect(-10, 520, W + 10, 575, 0), a.grad(hexc('#C48F62'), hexc('#A8734A'), 520, 575))
    for x in range(0, W, 46):
        a.line([(x, 524), (x, 571)], (140, 92, 58, 110), 2)
    # pendant lamps
    for lx in (640, 1110):
        a.line([(lx, -10), (lx, 70)], hexc('#5E4434'), 3)
        L = a.layer()
        a.paint(a.m_poly([(lx - 22, 70), (lx + 22, 70), (lx + 62, 128), (lx - 62, 128)]), a.grad(hexc('#E7B07A'), hexc('#C98552'), 70, 128), L)
        a.paint(a.m_ellipse(lx, 128, 62, 10), hexc('#B87645'), L)
        a.outline(L, 2)
        a.paint(a.m_ellipse(lx, 132, 20, 9), hexc('#FFE9B8'))
    # the shelf
    sh = a.layer()
    a.paint(a.m_rrect(380, 208, 1000, 228, 5), a.grad(hexc('#C99464'), hexc('#A7714A'), 208, 228), sh)
    for bx in (430, 950):
        a.paint(a.m_poly([(bx - 12, 228), (bx + 12, 228), (bx + 4, 262), (bx - 4, 262)]), hexc('#8C5D3D'), sh)
    a.outline(sh, 2)
    # jars of beans
    for i, jx in enumerate((470, 548, 626)):
        J = a.layer()
        jm = a.m_rrect(jx - 30, 120, jx + 30, 208, 14)
        a.paint(jm, (230, 240, 240, 140), J)
        a.paint(a.m_rrect(jx - 26, 140 + i * 6, jx + 26, 204, 11), a.grad(hexc('#7A4A2C'), hexc('#4E2D1A'), 140, 204), J)
        rnd = random.Random(i)
        for _ in range(26):
            bx, by = jx + rnd.uniform(-20, 20), rnd.uniform(146 + i * 6, 198)
            a.paint(a.m_ellipse(bx, by, 4.2, 3), (120, 76, 46, 200), J)
        a.paint(a.m_rrect(jx - 32, 110, jx + 32, 124, 5), hexc('#C98A57'), J)
        a.outline(J, 2)
        a.line([(jx - 18, 132), (jx - 18, 196)], (255, 255, 255, 150), 4)
    # stacked cups and a little plant
    for cx, n in ((760, 3), (845, 2)):
        for j in range(n):
            C = a.layer()
            y = 204 - j * 30
            a.paint(a.m_poly([(cx - 30, y - 30), (cx + 30, y - 30), (cx + 22, y), (cx - 22, y)]), a.grad(hexc('#FFFDF8'), hexc('#E9DDCB'), y - 30, y), C)
            a.paint(a.m_rrect(cx - 30, y - 22, cx + 30, y - 16, 2), hexc('#6FB8AC'), C)
            a.outline(C, 1.8)
    P = a.layer()
    px = 940
    a.paint(a.m_poly([(px - 30, 160), (px + 30, 160), (px + 22, 208), (px - 22, 208)]), a.grad(hexc('#E08E6D'), hexc('#C46F50'), 160, 208), P)
    for ang in (-60, -30, -5, 20, 45, 70):
        r = math.radians(ang - 90)
        x2, y2 = px + math.cos(r) * 70, 158 + math.sin(r) * 62
        mx, my = px + math.cos(r) * 36 + 8, 158 + math.sin(r) * 34
        a.paint(a.m_poly([(px, 160), (mx - 12, my), (x2, y2), (mx + 12, my + 6)]), hexc('#79B07A'), P)
    a.outline(P, 2)
    # the toppings shelf right of the machine: the kettle, the cocoa and the whipped cream stand on it (top at y 418),
    # well clear of the pick-up window and its ledge
    ts = a.layer()
    a.paint(a.m_rrect(1015, 418, 1425, 436, 5), a.grad(hexc('#C99464'), hexc('#A7714A'), 418, 436), ts)
    for bx in (1055, 1385):
        a.paint(a.m_poly([(bx - 11, 436), (bx + 11, 436), (bx + 4, 460), (bx - 4, 460)]), hexc('#8C5D3D'), ts)
    a.outline(ts, 2)
    # a framed coffee picture and a little "open" sign
    F = a.layer()
    fx = 1300 - 1010           # the picture hangs right of the second lamp
    a.paint(a.m_rrect(1230, 46, 1370, 156, 8), hexc('#9A6A44'), F)
    a.paint(a.m_rrect(1240, 56, 1360, 146, 5), hexc('#FFF6E6'), F)
    a.paint(a.m_ellipse(1010 + fx, 114, 32, 10), hexc('#E6D7C2'), F)
    a.paint(a.m_poly([(985 + fx, 88), (1035 + fx, 88), (1030 + fx, 114), (990 + fx, 114)]), hexc('#7AC0B4'), F)
    a.paint(a.m_ellipse(1010 + fx, 88, 25, 6), hexc('#6B3F22'), F)
    a.outline(F, 2)
    for i in range(3):
        a.line([(998 + fx + i * 12, 78), (1003 + fx + i * 12, 68), (998 + fx + i * 12, 60)], (180, 150, 120, 200), 2.5)
    # the pick-up window (customer side)
    # the window frame (SidCoffeeBar: the customer shows in its top part, the pick-up mat stands on its ledge)
    WX0, WY0, WX1, WY1 = 1500, 30, 1810, 500
    win = a.layer()
    a.paint(a.m_rrect(WX0, WY0, WX1, WY1, 34), a.grad(hexc('#B07A4E'), hexc('#8E5E3B'), WY0, WY1), win)
    a.outline(win, 2.4)
    gx0, gy0, gx1, gy1 = WX0 + 18, WY0 + 18, WX1 - 18, WY1 - 18
    glass = a.m_rrect(gx0, gy0, gx1, gy1, 24)
    a.paint(glass, a.grad(hexc('#CFEAF0'), hexc('#F5EAD7'), gy0, gy1))
    # the street through it: shop fronts and an awning far away, soft
    st = a.layer()
    a.paint(a.m_rrect(gx0, 262, gx1, gy1, 0), a.grad(hexc('#E9DCC8'), hexc('#DCC9AE'), 262, gy1), st)
    for i, (x0, col) in enumerate(((gx0 + 4, '#E7B9A5'), (gx0 + 94, '#C9DDC7'), (gx0 + 184, '#F1D7A2'))):
        a.paint(a.m_rrect(x0, 150 + i * 10, x0 + 86, 270, 4), hexc(col), st)
        a.paint(a.m_rrect(x0 + 14, 190 + i * 10, x0 + 72, 236, 4), (255, 255, 255, 110), st)
    for i in range(7):
        a.paint(a.m_poly([(gx0 + i * 42, 134), (gx0 + 42 + i * 42, 134), (gx0 + 42 + i * 42, 154), (gx0 + i * 42, 154)]),
                hexc('#E96F5E') if i % 2 == 0 else hexc('#FFF4E4'), st)
    st.putalpha(ImageChops.multiply(st.getchannel('A'), glass.point(lambda v: v * 150 // 255)))
    a.img.alpha_composite(st)
    a.line([(gx0 + 22, gy0 + 26), (gx0 + 62, gy0 + 10)], (255, 255, 255, 170), 7)
    a.line([(gx0 + 22, gy0 + 52), (gx0 + 86, gy0 + 24)], (255, 255, 255, 120), 5)
    # the pass-through ledge: a deep sill the pick-up mat stands on (top 488-514, front 512-534)
    sill = a.layer()
    a.paint(a.m_rrect(WX0 - 20, 510, WX1 + 20, 534, 7), a.grad(hexc('#B98456'), hexc('#94633F'), 510, 534), sill)
    a.paint(a.m_rrect(WX0 - 24, 486, WX1 + 24, 516, 9), a.grad(hexc('#DDAE7E'), hexc('#C38E5E'), 486, 516), sill)
    a.outline(sill, 2)
    a.line([(WX0 - 8, 492), (WX1 + 8, 492)], (255, 236, 205, 150), 2.5)
    # counter top
    top = a.mask(); ImageDraw.Draw(top).rectangle(a.P(-10, 572, W + 10, H + 10), fill=255)
    a.paint(top, a.grad(hexc('#E3B585'), hexc('#C99363'), 572, 820))
    rnd = random.Random(7)
    for i in range(26):
        y = 590 + i * 9.5 + rnd.uniform(-3, 3)
        pts = [(x, y + math.sin(x / rnd.uniform(90, 160) + i) * 3) for x in range(-10, W + 20, 40)]
        a.line(pts, (176, 120, 78, rnd.randint(20, 45)), rnd.uniform(1.2, 2.4))
    a.paint(a.m_rrect(-10, 570, W + 10, 580, 0), hexc('#F2CFA5'))
    a.paint(a.m_rrect(-10, 818, W + 10, H + 10, 0), a.grad(hexc('#A86F45'), hexc('#8A5737'), 818, 850))
    a.line([(-10, 818), (W + 10, 818)], (120, 78, 48, 200), 2)
    return a.save(os.path.join(out, 'backdrop.png'), (2048, int(round(850 * 2048 / 1840))))


def machine(out):
    """The espresso machine: cream body with copper trim, a gauge, the group head and portafilter over the drip tray
    (the mug sits at x 200, bottom y 396), the steam wand reaching right (its tip at 452, 330), the cup warmer on top."""
    a = Art(480, 440)
    body = a.layer()
    # cup warmer rail and cups
    for cx in (120, 175, 290):
        a.paint(a.m_poly([(cx - 20, 30), (cx + 20, 30), (cx + 15, 58), (cx - 15, 58)]), a.grad(hexc('#FFFDF8'), hexc('#E6D8C4'), 30, 58), body)
    a.paint(a.m_rrect(52, 56, 388, 68, 5), hexc('#B6C2C8'), body)
    # the box
    a.paint(a.m_rrect(40, 66, 400, 392, 34), a.grad(hexc('#FFF6E8'), hexc('#EAD8BE'), 66, 392), body)
    # copper band and feet
    a.paint(a.m_rrect(40, 150, 400, 174, 0), a.grad(hexc('#E3A574'), hexc('#B97445'), 150, 174), body)
    # side shading
    a.paint(a.m_rrect(356, 70, 400, 388, 30), (200, 170, 140, 60), body)
    # the base and drip tray
    a.paint(a.m_rrect(30, 384, 410, 418, 12), a.grad(hexc('#D9C2A3'), hexc('#B99D7C'), 384, 418), body)
    a.outline(body, 2.4)
    # gauge
    g = a.layer()
    a.paint(a.m_ellipse(300, 112, 30, 30), a.grad(hexc('#E6EDF0'), hexc('#A9B6BE'), 82, 142), g)
    a.paint(a.m_ellipse(300, 112, 22, 22), hexc('#FFFDF7'), g)
    a.outline(g, 2)
    for t in range(7):
        ang = math.radians(150 + t * 40)
        a.line([(300 + math.cos(ang) * 15, 112 + math.sin(ang) * 15), (300 + math.cos(ang) * 19, 112 + math.sin(ang) * 19)], OUTLINE, 1.6)
    a.paint(a.m_ellipse(300, 112, 22, 22).point(lambda v: 0), (0, 0, 0, 0))
    ang = math.radians(300)
    a.line([(300, 112), (300 + math.cos(ang) * 16, 112 + math.sin(ang) * 16)], hexc('#D9574A'), 2.6)
    # a little wave badge
    b = a.layer()
    a.paint(a.m_rrect(80, 96, 210, 132, 18), hexc('#6FB8AC'), b)
    a.outline(b, 2)
    for i in range(3):
        x0 = 98 + i * 34
        a.line([(x0, 118), (x0 + 8, 110), (x0 + 17, 118), (x0 + 26, 110)], (255, 255, 255, 230), 3)
    # group head and portafilter
    gh = a.layer()
    a.paint(a.m_rrect(160, 174, 240, 214, 8), a.grad(hexc('#EEF2F4'), hexc('#9FAAB2'), 174, 214), gh)
    a.paint(a.m_rrect(148, 212, 252, 238, 10), a.grad(hexc('#DCE3E7'), hexc('#8D99A2'), 212, 238), gh)
    a.paint(a.m_poly([(150, 222), (62, 250), (58, 236), (150, 212)]), hexc('#4A3328'), gh)
    a.paint(a.m_rrect(180, 236, 220, 252, 4), hexc('#9AA6AE'), gh)
    a.paint(a.m_rrect(186, 250, 194, 262, 2), hexc('#7E8A93'), gh)
    a.paint(a.m_rrect(206, 250, 214, 262, 2), hexc('#7E8A93'), gh)
    a.outline(gh, 2)
    a.line([(160, 182), (238, 182)], (255, 255, 255, 170), 3)
    # dark recess behind the cup
    rec = a.layer()
    a.paint(a.m_rrect(110, 262, 290, 384, 16), (120, 92, 70, 60), rec)
    a.img.alpha_composite(rec)
    # drip tray grill
    t = a.layer()
    a.paint(a.m_rrect(112, 376, 288, 394, 6), a.grad(hexc('#E2E8EB'), hexc('#9CA8B0'), 376, 394), t)
    a.outline(t, 1.8)
    for x in range(122, 284, 12):
        a.line([(x, 380), (x, 390)], (110, 120, 128, 200), 2)
    # steam knob and wand
    w = a.layer()
    a.paint(a.m_rrect(372, 182, 404, 204, 6), a.grad(hexc('#DCE3E7'), hexc('#8D99A2'), 182, 204), w)
    a.paint(a.m_line([(404, 193), (440, 214), (452, 322)], 10), a.grad(hexc('#EEF2F4'), hexc('#97A3AB'), 190, 330, True), w)
    a.paint(a.m_ellipse(388, 176, 14, 9), hexc('#4A3328'), w)
    a.outline(w, 2)
    a.save(os.path.join(out, 'machine.png'))


MUG_W, MUG_H = 160, 170          # the mug canvas (design px); the mug itself sits low, room above for whipped cream
RIM = (72, 70, 52, 15)            # rim ellipse: cx, cy, rx, ry
LIQ = (72, 72, 45, 11)            # liquid surface inside the rim


def mug(out):
    a = Art(MUG_W, MUG_H)
    cx, cy, rx, ry = RIM
    L = a.layer()
    # handle
    hm = a.minus(a.m_ellipse(128, 112, 26, 28), a.m_ellipse(128, 112, 13, 15))
    a.paint(hm, a.grad(hexc('#FFFDF8'), hexc('#E4D6C2'), 84, 140), L)
    # body: a rounded tumbler, slightly narrower at the foot
    bodym = a.union(a.m_poly([(cx - rx, cy), (cx + rx, cy), (cx + rx - 8, 152), (cx - rx + 8, 152)]),
                    a.m_ellipse(cx, 152, rx - 8, 10), a.m_ellipse(cx, cy, rx, ry))
    a.paint(bodym, a.grad(hexc('#FFFDF8'), hexc('#EADFCF'), cy, 160), L)
    # glaze band (Morning Tide teal)
    band = a.inter(bodym, a.m_rrect(0, 128, MUG_W, 140, 0))
    a.paint(band, hexc('#6FB8AC'), L)
    # soft side shade
    a.paint(a.inter(bodym, a.m_ellipse(cx + 44, 110, 16, 60)), (190, 165, 135, 70), L)
    a.outline(L, 2.2)
    # rim and the inside
    a.paint(a.m_ellipse(cx, cy, rx, ry), hexc('#FFFDF9'))
    a.paint(a.m_ellipse(cx, cy + 1.5, rx - 5, ry - 3.5), hexc('#E7DACB'))
    a.paint(a.minus(a.m_ellipse(cx, cy + 1.5, rx - 5, ry - 3.5), a.m_ellipse(cx, cy + 5, rx - 5, ry - 3)), (180, 160, 140, 90))
    edge = a.minus(a.m_ellipse(cx, cy, rx + 1, ry + 1), a.m_ellipse(cx, cy, rx - 1.2, ry - 1.2))
    a.paint(edge, (140, 110, 86, 150))
    a.line([(cx - rx + 14, cy + 22), (cx - rx + 12, cy + 60)], (255, 255, 255, 200), 6)
    a.save(os.path.join(out, 'mug.png'))

    # overlays on the same canvas
    o = Art(MUG_W, MUG_H)
    lx, ly, lrx, lry = LIQ
    o.paint(o.m_ellipse(lx, ly, lrx, lry), (255, 255, 255, 255))
    o.save(os.path.join(out, 'mug_liquid.png'))
    # crema ring: a lighter rim on the liquid, tinted in code
    o = Art(MUG_W, MUG_H)
    o.paint(o.minus(o.m_ellipse(lx, ly, lrx, lry), o.m_ellipse(lx + 2, ly + 1.5, lrx - 9, lry - 3.5)).filter(ImageFilter.GaussianBlur(o.k * 1.4)), (255, 255, 255, 200))
    o.save(os.path.join(out, 'mug_crema.png'))
    # latte art heart (white foam)
    o = Art(MUG_W, MUG_H)
    hm = o.mask()
    hx, hy = lx, ly + 0.5
    pts = []
    for i in range(200):
        t = i / 200 * math.tau
        x = 16 * math.sin(t) ** 3
        y = -(13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))
        pts.append((hx + x * 1.45, hy + y * 0.5))
    o.m_poly(pts, hm)
    o.paint(hm.filter(ImageFilter.GaussianBlur(o.k * 0.6)), (255, 250, 240, 255))
    for k, sc in enumerate((0.72, 0.45)):
        inner = o.mask()
        o.m_poly([(hx + (x - hx) * sc, hy + (y - hy) * sc + 0.6 * (k + 1)) for x, y in pts], inner)
        o.paint(o.minus(inner, o.mask()).filter(ImageFilter.GaussianBlur(o.k * 0.5)), (226, 186, 140, 150 if k == 0 else 0))
        if k == 0:
            o.paint(o.m_poly([(hx + (x - hx) * 0.5, hy + (y - hy) * 0.5 + 1) for x, y in pts]).filter(ImageFilter.GaussianBlur(o.k * 0.5)), (255, 250, 240, 255))
    o.save(os.path.join(out, 'mug_heart.png'))
    # cocoa dusting
    o = Art(MUG_W, MUG_H)
    rnd = random.Random(3)
    for _ in range(140):
        ang, r = rnd.uniform(0, math.tau), math.sqrt(rnd.random())
        x, y = lx + math.cos(ang) * r * (lrx - 3), ly + math.sin(ang) * r * (lry - 1.5)
        o.paint(o.m_ellipse(x, y, rnd.uniform(0.8, 1.8), rnd.uniform(0.6, 1.2)), (96, 56, 32, rnd.randint(150, 230)))
    o.save(os.path.join(out, 'mug_cocoa.png'))
    # whipped cream swirl
    o = Art(MUG_W, MUG_H)
    C = o.layer()
    tiers = [(lx, ly + 2, 44, 13), (lx - 1, ly - 10, 36, 12), (lx + 1, ly - 21, 27, 10), (lx, ly - 31, 17, 8)]
    for i, (x, y, r1, r2) in enumerate(tiers):
        o.paint(o.m_ellipse(x, y, r1, r2), o.grad(hexc('#FFFFFF'), hexc('#F1E6D8'), y - r2, y + r2), C)
        o.paint(o.minus(o.m_ellipse(x, y + 1, r1, r2), o.m_ellipse(x, y - 2.5, r1 - 2, r2 - 1.5)), (215, 196, 175, 160), C)
    o.paint(o.m_poly([(lx - 6, ly - 34), (lx + 6, ly - 34), (lx + 3, ly - 46)]), hexc('#FFFFFF'), C)
    o.outline(C, 1.6, (170, 140, 116, 255))
    rnd = random.Random(5)
    for _ in range(36):
        x, y = lx + rnd.uniform(-30, 30), ly + rnd.uniform(-36, 4)
        o.paint(o.inter(o.m_ellipse(x, y, 1.6, 1.1), C.getchannel('A')), (110, 62, 34, 220))
    o.save(os.path.join(out, 'mug_cream.png'))


def mug_stack(out):
    """Three clean mugs upside-down in a little pyramid: where a new mug comes from."""
    a = Art(190, 190)

    def one(cx, by):
        L = a.layer()
        top, bot = by - 62, by
        a.paint(a.minus(a.m_ellipse(cx + 40, by - 32, 16, 18), a.m_ellipse(cx + 40, by - 32, 8, 10)), hexc('#EFE5D6'), L)
        a.paint(a.union(a.m_poly([(cx - 34, top + 6), (cx + 34, top + 6), (cx + 42, bot), (cx - 42, bot)]), a.m_ellipse(cx, top + 6, 34, 7)),
                a.grad(hexc('#FFFDF8'), hexc('#E8DCCB'), top, bot), L)
        a.paint(a.inter(a.m_poly([(cx - 34, top + 6), (cx + 34, top + 6), (cx + 42, bot), (cx - 42, bot)]), a.m_rrect(0, top + 14, 400, top + 22, 0)), hexc('#6FB8AC'), L)
        a.paint(a.m_ellipse(cx, bot, 42, 8), hexc('#F6EEE2'), L)
        a.outline(L, 2)
        a.line([(cx - 22, top + 28), (cx - 26, bot - 8)], (255, 255, 255, 200), 4)

    one(55, 176); one(135, 176); one(95, 112)
    a.save(os.path.join(out, 'mug_stack.png'))


def jug(out):
    """Stainless milk jug, spout to the left, handle right."""
    a = Art(130, 160)
    L = a.layer()
    a.paint(a.minus(a.m_ellipse(104, 78, 22, 34), a.m_ellipse(104, 78, 12, 24)), a.grad(hexc('#E7EDF0'), hexc('#97A3AB'), 40, 120), L)
    body = a.union(a.m_poly([(26, 36), (98, 36), (106, 150), (18, 150)]), a.m_ellipse(62, 150, 44, 7), a.m_poly([(26, 36), (6, 24), (14, 46)]))
    a.paint(body, a.grad(hexc('#F4F7F8'), hexc('#A4AFB7'), 20, 150, True), L)
    a.paint(a.inter(body, a.m_rrect(76, 30, 110, 160, 0)), (120, 132, 140, 70), L)
    a.outline(L, 2.2)
    a.paint(a.m_ellipse(60, 37, 37, 6), hexc('#FFFDF7'))
    a.line([(36, 52), (30, 136)], (255, 255, 255, 220), 6)
    a.save(os.path.join(out, 'jug.png'))


def kettle(out):
    """A copper gooseneck kettle, spout to the left."""
    a = Art(190, 160)
    L = a.layer()
    a.paint(a.m_line([(70, 108), (40, 92), (24, 56), (8, 40)], 8), a.grad(hexc('#E3A574'), hexc('#A9653A'), 40, 110), L)
    a.paint(a.minus(a.m_ellipse(160, 92, 22, 36), a.m_ellipse(160, 92, 12, 26)), hexc('#4A3328'), L)
    body = a.union(a.m_ellipse(110, 112, 56, 40), a.m_rrect(60, 112, 160, 150, 14))
    a.paint(body, a.grad(hexc('#F0B887'), hexc('#B06C3F'), 70, 150), L)
    a.paint(a.m_ellipse(110, 74, 34, 8), hexc('#C47C4A'), L)
    a.paint(a.m_rrect(103, 56, 117, 72, 6), hexc('#4A3328'), L)
    a.outline(L, 2.2)
    a.line([(78, 98), (74, 128)], (255, 240, 220, 200), 6)
    a.save(os.path.join(out, 'kettle.png'))


def cocoa(out):
    """A tin of cocoa with a shaker lid."""
    a = Art(110, 150)
    L = a.layer()
    a.paint(a.m_rrect(18, 30, 92, 146, 12), a.grad(hexc('#C9644E'), hexc('#9E4636'), 30, 146), L)
    a.paint(a.m_rrect(14, 18, 96, 38, 8), a.grad(hexc('#EEF2F4'), hexc('#9FAAB2'), 18, 38), L)
    a.paint(a.m_rrect(24, 62, 86, 118, 8), hexc('#FFF2DE'), L)
    a.outline(L, 2.2)
    for x in range(30, 84, 10):
        a.paint(a.m_ellipse(x, 27, 2.2, 1.6), hexc('#6B5A50'))
    # a tiny steaming cup on the label
    a.paint(a.m_poly([(42, 84), (68, 84), (64, 106), (46, 106)]), hexc('#7A4A2C'))
    a.paint(a.minus(a.m_ellipse(69, 93, 6, 7), a.m_ellipse(69, 93, 3, 4)), hexc('#7A4A2C'))
    for i in range(2):
        a.line([(50 + i * 10, 78), (54 + i * 10, 72), (50 + i * 10, 66)], (150, 100, 70, 220), 2.4)
    a.line([(28, 40), (28, 136)], (255, 255, 255, 120), 5)
    a.save(os.path.join(out, 'cocoa.png'))


def cream_can(out):
    """A can of whipped cream with a nozzle."""
    a = Art(90, 170)
    L = a.layer()
    a.paint(a.m_poly([(38, 6), (52, 6), (56, 30), (34, 30)]), hexc('#F4F4F2'), L)
    a.paint(a.m_rrect(30, 26, 60, 42, 6), hexc('#E2655A'), L)
    a.paint(a.m_rrect(16, 40, 74, 166, 16), a.grad(hexc('#FFFFFF'), hexc('#DCE4E8'), 40, 166, True), L)
    a.paint(a.m_rrect(16, 86, 74, 112, 0), hexc('#F08A9A'), L)
    a.paint(a.m_rrect(16, 112, 74, 120, 0), hexc('#6FB8AC'), L)
    a.outline(L, 2.2)
    a.line([(26, 50), (26, 156)], (255, 255, 255, 230), 5)
    a.save(os.path.join(out, 'cream.png'))


def bag(out):
    """A kraft paper bag for pastries and the other things a player bought."""
    a = Art(130, 160)
    L = a.layer()
    a.paint(a.m_poly([(20, 40), (110, 40), (116, 154), (14, 154)]), a.grad(hexc('#DDB17E'), hexc('#C2925F'), 40, 154), L)
    a.paint(a.m_poly([(20, 40), (110, 40), (104, 20), (26, 20)]), hexc('#E8C292'), L)
    a.outline(L, 2.2)
    for i in range(6):
        a.line([(26 + i * 14, 20), (28 + i * 14, 40)], (170, 120, 80, 120), 1.5)
    a.paint(a.m_ellipse(65, 98, 26, 26), (111, 184, 172, 220))
    for i in range(2):
        a.line([(50, 96 + i * 10), (58, 90 + i * 10), (66, 96 + i * 10), (74, 90 + i * 10), (82, 96 + i * 10)], (255, 255, 255, 240), 3)
    a.save(os.path.join(out, 'bag.png'))


def coaster(out):
    """The round pick-up mat on the counter under the window."""
    a = Art(240, 90)
    L = a.layer()
    a.paint(a.m_ellipse(120, 48, 112, 36), a.grad(hexc('#7FC4B8'), hexc('#5AA597'), 10, 86), L)
    a.paint(a.m_ellipse(120, 46, 100, 30), a.grad(hexc('#9AD3C8'), hexc('#7CC2B5'), 14, 80), L)
    a.outline(L, 2.2)
    ring = a.minus(a.m_ellipse(120, 46, 92, 26), a.m_ellipse(120, 46, 88, 23))
    a.paint(ring, (255, 255, 255, 170))
    a.save(os.path.join(out, 'coaster.png'))


def button(out):
    """The brew button: a round copper-rimmed press with a coffee bean."""
    a = Art(110, 110)
    L = a.layer()
    a.paint(a.m_ellipse(55, 58, 48, 48), a.grad(hexc('#E3A574'), hexc('#A9653A'), 10, 106), L)
    a.paint(a.m_ellipse(55, 54, 38, 38), a.grad(hexc('#FFFDF7'), hexc('#EFE2CF'), 16, 92), L)
    a.outline(L, 2.4)
    bean = a.m_ellipse(55, 54, 15, 21)
    a.paint(bean, a.grad(hexc('#8A5434'), hexc('#5A3420'), 33, 75))
    a.line([(52, 36), (58, 48), (52, 60), (58, 72)], hexc('#F1D7B9'), 3)
    a.save(os.path.join(out, 'button.png'))


def hand(out):
    """A friendly pointing hand (fingertip at 30, 8) for the tutorial and the hints."""
    a = Art(110, 140)
    L = a.layer()
    finger = a.m_rrect(20, 4, 42, 70, 11)
    palm = a.m_rrect(18, 52, 92, 128, 26)
    knuck = a.union(a.m_rrect(40, 44, 60, 80, 10), a.m_rrect(56, 50, 76, 84, 10), a.m_rrect(72, 58, 92, 90, 10))
    thumb = a.m_poly([(20, 86), (2, 70), (8, 60), (26, 70)])
    cuff = a.m_rrect(30, 118, 90, 138, 6)
    a.paint(a.union(finger, palm, knuck, thumb, a.m_ellipse(9, 66, 9, 9)), a.grad(hexc('#FFFFFF'), hexc('#EDE6DC'), 0, 130), L)
    a.paint(cuff, hexc('#6FB8AC'), L)
    a.outline(L, 3)
    for x0, y0, y1 in ((58, 66, 80), (74, 72, 86)):
        a.line([(x0, y0), (x0, y1)], (170, 140, 116, 200), 2)
    a.paint(a.m_rrect(25, 8, 37, 22, 5), (240, 225, 210, 255))
    a.save(os.path.join(out, 'hand.png'))


PASTRY_W, PASTRY_H = 100, 76     # every pastry shares this canvas (resting on its bottom edge, centred)
PASTRY_SCALE = 3.0               # saved at 300 x 228: the platter shows them at 150 x 114


def pastry_scone(out):
    """A blueberry scone: a rounded golden wedge, berries showing, a dusting of sugar."""
    a = Art(PASTRY_W, PASTRY_H, PASTRY_SCALE)
    L = a.layer()
    body = a.union(a.m_poly([(14, 66), (86, 66), (60, 14), (40, 14)]), a.m_ellipse(50, 18, 13, 9),
                   a.m_ellipse(20, 60, 10, 9), a.m_ellipse(80, 60, 10, 9), a.m_rrect(12, 50, 88, 70, 9))
    a.paint(body, a.grad(hexc('#F2CB8A'), hexc('#C98B4C'), 10, 72), L)
    a.paint(a.inter(body, a.m_rrect(0, 56, 100, 76, 0)), (170, 110, 60, 70), L)
    rnd = random.Random(11)
    for x, y in ((34, 44), (56, 34), (64, 52), (44, 58), (50, 22), (24, 58), (75, 60)):
        a.paint(a.inter(body, a.m_ellipse(x, y, 4.4, 3.8)), hexc('#4E4F8F'), L)
        a.paint(a.inter(body, a.m_ellipse(x - 1.2, y - 1.2, 1.3, 1.1)), (190, 195, 240, 230), L)
    a.outline(L, 2)
    for _ in range(26):
        x, y = rnd.uniform(36, 64), rnd.uniform(14, 34)
        a.paint(a.inter(a.m_ellipse(x, y, 1.1, 0.9), L.getchannel('A')), (255, 252, 244, 230))
    a.line([(30, 52), (42, 24)], (255, 240, 205, 150), 3.5)
    a.save(os.path.join(out, 'pastry_scone.png'))


def pastry_croissant(out):
    """A butter croissant: a golden crescent of rolled layers."""
    a = Art(PASTRY_W, PASTRY_H, PASTRY_SCALE)
    L = a.layer()
    segs = [(14, 56, 11, 9), (28, 44, 14, 14), (50, 38, 18, 20), (72, 44, 14, 14), (86, 56, 11, 9)]
    for x, y, rx, ry in segs:
        a.paint(a.m_ellipse(x, y, rx, ry), a.grad(hexc('#F6C979'), hexc('#C47A35'), y - ry, y + ry), L)
    for x, y, rx, ry in segs[1:4]:
        a.paint(a.minus(a.m_ellipse(x, y, rx, ry), a.m_ellipse(x - rx * 0.25, y - ry * 0.25, rx * 0.95, ry * 0.95)), (150, 86, 36, 120), L)
    a.outline(L, 2)
    for x, y, rx, ry in segs[1:4]:
        a.line([(x - rx * 0.4, y - ry * 0.55), (x - rx * 0.1, y - ry * 0.75)], (255, 236, 196, 200), 3)
    a.save(os.path.join(out, 'pastry_croissant.png'))


def pastry_bun(out):
    """A cinnamon bun: a round swirl with a drizzle of icing."""
    a = Art(PASTRY_W, PASTRY_H, PASTRY_SCALE)
    L = a.layer()
    a.paint(a.union(a.m_ellipse(50, 44, 38, 26), a.m_rrect(12, 44, 88, 66, 12)), a.grad(hexc('#E9A869'), hexc('#B26B38'), 16, 70), L)
    a.paint(a.m_ellipse(50, 42, 34, 21), a.grad(hexc('#F0B87C'), hexc('#CF8A4E'), 20, 64), L)
    # the swirl
    pts = []
    for i in range(160):
        t = i / 160 * math.tau * 2.6
        r = 2 + t * 1.75          # the swirl stays inside the bun's top (34 x 21)
        pts.append((50 + math.cos(t) * r * 1.0, 42 + math.sin(t) * r * 0.62))
    a.paint(a.m_line(pts, 3.2), (140, 76, 38, 230), L)
    a.outline(L, 2)
    # icing drizzle
    rnd = random.Random(4)
    for k in range(4):
        y = 30 + k * 7
        pts = [(22 + i * 8, y + math.sin(i * 1.3 + k) * 3 + rnd.uniform(-1, 1)) for i in range(8)]
        a.line(pts, (255, 252, 246, 235), 2.6)
    a.save(os.path.join(out, 'pastry_bun.png'))


def plate(out):
    """A small white plate with a teal rim (a pastry is served on it)."""
    a = Art(130, 40)
    L = a.layer()
    a.paint(a.m_ellipse(65, 22, 62, 16), a.grad(hexc('#FFFFFF'), hexc('#E6DDD0'), 6, 38), L)
    a.outline(L, 2)
    a.paint(a.minus(a.m_ellipse(65, 21, 56, 13), a.m_ellipse(65, 21, 53, 11)), (111, 184, 172, 200))
    a.paint(a.m_ellipse(65, 22, 40, 8), (235, 226, 214, 255))
    a.save(os.path.join(out, 'plate.png'))


PLATTER_W, PLATTER_H = 520, 96   # the pastry platter on the counter; its pastries sit at these x (see SidCoffeeBar)
PLATTER_SLOTS = (100, 260, 420)


def platter(out):
    """A long oval serving platter on the counter (cream glaze, a teal rim) with a doily under each pastry."""
    W, H = PLATTER_W, PLATTER_H
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_ellipse(W / 2, 54, W / 2 - 6, 34), a.grad(hexc('#F1E6D6'), hexc('#D9CBB6'), 20, 90), L)
    a.paint(a.m_ellipse(W / 2, 48, W / 2 - 8, 32), a.grad(hexc('#FFFDF8'), hexc('#EFE5D6'), 16, 80), L)
    a.outline(L, 2.2)
    a.paint(a.minus(a.m_ellipse(W / 2, 48, W / 2 - 20, 25), a.m_ellipse(W / 2, 48, W / 2 - 25, 22)), (111, 184, 172, 210))
    a.paint(a.m_ellipse(W / 2, 50, W / 2 - 40, 17), (240, 232, 220, 255))
    for x in PLATTER_SLOTS:
        d = a.mask()
        for k in range(20):
            t = k / 20 * math.tau
            a.m_ellipse(x + math.cos(t) * 62, 50 + math.sin(t) * 11, 7, 4.5, d)
        a.m_ellipse(x, 50, 62, 11, d)
        a.paint(d, (255, 255, 255, 240))
    a.line([(70, 34), (150, 25)], (255, 255, 255, 200), 4)
    a.save(os.path.join(out, 'platter.png'))


ASSETS = [backdrop, machine, mug, mug_stack, jug, kettle, cocoa, cream_can, bag, coaster, button, hand,
          pastry_scone, pastry_croissant, pastry_bun, plate, platter]


def mockup(out, dst):
    """The stage roughly as SidCoffeeBar lays it out (design px), to judge the composition without Unity."""
    def load(n):
        return Image.open(os.path.join(out, n + '.png')).convert('RGBA')

    st = load('backdrop').resize((1840, 850), Image.LANCZOS)

    def put(n, x, y, w, h):
        im = load(n).resize((int(w), int(h)), Image.LANCZOS)
        st.alpha_composite(im, (int(x), int(y)))

    # same numbers as SidCoffeeBar (top-left x, y, w, h)
    put('mug_stack', 380, 520, 190, 190)
    put('machine', 560, 330, 480, 440)
    put('mug', 688, 564, MUG_W, MUG_H)
    put('mug_liquid', 688, 564, MUG_W, MUG_H)
    put('mug_heart', 688, 564, MUG_W, MUG_H)
    put('button', 830, 510, 84, 84)
    put('jug', 952, 603, 130, 160)
    put('kettle', 1025, 268, 190, 160)
    put('cocoa', 1210, 272, 110, 150)
    put('cream', 1317, 252, 90, 170)
    put('coaster', 1545, 460, 240, 90)
    px, py = 1150, 700
    put('platter', px, py, PLATTER_W, PLATTER_H)
    for i, n in enumerate(('pastry_scone', 'pastry_croissant', 'pastry_bun')):
        put(n, px + PLATTER_SLOTS[i] - 75, py - 2 - 57, 150, 114)
    # a latte and a croissant on the pick-up mat in the window (mat centre 1665, 505)
    put('mug', 1625 - MUG_W / 2, 505 - 86 - MUG_H / 2, MUG_W, MUG_H)
    put('plate', 1675, 489 - 59 + 76, 140, 42)
    put('pastry_croissant', 1690, 489 - 59 + 8, 110, 84)
    put('hand', 900, 640, 88, 112)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    st.save(dst)


def main():
    root = next((a for a in sys.argv[1:] if not a.startswith('--')), os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..')))
    out = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'CoffeeBar')
    only = next((a.split('=', 1)[1].split(',') for a in sys.argv[1:] if a.startswith('--only=')), None)
    for f in ASSETS:
        if only and f.__name__ not in only:
            continue
        f(out)
        print('drew', f.__name__)
    if '--preview' in sys.argv:
        dst = os.path.join(root, 'LocalToolData', 'CoffeeBarArt', 'mockup.png')
        mockup(out, dst)
        print('mockup', dst)


if __name__ == '__main__':
    main()
