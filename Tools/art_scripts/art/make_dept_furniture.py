"""Sidney Harbour Department Store: fixtures and merchandise (Blender 5.2), in the storybook kit's style.

    blender -b --factory-startup -P Tools/art_scripts/art/make_dept_furniture.py -- <repo root> [id ...] [--preview <dir>]

Everything the five approved section images (Department Store1-5.png) show that the design team did not deliver as a
Meshy model: the honey-wood shelving stocked for each section (cleaning bottles and jugs, grocery jars and boxes, seed
packets and soil, terracotta pots, towels and baskets), the bookcase, glass cabinet, sideboard, nightstand, coffee and side
tables, the trunk table, table and floor lamps, the dining table, the stainless appliances (French-door fridge, range,
chimney hood, microwave, toaster, upper cabinets), the display counters and the oval and round displays, the mop station,
the pegboards with garden tools, the garden table, terracotta pot stacks, potted flowers, seed rack, toolbox, soil bag,
bucket, the central produce stand with its fruit crates, the curved grocery shelves, the checkout, the five cloud-shaped
section signs and the brass dome pendant.

Conventions (bldkit): Blender Z up, metres, the front of each piece faces +Y (Unity +Z), the pivot is the centre of its
footprint on the floor (wall-hung pieces: the middle of their back on the wall; the pendant: its ceiling point); colours
live in the vertex colours and material names map onto the shared Unity materials.  The store's own materials
(Assets/Sidney/DepartmentStore/Materials): M_DeptGlow (lamps lit day and night) and M_DeptSign_<section> (a sign's face,
textured by make_dept_textures.py: the face is UV-mapped across the cloud's bounds).
Writes Assets/Sidney/DepartmentStore/Models/<id>.fbx and dept_furniture.json (sizes, triangle counts).
"""
import sys, os, math, random, json
sys.path.insert(0, os.path.dirname(__file__))
from bldkit import *

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['.']
PREVIEW = None
if '--preview' in ARGS:
    i = ARGS.index('--preview'); PREVIEW = ARGS[i + 1]; ARGS = ARGS[:i] + ARGS[i + 2:]
ROOT = ARGS[0]
ONLY = ARGS[1:]
OUT = os.path.join(ROOT, 'Assets/Sidney/DepartmentStore/Models')

# ------------------------------------------------------------------ palette (sampled from the section images)
HONEY = wood('#DDA35E'); HONEY_L = wood('#E8B978'); HONEY_D = wood('#B97D3E')
OAK = wood('#C1823F'); OAK_D = wood('#8F5A2C'); WALNUT = wood('#6E4527')
CREAM = hexc('#F5E8CF'); CREAM_D = hexc('#E8D6B4'); IVORY = hexc('#FBF5E9')
STEEL = through('M_Metal', '#C8CCD1'); STEEL_D = through('M_Metal', '#9AA0A7'); STEEL_L = through('M_Metal', '#DDE0E4')
BLACKGLASS = hexc('#2B2F36'); DARK = hexc('#3A3D44')
BRASS = through('M_Metal', '#D7A548'); BRONZE = through('M_Metal', '#B9813A')
TERRA = hexc('#D9824B'); TERRA_D = hexc('#B8643A'); TERRA_L = hexc('#E79A63')
GOLDPOT = hexc('#D8A23C')
GLOWC = hexc('#FFE3B0')
GREENS = ['#4F8F3E', '#5FA34A', '#3F7A35', '#6BAE52', '#78B85A']
PASTEL = ['#5DA9E9', '#F28DB2', '#F5C842', '#9BD36A', '#B58AD8', '#F4A04A', '#7FD1C7']
SECTIONS = {   # id: (face colour, rim colour)
    'furniture': '#E2722E', 'appliances': '#2F7FC1', 'cleaning': '#A8448F', 'gardening': '#7E9A2E', 'grocery': '#E4472F', 'store': '#C8632E'}


def Rx(a):
    return Matrix.Rotation(a, 4, 'X')


def Ry(a):
    return Matrix.Rotation(a, 4, 'Y')


def P(h):
    return hexc(h) if isinstance(h, str) else h


# ====================================================================== little merchandise
def jug(kb, x, y, z, col, h=0.3, w=0.17, d=0.12):
    """A laundry jug: a rounded body, a handle bump, a white cap, a cream label with a leaf mark."""
    col = P(col)
    kb.rbox((x, y, z + h * 0.42), (w, d, h * 0.84), 'M_Paint', col, r=0.035, segs=2)
    kb.rbox((x + w * 0.22, y, z + h * 0.86), (w * 0.34, d * 0.55, h * 0.16), 'M_Paint', col, r=0.025, segs=1)
    kb.rcyl((x - w * 0.22, y, z + h * 0.82), 0.026, h * 0.14, 'M_Paint', hexc('#FFFFFF'), n=8)
    kb.rbox((x, y + d / 2 + 0.002, z + h * 0.42), (w * 0.7, 0.006, h * 0.42), 'M_Paper', IVORY, r=0.004, segs=1)
    kb.sphere((x, y + d / 2 + 0.006, z + h * 0.44), 0.03, 'M_Paint', shade(col, -0.15), subdiv=1, scale=(1, 0.2, 1))


def spray(kb, x, y, z, col, h=0.27):
    """A spray bottle: body, neck, a white trigger head with its nozzle, a label."""
    col = P(col)
    kb.rbox((x, y, z + h * 0.33), (0.085, 0.06, h * 0.66), 'M_Paint', col, r=0.022, segs=2)
    kb.rcyl((x, y, z + h * 0.66), 0.018, h * 0.1, 'M_Paint', col, n=8)
    kb.rbox((x, y + 0.005, z + h * 0.83), (0.04, 0.07, h * 0.12), 'M_Paint', hexc('#FFFFFF'), r=0.01, segs=1)
    kb.rbox((x, y + 0.045, z + h * 0.84), (0.02, 0.03, 0.02), 'M_Paint', hexc('#FFFFFF'), r=0.005, segs=1)
    kb.rbox((x, y + 0.012, z + h * 0.72), (0.012, 0.03, 0.06), 'M_Paint', hexc('#F0F0F0'), r=0.004, segs=1)
    kb.rbox((x, y + 0.031, z + h * 0.32), (0.06, 0.004, h * 0.32), 'M_Paper', IVORY, r=0.002, segs=1)


def bottle(kb, x, y, z, col, h=0.22, r=0.04, cap='#FFFFFF'):
    """A round bottle with a shoulder, a cap and a label band."""
    col = P(col)
    kb.rcyl((x, y, z), r, h * 0.7, 'M_Paint', col, n=12)
    kb.rcyl((x, y, z + h * 0.7), r, h * 0.12, 'M_Paint', col, n=12, r2=r * 0.4)
    kb.rcyl((x, y, z + h * 0.82), r * 0.38, h * 0.18, 'M_Paint', P(cap), n=10)
    kb.rcyl((x, y, z + h * 0.2), r * 1.02, h * 0.32, 'M_Paper', IVORY, n=12)


def jar(kb, x, y, z, fill, h=0.14, r=0.045, lid='#E8C25A'):
    """A preserve jar: coloured contents, a cream label band, a gold lid."""
    kb.rcyl((x, y, z), r, h * 0.85, 'M_Paint', P(fill), n=12)
    kb.rcyl((x, y, z + h * 0.25), r * 1.02, h * 0.35, 'M_Paper', IVORY, n=12)
    kb.rcyl((x, y, z + h * 0.85), r * 1.05, h * 0.15, 'M_Metal', through('M_Metal', lid), n=12)


def box(kb, x, y, z, w, d, h, col, band=True):
    """A product box: coloured with a cream panel on the front."""
    kb.rbox((x, y, z + h / 2), (w, d, h), 'M_Paint', P(col), r=0.008, segs=1)
    if band:
        kb.fbox((x, y + d / 2 + 0.001, z + h * 0.5), (w * 0.72, 0.002, h * 0.55), 'M_Paper', IVORY)


def towel_stack(kb, x, y, z, col, n=3, w=0.3, d=0.22):
    col = P(col)
    for k in range(n):
        kb.rbox((x, y, z + 0.028 + k * 0.052), (w, d, 0.05), 'M_Upholstery', shade(col, 0.05 * (k % 2)), r=0.022, segs=2)


def basket(kb, x, y, z, w=0.36, d=0.26, h=0.18, fill=None):
    kb.rbox((x, y, z + h / 2), (w, d, h), 'M_Wicker', wood('#D9A85A'), r=0.03, segs=2)
    kb.rbox((x, y, z + h - 0.01), (w + 0.02, d + 0.02, 0.03), 'M_Wicker', wood('#C9954A'), r=0.012, segs=1)
    if fill:
        for k in range(3):
            kb.rbox((x - w * 0.28 + k * w * 0.28, y, z + h + 0.01), (w * 0.24, d * 0.7, 0.06), 'M_Upholstery', P(fill[k % len(fill)]), r=0.02, segs=1)


def leafy(kb, c, r, rng, n=9, cols=GREENS, flat=0.35):
    """A loose ball of leaves (plants, greens on the produce stand)."""
    for k in range(n):
        a = k * 2.4 + rng.uniform(-0.3, 0.3); rr = r * rng.uniform(0.3, 0.8)
        p = (c[0] + math.cos(a) * rr, c[1] + math.sin(a) * rr, c[2] + rng.uniform(-0.3, 0.6) * r)
        with kb.at(T(p) @ Rz(a) @ Ry(-0.4 + rng.uniform(-0.3, 0.3))):
            kb.sphere((r * 0.35, 0, 0), r * 0.55, 'M_LeafBlob', hexc(rng.choice(cols)), subdiv=1, scale=(1.0, 0.65, flat))


def flowers(kb, c, r, col, rng, n=9, size=0.05):
    for k in range(n):
        a = k * 2.4 + rng.uniform(-0.3, 0.3); rr = r * math.sqrt((k + 0.5) / n)
        kb.sphere((c[0] + math.cos(a) * rr, c[1] + math.sin(a) * rr, c[2] + rng.uniform(0, 0.4) * r), size, 'M_LeafBlob', P(col), subdiv=1)


def daisy_head(kb, c, petal='#F6CF3A', centre='#8A5A22', r=0.05):
    for k in range(8):
        a = k * math.pi / 4
        kb.sphere((c[0] + math.cos(a) * r * 0.65, c[1] + math.sin(a) * r * 0.65, c[2]), r * 0.42, 'M_LeafBlob', P(petal), subdiv=1, scale=(1.0, 1.0, 0.35))
    kb.sphere(c, r * 0.38, 'M_LeafBlob', P(centre), subdiv=1, scale=(1, 1, 0.6))


def shelf_frame(kb, w, h, d, tiers, y0=0.12, col=HONEY, back=True, top_lip=True):
    """An open honey-wood shelving unit; returns the shelf heights (top surface of each tier, lowest first)."""
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 - 0.025), 0, h / 2), (0.05, d, h), 'M_Wood', col, r=0.012, segs=1)
    if back:
        kb.fbox((0, -d / 2 + 0.01, h / 2), (w - 0.04, 0.02, h - 0.02), 'M_Wood', shade(col, -0.08))
    kb.rbox((0, 0.0, h - 0.025), (w + 0.04, d + 0.03, 0.05), 'M_Wood', HONEY_L, r=0.012, segs=1)
    kb.rbox((0, 0.0, 0.05), (w - 0.04, d, 0.1), 'M_Wood', shade(col, -0.05), r=0.01, segs=1)
    gap = (h - y0 - 0.05) / tiers
    ys = []
    for i in range(tiers):
        z = y0 + i * gap
        kb.rbox((0, 0.005, z), (w - 0.06, d - 0.02, 0.03), 'M_Wood', col, r=0.008, segs=1)
        kb.fbox((0, d / 2 - 0.004, z - 0.012), (w - 0.06, 0.008, 0.035), 'M_Wood', HONEY_L)
        ys.append(z + 0.015)
    ys.append(h)
    return ys


