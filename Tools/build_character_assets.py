"""Builds the backdrop of the character screen (Assets/Sidney/Resources/UI/Customizer/background.png), SH-052.

    python Tools/build_character_assets.py

The approved design (Docs/character-creation/reference) shows the game's own dressing room
(Assets/Sidney/Resources/Avatars/background_costumization.png) at the size the old screen drew it (1920 wide), moved 388 px
to the left so the lamp and the rug sit at x = 572, sharp where the character stands and out of focus either side of that:
softly to the left of x 320, and behind a frosted, slightly darker pane from x 686 on.  The sharp part (x 392..682) is
taken from the game's picture; the out-of-focus sides are the design's own pixels, with the parts the design covers (the
"Your look" card, the Turn left button, the panel, the character's right arm and the tip of its shadow) filled in from
what is around them.

Needs Pillow.  Texture settings are written next to the PNG so the import is the same on every machine.
"""
import hashlib
import os
import re
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..")
OUT = os.path.join(ROOT, "Assets", "Sidney", "Resources", "UI", "Customizer")
ROOM = os.path.join(ROOT, "Assets", "Sidney", "Resources", "Avatars", "background_costumization.png")
REFERENCE = os.path.join(ROOT, "Docs", "character-creation", "reference", "hair.png")
TEMPLATE_META = os.path.join(ROOT, "Assets", "Sidney", "Resources", "UI", "Login", "avatar-grandpa.png.meta")

W, H = 1920, 1080
SHIFT = 388                      # the room's middle (x 960 when it fills the screen) stands at x 572
LEFT = (380, 392)                # the design's pixels up to the first number, the game's picture from the second
RIGHT = (682, 690)               # the game's picture up to the first number, the design's pixels from the second
ARM = (714, 205, 962)            # the design is covered by the character left of this x, between these two rows
SHADOW_TIP = (731, 880, 970)     # ...and by the tip of its shadow left of this x, between these two rows
TURN_RIGHT = (694, 974, 1050)    # ...and by the right end of the Turn right button
TURN_LEFT = (304, 972, 1052)     # the left end of the Turn left button: the game's picture from this x, between these rows


def write_meta(name, size, max_size=2048):
    """A texture meta in the shape Unity writes for the project's other UI pictures (Login/avatar-grandpa.png.meta is the template)."""
    text = open(TEMPLATE_META, encoding="utf-8").read()
    h = hashlib.md5(("customizer/" + name).encode()).hexdigest()
    uid = int(h[:15], 16)
    stem = os.path.splitext(os.path.basename(name))[0]
    text = re.sub(r"^guid: \w+", "guid: " + h, text, count=1, flags=re.M)
    text = text.replace("avatar-grandpa_0", stem + "_0")
    text = re.sub(r"(213: )\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(internalID: )(?!0\b)\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(%s_0): \d+" % re.escape(stem), r"\1: %d" % uid, text)
    text = re.sub(r"(spriteID: )(?!\s*$)[0-9a-f]{32}", r"\g<1>%s0800000000000000" % h[16:32], text)
    text = re.sub(r"width: 192", "width: %d" % size[0], text)
    text = re.sub(r"height: 192", "height: %d" % size[1], text)
    text = re.sub(r"enableMipMap: \d", "enableMipMap: 0", text)
    text = re.sub(r"maxTextureSize: \d+", "maxTextureSize: %d" % max_size, text)
    text = re.sub(r"spriteMeshType: \d", "spriteMeshType: 0", text)
    text = re.sub(r"textureCompression: \d", "textureCompression: 2", text)      # high quality: a full-screen picture
    with open(os.path.join(OUT, name + ".meta"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def soft_sides(reference):
    """The design's out-of-focus sides, with everything the design draws over them filled in from around it."""
    reference = reference.copy()
    # behind the character's arm and the tip of its shadow the pane is as it is just right of them (it hardly changes sideways)
    for limit, top, bottom in (ARM, SHADOW_TIP, TURN_RIGHT):
        column = reference.crop((limit, top, limit + 1, bottom))
        reference.paste(column.resize((limit - RIGHT[0] + 2, bottom - top)), (RIGHT[0] - 2, top))
    known = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(known)
    d.rectangle((0, 0, LEFT[1] + 2, H), fill=255)               # left of the character
    d.rectangle((RIGHT[0] - 2, 0, 944, H), fill=255)            # between the character and the panel
    d.rectangle((944, 0, W, 33), fill=255)                      # above, below and right of the panel
    d.rectangle((944, 1051, W, H), fill=255)
    d.rectangle((1887, 0, W, H), fill=255)
    d.rectangle((28, 28, 292, 162), fill=0)                     # the "Your look" card and its lip
    # start the holes from the average of what is known, then let the known pixels spread into them, coarse to fine
    mean = reference.resize((1, 1), Image.BOX).getpixel((0, 0))
    cur = Image.composite(reference, Image.new("RGB", (W, H), mean), known)
    for radius, times in ((160, 4), (80, 6), (40, 8), (20, 10), (10, 10), (5, 8)):
        for _ in range(times):
            cur = Image.composite(reference, cur.filter(ImageFilter.GaussianBlur(radius)), known)
    return cur


def main():
    os.makedirs(OUT, exist_ok=True)
    reference = Image.open(REFERENCE).convert("RGB")
    assert reference.size == (W, H), reference.size
    room = Image.open(ROOM).convert("RGB")
    room = room.resize((W, round(room.height * W / room.width)), Image.LANCZOS)
    sharp = Image.new("RGB", (W, H))
    sharp.paste(room.crop((SHIFT, 0, W, H)), (0, 0))
    focus = Image.new("L", (W, 1), 0)
    for x in range(W):
        a = 0.0
        if LEFT[1] <= x <= RIGHT[0]: a = 1.0
        elif LEFT[0] < x < LEFT[1]: a = (x - LEFT[0]) / float(LEFT[1] - LEFT[0])
        elif RIGHT[0] < x < RIGHT[1]: a = (RIGHT[1] - x) / float(RIGHT[1] - RIGHT[0])
        focus.putpixel((x, 0), round(a * 255))
    focus = focus.resize((W, H))
    ImageDraw.Draw(focus).rectangle((TURN_LEFT[0], TURN_LEFT[1], LEFT[1], TURN_LEFT[2]), fill=255)
    focus = focus.filter(ImageFilter.GaussianBlur(4))
    out = Image.composite(sharp, soft_sides(reference), focus)
    out.save(os.path.join(OUT, "background.png"), optimize=True)
    write_meta("background.png", out.size)
    print("wrote background.png", out.size)


if __name__ == "__main__":
    main()
