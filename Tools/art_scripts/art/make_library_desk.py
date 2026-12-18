"""Sidney Library circulation desk art (the librarian job screen, SidLibraryDesk).

Same soft vector look as the coffee bar and the checkout (make_coffee_bar.py's Art helper): cream, honey wood, the
library's deep green, a thin brown outline.  Every picture is drawn in the desk's design pixels (its 1840 x 850 stage)
and saved at 2x (the backdrop at about 1.1x), into Assets/Sidney/Resources/LibraryDesk.  Words (titles, names, the
date stamp) are written by the game, not drawn here.

    python -B Tools/art_scripts/art/make_library_desk.py [repo root] [--preview] [--only=backdrop,books]

--preview also writes LocalToolData/LibraryDeskArt/mockup.png, the stage laid out roughly as SidLibraryDesk does.
"""
import math
import os
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_coffee_bar import Art, hexc, mix  # noqa: E402

GREEN = '#3F6B5C'
GREEN_D = '#2F5246'
HONEY = '#D9B07A'
SPINES = ['#E98B73', '#8DB596', '#6FA3D1', '#F2C46D', '#B49AD8', '#E7A9A0', '#7FBFB3', '#D98A5B', '#A8C5E0', '#C9D98A']


def books_row(a, x0, x1, base, rnd, layer, hmin=70, hmax=104, lean=True):
    """A row of book spines standing on a shelf (base = the shelf's top)."""
    x = x0
    while x < x1 - 14:
        w = rnd.uniform(14, 26)
        if x + w > x1:
            break
        h = rnd.uniform(hmin, hmax)
        col = hexc(rnd.choice(SPINES))
        if lean and rnd.random() < 0.08 and x + w + 26 < x1:
            # a leaning book
            pts = [(x + 4, base), (x + w + 4, base), (x + w + 26, base - h + 6), (x + 22, base - h)]
            a.paint(a.m_poly(pts), col, layer)
            x += w + 28
            continue
        a.paint(a.m_rrect(x, base - h, x + w, base, 2.5), a.grad(col, mix(col, (60, 40, 30, 255), 0.18), base - h, base), layer)
        a.paint(a.m_rrect(x + 2, base - h + 10, x + w - 2, base - h + 15, 1), (255, 255, 255, 120), layer)
        if rnd.random() < 0.5:
            a.paint(a.m_rrect(x + 2, base - 22, x + w - 2, base - 18, 1), (255, 255, 255, 90), layer)
        x += w + rnd.uniform(0.5, 2.5)


