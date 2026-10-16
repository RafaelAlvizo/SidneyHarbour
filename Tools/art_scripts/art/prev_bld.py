"""Quick preview of a few shop-houses and cottages (see prev_buildings.py for the full set).
   python prev_bld.py -- <out.png>"""
import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from make_buildings import *
from render_lib import render
out = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'bld.png')
reset()
objs = [shophouse('s%d' % i, 1000 + i)[0] for i in range(5)] + [cottage('c%d' % i, 2000 + i)[0] for i in range(3)]
render(out, objs, w=1800, h=700, elev=0.3, side=0.25, lens=40, dist=0.75, samples=32, yd=1.0, sun_az=160)