# ====================================================================== shelving
def shelf_cleaning(seed=11):
    """Back-wall shelving of the cleaning section: big pastel jugs, spray bottles, small bottles and boxes, white jugs."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.8, 2.1, 0.45
    ys = shelf_frame(kb, w, h, d, 4)
    n = 5
    for k in range(n):       # bottom: big white jugs with coloured caps
        x = -w / 2 + 0.2 + k * (w - 0.4) / (n - 1)
        jug(kb, x, 0.03, ys[0], '#F4F1EA', h=0.34, w=0.2, d=0.14)
        kb.rcyl((x - 0.044, 0.03, ys[0] + 0.28), 0.03, 0.05, 'M_Paint', P(PASTEL[(k + 2) % 5]), n=8)
    for k in range(8):       # sprays
        x = -w / 2 + 0.14 + k * (w - 0.28) / 7
        spray(kb, x, 0.05, ys[1], PASTEL[(k * 3) % 6], h=0.28)
    for k in range(10):      # small bottles and boxes
        x = -w / 2 + 0.12 + k * (w - 0.24) / 9
        if k % 3 == 2: box(kb, x, 0.0, ys[2], 0.12, 0.16, 0.2, PASTEL[(k + 1) % 6])
        else: bottle(kb, x, 0.03, ys[2], PASTEL[(k * 2 + 1) % 6], h=0.24, r=0.045)
    for k in range(5):       # top: big pastel jugs
        x = -w / 2 + 0.2 + k * (w - 0.4) / 4
        jug(kb, x, 0.03, ys[3], ['#5DA9E9', '#F28DB2', '#F5C842', '#9BD36A', '#8CCB6E'][k], h=0.32, w=0.2, d=0.14)
    o = kb.obj('dept_shelf_cleaning'); return o, dict(shelves=[round(v, 3) for v in ys])


def shelf_cleaning_b(seed=12):
    """The second cleaning unit: folded cloths and towels, sponge boxes, baskets, spray bottles on top."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.6, 2.1, 0.45
    ys = shelf_frame(kb, w, h, d, 4)
    for k in range(4): basket(kb, -w / 2 + 0.22 + k * 0.38, 0.0, ys[0], w=0.32, fill=['#BFE3F2', '#F7D9E3', '#E9F2C9'])
    for k in range(4): towel_stack(kb, -w / 2 + 0.22 + k * 0.38, 0.02, ys[1], ['#9CCBEB', '#F3E7CF', '#B9DFA6', '#F6C7D6'][k], n=4, w=0.3)
    for k in range(6): box(kb, -w / 2 + 0.16 + k * 0.255, 0.0, ys[2], 0.2, 0.2, 0.16, ['#7FC6E6', '#F6E07A', '#A7D98A'][k % 3])
    for k in range(7): spray(kb, -w / 2 + 0.14 + k * (w - 0.28) / 6, 0.05, ys[3], PASTEL[(k * 2 + 1) % 7], h=0.27)
    o = kb.obj('dept_shelf_cleaning_b'); return o, dict(shelves=[round(v, 3) for v in ys])


def shelf_grocery(seed=13):
    """Grocery wall shelving: jars of tomato sauce and jam, cereal and pasta boxes, oil bottles, honey."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.8, 2.0, 0.45
    ys = shelf_frame(kb, w, h, d, 4)
    fills = ['#C9372C', '#E0612F', '#F0A43A', '#B23A48']
    for k in range(11): jar(kb, -w / 2 + 0.13 + k * (w - 0.26) / 10, 0.03, ys[0], fills[k % 4], h=0.16, r=0.05)
    for k in range(7): box(kb, -w / 2 + 0.16 + k * (w - 0.32) / 6, 0.0, ys[1], 0.18, 0.08, 0.28, ['#F3D27A', '#E9785A', '#F6E7C8', '#9CC97A'][k % 4])
    for k in range(9): bottle(kb, -w / 2 + 0.14 + k * (w - 0.28) / 8, 0.03, ys[2], ['#6E8F2E', '#C77D22', '#6E8F2E', '#A4562B'][k % 4], h=0.3, r=0.04, cap='#E8C25A')
    for k in range(12): jar(kb, -w / 2 + 0.12 + k * (w - 0.24) / 11, 0.03, ys[3], ['#F2B33D', '#E66A3A', '#F7E4B5'][k % 3], h=0.13, r=0.045)
    o = kb.obj('dept_shelf_grocery'); return o, dict(shelves=[round(v, 3) for v in ys])


def shelf_seeds(seed=14):
    """Gardening shelving: soil bags on top, fertiliser bottles, seed packets in rows, plant food jugs at the bottom."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.6, 2.1, 0.45
    ys = shelf_frame(kb, w, h, d, 4)
    for k in range(4): jug(kb, -w / 2 + 0.2 + k * 0.4, 0.03, ys[0], '#F1EBDD', h=0.32, w=0.2, d=0.14)
    for k in range(4): kb.rbox((-w / 2 + 0.2 + k * 0.4, 0.06, ys[0] + 0.14), (0.12, 0.004, 0.08), 'M_Paint', P('#6E9A3A'), r=0.002, segs=1)
    cols = ['#E9536B', '#F2C230', '#8E6FD6', '#F08A3A', '#5DBB8A']
    for k in range(8):        # seed packets leaning in a row
        x = -w / 2 + 0.12 + k * (w - 0.24) / 7
        with kb.at(T(x, 0.08, ys[1]) @ Rx(-0.15)):
            kb.rbox((0, 0, 0.11), (0.15, 0.012, 0.22), 'M_Paper', IVORY, r=0.004, segs=1)
            kb.rbox((0, 0.008, 0.12), (0.11, 0.004, 0.12), 'M_Paint', P(cols[k % 5]), r=0.003, segs=1)
            kb.rbox((0, 0.008, 0.035), (0.11, 0.004, 0.03), 'M_Paint', P('#6E9A3A'), r=0.002, segs=1)
    for k in range(7): bottle(kb, -w / 2 + 0.14 + k * (w - 0.28) / 6, 0.03, ys[2], '#EDE6D2', h=0.25, r=0.045, cap='#6E9A3A')
    for k in range(3):        # soil bags lying on the top shelf
        x = -w / 2 + 0.28 + k * 0.52
        kb.rbox((x, 0.0, ys[3] + 0.12), (0.44, 0.3, 0.24), 'M_Canvas', CREAM, r=0.08, segs=2)
        kb.rbox((x, 0.152, ys[3] + 0.12), (0.2, 0.004, 0.1), 'M_Paint', P('#6E9A3A'), r=0.003, segs=1)
    o = kb.obj('dept_shelf_seeds'); return o, dict(shelves=[round(v, 3) for v in ys])


def pot(kb, x, y, z, r=0.1, h=0.14, col=TERRA, rim=None):
    kb.rcyl((x, y, z), r * 0.75, h * 0.85, 'M_Ceramic', col, n=14, r2=r)
    kb.rcyl((x, y, z + h * 0.8), r * 1.08, h * 0.2, 'M_Ceramic', rim or shade(col, 0.06), n=14)


def shelf_pots(seed=15):
    """Gardening shelving of terracotta and cream pots, stacked."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.6, 2.0, 0.5
    ys = shelf_frame(kb, w, h, d, 4)
    for i, z in enumerate(ys[:4]):
        n = 4 if i % 2 == 0 else 5
        for k in range(n):
            x = -w / 2 + 0.2 + k * (w - 0.4) / (n - 1)
            big = i % 2 == 0
            col = TERRA if (k + i) % 3 else hexc('#F2EAD9')
            for s in range(2 if big else 1):
                pot(kb, x, 0.02, z + s * 0.1, r=0.13 if big else 0.09, h=0.17 if big else 0.13, col=col)
    o = kb.obj('dept_shelf_pots'); return o, dict(shelves=[round(v, 3) for v in ys])


def shelf_towels(seed=16):
    """Appliance-side shelving (by the washers): folded towels in pink and blue, baskets of laundry things, jars."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.2, 2.1, 0.45
    ys = shelf_frame(kb, w, h, d, 4)
    for k in range(3): basket(kb, -0.38 + k * 0.38, 0.0, ys[0], w=0.32, fill=['#F3E7CF', '#BFE3F2'])
    for k in range(3): jar(kb, -0.38 + k * 0.38, 0.03, ys[1], '#F4F1EA', h=0.2, r=0.07, lid='#9AA0A7')
    for k in range(2): towel_stack(kb, -0.25 + k * 0.5, 0.02, ys[2], ['#7FB7E6', '#5D9BD8'][k], n=4, w=0.42)
    for k in range(2): towel_stack(kb, -0.25 + k * 0.5, 0.02, ys[3], ['#F4A8BE', '#F6E9D2'][k], n=4, w=0.42)
    o = kb.obj('dept_shelf_towels'); return o, dict(shelves=[round(v, 3) for v in ys])


def appliance_hutch(seed=17):
    """The cream cabinet of small appliances (image 2, right): open shelves over closed doors; the game puts the Meshy coffee
    makers, kettle, toaster and blender on its two shelves."""
    kb = KB()
    w, h, d = 1.5, 2.2, 0.5
    kb.rbox((0, 0, 0.45), (w, d, 0.9), 'M_Paint', CREAM, r=0.02, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * w / 4, d / 2 + 0.005, 0.47), (w / 2 - 0.08, 0.02, 0.72), 'M_Paint', shade(CREAM, 0.04), r=0.01, segs=1)
        kb.rcyl((sx * 0.06, d / 2 + 0.03, 0.6), 0.012, 0.06, 'M_Metal', BRASS, n=8, axis='y')
    kb.rbox((0, 0, 0.92), (w + 0.04, d + 0.04, 0.04), 'M_Wood', HONEY_L, r=0.01, segs=1)
    for sx in (-1, 1): kb.rbox((sx * (w / 2 - 0.03), -0.02, 1.55), (0.06, d - 0.06, 1.26), 'M_Wood', HONEY, r=0.01, segs=1)
    kb.fbox((0, -d / 2 + 0.03, 1.55), (w - 0.06, 0.02, 1.26), 'M_Paint', hexc('#F1DEC0'))
    for z in (1.45, 2.16): kb.rbox((0, -0.02, z), (w, d - 0.04, 0.04), 'M_Wood', HONEY, r=0.01, segs=1)
    o = kb.obj('dept_appliance_hutch'); return o, dict(shelves=[0.94, 1.47], top=2.18)