# =========================================================================================== the room
def backdrop(out):
    """The desk seen from the librarian's side: a green-panelled wall, a tall bookcase, the holds shelf (three books
    stand on it in the game, their name slips sticking up), the patron's archway (the reading room behind them) with
    its ledge, and the honey-wood desk top with its green front."""
    W, H = 1840, 850
    a = Art(W, H, 2048 / W)
    wall = a.mask(); ImageDraw.Draw(wall).rectangle((0, 0, *a.size), fill=255)
    a.paint(wall, a.grad(hexc('#E6EEE4'), hexc('#D4E0D3'), 0, 560))
    for x in range(0, W + 1, 120):
        a.line([(x, 0), (x, 520)], (150, 180, 160, 80), 2.5)
        a.line([(x + 6, 0), (x + 6, 520)], (255, 255, 255, 70), 2)
    for lx, ly in ((620, 110), (1180, 140)):
        g = a.m_ellipse(lx, ly, 330, 230).filter(ImageFilter.GaussianBlur(70 * a.k))
        a.paint(g, (255, 238, 200, 120))
    # green wainscot above the desk
    a.paint(a.m_rrect(-10, 520, W + 10, 575, 0), a.grad(hexc('#4E7E6D'), hexc(GREEN_D), 520, 575))
    for x in range(0, W, 46):
        a.line([(x, 524), (x, 571)], (30, 60, 50, 110), 2)

    # the tall bookcase (380..860 x 40..452)
    rnd = random.Random(11)
    case = a.layer()
    a.paint(a.m_rrect(380, 40, 860, 452, 10), a.grad(hexc('#B98456'), hexc('#94633F'), 40, 452), case)
    a.outline(case, 2.4)
    a.paint(a.m_rrect(396, 56, 844, 440, 6), hexc('#6E4A31'))
    bk = a.layer()
    for base in (140, 238, 336, 434):
        books_row(a, 402, 838, base, rnd, bk, 62, 86)
    a.outline(bk, 1.6)
    sh = a.layer()
    for base in (140, 238, 336):
        a.paint(a.m_rrect(392, base, 848, base + 12, 3), a.grad(hexc('#C99464'), hexc('#A7714A'), base, base + 12), sh)
    a.outline(sh, 1.8)
    # a little lamp on top of the case
    L = a.layer()
    a.paint(a.m_rrect(590, 22, 600, 40, 2), hexc('#8C6A4A'), L)
    a.paint(a.m_poly([(566, 24), (624, 24), (612, -4), (578, -4)]), a.grad(hexc('#F3D38E'), hexc('#E2B25E'), -4, 24), L)
    a.outline(L, 2)

    # the holds shelf (books stand on its top at y 330, 900..1260) and its plaque (the game writes "Holds")
    H1 = a.layer()
    a.paint(a.m_rrect(892, 330, 1268, 346, 5), a.grad(hexc('#C99464'), hexc('#A7714A'), 330, 346), H1)
    for bx in (930, 1230):
        a.paint(a.m_poly([(bx - 10, 346), (bx + 10, 346), (bx + 4, 370), (bx - 4, 370)]), hexc('#8C5D3D'), H1)
    a.paint(a.m_rrect(1010, 108, 1150, 150, 10), a.grad(hexc('#4E7E6D'), hexc(GREEN_D), 108, 150), H1)
    a.outline(H1, 2)
    a.line([(1040, 108), (1080, 92), (1120, 108)], (120, 90, 60, 200), 2)
    a.paint(a.m_ellipse(1080, 92, 4, 4), hexc('#B98456'))
    # a potted plant at the left of the holds shelf? no: a framed print on the right of the wall
    F = a.layer()
    a.paint(a.m_rrect(1300, 70, 1440, 200, 6), hexc('#B98456'), F)
    a.outline(F, 2)
    a.paint(a.m_rrect(1312, 82, 1428, 188, 3), a.grad(hexc('#CFE3EC'), hexc('#F3E3C6'), 82, 188))
    a.paint(a.m_poly([(1312, 170), (1350, 130), (1380, 156), (1400, 140), (1428, 170), (1428, 188), (1312, 188)]), hexc('#8DB596'))
    a.paint(a.m_ellipse(1396, 108, 10, 10), hexc('#F2C46D'))

    # the patron's archway: the reading room behind them
    WX0, WY0, WX1, WY1 = 1500, 30, 1810, 500
    win = a.layer()
    a.paint(a.m_rrect(WX0, WY0, WX1, WY1, 34), a.grad(hexc('#B98456'), hexc('#94633F'), WY0, WY1), win)
    a.outline(win, 2.4)
    gx0, gy0, gx1, gy1 = WX0 + 18, WY0 + 18, WX1 - 18, WY1 - 18
    glass = a.m_rrect(gx0, gy0, gx1, gy1, 24)
    a.paint(glass, a.grad(hexc('#F6F1E4'), hexc('#E9E0CB'), gy0, gy1))
    fl = a.layer()
    a.paint(a.m_rrect(gx0, 320, gx1, gy1, 0), a.grad(hexc('#C9A77E'), hexc('#B48F66'), 320, gy1), fl)
    r2 = random.Random(3)
    for x0 in (gx0 + 6, gx0 + 150):
        a.paint(a.m_rrect(x0, 120, x0 + 120, 322, 4), hexc('#8E6446'), fl)
        for base in (186, 254, 322):
            books_row(a, x0 + 6, x0 + 114, base - 4, r2, fl, 40, 56, lean=False)
    a.paint(a.m_ellipse(gx1 - 22, 150, 16, 16), (255, 230, 170, 255), fl)
    fl.putalpha(Image.eval(fl.getchannel('A'), lambda v: v * 150 // 255))
    fl.putalpha(ImageChops.multiply(fl.getchannel('A'), glass))
    a.img.alpha_composite(fl)
    sill = a.layer()
    a.paint(a.m_rrect(WX0 - 20, 510, WX1 + 20, 534, 7), a.grad(hexc('#B98456'), hexc('#94633F'), 510, 534), sill)
    a.paint(a.m_rrect(WX0 - 24, 486, WX1 + 24, 516, 9), a.grad(hexc('#DDAE7E'), hexc('#C38E5E'), 486, 516), sill)
    a.outline(sill, 2)
    a.line([(WX0 - 8, 492), (WX1 + 8, 492)], (255, 236, 205, 150), 2.5)

    # desk top (honey wood) and its green front edge
    top = a.mask(); ImageDraw.Draw(top).rectangle(a.P(-10, 572, W + 10, H + 10), fill=255)
    a.paint(top, a.grad(hexc('#E9CDA0'), hexc('#D4B07E'), 572, 820))
    rnd = random.Random(5)
    for i in range(24):
        y = 590 + i * 9.8 + rnd.uniform(-3, 3)
        pts = [(x, y + math.sin(x / rnd.uniform(90, 160) + i) * 3) for x in range(-10, W + 20, 40)]
        a.line(pts, (170, 120, 72, rnd.randint(16, 34)), rnd.uniform(1.2, 2.2))
    a.paint(a.m_rrect(-10, 570, W + 10, 580, 0), hexc('#F4E0BC'))
    # a green leather blotter in the middle of the desk (where books are handled)
    a.paint(a.m_rrect(690, 604, 1030, 800, 14), a.grad(hexc('#5F8E7C'), hexc('#4A7565'), 604, 800))
    a.paint(a.minus(a.m_rrect(698, 612, 1022, 792, 10), a.m_rrect(701, 615, 1019, 789, 8)), (255, 240, 210, 110))
    a.paint(a.m_rrect(-10, 818, W + 10, H + 10, 0), a.grad(hexc('#4E7E6D'), hexc(GREEN_D), 818, 850))
    a.line([(-10, 818), (W + 10, 818)], (30, 55, 45, 200), 2)
    return a.save(os.path.join(out, 'backdrop.png'), (2048, int(round(850 * 2048 / 1840))))


# =========================================================================================== books
BOOK_W, BOOK_H = 120, 156
LABEL = (16, 22, 104, 66)      # the cover's title label: the game writes the title there


def cover(a, L, c0, c1):
    a.paint(a.m_rrect(4, 4, BOOK_W - 2, BOOK_H - 2, 6), a.grad(hexc(c0), hexc(c1), 4, BOOK_H), L)
    a.paint(a.m_rrect(4, 4, 16, BOOK_H - 2, 4), (0, 0, 0, 40), L)          # the spine's hinge
    a.outline(L, 2.2)
    a.line([(18, 10), (18, BOOK_H - 8)], (255, 255, 255, 60), 2)
    a.paint(a.m_rrect(*LABEL, 6), (255, 251, 240, 240))
    a.paint(a.minus(a.m_rrect(LABEL[0] + 3, LABEL[1] + 3, LABEL[2] - 3, LABEL[3] - 3, 4),
                    a.m_rrect(LABEL[0] + 4.5, LABEL[1] + 4.5, LABEL[2] - 4.5, LABEL[3] - 4.5, 3)), (150, 120, 90, 90))


def m_quilt(a):
    cols = ['#F2C46D', '#E98B73', '#FFF3DD', '#7FBFB3']
    for r in range(3):
        for c in range(4):
            x, y = 26 + c * 19, 78 + r * 19
            a.paint(a.m_rrect(x, y, x + 17, y + 17, 2), hexc(cols[(r + c) % 4]))
    for k in range(3):
        a.line([(24 + k * 30, 140), (38 + k * 30, 134), (52 + k * 30, 140)], (255, 255, 255, 170), 3)


def m_lights(a):
    a.paint(a.m_rrect(20, 122, 112, 150, 0), (30, 40, 70, 120))
    for x, h in ((36, 52), (66, 62), (96, 48)):
        a.paint(a.m_rrect(x - 2, 140 - h, x + 2, 140, 1), hexc('#2A2F45'))
        g = a.m_ellipse(x, 140 - h, 12, 12).filter(ImageFilter.GaussianBlur(5 * a.k))
        a.paint(g, (255, 220, 130, 220))
        a.paint(a.m_ellipse(x, 140 - h, 5, 5), hexc('#FFE9A8'))
    a.paint(a.m_ellipse(94, 84, 7, 7), hexc('#FFF3D0'))


def m_knots(a):
    pts = [(24, 110), (40, 92), (60, 104), (60, 124), (44, 132), (40, 112), (64, 96), (88, 104), (98, 124)]
    a.line(pts, hexc('#F3E2BF'), 7)
    a.line(pts, (180, 140, 90, 200), 2)
    for x in range(22, 104, 14):
        a.line([(x, 138), (x + 7, 146), (x + 14, 138)], (255, 255, 255, 150), 2)


def m_peas(a):
    for cx, cy, col in ((40, 100, '#F7B5C8'), (72, 92, '#C9A7E8'), (58, 124, '#FFFFFF'), (90, 120, '#F49AB1')):
        for k in range(4):
            ang = k * math.pi / 2 + 0.4
            a.paint(a.m_ellipse(cx + math.cos(ang) * 7, cy + math.sin(ang) * 7, 8, 7), hexc(col))
        a.paint(a.m_ellipse(cx, cy, 3.5, 3.5), hexc('#F2C46D'))
    a.line([(30, 146), (50, 130), (66, 140), (92, 132)], hexc('#5E9C66'), 3)


def m_cat(a):
    a.paint(a.m_poly([(86, 146), (96, 80), (104, 80), (110, 146)]), hexc('#FFFFFF'))
    for y in (96, 116):
        a.paint(a.m_rrect(90, y, 106, y + 8, 0), hexc('#E98B73'))
    a.paint(a.m_rrect(92, 72, 108, 82, 2), hexc('#3E3A33'))
    a.paint(a.m_ellipse(46, 130, 20, 14), hexc('#3E3A33'))
    a.paint(a.m_ellipse(40, 110, 11, 10), hexc('#3E3A33'))
    a.paint(a.m_poly([(31, 104), (34, 92), (39, 102)]), hexc('#3E3A33'))
    a.paint(a.m_poly([(42, 102), (47, 92), (49, 104)]), hexc('#3E3A33'))
    a.line([(64, 136), (72, 124), (70, 112)], hexc('#3E3A33'), 4)


def m_stitches(a):
    a.line([(26, 140), (100, 84)], hexc('#DADDE2'), 4)
    a.paint(a.minus(a.m_ellipse(98, 86, 6, 4), a.m_ellipse(98, 86, 3, 1.5)), hexc('#DADDE2'))
    pts = [(96, 88), (80, 110), (60, 100), (48, 120), (30, 112)]
    a.line(pts, hexc('#E98B73'), 2.5)
    for x in range(30, 100, 12):
        a.line([(x, 146), (x + 6, 146)], (255, 255, 255, 190), 2)


def m_pools(a):
    star = []
    for k in range(10):
        r = 22 if k % 2 == 0 else 9
        ang = -math.pi / 2 + k * math.pi / 5
        star.append((60 + math.cos(ang) * r, 110 + math.sin(ang) * r))
    a.paint(a.m_poly(star), hexc('#F2A07B'))
    for cx, cy, rr in ((28, 136, 6), (94, 132, 8), (96, 88, 4)):
        a.paint(a.m_ellipse(cx, cy, rr, rr * 0.8), (255, 255, 255, 140))


def m_picnic(a):
    a.paint(a.m_rrect(30, 104, 92, 140, 6), hexc('#C98A57'))
    for y in (112, 122, 132):
        a.line([(32, y), (90, y)], (120, 80, 40, 140), 2)
    a.paint(a.minus(a.m_ellipse(61, 104, 24, 18), a.m_ellipse(61, 104, 19, 13)), hexc('#A8703F'))
    a.paint(a.m_rrect(20, 140, 104, 148, 2), (255, 255, 255, 150))
    a.paint(a.m_ellipse(98, 92, 7, 7), hexc('#E2493F'))


def m_patch(a):
    a.paint(a.m_rrect(32, 90, 52, 140, 3), hexc('#F6EBD8'))
    a.paint(a.m_rrect(28, 88, 56, 94, 2), hexc('#A8703F'))
    a.paint(a.m_rrect(28, 136, 56, 142, 2), hexc('#A8703F'))
    a.paint(a.m_rrect(34, 98, 50, 132, 2), hexc('#E98B73'))
    for r in range(2):
        for c in range(2):
            a.paint(a.m_rrect(64 + c * 18, 96 + r * 18, 80 + c * 18, 112 + r * 18, 2), hexc(['#7FBFB3', '#FFF3DD', '#B49AD8', '#FFFFFF'][r * 2 + c]))


BOOKS = {
    'quilt': ('#7FBFB3', '#5E9E93', m_quilt), 'lights': ('#4B5785', '#33395E', m_lights),
    'knots': ('#6FA3D1', '#4E82B2', m_knots), 'peas': ('#F2B8C6', '#DC94A8', m_peas),
    'cat': ('#F2C46D', '#D9A54B', m_cat), 'stitches': ('#B49AD8', '#9579C0', m_stitches),
    'pools': ('#5FB3B3', '#3F9393', m_pools), 'picnic': ('#E98B73', '#CF6F57', m_picnic),
    'patch': ('#D9B44A', '#BE9733', m_patch),
}


def books(out):
    for key, (c0, c1, motif) in BOOKS.items():
        a = Art(BOOK_W, BOOK_H)
        L = a.layer()
        cover(a, L, c0, c1)
        motif(a)
        a.save(os.path.join(out, 'book_' + key + '.png'))


def book_open(out):
    """An open book (260 x 170): text lines on the left page, the due-date slip on the right (its ruled box at 150..242 x
    34..150; the game stamps the date there)."""
    a = Art(260, 170)
    L = a.layer()
    a.paint(a.m_rrect(2, 10, 258, 168, 8), hexc('#7FBFB3'), L)                  # the cover under the pages
    a.paint(a.m_poly([(10, 14), (128, 22), (128, 160), (10, 154)]), hexc('#FFFBF1'), L)
    a.paint(a.m_poly([(132, 22), (250, 14), (250, 154), (132, 160)]), hexc('#FFFBF1'), L)
    a.outline(L, 2)
    a.line([(130, 22), (130, 160)], (150, 120, 90, 150), 2)
    for k in range(8):
        y = 38 + k * 14
        a.line([(24, y), (114, y + 2)], (150, 140, 120, 110), 2)
    a.paint(a.m_rrect(146, 30, 244, 152, 4), hexc('#F4E9CC'))
    a.paint(a.m_rrect(146, 30, 244, 50, 4), hexc('#E8C98E'))
    for k in range(1, 6):
        a.line([(150, 50 + k * 17), (240, 50 + k * 17)], (180, 150, 110, 120), 1.4)
    a.line([(196, 50), (196, 148)], (180, 150, 110, 120), 1.4)
    a.save(os.path.join(out, 'book_open.png'))


def spine(out):
    """A book standing on the returns cart (26 x 104), pale so the game can tint it with the book's colour."""
    a = Art(26, 104)
    L = a.layer()
    a.paint(a.m_rrect(2, 2, 24, 102, 3), a.grad(hexc('#FFFFFF'), hexc('#E2E2E2'), 2, 102), L)
    a.outline(L, 1.8)
    a.paint(a.m_rrect(4, 14, 22, 19, 1), (120, 110, 100, 90))
    a.paint(a.m_rrect(4, 84, 22, 89, 1), (120, 110, 100, 90))
    a.save(os.path.join(out, 'spine.png'))


def slip(out):
    """A hold slip sticking up out of a book (72 x 46): the game writes the borrower's name on it."""
    a = Art(72, 46)
    L = a.layer()
    a.paint(a.m_poly([(4, 4), (68, 2), (70, 44), (6, 44)]), hexc('#FFF6D8'), L)
    a.outline(L, 1.8)
    a.paint(a.m_rrect(8, 6, 64, 10, 1), hexc('#E98B73', 200))
    a.save(os.path.join(out, 'slip.png'))


# =========================================================================================== cards and machines
CARD_W, CARD_H = 150, 94


def card(out, name, blank):
    """A library card (150 x 94): the library's green band (the game writes "Sidney Library"), a photo box at 10..54 x
    26..82, the name line at 62..142 x 34..58, a barcode.  The blank one has nothing printed yet."""
    a = Art(CARD_W, CARD_H)
    L = a.layer()
    a.paint(a.m_rrect(2, 2, CARD_W - 2, CARD_H - 2, 9), hexc('#FFFBF1') if not blank else hexc('#F7F4EC'), L)
    a.outline(L, 2)
    if not blank:
        a.paint(a.inter(a.m_rrect(2, 2, CARD_W - 2, CARD_H - 2, 9), a.m_rrect(0, 0, CARD_W, 22, 0)), hexc(GREEN))
        a.paint(a.m_rrect(10, 26, 54, 84, 5), hexc('#DCE7DE'))
        a.paint(a.m_rrect(62, 60, 142, 62, 1), (150, 140, 120, 120))
        for k in range(22):
            w = 1.4 if k % 3 else 2.6
            a.paint(a.m_rrect(64 + k * 3.5, 68, 64 + k * 3.5 + w, 84, 0), hexc('#3E3A33'))
    else:
        a.paint(a.inter(a.m_rrect(2, 2, CARD_W - 2, CARD_H - 2, 9), a.m_rrect(0, 0, CARD_W, 22, 0)), hexc('#BFD3C6'))
        a.paint(a.minus(a.m_rrect(10, 26, 54, 84, 5), a.m_rrect(12, 28, 52, 82, 4)), (150, 160, 150, 120))
    a.save(os.path.join(out, name + '.png'))


def card_stack(out):
    """The stack of blank cards (150 x 64), seen from the front."""
    a = Art(150, 64)
    L = a.layer()
    for k in range(5):
        y = 46 - k * 8
        a.paint(a.m_rrect(4 + (k % 2) * 3, y, 146 - ((k + 1) % 2) * 3, y + 16, 5), hexc('#F7F4EC') if k < 4 else hexc('#BFD3C6'), L)
    a.outline(L, 1.8)
    for k in range(4):
        y = 46 - k * 8
        a.line([(10, y + 12), (140, y + 12)], (190, 180, 160, 120), 1.4)
    a.save(os.path.join(out, 'card_stack.png'))


def printer(out):
    """The card printer (220 x 150): a slot on top (cards go in at 50..170 x 8..20) and the tray at its front, where the
    printed card comes out."""
    W, H = 220, 150
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_rrect(8, 16, W - 8, H - 20, 18), a.grad(hexc('#F7F1E6'), hexc('#DCD0BC'), 16, H - 20), L)
    a.paint(a.m_rrect(2, H - 30, W - 2, H - 4, 10), a.grad(hexc('#5F8E7C'), hexc('#4A7565'), H - 30, H - 4), L)
    a.outline(L, 2.2)
    a.paint(a.m_rrect(50, 8, 170, 24, 6), hexc('#3E3A33'))
    a.paint(a.m_rrect(54, 12, 166, 16, 2), (255, 255, 255, 40))
    a.paint(a.m_rrect(40, H - 54, 180, H - 44, 4), hexc('#4A4038'))
    a.paint(a.m_ellipse(W - 30, 44, 6, 6), hexc('#7FD18B'))
    a.paint(a.m_rrect(24, 38, 90, 46, 3), (150, 140, 120, 90))
    a.line([(20, 24), (70, 22)], (255, 255, 255, 120), 3)
    a.save(os.path.join(out, 'printer.png'))


def wand(out):
    """The handheld scanner (64 x 150): a head with its red window at the top, the grip below."""
    W, H = 64, 150
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_rrect(4, 4, W - 4, 52, 14), a.grad(hexc('#5A6270'), hexc('#3E4552'), 4, 52), L)
    a.paint(a.m_poly([(16, 46), (W - 16, 46), (W - 20, H - 6), (20, H - 6)]), a.grad(hexc('#4C5560'), hexc('#353C45'), 46, H), L)
    a.outline(L, 2.2)
    a.paint(a.m_rrect(12, 10, W - 12, 24, 5), hexc('#FF6A5E'))
    a.paint(a.m_rrect(14, 12, W - 30, 15, 2), (255, 255, 255, 120))
    a.paint(a.m_ellipse(W / 2, 64, 8, 5), hexc('#8FC59B'))
    for y in range(84, 136, 10):
        a.line([(24, y), (W - 24, y)], (255, 255, 255, 40), 2)
    a.save(os.path.join(out, 'wand.png'))


