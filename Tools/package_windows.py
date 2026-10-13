"""Package only the portable Windows player, instructions, and redistribution credits."""
from pathlib import Path
import zipfile,hashlib,json
root=Path(__file__).resolve().parents[1]
player=root/'Builds/Windows'
target=root/'Builds/SidneyHarbor-Windows.zip'
instructions='''SIDNEY HARBOR — BY THE SEA 0.3.0

Extract this whole archive, then run SidneyHarbor.exe.
Keep the executable, SidneyHarbor_Data, and supporting files together.

WASD / mouse: walk / look. Shift: faster. E: interact or hold for a chore.
Tab: commissions. M: map. I: inventory. H: decorate inside your cottage.
C: character style. B: emotes. J: friendship, activities and postcards.
V: first/third-person view. Scroll: camera distance in third person.
Escape: close or pause. F11: fullscreen.
Decorating: aim at the floor, left click to place, Q/R to rotate.
Quilting: 1–4 selects fabric; click patches; Space makes a timed stitch.

Start at the mailbox outside cottage 16. Accept a commission at the quay,
buy two linen and one thread, sew at home, deliver the quilt, and decorate.
The pause screen includes settings, controls, and return-to-entrance.
Visit Nora by the Beacon Green fountain for a neighborhood picnic errand.
Buy 2 vegetable baskets and 1 loaf, pack them at your cottage kitchen,
and bring the picnic back to Nora. M lets you choose a destination marker.

Seventeen shops have walkable interiors. Enter a doorway and approach the
counter: E opens the shop or activity. Other houses are private; cottage 16
is yours. Furnish it with nine pieces and choose its wall colour under C.

Try catch-and-release fishing on the old pier; serve orders in the cafes;
arrange bouquets at the florists; and visit the social club for Complete the
Stitch, The Notions Cabinet, and Thread Rush. Your original quilt commissions
remain at the cottage sewing table. Activity instructions appear before play.
Three wins in each activity pay coins per day; further games are practice.
Rest at home to begin a new day. Follow map destinations and collect postcards.

Talk to neighbours with E, type a message, and give a small owned gift.
Conversations use local authored responses. No internet, accounts or online
players are involved. Select from six character presets, eight outfit colours,
and four skin tones. Wave, cheer, dance, or sit on an unoccupied quay bench.

Progress saves locally and keeps a backup. This is an offline single-player
game inspired by Sidney, BC, and the user's original StitchingGame.
See CREDITS for free asset sources and font licenses.
'''
with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED,compresslevel=6) as archive:
 for path in sorted(player.rglob('*')):
  if path.is_file():archive.write(path,path.relative_to(player).as_posix())
 archive.writestr('READ ME.txt',instructions)
 archive.write(root/'ATTRIBUTIONS.md','CREDITS/ATTRIBUTIONS.md')
 for path in (root/'ArtSource/City/Quaternius').rglob('License*.txt'):archive.write(path,'CREDITS/'+path.parent.name.replace(' ','_')+'-'+path.name)
 for path in (root/'ArtSource/City/Kenney').rglob('License*.txt'):archive.write(path,'CREDITS/Kenney-Car-Kit-'+path.name)
 for path in (root/'Assets/Harbor/Resources/Fonts').glob('*.txt'):archive.write(path,'CREDITS/'+path.name)
digest=hashlib.file_digest(target.open('rb'),'sha256').hexdigest()
report={'archive':str(target),'bytes':target.stat().st_size,'sha256':digest,'playerBytes':sum(p.stat().st_size for p in player.rglob('*') if p.is_file())}
(root/'Reports/package.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report,indent=2))
