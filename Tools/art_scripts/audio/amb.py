import mido, random, subprocess, os
r = random.Random(5); TPB = 480
mid = mido.MidiFile(ticks_per_beat=TPB); meta = mido.MidiTrack(); mid.tracks.append(meta)
meta.append(mido.MetaMessage('set_tempo', tempo=mido.bpm2tempo(60)))
ev = []
for ch, pan in [(0, 20), (1, 64), (2, 108)]:
    ev.append((0, mido.Message('program_change', channel=ch, program=123)))
    ev.append((0, mido.Message('control_change', channel=ch, control=10, value=pan)))
    ev.append((0, mido.Message('control_change', channel=ch, control=91, value=90)))
    ev.append((0, mido.Message('control_change', channel=ch, control=7, value=70 + ch * 8)))
t = 0.5
while t < 36:
    ch = r.randrange(3); n = r.choice([72, 76, 79, 84, 86, 88, 91]); burst = r.randint(1, 4)
    for k in range(burst):
        on = t + k * r.uniform(0.12, 0.25)
        ev.append((int(on * TPB), mido.Message('note_on', channel=ch, note=n + r.choice([0, 0, 2, -3]), velocity=r.randint(35, 75))))
        ev.append((int((on + r.uniform(0.15, 0.4)) * TPB), mido.Message('note_off', channel=ch, note=n, velocity=0)))
    t += r.uniform(0.8, 3.5)
ev.sort(key=lambda e: e[0]); tr = mido.MidiTrack(); mid.tracks.append(tr); last = 0
for tt, m in ev: m.time = tt - last; last = tt; tr.append(m)
mid.save('out/amb_birds.mid')
subprocess.run(['fluidsynth', '-ni', '-F', 'out/amb_birds.wav', '-r', '44100', '-g', '0.5', '/usr/share/sounds/sf2/FluidR3_GM.sf2', 'out/amb_birds.mid'], check=True, capture_output=True)
# loop-friendly: trim to 38 s with short crossfades at both ends
subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', 'out/amb_birds.wav', '-t', '38', '-af', 'loudnorm=I=-24:TP=-4,afade=t=in:d=1.5,afade=t=out:st=36.5:d=1.5', '-c:a', 'libvorbis', '-q:a', '4', 'out/amb_birds.ogg'], check=True)
os.remove('out/amb_birds.wav'); print('birds ok')
