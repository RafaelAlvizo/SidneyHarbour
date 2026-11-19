"""Textures for the bedroom items, set B (bed_b)."""
from dept_items.textures import tex, crop


@tex('T_DeptItem_bed_b_leaf_pillow')
def leaf_pillow():
    """The cream throw pillow with blue leaf sprigs on the blue armchair (its piping included)."""
    return crop('dept_bed_blue_armchair_ottoman', (0.357, 0.236, 0.568, 0.437), (256, 256))
