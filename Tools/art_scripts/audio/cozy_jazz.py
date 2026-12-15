"""SH-053 audio, synthesized (numpy + soundfile, no ffmpeg, no samples, no soundfont):

  music_jazz       the game's one soundtrack: a slow jazz ballad (63 bpm, F major, AABA, 32 bars, about two minutes)
                   for electric piano, vibraphone, upright bass and brushes.  It is a seamless loop: every tail (a
                   ringing note, the room) that runs past the last bar is folded back onto the first.
  complete_cozy    the sound of finishing something (it took the place of the old bell): three soft mallet notes
                   going up over a warm low note.
  swim_stroke_0-2  one swimming stroke: water pushed aside and a few small bubbles.
  swim_enter       slipping into the water.

    python cozy_jazz.py [out dir]     ->  <out>/*.ogg   (default: Assets/Sidney/Resources/Audio of this project)
"""
import os
import sys
import numpy as np
import soundfile as sf

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', '..', 'Assets', 'Sidney', 'Resources', 'Audio')
rng = np.random.default_rng(53)


# ---------------------------------------------------------------- helpers
def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def band(x, lo, hi, soft=0.25):
    """Keep lo..hi Hz (FFT, so it is circular: a loop stays a loop).  soft = width of each edge, in octaves."""
    X = np.fft.rfft(x, axis=0)
    f = np.fft.rfftfreq(x.shape[0], 1 / SR)
    with np.errstate(divide='ignore'):
        o = np.log2(np.maximum(f, 1e-3))
    g = np.clip((o - np.log2(max(lo, 1e-3))) / soft + 0.5, 0, 1) * np.clip((np.log2(hi) - o) / soft + 0.5, 0, 1)
    g = g * g * (3 - 2 * g)
    if x.ndim == 2:
        g = g[:, None]
    return np.fft.irfft(X * g, n=x.shape[0], axis=0)


def tilt(x, corner, slope_db=6.0):
    """A gentle treble roll-off above corner (dB per octave), for warmth."""
    X = np.fft.rfft(x, axis=0)
    f = np.fft.rfftfreq(x.shape[0], 1 / SR)
    g = np.where(f > corner, (np.maximum(f, 1) / corner) ** (-slope_db / 6.0206), 1.0)
    if x.ndim == 2:
        g = g[:, None]
    return np.fft.irfft(X * g, n=x.shape[0], axis=0)


def comb(x, d, g):
    y = x.copy()
    for i in range(d, len(y), d):
        j = min(i + d, len(y))
        y[i:j] += g * y[i - d:i - d + (j - i)]
    return y


def allpass(x, d, g):
    y = np.zeros_like(x)
    y[:d] = -g * x[:d]
    for i in range(d, len(x), d):
        j = min(i + d, len(x))
        n = j - i
        y[i:j] = -g * x[i:j] + x[i - d:i - d + n] + g * y[i - d:i - d + n]
    return y


def room(x, wet=0.2, size=1.0, damp=5200):
    """A small warm room (four combs and two all-passes a side)."""
    out = np.zeros_like(x)
    for ch in range(2):
        s = x[:, ch]
        acc = np.zeros_like(s)
        for k, d in enumerate((1557, 1617, 1491, 1422)):
            acc += comb(s, int((d + 23 * ch + 7 * k) * size), 0.80)
        acc /= 4
        for d in (225, 556):
            acc = allpass(acc, int((d + 11 * ch) * size), 0.5)
        out[:, ch] = acc
    out = tilt(out, damp, 9)
    return x + wet * out


def pan(x, p):
    """Mono to stereo, p from -1 (left) to 1 (right), equal power."""
    a = (p + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)], axis=1)


