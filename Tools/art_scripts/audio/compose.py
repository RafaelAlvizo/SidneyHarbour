"""Cozy background music for Sidney Harbour, composed procedurally and rendered with
FluidSynth + FluidR3_GM (MIT).  Each time of day gets its own small piece with a
clear structure (intro, A, A', B, A, outro), singable motifs, gentle accompaniment
and soft percussion, in the spirit of life-sim town music."""
import random, math, os, subprocess, sys
import mido

SF2 = '/usr/share/sounds/sf2/FluidR3_GM.sf2'
OUT = sys.argv[1] if len(sys.argv) > 1 else '/home/claude/audio/out'
os.makedirs(OUT, exist_ok=True)
TPB = 480
MAJOR = [0, 2, 4, 5, 7, 9, 11]


class Song:
    def __init__(self, name, bpm, key, seed, swing=0.5, beats=4):
        self.name, self.bpm, self.key, self.swing, self.beats = name, bpm, key, swing, beats
        self.rng = random.Random(seed)
        self.tracks = {}   # channel -> (program, [notes])
        self.prog = []      # one chord per bar: (degree, seventh, extensions)

    def track(self, ch, program):
        self.tracks.setdefault(ch, (program, []))
        return self.tracks[ch][1]

    def note(self, ch, beat, dur, pitch, vel):
        t = beat
        # swing the off-beat eighths
        frac = beat - math.floor(beat)
        if self.swing != 0.5 and abs(frac - 0.5) < 1e-3:
            t = math.floor(beat) + self.swing
        if ch not in self.tracks: self.track(ch, 0)
        jitter = self.rng.uniform(-0.012, 0.012) if ch != 9 else self.rng.uniform(-0.006, 0.006)
        self.tracks[ch][1].append((max(0.0, t + jitter), dur, int(pitch), max(1, min(127, int(vel)))))

    # ---------------------------------------------------------------- harmony helpers
    def scale_pitch(self, degree, octave=4):
        o, d = divmod(degree, 7)
        return 12 * (octave + 1 + o) + self.key + MAJOR[d]

    def chord_tones(self, bar, seventh=None, octave=4):
        deg, sev, ext = self.prog[bar % len(self.prog)]
        tones = [deg, deg + 2, deg + 4] + ([deg + 6] if (sev if seventh is None else seventh) else []) + ([deg + 8] if ext else [])
        return [self.scale_pitch(t, octave) for t in tones]

    def chord_pcs(self, bar):
        return {p % 12 for p in self.chord_tones(bar, True)}

    def scale_pcs(self):
        return {(self.key + s) % 12 for s in MAJOR}

    def write(self):
        mid = mido.MidiFile(ticks_per_beat=TPB)
        meta = mido.MidiTrack(); mid.tracks.append(meta)
        meta.append(mido.MetaMessage('set_tempo', tempo=mido.bpm2tempo(self.bpm)))
        meta.append(mido.MetaMessage('time_signature', numerator=self.beats, denominator=4))
        for ch, (prog, notes) in sorted(self.tracks.items()):
            tr = mido.MidiTrack(); mid.tracks.append(tr)
            ev = []
            if ch != 9:
                ev.append((0, mido.Message('program_change', channel=ch, program=prog)))
            ev.append((0, mido.Message('control_change', channel=ch, control=91, value=70)))   # reverb send
            ev.append((0, mido.Message('control_change', channel=ch, control=93, value=20)))   # chorus
            ev.append((0, mido.Message('control_change', channel=ch, control=7, value=VOL.get((self.name, ch), 100))))
            ev.append((0, mido.Message('control_change', channel=ch, control=10, value=PAN.get((self.name, ch), 64))))
            for (b, d, p, v) in notes:
                on = int(b * TPB); off = int((b + d) * TPB)
                ev.append((on, mido.Message('note_on', channel=ch, note=p, velocity=v)))
                ev.append((max(on + 1, off - 1), mido.Message('note_off', channel=ch, note=p, velocity=0)))
            ev.sort(key=lambda e: (e[0], 0 if e[1].type == 'note_off' else 1))
            last = 0
            for t, m in ev:
                m.time = t - last; last = t; tr.append(m)
        path = os.path.join(OUT, self.name + '.mid')
        mid.save(path)
        return path