# ====================================================================== furniture section pieces
def bookcase(seed=21):
    """A tall wood bookcase: books, white vases, a globe, storage boxes, little plants (image 1, left)."""
    rng = random.Random(seed); kb = KB()
    w, h, d = 1.7, 2.2, 0.4
    ys = shelf_frame(kb, w, h, d, 5, y0=0.1, col=OAK)
    kb.rbox((0, 0, h / 2), (0.04, d - 0.02, h - 0.1), 'M_Wood', OAK, r=0.01, segs=1)
    spines = ['#F2EBDD', '#E9E2D2', '#C9B79A', '#8FA6B8', '#D98E5F', '#7E9A6A', '#F4F0E6']
    for i, z in enumerate(ys[:5]):
        for side in (-1, 1):
            x0 = side * 0.06 if side > 0 else -w / 2 + 0.06
            choice = (i * 2 + (side > 0)) % 4
            if choice == 0:       # a row of books
                x = x0
                for k in range(rng.randint(7, 10)):
                    bw = rng.uniform(0.03, 0.05); bh = rng.uniform(0.22, 0.3)
                    kb.rbox((x + bw / 2, 0.02, z + bh / 2), (bw, 0.22, bh), 'M_Paper', P(rng.choice(spines)), r=0.004, segs=1)
                    x += bw + 0.004
                    if x > x0 + 0.72: break
            elif choice == 1:     # two white vases
                for k in range(2):
                    cx = x0 + 0.2 + k * 0.35
                    kb.rcyl((cx, 0.0, z), 0.07, 0.18, 'M_Ceramic', hexc('#F5F1E8'), n=14, r2=0.09)
                    kb.rcyl((cx, 0.0, z + 0.18), 0.09, 0.06, 'M_Ceramic', hexc('#F5F1E8'), n=14, r2=0.04)
                    kb.rcyl((cx, 0.0, z + 0.24), 0.035, 0.05, 'M_Ceramic', hexc('#F5F1E8'), n=10)
            elif choice == 2:     # storage boxes and a plant
                for k in range(2):
                    kb.rbox((x0 + 0.17 + k * 0.3, 0.0, z + 0.1), (0.26, 0.28, 0.2), 'M_Paper', hexc('#F4EFE4'), r=0.01, segs=1)
                pot(kb, x0 + 0.65, 0.0, z, r=0.07, h=0.1, col=hexc('#F2EBDD'))
                leafy(kb, (x0 + 0.65, 0.0, z + 0.16), 0.1, rng, n=7)
            else:                 # a globe and a stack of books
                kb.rcyl((x0 + 0.22, 0.0, z), 0.06, 0.02, 'M_Wood', WALNUT, n=10)
                kb.rod((x0 + 0.22, 0, z + 0.02), (x0 + 0.22, 0, z + 0.08), 0.01, 'M_Metal', BRASS)
                kb.sphere((x0 + 0.22, 0.0, z + 0.17), 0.1, 'M_Paint', hexc('#7FB3D1'), subdiv=2)
                kb.sphere((x0 + 0.24, 0.05, z + 0.19), 0.06, 'M_Paint', hexc('#9CC27A'), subdiv=1, scale=(1, 0.6, 0.8))
                for k in range(4):
                    kb.rbox((x0 + 0.55, 0.0, z + 0.02 + k * 0.045), (0.3 - k * 0.02, 0.22, 0.04), 'M_Paper', P(spines[(k * 2 + 3) % len(spines)]), r=0.004, segs=1)
    o = kb.obj('dept_bookcase'); return o, dict()


def glass_cabinet():
    """A wood display cabinet with glass doors over drawers (image 1, behind the leather sofa)."""
    kb = KB()
    w, h, d = 1.1, 1.95, 0.45
    kb.rbox((0, 0, h / 2), (w, d, h), 'M_Wood', OAK, r=0.02, segs=1)
    kb.rbox((0, 0, h + 0.02), (w + 0.06, d + 0.05, 0.05), 'M_Wood', OAK_D, r=0.01, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * w / 4, d / 2 + 0.006, 1.25), (w / 2 - 0.06, 0.02, 1.15), 'M_Wood', shade(OAK, 0.06), r=0.01, segs=1)
        kb.fbox((sx * w / 4, d / 2 + 0.018, 1.25), (w / 2 - 0.16, 0.004, 1.03), 'M_Paint', hexc('#E7EDEF'))
        kb.rod((sx * 0.05, d / 2 + 0.04, 1.1), (sx * 0.05, d / 2 + 0.04, 1.3), 0.01, 'M_Metal', BRASS)
    for z in (0.18, 0.46):
        kb.rbox((0, d / 2 + 0.006, z), (w - 0.08, 0.02, 0.24), 'M_Wood', shade(OAK, 0.06), r=0.01, segs=1)
        kb.rcyl((0, d / 2 + 0.02, z), 0.02, 0.02, 'M_Metal', BRASS, n=8, axis='y')
    # dishes behind the glass
    for z in (0.95, 1.35):
        for k in range(4):
            kb.rcyl((-0.36 + k * 0.24, d / 2 - 0.08, z), 0.05, 0.12, 'M_Ceramic', hexc('#F7F3EA'), n=10, r2=0.06)
    kb.rbox((0, d / 2 - 0.03, 1.32), (w - 0.1, 0.02, 0.02), 'M_Wood', OAK_D, r=0.005, segs=1)
    o = kb.obj('dept_glass_cabinet'); return o, dict()


def sideboard():
    """A long wood dresser with six drawers, brass knobs (image 1 back, with the hydrangea vase)."""
    kb = KB()
    w, h, d = 1.7, 0.86, 0.48
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * (w / 2 - 0.08), sy * (d / 2 - 0.06), 0), 0.025, 0.1, 'M_Wood', OAK_D, n=8)
    kb.rbox((0, 0, 0.1 + (h - 0.1) / 2), (w, d, h - 0.1), 'M_Wood', OAK, r=0.02, segs=1)
    kb.rbox((0, 0, h + 0.015), (w + 0.05, d + 0.04, 0.04), 'M_Wood', OAK_D, r=0.01, segs=1)
    for r_ in range(2):
        for c_ in range(3):
            x = -w / 3 + c_ * w / 3; z = 0.32 + r_ * 0.3
            kb.rbox((x, d / 2 + 0.006, z), (w / 3 - 0.05, 0.02, 0.26), 'M_Wood', shade(OAK, 0.07), r=0.01, segs=1)
            kb.sphere((x, d / 2 + 0.03, z), 0.018, 'M_Metal', BRASS, subdiv=1)
    o = kb.obj('dept_sideboard'); return o, dict(top=h + 0.035)


def nightstand():
    kb = KB()
    w, h, d = 0.5, 0.6, 0.4
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * 0.2, sy * 0.15, 0), 0.02, 0.1, 'M_Wood', OAK_D, n=8)
    kb.rbox((0, 0, 0.1 + (h - 0.1) / 2), (w, d, h - 0.1), 'M_Wood', OAK, r=0.02, segs=1)
    kb.rbox((0, 0, h + 0.012), (w + 0.03, d + 0.03, 0.03), 'M_Wood', OAK_D, r=0.01, segs=1)
    for z in (0.25, 0.45):
        kb.rbox((0, d / 2 + 0.006, z), (w - 0.06, 0.02, 0.16), 'M_Wood', shade(OAK, 0.07), r=0.008, segs=1)
        kb.sphere((0, d / 2 + 0.025, z), 0.016, 'M_Metal', BRASS, subdiv=1)
    o = kb.obj('dept_nightstand'); return o, dict(top=h + 0.027)


def coffee_table():
    """A rectangular wood coffee table with a lower shelf (image 1, front)."""
    kb = KB()
    w, d, h = 1.25, 0.7, 0.46
    kb.rbox((0, 0, h - 0.035), (w, d, 0.07), 'M_Wood', HONEY, r=0.02, segs=2)
    kb.rbox((0, 0, h - 0.09), (w - 0.08, d - 0.08, 0.06), 'M_Wood', HONEY_D, r=0.01, segs=1)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * (w / 2 - 0.07), sy * (d / 2 - 0.07), (h - 0.07) / 2), (0.07, 0.07, h - 0.07), 'M_Wood', HONEY_D, r=0.012, segs=1)
    kb.rbox((0, 0, 0.12), (w - 0.1, d - 0.1, 0.035), 'M_Wood', HONEY, r=0.01, segs=1)
    o = kb.obj('dept_coffee_table'); return o, dict(top=h)


def chest_table():
    """A wooden trunk used as a coffee table, iron straps and corners (image 1, before the leather sofa)."""
    kb = KB()
    w, d, h = 1.05, 0.6, 0.48
    kb.rbox((0, 0, 0.19), (w, d, 0.38), 'M_Wood', OAK, r=0.02, segs=1)
    kb.rbox((0, 0, 0.43), (w + 0.02, d + 0.02, 0.1), 'M_Wood', shade(OAK, 0.05), r=0.03, segs=2)
    iron = hexc('#3B3530')
    for sx in (-0.32, 0.32):
        kb.fbox((sx, 0, 0.24), (0.05, d + 0.025, 0.48), 'M_Paint', iron)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.fbox((sx * (w / 2 - 0.03), sy * (d / 2 - 0.03), 0.24), (0.075, 0.075, 0.49), 'M_Paint', iron)
    kb.rbox((0, d / 2 + 0.012, 0.36), (0.08, 0.02, 0.1), 'M_Metal', BRASS, r=0.01, segs=1)
    o = kb.obj('dept_chest_table'); return o, dict(top=h)


def side_table_round():
    kb = KB()
    h = 0.6
    kb.rcyl((0, 0, h - 0.04), 0.3, 0.04, 'M_Wood', HONEY, n=24)
    kb.rcyl((0, 0, h - 0.06), 0.28, 0.02, 'M_Wood', HONEY_D, n=24)
    for k in range(3):
        a = k * 2 * math.pi / 3 + 0.5
        kb.rod((math.cos(a) * 0.22, math.sin(a) * 0.22, 0), (math.cos(a) * 0.19, math.sin(a) * 0.19, h - 0.06), 0.022, 'M_Wood', HONEY_D)
    kb.rcyl((0, 0, 0.2), 0.22, 0.03, 'M_Wood', HONEY, n=20)
    o = kb.obj('dept_side_table_round'); return o, dict(top=h)


def side_table_square():
    kb = KB()
    w, h = 0.5, 0.58
    kb.rbox((0, 0, h - 0.025), (w, w, 0.05), 'M_Wood', HONEY, r=0.012, segs=1)
    kb.rbox((0, 0, h - 0.11), (w - 0.06, w - 0.06, 0.12), 'M_Wood', HONEY_D, r=0.01, segs=1)
    kb.rbox((0, w / 2 - 0.025, h - 0.11), (w - 0.14, 0.02, 0.08), 'M_Wood', HONEY, r=0.006, segs=1)
    kb.sphere((0, w / 2 - 0.005, h - 0.11), 0.014, 'M_Metal', BRASS, subdiv=1)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * (w / 2 - 0.04), sy * (w / 2 - 0.04), (h - 0.05) / 2), (0.045, 0.045, h - 0.05), 'M_Wood', HONEY_D, r=0.008, segs=1)
    kb.rbox((0, 0, 0.13), (w - 0.06, w - 0.06, 0.025), 'M_Wood', HONEY, r=0.006, segs=1)
    o = kb.obj('dept_side_table_square'); return o, dict(top=h)


def table_lamp():
    """A table lamp: a round amber-gold ceramic base, a cream drum shade glowing inside (0.62 m)."""
    kb = KB()
    kb.rcyl((0, 0, 0), 0.08, 0.03, 'M_Metal', BRASS, n=16)
    kb.sphere((0, 0, 0.15), 0.11, 'M_Ceramic', hexc('#D99A3A'), subdiv=2, scale=(1, 1, 1.15))
    kb.rcyl((0, 0, 0.27), 0.03, 0.05, 'M_Metal', BRASS, n=10)
    kb.rod((0, 0, 0.3), (0, 0, 0.42), 0.01, 'M_Metal', BRASS)
    kb.rcyl((0, 0, 0.36), 0.19, 0.26, 'M_Lampshade', hexc('#F8EEDA'), n=24, r2=0.14, caps=False)
    kb.rcyl((0, 0, 0.37), 0.175, 0.24, 'M_DeptGlow', GLOWC, n=24, r2=0.13, caps=False)
    kb.rcyl((0, 0, 0.38), 0.17, 0.004, 'M_DeptGlow', GLOWC, n=20)
    o = kb.obj('dept_table_lamp'); return o, dict(light=[0, 0, 0.45])


def floor_lamp():
    """A tripod floor lamp: three wood legs, a cream drum shade (1.6 m; image 1)."""
    kb = KB()
    top = (0, 0, 1.22)
    for k in range(3):
        a = k * 2 * math.pi / 3 + 0.3
        kb.rod((math.cos(a) * 0.32, math.sin(a) * 0.32, 0), top, 0.018, 'M_Wood', HONEY_D)
    kb.rcyl((0, 0, 1.18), 0.04, 0.08, 'M_Metal', BRASS, n=10)
    kb.rod((0, 0, 1.25), (0, 0, 1.35), 0.012, 'M_Metal', BRASS)
    kb.rcyl((0, 0, 1.28), 0.24, 0.34, 'M_Lampshade', hexc('#F8EEDA'), n=24, r2=0.2, caps=False)
    kb.rcyl((0, 0, 1.29), 0.225, 0.32, 'M_DeptGlow', GLOWC, n=24, r2=0.19, caps=False)
    o = kb.obj('dept_floor_lamp'); return o, dict(light=[0, 0, 1.4])


