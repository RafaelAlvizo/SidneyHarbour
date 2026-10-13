import pathlib,urllib.request,math,random,wave,struct
R=pathlib.Path(__file__).resolve().parents[1]/'Assets'/'Harbor'/'Resources'
F=R/'Fonts';F.mkdir(parents=True,exist_ok=True)
for family,font in [('cormorantgaramond','CormorantGaramond[wght].ttf'),('dmsans','DMSans[opsz,wght].ttf')]:
    base='https://raw.githubusercontent.com/google/fonts/main/ofl/'+family+'/'
    try:
        for remote,local in [(font,family+'.ttf'),('OFL.txt',family+'-OFL.txt')]:
            data=urllib.request.urlopen(base+urllib.parse.quote(remote),timeout=60).read();(F/local).write_bytes(data)
    except Exception as exc:print('FONT',family,exc)
A=R/'Audio';A.mkdir(exist_ok=True)
random.seed(845)
def write(name,seconds,fn):
    rate=22050
    with wave.open(str(A/(name+'.wav')),'wb') as w:
        w.setnchannels(1);w.setsampwidth(2);w.setframerate(rate)
        w.writeframes(b''.join(struct.pack('<h',int(max(-1,min(1,fn(i/rate)))*32767)) for i in range(int(seconds*rate))))
write('step',.17,lambda t:(random.uniform(-1,1)*.6+math.sin(t*650)*.15)*math.exp(-t*35)*.45)
write('click',.09,lambda t:math.sin(2*math.pi*(900-200*t)*t)*math.exp(-t*65)*.3)
write('stitch',.13,lambda t:(math.sin(t*1800)*.3+random.uniform(-1,1)*.35)*math.exp(-t*35)*.25)
write('reward',.7,lambda t:sum(math.sin(2*math.pi*f*t)*math.exp(-max(0,t-j*.08)*7)*(t>j*.08) for j,f in enumerate([523.25,659.25,783.99]))*.12)
slow=[random.uniform(-1,1) for _ in range(22050*24+1)]
previous=0
def sea(t):
    global previous
    previous=previous*.975+slow[int(t*22050)]*.025
    return previous*(.24+.12*math.sin(t*math.pi/6))
write('harbor_air',24,sea)
print('Fonts and original sound effects ready.')