def write(name, x, peak=0.8, quality=0.5):
    x = np.asarray(x, dtype=np.float64)
    x = x / max(1e-9, np.abs(x).max()) * peak
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name + '.ogg')
    with sf.SoundFile(path, 'w', samplerate=SR, channels=x.shape[1] if x.ndim == 2 else 1, format='OGG', subtype='VORBIS',
                      compression_level=1 - quality) as f:
        for i in range(0, len(x), SR):       # (a second at a time: libsndfile's Vorbis writer dislikes one huge block)
            f.write(x[i:i + SR])
    rms = float(np.sqrt(np.mean(x ** 2)))
    print('wrote %-16s %6.2f s  peak %.2f  rms %.3f  %d kB' % (name, len(x) / SR, np.abs(x).max(), rms, os.path.getsize(path) // 1024))


# ---------------------------------------------------------------- instruments (mono notes)
def epiano(m, dur, vel=0.7):
    """A tine electric piano: a sine bent by itself (more bite when struck harder), a short bell on top."""
    f = hz(m)
    n = int(SR * (dur + 0.9))
    t = np.arange(n) / SR
    index = (0.55 + 1.5 * vel) * np.exp(-t / 0.42) + 0.22
    y = np.sin(2 * np.pi * f * t + index * np.sin(2 * np.pi * f * t))
    y += 0.10 * vel * np.sin(2 * np.pi * f * 4.02 * t) * np.exp(-t / 0.10)
    tau = 1.9 * (261.6 / f) ** 0.45
    e = np.minimum(1, t / 0.004) * np.exp(-t / tau)
    e *= np.where(t > dur, np.exp(-(t - dur) / 0.16), 1.0)
    return y * e * vel


def vibes(m, dur, vel=0.7):
    """A vibraphone played with soft mallets: the note, its fourth partial and a touch of the tenth; the motor's slow tremolo."""
    f = hz(m)
    n = int(SR * (dur + 1.6))
    t = np.arange(n) / SR
    y = np.sin(2 * np.pi * f * t) * np.exp(-t / 1.5)
    y += 0.22 * np.sin(2 * np.pi * 4 * f * t) * np.exp(-t / 0.45)
    y += 0.04 * np.sin(2 * np.pi * 10.1 * f * t) * np.exp(-t / 0.08)
    y *= 1 + 0.16 * np.sin(2 * np.pi * 4.6 * t + 0.6)
    e = np.minimum(1, t / 0.003) * np.where(t > dur + 0.5, np.exp(-(t - dur - 0.5) / 0.35), 1.0)
    return y * e * vel


def upright(m, dur, vel=0.8):
    """A plucked upright bass: the upper harmonics die first, the pitch settles in from just below."""
    f = hz(m)
    n = int(SR * (dur + 0.25))
    t = np.arange(n) / SR
    glide = 1 - 0.035 * np.exp(-t / 0.018)
    ph = 2 * np.pi * np.cumsum(f * glide) / SR
    y = np.zeros(n)
    for k, a in ((1, 1.0), (2, 0.55), (3, 0.30), (4, 0.14), (5, 0.07)):
        y += a * np.sin(k * ph) * np.exp(-t * k / 1.15)
    thump = rng.normal(0, 1, n) * np.exp(-t / 0.006) * 0.25
    e = np.minimum(1, t / 0.006) * np.exp(-t / 1.6) * np.where(t > dur, np.exp(-(t - dur) / 0.07), 1.0)
    return (y + thump) * e * vel


def noise_hit(lo, hi, decay, length, attack=0.001):
    n = int(SR * length)
    t = np.arange(n) / SR
    x = band(rng.normal(0, 1, n), lo, hi)
    return x * np.minimum(1, t / attack) * np.exp(-t / decay)


def ride_hit():
    n = int(SR * 1.4)
    t = np.arange(n) / SR
    y = noise_hit(5200, 13000, 0.32, 1.4) * 0.5
    for f, a in ((3170, 0.20), (4390, 0.16), (5870, 0.12), (7410, 0.08)):
        y += a * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-t / 0.55)
    return y * np.minimum(1, t / 0.002)


def kick_hit():
    n = int(SR * 0.35)
    t = np.arange(n) / SR
    f = 44 + 26 * np.exp(-t / 0.03)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.11) * np.minimum(1, t / 0.004)


# ---------------------------------------------------------------- the ballad
BPM = 63.0
BEAT = 60.0 / BPM
BARS = 32
LOOP = int(round(BARS * 4 * BEAT * SR))
SWING = 0.64          # where the off-beat eighth falls in its beat


def at(bar, beat):
    """Seconds from the top for a beat of a bar (bars and beats from 0); off-beat eighths are swung."""
    whole = np.floor(beat + 1e-6)
    frac = beat - whole
    if abs(frac - 0.5) < 0.01:
        frac = SWING
    return (bar * 4 + whole + frac) * BEAT


class Bus:
    """A stereo track as long as the loop; whatever runs past the end comes round to the start."""

    def __init__(self):
        self.x = np.zeros((LOOP, 2))

    def add(self, seconds, sig, p=0.0, gain=1.0):
        s = pan(sig, p) * gain if sig.ndim == 1 else sig * gain
        i = int(round(seconds * SR)) % LOOP
        while len(s) > 0:
            n = min(len(s), LOOP - i)
            self.x[i:i + n] += s[:n]
            s = s[n:]
            i = 0