def dining_table():
    """A wood dining table for six (image 1, the dining corner; the olive Meshy chairs go round it)."""
    kb = KB()
    w, d, h = 1.6, 0.9, 0.76
    kb.rbox((0, 0, h - 0.03), (w, d, 0.06), 'M_Wood', OAK, r=0.015, segs=1)
    kb.rbox((0, 0, h - 0.1), (w - 0.12, d - 0.12, 0.08), 'M_Wood', OAK_D, r=0.01, segs=1)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rcyl((sx * (w / 2 - 0.1), sy * (d / 2 - 0.1), 0), 0.035, h - 0.06, 'M_Wood', OAK_D, n=10, r2=0.045)
    # a runner, two plates and a vase of pink flowers
    kb.fbox((0, 0, h + 0.003), (0.35, d - 0.1, 0.006), 'M_Upholstery', hexc('#F1E3C6'))
    for sx in (-0.5, 0.5):
        kb.rcyl((sx, 0.22, h), 0.12, 0.015, 'M_Ceramic', hexc('#F7F3EA'), n=18)
        kb.rcyl((sx, -0.22, h), 0.12, 0.015, 'M_Ceramic', hexc('#F7F3EA'), n=18)
    rng = random.Random(7)
    kb.rcyl((0, 0, h), 0.06, 0.16, 'M_Ceramic', hexc('#F5F1E8'), n=14, r2=0.08)
    flowers(kb, (0, 0, h + 0.22), 0.1, '#F6B4C8', rng, n=10, size=0.045)
    leafy(kb, (0, 0, h + 0.17), 0.09, rng, n=5)
    o = kb.obj('dept_dining_table'); return o, dict(top=h)


def vase_hydrangea():
    """A white ceramic vase of cream hydrangeas (coffee tables, the dresser; images 1 and 2)."""
    rng = random.Random(9); kb = KB()
    kb.rcyl((0, 0, 0), 0.07, 0.04, 'M_Ceramic', hexc('#E2B060'), n=14)
    kb.sphere((0, 0, 0.12), 0.11, 'M_Ceramic', hexc('#E7B866'), subdiv=2, scale=(1, 1, 0.9))
    kb.rcyl((0, 0, 0.2), 0.06, 0.04, 'M_Ceramic', hexc('#E7B866'), n=14)
    leafy(kb, (0, 0, 0.27), 0.14, rng, n=8)
    for k in range(5):
        a = k * 1.3; r = 0.09 if k else 0
        c = (math.cos(a) * r, math.sin(a) * r, 0.33 + (0.04 if k == 0 else 0))
        flowers(kb, c, 0.07, '#FBF5E6', rng, n=12, size=0.03)
    o = kb.obj('dept_vase_hydrangea'); return o, dict()


def books_tray():
    """Two coffee-table books and a little potted succulent."""
    kb = KB()
    kb.rbox((0, 0, 0.02), (0.3, 0.22, 0.04), 'M_Paper', hexc('#6F9AC0'), r=0.005, segs=1)
    kb.rbox((0.01, 0.0, 0.055), (0.27, 0.2, 0.03), 'M_Paper', hexc('#E9D9B5'), r=0.005, segs=1)
    kb.fbox((0.01, 0.101, 0.055), (0.2, 0.002, 0.012), 'M_Paint', hexc('#B8873E'))
    o = kb.obj('dept_books'); return o, dict()


# ====================================================================== appliances
def fridge():
    """A stainless French-door fridge with a freezer drawer and a water dispenser (0.91 x 1.82 m)."""
    kb = KB()
    w, h, d = 0.91, 1.82, 0.74
    kb.rbox((0, -0.02, h / 2), (w, d - 0.04, h), 'M_Metal', STEEL_D, r=0.02, segs=1)
    kb.rbox((0, d / 2 - 0.05, 0.34), (w - 0.02, 0.07, 0.6), 'M_Metal', STEEL, r=0.02, segs=2)          # freezer drawer
    for sx in (-1, 1):
        kb.rbox((sx * (w / 4), d / 2 - 0.05, 1.14), (w / 2 - 0.015, 0.07, 1.22), 'M_Metal', STEEL, r=0.02, segs=2)
        kb.rod((sx * 0.04, d / 2 + 0.01, 0.82), (sx * 0.04, d / 2 + 0.01, 1.5), 0.014, 'M_Metal', STEEL_L)
        kb.rod((sx * 0.04, d / 2 - 0.02, 0.84), (sx * 0.04, d / 2 + 0.01, 0.84), 0.01, 'M_Metal', STEEL_L)
        kb.rod((sx * 0.04, d / 2 - 0.02, 1.48), (sx * 0.04, d / 2 + 0.01, 1.48), 0.01, 'M_Metal', STEEL_L)
    kb.rod((-0.3, d / 2 + 0.01, 0.56), (0.3, d / 2 + 0.01, 0.56), 0.013, 'M_Metal', STEEL_L)
    kb.rbox((-w / 4, d / 2 - 0.01, 1.12), (0.2, 0.012, 0.3), 'M_Paint', hexc('#4A4F57'), r=0.015, segs=1)   # dispenser
    kb.rbox((-w / 4, d / 2, 1.18), (0.12, 0.012, 0.06), 'M_Paint', hexc('#9DD3F0'), r=0.005, segs=1)
    kb.rbox((0, -0.02, h - 0.01), (w - 0.02, d - 0.06, 0.02), 'M_Metal', STEEL_D, r=0.005, segs=1)
    o = kb.obj('dept_fridge'); return o, dict()


def range_stove():
    """A stainless range: the oven window and handle, a drawer, four burners with black grates, knobs (0.76 m)."""
    kb = KB()
    w, h, d = 0.76, 0.92, 0.66
    kb.rbox((0, 0, h / 2), (w, d, h), 'M_Metal', STEEL, r=0.015, segs=1)
    kb.rbox((0, d / 2 - 0.01, 0.5), (w - 0.06, 0.02, 0.44), 'M_Metal', STEEL_L, r=0.01, segs=1)
    kb.rbox((0, d / 2 + 0.002, 0.5), (w - 0.2, 0.01, 0.26), 'M_Paint', BLACKGLASS, r=0.01, segs=1)
    kb.rod((-0.3, d / 2 + 0.05, 0.75), (0.3, d / 2 + 0.05, 0.75), 0.014, 'M_Metal', STEEL_L)
    for sx in (-0.3, 0.3): kb.rod((sx, d / 2, 0.75), (sx, d / 2 + 0.05, 0.75), 0.01, 'M_Metal', STEEL_L)
    kb.rbox((0, d / 2 - 0.01, 0.13), (w - 0.06, 0.02, 0.16), 'M_Metal', STEEL_L, r=0.01, segs=1)
    kb.rbox((0, d / 2 - 0.04, 0.86), (w, 0.08, 0.1), 'M_Metal', STEEL_D, r=0.01, segs=1)                  # control panel
    for k in range(5):
        kb.rcyl((-0.28 + k * 0.14, d / 2 + 0.0, 0.86), 0.022, 0.03, 'M_Paint', DARK, n=10, axis='y')
    kb.rbox((0, -0.03, h + 0.005), (w - 0.02, d - 0.1, 0.01), 'M_Paint', hexc('#34373D'), r=0.004, segs=1)
    for sx in (-0.18, 0.18):
        for sy in (-0.18, 0.12):
            kb.rcyl((sx, sy - 0.03, h + 0.01), 0.07, 0.015, 'M_Paint', hexc('#2A2C30'), n=14)
            kb.rcyl((sx, sy - 0.03, h + 0.025), 0.035, 0.012, 'M_Metal', STEEL_D, n=12)
            for a in range(4):
                ang = a * math.pi / 4
                kb.rod((sx + math.cos(ang) * 0.11, sy - 0.03 + math.sin(ang) * 0.11, h + 0.04), (sx - math.cos(ang) * 0.11, sy - 0.03 - math.sin(ang) * 0.11, h + 0.04), 0.007, 'M_Paint', hexc('#222327'), n=4)
    kb.rbox((0, -d / 2 + 0.03, h + 0.07), (w, 0.04, 0.14), 'M_Metal', STEEL, r=0.01, segs=1)              # backguard
    o = kb.obj('dept_range'); return o, dict(top=h)


def hood():
    """A stainless chimney hood on the wall (pivot: the middle of its back at its lowest edge; image 2)."""
    kb = KB()
    kb.prism([(-0.45, 0.0, 0.0), (0.45, 0.0, 0.0), (0.45, 0.5, 0.0), (-0.45, 0.5, 0.0)], (0, 0, 0.05), 'M_Metal', STEEL_L, r=0.01, segs=1)
    # the sloped canopy: a frustum from 0.9 x 0.5 to 0.3 x 0.25
    pts_b = [(-0.45, 0.0), (0.45, 0.0), (0.45, 0.5), (-0.45, 0.5)]
    pts_t = [(-0.15, 0.0), (0.15, 0.0), (0.15, 0.25), (-0.15, 0.25)]
    for i in range(4):
        a, b = pts_b[i], pts_b[(i + 1) % 4]; c, e = pts_t[(i + 1) % 4], pts_t[i]
        kb.face([(a[0], a[1], 0.05), (b[0], b[1], 0.05), (c[0], c[1], 0.32), (e[0], e[1], 0.32)], 'M_Metal', STEEL, smooth=False, out=((a[0] + b[0]) / 2, (a[1] + b[1]) / 2 - 0.25, 0.3))
    kb.rbox((0, 0.125, 0.75), (0.3, 0.25, 0.86), 'M_Metal', STEEL, r=0.01, segs=1)
    kb.fbox((0, 0.25, 0.012), (0.8, 0.45, 0.004), 'M_Paint', hexc('#5A5E66'))
    for sx in (-0.2, 0.2):
        kb.rcyl((sx, 0.3, -0.005), 0.03, 0.01, 'M_DeptGlow', GLOWC, n=10)
    o = kb.obj('dept_hood'); return o, dict()


def microwave():
    kb = KB()
    w, h, d = 0.56, 0.32, 0.42
    kb.rbox((0, 0, h / 2), (w, d, h), 'M_Metal', STEEL, r=0.02, segs=1)
    kb.rbox((-0.07, d / 2 - 0.005, h / 2), (0.38, 0.02, 0.26), 'M_Metal', STEEL_L, r=0.01, segs=1)
    kb.rbox((-0.07, d / 2 + 0.006, h / 2), (0.3, 0.008, 0.19), 'M_Paint', BLACKGLASS, r=0.008, segs=1)
    kb.rbox((0.2, d / 2 - 0.005, h / 2), (0.12, 0.02, 0.27), 'M_Paint', hexc('#4A4F57'), r=0.01, segs=1)
    kb.rbox((0.2, d / 2 + 0.006, h - 0.07), (0.08, 0.006, 0.035), 'M_Paint', hexc('#9DD3F0'), r=0.004, segs=1)
    for r_ in range(3):
        for c_ in range(2):
            kb.rbox((0.18 + c_ * 0.04, d / 2 + 0.006, 0.17 - r_ * 0.035), (0.028, 0.006, 0.022), 'M_Paint', hexc('#D6D9DE'), r=0.003, segs=1)
    kb.rod((0.13, d / 2 + 0.02, 0.07), (0.13, d / 2 + 0.02, h - 0.07), 0.009, 'M_Metal', STEEL_L)
    o = kb.obj('dept_microwave'); return o, dict()


