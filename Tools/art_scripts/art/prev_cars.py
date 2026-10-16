"""Legacy entry point - use prev_vehicles.py.   python prev_cars.py -- <out dir>  (renders the car line-up)"""
import sys, os, runpy
sys.path.insert(0, os.path.dirname(__file__))
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [os.path.join(os.path.dirname(__file__), 'out')]
sys.argv = [sys.argv[0], '--', args[0], 'cars'] + args[1:]
runpy.run_path(os.path.join(os.path.dirname(__file__), 'prev_vehicles.py'), run_name='__main__')
