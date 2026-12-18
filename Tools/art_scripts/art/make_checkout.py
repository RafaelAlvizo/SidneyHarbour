"""Department Store checkout art (the store's cashier job screen, SidCheckout).

Same soft vector look as the coffee bar (make_coffee_bar.py, whose Art helper this uses): cream, warm wood, the store's
terracotta, a thin brown outline.  Every picture is drawn in the checkout's design pixels (its 1840 x 850 stage) and saved
at 2x (the backdrop at about 1.1x), into Assets/Sidney/Resources/Checkout.

    python -B Tools/art_scripts/art/make_checkout.py [repo root] [--preview] [--only=belt,bag_front]

--preview also writes LocalToolData/CheckoutArt/mockup.png, the stage laid out roughly as SidCheckout does.
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_coffee_bar import Art, hexc, mix  # noqa: E402

TERRA = '#C46A3E'
TERRA_D = '#9E4F2C'
SAGE = '#8DB596'
TEAL = '#6FB8AC'


# =========================================================================================== the room
def backdrop(out, root):
    """The checkout seen from behind the counter: a sage-panelled wall with the store's badge, two little shelves of
    goods, the customer's frame on the right (looking out onto the shop floor) with its ledge, and the counter top."""
    W, H = 1840, 850
    a = Art(W, H, 2048 / W)
    wall = a.mask(); ImageDraw.Draw(wall).rectangle((0, 0, *a.size), fill=255)
    a.paint(wall, a.grad(hexc('#F1F0E2'), hexc('#E2E2CC'), 0, 560))
    # tall wall panels
    for x in range(0, W + 1, 120):
        a.line([(x, 0), (x, 520)], (196, 196, 168, 90), 2.5)
        a.line([(x + 6, 0), (x + 6, 520)], (255, 255, 255, 70), 2)
    # warm light pools
    for lx, ly in ((720, 120), (1250, 160)):
        g = a.m_ellipse(lx, ly, 330, 230).filter(ImageFilter.GaussianBlur(70 * a.k))
        a.paint(g, (255, 236, 196, 120))
    # wainscot above the counter (terracotta boards)
    a.paint(a.m_rrect(-10, 520, W + 10, 575, 0), a.grad(hexc('#C98257'), hexc('#A85F38'), 520, 575))
    for x in range(0, W, 46):
        a.line([(x, 524), (x, 571)], (130, 66, 36, 110), 2)
    # the store's badge on the wall
    badge = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'DepartmentStore', 'T_DeptBadge_Store.png')
    if os.path.exists(badge):
        b = Image.open(badge).convert('RGBA')
        bw = 360 * a.k; bh = bw * b.height / b.width
        b = b.resize((int(bw), int(bh)), Image.LANCZOS)
        sh = b.getchannel('A').filter(ImageFilter.GaussianBlur(6 * a.k))
        s = Image.new('RGBA', b.size, (80, 50, 30, 255)); s.putalpha(sh.point(lambda v: v * 70 // 255))
        x0, y0 = int(560 * a.k), int(40 * a.k)
        a.img.alpha_composite(s, (x0, y0 + int(6 * a.k)))
        a.img.alpha_composite(b, (x0, y0))
    # a shelf of folded towels and a plant (left), a shelf of boxes (right of the badge)
    sh = a.layer()
    for x0, x1, y in ((380, 540, 300), (1250, 1450, 250)):
        a.paint(a.m_rrect(x0, y, x1, y + 16, 5), a.grad(hexc('#C99464'), hexc('#A7714A'), y, y + 16), sh)
        for bx in (x0 + 30, x1 - 30):
            a.paint(a.m_poly([(bx - 10, y + 16), (bx + 10, y + 16), (bx + 4, y + 38), (bx - 4, y + 38)]), hexc('#8C5D3D'), sh)
    a.outline(sh, 2)
    T = a.layer()
    for i, (col, w) in enumerate((('#E99A86', 70), ('#9CC8C0', 64), ('#F3D38E', 58))):
        y = 300 - 16 - i * 16
        a.paint(a.m_rrect(400 - w / 2 + 40, y, 400 + w / 2 + 40, y + 16, 6), hexc(col), T)
        a.paint(a.m_rrect(400 - w / 2 + 40, y + 6, 400 + w / 2 + 40, y + 8, 1), (255, 255, 255, 120), T)
    a.paint(a.m_poly([(490, 300), (530, 300), (524, 262), (496, 262)]), a.grad(hexc('#E08E6D'), hexc('#C46F50'), 262, 300), T)
    for ang in (-50, -20, 10, 40):
        r = math.radians(ang - 90)
        a.paint(a.m_ellipse(510 + math.cos(r) * 26, 250 + math.sin(r) * 22, 16, 9), hexc('#79B07A'), T)
    a.outline(T, 2)
    B = a.layer()
    for x, w, h, col in ((1275, 60, 70, '#F1C27D'), (1345, 70, 52, '#A8C5E0'), (1420, 50, 84, '#E7A9A0')):
        a.paint(a.m_rrect(x - w / 2 + 10, 250 - h, x + w / 2 + 10, 250, 4), hexc(col), B)
        a.paint(a.m_rrect(x - w / 2 + 18, 250 - h + 12, x + w / 2 + 2, 250 - h + 22, 2), (255, 255, 255, 140), B)
    a.outline(B, 2)

    # the customer's frame: an archway onto the shop floor (SidCheckout: the customer shows in its top part)
    WX0, WY0, WX1, WY1 = 1500, 30, 1810, 500
    win = a.layer()
    a.paint(a.m_rrect(WX0, WY0, WX1, WY1, 34), a.grad(hexc('#C98257'), hexc('#A85F38'), WY0, WY1), win)
    a.outline(win, 2.4)
    gx0, gy0, gx1, gy1 = WX0 + 18, WY0 + 18, WX1 - 18, WY1 - 18
    glass = a.m_rrect(gx0, gy0, gx1, gy1, 24)
    a.paint(glass, a.grad(hexc('#FBF6EA'), hexc('#EFE6D2'), gy0, gy1))
    fl = a.layer()
    a.paint(a.m_rrect(gx0, 300, gx1, gy1, 0), a.grad(hexc('#E8D9BE'), hexc('#D9C5A2'), 300, gy1), fl)
    for i, col in enumerate(('#E9B4A2', '#B9D4C6', '#F2D9A6', '#BFD0E6')):
        x0 = gx0 + 8 + i * 70
        a.paint(a.m_rrect(x0, 150 + (i % 2) * 14, x0 + 60, 310, 4), hexc(col), fl)
        for k in range(3):
            a.paint(a.m_rrect(x0 + 6, 176 + (i % 2) * 14 + k * 42, x0 + 54, 180 + (i % 2) * 14 + k * 42, 1), (255, 255, 255, 140), fl)
    fl.putalpha(Image.eval(fl.getchannel('A'), lambda v: v * 150 // 255))
    from PIL import ImageChops
    fl.putalpha(ImageChops.multiply(fl.getchannel('A'), glass))
    a.img.alpha_composite(fl)
    # the ledge the bag is handed over on (top 488-514, front 512-534)
    sill = a.layer()
    a.paint(a.m_rrect(WX0 - 20, 510, WX1 + 20, 534, 7), a.grad(hexc('#B98456'), hexc('#94633F'), 510, 534), sill)
    a.paint(a.m_rrect(WX0 - 24, 486, WX1 + 24, 516, 9), a.grad(hexc('#DDAE7E'), hexc('#C38E5E'), 486, 516), sill)
    a.outline(sill, 2)
    a.line([(WX0 - 8, 492), (WX1 + 8, 492)], (255, 236, 205, 150), 2.5)

    # counter top (light maple) and its terracotta front edge
    top = a.mask(); ImageDraw.Draw(top).rectangle(a.P(-10, 572, W + 10, H + 10), fill=255)
    a.paint(top, a.grad(hexc('#EFDDBF'), hexc('#DCC09A'), 572, 820))
    rnd = random.Random(5)
    for i in range(24):
        y = 590 + i * 9.8 + rnd.uniform(-3, 3)
        pts = [(x, y + math.sin(x / rnd.uniform(90, 160) + i) * 3) for x in range(-10, W + 20, 40)]
        a.line(pts, (186, 140, 96, rnd.randint(16, 34)), rnd.uniform(1.2, 2.2))
    a.paint(a.m_rrect(-10, 570, W + 10, 580, 0), hexc('#F7E6CB'))
    a.paint(a.m_rrect(-10, 818, W + 10, H + 10, 0), a.grad(hexc('#C1693F'), hexc('#9E4F2C'), 818, 850))
    a.line([(-10, 818), (W + 10, 818)], (110, 56, 30, 200), 2)
    return a.save(os.path.join(out, 'backdrop.png'), (2048, int(round(850 * 2048 / 1840))))


# =========================================================================================== the counter's machines
def belt(out):
    """The conveyor belt (640 x 110): a steel frame, the dark rubber belt (its slats move in the game), a roller at
    each end."""
    W, H = 640, 110
    a = Art(W, H)
    F = a.layer()
    a.paint(a.m_rrect(0, 6, W, H - 2, 16), a.grad(hexc('#D7DCE0'), hexc('#A9B0B8'), 6, H), F)
    a.outline(F, 2)
    a.paint(a.m_rrect(14, 16, W - 14, 88, 10), a.grad(hexc('#5A5D68'), hexc('#3E4049'), 16, 88))
    for x in (26, W - 26):
        a.paint(a.m_ellipse(x, 52, 9, 34), (40, 42, 48, 160))
    a.line([(24, 20), (W - 24, 20)], (255, 255, 255, 50), 2)
    a.paint(a.m_rrect(10, 90, W - 10, 102, 4), (255, 255, 255, 90))
    a.save(os.path.join(out, 'belt.png'))


def scanner(out):
    """The scanner window set in the counter (170 x 80): a steel frame, dark glass with a fine grid, a little light."""
    W, H = 170, 80
    a = Art(W, H)
    F = a.layer()
    a.paint(a.m_rrect(0, 0, W, H, 14), a.grad(hexc('#E1E5E8'), hexc('#B4BBC2'), 0, H), F)
    a.outline(F, 2)
    a.paint(a.m_rrect(12, 10, W - 12, H - 12, 8), a.grad(hexc('#2D3B47'), hexc('#1D2730'), 10, H - 12))
    for i in range(1, 8):
        x = 12 + i * (W - 24) / 8
        a.line([(x, 12), (x, H - 14)], (120, 170, 200, 40), 1.2)
    for j in range(1, 4):
        y = 10 + j * (H - 22) / 4
        a.line([(14, y), (W - 14, y)], (120, 170, 200, 40), 1.2)
    a.line([(20, 16), (60, 14)], (255, 255, 255, 70), 3)
    a.paint(a.m_ellipse(W - 22, H - 6, 4, 3), hexc('#7FD18B'))
    a.save(os.path.join(out, 'scanner.png'))


def register(out):
    """The till (230 x 270): a screen on top (the game writes on it: 20..210 x 16..118), the receipt printer's slot,
    a little keypad and the base."""
    W, H = 230, 270
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_rrect(96, 130, 134, 170, 6), hexc('#9AA3AA'), L)                          # the neck
    a.paint(a.m_rrect(6, 4, W - 6, 130, 16), a.grad(hexc('#F7F1E6'), hexc('#E4DAC8'), 4, 130), L)
    a.paint(a.m_rrect(20, 16, W - 20, 118, 9), a.grad(hexc('#20343A'), hexc('#18272C'), 16, 118), L)
    a.paint(a.m_poly([(10, 168), (W - 10, 168), (W - 2, 262), (2, 262)]), a.grad(hexc('#F7F1E6'), hexc('#DCD0BC'), 168, 262), L)
    a.paint(a.m_rrect(2, 250, W - 2, 266, 6), hexc('#C46A3E'), L)
    a.outline(L, 2.2)
    a.line([(26, 22), (80, 20)], (255, 255, 255, 40), 3)
    # printer slot and keys
    a.paint(a.m_rrect(64, 176, 166, 186, 4), hexc('#4A4038'))
    keys = ['#E8DCCB'] * 9 + ['#E8A08A', '#E8DCCB', '#8FC59B']
    for i, col in enumerate(keys):
        r, c = divmod(i, 4)
        x, y = 40 + c * 40, 198 + r * 17
        a.paint(a.m_rrect(x, y, x + 30, y + 12, 3), hexc(col))
    a.save(os.path.join(out, 'register.png'))


def drawer(out):
    """The open cash drawer (700 x 170), seen from above: five trays (1, 2, 5, 10, 20, from the left: 14 + i * 136,
    126 wide) and the front with its handle."""
    W, H = 700, 170
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_rrect(0, 0, W, H - 26, 14), a.grad(hexc('#3D4148'), hexc('#2E3137'), 0, H), L)
    a.paint(a.m_rrect(-2, H - 40, W + 2, H, 10), a.grad(hexc('#E6DCCB'), hexc('#CBBDA6'), H - 40, H), L)
    a.outline(L, 2.2)
    for i in range(5):
        x = 14 + i * 136
        a.paint(a.m_rrect(x, 12, x + 126, H - 48, 9), a.grad(hexc('#5B606A'), hexc('#4B4F58'), 12, H - 48))
        a.line([(x + 8, 18), (x + 118, 18)], (255, 255, 255, 40), 2)
    a.paint(a.m_rrect(W / 2 - 60, H - 26, W / 2 + 60, H - 16, 5), hexc('#9A8C76'))
    a.save(os.path.join(out, 'drawer.png'))


def coin(out, name, face, rim):
    a = Art(60, 60)
    L = a.layer()
    a.paint(a.m_ellipse(30, 30, 28, 28), hexc(rim), L)
    a.paint(a.m_ellipse(30, 30, 22, 22), a.grad(hexc(face), hexc(rim), 8, 52), L)
    a.outline(L, 2)
    a.paint(a.minus(a.m_ellipse(30, 30, 24, 24), a.m_ellipse(30, 30, 22.5, 22.5)), (255, 255, 255, 120))
    a.line([(18, 20), (26, 14)], (255, 255, 255, 160), 3)
    a.save(os.path.join(out, name + '.png'))


def note(out):
    """A bank note (110 x 62), pale so the game can tint it by value and write the number on it."""
    a = Art(110, 62)
    L = a.layer()
    a.paint(a.m_rrect(2, 2, 108, 60, 6), hexc('#FBFAF4'), L)
    a.outline(L, 2)
    a.paint(a.minus(a.m_rrect(8, 8, 102, 54, 4), a.m_rrect(10, 10, 100, 52, 3)), (120, 110, 90, 90))
    a.paint(a.m_ellipse(28, 31, 13, 15), (120, 110, 90, 50))
    a.paint(a.m_ellipse(82, 31, 13, 15), (120, 110, 90, 50))
    a.save(os.path.join(out, 'note.png'))


def card_reader(out):
    """The card reader (84 x 124): a screen, keys and the contactless waves."""
    a = Art(84, 124)
    L = a.layer()
    a.paint(a.m_rrect(4, 4, 80, 120, 14), a.grad(hexc('#4C5560'), hexc('#353C45'), 4, 120), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(12, 12, 72, 48, 6), a.grad(hexc('#CFEBDD'), hexc('#A8D6C2'), 12, 48))
    for i in range(9):
        r, c = divmod(i, 3)
        a.paint(a.m_rrect(16 + c * 18, 58 + r * 14, 28 + c * 18, 66 + r * 14, 2), hexc('#C8CDD3'))
    for k, rad in enumerate((6, 11, 16)):
        m = a.minus(a.m_ellipse(42, 108, rad, rad), a.m_ellipse(42, 108, rad - 2, rad - 2))
        m = a.inter(m, a.m_rrect(42, 90, 70, 126, 0))
        a.paint(m, (255, 255, 255, 170))
    a.save(os.path.join(out, 'card_reader.png'))


def bank_card(out):
    a = Art(84, 54)
    L = a.layer()
    a.paint(a.m_rrect(2, 2, 82, 52, 7), a.grad(hexc('#7CC6BA'), hexc('#4E9C90'), 2, 52), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(12, 16, 28, 28, 3), hexc('#F2D38A'))
    a.paint(a.m_rrect(12, 38, 60, 42, 2), (255, 255, 255, 150))
    a.save(os.path.join(out, 'bank_card.png'))


def dish(out):
    """The change dish on the ledge (130 x 50)."""
    a = Art(130, 50)
    L = a.layer()
    a.paint(a.m_ellipse(65, 28, 62, 19), a.grad(hexc('#FFFFFF'), hexc('#E3D8C6'), 8, 48), L)
    a.outline(L, 2)
    a.paint(a.m_ellipse(65, 26, 48, 11), (232, 222, 206, 255))
    a.paint(a.minus(a.m_ellipse(65, 27, 56, 15), a.m_ellipse(65, 27, 53, 13)), hexc(TERRA, 170))
    a.save(os.path.join(out, 'dish.png'))


# =========================================================================================== packing
BAG_W, BAG_H = 160, 180       # the shopping bag: things go in between its back and its front


def bag(out):
    """The store's paper bag: bag_back (the inside, the handles) and bag_front (the front, the bag icon)."""
    a = Art(BAG_W, BAG_H)
    L = a.layer()
    for x in (44, 116):
        a.paint(a.minus(a.m_ellipse(x, 52, 22, 30), a.m_ellipse(x, 52, 16, 24)), hexc(TERRA_D), L)
    a.paint(a.m_poly([(16, 60), (144, 60), (148, 176), (12, 176)]), a.grad(hexc('#A85A33'), hexc('#8E4728'), 60, 176), L)
    a.outline(L, 2)
    a.save(os.path.join(out, 'bag_back.png'))
    a = Art(BAG_W, BAG_H)
    L = a.layer()
    a.paint(a.m_poly([(10, 96), (150, 96), (154, 176), (6, 176)]), a.grad(hexc('#D47B4C'), hexc('#B8633A'), 96, 176), L)
    a.paint(a.m_poly([(10, 96), (150, 96), (148, 104), (12, 104)]), hexc('#E2946A'), L)
    a.outline(L, 2)
    # the store's bag icon
    a.paint(a.minus(a.m_ellipse(80, 122, 10, 11), a.m_ellipse(80, 122, 6, 7)), (255, 248, 236, 240))
    a.paint(a.m_rrect(66, 124, 94, 152, 5), (255, 248, 236, 240))
    a.paint(a.m_ellipse(73, 131, 2, 2), hexc(TERRA)); a.paint(a.m_ellipse(87, 131, 2, 2), hexc(TERRA))
    a.save(os.path.join(out, 'bag_front.png'))


def crate(out):
    """The home delivery box (220 x 130): crate (the back and the inside) and crate_front (the front with a white label
    the game writes on: 50..170 x 70..104)."""
    W, H = 220, 130
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_poly([(8, 20), (W - 8, 20), (W - 20, 52), (20, 52)]), a.grad(hexc('#C99A66'), hexc('#B08050'), 20, 52), L)
    a.paint(a.m_poly([(4, 22), (24, 4), (60, 4), (36, 24)]), hexc('#D8AC78'), L)
    a.paint(a.m_poly([(W - 4, 22), (W - 24, 4), (W - 60, 4), (W - 36, 24)]), hexc('#D8AC78'), L)
    a.outline(L, 2)
    a.save(os.path.join(out, 'crate.png'))
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_poly([(8, 46), (W - 8, 46), (W - 12, H - 4), (12, H - 4)]), a.grad(hexc('#DDB07C'), hexc('#C08E5A'), 46, H), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(46, 66, W - 46, 108, 6), (255, 250, 240, 235))
    a.line([(16, 56), (W - 16, 56)], (150, 110, 70, 90), 2)
    a.save(os.path.join(out, 'crate_front.png'))