def cradle(out):
    a = Art(100, 46)
    L = a.layer()
    a.paint(a.m_rrect(4, 14, 96, 42, 10), a.grad(hexc('#4C5560'), hexc('#353C45'), 14, 42), L)
    a.paint(a.m_rrect(28, 4, 72, 22, 6), hexc('#5A6270'), L)
    a.outline(L, 2)
    a.paint(a.m_rrect(34, 8, 66, 14, 3), (20, 20, 25, 200))
    a.save(os.path.join(out, 'cradle.png'))


def monitor(out):
    """The desk's computer (240 x 230): the screen (the game writes on it: 18..222 x 16..150), the stand and base."""
    W, H = 240, 230
    a = Art(W, H)
    L = a.layer()
    a.paint(a.m_rrect(104, 162, 136, 206, 6), hexc('#9AA3AA'), L)
    a.paint(a.m_rrect(60, 200, 180, 224, 10), a.grad(hexc('#F7F1E6'), hexc('#DCD0BC'), 200, 224), L)
    a.paint(a.m_rrect(4, 4, W - 4, 166, 16), a.grad(hexc('#F7F1E6'), hexc('#E4DAC8'), 4, 166), L)
    a.paint(a.m_rrect(18, 16, W - 18, 150, 9), a.grad(hexc('#1F3A33'), hexc('#162A25'), 16, 150), L)
    a.outline(L, 2.2)
    a.line([(26, 22), (90, 20)], (255, 255, 255, 40), 3)
    a.paint(a.m_ellipse(W / 2, 158, 3, 3), hexc('#7FD18B'))
    a.save(os.path.join(out, 'monitor.png'))


