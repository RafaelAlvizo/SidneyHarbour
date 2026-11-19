"""Textures for the living room items of b_liv_a (rug pattern, carved botanical panels, mantel picture)."""
from PIL import Image
from dept_items.textures import tex, crop, ref


def _solve(a, b):
    """Gaussian elimination for the 8x8 perspective system (no numpy needed)."""
    n = len(b)
    m = [list(map(float, a[i])) + [float(b[i])] for i in range(n)]
    for c in range(n):
        p = max(range(c, n), key=lambda r: abs(m[r][c]))
        m[c], m[p] = m[p], m[c]
        for r in range(n):
            if r != c:
                f = m[r][c] / m[c][c]
                m[r] = [x - f * y for x, y in zip(m[r], m[c])]
    return [m[i][n] / m[i][i] for i in range(n)]


def unwarp(im, quad, size):
    """Rectify the quad (TL, TR, BR, BL pixel corners) of im into an upright image of size."""
    w, h = size
    dst = [(0, 0), (w, 0), (w, h), (0, h)]
    a, b = [], []
    for (x, y), (u, v) in zip(dst, quad):
        a.append([x, y, 1, 0, 0, 0, -u * x, -u * y]); b.append(u)
        a.append([0, 0, 0, x, y, 1, -v * x, -v * y]); b.append(v)
    return im.transform(size, Image.PERSPECTIVE, _solve(a, b), Image.BICUBIC)


@tex('T_DeptItem_liv_a_rug')
def rug():
    # the woven top inside the rope border (the border itself is modelled as a rope tube)
    im = ref('dept_liv_cream_tribal_rug')
    return unwarp(im, [(153, 123), (1371, 123), (1466, 889), (60, 889)], (1024, 512))


@tex('T_DeptItem_liv_a_panels')
def panels():
    # the three carved panels inside their dark frames, side by side (each 1/3 of the width)
    im = ref('dept_liv_botanical_panels')
    out = Image.new('RGB', (1024, 512))
    boxes = [(114, 89, 569, 791), (664, 89, 1113, 791), (1209, 89, 1661, 791)]
    for k, bx in enumerate(boxes):
        out.paste(im.crop(bx).resize((341, 512), Image.LANCZOS), (k * 341, 0))
    return out


@tex('T_DeptItem_liv_a_mantel_picture')
def mantel_picture():
    return crop('dept_liv_stone_fireplace', (517 / 1086, 475 / 1448, 678 / 1086, 647 / 1448), (128, 128))
