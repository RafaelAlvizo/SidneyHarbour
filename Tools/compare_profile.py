"""Compares renderings of the My Profile screen with the approved reference frames.

    python Tools/compare_profile.py <audit folder> <output folder>

The audit (SidProfileScreenAudit) writes profile-1920x1080.png, edit-1920x1080.png and more-1920x1080.png; they are compared with
Docs/profile-screen/reference/frame-profile.jpg, frame-edit-profile.jpg and frame-more-options.jpg.  For each pair it writes
<name>-diff.png (red = different by more than 24/255), <name>-sidebyside.png (reference | implementation) and prints the mean per-channel
difference (0-255) for the whole frame and for named regions, plus, for every text / icon in the table below, where its ink starts and ends
in the reference and in the implementation (the offsets are implementation minus reference, in pixels).  JPEG noise in the references keeps
the mean from reaching 0: an identical picture compared with the reference's own JPEG re-encoded scores about 1.
"""
import os
import sys
from PIL import Image, ImageChops

HERE = os.path.dirname(os.path.abspath(__file__))
REF = os.path.join(HERE, "..", "Docs", "profile-screen", "reference")

PAIRS = [
    ("profile", "profile-1920x1080.png", "frame-profile.jpg"),
    ("edit", "edit-1920x1080.png", "frame-edit-profile.jpg"),
    ("more", "more-1920x1080.png", "frame-more-options.jpg"),
]

REGIONS = {
    "profile": {
        "card + bar": (370, 0, 1550, 960), "buttons": (390, 60, 1530, 135), "band": (398, 173, 1522, 282), "portrait": (440, 305, 800, 660),
        "name + about": (820, 330, 1470, 560), "facts": (820, 565, 1470, 640), "lower row": (470, 815, 900, 885), "stamp": (1240, 670, 1510, 940),
        "balance chip": (1590, 70, 1870, 152), "backdrop": (0, 0, 360, 1080),
    },
    "edit": {"modal": (678, 205, 1242, 734), "fields": (705, 325, 1215, 610), "buttons": (705, 640, 1215, 705), "title + cross": (700, 230, 1220, 295), "dimmed page": (370, 0, 1550, 200)},
    "more": {"modal": (686, 249, 1256, 689), "buttons": (765, 360, 1180, 660), "title + cross": (700, 270, 1240, 340), "dimmed page": (370, 0, 1550, 200)},
}

# name: (frame, box where the ink is, ink threshold)
INK = {
    "profile": {
        "name": ((800, 330, 1300, 390), 60), "dash 1": ((800, 395, 1500, 415), 8), "about me": ((800, 430, 1500, 460), 50), "bio line 1": ((800, 462, 1500, 492), 60),
        "bio line 2": ((800, 494, 1500, 524), 60), "dash 2": ((800, 535, 1500, 555), 8), "since label": ((800, 570, 1010, 596), 50), "since value": ((800, 600, 1010, 632), 60),
        "friends label": ((1020, 570, 1140, 596), 50), "friends value": ((1020, 600, 1140, 632), 60), "nationality label": ((1140, 570, 1340, 596), 50),
        "nationality value": ((1140, 600, 1340, 632), 60), "flag": ((1380, 580, 1480, 650), 30), "portrait frame": ((440, 305, 800, 660), 30),
        "band title": ((600, 200, 1300, 260), 60), "stamp": ((1230, 680, 1500, 930), 20), "lower since label": ((460, 820, 720, 845), 50),
        "lower since value": ((460, 850, 720, 885), 60), "houses label": ((730, 820, 900, 845), 50), "houses value": ((730, 850, 900, 885), 60),
        "back text+arrow": ((430, 80, 545, 112), 60), "edit text": ((1160, 80, 1320, 112), 60), "more text": ((1370, 80, 1510, 112), 60),
        "coin icon": ((1612, 90, 1664, 135), 40), "coin text": ((1665, 90, 1790, 135), 60),
    },
    "edit": {
        "title": ((760, 235, 1160, 295), 70), "username label": ((705, 328, 900, 350), 70), "helper": ((705, 418, 1200, 442), 70), "bio label": ((705, 462, 900, 485), 70),
        "input text": ((720, 372, 900, 398), 70), "bio line 1": ((720, 505, 1200, 530), 70), "bio line 2": ((720, 531, 1200, 552), 70), "close text": ((760, 660, 900, 688), 70),
        "apply text": ((1000, 660, 1180, 688), 70), "cross glyph": ((1170, 245, 1202, 280), 70),
    },
    "more": {
        "title": ((760, 280, 1160, 335), 70), "sign out": ((800, 380, 1150, 405), 70), "reset": ((800, 452, 1150, 480), 70), "change": ((800, 526, 1150, 552), 70), "delete": ((800, 615, 1150, 642), 70),
        "star badge": ((1400, 320, 1480, 395), 40),
    },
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
    for name, cand_name, ref_name in PAIRS:
        cand_path = os.path.join(audit, cand_name)
        if not os.path.exists(cand_path):
            print("== %s: %s missing" % (name, cand_name)); continue
        cand = Image.open(cand_path).convert("RGB")
        ref = Image.open(os.path.join(REF, ref_name)).convert("RGB")
        full = (0, 0, 1920, 1080)
        print("== %s: mean difference %.2f / 255" % (name, mean_diff(cand, ref, full)))
        for rn, box in REGIONS[name].items():
            print("   %-14s %.2f" % (rn, mean_diff(cand, ref, box)))
        diff = ImageChops.difference(cand, ref).convert("L").point(lambda v: 255 if v > 24 else 0)
        over = cand.copy(); over.paste((255, 0, 0), mask=diff)
        over.save(os.path.join(out, name + "-diff.png"))
        sbs = Image.new("RGB", (1920 * 2 + 20, 1080), (255, 255, 255))
        sbs.paste(ref, (0, 0)); sbs.paste(cand, (1940, 0)); sbs.save(os.path.join(out, name + "-sidebyside.png"))
        share = sum(1 for v in diff.getdata() if v) / (1920 * 1080)
        print("   share of pixels that differ by more than 24: %.2f%%" % (share * 100))
        print("   ink boxes (reference | implementation | offset x0,y0,x1,y1):")
        for item, (box, tol) in INK[name].items():
            r, c = ink_box(ref, box, tol), ink_box(cand, box, tol)
            if r is None or c is None:
                print("     %-18s ref=%s impl=%s" % (item, r, c)); continue
            print("     %-18s %-22s %-22s %+d,%+d,%+d,%+d" % (item, r, c, c[0] - r[0], c[1] - r[1], c[2] - r[2], c[3] - r[3]))


if __name__ == "__main__":
    main()