def tissue(out):
    """The wrapping station: a sheet of pink tissue paper on the counter (180 x 100)."""
    a = Art(180, 100)
    L = a.layer()
    a.paint(a.m_poly([(14, 22), (168, 8), (176, 82), (6, 94)]), a.grad(hexc('#FCE4E4'), hexc('#F4C9CC'), 8, 94), L)
    a.outline(L, 1.8)
    for k in range(5):
        a.line([(30 + k * 28, 20), (24 + k * 30, 84)], (226, 168, 176, 70), 1.6)
    # a roll of gold stickers in the corner
    a.paint(a.m_ellipse(156, 78, 13, 13), hexc('#E9C46A'))
    a.paint(a.m_ellipse(156, 78, 5, 5), hexc('#C89A3A'))
    a.save(os.path.join(out, 'tissue.png'))


def wrapped(out):
    """A fragile thing wrapped in tissue (130 x 120), tied with a gold sticker."""
    a = Art(130, 120)
    L = a.layer()
    body = a.union(a.m_ellipse(65, 78, 50, 38), a.m_poly([(40, 50), (90, 50), (76, 20), (54, 20)]), a.m_ellipse(65, 22, 16, 9))
    a.paint(body, a.grad(hexc('#FCE4E4'), hexc('#EDB9BE'), 10, 116), L)
    a.outline(L, 2)
    for k in range(6):
        x = 30 + k * 14
        a.line([(x, 56 + (k % 2) * 6), (x + 6, 108)], (220, 150, 160, 90), 1.6)
    a.line([(42, 48), (88, 48)], (220, 150, 160, 150), 2.4)
    a.paint(a.m_ellipse(65, 50, 11, 11), hexc('#E9C46A'))
    a.paint(a.m_ellipse(65, 50, 5, 5), hexc('#F6DF9E'))
    a.save(os.path.join(out, 'wrapped.png'))


