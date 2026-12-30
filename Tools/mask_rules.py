"""Where on a character its hair is, told by place and colour together ("lengths", "streaks" and "whites" of Tools/characters.json).

Shared by Tools/prepare_character.py (which vertices move with the head) and Tools/limit_masks.py (which texels take the hair
colour), so both read the settings alike; what they mean is explained at the top of limit_masks.py.  at: places (..., 3) with
the soles at 0 and the front towards +y; col: their colours (0 to 1); hgt: the character's height.  numpy only.
"""
import numpy as np


def lengths(at, hgt, bands):
    """Hair over clothes of its own colour, told by place alone.  Returns (which places the rule decides, which of them are hair):
    everything below the top of the highest band is decided; hair is what lies in a band, behind it or out to its side."""
    x, y, z = np.abs(at[..., 0]) / hgt, at[..., 1] / hgt, at[..., 2] / hgt; is_hair = np.zeros(x.shape, bool)
    for low, high, behind, aside, aside_behind in bands: is_hair |= (z >= low) & (z < high) & ((y < behind) | ((x > aside) & (y < aside_behind)))
    return z < max(b[1] for b in bands), is_hair


def streaks(at, hgt, col, m, zone):
    """Pale streaks of the hair: as light as the skin but yellower (less blue for their green)."""
    x, y, z = np.abs(at[..., 0]) / hgt, at[..., 1] / hgt, at[..., 2] / hgt
    red = np.maximum(col[..., 0], .05); g, b = col[..., 1] / red, col[..., 2] / red
    half, top, edge = (list(zone['face']) + [0])[:3]
    there = (x < zone['arms']) & (z > zone['floor']) & ~((x < half) & (z < top) & (y > edge)) & (m[..., 1] < .3) & (m[..., 3] > .5)
    if zone.get('dark'): return there & (g > .3) & (g < .82) & (b < .72) & (col[..., 0] < .66)
    if zone.get('pale'): return there & (b > .76) & (g < 1.02) & (col.max(-1) > .3)
    return there & (g < .81) & (g - b > .19) & (col.max(-1) > .35)


def whites(at, hgt, col, rule):
    """A white shirt under silver hair: below a height, lighter than the hair ever is, or (a third number) further out than it reaches."""
    out = np.abs(at[..., 0]) / hgt > (rule[2] if len(rule) > 2 else 9)
    return (at[..., 2] / hgt < rule[0]) & ((col @ np.array([.299, .587, .114]) > rule[1]) | out)
