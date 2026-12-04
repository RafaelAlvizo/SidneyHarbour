"""Mystery Club 2D art: Maria and the role pictures from the approved concept deck
(Sidney_Harbour_Mystery_Club_Concept.pdf), and the screens' backdrops from the game's own places.

    python make_mystery_art.py <concept.pdf> <out dir>               (needs: pip install pymupdf pillow, and for
                                                                      Maria's cut-out: pip install "rembg[cpu]")
    python make_mystery_art.py --backdrops <audit dir> <out dir>     (needs: pip install pillow)

From the deck:
  maria.png            512 x 512   Maria's face, for the round portraits
  maria_full.png       ~ 760 x 900 Maria from the cover, cut out of her background (she stands at the left of the
                                   screens and talks).  Skipped when rembg is not installed: the screens then show
                                   her round portrait instead
  role_observer.png    400 x 400   the role cards' pictures (the deck's "Every investigator matters" slide)
  role_interviewer.png
  role_analyst.png
The embedded pictures are found by their size, so a re-exported deck with the same art still works.

The backdrops: the game's audit, run with -mysteryBackdrops, photographs the four places of the case without the
interface (backdrop-library.png, -market, -plaza, -wharf in the audit folder).  They are cropped to the screens'
shape, softened a little (they sit behind panels and text) and saved as library_scene.jpg, market_scene.jpg,
plaza_scene.jpg and wharf_scene.jpg.

Out dir in the game: Assets/Sidney/Resources/MysteryClub/Art (SidMysteryArt.Art picks a picture up by its name).
"""
import sys, os, io

from PIL import Image, ImageFilter, ImageEnhance


def pictures(pdf):
    """Every distinct embedded picture of the deck, largest first."""
    import pymupdf
    doc = pymupdf.open(pdf)
    seen, out = set(), []
    for page in doc:
        for img in page.get_images(full=True):
            xref = img[0]
            if xref in seen:
                continue
            seen.add(xref)
            pix = pymupdf.Pixmap(doc, xref)
            if pix.n - pix.alpha >= 4:
                pix = pymupdf.Pixmap(pymupdf.csRGB, pix)
            im = Image.open(io.BytesIO(pix.tobytes('png'))).convert('RGB')
            out.append((page.number, xref, im))
    return out


def backdrops(src, out):
    """The four places of the case, as the audit photographed them, made into the screens' backdrops."""
    os.makedirs(out, exist_ok=True)
    W, H = 1840, 900
    for kind in ('library', 'market', 'plaza', 'wharf'):
        p = os.path.join(src, 'backdrop-%s.png' % kind)
        if not os.path.exists(p):
            print('missing', p); continue
        im = Image.open(p).convert('RGB')
        w, h = im.size
        ch = min(h, round(w * H / W)); cw = round(ch * W / H)
        x, y = (w - cw) // 2, (h - ch) // 2
        im = im.crop((x, y, x + cw, y + ch)).resize((W, H), Image.LANCZOS)
        im = im.filter(ImageFilter.GaussianBlur(2.2))
        im = ImageEnhance.Color(im).enhance(1.06)
        im.save(os.path.join(out, kind + '_scene.jpg'), quality=90)
        print('wrote', kind + '_scene.jpg')


def main():
    if sys.argv[1] == '--backdrops':
        backdrops(sys.argv[2], sys.argv[3]); return
    pdf, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    pics = pictures(pdf)
    # the cover: the tall picture of Maria
    cover = max((p for p in pics if p[2].height > p[2].width), key=lambda p: p[2].height * p[2].width)[2]
    W, H = cover.size
    k = W / 1000.0
    # her face (hair to chin), square
    face = cover.crop((int(40 * k), int(120 * k), int(760 * k), int(840 * k))).resize((512, 512), Image.LANCZOS)
    face.save(os.path.join(out, 'maria.png'))
    # all of her, cut out of the cover's background (the slide's white corner goes with it)
    try:
        from rembg import remove, new_session
        cut = remove(cover, session=new_session('isnet-general-use'), post_process_mask=True)
        box = cut.getbbox()
        cut = cut.crop((max(0, box[0] - 4), max(0, box[1] - 4), min(W, box[2] + 4), H))
        cut = cut.resize((round(cut.width * 900 / cut.height), 900), Image.LANCZOS)
        cut.save(os.path.join(out, 'maria_full.png'))
    except ImportError:
        print('rembg is not installed: no maria_full.png (the screens will use the round portrait)')
    # the three role pictures: the square ones, in the order of the slide (observer, interviewer, analyst)
    squares = [p for p in pics if p[2].width == p[2].height and p[2].width >= 300]
    squares.sort(key=lambda p: p[1])
    for name, p in zip(('role_observer', 'role_interviewer', 'role_analyst'), squares):
        p[2].resize((400, 400), Image.LANCZOS).save(os.path.join(out, name + '.png'))
    print('wrote', sorted(os.listdir(out)))


if __name__ == '__main__':
    main()