def cart(out):
    """The returns cart (290 x 280): three shelves (books stand on y 80, 170 and 258), each with a plate on its front
    edge for the section's name (the game writes it), and wheels."""
    W, H = 290, 280
    a = Art(W, H)
    L = a.layer()
    for x in (8, W - 20):
        a.paint(a.m_rrect(x, 6, x + 12, H - 26, 4), a.grad(hexc('#B98456'), hexc('#94633F'), 6, H), L)
    for y in (80, 170, 258):
        a.paint(a.m_rrect(2, y, W - 2, y + 14, 4), a.grad(hexc('#D9A878'), hexc('#B98456'), y, y + 14), L)
    a.outline(L, 2.2)
    for x in (30, W - 30):
        a.paint(a.m_ellipse(x, H - 12, 11, 11), hexc('#3E3A33'))
        a.paint(a.m_ellipse(x, H - 12, 4, 4), hexc('#9AA3AA'))
    a.save(os.path.join(out, 'cart.png'))


def bell(out):
    """The service bell on the ledge (70 x 56)."""
    a = Art(70, 56)
    L = a.layer()
    a.paint(a.m_rrect(4, 42, 66, 52, 4), hexc('#8C5D3D'), L)
    a.paint(a.inter(a.m_ellipse(35, 44, 26, 28), a.m_rrect(0, 0, 70, 44, 0)), a.grad(hexc('#F6D77A'), hexc('#D9A83A'), 16, 44), L)
    a.paint(a.m_rrect(32, 8, 38, 18, 2), hexc('#D9A83A'), L)
    a.outline(L, 2)
    a.line([(22, 30), (28, 22)], (255, 255, 255, 170), 3)
    a.save(os.path.join(out, 'bell.png'))