V = {  # left-hand voicings (midi)
    'F':    [57, 60, 64, 67],   # Fmaj9: A C E G
    'Dm':   [53, 57, 60, 64],   # Dm9:   F A C E
    'Gm':   [53, 57, 58, 62],   # Gm9:   F A Bb D
    'C7':   [52, 57, 58, 62],   # C13:   E A Bb D
    'Am':   [55, 57, 60, 64],   # Am7:   G A C E
    'D7':   [54, 57, 60, 63],   # D7b9:  F# A C Eb
    'Bb':   [57, 60, 62, 65],   # Bbmaj9: A C D F
    'Bbm':  [55, 58, 61, 65],   # Bbm6:  G Bb Db F
    'Csus': [53, 55, 58, 62],   # C9sus: F G Bb D
    'Cm':   [58, 62, 63, 67],   # Cm9:   Bb D Eb G
    'F7':   [57, 62, 63, 67],   # F13:   A D Eb G
}
ROOT = {'F': 41, 'Dm': 38, 'Gm': 43, 'C7': 36, 'Am': 45, 'D7': 38, 'Bb': 34, 'Bbm': 34, 'Csus': 36, 'Cm': 36, 'F7': 41}

A1 = [[('F', 4)], [('Dm', 4)], [('Gm', 4)], [('C7', 4)], [('Am', 4)], [('Dm', 4)], [('Gm', 2), ('C7', 2)], [('F', 2), ('C7', 2)]]
A2 = A1[:7] + [[('Cm', 2), ('F7', 2)]]
B = [[('Bb', 4)], [('Bbm', 4)], [('Am', 4)], [('D7', 4)], [('Gm', 4)], [('Csus', 4)], [('F', 2), ('Dm', 2)], [('Gm', 2), ('C7', 2)]]
FORM = A1 + A2 + B + A1

# the tune: (beat, length in beats, midi) per bar
TUNE_A = [
    [(0, 1.5, 69), (1.5, .5, 72), (2, 2, 76)],
    [(0, 1, 74), (1, .5, 72), (1.5, 1.5, 69), (3.5, .5, 65)],
    [(0, 1.5, 67), (1.5, .5, 70), (2, 1.5, 74), (3.5, .5, 77)],
    [(0, 2.5, 76), (3, .5, 74), (3.5, .5, 72)],
    [(0, 1.5, 72), (1.5, .5, 76), (2, 2, 79)],
    [(0, 1, 77), (1, .5, 76), (1.5, 1.5, 74), (3.5, .5, 72)],
    [(0, 1.5, 70), (1.5, .5, 74), (2, 1, 76), (3, 1, 74)],
    [(0, 3, 72)],
]
TUNE_A2_END = [(0, 2, 67), (2, 2, 69)]                       # over Cm9, F13: on the way to the bridge
TUNE_B = [
    [(0, 2, 74), (2, 1, 77), (3, 1, 81)],
    [(0, 2, 77), (2, 1, 73), (3, 1, 70)],
    [(0, 3, 76), (3, 1, 72)],
    [(0, 2, 75), (2, 1, 72), (3, 1, 69)],
    [(0, 1.5, 70), (1.5, .5, 74), (2, 2, 77)],
    [(0, 2, 77), (2, 2, 76)],
    [(0, 1.5, 69), (1.5, .5, 72), (2, 1, 77), (3, 1, 74)],
    [(0, 2, 70), (2, 1, 67), (3, 1, 64)],
]
TUNE_A3 = [                                                  # the last time through: fewer notes, lower, settling
    [(0, 3, 69)],
    [(1, 1, 65), (2, 2, 69)],
    [(0, 3, 70)],
    [(1, 1, 67), (2, 2, 64)],
    [(0, 1.5, 72), (1.5, .5, 76), (2, 2, 79)],
    [(0, 1, 77), (1, .5, 76), (1.5, 2, 74)],
    [(0, 1.5, 70), (1.5, .5, 69), (2, 1, 67), (3, 1, 64)],
    [(0, 3, 65)],
]


