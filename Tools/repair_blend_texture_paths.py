"""Make the editable resident .blend files resolve the downloaded textures locally."""
import bpy,pathlib
root=pathlib.Path(__file__).resolve().parents[1]
textures=root/'Assets/Harbor/City/CharacterTextures'
for name in ['ResidentMale','ResidentFemale']:
 path=root/'ArtSource/City'/(name+'.blend');bpy.ops.wm.open_mainfile(filepath=str(path))
 fixed=0
 for image in bpy.data.images:
  candidate=textures/pathlib.Path(image.filepath).name
  if candidate.exists():image.filepath=str(candidate);fixed+=1
 bpy.ops.wm.save_as_mainfile(filepath=str(path));print('TEXTURES_LINKED',name,fixed,flush=True)
