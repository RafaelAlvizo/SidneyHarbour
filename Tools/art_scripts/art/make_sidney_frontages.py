"""Build the small street and beach props in Resources/SidneyStreet. Run with the project as cwd."""
import math
import random
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from cozylib import MB, export, hexc, reset

out = Path.cwd() / "Assets/Sidney/Resources/SidneyStreet"
out.mkdir(parents=True, exist_ok=True)
mat = "M_InteriorToy"

def box(c, size, colour, bevel=0):
    mesh.box(c, size, mat, hexc(colour), bevel=bevel)

def oval(c, radii, colour):
    mesh.sphere(c, 1, mat, hexc(colour), scale=radii)

def tube(points, radius, colour):
    mesh.tube(points, radius, mat, hexc(colour), n=7)

def finish(name):
    obj = mesh.obj(name)
    export([obj], str(out / (name + ".fbx")))

reset()
mesh = MB()
oval((0, 0, .12), (.205, .148, .091), "c53224")
oval((0, .018, .155), (.177, .126, .07), "e34b30")
for side in (-1, 1):
    for i in range(4):
        y = -.095 + i * .045
        tube([(side*.115,y,.12),(side*(.23 + .01*i), y-.035,.105),(side*(.30 + .008*i), y-.085,.024)], .014, "c03926")
    tube([(side*.138,.079,.117),(side*.245,.141,.13),(side*.278,.19,.18)],.024,"bc3021")
    oval((side*.268,.19,.184),(.063,.055,.043),"e34b2f")
    for dx,dy in [(.045,.065),(-.03,.065)]:
        tube([(side*.268,.19,.182),(side*(.268+dx),.225,.20),(side*(.269+dx*.75),.19+dy,.212)],.014,"ff865a")
    tube([(side*.079,.10,.17),(side*.079,.13,.22)],.014,"bc4630")
    oval((side*.079,.13,.224),(.017,.016,.019),"34272a")
for x,y in [(-.092,-.02),(.052,.041),(.088,-.032),(-.02,-.056)]:
    oval((x,y,.207),(.022,.014,.006),"f47c50")
finish("RedCrab")

def leaf(cx,cy,z,length,angle,colour):
    def point(x,y,h):
        return (cx + length*(x*math.cos(angle)-y*math.sin(angle)), cy + length*(x*math.sin(angle)+y*math.cos(angle)), z + h*length)
    rim=[(0,-.52),(.11,-.19),(.34,-.18),(.23,.02),(.36,.12),(.12,.17),(0,.55),(-.11,.18),(-.31,.13),(-.22,-.02),(-.33,-.16),(-.10,-.17)]
    for i,(x,y) in enumerate(rim):
        u,v=rim[(i+1)%len(rim)]
        mesh.face([point(x,y,.01),point(u,v,.018),point(0,0,.12)],mat,hexc(colour),out=(0,0,1))
rng=random.Random(81)
mesh=MB()
for i in range(85):
    a=rng.random()*math.tau;r=math.sqrt(rng.random())
    leaf(math.cos(a)*r*.92,math.sin(a)*r*.60,.018+.19*(1-r*r),rng.uniform(.13,.28),rng.random()*math.tau,rng.choice(["d37b32","bb5533","e9ad46","a95132","e5bd6c"]))
finish("LeafPile")

for opened in (False,True):
    mesh=MB()
    siding="bdc7b7" if opened else "98abb0"
    for x in (-1.75,1.75):
        box((x,-2.25,1.25),(.12,4.5,2.5),siding)
        box((x,.01,1.24),(.17,.20,2.48),"f2e8d0")
    box((0,-4.46,1.25),(3.55,.13,2.5),"9fa99b")
    for y in (-4.58,.12):
        mesh.face([(-1.95,y,2.45),(1.95,y,2.45),(0,y,3.55)],mat,hexc(siding),out=(0,1 if y>0 else -1,0))
    for side in (-1,1):
        p=(side*1.95,.22,2.46);q=(0,.22,3.6)
        panel=[p,q,(0,-4.65,3.6),(p[0],-4.65,2.46)]
        mesh.face(panel,mat,hexc("4d5960"),out=(0,0,1))
        tube([p,q],.083,"f5efda")
    box((0,.02,2.35),(3.52,.22,.23),"f3eede")
    if not opened:
        box((0,.015,1.14),(3.29,.10,2.26),"ede9df")
        for z in (.32,.78,1.24,1.68):box((0,.073,z),(3.25,.013,.023),"adb3ab")
        for x in (-1.15,-.39,.39,1.15):box((x,.081,1.94),(.64,.025,.28),"69858b",.03)
    else:
        box((0,-1.0,2.22),(3.28,2.0,.085),"d9ddd4")
    finish("OpenGarage" if opened else "ClosedGarage")

