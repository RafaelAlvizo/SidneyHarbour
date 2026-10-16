import sys, os; sys.path.insert(0, os.path.dirname(__file__))
from make_buildings import *
from render_lib import render
reset()
o=shophouse('s', 1002)[0]
render('/home/claude/art/out/one.png', [o], w=900, h=700, elev=0.15, side=0.3, lens=50, dist=0.8, samples=32, yd=1.0, sun_az=160, ground=False)