def toaster():
    """A cream retro two-slot toaster (image 2)."""
    kb = KB()
    kb.rbox((0, 0, 0.1), (0.28, 0.17, 0.2), 'M_Paint', hexc('#F2E3BE'), r=0.06, segs=3)
    kb.rbox((0, 0, 0.012), (0.3, 0.19, 0.025), 'M_Metal', STEEL, r=0.01, segs=1)
    for sx in (-0.05, 0.05):
        kb.fbox((sx, 0, 0.2), (0.025, 0.12, 0.004), 'M_Paint', hexc('#5A4A3A'))
    kb.rbox((0.15, 0, 0.13), (0.025, 0.04, 0.02), 'M_Paint', hexc('#D8C79F'), r=0.006, segs=1)
    kb.rcyl((0, 0.085, 0.07), 0.018, 0.01, 'M_Metal', STEEL, n=10, axis='y')
    o = kb.obj('dept_toaster'); return o, dict()


def upper_cabinet():
    """A cream wall cabinet with two doors and a moulded top (pivot: the middle of its back at its lowest edge)."""
    kb = KB()
    w, h, d = 1.0, 0.7, 0.35
    kb.rbox((0, d / 2, h / 2), (w, d, h), 'M_Paint', CREAM, r=0.015, segs=1)
    for sx in (-1, 1):
        kb.rbox((sx * w / 4, d + 0.008, h / 2), (w / 2 - 0.03, 0.016, h - 0.06), 'M_Paint', shade(CREAM, 0.05), r=0.01, segs=1)
        kb.rbox((sx * w / 4, d + 0.018, h / 2), (w / 2 - 0.14, 0.006, h - 0.2), 'M_Paint', CREAM_D, r=0.005, segs=1)
        kb.rcyl((sx * 0.06, d + 0.02, 0.12), 0.012, 0.02, 'M_Metal', BRASS, n=8, axis='y')
    kb.rbox((0, d / 2 + 0.01, h + 0.025), (w + 0.06, d + 0.04, 0.05), 'M_Paint', shade(CREAM, 0.07), r=0.01, segs=1)
    o = kb.obj('dept_upper_cabinet'); return o, dict()


def display_counter(seed=31):
    """A honey-wood display counter with a cream top and an open lower shelf of boxed appliances and a wicker basket (images 2
    and 3).  Its top (0.9 m) is free: the game sets the Meshy appliances or the cleaning things on it."""
    rng = random.Random(seed); kb = KB()
    w, d, h = 2.0, 0.8, 0.9
    kb.rbox((0, 0, h - 0.04), (w + 0.04, d + 0.04, 0.08), 'M_Paint', CREAM, r=0.02, segs=2)
    for sx in (-1, 1):
        kb.rbox((sx * (w / 2 - 0.05), 0, (h - 0.08) / 2), (0.1, d, h - 0.08), 'M_Wood', HONEY, r=0.015, segs=1)
    kb.rbox((0, -d / 2 + 0.03, (h - 0.08) / 2), (w - 0.1, 0.05, h - 0.08), 'M_Wood', HONEY_D, r=0.01, segs=1)
    kb.rbox((0, 0, 0.07), (w - 0.1, d - 0.04, 0.06), 'M_Wood', HONEY, r=0.01, segs=1)
    kb.rbox((0, 0, 0.1), (w + 0.0, d, 0.04), 'M_Wood', HONEY_D, r=0.01, segs=1)
    # the goods on the lower shelf: two boxes with an appliance picture, a wicker basket of cloths
    for k, x in enumerate((-0.62, -0.08)):
        kb.rbox((x, 0.05, 0.12 + 0.17), (0.44, 0.38, 0.34), 'M_Paper', hexc('#F4EFE4'), r=0.01, segs=1)
        kb.rbox((x, 0.242, 0.29), (0.26, 0.004, 0.2), 'M_Paint', hexc(['#BFC5CC', '#E9D9B5'][k]), r=0.004, segs=1)
        kb.rbox((x, 0.244, 0.43), (0.3, 0.004, 0.035), 'M_Paint', hexc('#5D9BD8'), r=0.003, segs=1)
    basket(kb, 0.56, 0.06, 0.12, w=0.5, d=0.36, h=0.22, fill=['#F3E7CF', '#BFE3F2', '#F6C7D6'])
    o = kb.obj('dept_display_counter'); return o, dict(top=h)


