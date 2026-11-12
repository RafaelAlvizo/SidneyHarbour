"""Contact sheet of PNGs: closet_sheet.py <out.png> <columns> <cell w> <cell h> <png> [<png> ...] (nearest-neighbour resize)."""
import os, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parent.parent
os.environ['TEMP'] = os.environ['TMP'] = str(ROOT / 'LocalToolData/Temp')
import bpy, numpy as np

out, cols, cw, ch = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4])
files = []
for a in sys.argv[5:]:
    files += sorted(Path(a).resolve().parent.glob(Path(a).name)) if '*' in a else [Path(a).resolve()]
out = str(Path(out).resolve())
rows = (len(files) + cols - 1) // cols
sheet = np.ones((rows * ch, cols * cw, 4), dtype=np.float32)
for i, f in enumerate(files):
    im = bpy.data.images.load(str(f)); w, h = im.size
    px = np.empty(w * h * 4, dtype=np.float32); im.pixels.foreach_get(px); px = px.reshape(h, w, 4)
    ys = (np.arange(ch) * h / ch).astype(int); xs = (np.arange(cw) * w / cw).astype(int)
    cell = px[ys][:, xs]
    r = rows - 1 - i // cols; c = i % cols
    a = cell[:, :, 3:4]
    sheet[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw, :3] = cell[:, :, :3] * a + sheet[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw, :3] * (1 - a)
    bpy.data.images.remove(im)
    print(i, f.stem)
res = bpy.data.images.new('sheet', cols * cw, rows * ch, alpha=True)
res.pixels.foreach_set(sheet.ravel()); res.filepath_raw = out; res.file_format = 'PNG'; res.save()
