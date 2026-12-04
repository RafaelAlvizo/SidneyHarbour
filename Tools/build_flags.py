"""Downloads the national flags for the nationality shown on the My Profile screen (one per country of SidNationality.CountryList).

    python Tools/build_flags.py

Source: flagcdn.com (free flag pictures, built on the MIT-licensed "flag-icons" set), 160 px wide, converted to RGBA PNG.
Written to Assets/Sidney/Resources/UI/Flags/<code in lower case>.png with a texture meta in the shape of the project's other UI pictures
(Login/avatar-grandpa.png.meta is the template; no mipmaps, bilinear), so the same files import identically on every machine.
Files that already exist are kept; delete one to fetch it again.  Needs Pillow and an internet connection.
"""
import hashlib
import io
import os
import re
import sys
import urllib.request

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..")
CS = os.path.join(ROOT, "Assets", "Sidney", "Scripts", "Game", "Account", "SidNationality.cs")
OUT = os.path.join(ROOT, "Assets", "Sidney", "Resources", "UI", "Flags")
TEMPLATE_META = os.path.join(ROOT, "Assets", "Sidney", "Resources", "UI", "Login", "avatar-grandpa.png.meta")
WIDTH = 160


def codes():
    text = open(CS, encoding="utf-8").read()
    block = text[text.index("const string CountryList"):]
    block = block[:block.index(";")]
    joined = "".join(re.findall(r'"([^"]*)"', block))
    return [item[:2] for item in joined.split("|") if item]


def write_meta(name, size):
    text = open(TEMPLATE_META, encoding="utf-8").read()
    base = os.path.splitext(name)[0]
    h = hashlib.md5(("flags/" + name).encode()).hexdigest()
    uid = int(h[:15], 16)
    text = re.sub(r"^guid: \w+", "guid: " + h, text, count=1, flags=re.M)
    text = text.replace("avatar-grandpa_0", base + "_0")
    text = re.sub(r"(213: )\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(internalID: )(?!0\b)\d+", r"\g<1>%d" % uid, text)
    text = re.sub(r"(%s_0): \d+" % re.escape(base), r"\1: %d" % uid, text)
    text = re.sub(r"(spriteID: )(?!\s*$)[0-9a-f]{32}", r"\g<1>%s0800000000000000" % h[16:32], text)
    text = re.sub(r"width: 192", "width: %d" % size[0], text)
    text = re.sub(r"height: 192", "height: %d" % size[1], text)
    with open(os.path.join(OUT, name + ".meta"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def main():
    os.makedirs(OUT, exist_ok=True)
    wanted = sorted(set(codes()))
    missing = []
    for code in wanted:
        name = code.lower() + ".png"
        path = os.path.join(OUT, name)
        if os.path.exists(path):
            continue
        try:
            with urllib.request.urlopen("https://flagcdn.com/w%d/%s.png" % (WIDTH, code.lower()), timeout=30) as r:
                img = Image.open(io.BytesIO(r.read())).convert("RGBA")
        except Exception as e:  # noqa: BLE001
            print("FAILED", code, e)
            missing.append(code)
            continue
        img.save(path)
        write_meta(name, img.size)
    print("%d countries, %d flags in %s, missing: %s" % (len(wanted), len([f for f in os.listdir(OUT) if f.endswith(".png")]), OUT, missing or "none"))
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main())
