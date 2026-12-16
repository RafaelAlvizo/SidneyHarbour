"""SH-053 audio, synthesized (numpy + soundfile, no ffmpeg, no samples, no soundfont):

  music_jazz     the game's one soundtrack: a slow swing tune for a small group (72 bpm, F major, a 32-bar AABA
                 form, about six and a half minutes).  An introduction, the tune on the vibraphone, a chorus of
                 electric piano improvising, a chorus of guitar improvising (in octaves at the end), the bridge
                 and the tune once more, and a closing tag that leads back to the introduction.  The bass plays
                 two to the bar under the tune and walks under the solos; the piano's chords fall on a different
                 beat every bar; the drums are brushes, with a ride cymbal under the solos and a fill at the turn
                 of each eight bars.  The improvised lines, the walking bass and the chords' rhythm are composed
                 by the script from the harmony (seeded: the same every time it is run).  A seamless loop: every
                 tail that runs past the last bar is folded back onto the first.
  complete_cozy  the sound of finishing something (it took the place of the old bell): three soft mallet notes
                 going up over a warm low note.
  ui_chime       a notice on the screen (a toast, a step forward in a minigame).  It was a glockenspiel note
                 (1.6 kHz, struck hard); now two low, round notes, like a soft wooden block: no ring.
  chime_soft     picking something up, a small success.  It was a glockenspiel note (1 kHz); now two felted
                 mallet notes going up, low and short.
  phone          the phone coming up, a call, a message.  It was a glockenspiel note too (1.6 kHz); now one soft
                 low note that slides up a little, like a thumb on a wooden bar.
  coin           coins earned or spent.  It was the highest of the bells (2 kHz); now three felted notes running
                 up, quick and low: a small purse of them, not a till.
                 (All four keep their file names, so every place in the game that played a bell now plays these.)
  swim_loop      moving through the water: a seamless loop of soft strokes.  Water sounds are made of bubbles
                 (van den Doel, "Physically based models for liquid sounds"): each stroke is a few hundred of
                 them, the big slow ones of water folded over and the small quick ones of drops falling back.
  swim_enter     slipping into the water (the same bubbles: a soft plunge and what rises after it).

    python cozy_jazz.py [out dir] [sfx] [music] [bars=N] [only=name,name]
        ->  <out>/*.ogg   (default: Assets/Sidney/Resources/Audio of this project)
"""
import os
import sys
import numpy as np
import soundfile as sf

SR = 44100
F32 = np.float32
HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = [a for a in sys.argv[1:]]
OUT = ARGS[0] if ARGS and ARGS[0] not in ('sfx', 'music') and '=' not in ARGS[0] else os.path.join(HERE, '..', '..', '..', 'Assets', 'Sidney', 'Resources', 'Audio')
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


def tilt(x, corner, slope_db=6.0, loop=False):
    """A gentle treble roll-off above corner (dB per octave), for warmth.  loop: the sound joins its own beginning
    (the transform is then taken over exactly its length; otherwise over the next power of two, which is quicker)."""
    n = x.shape[0]
    size = n if loop else 1 << (n - 1).bit_length()
    X = np.fft.rfft(x, n=size, axis=0)
    f = np.fft.rfftfreq(size, 1 / SR)
    g = np.where(f > corner, (np.maximum(f, 1) / corner) ** (-slope_db / 6.0206), 1.0)
    if x.ndim == 2:
        g = g[:, None]
    return np.fft.irfft(X * g, n=size, axis=0)[:n]


def comb(x, d, g, damp=0.0):
    """A feedback comb; damp (0..1) dulls each echo a little more than the last, as a room does."""
    y = np.concatenate([np.zeros(1, x.dtype), x])
    for i in range(d + 1, len(y), d):
        j = min(i + d, len(y))
        n = j - i
        if damp > 0:
            y[i:j] += g * ((1 - damp) * y[i - d:i - d + n] + damp * y[i - d - 1:i - d - 1 + n])
        else:
            y[i:j] += g * y[i - d:i - d + n]
    return y[1:]


def allpass(x, d, g):
    y = np.zeros_like(x)
    y[:d] = -g * x[:d]
    for i in range(d, len(x), d):
        j = min(i + d, len(x))
        n = j - i
        y[i:j] = -g * x[i:j] + x[i - d:i - d + n] + g * y[i - d:i - d + n]
    return y


