"""Image -> 3D with the TRELLIS.2 Space on Hugging Face (gradio_client, token from HF_TOKEN).
The Space has no multi-image endpoint, so only the front view is sent.
python trellis_generate.py <front.png> <out.glb> [seed]"""
import os, sys, shutil, time
from gradio_client import Client, handle_file

img, out = sys.argv[1], sys.argv[2]
seed = int(sys.argv[3]) if len(sys.argv) > 3 else 1
t0 = time.time()
c = Client('microsoft/TRELLIS.2', token=os.environ['HF_TOKEN'], verbose=False)
c.predict(api_name='/start_session')
pre = c.predict(handle_file(img), api_name='/preprocess_image')
print('preprocessed', pre, '%.0fs' % (time.time() - t0))
c.predict(handle_file(pre if isinstance(pre, str) else pre['path']), seed, '1024',
          7.5, 0.7, 12, 5.0, 7.5, 0.5, 12, 3.0, 1.0, 0.0, 12, 3.0, api_name='/image_to_3d')
print('generated %.0fs' % (time.time() - t0))
target = int(os.environ.get('TRELLIS_FACES', '250000'))
glb, dl = c.predict(target, 2048, api_name='/extract_glb')
print('extract target', target)
src = glb if isinstance(glb, str) else glb.get('path')
os.makedirs(os.path.dirname(out), exist_ok=True)
shutil.copy(src, out)
print('saved', out, os.path.getsize(out) // 1024, 'KB  %.0fs' % (time.time() - t0))