def stamp(out):
    """The rubber stamp (80 x 110: the handle on top, the rubber at the bottom) and its ink pad (130 x 56)."""
    a = Art(80, 110)
    L = a.layer()
    a.paint(a.m_ellipse(40, 20, 18, 16), a.grad(hexc('#C98A55'), hexc('#9A6236'), 4, 36), L)
    a.paint(a.m_rrect(32, 30, 48, 66, 4), hexc('#B07A4A'), L)
    a.paint(a.m_rrect(8, 64, 72, 92, 6), a.grad(hexc('#D9D2C4'), hexc('#B7AE9C'), 64, 92), L)
    a.paint(a.m_rrect(10, 92, 70, 104, 3), hexc('#C2453A'), L)
    a.outline(L, 2)
    a.line([(30, 12), (40, 8)], (255, 255, 255, 140), 3)
    a.save(os.path.join(out, 'stamp.png'))
    a = Art(130, 56)
    L = a.layer()
    a.paint(a.m_rrect(2, 6, 128, 52, 10), a.grad(hexc('#5B6068'), hexc('#41454C'), 6, 52), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(14, 14, 116, 40, 6), a.grad(hexc('#D0574B'), hexc('#A8362D'), 14, 40))
    a.save(os.path.join(out, 'stamp_pad.png'))