def ballad():
    keys, mallets, bass, kit = Bus(), Bus(), Bus(), Bus()
    kick, ride, chick = kick_hit(), ride_hit(), noise_hit(4500, 11000, 0.035, 0.25)
    sweep = noise_hit(1800, 7500, 0.20, 0.9, attack=0.05)
    for bar, chords in enumerate(FORM):
        section = bar // 8                                   # 0 A, 1 A, 2 bridge, 3 A
        beat = 0
        for ci, (name, beats) in enumerate(chords):
            notes = V[name]
            # the chord, rolled from the bottom up; now and then it is touched again before the bar turns
            for k, m in enumerate(notes):
                keys.add(at(bar, beat) + 0.014 * k + rng.uniform(0, 0.006), epiano(m, beats * BEAT * 0.94, 0.40 + 0.05 * rng.random()), p=-0.25 + 0.14 * k)
            if beats == 4 and (bar % 2 == 1 or section == 2):
                again = 2.5 if bar % 4 == 1 else 3.5
                for k, m in enumerate(notes[1:]):
                    keys.add(at(bar, again) + 0.01 * k, epiano(m, (4 - again) * BEAT * 0.9, 0.26), p=-0.15 + 0.14 * k)
            # the bass: two to the bar, walking through the bridge
            r = ROOT[name]
            nxt = FORM[(bar + 1) % BARS][0][0] if ci == len(chords) - 1 else chords[ci + 1][0]
            lead = ROOT[nxt] + (1 if rng.random() < 0.5 else -1)            # a half step into the next root
            if section == 2 and beats == 4:
                third = V[name][0] - 12 if name not in ('Gm', 'Bb', 'Csus') else r + 7
                for q, m in enumerate((r, r + 7 if r + 7 <= 48 else r - 5, third, lead)):
                    bass.add(at(bar, q) + rng.uniform(-0.004, 0.008), upright(m, BEAT * 0.9, 0.78 if q == 0 else 0.62))
            elif beats == 4:
                bass.add(at(bar, 0), upright(r, BEAT * 1.9, 0.82))
                bass.add(at(bar, 2), upright(r + 7 if r + 7 <= 48 else r - 5, BEAT * 1.4, 0.62))
                if bar % 2 == 1:
                    bass.add(at(bar, 3.5), upright(lead, BEAT * 0.45, 0.5))
            else:
                bass.add(at(bar, beat), upright(r, BEAT * 1.8, 0.8 if beat == 0 else 0.68))
            beat += beats
        # brushes: a sweep into two and four, the hat's foot on them, a feathered bass drum on one
        for q in range(4):
            if q in (1, 3):
                kit.add(at(bar, q) - 0.11, sweep, p=0.1, gain=0.30)
                kit.add(at(bar, q), chick, p=0.3, gain=0.16)
            else:
                kit.add(at(bar, q) - 0.09, sweep, p=-0.1, gain=0.17)
            if section >= 1:                                 # the ride comes in the second time round
                kit.add(at(bar, q), ride, p=0.35, gain=0.060 if q in (1, 3) else 0.045)
                if q in (1, 3):
                    kit.add(at(bar, q + 0.5), ride, p=0.35, gain=0.03)
        kit.add(at(bar, 0), kick, gain=0.30)
        if section == 2:
            kit.add(at(bar, 2), kick, gain=0.18)
        # the tune: vibraphone, and the electric piano an octave up through the bridge
        tune = TUNE_A[bar % 8] if section < 2 else TUNE_B[bar % 8] if section == 2 else TUNE_A3[bar % 8]
        if bar == 15:
            tune = TUNE_A2_END
        for (b, length, m) in tune:
            when = at(bar, b) + rng.uniform(0.0, 0.012) + 0.012        # laid back, a hair behind the beat
            v = 0.50 + 0.10 * rng.random() + (0.05 if b == 0 else 0)
            if section == 2:
                keys.add(when, epiano(m + 12, length * BEAT * 0.95, v * 0.62), p=0.15, gain=1.05)
                mallets.add(when, vibes(m, length * BEAT, v * 0.35), p=0.3)
            else:
                mallets.add(when, vibes(m, length * BEAT, v), p=0.28)
                if section == 1 and length >= 1.5:           # the second A: the tune doubled softly, an octave down
                    mallets.add(when, vibes(m - 12, length * BEAT, v * 0.3), p=0.1)
    # the piano's slow drift from side to side (a whole number of turns to the loop)
    t = np.arange(LOOP) / SR
    turns = round(0.22 * LOOP / SR)
    sway = 0.22 * np.sin(2 * np.pi * turns * t / (LOOP / SR))
    keys.x[:, 0] *= 1 + sway
    keys.x[:, 1] *= 1 - sway
    mix = tilt(keys.x, 3200, 5) * 0.62 + tilt(mallets.x, 5200, 4) * 0.50 + tilt(band(bass.x, 28, 1500), 600, 5) * 0.80 + kit.x * 0.75
    # the room, heard round the loop: play it twice and keep the second time (its tail from the first is already there)
    twice = room(np.concatenate([mix, mix]), wet=0.22, size=1.3)
    out = twice[LOOP:]
    out = band(out, 30, 15000)
    return np.tanh(out / np.abs(out).max() * 1.15) / np.tanh(1.15)        # the loudest moments rounded off


