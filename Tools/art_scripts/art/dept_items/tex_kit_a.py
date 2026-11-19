"""Textures for the kitchen items of b_kit_a (appliance displays and the triptych plaques)."""
from dept_items.textures import tex, crop


@tex('T_DeptItem_kit_a_range_display')
def range_display():
    """The retro range's little control screen (350 F, timer, - + play buttons)."""
    return crop('dept_kit_retro_range', (0.412, 0.209, 0.606, 0.297), (256, 128))


@tex('T_DeptItem_kit_a_mw_display')
def mw_display():
    """The microwave's glowing 12:05 clock."""
    return crop('dept_kit_chibi_microwave', (0.676, 0.336, 0.799, 0.423), (256, 128))


@tex('T_DeptItem_kit_a_fridge_icons')
def fridge_icons():
    """The sage fridge's dispenser icon strip (water drop, ice cubes, snowflake)."""
    return crop('dept_kit_sage_fridge', (0.197, 0.297, 0.383, 0.322), (256, 64))


@tex('T_DeptItem_kit_a_trip_cutlery')
def trip_cutlery():
    return crop('dept_kit_utensil_triptych', (0.070, 0.207, 0.312, 0.785), (256, 512))


@tex('T_DeptItem_kit_a_trip_coffee')
def trip_coffee():
    return crop('dept_kit_utensil_triptych', (0.380, 0.207, 0.621, 0.785), (256, 512))


@tex('T_DeptItem_kit_a_trip_wine')
def trip_wine():
    return crop('dept_kit_utensil_triptych', (0.687, 0.207, 0.934, 0.785), (256, 512))