mesh=MB()
box((0,0,.46),(.54,.53,.78),"395f59",.07)
box((0,.012,.87),(.6,.57,.105),"4d7970",.035)
tube([(-.23,-.25,.78),(-.23,-.30,.83),(.23,-.30,.83),(.23,-.25,.78)],.021,"333f42")
for x in (-.235,.235):oval((x,-.20,.12),(.067,.093,.093),"343a3b")
box((0,.271,.6),(.19,.014,.12),"c6daca",.012)
finish("WheelieBin")
mesh=MB()
for x,y,z,w,d,h in [(0,0,.21,.63,.51,.42),(.07,-.02,.57,.41,.37,.30)]:
    box((x,y,z),(w,d,h),"b8895a",.017)
    box((x,y,z+h/2),(.08,d+.005,.008),"dfc999")
    box((x,y+d/2,z+.035),(.16,.006,.082),"f1e3be")
finish("Parcels")
mesh=MB()
mesh.cyl((0,0,-.08),.145,7.58,mat,hexc("987758"),n=12,r2=.101)
box((0,0,7.15),(1.46,.14,.17),"846c50",.028)
for x in (-.56,.56):
    mesh.cyl((x,0,7.34),.085,.24,mat,hexc("a4c4bc"),n=10)
    mesh.cyl((x,0,7.36),.11,.04,mat,hexc("d3e4da"),n=10)
finish("CedarCrossarm")
mesh=MB()
box((0,0,.32),(2.85,1.45,.60),"9c9b8a",.10)
box((0,0,.64),(2.98,1.54,.13),"dad4be",.055)
box((0,0,.70),(2.67,1.23,.055),"624d41")
for x in (-.93,-.31,.42,.92):
    oval((x,0,.89),(.43,.47,.28),"648467")
    for y in (-.22,.16):oval((x+.16,y,1.07),(.13,.14,.11),rng.choice(["e99c83","dfc873","b99bba"]))
finish("Planter")

# Small ornamental plum with a mulched tree well, as on the Amherst Avenue front lawns.
mesh = MB()
mesh.cyl((0, 0, .035), .86, .07, mat, hexc("766756"), n=18)
mesh.cyl((0, 0, .075), .75, .03, mat, hexc("504638"), n=18)
tube([(0, 0, .08), (.09, -.04, 1.1), (.04, .04, 2.35)], .115, "63544a")
for i in range(8):
    angle = i * math.tau / 8 + .16
    reach = .74 if i % 2 else .91
    x, y = math.cos(angle) * reach, math.sin(angle) * reach
    height = 2.22 + (i % 3) * .20
    tube([(.07, 0, 1.45), (x*.5, y*.5, height-.25), (x, y, height+.25)], .067, "63544a")
    mesh.sphere((x, y, height+.43), 1, mat, hexc(["795461","845663","6d505d","855d64"][i%4]),
                scale=(.84,.79,.80), jitter=.10, rng=rng)
mesh.sphere((.05, .06, 3.32), 1, mat, hexc("8e6771"), scale=(1.06,.99,.77), jitter=.11, rng=rng)
finish("OrnamentalPlum")

