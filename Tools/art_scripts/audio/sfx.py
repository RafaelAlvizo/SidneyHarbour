"""Synthesised sound effects: soft footsteps per surface (four variations each), the
little car (engine loop, friendly horn, door, bump) and a few UI touches."""
import numpy as np, os, subprocess, sys, wave
SR = 44100
OUT = sys.argv[1] if len(sys.argv) > 1 else '/home/claude/audio/out'
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)


def t(d): return np.arange(int(SR * d)) / SR


def env(n, a, d, curve=4.0):
    x = np.arange(n) / SR
    e = np.minimum(1, x / max(a, 1e-4)) * np.exp(-np.maximum(0, x - a) * curve / max(d, 1e-4))
    return e


def bandpass(x, lo, hi):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR)
    w = np.exp(-0.5 * (np.maximum(0, lo - f) / (lo * 0.35 + 1)) ** 2) * np.exp(-0.5 * (np.maximum(0, f - hi) / (hi * 0.35 + 1)) ** 2)
    return np.fft.irfft(X * w, len(x))


def lowpass(x, fc): return bandpass(x, 1, fc)


def save(name, x, gain=0.8, q=5):
    x = np.asarray(x, dtype=np.float64)
    pk = np.max(np.abs(x)) + 1e-9
    x = x / pk * gain
    wav = os.path.join(OUT, name + '.wav')
    with wave.open(wav, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype(np.int16).tobytes())
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', wav, '-c:a', 'libvorbis', '-q:a', str(q), os.path.join(OUT, name + '.ogg')], check=True)
    os.remove(wav)


# ---------------------------------------------------------------- footsteps
def step_stone(i):
    n = int(SR * 0.16); x = np.zeros(n)
    noise = rng.standard_normal(n)
    heel = bandpass(noise, 900 + 200 * i, 4200) * env(n, 0.002, 0.03, 5)
    thump = np.sin(2 * np.pi * (85 + 10 * i) * t(0.16)) * env(n, 0.003, 0.04, 6)
    scuff = bandpass(rng.standard_normal(n), 2500, 7000) * env(n, 0.02, 0.06, 4) * 0.25
    x = heel * 0.8 + thump * 0.9 + np.roll(scuff, int(SR * 0.025))
    return lowpass(x, 7000)


def step_wood(i):
    n = int(SR * 0.2)
    knock = np.zeros(n)
    for f, a, d in [(180 + 15 * i, 1.0, 0.07), (420 + 30 * i, 0.55, 0.05), (760 + 40 * i, 0.3, 0.035)]:
        knock += a * np.sin(2 * np.pi * f * t(0.2)) * env(n, 0.002, d, 5)
    click = bandpass(rng.standard_normal(n), 1500, 5000) * env(n, 0.001, 0.012, 6) * 0.6
    return knock + click


def step_grass(i):
    n = int(SR * 0.22)
    base = rng.standard_normal(n)
    # granular rustle: many tiny bursts
    gr = np.zeros(n)
    for k in range(26):
        p = int(rng.uniform(0, 0.12) * SR); L = int(SR * rng.uniform(0.004, 0.012))
        if p + L < n: gr[p:p + L] += rng.standard_normal(L) * np.hanning(L) * rng.uniform(0.3, 1)
    x = bandpass(gr, 2200, 9000) * 0.9 + bandpass(base, 300, 1200) * env(n, 0.004, 0.05, 5) * 0.4
    return x * env(n, 0.01, 0.12, 3)


def step_sand(i):
    n = int(SR * 0.22)
    gr = np.zeros(n)
    for k in range(60):
        p = int(rng.uniform(0, 0.1) * SR); L = int(SR * rng.uniform(0.002, 0.006))
        if p + L < n: gr[p:p + L] += rng.standard_normal(L) * np.hanning(L)
    return bandpass(gr, 800, 6000) * env(n, 0.01, 0.12, 3)


for i in range(4):
    save('step_stone_%d' % i, step_stone(i), 0.7)
    save('step_wood_%d' % i, step_wood(i), 0.7)
    save('step_grass_%d' % i, step_grass(i), 0.6)
    save('step_sand_%d' % i, step_sand(i), 0.55)
save('step_stone', step_stone(0), 0.7); save('step_wood', step_wood(0), 0.7); save('step_grass', step_grass(0), 0.6)

# ---------------------------------------------------------------- the little car
# engine: a seamless 2 s loop of a cute putt-putt (integer number of cycles)
d = 2.0; n = int(SR * d); tt = t(d)
f0 = 31.0
x = np.zeros(n)
for h, a in [(1, 1.0), (2, 0.55), (3, 0.35), (4, 0.18), (6, 0.08)]:
    x += a * np.sin(2 * np.pi * f0 * h * tt + h)
puff = 0.5 + 0.5 * np.sin(2 * np.pi * f0 * tt) ** 8
x = x * (0.6 + 0.4 * puff)
noise = rng.standard_normal(n)
nz = lowpass(noise, 900) * 0.15
x = lowpass(x + nz, 1600)
save('car_engine', x, 0.6)
# horn: a friendly two-note "meep meep"
def tone(f, d, shape=0.3):
    tt = t(d); w = np.sin(2 * np.pi * f * tt) + shape * np.sin(2 * np.pi * 2 * f * tt) + 0.15 * np.sin(2 * np.pi * 3 * f * tt)
    return w * np.minimum(1, tt / 0.01) * np.minimum(1, (d - tt) / 0.03)
h = np.concatenate([tone(587, 0.13) + tone(740, 0.13), np.zeros(int(SR * 0.07)), tone(587, 0.18) + tone(740, 0.18)])
save('car_horn', lowpass(h, 4000), 0.55)
# door: a soft padded thunk with a latch click
n = int(SR * 0.35)
thunk = np.sin(2 * np.pi * 70 * t(0.35)) * env(n, 0.002, 0.08, 5) + bandpass(rng.standard_normal(n), 200, 900) * env(n, 0.001, 0.05, 6) * 0.6
latch = np.roll(bandpass(rng.standard_normal(n), 2500, 6000) * env(n, 0.0005, 0.01, 6) * 0.4, int(SR * 0.03))
save('car_door', thunk + latch, 0.6)
# bump: a cartoon "boing"
tt = t(0.45); f = 160 + 90 * np.exp(-tt * 9) * np.sin(2 * np.pi * 6 * tt)
ph = 2 * np.pi * np.cumsum(f) / SR
save('car_bump', np.sin(ph) * env(len(tt), 0.003, 0.2, 4), 0.55)
print('sfx done')
