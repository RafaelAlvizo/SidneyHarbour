"""The player's own car (v0.7 storybook pass): ref5's powder-blue retro mini - cream roof, pillars
and bumpers, big round headlights in cream bezels, amber indicators, grille + emblem, round tail
lights, chunky tyres with pale hubcaps, mirrors, seats and steering wheel behind clear glass, and a
roof rack with a strapped brown suitcase, a rolled green sleeping mat and a little plant.
Wheels are separate children Wheel_FL/FR/RL/RR pivoted at their centres (wheelbase 2.16, r 0.34).

    python make_player_car.py -- <out dir>      ->  <out>/Assets/Sidney/Props/vehicle_player.fbx"""
import sys, os, math
sys.path.insert(0, os.path.dirname(__file__))
from cozylib import *
from toylib import tris_recursive
import make_vehicles as mv

OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(os.path.dirname(__file__), 'export')
PROPS = OUT + '/Assets/Sidney/Props/'


def car():
    return mv.build_car('vehicle_player', 'mini', 'blue', rack=True, cargo='luggage', seed=7)


if __name__ == '__main__':
    reset()
    o = car()
    print('tris vehicle_player', tris_recursive(o))
    export([o], PROPS + 'vehicle_player.fbx')
    print('exported vehicle_player')