# Wider, street-facing Sidney ranch and Craftsman homes. The front steps stay on the lot's gate axis.
for name,upper,paint,roof in [
    ("AmherstRanch", False, "c5cec0", "525c61"), ("FifthCraftsman", True, "a2b5be", "485763"),
    ("CedarRanch", False, "bb805e", "624e46"), ("SalalRanch", False, "799b78", "48564e"),
    ("ButtercupRanch", False, "deba76", "665952"), ("HarbourCraftsman", True, "668fa4", "414e62"),
    ("RoseCraftsman", True, "bd837d", "584b53"), ("SpruceCraftsman", True, "57918a", "455551"),
]:
    mesh=MB()
    trim="f5eee0"; glass="718d98"; warm="d6b783"
    def gable(x,y,w,d,eave,rise):
        a=x-w/2;b=x+w/2
        for yy in (y,y-d):
            mesh.face([(a,yy,eave),(b,yy,eave),(x,yy,eave+rise)],mat,hexc(paint),out=(0,1 if yy==y else -1,0))
        for side in (-1,1):
            ex=x+side*(w/2+.20)
            mesh.face([(ex,y+.22,eave),(x,y+.22,eave+rise+.1),(x,y-d-.2,eave+rise+.1),(ex,y-d-.2,eave)],mat,hexc(roof),out=(0,0,1))
            tube([(ex,y+.22,eave),(x,y+.22,eave+rise+.10)],.077,trim)
    def window(x,y,z,w,h):
        box((x,y,z),(w+.16,.08,h+.16),trim)
        box((x,y+.055,z),(w,.05,h),glass)
        box((x,y+.089,z),(w,.028,.056),trim)
        box((x,y+.088,z),(.052,.028,h),trim)
        box((x,y+.065,z-h/2-.075),(w+.28,.23,.09),trim,.02)
    wallH=3.15 if not upper else 3.8
    box((-2,-3.82,wallH/2),(7.4,7.64,wallH),paint)
    for i in range(1,int(wallH/.22)):
        box((-2,.014,i*.22),(7.35,.033,.022),"b1bdb8" if not upper else "879fa7")
    gable(-2,.13,7.6,7.92,wallH-.02,1.5 if not upper else 2.12)
    window(-3.73,.04,1.55,2.65,1.30)
    if upper:
        window(-2,.18,4.42,1.32,.80)
    else:
        for z,w in [(3.35,1.1),(3.47,.82),(3.59,.60),(3.71,.35)]:
            box((-2,.16,z),(w,.10,.054),trim)
    # Wrap the exposed side wall in the same trim and add windows along the lane.
    for y in (-2.05,-5.38):
        box((-5.73,y,1.58),(.09,1.48,1.34),trim)
        box((-5.79,y,1.58),(.046,1.30,1.15),glass)
        box((-5.818,y,1.58),(.035,.058,1.15),trim)
    for x in (-5.69,1.67):
        box((x,.024,wallH/2),(.12,.10,wallH),trim)
    # Low evergreen foundation bed, river stones and a few flowers beneath the picture window.
    oval((-3.68,.72,.13),(1.77,.69,.16),"6f6758")
    for i in range(10):
        a=i*math.pi/9
        oval((-3.68+1.64*math.cos(a),.65+.64*math.sin(a),.17),(.20,.14,.105),["bdb7a0","aaa397","cbc8b6"][i%3])
    for x,h in [(-4.72,.47),(-3.85,.34),(-2.78,.43)]:
        oval((x,.59,.23+h/2),(.47,.39,h),["748668","5d775f","77875e"][int(abs(x))%3])
    for i in range(7):
        x=-4.58+i*.30
        oval((x,1.01,.33+.04*(i%2)),(.085,.070,.074),["e8bf92","c48a90","dbb8bc"][i%3])
    box((-.80,.13,1.82),(.18,.17,.31),"637675",.02)
    box((-.80,.23,1.82),(.12,.07,.22),"f1cc91",.01)
    box((0,.08,1.12),(1.06,.12,2.24),trim)
    box((0,.154,1.09),(.86,.045,2.07),"577977" if not upper else "66767d")
    box((0,.19,1.5),(.58,.029,.72),glass,.035)
    oval((.31,.226,1.05),(.041,.035,.041),warm)
    for x in (-1.03,1.03):box((x,1.30,1.36),(.14,.16,2.52),trim,.018)
    gable(0,1.56,2.65,1.63,2.53,.80)
    for z,d,h in [(1.26,1.72,.20),(2.14,.43,.13),(2.53,.37,.07)]:
        box((0,z,h/2),(2.35,d,h),"b4b4a9",.03)
    # The separate garage shell has a real opening; the driveway and the car use this frame as well.
    finish(name)

# Porch chores and summer suppers. All coordinates are metres, with feet on z=0.
mesh=MB()
for x in (-.34,.34):
    for y in (-.22,.22): tube([(x,y,.025),(x*.85,y*.8,.74)],.037,"464e4e")
box((0,0,.74),(.9,.63,.13),"566264",.035)
box((0,-.29,.95),(.92,.095,.46),"40665f",.06)
box((0,-.225,1.08),(.35,.055,.055),"d1c3a4",.02)
for x in (-.53,.52):box((x,0,.76),(.18,.53,.055),"be996d",.025)
for i in range(11):box((-.4+i*.08,0,.83),(.02,.54,.023),"8b9390")
for i in range(3):oval((-.23+i*.22,.03*(i%2),.86),(.085,.074,.035),"ad704b")
box((.50,0,.80),(.022,.28,.022),"c7c7b6")
finish("GardenGrill")
mesh=MB()
mesh.cyl((0,0,.015),.16,.30,mat,hexc("679a9c"),n=12,r2=.21)
mesh.cyl((0,0,.303),.212,.023,mat,hexc("b9c7ba"),n=12)
mesh.cyl((0,0,.328),.185,.010,mat,hexc("587d80"),n=12)
tube([(-.17,0,.28),(-.15,0,.51),(.13,0,.55),(.17,0,.28)],.015,"c8c5ac")
tube([(.31,.01,.08),(.10,.04,1.32)],.022,"c39d71")
box((.31,.01,.105),(.32,.11,.17),"c3ab70",.024)
box((.30,.01,.18),(.31,.12,.058),"789598",.012)
finish("PorchBroom")
mesh=MB()
for x,z,r in [(-.14,.42,.19),(.16,.37,.22)]:
    mesh.cyl((x,0,0),r*.73,z,mat,hexc("b87e5d"),n=12,r2=r)
    for dx,dy,dz in [(0,0,.12),(.10,.02,.09),(-.07,.045,.07),(.03,-.08,.06)]:
        oval((x+dx,dy,z+dz),(.13,.11,.16),"739474")