def order_card(out):
    """A furniture order card (140 x 170): a terracotta band, a white space for the photo (the game puts the item's
    picture at 12..128 x 30..126) and a barcode at the bottom."""
    a = Art(140, 170)
    L = a.layer()
    a.paint(a.m_rrect(2, 2, 138, 168, 10), hexc('#FFFDF8'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(2, 2, 138, 24, 10), hexc(TERRA))
    a.paint(a.m_rrect(2, 14, 138, 24, 0), hexc(TERRA))
    a.paint(a.m_rrect(12, 30, 128, 126, 6), hexc('#F3ECE0'))
    rnd = random.Random(3)
    x = 22
    while x < 118:
        w = rnd.choice((1.6, 2.4, 3.4))
        a.paint(a.m_rrect(x, 134, x + w, 160, 0), (40, 36, 34, 230))
        x += w + rnd.choice((1.6, 2.2, 3))
    a.save(os.path.join(out, 'order_card.png'))


def receipt(out):
    """The receipt (96 x 150): paper with printed lines and a torn bottom."""
    a = Art(96, 150)
    L = a.layer()
    pts = [(4, 0), (92, 0), (92, 140)]
    for i in range(12, -1, -1):
        pts.append((4 + i * 88 / 12, 140 + (6 if i % 2 else 0)))
    a.paint(a.m_poly(pts), a.grad(hexc('#FFFFFF'), hexc('#F1EDE4'), 0, 150), L)
    a.outline(L, 1.8)
    for k in range(9):
        y = 18 + k * 12
        w = 70 if k not in (0, 7) else 46
        a.line([(14, y), (14 + w, y)], (150, 140, 128, 170 if k else 230), 2.2 if k else 3)
    a.line([(14, 128), (82, 128)], (90, 80, 70, 220), 3)
    a.save(os.path.join(out, 'receipt.png'))


# =========================================================================================== the store's own little goods
GOODS_W = GOODS_H = 120       # every drawn good shares this canvas, resting on its bottom edge, centred


def g_soap(a, L):
    a.paint(a.union(a.m_rrect(36, 36, 84, 116, 14), a.m_rrect(50, 20, 70, 40, 4)), a.grad(hexc('#8FD3A6'), hexc('#4FA874'), 20, 116), L)
    a.paint(a.m_rrect(46, 8, 74, 22, 5), hexc('#F7F1E6'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(42, 62, 78, 96, 6), (255, 255, 255, 220))
    a.paint(a.m_ellipse(60, 79, 9, 9), hexc('#7FC0E6'))
    a.paint(a.m_ellipse(52, 70, 4, 4), hexc('#BFE3F4'))
    a.line([(42, 44), (44, 100)], (255, 255, 255, 120), 4)


def g_brush(a, L):
    a.paint(a.m_rrect(14, 64, 106, 92, 12), a.grad(hexc('#D9A56B'), hexc('#B07A44'), 64, 92), L)
    a.paint(a.m_rrect(20, 90, 100, 112, 4), hexc('#F3E7C9'), L)
    a.outline(L, 2)
    for x in range(26, 98, 8):
        a.line([(x, 92), (x, 110)], (200, 180, 140, 160), 1.6)
    a.line([(22, 70), (70, 68)], (255, 255, 255, 110), 3)


def g_towels(a, L):
    for i, (col, stripe) in enumerate((('#F6F1E4', '#E08A75'), ('#F6F1E4', '#6FB8AC'))):
        y = 92 - i * 26
        a.paint(a.m_rrect(14 + i * 6, y, 106 - i * 6, y + 24, 8), hexc(col), L)
        for k in range(3):
            a.paint(a.m_rrect(14 + i * 6 + 12 + k * 30, y, 14 + i * 6 + 18 + k * 30, y + 24, 0), hexc(stripe), L)
    a.outline(L, 2)


def g_bulbs(a, L):
    a.paint(a.m_rrect(22, 30, 98, 116, 6), a.grad(hexc('#F7D56F'), hexc('#E8B947'), 30, 116), L)
    a.paint(a.m_poly([(22, 30), (98, 30), (90, 20), (30, 20)]), hexc('#FBE6A0'), L)
    a.outline(L, 2)
    a.paint(a.m_ellipse(60, 64, 16, 17), (255, 255, 255, 235))
    a.paint(a.m_rrect(52, 78, 68, 90, 3), hexc('#B9BDC2'))
    a.line([(30, 100), (90, 100)], (255, 255, 255, 140), 3)


def g_soil(a, L):
    a.paint(a.m_poly([(20, 30), (100, 30), (106, 116), (14, 116)]), a.grad(hexc('#8A6244'), hexc('#6B4A33'), 30, 116), L)
    a.paint(a.m_poly([(20, 30), (100, 30), (96, 18), (24, 18)]), hexc('#9C7353'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(32, 50, 88, 96, 8), (255, 248, 232, 230))
    a.paint(a.m_poly([(60, 88), (48, 66), (60, 58), (72, 66)]), hexc('#79B07A'))
    a.line([(60, 88), (60, 66)], hexc('#5A8E5C'), 2)


def g_mister(a, L):
    a.paint(a.m_rrect(38, 56, 82, 116, 14), a.grad(hexc('#BFE6DA', 230), hexc('#8CC9B8', 230), 56, 116), L)
    a.paint(a.m_rrect(50, 40, 70, 58, 3), hexc('#E7EEF0'), L)
    a.paint(a.m_poly([(44, 22), (80, 22), (82, 42), (40, 42)]), hexc('#F2A0A6'), L)
    a.paint(a.m_poly([(80, 26), (98, 30), (96, 36), (80, 36)]), hexc('#F2A0A6'), L)
    a.paint(a.m_poly([(52, 42), (60, 42), (56, 60), (48, 58)]), hexc('#E0868E'), L)
    a.outline(L, 2)
    a.line([(44, 64), (46, 106)], (255, 255, 255, 150), 4)
    a.paint(a.m_rrect(42, 84, 78, 92, 2), (255, 255, 255, 110))


def g_seeds(a, L):
    for i, (col, ang) in enumerate((('#F2B5A5', -10), ('#BFD8A8', 8))):
        cx = 48 + i * 24
        pts = [(-24, -40), (24, -40), (24, 40), (-24, 40)]
        r = math.radians(ang)
        pts = [(cx + x * math.cos(r) - y * math.sin(r), 76 + x * math.sin(r) + y * math.cos(r)) for x, y in pts]
        a.paint(a.m_poly(pts), hexc(col), L)
    a.outline(L, 2)
    a.paint(a.m_ellipse(72, 66, 11, 11), hexc('#F6C945'))
    a.paint(a.m_ellipse(72, 66, 5, 5), hexc('#9A6236'))
    a.paint(a.m_ellipse(46, 70, 9, 9), hexc('#E86F6A'))


def g_honey(a, L):
    a.paint(a.m_rrect(30, 44, 90, 116, 16), a.grad(hexc('#F6BF4F'), hexc('#D9902A'), 44, 116), L)
    a.paint(a.m_rrect(34, 30, 86, 46, 5), hexc('#E7EEF0'), L)
    a.paint(a.m_poly([(26, 30), (94, 30), (88, 16), (32, 16)]), hexc('#E99A86'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(40, 66, 80, 94, 6), (255, 248, 232, 235))
    a.paint(a.m_poly([(60, 72), (68, 77), (68, 85), (60, 90), (52, 85), (52, 77)]), hexc('#F2B33D'))
    a.line([(36, 52), (38, 106)], (255, 255, 255, 120), 4)


def g_tea(a, L):
    a.paint(a.m_rrect(20, 40, 100, 116, 6), a.grad(hexc('#86C6BB'), hexc('#5DA497'), 40, 116), L)
    a.paint(a.m_poly([(20, 40), (100, 40), (92, 28), (28, 28)]), hexc('#A6D8CE'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(32, 56, 88, 100, 6), (255, 248, 236, 235))
    a.paint(a.m_rrect(48, 72, 68, 90, 5), hexc('#C98A57'))
    a.paint(a.minus(a.m_ellipse(70, 80, 6, 6), a.m_ellipse(70, 80, 3, 3)), hexc('#C98A57'))


def g_biscuits(a, L):
    a.paint(a.m_rrect(16, 58, 104, 116, 18), a.grad(hexc('#8AA8D8'), hexc('#5E7FB8'), 58, 116), L)
    a.paint(a.m_ellipse(60, 58, 44, 14), hexc('#A9C1E6'), L)
    a.outline(L, 2)
    for k in range(5):
        a.paint(a.m_ellipse(28 + k * 16, 90, 5, 5), (255, 255, 255, 170))
    a.paint(a.m_ellipse(60, 56, 18, 6), hexc('#D9A56B'))


GOODS = {'soap': g_soap, 'brush': g_brush, 'towels': g_towels, 'bulbs': g_bulbs, 'soil': g_soil, 'mister': g_mister,
         'seeds': g_seeds, 'honey': g_honey, 'tea': g_tea, 'biscuits': g_biscuits}


def goods(out):
    for name, f in GOODS.items():
        a = Art(GOODS_W, GOODS_H, 2.5)
        L = a.layer()
        f(a, L)
        a.save(os.path.join(out, 'goods_' + name + '.png'))


def bits(out):
    coin(out, 'coin', '#F6D77A', '#D9A83A')
    coin(out, 'coin_silver', '#E9EDF0', '#AAB3BB')
    note(out)
    card_reader(out)
    bank_card(out)
    dish(out)


ASSETS = [belt, scanner, register, drawer, bits, bag, crate, tissue, wrapped, stamp, order_card, receipt, goods]


def mockup(out, dst):
    """The stage roughly as SidCheckout lays it out (design px), to judge the composition without Unity."""
    def load(n):
        return Image.open(os.path.join(out, n + '.png')).convert('RGBA')

    st = load('backdrop').resize((1840, 850), Image.LANCZOS)

    def put(n, x, y, w, h):
        im = load(n).resize((int(w), int(h)), Image.LANCZOS)
        st.alpha_composite(im, (int(x), int(y)))

    def putc(n, cx, cy, w, h):
        put(n, cx - w / 2, cy - h / 2, w, h)

    # same numbers as SidCheckout (centres)
    put('belt', 370, 590, 640, 110)
    for i, g in enumerate(('soap', 'towels', 'honey')):
        putc('goods_' + g, 470 + i * 150, 600, 120, 120)
    putc('order_card', 920, 588, 112, 136)
    putc('register', 1110, 435, 230, 270)
    putc('scanner', 1110, 641, 170, 80)
    putc('stamp_pad', 1280, 610, 130, 56)
    putc('stamp', 1300, 560, 80, 110)
    putc('tissue', 1285, 742, 180, 100)
    putc('wrapped', 1285, 712, 104, 96)
    putc('bag_back', 1425, 612, 160, 180)
    putc('goods_bulbs', 1425, 580, 90, 90)
    putc('bag_front', 1425, 612, 160, 180)
    putc('card_reader', 1540, 600, 84, 124)
    putc('crate', 1690, 700, 220, 130)
    putc('crate_front', 1690, 700, 220, 130)
    putc('dish', 1600, 478, 130, 50)
    putc('drawer', 730, 760, 700, 170)
    putc('hand', 960, 690, 88, 112) if os.path.exists(os.path.join(out, 'hand.png')) else None
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    st.save(dst)


def main():
    root = next((a for a in sys.argv[1:] if not a.startswith('--')), os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..')))
    out = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'Checkout')
    only = next((a.split('=', 1)[1].split(',') for a in sys.argv[1:] if a.startswith('--only=')), None)
    for f in [backdrop] + ASSETS:
        if only and f.__name__ not in only:
            continue
        if f is backdrop:
            f(out, root)
        else:
            f(out)
        print('drew', f.__name__)
    if '--preview' in sys.argv:
        dst = os.path.join(root, 'LocalToolData', 'CheckoutArt', 'mockup.png')
        mockup(out, dst)
        print('mockup', dst)


if __name__ == '__main__':
    main()