# ---------------------------------------------------------------- the small sounds
def complete_cozy():
    n = int(SR * 1.9)
    x = np.zeros((n, 2))

    def put(when, sig, p, gain=1.0):
        s = pan(sig, p) * gain
        i = int(when * SR)
        m = min(len(s), n - i)
        x[i:i + m] += s[:m]

    def mallet(m, vel):
        f = hz(m)
        t = np.arange(int(SR * 1.5)) / SR
        y = np.sin(2 * np.pi * f * t) * np.exp(-t / 0.55)
        y += 0.16 * np.sin(2 * np.pi * 4 * f * t) * np.exp(-t / 0.12)
        y += 0.30 * np.sin(2 * np.pi * f * 0.5 * t) * np.exp(-t / 0.7)       # the bar's warmth, an octave under
        return y * np.minimum(1, t / 0.006) * vel

    for when, m, vel, p in ((0.00, 67, 0.62, -0.2), (0.13, 71, 0.60, 0.0), (0.27, 74, 0.70, 0.2)):      # G B D
        put(when, mallet(m, vel), p)
    t = np.arange(int(SR * 1.6)) / SR
    pad = (np.sin(2 * np.pi * hz(55) * t) + 0.5 * np.sin(2 * np.pi * hz(62) * t)) * np.minimum(1, t / 0.25) * np.exp(-t / 0.6)
    put(0.0, pad, 0.0, 0.20)
    x = room(tilt(x, 2600, 6), wet=0.30, size=1.1)
    fade = np.minimum(1, (n - np.arange(n)) / (SR * 0.25))[:, None]
    return x * fade


def bubbles(n, count, lo=380, hi=980):
    y = np.zeros(n)
    for _ in range(count):
        f0 = rng.uniform(lo, hi)
        length = rng.uniform(0.03, 0.07)
        m = int(SR * length)
        t = np.arange(m) / SR
        f = f0 * (1 + 0.9 * t / length)
        b = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.sin(np.pi * t / length) ** 2 * rng.uniform(0.3, 1.0)
        i = rng.integers(int(0.08 * n), max(int(0.08 * n) + 1, n - m - int(0.25 * n)))
        y[i:i + m] += b
    return y


def swim_stroke(seed):
    global rng
    rng = np.random.default_rng(530 + seed)
    n = int(SR * 0.85)
    t = np.arange(n) / SR
    # water pushed aside: a soft rush that opens and closes, low in the ear, with a slower swell under it
    rush = band(rng.normal(0, 1, n), 260 + 40 * seed, 2100 + 150 * seed, soft=0.6)
    swell = band(rng.normal(0, 1, n), 90, 420, soft=0.6)
    peak = 0.20 + 0.03 * seed
    e = np.exp(-((t - peak) / 0.13) ** 2) + 0.55 * np.exp(-np.maximum(t - peak, 0) / 0.20) * (t > peak)
    y = rush * e + 0.9 * swell * np.exp(-((t - peak - 0.05) / 0.2) ** 2)
    y = y / np.abs(y).max()
    y += 0.20 * bubbles(n, 5 + seed)
    y *= np.minimum(1, t / 0.03) * np.minimum(1, (n / SR - t) / 0.2)
    st = np.stack([y, np.roll(y, 37 + 11 * seed)], axis=1)
    return tilt(st, 1800, 5)


def swim_enter():
    global rng
    rng = np.random.default_rng(539)
    n = int(SR * 1.2)
    t = np.arange(n) / SR
    plunge = band(rng.normal(0, 1, n), 120, 1500, soft=0.6) * (np.minimum(1, t / 0.015) * np.exp(-t / 0.16))
    wash = band(rng.normal(0, 1, n), 400, 3200, soft=0.6) * np.exp(-((t - 0.22) / 0.2) ** 2) * 0.6
    y = plunge / np.abs(plunge).max() + wash / max(1e-9, np.abs(wash).max()) * 0.6 + 0.22 * bubbles(n, 12, 300, 800)
    y *= np.minimum(1, (n / SR - t) / 0.3)
    st = np.stack([y, np.roll(y, 53)], axis=1)
    return tilt(st, 1600, 5)


if __name__ == '__main__':
    want = set(sys.argv[2:])
    if not want or 'sfx' in want:
        write('complete_cozy', complete_cozy(), peak=0.62)
        for k in range(3):
            write('swim_stroke_%d' % k, swim_stroke(k), peak=0.5)
        write('swim_enter', swim_enter(), peak=0.6)
    if not want or 'music' in want:
        rng = np.random.default_rng(53)
        write('music_jazz', ballad(), peak=0.84, quality=0.55)