def room(x, wet=0.2, size=1.0, damp=5200):
    """A small warm room (four combs and two all-passes a side), for the short sounds."""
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
    top = float(np.abs(x).max())
    scale = peak / max(1e-9, top)
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, name + '.ogg')
    total = 0.0
    with sf.SoundFile(path, 'w', samplerate=SR, channels=x.shape[1] if x.ndim == 2 else 1, format='OGG', subtype='VORBIS',
                      compression_level=1 - quality) as f:
        for i in range(0, len(x), SR):       # (a second at a time: libsndfile's Vorbis writer dislikes one huge block)
            block = np.asarray(x[i:i + SR], dtype=np.float64) * scale
            total += float((block ** 2).sum())
            f.write(block)
    rms = (total / x.size) ** 0.5
    print('wrote %-14s %7.2f s  peak %.2f  rms %.3f  %d kB' % (name, len(x) / SR, peak, rms, os.path.getsize(path) // 1024))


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


def guitar(m, dur, vel=0.7, slide=0):
    """A hollow-body jazz guitar, the neck pickup with the tone turned down: a plucked string (each harmonic
    weaker and shorter-lived than the one below, a dip where the thumb plucks), a little vibrato on a held note.
    slide: semitones the note starts away from itself (a finger sliding up into it)."""
    f = hz(m)
    n = int(SR * (dur + 0.35))
    t = np.arange(n) / SR
    bend = np.ones(n)
    if slide:
        bend *= 2 ** (slide / 12 * np.exp(-t / 0.035))
    if dur > 0.5:
        bend *= 1 + 0.0035 * np.clip((t - 0.25) / 0.3, 0, 1) * np.sin(2 * np.pi * 5.3 * t)
    ph = 2 * np.pi * np.cumsum(f * bend) / SR
    y = np.zeros(n)
    for k in range(1, 11):
        if k * f > 6000:
            break
        a = np.sin(k * np.pi * 0.21) / k / (1 + (k * f / 2700.0) ** 2)
        y += a * np.sin(k * ph) * np.exp(-t * (0.55 + 0.42 * k))
    pick = band(rng.normal(0, 1, n), 500, 2600) * np.exp(-t / 0.004) * 0.10 * vel
    e = np.minimum(1, t / 0.003) * np.where(t > dur, np.exp(-(t - dur) / 0.06), 1.0)
    return (y + pick) * e * vel * 1.6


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
    thump = band(rng.normal(0, 1, n), 60, 900) * np.exp(-t / 0.006) * 0.22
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


def brush_tap():
    """A brush on the snare: the wires' short hiss and a little of the drum under it."""
    n = int(SR * 0.22)
    t = np.arange(n) / SR
    y = noise_hit(1400, 7500, 0.045, 0.22, attack=0.002)
    y += 0.5 * np.sin(2 * np.pi * 190 * t) * np.exp(-t / 0.03) * np.minimum(1, t / 0.002)
    return y


def brush_stir(beat):
    """The brush drawn round the drum head for a beat: a hiss that swells and falls away."""
    n = int(SR * beat * 1.15)
    t = np.arange(n) / SR
    return band(rng.normal(0, 1, n), 1900, 8500, soft=0.5) * np.sin(np.pi * np.clip(t / (beat * 1.15), 0, 1)) ** 1.5


# ---------------------------------------------------------------- the tune
BPM = 72.0
BEAT = 60.0 / BPM
SWING = 0.64          # where the off-beat eighth falls in its beat

PC = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'Bb': 10}
#   quality: rootless left-hand voicings (two shapes), the chord's tones, the scale an improviser plays over it
QUAL = {
    'maj9':  ([[4, 7, 11, 14], [11, 14, 16, 19]], [0, 4, 7, 11, 2], [0, 2, 4, 5, 7, 9, 11]),
    'maj9l': ([[4, 7, 11, 14], [11, 14, 16, 19]], [0, 4, 7, 11, 2], [0, 2, 4, 6, 7, 9, 11]),     # (on the fourth degree: lydian)
    '6':     ([[4, 7, 9, 14], [9, 14, 16, 19]], [0, 4, 7, 9, 2], [0, 2, 4, 5, 7, 9, 11]),
    '6l':    ([[4, 7, 9, 14], [9, 14, 16, 19]], [0, 4, 7, 9, 2], [0, 2, 4, 6, 7, 9, 11]),
    'm9':    ([[3, 7, 10, 14], [10, 14, 15, 19]], [0, 3, 7, 10, 2], [0, 2, 3, 5, 7, 9, 10]),     # dorian
    'm9a':   ([[3, 7, 10, 14], [10, 14, 15, 19]], [0, 3, 7, 10, 2], [0, 2, 3, 5, 7, 8, 10]),     # (the sixth degree: aeolian)
    'm7p':   ([[3, 7, 10, 12], [10, 12, 15, 19]], [0, 3, 7, 10], [0, 1, 3, 5, 7, 8, 10]),        # (the third degree: phrygian)
    '13':    ([[10, 14, 16, 21], [4, 9, 10, 14]], [0, 4, 7, 10, 2, 9], [0, 2, 4, 5, 7, 9, 10]),
    '7b9':   ([[10, 13, 16, 19], [4, 7, 10, 13]], [0, 4, 7, 10, 1], [0, 1, 4, 5, 7, 8, 10]),     # (the fifth of a minor key)
    'm7b5':  ([[3, 6, 10, 12], [10, 12, 15, 18]], [0, 3, 6, 10], [0, 1, 3, 5, 6, 8, 10]),
    'm6':    ([[3, 7, 9, 14], [9, 14, 15, 19]], [0, 3, 7, 9, 2], [0, 2, 3, 5, 7, 9, 11]),        # melodic minor
    '13sus': ([[10, 14, 17, 21], [5, 9, 10, 14]], [0, 5, 7, 10, 2], [0, 2, 4, 5, 7, 9, 10]),
}


def chord(sym):
    root, q = sym.split(':')
    return PC[root], q


A1 = [['F:maj9'], ['E:m7b5', 'A:7b9'], ['D:m9a'], ['C:m9', 'F:13'], ['Bb:maj9l'], ['Bb:m6'], ['A:m7p', 'D:7b9'], ['G:m9', 'C:13']]
A2 = A1[:6] + [['G:m9', 'C:13'], ['F:6', 'F:13']]
BR = [['Bb:maj9l'], ['Bb:6l'], ['A:m7p', 'D:7b9'], ['G:m9'], ['E:m7b5', 'A:7b9'], ['D:m9a', 'G:13'], ['G:m9'], ['C:13sus', 'C:7b9']]
A3 = A1[:6] + [['G:m9', 'C:13'], ['F:6', 'C:13']]
CHORUS = A1 + A2 + BR + A3
INTRO = [['G:m9'], ['C:13'], ['F:maj9'], ['C:13sus', 'C:7b9']]
OUT_A = A1[:6] + [['G:m9', 'C:13'], ['A:m7p', 'D:7b9']]
TAG = [['G:m9', 'C:13'], ['A:m7p', 'D:7b9'], ['G:m9', 'C:13'], ['F:6']]

# the tune: (beat, length in beats, midi) per bar
TUNE_A = [
    [(0, 1.5, 69), (1.5, .5, 72), (2, 2, 76)],
    [(0, 1, 74), (1, 1, 70), (2, 1.5, 73), (3.5, .5, 76)],
    [(0, 2.5, 77), (2.5, .5, 76), (3, .5, 74), (3.5, .5, 69)],
    [(0, 1.5, 70), (1.5, .5, 67), (2, 2, 69)],
    [(0, 1.5, 74), (1.5, .5, 77), (2, 2, 81)],
    [(0, 1, 79), (1, .5, 77), (1.5, 1.5, 73), (3.5, .5, 70)],
    [(0, 1.5, 72), (1.5, .5, 76), (2, 1, 75), (3, 1, 72)],
    [(0, 2, 70), (2, 1.5, 69), (3.5, .5, 67)],
]
TUNE_A2_END = [[(0, 1.5, 70), (1.5, .5, 74), (2, 1, 76), (3, 1, 74)], [(0, 2.5, 77)]]
TUNE_B = [
    [(0, 2, 74), (2, 1, 77), (3, 1, 81)],
    [(0, 2, 79), (2, 1, 77), (3, 1, 74)],
    [(0, 2, 76), (2, 1, 75), (3, 1, 72)],
    [(0, 3, 74), (3, .5, 70), (3.5, .5, 69)],
    [(0, 1.5, 67), (1.5, .5, 70), (2, 2, 73)],
    [(0, 1.5, 77), (1.5, .5, 76), (2, 1, 74), (3, 1, 71)],
    [(0, 1.5, 70), (1.5, .5, 74), (2, 2, 77)],
    [(0, 2, 74), (2, 2, 73)],
]
TUNE_A3 = [                                                  # the last eight of the chorus: fewer notes, lower, settling
    [(0, 3, 72)],
    [(1, 1, 70), (2, 2, 69)],
    [(0, 1.5, 65), (1.5, .5, 69), (2, 2, 76)],
    [(0, 2, 75), (2, 2, 74)],
    [(0, 1.5, 74), (1.5, .5, 77), (2, 2, 81)],
    [(0, 1, 79), (1, .5, 77), (1.5, 2, 73)],
    [(0, 1.5, 70), (1.5, .5, 69), (2, 1, 67), (3, 1, 64)],
    [(0, 3, 65)],
]
TUNE_OUT_END = [[(0, 1.5, 70), (1.5, .5, 74), (2, 1, 76), (3, 1, 74)], [(0, 2, 72), (2, 2, 75)]]
TUNE_TAG = [[(0, 1.5, 74), (1.5, .5, 70), (2, 2, 69)], [(0, 2, 67), (2, 2, 66)], [(0, 2, 65), (2, 2, 64)], [(0, 4, 65)]]
TUNE_INTRO = [[], [], [], [(3, .5, 65), (3.5, .5, 67)]]


def song(limit=None):
    """Every bar of the piece: its chords, the part of the piece it belongs to, its place in that part, its tune."""
    bars = []

    def part(name, form, tune):
        for i, chords in enumerate(form):
            bars.append({'chords': [chord(c) for c in chords], 'part': name, 'i': i, 'tune': tune[i] if tune else []})

    head = TUNE_A + TUNE_A[:6] + TUNE_A2_END + TUNE_B + TUNE_A3
    part('intro', INTRO, TUNE_INTRO)
    part('head', CHORUS, head)
    part('piano', CHORUS, None)
    part('guitar', CHORUS, None)
    part('out', BR + OUT_A, TUNE_B + TUNE_A[:6] + TUNE_OUT_END)
    part('tag', TAG, TUNE_TAG)
    return bars[:limit] if limit else bars


def at(bar, beat):
    """Seconds from the top for a beat of a bar (bars and beats from 0); off-beat eighths are swung."""
    whole = np.floor(beat + 1e-6)
    frac = beat - whole
    if abs(frac - 0.5) < 0.01:
        frac = SWING
    return (bar * 4 + whole + frac) * BEAT


def chord_at(bar, beat):
    c = bar['chords']
    return c[0] if len(c) == 1 or beat < 2 else c[1]


class Mix:
    """The whole loop, in stereo, and what of it is sent to the room.  Whatever runs past the end comes round to the start."""

    def __init__(self, n):
        self.n = n
        self.dry = np.zeros((n, 2), F32)
        self.send = np.zeros(n, F32)

    def add(self, seconds, sig, p=0.0, gain=1.0, wet=0.22):
        s = np.asarray(sig, dtype=F32)
        a = (p + 1) * np.pi / 4
        left, right = F32(np.cos(a) * gain), F32(np.sin(a) * gain)
        i = int(round(seconds * SR)) % self.n
        while len(s) > 0:
            m = min(len(s), self.n - i)
            self.dry[i:i + m, 0] += s[:m] * left
            self.dry[i:i + m, 1] += s[:m] * right
            if wet > 0:
                self.send[i:i + m] += s[:m] * F32(gain * wet)
            s = s[m:]
            i = 0

    def master(self):
        """The room heard round the loop (the last seconds played in first, so their tail is there at the top)."""
        pre = min(self.n, SR * 5)
        x = np.concatenate([self.send[-pre:], self.send])
        for ch in range(2):
            acc = np.zeros(len(x), F32)
            for k, d in enumerate((1557, 1617, 1491, 1422)):
                acc += comb(x, int((d + 23 * ch + 7 * k) * 1.3), F32(0.80), damp=0.22)
            acc *= F32(0.25)
            for d in (225, 556):
                acc = allpass(acc, int((d + 11 * ch) * 1.3), F32(0.5))
            self.dry[:, ch] += acc[pre:]
        out = self.dry
        top = float(np.abs(out).max())
        out *= F32(1.15 / top)
        np.tanh(out, out=out)                                 # the loudest moments rounded off
        return out


# ---------------------------------------------------------------- the players
def tones_in(root, intervals, lo, hi):
    pcs = {(root + k) % 12 for k in intervals}
    return [m for m in range(lo, hi + 1) if m % 12 in pcs]


def nearest(options, target):
    return min(options, key=lambda m: (abs(m - target), m))


def voicing(ch, previous):
    """The chord's four notes for the left hand: of its two shapes and their octaves, the one that sits round
    middle C and moves the top note least from the chord before."""
    root, q = ch
    best = None
    for shape in QUAL[q][0]:
        for octave in (36, 48):
            notes = [octave + root + k for k in shape]
            if notes[0] < 50 or notes[-1] > 71:
                continue
            score = abs(notes[-1] - (previous[-1] if previous else 65)) + 0.3 * abs(notes[0] - 55)
            if best is None or score < best[0]:
                best = (score, notes)
    if best is None:
        notes = [48 + root + k for k in QUAL[q][0][0]]
        while notes[0] < 50:
            notes = [m + 12 for m in notes]
        while notes[-1] > 72:
            notes = [m - 12 for m in notes]
        return notes
    return best[1]


def comping(mix, bars):
    """The piano's chords.  Under the tune they are held; under a solo they are placed on a different beat each
    bar (the first, the 'and' of two, a short one and a long one, the chord of the next bar a half-beat early)."""
    shapes = [                                                # (beat, length), for a bar of one chord
        [(0, 3.2)],
        [(0, 1.4), (2.5, 1.3)],
        [(1.5, 2.2)],
        [(0, 0.35), (1.5, 1.8)],
        [(1, 0.35), (2.5, 1.3)],
        [(0, 1.2), (3.5, 1.4)],                               # the last one is the next bar's chord, early
        [(2, 1.7)],
        [(0.5, 1.3), (3, 0.4)],
    ]
    previous, last_shape, early = None, -1, False
    for b, bar in enumerate(bars):
        part = bar['part']
        solo = part in ('piano', 'guitar')
        level = {'intro': 0.34, 'head': 0.30, 'piano': 0.24, 'guitar': 0.33, 'out': 0.30, 'tag': 0.32}[part]
        nxt = bars[(b + 1) % len(bars)]
        hits = []                                             # (beat, length, chord)
        if len(bar['chords']) == 2:
            first, second = bar['chords']
            if not early:
                hits.append((0, 1.6, first))
            if solo and rng.random() < 0.45:
                hits.append((1.5, 2.0, second))               # the second chord pushed a half-beat early
            else:
                hits.append((2, 1.7, second))
            early = False
        else:
            if not solo:
                choices = [0, 0, 0, 1, 2] if not early else [2, 6]
            else:
                choices = [1, 2, 3, 4, 5, 6, 7, 0] if not early else [2, 4, 6]
            k = int(rng.choice([c for c in choices if c != last_shape] or choices))
            last_shape = k
            early = False
            for (beat, length) in shapes[k]:
                if k == 5 and beat == 3.5:
                    hits.append((beat, length, nxt['chords'][0]))
                    early = True
                else:
                    hits.append((beat, length, bar['chords'][0]))
        if part == 'tag' and bar['i'] == 3:
            hits = [(0, 6.0, bar['chords'][0])]               # the last chord, left to ring
        for (beat, length, ch) in hits:
            notes = voicing(ch, previous)
            previous = notes
            short = length < 0.5
            when = at(b, beat) + rng.uniform(-0.006, 0.012)
            for k, m in enumerate(notes):
                v = level * (0.9 + 0.2 * rng.random()) * (1.12 if k == len(notes) - 1 else 1.0)
                note = tilt(epiano(m, (0.16 if short else length * BEAT * 0.92), v), 3000, 5)
                mix.add(when + (0.004 if short else 0.013) * k + rng.uniform(0, 0.004), note, p=-0.34 + 0.12 * k, gain=0.62)


def bass(mix, bars):
    """Two to the bar under the tune (the root, then the fifth), four to the bar under the solos and through the
    bridge: the root on the first beat, the chord's tones on the way, a half step into the root that comes next."""
    lo, hi = 29, 50
    prev = 41

    def place(pc, near):
        return nearest([m for m in range(lo, hi + 1) if m % 12 == pc % 12], near)

    def play(b, beat, m, length, vel):
        note = tilt(upright(m, length * BEAT, vel), 700, 5)
        mix.add(at(b, beat) + rng.uniform(-0.004, 0.010), note, p=0.0, gain=0.74, wet=0.06)

    for b, bar in enumerate(bars):
        part = bar['part']
        nxt = bars[(b + 1) % len(bars)]['chords'][0][0]
        chords = bar['chords']
        walking = part in ('piano', 'guitar') or (part in ('head', 'out') and (bar['i'] // 8 == 2 if part == 'head' else bar['i'] < 8))
        if part == 'intro':
            walking = False
        if part == 'tag' and bar['i'] == 3:
            play(b, 0, place(chords[0][0], 34), 5.5, 0.85)
            continue
        if not walking:
            if len(chords) == 1:
                root = place(chords[0][0], prev if abs(prev - 38) < 8 else 38)
                fifth = root + 7 if root + 7 <= hi - 2 else root - 5
                play(b, 0, root, 1.9, 0.84)
                play(b, 2, fifth, 1.5, 0.64)
                prev = fifth
                if rng.random() < 0.4:
                    lead = place(nxt, prev) + (1 if rng.random() < 0.5 else -1)
                    play(b, 3.5, lead, 0.45, 0.5)
                    prev = lead
            else:
                first = place(chords[0][0], prev)
                second = place(chords[1][0], first)
                play(b, 0, first, 1.8, 0.82)
                play(b, 2, second, 1.8, 0.70)
                prev = second
            continue
        line = []
        if len(chords) == 1:
            root_pc, q = chords[0]
            tones = QUAL[q][1]
            third, fifth, seventh = tones[1], tones[2], tones[3]
            r = place(root_pc, prev)
            if r + fifth > hi and r - 12 >= lo:
                r -= 12                                       # (room above the root for the line to climb)
            pattern = int(rng.integers(0, 5))
            if pattern == 0:
                steps = [r, r + third, r + fifth]
            elif pattern == 1:
                steps = [r, r + 2 if 2 in QUAL[q][2] else r + 1, r + third]
            elif pattern == 2:
                steps = [r, r + fifth, r + third]
            elif pattern == 3:
                steps = [r, r + fifth - 12, r + third - 12] if r - 9 >= lo else [r, r + third, r + fifth]
            else:
                steps = [r + 12, r + seventh, r + fifth] if r + 12 <= hi else [r, r + third, r + fifth]
            steps = [m - 12 if m > hi else m + 12 if m < lo else m for m in steps]
            target = place(nxt, steps[-1])
            approach = target + (1 if steps[-1] > target else -1) if rng.random() < 0.75 else (target + 7 if target + 7 <= hi else target - 5)
            if approach == steps[-1]:
                approach = target - 1 if approach > target else target + 1
            line = steps + [approach]
        else:
            r1 = place(chords[0][0], prev)
            r2 = place(chords[1][0], r1)
            between = r2 + (1 if r1 > r2 else -1)
            if between == r1:
                between = r1 + QUAL[chords[0][1]][1][2] - (12 if r1 + 7 > hi else 0)
            target = place(nxt, r2)
            approach = target + (1 if r2 > target else -1)
            if approach == r2:
                approach = r2 + QUAL[chords[1][1]][1][1]
            line = [r1, between, r2, approach]
        line = [min(hi, max(lo, m)) for m in line]
        for q4, m in enumerate(line):
            play(b, q4, m, 0.93, 0.80 if q4 == 0 else 0.66 if q4 == 2 else 0.60)
            if q4 in (1, 3) and rng.random() < 0.10:           # a skipped note, low and quick, before the next beat
                play(b, q4 + 0.5, m - (12 if m - 12 >= lo else 0), 0.3, 0.34)
        prev = line[-1]


def drums(mix, bars):
    kick, ride, chick, tap = kick_hit(), ride_hit(), noise_hit(4500, 11000, 0.035, 0.25), brush_tap()
    sweep = noise_hit(1800, 7500, 0.20, 0.9, attack=0.05)
    stir = brush_stir(BEAT)
    for b, bar in enumerate(bars):
        part, i = bar['part'], bar['i']
        if part == 'intro' and i < 2:
            continue
        soft = 0.6 if part == 'intro' else 1.0
        solo = part in ('piano', 'guitar')
        last = part == 'tag' and i == 3
        for q in range(4):
            if last and q > 0:
                break
            j = rng.uniform(-0.006, 0.008)
            mix.add(at(b, q) - 0.08 + j, stir, p=-0.2 if q % 2 == 0 else 0.25, gain=(0.050 if q in (1, 3) else 0.036) * soft, wet=0.10)
            if q in (1, 3):
                mix.add(at(b, q) - 0.11 + j, sweep, p=0.1, gain=0.20 * soft * (0.85 + 0.3 * rng.random()), wet=0.10)
                mix.add(at(b, q) + j, chick, p=0.3, gain=0.10 * soft, wet=0.05)
                if rng.random() < (0.55 if solo else 0.3):     # the brush again on the off-beat, a ghost of a tap
                    mix.add(at(b, q + 0.5) + j, tap, p=0.05, gain=0.05 * (0.7 + 0.6 * rng.random()), wet=0.10)
            if solo:                                           # the ride: ding, ding-a, ding, ding-a (never quite the same)
                mix.add(at(b, q) + j, ride, p=0.35, gain=(0.055 if q in (1, 3) else 0.042) * (0.85 + 0.3 * rng.random()), wet=0.10)
                if (q in (1, 3) and rng.random() < 0.85) or (q in (0, 2) and rng.random() < 0.12):
                    mix.add(at(b, q + 0.5) + j, ride, p=0.35, gain=0.028 * (0.8 + 0.4 * rng.random()), wet=0.10)
                mix.add(at(b, q) + j, kick, gain=0.07, wet=0.0)        # (feathered: felt more than heard)
            elif q == 0 and rng.random() < 0.8:
                mix.add(at(b, q) + j, kick, gain=0.17 * soft, wet=0.0)
        if solo and rng.random() < 0.3:                        # a tap somewhere it isn't expected
            mix.add(at(b, float(rng.choice([0.5, 1.5, 2.5]))), tap, p=0.05, gain=0.085, wet=0.12)
        if i % 8 == 7 and not last and rng.random() < 0.8:     # the turn of the eight bars: three taps, each a little louder
            for k in range(3):
                mix.add(at(b, 3) + k * BEAT / 3, tap, p=-0.05 + 0.1 * k, gain=0.07 + 0.035 * k, wet=0.12)
        if i == 0 and part in ('head', 'piano', 'guitar', 'out'):
            mix.add(at(b, 0), ride, p=0.3, gain=0.075, wet=0.2)        # a new chorus: the cymbal let ring


def tune(mix, bars):
    """The tune: the vibraphone; the second eight doubled an octave down; on the way out the guitar plays it too."""
    for b, bar in enumerate(bars):
        part, i = bar['part'], bar['i']
        for (beat, length, m) in bar['tune']:
            when = at(b, beat) + rng.uniform(0.0, 0.012) + 0.012       # laid back, a hair behind the beat
            v = 0.50 + 0.10 * rng.random() + (0.05 if beat == 0 else 0)
            mix.add(when, tilt(vibes(m, length * BEAT, v), 5200, 4), p=0.28, gain=0.50, wet=0.30)
            if part == 'head' and 8 <= i < 16 and length >= 1.5:
                mix.add(when, tilt(vibes(m - 12, length * BEAT, v * 0.3), 5200, 4), p=0.1, gain=0.50, wet=0.30)
            if part in ('out', 'tag'):
                mix.add(when + 0.008, guitar(m - 12, length * BEAT * 0.95, v * 0.8), p=-0.3, gain=0.60, wet=0.24)
        if part == 'tag' and i == 3:                           # the last chord: the vibraphone runs up it
            for k, m in enumerate((69, 72, 74, 77, 81)):
                mix.add(at(b, 1) + 0.16 * k, tilt(vibes(m, 3 * BEAT, 0.30 + 0.03 * k), 5200, 4), p=0.1 + 0.08 * k, gain=0.5, wet=0.35)


def improvise(bars, first, count, lo, hi, start, busy=0.8):
    """A chorus of improvising over the chords of bars[first:first+count].  It is built the way a player thinks:
    in phrases with air between them; on the beat a note of the chord, off it a step of the scale on the way to
    the next; a run now and then up the chord itself, or three notes to a beat; the last note of a phrase held,
    come at from the note above and the half step below; and a phrase's rhythm tried again over the next chord.
    Returns (bar, beat, beats long, midi, loudness)."""
    notes = []
    total = count * 8
    s = 0
    p = start
    direction = 1
    motif = None
    while True:
        gap = int(rng.integers(2, 6)) if motif is None or rng.random() < 0.6 else int(rng.integers(1, 3))
        s += gap
        if s >= total - 3:
            break
        if motif is not None and rng.random() < 0.45:
            rhythm = list(motif)                              # the same rhythm again, over the chord that comes next
        else:
            length = int(rng.integers(4, 14))
            rhythm = []
            k = 0
            while k < length:
                r = rng.random()
                if r < busy:
                    rhythm.append((k, 1))
                    k += 1
                elif r < busy + 0.12:
                    rhythm.append((k, 2))
                    k += 2
                else:
                    k += 1                                    # a rest inside the phrase
            if not rhythm:
                rhythm = [(0, 2)]
            motif = rhythm
        span = rhythm[-1][0] + 1
        if s + span >= total - 1:
            break
        hold = int(rng.integers(2, 6))                        # the last note, held
        phrase = []
        triplet_next = False
        arpeggio = 0
        for n, (off, dur) in enumerate(rhythm):
            slot = s + off
            b, beat = first + slot // 8, (slot % 8) / 2.0
            root, q = chord_at(bars[b], beat)
            on_beat = slot % 2 == 0
            final = n == len(rhythm) - 1
            if p >= hi - 3:
                direction = -1
            elif p <= lo + 3:
                direction = 1
            elif rng.random() < 0.24:
                direction = -direction
            chord_tones = tones_in(root, QUAL[q][1], lo, hi)
            scale = tones_in(root, QUAL[q][2], lo, hi)
            if final:
                sweet = tones_in(root, QUAL[q][1][1:], lo, hi)          # (not the root: the third, fifth, seventh, ninth)
                m = nearest(sweet, p + direction * 2)
            elif on_beat or arpeggio > 0:
                arpeggio -= 1
                ahead = [t for t in chord_tones if 0 < (t - p) * direction <= 5]
                m = ahead[0] if direction > 0 and ahead else ahead[-1] if ahead else nearest(chord_tones, p + direction * 2)
            else:
                ahead = [t for t in scale if 0 < (t - p) * direction <= 2]
                m = (ahead[0] if direction > 0 else ahead[-1]) if ahead else nearest(scale, p + direction)
                if rng.random() < 0.16 and lo < p + direction < hi:     # a note between the scale's notes, in passing
                    m = p + direction
            if m == p and not final:
                m = nearest([t for t in scale if t != p], p + direction)
            vel = 0.50 + (0.06 if not on_beat else 0) + 0.10 * (m - lo) / (hi - lo) + rng.uniform(-0.05, 0.05)
            vel *= 0.85 + 0.3 * np.sin(np.pi * (n + 0.5) / len(rhythm))         # each phrase swells and falls
            if rng.random() < 0.08 and not final:
                vel *= 0.55                                               # a ghosted note
            beats = (hold if final else dur) / 2.0
            if on_beat and not final and dur == 1 and rng.random() < 0.13 and n + 2 < len(rhythm) and rhythm[n + 1][0] == off + 1:
                # three notes to the beat, running on the way we are going
                run = [t for t in scale if (t - p) * direction > 0][:3] if direction > 0 else [t for t in scale if (t - p) * direction > 0][-3:][::-1]
                if len(run) == 3:
                    for k, t in enumerate(run):
                        phrase.append((b, beat + k / 3.0, 1 / 3.0, t, vel * (0.9 + 0.05 * k)))
                    p = run[-1]
                    triplet_next = True
                    continue
            if triplet_next:                                   # (this off-beat was taken by the three)
                triplet_next = False
                continue
            phrase.append((b, beat, beats, m, vel))
            p = m
            # up (or down) the chord itself from here: its tones one after another, on the beat and off it
            if on_beat and not final and arpeggio <= 0 and rng.random() < 0.12:
                arpeggio = 3
                direction = 1 if p < (lo + hi) / 2 else -1
        if len(phrase) >= 4 and rng.random() < 0.55:
            # the last note come at from above and below
            b, beat, beats, m, vel = phrase[-1]
            b1, beat1, _, _, v1 = phrase[-2]
            b2, beat2, _, _, v2 = phrase[-3]
            root, q = chord_at(bars[b2], beat2)
            above = [t for t in tones_in(root, QUAL[q][2], lo, hi + 2) if t > m]
            if above:
                phrase[-3] = (b2, beat2, phrase[-3][2], above[0], v2)
                phrase[-2] = (b1, beat1, phrase[-2][2], m - 1, v1 * 0.9)
        notes.extend(phrase)
        s += span + hold
    return notes


def solos(mix, bars):
    starts = {}
    for b, bar in enumerate(bars):
        if bar['i'] == 0 and bar['part'] in ('piano', 'guitar'):
            starts[bar['part']] = b
    if 'piano' in starts:
        first = starts['piano']
        count = min(32, len(bars) - first)
        for (b, beat, beats, m, vel) in improvise(bars, first, count, 62, 89, 72, busy=0.80):
            when = at(b, beat) + 0.014 + rng.uniform(-0.006, 0.010)
            long_note = beats >= 1.0
            note = tilt(epiano(m, beats * BEAT * (0.96 if long_note else 0.88), vel * 0.78), 3600, 4)
            mix.add(when, note, p=0.12, gain=0.84, wet=0.26)
            if long_note and rng.random() < 0.5:               # a held note thickened with the chord's note under it
                root, q = chord_at(bars[b], beat)
                under = [t for t in tones_in(root, QUAL[q][1], m - 10, m - 3)]
                if under:
                    mix.add(when + 0.006, tilt(epiano(under[-1], beats * BEAT * 0.95, vel * 0.5), 3600, 4), p=0.05, gain=0.84, wet=0.26)
    if 'guitar' in starts:
        first = starts['guitar']
        count = min(32, len(bars) - first)
        for (b, beat, beats, m, vel) in improvise(bars, first, count, 55, 79, 64, busy=0.72):
            when = at(b, beat) + 0.018 + rng.uniform(-0.006, 0.010)
            slide = -1 if beats >= 0.5 and rng.random() < 0.16 else 0
            mix.add(when, guitar(m, beats * BEAT * 0.93, vel * 0.85, slide), p=-0.26, gain=0.84, wet=0.24)
            if b - first >= 24 and m - 12 >= 43:               # the last eight bars in octaves
                mix.add(when + 0.004, guitar(m - 12, beats * BEAT * 0.93, vel * 0.7, slide), p=-0.30, gain=0.84, wet=0.24)


def backgrounds(mix, bars):
    """Held notes from the vibraphone behind the second half of each solo: the chord's third and seventh, very soft."""
    for b, bar in enumerate(bars):
        if bar['part'] not in ('piano', 'guitar') or bar['i'] < 16 or bar['i'] >= 24:
            continue
        beat = 0
        for (root, q) in bar['chords']:
            beats = 4 / len(bar['chords'])
            tones = QUAL[q][1]
            for k, iv in enumerate((tones[1], tones[3])):
                m = nearest([x for x in range(64, 80) if x % 12 == (root + iv) % 12], 70 + 3 * k)
                mix.add(at(b, beat) + 0.02, tilt(vibes(m, beats * BEAT * 0.9, 0.16), 4200, 5), p=0.3, gain=0.5, wet=0.4)
            beat += beats


def jazz(limit=None):
    global rng
    bars = song(limit)
    n = int(round(len(bars) * 4 * BEAT * SR))
    mix = Mix(n)
    for seed, player in ((1, comping), (2, bass), (3, drums), (4, tune), (5, solos), (6, backgrounds)):
        rng = np.random.default_rng(5300 + seed)              # (each player their own dice: changing one leaves the others be)
        player(mix, bars)
    return mix.master(), bars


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


def felt(m, length, vel, attack=0.012, ring=0.20):
    """A note with no bell in it: a sine and a little of its octave, eased in (no click, no strike), gone quickly."""
    f = hz(m)
    t = np.arange(int(SR * length)) / SR
    y = np.sin(2 * np.pi * f * t) + 0.14 * np.sin(2 * np.pi * 2 * f * t) * np.exp(-t / (ring * 0.4)) + 0.20 * np.sin(2 * np.pi * 0.5 * f * t)
    e = np.sin(np.pi / 2 * np.minimum(1, t / attack)) ** 2 * np.exp(-t / ring)
    return y * e * vel


def soft_notice():
    """ui_chime: two low round notes close together (E4, A4), like a soft wooden block.  Nothing above 1.5 kHz to speak of."""
    n = int(SR * 0.55)
    y = np.zeros(n)
    for when, m, vel in ((0.0, 64, 0.8), (0.085, 69, 1.0)):
        s = felt(m, 0.45, vel, attack=0.010, ring=0.11)
        i = int(when * SR)
        y[i:i + len(s)] += s[:n - i]
    y = tilt(y, 1100, 9)
    y *= np.minimum(1, (n - np.arange(n)) / (SR * 0.08))
    return y


def soft_pick():
    """chime_soft: two felted mallet notes going up (G4, C5), short and low, with a breath of room."""
    n = int(SR * 0.8)
    x = np.zeros((n, 2))
    for when, m, vel, p in ((0.0, 67, 0.8, -0.1), (0.11, 72, 1.0, 0.1)):
        s = pan(felt(m, 0.6, vel, attack=0.014, ring=0.17), p)
        i = int(when * SR)
        x[i:i + len(s)] += s[:n - i]
    x = room(tilt(x, 1200, 9), wet=0.18, size=0.9, damp=3000)
    x *= np.minimum(1, (n - np.arange(n)) / (SR * 0.15))[:, None]
    return x


def soft_phone():
    """phone: one round note that slides up a fourth as it sounds (E4 to A4) and is gone in a third of a second."""
    n = int(SR * 0.5)
    t = np.arange(n) / SR
    f = hz(64) * (hz(69) / hz(64)) ** (np.clip(t / 0.10, 0, 1) ** 0.7)
    ph = 2 * np.pi * np.cumsum(f) / SR
    y = np.sin(ph) + 0.12 * np.sin(2 * ph) * np.exp(-t / 0.05) + 0.20 * np.sin(0.5 * ph)
    y *= np.sin(np.pi / 2 * np.minimum(1, t / 0.018)) ** 2 * np.exp(-t / 0.12)
    y = tilt(y, 1100, 9)
    return y * np.minimum(1, (n - np.arange(n)) / (SR * 0.1))


def soft_coin():
    """coin: three felted notes running up a chord (A4, C#5, E5), a fifteenth of a second apart, the last left a moment longer."""
    n = int(SR * 0.75)
    x = np.zeros((n, 2))
    for when, m, vel, ring, p in ((0.0, 69, 0.72, 0.10, -0.12), (0.068, 73, 0.84, 0.10, 0.0), (0.136, 76, 1.0, 0.17, 0.12)):
        s = pan(felt(m, 0.55, vel, attack=0.010, ring=ring), p)
        i = int(when * SR)
        x[i:i + len(s)] += s[:n - i]
    x = room(tilt(x, 1300, 9), wet=0.15, size=0.9, damp=3000)
    return x * np.minimum(1, (n - np.arange(n)) / (SR * 0.15))[:, None]


# ---------------------------------------------------------------- water
def bubble_cloud(n, times, radii, loud, wrap=True):
    """Bubbles (van den Doel 2005): each one a sine that dies away, higher for a smaller bubble (3 / radius Hz) and
    shorter-lived, its pitch rising a little as it comes up.  times in seconds, radii in metres, into n samples of stereo."""
    out = np.zeros((n, 2))
    for when, r, a in zip(times, radii, loud):
        f0 = 3.0 / r
        d = 0.043 * f0 + 0.0014 * f0 ** 1.5
        m = int(min(SR * 0.4, SR * 6.0 / d)) + 1
        t = np.arange(m) / SR
        f = f0 * (1 + 0.1 * d * t)
        s = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-d * t) * np.minimum(1, t * f0 / 1.5) * a * r ** 0.5
        st = pan(s, rng.uniform(-0.7, 0.7))
        i = int(when * SR) % n
        while len(st) > 0:
            k = min(len(st), n - i)
            out[i:i + k] += st[:k]
            st = st[k:]
            i = 0
            if not wrap:
                break
    return out


def stroke(at_s, strength, length_n):
    """One stroke through the water: the arms' push folds water over (big slow bubbles, close together), and for
    a second after it drops fall back (small ones, further and further apart)."""
    push = int(260 * strength)
    t_push = at_s + np.abs(rng.normal(0, 0.16, push)) * np.sign(rng.uniform(-0.35, 1, push))
    r_push = np.exp(rng.uniform(np.log(0.0014), np.log(0.009), push))                 # 330 Hz .. 2.1 kHz
    drops = int(110 * strength)
    t_drops = at_s + 0.12 + rng.exponential(0.34, drops)
    r_drops = np.exp(rng.uniform(np.log(0.0006), np.log(0.0022), drops))              # 1.4 .. 5 kHz
    times = np.concatenate([t_push, t_drops])
    radii = np.concatenate([r_push, r_drops])
    loud = np.concatenate([rng.uniform(0.3, 1.0, push), rng.uniform(0.15, 0.6, drops) * 1.5])
    return bubble_cloud(length_n, times, radii, loud * strength)


def swim_loop():
    """About nine seconds of swimming that joins its own beginning: seven strokes, no two the same distance apart
    or the same strength, the water moving quietly between them."""
    global rng
    rng = np.random.default_rng(5391)
    gaps = np.array([1.22, 1.38, 1.15, 1.44, 1.27, 1.34, 1.20])
    n = int(SR * gaps.sum())
    x = np.zeros((n, 2))
    when = 0.35
    for g, strength in zip(gaps, (1.0, 0.82, 0.94, 0.76, 1.0, 0.86, 0.92)):
        x += stroke(when, strength, n)
        when += g
    # the water's own quiet movement, all the time: a few bubbles a second, and the faintest wash
    idle = int(26 * n / SR)
    x += bubble_cloud(n, rng.uniform(0, n / SR, idle), np.exp(rng.uniform(np.log(0.0010), np.log(0.006), idle)), rng.uniform(0.1, 0.5, idle))
    x = x / np.abs(x).max()
    wash = band(rng.normal(0, 1, (n, 2)), 250, 2400, soft=0.8)
    t = np.arange(n) / SR
    swell = np.zeros(n)
    when = 0.35
    for g in gaps:
        for shift in (-n / SR, 0, n / SR):                    # (round the loop)
            swell += np.exp(-((t - when - 0.1 - shift) / 0.28) ** 2)
        when += g
    x += wash / np.abs(wash).max() * (0.035 + 0.10 * swell)[:, None]
    return tilt(band(x, 120, 9000, soft=0.6), 2600, 3, loop=True)


def swim_enter():
    """Slipping in: the water closing over (a low soft thump, a rush of big bubbles), then what comes up after."""
    global rng
    rng = np.random.default_rng(5392)
    n = int(SR * 1.5)
    t = np.arange(n) / SR
    k = 420
    times = np.abs(rng.normal(0.05, 0.10, k))
    x = bubble_cloud(n, times, np.exp(rng.uniform(np.log(0.0016), np.log(0.012), k)), rng.uniform(0.3, 1.0, k), wrap=False)
    k = 160
    x += bubble_cloud(n, 0.15 + rng.exponential(0.32, k), np.exp(rng.uniform(np.log(0.0006), np.log(0.0025), k)), rng.uniform(0.2, 0.7, k) * 1.5, wrap=False)
    x = x / np.abs(x).max()
    thump = band(rng.normal(0, 1, n), 60, 320, soft=0.6) * np.minimum(1, t / 0.012) * np.exp(-t / 0.09)
    x += pan(thump / np.abs(thump).max(), 0.0) * 0.55
    wash = band(rng.normal(0, 1, (n, 2)), 300, 2600, soft=0.8) * (np.exp(-((t - 0.16) / 0.2) ** 2) * 0.16)[:, None]
    x += wash / max(1e-9, np.abs(wash).max()) * 0.16
    x *= np.minimum(1, (n / SR - t) / 0.4)[:, None]
    return tilt(band(x, 60, 9000, soft=0.6), 2000, 4)


if __name__ == '__main__':
    want = {a for a in ARGS if a in ('sfx', 'music')}
    limit = next((int(a.split('=')[1]) for a in ARGS if a.startswith('bars=')), None)
    only = next((a.split('=')[1].split(',') for a in ARGS if a.startswith('only=')), None)
    if only:
        made = {'complete_cozy': (complete_cozy, 0.62, 0.5), 'ui_chime': (soft_notice, 0.62, 0.5), 'chime_soft': (soft_pick, 0.62, 0.5),
                'phone': (soft_phone, 0.62, 0.5), 'coin': (soft_coin, 0.62, 0.5), 'swim_loop': (swim_loop, 0.55, 0.6), 'swim_enter': (swim_enter, 0.6, 0.5)}
        for name in only:
            make, peak, quality = made[name]
            write(name, make(), peak=peak, quality=quality)
        sys.exit(0)
    if not want or 'sfx' in want:
        write('complete_cozy', complete_cozy(), peak=0.62)
        write('ui_chime', soft_notice(), peak=0.62)
        write('chime_soft', soft_pick(), peak=0.62)
        write('phone', soft_phone(), peak=0.62)
        write('coin', soft_coin(), peak=0.62)
        write('swim_loop', swim_loop(), peak=0.55, quality=0.6)
        write('swim_enter', swim_enter(), peak=0.6)
    if not want or 'music' in want:
        out, bars = jazz(limit)
        print('%d bars: %s' % (len(bars), ', '.join('%s %d' % (p, sum(1 for b in bars if b['part'] == p)) for p in ('intro', 'head', 'piano', 'guitar', 'out', 'tag'))))
        write('music_jazz', out, peak=0.84, quality=0.5)