ASSETS = [books, book_open, spine, slip, lambda out: (card(out, 'card', False), card(out, 'card_blank', True)), card_stack,
          printer, wand, cradle, monitor, cart, bell]
ASSETS[4].__name__ = 'cards'


def mockup(out, dst, root):
    """The stage roughly as SidLibraryDesk lays it out (design px, centres), to judge the composition without Unity."""
    def load(n, folder=None):
        return Image.open(os.path.join(folder or out, n + '.png')).convert('RGBA')

    st = load('backdrop').resize((1840, 850), Image.LANCZOS)

    def putc(n, cx, cy, w, h, folder=None):
        im = load(n, folder).resize((int(w), int(h)), Image.LANCZOS)
        st.alpha_composite(im, (int(cx - w / 2), int(cy - h / 2)))

    chk = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'Checkout')
    for i, k in enumerate(('quilt', 'cat', 'peas')):
        putc('book_' + k, 990 + i * 120, 265, 90, 117)
        putc('slip', 990 + i * 120, 200, 60, 38)
    putc('printer', 500, 640, 220, 150)
    putc('card_stack', 500, 770, 150, 64)
    putc('card', 610, 735, 130, 82)
    putc('book_knots', 790, 690, 120, 156)
    putc('book_lights', 935, 690, 120, 156)
    putc('cradle', 1100, 765, 100, 46)
    putc('wand', 1100, 700, 64, 150)
    putc('monitor', 1300, 466, 240, 230)
    putc('stamp_pad', 1250, 775, 120, 52, chk)
    putc('stamp', 1250, 712, 80, 110, chk)
    putc('cart', 1385, 700, 290, 280) if False else putc('cart', 1665, 702, 290, 280)
    for i, c in enumerate(('#E98B73', '#8DB596', '#6FA3D1')):
        sp = load('spine').resize((24, 96))
        st.alpha_composite(sp, (int(1560 + i * 30), int(562 + 80 - 96)))
    putc('bell', 1560, 470, 70, 56)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    st.save(dst)


def main():
    root = next((a for a in sys.argv[1:] if not a.startswith('--')), os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..')))
    out = os.path.join(root, 'Assets', 'Sidney', 'Resources', 'LibraryDesk')
    os.makedirs(out, exist_ok=True)
    only = next((a.split('=', 1)[1].split(',') for a in sys.argv[1:] if a.startswith('--only=')), None)
    for f in [backdrop] + ASSETS:
        if only and f.__name__ not in only:
            continue
        f(out)
        print('drew', f.__name__)
    if '--preview' in sys.argv:
        dst = os.path.join(root, 'LocalToolData', 'LibraryDeskArt', 'mockup.png')
        mockup(out, dst, root)
        print('mockup', dst)


if __name__ == '__main__':
    main()
