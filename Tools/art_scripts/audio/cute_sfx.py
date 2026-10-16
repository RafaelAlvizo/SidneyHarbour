"""Cute synthesized sound effects (numpy + wave, no ffmpeg needed):
boing (cartoon bump), bonk (soft thud), hop (jump), pop (land / UI), tick (traffic light).
    python cute_sfx.py <out dir>   ->  <out>/Assets/Sidney/Resources/Audio/*.wav"""
import sys, os, wave
import numpy as np

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
DIR = os.path.join(OUT, 'Assets', 'Sidney', 'Resources', 'Audio')
SR = 44100


def env(n, a=0.005, r=0.2):
    t = np.arange(n) / SR
    e = np.minimum(1, t / max(a, 1e-4)) * np.exp(-t / max(r, 1e-4))
    return e


def write(name, x):
    x = x / max(1e-6, np.abs(x).max()) * 0.85
    os.makedirs(DIR, exist_ok=True)
    with wave.open(os.path.join(DIR, name + '.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())
    print('wrote', name)


def sweep(f0, f1, dur, wob=0.0, wobf=0.0, shape='sine'):
    n = int(SR * dur); t = np.arange(n) / SR
    f = f0 * (f1 / f0) ** (t / dur) * (1 + wob * np.sin(2 * np.pi * wobf * t))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return np.sin(ph) if shape == 'sine' else np.sign(np.sin(ph)) * 0.3 + np.sin(ph) * 0.7


rng = np.random.default_rng(1)
# boing: a springy downward-then-up wobble
b = sweep(520, 140, 0.55, wob=0.25, wobf=22) * env(int(SR * 0.55), 0.004, 0.22)
write('boing', b + 0.3 * sweep(1040, 280, 0.55, wob=0.25, wobf=22) * env(int(SR * 0.55), 0.004, 0.1))
# bonk: soft wooden thud
n = int(SR * 0.25)
bonk = sweep(260, 90, 0.25) * env(n, 0.002, 0.06) + rng.normal(0, 1, n) * env(n, 0.001, 0.015) * 0.4
write('bonk', bonk)
# hop: quick rising chirp
write('hop', sweep(300, 900, 0.16) * env(int(SR * 0.16), 0.004, 0.08))
# pop: tiny landing pop
n = int(SR * 0.09)
write('pop', sweep(700, 220, 0.09) * env(n, 0.001, 0.025) + rng.normal(0, 1, n) * env(n, 0.001, 0.008) * 0.25)
# tick: crisp light click for signals / UI
n = int(SR * 0.05)
write('tick', sweep(2400, 1800, 0.05) * env(n, 0.0005, 0.008))
# whee: a happy little slide-whistle for when someone gets bumped
write('whee', sweep(400, 1300, 0.35, wob=0.04, wobf=9) * env(int(SR * 0.35), 0.01, 0.2))