finish("HerbPots")

# Seated and curled yard pets. Faces, paws, ears and a few whisker marks read at street-camera height.
for name,cat,sitting,fur in [("PorchTabby",True,True,"b4855f"),("SleepingTuxedo",True,False,"515962"),
                             ("GardenSpaniel",False,True,"b07850"),("RestingRetriever",False,False,"ccaa76")]:
    mesh=MB()
    pale="ecdbc4"; ink="433a38"
    if cat:
        head=.49 if sitting else .28; front=.16 if sitting else .21
        oval((0,-.06,.27 if sitting else .15),(.19,.27,.29 if sitting else .14),fur)
        oval((0,front,head),(.186,.15,.16),fur)
        for side in (-1,1):
            x=side*.105
            tip=(side*.153,front-.002,head+.23)
            a=(x-.065,front+.07,head+.085);b=(x+.065,front+.07,head+.085);c=(x,front-.058,head+.065)
            for face,col in [([a,b,tip],"ca9991"),([b,c,tip],fur),([c,a,tip],fur)]:mesh.face(face,mat,hexc(col))
            oval((side*.074,front+.125,head+.022),(.023,.015,.010 if not sitting else .026),ink)
            oval((side*.044,front+.136,head-.046),(.052,.037,.036),pale)
            oval((side*.105,.125,.055),(.078,.13,.054),pale)
            for j in range(2):tube([(side*.07,front+.15,head-.045-j*.02),(side*.19,front+.16,head-.03-j*.023)],.005,"bfae9e")
        oval((0,front+.171,head-.031),(.021,.014,.016),"ae7972")
        tube([(-.11,-.23,.13),(-.24,-.30,.095),(-.28,-.12,.075),(-.25,.09,.084),(-.17,.18,.097)],.052,fur)
    else:
        head=.63 if sitting else .36; front=.24 if sitting else .32
        oval((0,-.11,.32 if sitting else .20),(.235,.38,.32 if sitting else .18),fur)
        oval((0,front,head),(.231,.204,.206),fur)
        for side in (-1,1):
            oval((side*.21,front-.022,head-.055),(.068,.123,.172),"875d43")
            oval((side*.085,front+.172,head+.022),(.027,.023,.026 if sitting else .012),ink)
            if sitting: oval((side*.14,.075,.21),(.078,.081,.194),fur)
            oval((side*.14,.19 if sitting else .32,.062),(.10,.153,.063),pale)
        oval((0,front+.16,head-.069),(.138,.147,.084),pale)
        oval((0,front+.284,head-.036),(.059,.033,.039),ink)
        tube([(-.12,-.36,.19),(-.28,-.45,.16),(-.37,-.36,.12),(-.40,-.18,.14)],.074,fur)
        mesh.cyl((0,front-.025,head-.165),.175,.057,mat,hexc("528b83"),n=14)
    finish(name)
for name,breast,back in [("GardenRobin","c98055","77746d"),("GardenSparrow","c4af88","897860")]:
    mesh=MB()
    oval((0,0,.14),(.084,.137,.091),back);oval((0,.074,.16),(.078,.067,.081),breast)
    oval((0,.101,.236),(.070,.072,.070),back)
    mesh.face([(-.023,.156,.245),(.023,.156,.245),(0,.203,.234)],mat,hexc("c6a565"))
    for x in (-.051,.051):
        oval((x,.141,.251),(.012,.011,.013),"373837")
        tube([(x*.6,0,.09),(x*.7,.008,.021),(x*.7,.05,.017)],.008,"806e59")
    tube([(0,-.081,.16),(0,-.224,.181)],.028,back)
    finish(name)
mesh=MB()
mesh.face([(0,.062,0),(.075,.042,.022),(.178,-.102,.005),(.066,-.083,-.014),(0,-.048,-.009)],mat,hexc("756c60"),out=(0,0,1))
mesh.face([(0,-.048,-.009),(.066,-.083,-.014),(.178,-.102,.005),(.075,.042,.022),(0,.062,0)],mat,hexc("a3947d"),out=(0,0,-1))
finish("GardenBirdWing")
