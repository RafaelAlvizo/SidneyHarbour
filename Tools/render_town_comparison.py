"""Create a local, dependency-free before/after viewer; reject mismatched cameras."""
import html
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REPORT = ROOT / "Reports/Sidney/TownOverhaul"
before = json.loads((REPORT / "before/cameras.json").read_text())
after = json.loads((REPORT / "after/cameras.json").read_text())
for key in ("views", "width", "height", "seed", "minutes", "weather"):
    if before[key] != after[key]:
        raise SystemExit(f"Comparison rejected: {key} differs")
titles = ["Beacon Avenue", "South residential", "North residential", "Marina", "Shoreline", "Shell park"]
cards = []
for view, title in zip(before["views"], titles):
    name = view["id"]
    for stage in ("before", "after"):
        if not (REPORT / stage / f"{name}.png").exists():
            raise SystemExit(f"Missing {stage}/{name}.png")
    cards.append(f'''<section><h2>{title}</h2><div class="comparison">
      <img src="after/{name}.png" alt="After: {title}">
      <div class="before"><img src="before/{name}.png" alt="Before: {title}"></div>
      <span class="label left">Before</span><span class="label right">After</span>
      <input type="range" min="0" max="100" value="50" aria-label="Compare {title}"
        oninput="this.parentElement.style.setProperty('--cut',this.value+'%')">
    </div><details><summary>Fixed camera</summary><pre>{html.escape(json.dumps(view, indent=2))}</pre></details></section>''')
page = '''<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Sidney Harbour — fixed camera comparison</title><style>
*{box-sizing:border-box}body{margin:0;background:#eff3ef;color:#243b35;font:16px/1.6 system-ui,sans-serif}
main{max-width:1240px;margin:auto;padding:40px 24px}h1{font-size:32px;margin:0}p{max-width:850px}
section{margin:36px 0}h2{font-size:21px}.comparison{--cut:50%;position:relative;aspect-ratio:16/9;overflow:hidden;background:#d3ddd6;border-radius:8px}
.comparison img{display:block;width:100%;height:100%;object-fit:contain}.before{position:absolute;inset:0;clip-path:inset(0 calc(100% - var(--cut)) 0 0)}
.comparison:after{content:"";position:absolute;left:var(--cut);top:0;bottom:0;width:2px;background:white;pointer-events:none}
.label{position:absolute;top:14px;background:#1d302ccf;color:white;padding:4px 12px;border-radius:4px}.left{left:14px}.right{right:14px}
input[type=range]{position:absolute;bottom:16px;left:10%;width:80%;z-index:2;accent-color:#fff}details{font-size:13px;margin-top:8px}pre{white-space:pre-wrap}
a{color:#145d67}footer{padding:24px 0;font-size:14px}
</style><main><h1>Sidney Harbour</h1><p>Six fixed views before and after the town overhaul. Drag each slider to compare. Both sets use 1600 × 900 pixels, sunny 13:00 lighting, the same camera positions, fields of view, and starting random seed. Moving residents, traffic, and water animation can differ. The after views show the populated neighborhood following a confirmed home choice.</p>
<p><a href="before/cameras.json">Before camera manifest</a> · <a href="after/cameras.json">After camera manifest</a> · <a href="REPORT.md">Audit and validation report</a></p>
''' + "\n".join(cards) + '''<footer>Captured from the actual Unity player. Normal player saves were not used.</footer></main></html>'''
(REPORT / "comparison.html").write_text(page, encoding="utf-8")
(REPORT / "camera-comparison.json").write_text(json.dumps({"pass": True, "views": len(cards), "matched": ["camera transforms", "FOV", "resolution", "seed", "time", "weather"]}, indent=2))
print(f"PASS: {len(cards)} matching camera pairs; {REPORT / 'comparison.html'}")
