"""Textures for the stitching room items (sew_a): crops of the reference art that cannot be modelled."""
from PIL import Image
from dept_items.textures import tex, crop, circle_mask, ref

HOOPS = 'dept_sew_embroidery_hoops'
FABRIC = (238, 228, 210)        # the cream hoop linen, fills the parts of a crop hidden behind another hoop


@tex('T_DeptItem_sew_cross_stitch')
def cross_stitch():
    return crop('dept_sew_floral_cross_stitch', (0.115, 0.12, 0.84, 0.84), (512, 512))


def _hoop(cx, cy, r):
    im = ref(HOOPS)
    c = im.crop((cx - r, cy - r, cx + r, cy + r)).resize((256, 256), Image.LANCZOS)
    return circle_mask(c, FABRIC)


@tex('T_DeptItem_sew_hoop_koala')
def hoop_koala():
    return _hoop(689, 368, 276)


@tex('T_DeptItem_sew_hoop_wren')
def hoop_wren():
    return _hoop(372, 725, 272)


@tex('T_DeptItem_sew_hoop_kookaburra')
def hoop_kookaburra():
    return _hoop(913, 803, 280)


@tex('T_DeptItem_sew_board_floral')
def board_floral():
    """The blue-and-white floral cover of the ironing board (the flat middle of the board, no edges)."""
    return crop('dept_sew_ironing_board', (0.352, 0.265, 0.597, 0.75), (256, 1024))


@tex('T_DeptItem_sew_machine_fabric')
def machine_fabric():
    """The cream floral remnant draped over the sewing machine bed."""
    return crop('dept_sew_sewing_machine', (0.15, 0.605, 0.30, 0.87), (256, 256))