VOL, PAN = {}, {}

# ---------------------------------------------------------------- melody writer
RHYTHMS_4 = [
    [(0, 1), (1, 0.5), (1.5, 0.5), (2, 1.5), (3.5, 0.5)],
    [(0, 0.5), (0.5, 0.5), (1, 1), (2, 0.5), (2.5, 0.5), (3, 1)],
    [(0, 1.5), (1.5, 0.5), (2, 1), (3, 1)],
    [(0.5, 0.5), (1, 0.5), (1.5, 1), (2.5, 0.5), (3, 1)],
    [(0, 0.75), (0.75, 0.25), (1, 1), (2, 0.75), (2.75, 0.25), (3, 1)],
    [(0, 1), (1, 1), (2, 2)],
]
CADENCE = [[(0, 1), (1, 0.5), (1.5, 0.5), (2, 2)], [(0, 0.5), (0.5, 0.5), (1, 3)], [(0, 3), (3, 1)]]


def snap(song, pitch, pcs, lo, hi, prefer_up=None):
    best = None
    for d in range(0, 7):
        for s in ((1, -1) if prefer_up else (-1, 1)):
            q = pitch + s * d
            if lo <= q <= hi and q % 12 in pcs:
                return q
    return max(lo, min(hi, pitch))


def melody(song, ch, start_bar, bars, lo, hi, vel=88, motif_seed=None, density=1.0, answer=False, rhythms=None):
    """Write `bars` bars of melody in 4-bar phrases: motif, variation, motif again, cadence."""
    rng = random.Random(motif_seed if motif_seed is not None else song.rng.random())
    rhythms = rhythms or RHYTHMS_4
    scale = song.scale_pcs()
    center = (lo + hi) // 2
    r1, r2 = rng.choice(rhythms), rng.choice(rhythms)
    motif_iv = None
    pitch = snap(song, center + rng.randint(-3, 3), song.chord_pcs(start_bar), lo, hi)
    for phrase in range(bars // 4):
        for k in range(4):
            bar = start_bar + phrase * 4 + k
            last = k == 3
            rh = rng.choice(CADENCE) if last else (r1 if k in (0, 2) else r2)
            if density < 1 and not last and rng.random() > density:
                rh = [(0, 2), (2, 2)]
            chord = song.chord_pcs(bar)
            notes = []
            for i, (b, d) in enumerate(rh):
                strong = abs(b - round(b)) < 1e-3 and int(round(b)) % 2 == 0
                if k == 2 and motif_iv and i < len(motif_iv):
                    # repeat the opening motif shape, re-anchored on this chord
                    target = pitch + motif_iv[i]
                else:
                    step = rng.choice([-2, -1, -1, 1, 1, 2, -2, 3, -3, 4, -4]) if not strong else rng.choice([-4, -3, -2, 2, 3, 4, -2, 5, -5])
                    # gentle arc: rise in the first half of the phrase, fall at the end
                    bias = 1 if k < 2 else -1
                    target = pitch + step + (bias if rng.random() < 0.4 else 0)
                    if target > hi - 2: target -= 4
                    if target < lo + 2: target += 4
                pcs = chord if (strong or d >= 1) else scale
                if last and i == len(rh) - 1:
                    ct = song.chord_tones(bar, False)
                    pcs = {ct[0] % 12, ct[1] % 12} if not answer else {ct[1] % 12, ct[2] % 12}
                prev = pitch
                pitch = snap(song, target, pcs, lo, hi, prefer_up=target >= pitch)
                if len(notes) >= 2 and pitch == notes[-1] == notes[-2]:
                    pitch = snap(song, pitch + rng.choice([-2, 2, 3, -3]), pcs, lo, hi, prefer_up=rng.random() < 0.5)
                notes.append(pitch)
                v = vel + (8 if strong else -6) + rng.randint(-5, 5) - (10 if b % 1 else 0)
                song.note(ch, bar * song.beats + b, d * 0.95, pitch, v)
            if k == 0 and phrase == 0:
                base = notes[0]
                motif_iv = [n - base for n in notes]
            if k == 1:
                pass
        # second phrase answers the first
        answer = not answer


# ---------------------------------------------------------------- accompaniment
def pad(song, ch, bars, start=0, octave=3, vel=46, seventh=True):
    for bar in range(start, start + bars):
        for p in song.chord_tones(bar, seventh, octave):
            song.note(ch, bar * song.beats, song.beats * 0.98, p + 12 if p < 48 else p, vel + song.rng.randint(-3, 3))


def bass(song, ch, bars, start=0, style='simple', vel=80):
    for bar in range(start, start + bars):
        root = song.chord_tones(bar, False, 2)[0]
        nxt = song.chord_tones(bar + 1, False, 2)[0]
        b0 = bar * song.beats
        if style == 'simple':
            song.note(ch, b0, 1.6, root, vel); song.note(ch, b0 + 2, 1.4, root + 7, vel - 10)
            if song.rng.random() < 0.5: song.note(ch, b0 + 3.5, 0.45, nxt - 1 if nxt > root else nxt + 2, vel - 18)
        elif style == 'walk':
            tones = [root, root + 4 if (root + 4) % 12 in song.chord_pcs(bar) else root + 3, root + 7, nxt + (1 if song.rng.random() < 0.5 else -1)]
            for i, p in enumerate(tones):
                song.note(ch, b0 + i, 0.9, p, vel - (0 if i == 0 else 8))
        elif style == 'bounce':
            song.note(ch, b0, 0.45, root, vel); song.note(ch, b0 + 1.5, 0.4, root + 12, vel - 18)
            song.note(ch, b0 + 2, 0.45, root + 7, vel - 6); song.note(ch, b0 + 3, 0.45, root, vel - 12); song.note(ch, b0 + 3.5, 0.4, root + 12, vel - 20)
        elif style == 'long':
            song.note(ch, b0, song.beats * 0.95, root, vel)


def arpeggio(song, ch, bars, start=0, octave=4, vel=60, pattern=(0, 1, 2, 3, 2, 1, 2, 3), step=0.5, seventh=True):
    for bar in range(start, start + bars):
        tones = song.chord_tones(bar, seventh, octave)
        tones = tones + [t + 12 for t in tones]
        for i, idx in enumerate(pattern):
            b = bar * song.beats + i * step
            if b >= (bar + 1) * song.beats: break
            song.note(ch, b, step * 1.8, tones[idx % len(tones)], vel + (8 if i == 0 else 0) + song.rng.randint(-6, 4))


def fingerpick(song, ch, bars, start=0, vel=62):
    for bar in range(start, start + bars):
        t = song.chord_tones(bar, False, 3)
        bassn = t[0] if t[0] >= 45 else t[0] + 12
        hi = song.chord_tones(bar, False, 4)
        pat = [(0, bassn, 1.6), (0.5, hi[1], 1), (1, hi[2], 1), (1.5, hi[0] + 12, 0.9), (2, bassn + 7, 1.5), (2.5, hi[1], 1), (3, hi[2], 1), (3.5, hi[1] + 12 if song.rng.random() < 0.5 else hi[2], 0.8)]
        for b, p, d in pat:
            song.note(ch, bar * song.beats + b, d, p, vel + (10 if b == 0 else 0) + song.rng.randint(-6, 4))


def comp(song, ch, bars, start=0, vel=56, octave=4, offbeats=True):
    """Light chord stabs (marimba / piano / guitar) on the off-beats."""
    for bar in range(start, start + bars):
        tones = song.chord_tones(bar, True, octave)[1:]
        for beat in ((0.5, 1.5, 2.5, 3.5) if offbeats else (0, 1, 2, 3)):
            if song.rng.random() < 0.12: continue
            for p in tones:
                song.note(ch, bar * song.beats + beat, 0.35, p, vel + song.rng.randint(-6, 4))


def drums(song, bars, start=0, style='soft', vel=60):
    for bar in range(start, start + bars):
        b0 = bar * song.beats
        if style == 'soft':
            song.note(9, b0, 0.2, 36, vel); song.note(9, b0 + 2, 0.2, 36, vel - 10)
            for i in range(8): song.note(9, b0 + i * 0.5, 0.1, 70, vel - 22 + (6 if i % 2 == 0 else 0))
            song.note(9, b0 + 1, 0.1, 37, vel - 12); song.note(9, b0 + 3, 0.1, 37, vel - 8)
        elif style == 'brush':
            song.note(9, b0, 0.2, 36, vel - 14)
            for i in range(4): song.note(9, b0 + i, 0.3, 69, vel - 20)
            song.note(9, b0 + 1, 0.2, 38, vel - 34); song.note(9, b0 + 3, 0.2, 38, vel - 30)
            song.note(9, b0 + 2.66, 0.1, 42, vel - 28)
        elif style == 'bouncy':
            song.note(9, b0, 0.2, 36, vel); song.note(9, b0 + 1.5, 0.2, 36, vel - 16); song.note(9, b0 + 2, 0.2, 36, vel - 6)
            song.note(9, b0 + 1, 0.15, 39, vel - 10); song.note(9, b0 + 3, 0.15, 39, vel - 6)
            for i in range(8): song.note(9, b0 + i * 0.5, 0.1, 54 if i % 2 else 42, vel - 26)
        elif style == 'triangle':
            song.note(9, b0, 0.4, 81, vel - 25)


def glints(song, ch, bars, start=0, vel=50, octave=6):
    """Sparkly little high notes (glockenspiel / celesta) at phrase ends."""
    for bar in range(start, start + bars):
        if bar % 4 == 3 or song.rng.random() < 0.15:
            tones = song.chord_tones(bar, False, octave)
            for i, p in enumerate(tones):
                song.note(ch, bar * song.beats + 2 + i * 0.5, 0.8, p, vel - i * 4)


# ---------------------------------------------------------------- the pieces
def P(*degs):
    out = []
    for d in degs:
        sev = isinstance(d, str) and d.endswith('7')
        ext = isinstance(d, str) and d.endswith('9')
        n = int(str(d).rstrip('79'))
        out.append((n, sev or ext, ext))
    return out


def piece_title():
    s = Song('music_title', 84, 5, 11)   # F major
    s.prog = P(0, 5, 3, 4, 0, 2, 3, 4,   0, 5, 1, 4, 3, 4, 0, 0) * 3
    s.track(0, 0); s.track(1, 48); s.track(2, 9); s.track(3, 32); s.track(4, 46)
    VOL.update({('music_title', 1): 70, ('music_title', 2): 78, ('music_title', 4): 85})
    arpeggio(s, 4, 2, 0, octave=4, vel=58)                    # harp intro
    pad(s, 1, 40, 2, vel=40)
    for sec, (st, seed) in enumerate([(2, 1), (10, 1), (18, 2), (26, 1)]):
        melody(s, 0, st, 8, 65, 84, vel=78, motif_seed=seed)
        arpeggio(s, 4, 8, st, octave=3, vel=48, pattern=(0, 2, 1, 2, 0, 2, 1, 3))
        bass(s, 3, 8, st, 'long', vel=62)
        glints(s, 2, 8, st, vel=44)
    for p in s.chord_tones(34, True, 4): s.note(0, 34 * 4, 6, p, 60)
    s.note(3, 34 * 4, 6, s.chord_tones(34, False, 2)[0], 60)
    return s


def piece_morning():
    s = Song('music_morning', 100, 7, 23)   # G major
    s.prog = P(0, 3, 0, 4, 5, 3, 1, 4,  0, 3, 5, 4, 3, 4, 0, 0)
    s.track(0, 73); s.track(1, 25); s.track(2, 45); s.track(3, 32); s.track(4, 9)
    VOL.update({('music_morning', 0): 92, ('music_morning', 2): 70, ('music_morning', 4): 70})
    PAN.update({('music_morning', 1): 44, ('music_morning', 2): 84})
    fingerpick(s, 1, 2, 0)
    form = [(2, 5, True), (10, 5, False), (18, 7, True), (26, 5, True)]
    for st, seed, full in form:
        fingerpick(s, 1, 8, st)
        melody(s, 0, st, 8, 67, 88, vel=82, motif_seed=seed, density=1.0 if full else 0.7)
        bass(s, 3, 8, st, 'simple', vel=70)
        if st >= 10: comp(s, 2, 8, st, vel=44, octave=4)
        glints(s, 4, 8, st, vel=46)
        drums(s, 8, st, 'triangle', vel=70)
    fingerpick(s, 1, 2, 34)
    for p in s.chord_tones(36, False, 4): s.note(1, 36 * 4, 4, p, 60)
    return s


def piece_afternoon():
    s = Song('music_afternoon', 108, 0, 37)   # C major
    s.prog = P(0, 5, 1, 4, 0, 5, 3, 4,  3, 4, 2, 5, 1, 4, 0, 0)
    s.track(0, 79); s.track(1, 12); s.track(2, 24); s.track(3, 33); s.track(4, 13)
    VOL.update({('music_afternoon', 0): 84, ('music_afternoon', 1): 82, ('music_afternoon', 4): 60})
    PAN.update({('music_afternoon', 1): 46, ('music_afternoon', 2): 82})
    comp(s, 1, 2, 0, vel=62, octave=4)
    drums(s, 2, 0, 'soft', vel=56)
    for st, seed in [(2, 3), (10, 3), (18, 9), (26, 3)]:
        comp(s, 1, 8, st, vel=58, octave=4)
        arpeggio(s, 2, 8, st, octave=3, vel=52, pattern=(0, 2, 1, 2), step=1.0, seventh=False)
        melody(s, 0, st, 8, 69, 88, vel=86, motif_seed=seed)
        bass(s, 3, 8, st, 'bounce', vel=74)
        drums(s, 8, st, 'soft', vel=58)
        if st == 18: melody(s, 4, st, 8, 76, 96, vel=50, motif_seed=seed + 1, density=0.5)
    for p in s.chord_tones(34, True, 4): s.note(1, 34 * 4, 3, p, 64)
    s.note(3, 34 * 4, 3, s.chord_tones(34, False, 2)[0], 70); s.note(9, 34 * 4, 0.5, 49, 50)
    return s


def piece_evening():
    s = Song('music_evening', 82, 3, 41, swing=0.6)   # Eb major, lazy swing
    s.prog = P('1' + '7', '4' + '7', '0' + '7', '5' + '7', '1' + '7', '4' + '7', '0' + '9', '0' + '7',
               '3' + '7', '2' + '7', '5' + '7', '1' + '7', '3' + '7', '4' + '7', '0' + '9', '0' + '7')
    s.track(0, 11); s.track(1, 4); s.track(3, 32); s.track(4, 65)
    VOL.update({('music_evening', 0): 84, ('music_evening', 1): 80, ('music_evening', 4): 66})
    PAN.update({('music_evening', 0): 76, ('music_evening', 1): 52})
    for st in range(0, 34, 1):
        pass
    comp(s, 1, 2, 0, vel=50, octave=4, offbeats=False)
    for st, seed, lead in [(2, 4, 0), (10, 4, 0), (18, 8, 4), (26, 4, 0)]:
        for bar in range(st, st + 8):
            tones = s.chord_tones(bar, True, 4)
            for b in (0, 1.5, 2.5):
                for p in tones[1:]: s.note(1, bar * 4 + b, 0.8 if b else 1.4, p, 46 + s.rng.randint(-4, 4))
        melody(s, lead, st, 8, 63 if lead == 4 else 67, 82 if lead == 4 else 86, vel=74, motif_seed=seed, density=0.85)
        bass(s, 3, 8, st, 'walk', vel=72)
        drums(s, 8, st, 'brush', vel=60)
    for p in s.chord_tones(34, True, 4): s.note(1, 34 * 4, 5, p, 54)
    s.note(3, 34 * 4, 5, s.chord_tones(34, False, 2)[0], 64)
    return s


def piece_night():
    s = Song('music_night', 64, 9, 53)   # A major, slow
    s.prog = P(0, 3, 5, 4, 0, 3, 1, 4,  5, 3, 0, 4, 3, 4, 0, 0)
    s.track(0, 10); s.track(1, 89); s.track(2, 0); s.track(3, 32)
    VOL.update({('music_night', 0): 76, ('music_night', 1): 60, ('music_night', 2): 72})
    pad(s, 1, 36, 0, vel=40)
    for st, seed in [(2, 6), (10, 6), (18, 12), (26, 6)]:
        melody(s, 0, st, 8, 72, 91, vel=64, motif_seed=seed, density=0.6, rhythms=[[(0, 2), (2, 1), (3, 1)], [(0, 1), (1, 1), (2, 2)], [(0, 3), (3, 1)]])
        arpeggio(s, 2, 8, st, octave=3, vel=36, pattern=(0, 2, 3, 2), step=1.0)
        bass(s, 3, 8, st, 'long', vel=50)
    for p in s.chord_tones(34, True, 4): s.note(2, 34 * 4, 6, p, 42)
    return s


def piece_minigame():
    s = Song('music_minigame', 124, 2, 61)   # D major, playful
    s.prog = P(0, 4, 5, 3, 0, 4, 3, 4) * 2
    s.track(0, 71); s.track(1, 45); s.track(2, 9); s.track(3, 33)
    VOL.update({('music_minigame', 1): 84, ('music_minigame', 2): 66})
    for st, seed in [(0, 21), (8, 21), (16, 22), (24, 21)]:
        comp(s, 1, 8, st, vel=60, octave=4, offbeats=False)
        melody(s, 0, st, 8, 66, 86, vel=84, motif_seed=seed)
        bass(s, 3, 8, st, 'bounce', vel=74)
        glints(s, 2, 8, st, vel=48)
        drums(s, 8, st, 'bouncy', vel=56)
    return s


def piece_drive():
    s = Song('music_drive', 116, 10, 71)   # Bb major, sunny drive
    s.prog = P(0, 4, 5, 3, 0, 4, 3, 4,  5, 3, 0, 4, 5, 3, 1, 4)
    s.track(0, 22); s.track(1, 25); s.track(2, 4); s.track(3, 33); s.track(4, 9)
    VOL.update({('music_drive', 0): 80, ('music_drive', 1): 74, ('music_drive', 4): 62})
    PAN.update({('music_drive', 1): 40, ('music_drive', 2): 88})
    for st, seed in [(0, 31), (8, 31), (16, 32), (24, 31)]:
        for bar in range(st, st + 8):
            tones = s.chord_tones(bar, False, 4)
            for i, b in enumerate((0, 0.5, 1.5, 2, 2.5, 3.5)):
                for p in tones: s.note(1, bar * 4 + b, 0.3, p, 52 + (10 if i in (0, 3) else 0))
        comp(s, 2, 8, st, vel=44, octave=4)
        melody(s, 0, st, 8, 67, 86, vel=80, motif_seed=seed)
        bass(s, 3, 8, st, 'bounce', vel=76)
        drums(s, 8, st, 'bouncy', vel=60)
        glints(s, 4, 8, st, vel=44)
    return s


def render(song):
    mid = song.write()
    wav = os.path.join(OUT, song.name + '.wav')
    subprocess.run(['fluidsynth', '-ni', '-F', wav, '-r', '44100', '-g', '0.55',
                    '-o', 'synth.reverb.active=1', '-o', 'synth.reverb.room-size=0.72', '-o', 'synth.reverb.width=0.9',
                    '-o', 'synth.reverb.level=0.75', '-o', 'synth.reverb.damp=0.35', '-o', 'synth.chorus.active=1',
                    SF2, mid], check=True, capture_output=True)
    ogg = os.path.join(OUT, song.name + '.ogg')
    # gentle warmth: a touch of low-pass and loudness normalisation, then fade the tail
    dur = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', wav], capture_output=True, text=True).stdout.strip())
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', wav, '-af',
                    'lowpass=f=12500,loudnorm=I=-19:TP=-2:LRA=11,afade=t=in:d=0.4,afade=t=out:st=%.2f:d=3' % max(0, dur - 3),
                    '-ar', '44100', '-c:a', 'libvorbis', '-q:a', '5', ogg], check=True)
    os.remove(wav)
    return ogg, dur


if __name__ == '__main__':
    only = sys.argv[2:]
    for fn in [piece_title, piece_morning, piece_afternoon, piece_evening, piece_night, piece_minigame, piece_drive]:
        s = fn()
        if only and s.name not in only: continue
        ogg, dur = render(s)
        print(s.name, round(dur, 1), 's', os.path.getsize(ogg) // 1024, 'KB')
