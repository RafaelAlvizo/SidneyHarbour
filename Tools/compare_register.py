"""Compares the Registration screen render with the approved 1920 x 1080 frame.

    python Tools/compare_register.py <audit folder> <output folder>

The audit (SidRegisterScreenAudit) writes register-1920x1080-1920x1080.png; it is compared with Docs/register-screen/reference-1920x1080.png.
Writes register-diff.png (red = different by more than 24/255) and register-sidebyside.png (reference | implementation), and prints the
mean per-channel difference (0-255) for the whole frame and for named regions, plus, for every text / icon below, where its ink starts and
ends in the reference and in the implementation (offsets are implementation minus reference, in pixels).
Only the left half carries the form; the right half is the harbour picture, which is the same file in both.
"""
import os
import sys
from PIL import Image, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "register-screen", "reference-1920x1080.png")

REGIONS = {
    "form panel": (0, 0, 960, 1080), "back + title": (220, 60, 740, 245), "email": (220, 255, 740, 350), "password": (220, 355, 740, 445),
    "username": (220, 452, 740, 570), "country": (220, 578, 740, 670), "age notice": (220, 685, 740, 770), "newsletter": (220, 775, 740, 815),
    "create + terms": (220, 840, 740, 935), "sign in row": (280, 960, 700, 1025), "harbour": (960, 0, 1920, 1080),
}

# name: (box where the ink is, ink threshold)
INK = {
    "back text": ((250, 70, 335, 108), 60), "title 1": ((220, 135, 740, 182), 60), "title 2": ((220, 190, 740, 240), 60),
    "email label": ((220, 258, 500, 280), 60), "email text": ((240, 300, 500, 330), 40), "password label": ((220, 355, 500, 378), 60),
    "password text": ((240, 400, 640, 426), 40), "eye": ((680, 395, 720, 430), 60), "username label": ((220, 455, 500, 476), 60),
    "username text": ((240, 497, 500, 525), 40), "hint": ((220, 545, 500, 566), 40), "country label": ((220, 580, 500, 606), 60),
    "country text": ((240, 622, 500, 652), 40), "chevron": ((680, 624, 712, 648), 40), "notice icon": ((226, 686, 258, 716), 60),
    "notice text": ((260, 686, 720, 730), 60), "adult box": ((226, 738, 258, 768), 40), "adult text": ((262, 740, 700, 768), 60),
    "news box": ((226, 782, 258, 812), 40), "news text": ((262, 784, 700, 812), 60), "create text": ((300, 860, 660, 892), 120),
    "terms": ((240, 908, 720, 935), 40), "sign-in prompt": ((290, 980, 510, 1008), 60), "sign-in text": ((540, 982, 640, 1008), 60),
    "sign-in button": ((510, 962, 670, 1025), 60),
}


def mean_diff(a, b, box):
    d = ImageChops.difference(a.crop(box), b.crop(box)).convert("RGB")
    h = d.histogram()
    total = sum(sum(i * c for i, c in enumerate(h[k * 256:(k + 1) * 256])) for k in range(3))
    n = d.width * d.height * 3
    return total / n if n else 0


def ink_box(im, box, tol):
    c = im.crop(box); px = c.load(); w, h = c.size
    bg = px[0, 0]
    xs, ys = [], []
    for y in range(h):
        for x in range(w):
            p = px[x, y]
            if max(abs(a - b) for a, b in zip(p, bg)) > tol:
                xs.append(x); ys.append(y)
    if not xs:
        return None
    return (box[0] + min(xs), box[1] + min(ys), box[0] + max(xs), box[1] + max(ys))


def main():
    audit, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    cand = Image.open(os.path.join(audit, "register-1920x1080-1920x1080.png")).convert("RGB")
    ref = Image.open(REF).convert("RGB")
    print("== registration: mean difference %.2f / 255" % mean_diff(cand, ref, (0, 0, 1920, 1080)))
    for rn, box in REGIONS.items():
        print("   %-14s %.2f" % (rn, mean_diff(cand, ref, box)))
    diff = ImageChops.difference(cand, ref).convert("L").point(lambda v: 255 if v > 24 else 0)
    over = cand.copy(); over.paste((255, 0, 0), mask=diff)
    over.save(os.path.join(out, "register-diff.png"))
    sbs = Image.new("RGB", (960 * 2 + 20, 1080), (255, 255, 255))
    sbs.paste(ref.crop((0, 0, 960, 1080)), (0, 0)); sbs.paste(cand.crop((0, 0, 960, 1080)), (980, 0)); sbs.save(os.path.join(out, "register-sidebyside.png"))
    left = (0, 0, 960, 1080)
    share = sum(1 for v in diff.crop(left).getdata() if v) / (960 * 1080)
    print("   share of the form panel's pixels that differ by more than 24: %.2f%%" % (share * 100))
    print("   ink boxes (reference | implementation | offset x0,y0,x1,y1):")
    for item, (box, tol) in INK.items():
        r, c = ink_box(ref, box, tol), ink_box(cand, box, tol)
        if r is None or c is None:
            print("     %-16s ref=%s impl=%s" % (item, r, c)); continue
        print("     %-16s %-22s %-22s %+d,%+d,%+d,%+d" % (item, r, c, c[0] - r[0], c[1] - r[1], c[2] - r[2], c[3] - r[3]))


if __name__ == "__main__":
    main()