def oval_counter(seed=32):
    """The cleaning section's rounded display counter: an oval cream top on a honey base with open shelves of boxes, bottles
    and baskets all round (image 3, right)."""
    rng = random.Random(seed); kb = KB()
    L, R, h = 1.4, 0.48, 1.0              # straight length between the ends, end radius
    def oval(z, rr, mat, col, th):
        pts = []
        for k in range(12):
            a = -math.pi / 2 + k * math.pi / 11
            pts.append((L / 2 + math.cos(a) * rr, math.sin(a) * rr, z))
        for k in range(12):
            a = math.pi / 2 + k * math.pi / 11
            pts.append((-L / 2 + math.cos(a) * rr, math.sin(a) * rr, z))
        kb.prism(pts, (0, 0, th), mat, col, r=min(0.02, th * 0.4), segs=1)
    oval(0.0, R - 0.02, 'M_Wood', HONEY_D, 0.1)
    oval(0.1, R - 0.06, 'M_Wood', HONEY, h - 0.16)
    oval(0.45, R, 'M_Wood', HONEY, 0.04)
    oval(h - 0.06, R + 0.04, 'M_Paint', CREAM, 0.06)
    # goods in the open front of each tier
    for k in range(5):
        x = -0.6 + k * 0.3
        towel_stack(kb, x, R - 0.16, 0.14, ['#BCD98F', '#F3E7CF', '#BCD98F', '#F6E07A', '#9CCBEB'][k], n=3, w=0.24, d=0.2)
        if k % 2 == 0:
            for q in range(3): bottle(kb, x - 0.07 + q * 0.07, R - 0.14, 0.49, ['#F4F1EA', '#A9D98B', '#F4F1EA'][q], h=0.2, r=0.03, cap='#7FB3D1')
        else:
            box(kb, x, R - 0.16, 0.49, 0.22, 0.18, 0.14, ['#8CC6E8', '#F6E07A'][k // 2 % 2])
    for k in range(4):
        x = -0.55 + k * 0.36
        basket(kb, x, -(R - 0.16), 0.14, w=0.3, d=0.22, h=0.18, fill=['#BFE3F2', '#F7D9E3'])
    o = kb.obj('dept_oval_counter'); return o, dict(top=h)


def round_display(seed=33):
    """Gardening's round two-tier display table: a honey top, a lower ring shelf with wicker baskets of soil and a watering can
    (image 4, right); seed bags on top."""
    rng = random.Random(seed); kb = KB()
    R, h = 0.85, 0.85
    kb.rcyl((0, 0, 0), R - 0.05, 0.1, 'M_Wood', HONEY_D, n=32)
    kb.rcyl((0, 0, 0.1), R - 0.25, h - 0.15, 'M_Wood', HONEY, n=24)
    kb.rcyl((0, 0, 0.38), R - 0.02, 0.04, 'M_Wood', HONEY, n=32)
    kb.rcyl((0, 0, h - 0.06), R + 0.03, 0.07, 'M_Wood', HONEY_L, n=32)
    for k in range(6):
        a = k * math.pi / 3
        basket(kb, math.cos(a) * (R - 0.22), math.sin(a) * (R - 0.22), 0.1, w=0.3, d=0.24, h=0.22)
        kb.rbox((math.cos(a) * (R - 0.22), math.sin(a) * (R - 0.22), 0.34), (0.22, 0.16, 0.04), 'M_Paint', hexc('#5B3E2A'), r=0.02, segs=1)
    for k in range(7):
        a = k * 2 * math.pi / 7 + 0.3; rr = 0.48
        with kb.at(T(math.cos(a) * rr, math.sin(a) * rr, h + 0.01) @ Rz(a + math.pi / 2)):
            kb.rbox((0, 0, 0.1), (0.28, 0.16, 0.2), 'M_Canvas', IVORY, r=0.05, segs=2)
            kb.rbox((0, 0.082, 0.1), (0.12, 0.004, 0.08), 'M_Paint', hexc('#6E9A3A'), r=0.003, segs=1)
    o = kb.obj('dept_round_display'); return o, dict(top=h + 0.01)


def checkout():
    """The checkout counter by the entrance: honey panels, a cream top, a register and paper bags."""
    kb = KB()
    w, d, h = 2.4, 0.75, 1.0
    kb.rbox((0, 0, (h - 0.06) / 2), (w, d, h - 0.06), 'M_Wood', HONEY, r=0.02, segs=1)
    for k in range(4):
        kb.rbox((-w / 2 + 0.3 + k * 0.6, d / 2 + 0.006, 0.5), (0.48, 0.02, 0.62), 'M_Wood', HONEY_L, r=0.01, segs=1)
    kb.rbox((0, 0, h - 0.03), (w + 0.06, d + 0.06, 0.06), 'M_Paint', CREAM, r=0.02, segs=1)
    kb.rbox((0.6, -0.1, h + 0.06), (0.4, 0.36, 0.12), 'M_Paint', hexc('#3B3E45'), r=0.02, segs=1)
    with kb.at(T(0.6, -0.12, h + 0.12) @ Rx(-0.4)):
        kb.rbox((0, 0, 0.14), (0.36, 0.04, 0.26), 'M_Paint', hexc('#3B3E45'), r=0.02, segs=1)
        kb.fbox((0, 0.022, 0.15), (0.3, 0.004, 0.2), 'M_Paint', hexc('#8FC8EE'))
    for k in range(2):
        kb.rbox((-0.7 + k * 0.32, 0.0, h + 0.18), (0.26, 0.16, 0.36), 'M_Paper', hexc('#D9B98B'), r=0.01, segs=1)
    rng = random.Random(4)
    pot(kb, -0.15, 0.1, h, r=0.08, h=0.12, col=GOLDPOT)
    leafy(kb, (-0.15, 0.1, h + 0.2), 0.12, rng, n=8)
    o = kb.obj('dept_checkout'); return o, dict(top=h)


# ====================================================================== cleaning
def bucket(kb, x, y, z, col='#3E8FD6', r=0.17, h=0.3):
    kb.rcyl((x, y, z), r * 0.85, h, 'M_Paint', P(col), n=16, r2=r)
    kb.rcyl((x, y, z + h - 0.02), r * 1.02, 0.03, 'M_Paint', shade(P(col), 0.1), n=16)
    kb.rcyl((x, y, z + h - 0.08), r * 0.9, 0.02, 'M_Paint', hexc('#6FA9DD'), n=14)


def mop_station(seed=41):
    """The mop corner (image 3, centre): a wood back panel with a rail, a towel and a hand broom on hooks, and in front two
    blue buckets with a string mop and two brooms standing in them, a blue-handled mop leaning beside."""
    rng = random.Random(seed); kb = KB()
    w = 1.9
    kb.rbox((0, -0.04, 1.2), (w, 0.08, 2.3), 'M_Wood', HONEY, r=0.015, segs=1)
    kb.rbox((0, -0.0, 2.36), (w + 0.06, 0.12, 0.08), 'M_Wood', HONEY_L, r=0.01, segs=1)
    kb.rod((-w / 2 + 0.15, 0.06, 1.75), (w / 2 - 0.15, 0.06, 1.75), 0.015, 'M_Metal', STEEL_L)
    for x in (-0.6, -0.2, 0.2, 0.6):
        kb.rod((x, 0.0, 1.75), (x, 0.06, 1.75), 0.008, 'M_Metal', STEEL_L)
    # hanging: a cream towel, a spray bottle, a dustpan
    kb.rbox((-0.62, 0.07, 1.48), (0.24, 0.02, 0.5), 'M_Upholstery', hexc('#F1E8D6'), r=0.01, segs=1)
    spray(kb, 0.2, 0.07, 1.45, '#F4F1EA', h=0.28)
    kb.rbox((0.62, 0.07, 1.5), (0.26, 0.03, 0.22), 'M_Paint', hexc('#3E8FD6'), r=0.02, segs=1)
    kb.rod((0.62, 0.07, 1.6), (0.62, 0.07, 1.75), 0.012, 'M_Paint', hexc('#3E8FD6'))
    # buckets with tools
    for bx, tool in ((-0.5, 'broom'), (0.35, 'mop')):
        bucket(kb, bx, 0.35, 0.0)
        for k, dx in enumerate((-0.05, 0.06)):
            top = (bx + dx * 2.5, 0.12 + k * 0.03, 1.75 - k * 0.1)
            base = (bx + dx, 0.35, 0.12)
            kb.rod(base, top, 0.016, 'M_Paint', hexc('#2F7FC1'))
            if tool == 'broom' or k == 1:
                with kb.at(T(base[0], base[1], 0.18)):
                    kb.rbox((0, 0, 0.0), (0.26, 0.05, 0.05), 'M_Paint', hexc('#2F7FC1'), r=0.01, segs=1)
                    kb.rbox((0, 0, 0.1), (0.25, 0.06, 0.16), 'M_Paint', hexc('#F2C230'), r=0.02, segs=1)
            else:
                for j in range(14):
                    a = j * 2 * math.pi / 14
                    kb.rod((base[0], base[1], 0.32), (base[0] + math.cos(a) * 0.12, base[1] + math.sin(a) * 0.12, 0.08), 0.014, 'M_Upholstery', hexc('#F4EEDF'), n=4)
    o = kb.obj('dept_mop_station'); return o, dict()


# ====================================================================== gardening
def tool_long(kb, x, kind, z0=0.25, z1=2.0, y=0.05):
    """A long garden tool hanging on the pegboard: a wood handle with a green or steel head."""
    handle = wood('#C9944E')
    if kind == 'rake':
        kb.rod((x, y, z0 + 0.35), (x, y, z1), 0.016, 'M_Paint', hexc('#5E9A4A'))
        for k in range(9):
            a = (k - 4) * 0.13
            kb.rod((x, y, z0 + 0.35), (x + math.sin(a) * 0.32, y, z0 + 0.35 - math.cos(a) * 0.32), 0.007, 'M_Paint', hexc('#5E9A4A'), n=4)
        kb.rod((x - 0.3, y, z0 + 0.06), (x + 0.3, y, z0 + 0.06), 0.008, 'M_Paint', hexc('#5E9A4A'), n=4)
    elif kind == 'spade':
        kb.rod((x, y, z0 + 0.32), (x, y, z1 - 0.15), 0.017, 'M_Wood', handle)
        kb.rbox((x, y, z0 + 0.16), (0.19, 0.02, 0.3), 'M_Metal', STEEL_L, r=0.02, segs=1)
        kb.rod((x - 0.07, y, z1 - 0.15), (x + 0.07, y, z1 - 0.15), 0.014, 'M_Paint', hexc('#E07A2E'))
        kb.rod((x - 0.07, y, z1 - 0.15), (x - 0.04, y, z1 - 0.25), 0.012, 'M_Paint', hexc('#E07A2E'))
        kb.rod((x + 0.07, y, z1 - 0.15), (x + 0.04, y, z1 - 0.25), 0.012, 'M_Paint', hexc('#E07A2E'))
    elif kind == 'fork':
        kb.rod((x, y, z0 + 0.3), (x, y, z1 - 0.1), 0.016, 'M_Wood', handle)
        kb.rbox((x, y, z0 + 0.3), (0.18, 0.025, 0.03), 'M_Metal', STEEL_D, r=0.01, segs=1)
        for k in range(4):
            kb.rod((x - 0.075 + k * 0.05, y, z0 + 0.3), (x - 0.075 + k * 0.05, y, z0), 0.008, 'M_Metal', STEEL_D, n=4)
        kb.rbox((x, y, z1 - 0.08), (0.12, 0.03, 0.05), 'M_Paint', hexc('#5E9A4A'), r=0.015, segs=1)
    else:   # hoe / shovel
        kb.rod((x, y, z0 + 0.25), (x, y, z1), 0.016, 'M_Paint', hexc('#E07A2E'))
        kb.rbox((x, y, z0 + 0.12), (0.22, 0.02, 0.26), 'M_Metal', STEEL, r=0.05, segs=2)


def pegboard_tools(seed=51):
    """A freestanding pegboard of long garden tools (image 4, left): rake, spade, fork and shovel."""
    rng = random.Random(seed); kb = KB()
    w, h = 1.5, 2.4
    kb.rbox((0, -0.03, h / 2), (w, 0.06, h), 'M_Wood', HONEY_L, r=0.015, segs=1)
    for sx in (-1, 1): kb.rbox((sx * (w / 2 + 0.03), -0.02, h / 2), (0.08, 0.1, h + 0.05), 'M_Wood', HONEY, r=0.015, segs=1)
    kb.rbox((0, -0.02, h + 0.04), (w + 0.16, 0.12, 0.08), 'M_Wood', HONEY, r=0.015, segs=1)
    for i in range(10):          # the peg holes
        for j in range(16):
            kb.fbox((-w / 2 + 0.1 + i * (w - 0.2) / 9, 0.001, 0.2 + j * (h - 0.3) / 15), (0.018, 0.002, 0.018), 'M_Paint', hexc('#9C6E3A'))
    for k, kind in enumerate(('rake', 'spade', 'fork', 'shovel', 'rake')):
        tool_long(kb, -0.58 + k * 0.29, kind, z0=0.25, z1=2.05 - (k % 2) * 0.15)
    o = kb.obj('dept_pegboard_tools'); return o, dict()


def pegboard_small(seed=52):
    """A pegboard wall panel of hand tools (image 4, right): trowels, hand forks, a twine spool on a little shelf; the game hangs
    the Meshy pruners and sets the hose reel by it."""
    rng = random.Random(seed); kb = KB()
    w, h = 1.4, 1.5
    kb.rbox((0, -0.03, h / 2), (w, 0.06, h), 'M_Wood', HONEY_L, r=0.015, segs=1)
    for sx in (-1, 1): kb.rbox((sx * (w / 2 + 0.03), -0.02, h / 2), (0.07, 0.09, h + 0.04), 'M_Wood', HONEY, r=0.012, segs=1)
    for i in range(9):
        for j in range(9):
            kb.fbox((-w / 2 + 0.1 + i * (w - 0.2) / 8, 0.001, 0.12 + j * (h - 0.24) / 8), (0.016, 0.002, 0.016), 'M_Paint', hexc('#9C6E3A'))
    for k in range(4):           # trowels and hand forks, green handles
        x = -0.48 + k * 0.17
        kb.rbox((x, 0.03, 1.12), (0.035, 0.03, 0.14), 'M_Paint', hexc('#5E9A4A'), r=0.012, segs=1)
        if k % 2 == 0: kb.rbox((x, 0.03, 0.93), (0.08, 0.012, 0.2), 'M_Metal', STEEL_L, r=0.03, segs=2)
        else:
            for q in range(3): kb.rod((x - 0.03 + q * 0.03, 0.03, 1.04), (x - 0.03 + q * 0.03, 0.03, 0.86), 0.006, 'M_Metal', STEEL_L, n=4)
    kb.rbox((0.35, 0.08, 0.72), (0.5, 0.16, 0.03), 'M_Wood', HONEY, r=0.008, segs=1)
    kb.rcyl((0.45, 0.08, 1.2), 0.07, 0.12, 'M_Paint', hexc('#2F7A4A'), n=14, axis='y')      # twine spool, green
    kb.rcyl((0.45, 0.08, 1.2), 0.04, 0.14, 'M_Wood', HONEY_D, n=10, axis='y')
    for k in range(2): kb.rcyl((0.22 + k * 0.16, 0.08, 0.735), 0.06, 0.1, 'M_Paper', hexc('#E8DCC0'), n=12)
    o = kb.obj('dept_pegboard_small'); return o, dict(shelf=0.75)


def terracotta_stack():
    kb = KB()
    for k in range(4):
        pot(kb, 0, 0, k * 0.07, r=0.15, h=0.18, col=TERRA if k % 2 == 0 else TERRA_L)
    o = kb.obj('dept_pot_stack'); return o, dict()


def potted_flowers(name, petal, centre, seed, pot_col=TERRA, kind='daisy'):
    def fn():
        rng = random.Random(seed); kb = KB()
        pot(kb, 0, 0, 0, r=0.15, h=0.2, col=pot_col)
        kb.rcyl((0, 0, 0.17), 0.14, 0.02, 'M_Paint', hexc('#4A3324'), n=14)
        leafy(kb, (0, 0, 0.27), 0.17, rng, n=12)
        if kind == 'daisy':
            for k in range(11):
                a = k * 2.4; rr = 0.13 * math.sqrt((k + 0.5) / 11)
                daisy_head(kb, (math.cos(a) * rr, math.sin(a) * rr, 0.36 + rng.uniform(0, 0.06)), petal=petal, centre=centre, r=0.055)
        else:
            for k in range(6):
                a = k * 1.1; rr = 0.1 if k else 0
                flowers(kb, (math.cos(a) * rr, math.sin(a) * rr, 0.36 + (0.04 if k == 0 else 0)), 0.07, petal, rng, n=11, size=0.032)
        o = kb.obj(name); return o, dict()
    return fn


def seed_rack():
    """An angled seed-packet display for a table top (image 4, centre)."""
    kb = KB()
    with kb.at(Rx(-0.35)):
        kb.rbox((0, 0, 0.17), (0.6, 0.04, 0.34), 'M_Wood', HONEY, r=0.01, segs=1)
        cols = ['#E9536B', '#F2C230', '#5DBB8A', '#F08A3A', '#8E6FD6', '#E9536B']
        for r_ in range(2):
            for c_ in range(3):
                x = -0.19 + c_ * 0.19; z = 0.1 + r_ * 0.15
                kb.rbox((x, 0.025, z), (0.16, 0.008, 0.13), 'M_Paper', IVORY, r=0.004, segs=1)
                kb.rbox((x, 0.03, z + 0.01), (0.12, 0.004, 0.07), 'M_Paint', P(cols[r_ * 3 + c_]), r=0.003, segs=1)
    kb.rbox((0, -0.05, 0.04), (0.6, 0.18, 0.08), 'M_Wood', HONEY_D, r=0.01, segs=1)
    o = kb.obj('dept_seed_rack'); return o, dict()


def toolbox():
    kb = KB()
    g = hexc('#5C7A3A')
    kb.rbox((0, 0, 0.11), (0.48, 0.24, 0.22), 'M_Paint', g, r=0.02, segs=1)
    kb.rbox((0, 0, 0.23), (0.5, 0.26, 0.04), 'M_Paint', shade(g, 0.08), r=0.012, segs=1)
    kb.rod((-0.12, 0, 0.26), (-0.12, 0, 0.32), 0.012, 'M_Paint', shade(g, -0.2)); kb.rod((0.12, 0, 0.26), (0.12, 0, 0.32), 0.012, 'M_Paint', shade(g, -0.2))
    kb.rod((-0.12, 0, 0.32), (0.12, 0, 0.32), 0.014, 'M_Paint', shade(g, -0.2))
    for sx in (-0.15, 0.15): kb.rbox((sx, 0.125, 0.2), (0.05, 0.01, 0.05), 'M_Metal', STEEL_L, r=0.005, segs=1)
    o = kb.obj('dept_toolbox'); return o, dict()


def soil_bag():
    kb = KB()
    kb.rbox((0, 0, 0.11), (0.5, 0.34, 0.22), 'M_Canvas', CREAM, r=0.09, segs=2)
    kb.rbox((0, 0.172, 0.12), (0.22, 0.004, 0.1), 'M_Paint', hexc('#6E9A3A'), r=0.003, segs=1)
    kb.sphere((0, 0.175, 0.12), 0.03, 'M_LeafBlob', hexc('#5FA34A'), subdiv=1, scale=(1.4, 0.2, 0.8))
    o = kb.obj('dept_soil_bag'); return o, dict()


def hose_coil():
    kb = KB()
    for k in range(4):
        kb.rcyl((0, 0, 0.03 + k * 0.05), 0.24, 0.04, 'M_Paint', hexc('#2E8A57'), n=24, caps=False)
        kb.rcyl((0, 0, 0.03 + k * 0.05), 0.19, 0.04, 'M_Paint', hexc('#257249'), n=24, caps=False)
    o = kb.obj('dept_hose_coil'); return o, dict()


def garden_table(seed=53):
    """The long gardening table on its green rug (image 4, centre): a honey top, a lower shelf of soil bags, pots, a hose coil
    and a green toolbox.  The top is free: the game puts the watering can, gloves, seed rack and flowers on it."""
    rng = random.Random(seed); kb = KB()
    w, d, h = 2.6, 0.9, 0.86
    kb.rbox((0, 0, h - 0.04), (w, d, 0.08), 'M_Wood', HONEY_L, r=0.02, segs=1)
    for sx in (-1, 1):
        for sy in (-1, 1):
            kb.rbox((sx * (w / 2 - 0.07), sy * (d / 2 - 0.07), (h - 0.08) / 2), (0.1, 0.1, h - 0.08), 'M_Wood', HONEY, r=0.015, segs=1)
    kb.rbox((0, 0, 0.16), (w - 0.1, d - 0.08, 0.05), 'M_Wood', HONEY, r=0.01, segs=1)
    kb.rbox((0, d / 2 - 0.06, h - 0.14), (w - 0.2, 0.04, 0.1), 'M_Wood', HONEY_D, r=0.01, segs=1)
    z = 0.185
    for k in range(2):
        kb.rbox((-0.85, -0.05 + k * 0.0, z + 0.11 + k * 0.2), (0.5, 0.34, 0.2), 'M_Canvas', CREAM, r=0.08, segs=2)
        kb.rbox((-0.85, 0.122, z + 0.11 + k * 0.2), (0.2, 0.004, 0.08), 'M_Paint', hexc('#6E9A3A'), r=0.003, segs=1)
    for k in range(3): pot(kb, -0.32, 0.18, z + k * 0.07, r=0.13, h=0.16, col=TERRA)
    for k in range(4):
        kb.rcyl((0.2, 0.0, z + 0.03 + k * 0.05), 0.24, 0.04, 'M_Paint', hexc('#2E8A57'), n=24, caps=False)
    g = hexc('#5C7A3A')
    kb.rbox((0.85, 0.05, z + 0.11), (0.46, 0.24, 0.22), 'M_Paint', g, r=0.02, segs=1)
    kb.rbox((0.85, 0.05, z + 0.23), (0.48, 0.26, 0.04), 'M_Paint', shade(g, 0.08), r=0.012, segs=1)
    for k in range(2): pot(kb, 0.85 + (k - 0.5) * 0.2, -0.24, z, r=0.09, h=0.14, col=TERRA_L)
    o = kb.obj('dept_garden_table'); return o, dict(top=h)


# ====================================================================== grocery
def fruit_crate(kb, x, y, z, w, d, fruit, rng):
    """A slatted wood crate full of fruit, tilted to the front a little by the caller's frame."""
    kb.rbox((x, y, z + 0.07), (w, d, 0.14), 'M_Wood', HONEY, r=0.012, segs=1)
    for k in range(3):
        kb.fbox((x, y + d / 2 + 0.002, z + 0.025 + k * 0.045), (w - 0.02, 0.004, 0.02), 'M_Wood', HONEY_D)
    kb.fbox((x, y + d / 2 + 0.006, z + 0.07), (0.16, 0.004, 0.05), 'M_Paper', IVORY)
    kind, cols = fruit
    r = {'apple': 0.045, 'orange': 0.044, 'cherry': 0.024, 'lemon': 0.04, 'tomato': 0.04}.get(kind, 0.04)
    nx = max(2, int((w - 0.04) / (2 * r))); ny = max(2, int((d - 0.04) / (2 * r)))
    for layer in range(2):
        for i in range(nx - layer):
            for j in range(ny - layer):
                px = x - (nx - 1 - layer) * r + i * 2 * r + rng.uniform(-0.004, 0.004)
                py = y - (ny - 1 - layer) * r + j * 2 * r + rng.uniform(-0.004, 0.004)
                pz = z + 0.12 + r * (0.6 + layer * 1.3)
                c = hexc(rng.choice(cols))
                kb.sphere((px, py, pz), r, 'M_Paint', c, subdiv=1, scale=(1, 1, 0.92))
                if kind == 'apple' and (i + j) % 2 == 0:
                    kb.rod((px, py, pz + r * 0.85), (px + 0.004, py, pz + r * 1.25), 0.003, 'M_Wood', wood('#6B4A33'), n=3)


def produce_stand(seed=61):
    """The grocery island (image 5, centre): a honey-wood stand, two tiers of shelves of jars and boxes in front, a sloped top of
    five fruit crates (red apples, green apples, cherries, a crate for the Meshy grapes and greens, oranges), leafy greens
    behind.  The game lays the Meshy bananas and grapes in their crates and sets the baguette basket at its side."""
    rng = random.Random(seed); kb = KB()
    w, d = 3.2, 1.5
    kb.rbox((0, 0, 0.05), (w + 0.1, d + 0.1, 0.1), 'M_Wood', HONEY_D, r=0.015, segs=1)
    kb.rbox((0, -0.1, 0.55), (w, d - 0.3, 0.9), 'M_Wood', HONEY, r=0.02, segs=1)
    # the front: two shelves of jars and boxes, framed
    kb.rbox((0, d / 2 - 0.25, 0.5), (w, 0.5, 0.06), 'M_Wood', HONEY_L, r=0.01, segs=1)
    kb.rbox((0, d / 2 - 0.25, 0.12), (w, 0.5, 0.06), 'M_Wood', HONEY_L, r=0.01, segs=1)
    for sx in range(5):
        kb.rbox((-w / 2 + 0.03 + sx * (w - 0.06) / 4, d / 2 - 0.25, 0.5), (0.05, 0.5, 0.86), 'M_Wood', HONEY, r=0.01, segs=1)
    kb.rbox((0, d / 2 - 0.25, 0.9), (w + 0.04, 0.52, 0.05), 'M_Paint', CREAM, r=0.012, segs=1)
    fills = ['#C9372C', '#E0612F', '#F0A43A', '#B23A48', '#F7E4B5']
    for bay in range(4):
        x0 = -w / 2 + 0.12 + bay * (w - 0.06) / 4
        for k in range(4):
            x = x0 + 0.06 + k * 0.17
            if (bay + k) % 3 == 1: box(kb, x, d / 2 - 0.2, 0.53, 0.14, 0.1, 0.2, ['#F3D27A', '#F6E7C8'][k % 2])
            else: jar(kb, x, d / 2 - 0.2, 0.53, fills[(bay + k) % 5], h=0.16, r=0.05)
            jar(kb, x, d / 2 - 0.2, 0.15, fills[(bay * 2 + k) % 5], h=0.16, r=0.05)
    # the sloped top: five crates of fruit
    fruits = [('apple', ['#D7262B', '#C81F25', '#E23A2E']), ('apple', ['#8CC63F', '#9AD04B', '#7DBA35']), ('cherry', ['#C4161C', '#A90F18', '#D9262A']),
              (None, None), ('orange', ['#F28C1E', '#F7A12E', '#EE8418'])]
    cw = (w - 0.1) / 5
    with kb.at(T(0, -0.05, 1.0) @ Rx(0.32)):
        kb.rbox((0, -0.05, -0.04), (w, 0.95, 0.06), 'M_Wood', HONEY_D, r=0.01, segs=1)
        for k, fr in enumerate(fruits):
            x = -w / 2 + 0.05 + cw * (k + 0.5)
            if fr[0]: fruit_crate(kb, x, 0.0, 0.0, cw - 0.05, 0.8, fr, rng)
            else:
                kb.rbox((x, 0.0, 0.07), (cw - 0.05, 0.8, 0.14), 'M_Wood', HONEY, r=0.012, segs=1)
                kb.rbox((x, 0.0, 0.13), (cw - 0.1, 0.75, 0.03), 'M_LeafBlob', hexc('#6BAE52'), r=0.01, segs=1)
    # leafy greens along the back, a raised back board
    kb.rbox((0, -d / 2 + 0.12, 1.25), (w, 0.2, 0.5), 'M_Wood', HONEY, r=0.015, segs=1)
    for k in range(9):
        leafy(kb, (-w / 2 + 0.2 + k * (w - 0.4) / 8, -d / 2 + 0.14, 1.58), 0.16, rng, n=6, cols=['#4F9A3A', '#5FAE45', '#3F8A35'], flat=0.5)
    o = kb.obj('dept_produce_stand'); return o, dict(grapes_crate=[round(-w / 2 + 0.05 + cw * 3.5, 3), 0.0])


def curved_shelf(seed=62):
    """A curved grocery shelf unit (image 5, the sides of the island): a quarter ring two tiers high, honey wood with a cream
    top, jars of sauce and jam and boxes of biscuits on its shelves.  Pivot: the centre of the ring; it curves from +x to +y."""
    rng = random.Random(seed); kb = KB()
    R0, R1 = 1.0, 1.55; h = 1.05; n = 10
    a0, a1 = 0.0, math.pi / 2
    def ring_slab(z, th, col, mat='M_Wood', r0=R0, r1=R1):
        for k in range(n):
            aa, bb = a0 + (a1 - a0) * k / n, a0 + (a1 - a0) * (k + 1) / n
            q = [(math.cos(aa) * r0, math.sin(aa) * r0, z), (math.cos(aa) * r1, math.sin(aa) * r1, z), (math.cos(bb) * r1, math.sin(bb) * r1, z), (math.cos(bb) * r0, math.sin(bb) * r0, z)]
            kb.prism(q, (0, 0, th), mat, col)
    ring_slab(0.0, 0.1, HONEY_D, r0=R0 + 0.03, r1=R1 - 0.03)
    ring_slab(0.1, 0.03, HONEY)
    ring_slab(0.52, 0.03, HONEY)
    ring_slab(h - 0.05, 0.06, CREAM, mat='M_Paint', r0=R0 - 0.03, r1=R1 + 0.03)
    for k in range(n):                # the back panel (inner radius)
        aa, bb = a0 + (a1 - a0) * k / n, a0 + (a1 - a0) * (k + 1) / n
        q = [(math.cos(aa) * R0, math.sin(aa) * R0, 0.1), (math.cos(bb) * R0, math.sin(bb) * R0, 0.1), (math.cos(bb) * (R0 + 0.04), math.sin(bb) * (R0 + 0.04), 0.1), (math.cos(aa) * (R0 + 0.04), math.sin(aa) * (R0 + 0.04), 0.1)]
        kb.prism(q, (0, 0, h - 0.15), 'M_Wood', HONEY)
    for a in (a0 + 0.02, (a0 + a1) / 2, a1 - 0.02):
        kb.rbox((math.cos(a) * (R0 + R1) / 2, math.sin(a) * (R0 + R1) / 2, h / 2), (0.05, R1 - R0, h - 0.1), 'M_Wood', HONEY, r=0.01, segs=1, rot=a)
    fills = ['#C9372C', '#E0612F', '#F0A43A', '#B23A48', '#F7E4B5']
    for tier, z in enumerate((0.13, 0.55)):
        for k in range(9):
            a = a0 + 0.12 + k * (a1 - a0 - 0.24) / 8
            x, y = math.cos(a) * (R1 - 0.2), math.sin(a) * (R1 - 0.2)
            if (k + tier) % 4 == 3: box(kb, x, y, z, 0.12, 0.1, 0.2, ['#F3D27A', '#F6E7C8', '#9CC97A'][k % 3], band=False)
            else:
                jar(kb, x, y, z, fills[(k + tier * 2) % 5], h=0.17, r=0.05)
    o = kb.obj('dept_curved_shelf'); return o, dict(top=h + 0.01, r0=R0, r1=R1)


def gold_planter(seed=63):
    """A gold-glazed pot with a bushy green plant (image 5: the corners of the island)."""
    rng = random.Random(seed); kb = KB()
    kb.rcyl((0, 0, 0), 0.17, 0.36, 'M_Ceramic', GOLDPOT, n=18, r2=0.22)
    kb.rcyl((0, 0, 0.34), 0.235, 0.05, 'M_Ceramic', shade(GOLDPOT, 0.1), n=18)
    kb.rcyl((0, 0, 0.36), 0.21, 0.03, 'M_Paint', hexc('#4A3324'), n=16)
    for k in range(16):
        a = k * 2.4 + rng.uniform(-0.2, 0.2); t = rng.uniform(0.35, 1.0)
        tip = (math.cos(a) * 0.36 * t, math.sin(a) * 0.36 * t, 0.5 + 0.35 * (1 - t * 0.6))
        kb.rod((0, 0, 0.38), tip, 0.008, 'M_Wood', wood('#5E7A3A'), n=4)
        with kb.at(T(tip) @ Rz(a) @ Ry(-0.6)):
            kb.sphere((0.1, 0, 0), 0.13, 'M_LeafBlob', hexc(rng.choice(GREENS)), subdiv=2, scale=(1.0, 0.5, 0.12))
    o = kb.obj('dept_gold_planter'); return o, dict()


# ====================================================================== signs and lamps
def cloud_outline(n=56):
    """The cloud board's outline (x, z) in metres: a 3.0 x 1.7 m cloud with three bumps along the top (the section images)."""
    pts = []
    W, H = 3.0, 1.7
    bumps = [(-0.78, 0.85, 0.55), (0.0, 1.12, 0.72), (0.8, 0.86, 0.52)]       # (x, z centre, radius)
    base_r = 0.42                                                             # the rounded bottom corners
    for k in range(n * 4):
        a = 2 * math.pi * k / (n * 4)
        dx, dz = math.cos(a), math.sin(a)
        # the outline is the boundary of the union: rounded rectangle (x -1.5..1.5, z 0..1.1) + three circles
        best = 0.0
        for t in [i * 0.01 for i in range(1, 400)]:
            x, z = dx * t, 0.75 + dz * t
            inside = False
            if abs(x) <= W / 2 and 0 <= z <= 1.05:
                cx = max(abs(x) - (W / 2 - base_r), 0.0); cz = max(base_r - z, z - (1.05 - base_r), 0.0)
                inside = cx * cx + cz * cz <= base_r * base_r
            if not inside:
                for bx, bz, br in bumps:
                    if (x - bx) ** 2 + (z - bz) ** 2 <= br * br: inside = True; break
            if inside: best = t
        pts.append((dx * best, 0.75 + dz * best))
    # keep it convex-free: return as is; the face is triangulated by a fan from the centre, which is inside
    return pts[::4]


CLOUD = None


def cloud_sign(section):
    """A cloud-shaped section sign (images 1-5): a white rim, a coloured back and sides, the face a texture (M_DeptSign_<id>,
    UV across the cloud's bounds: make_dept_textures.py draws the same cloud with the icon and the section's name).
    Pivot: the middle of the cloud's bottom edge; faces +Y; 3.0 x 1.9 m."""
    global CLOUD
    if CLOUD is None: CLOUD = cloud_outline()
    kb = KB()
    col = hexc(SECTIONS[section])
    pts = CLOUD
    xs = [p[0] for p in pts]; zs = [p[1] for p in pts]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    ctr = (0.0, 0.0, 0.75)
    # rim: the outline pushed out 0.07 m, white, 0.14 m deep
    def grow(p, d):
        dx, dz = p[0] - ctr[0], p[1] - ctr[2]; L = math.hypot(dx, dz) or 1
        return (p[0] + dx / L * d, p[1] + dz / L * d)
    rim = [grow(p, 0.08) for p in pts]
    m = len(pts)
    for k in range(m):
        a, b = rim[k], rim[(k + 1) % m]
        kb.face([(a[0], -0.07, a[1]), (b[0], -0.07, b[1]), (b[0], 0.07, b[1]), (a[0], 0.07, a[1])], 'M_Paint', hexc('#FFFFFF'), out=(a[0] + b[0], 0, a[1] + b[1] - 1.5))
    # the white rim's front ring and back face
    for k in range(m):
        a, b = rim[k], rim[(k + 1) % m]; c, e = pts[(k + 1) % m], pts[k]
        kb.face([(a[0], 0.07, a[1]), (b[0], 0.07, b[1]), (c[0], 0.07, c[1]), (e[0], 0.07, e[1])], 'M_Paint', hexc('#FFFFFF'), out=(0, 1, 0))
        kb.face([(ctr[0], -0.07, ctr[2]), (a[0], -0.07, a[1]), (b[0], -0.07, b[1])], 'M_Paint', shade(col, -0.1), out=(0, -1, 0))
    # the textured face, a little proud of the rim's front, a fan from the centre
    for k in range(m):
        a, b = pts[k], pts[(k + 1) % m]
        P3 = [(ctr[0], 0.072, ctr[2]), (a[0], 0.072, a[1]), (b[0], 0.072, b[1])]
        # wind it to face +Y here (a flip later would scramble the UVs): the normal's y is (a - c) x (b - c) . y
        ny = (a[1] - ctr[2]) * (b[0] - ctr[0]) - (a[0] - ctr[0]) * (b[1] - ctr[2])
        if ny < 0: P3 = [P3[0], P3[2], P3[1]]
        uv = [(1 - (p[0] - x0) / (x1 - x0), (p[2] - z0) / (z1 - z0)) for p in P3]
        kb.face(P3, 'M_DeptSign_' + section.capitalize(), (1, 1, 1, 1), uvs=uv)
    o = kb.obj('dept_sign_' + section)
    return o, dict(bounds=[round(x0, 4), round(x1, 4), round(z0, 4), round(z1, 4)], outline=[[round(p[0], 4), round(p[1], 4)] for p in pts])


def pendant():
    """A bronze dome pendant (images 1-5): pivot at the ceiling point, it hangs 1.2 m; a glowing diffuser under the dome."""
    kb = KB()
    kb.rcyl((0, 0, -0.03), 0.08, 0.03, 'M_Metal', BRONZE, n=14)
    kb.rod((0, 0, -0.03), (0, 0, -0.9), 0.008, 'M_PaintedMetal', hexc('#2E2925'), n=5)
    kb.rcyl((0, 0, -0.98), 0.04, 0.08, 'M_Metal', BRONZE, n=12)
    kb.rcyl((0, 0, -1.2), 0.36, 0.22, 'M_Metal', BRONZE, n=32, r2=0.09, caps=False)
    kb.rcyl((0, 0, -1.0), 0.09, 0.03, 'M_Metal', BRONZE, n=16)
    kb.rcyl((0, 0, -1.215), 0.365, 0.025, 'M_Metal', shade(BRONZE, -0.12), n=32)
    kb.rcyl((0, 0, -1.2), 0.34, 0.01, 'M_DeptGlow', GLOWC, n=32)
    kb.sphere((0, 0, -1.13), 0.09, 'M_DeptGlow', GLOWC, subdiv=2)
    o = kb.obj('dept_pendant'); return o, dict(drop=1.22)


def downlight():
    kb = KB()
    kb.rcyl((0, 0, -0.015), 0.11, 0.015, 'M_Paint', hexc('#F3EEE4'), n=18)
    kb.rcyl((0, 0, -0.02), 0.08, 0.008, 'M_DeptGlow', GLOWC, n=18)
    o = kb.obj('dept_downlight'); return o, dict()


JOBS = [('dept_shelf_cleaning', shelf_cleaning), ('dept_shelf_cleaning_b', shelf_cleaning_b), ('dept_shelf_grocery', shelf_grocery),
        ('dept_shelf_seeds', shelf_seeds), ('dept_shelf_pots', shelf_pots), ('dept_shelf_towels', shelf_towels), ('dept_appliance_hutch', appliance_hutch),
        ('dept_bookcase', bookcase), ('dept_glass_cabinet', glass_cabinet), ('dept_sideboard', sideboard), ('dept_nightstand', nightstand),
        ('dept_coffee_table', coffee_table), ('dept_chest_table', chest_table), ('dept_side_table_round', side_table_round),
        ('dept_side_table_square', side_table_square), ('dept_table_lamp', table_lamp), ('dept_floor_lamp', floor_lamp),
        ('dept_dining_table', dining_table), ('dept_vase_hydrangea', vase_hydrangea), ('dept_books', books_tray),
        ('dept_fridge', fridge), ('dept_range', range_stove), ('dept_hood', hood), ('dept_microwave', microwave), ('dept_toaster', toaster),
        ('dept_upper_cabinet', upper_cabinet), ('dept_display_counter', display_counter), ('dept_oval_counter', oval_counter),
        ('dept_round_display', round_display), ('dept_checkout', checkout), ('dept_mop_station', mop_station),
        ('dept_pegboard_tools', pegboard_tools), ('dept_pegboard_small', pegboard_small), ('dept_pot_stack', terracotta_stack),
        ('dept_pot_daisies', potted_flowers('dept_pot_daisies', '#F6CF3A', '#8A5A22', 71)),
        ('dept_pot_white_daisies', potted_flowers('dept_pot_white_daisies', '#FBF5E6', '#E8B830', 72, pot_col=hexc('#F2EAD9'))),
        ('dept_pot_pink', potted_flowers('dept_pot_pink', '#F08CB5', None, 73, kind='hydrangea')),
        ('dept_pot_purple', potted_flowers('dept_pot_purple', '#B07AD8', None, 74, pot_col=GOLDPOT, kind='hydrangea')),
        ('dept_seed_rack', seed_rack), ('dept_toolbox', toolbox), ('dept_soil_bag', soil_bag), ('dept_hose_coil', hose_coil),
        ('dept_garden_table', garden_table), ('dept_produce_stand', produce_stand), ('dept_curved_shelf', curved_shelf),
        ('dept_gold_planter', gold_planter), ('dept_pendant', pendant), ('dept_downlight', downlight)] + \
       [('dept_sign_' + s, (lambda s=s: cloud_sign(s))) for s in SECTIONS]


if __name__ == '__main__':
    reset()
    path = os.path.join(OUT, 'dept_furniture.json')
    report = json.load(open(path)) if os.path.exists(path) else {}
    for name, fn in JOBS:
        if ONLY and name not in ONLY:
            continue
        clear_scene()
        try:
            o, info = fn()
        except Exception as e:
            import traceback; traceback.print_exc()
            print('DEPTFURN FAILED', name, e, flush=True); continue
        mn = [min((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
        mx = [max((o.matrix_world @ v.co)[i] for v in o.data.vertices) for i in range(3)]
        info['size'] = [round(mx[i] - mn[i], 3) for i in range(3)]
        info['min'] = [round(v, 3) for v in mn]
        info['tris'] = sum(len(p.vertices) - 2 for p in o.data.polygons)
        info['materials'] = [m.name for m in o.data.materials]
        export([o], os.path.join(OUT, name + '.fbx'))
        report[name] = info
        print('DEPTFURN', name, info['tris'], info['size'], flush=True)
        if PREVIEW:
            from render_lib import render
            try:
                render(os.path.join(os.path.abspath(PREVIEW), name + '.png'), [o], w=420, h=360, elev=0.35, side=0.5, ground=False, samples=8, dist=1.25, yd=1.0, sun_az=160)
            except Exception as e:
                print('DEPTFURN preview failed', name, e)
    with open(path, 'w') as f:
        json.dump(report, f, indent=1, sort_keys=True)
    print('DEPTFURN done', len(report))
