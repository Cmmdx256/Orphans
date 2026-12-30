"""Orphans runner. Blender 5.2 background build, with the MPFB asset folder after --."""
from pathlib import Path
import sys, struct, hashlib, bpy, bmesh
from math import sin, cos, pi, sqrt
from mathutils import Vector
out=Path(__file__).resolve().parents[1]/"Models"
src=Path(sys.argv[sys.argv.index('--')+1])
male='--male' in sys.argv
model='TravellerMale' if male else 'Traveller'
for file,digest in {
    'caucasian-male-young.target.gz':'ffe69537e53148edff2776204ba48cf3bf1f3cbc72966592c8a562ab80b07333',
    'base.obj':'8e761e6624b8f54536409135d1636da63b32486a90d4897f84e121d144f6fb4c',
    'caucasian-female-young.target.gz':'e9d6212373ac5f1e2c596fa145e363385f4d169c3c6c88ede3bab93b681af041',
    'weights.game_engine.json':'9f4a773e74ce5ba08415b4f30070338e9f75bae5971b5075b10cd6b9caa58473'
}.items():
    assert hashlib.sha256((src/file).read_bytes()).hexdigest()==digest, file
bpy.ops.wm.read_factory_settings(use_empty=True)
import json, gzip, math, numpy as np
from pathlib import Path
verts=[]; groups={}
for row in (src/'base.obj').read_text().splitlines():
    if row.startswith("v "): verts.append([float(x) for x in row.split()[1:]])
    if row.startswith("g "): faces=groups.setdefault(row.split()[1],[])
    if row.startswith("f "): faces.append([int(x.split('/')[0])-1 for x in row.split()[1:]])
v=np.array(verts)
for filename in [('caucasian-male' if male else 'caucasian-female')+'-young.target.gz']:
    data=np.loadtxt(gzip.open(src/filename))
    v[data[:,0].astype(int)] += data[:,1:]
def points(key):return v[np.unique(np.array(groups[key]))]
v[:,1]-=points("body")[:,1].min()
v*=1.79/points("body")[:,1].max()
v[:,2]-=points('joint-pelvis')[:,2].mean()
w=json.loads((src/'weights.game_engine.json').read_text())["weights"]

# The pose channels of the game, in the order of Bones in Rig.cs. Side 0 is the left
# side of the figure in the game, side 1 the right one.
HIPS,HEAD,THIGH,UPPER,SHIN,FORE,CHEST,FOOT,TOE,HAND,FINGER,JOINTS=0,1,2,4,6,8,10,11,13,15,17,47
FINGERS=['thumb','index','middle','ring','pinky']
weights=np.zeros((len(v),JOINTS))
for name,ww in w.items():
    side=int(name.endswith('_l'))
    joint=HIPS
    if name=='head': joint=HEAD
    if name.startswith('thigh'):joint=THIGH+side
    if name.startswith('calf'):joint=SHIN+side
    if name.startswith('foot'):joint=FOOT+side
    if name.startswith('ball'):joint=TOE+side
    if name.startswith('upperarm'):joint=UPPER+side
    if name.startswith('lowerarm'):joint=FORE+side
    if name.startswith('hand'):joint=HAND+side
    if name.startswith(tuple(FINGERS)):
        finger,segment=name.split('_')[:2]
        joint=FINGER+side*15+FINGERS.index(finger)*3+int(segment)-1
    for i,x in ww:weights[i,joint]+=x
# Everything from the elbow to the finger tips, and everything from the knee to the toes.
LOWER_ARM=[[FORE+s,HAND+s,*range(FINGER+s*15,FINGER+s*15+15)] for s in (0,1)]
LOWER_LEG=[[SHIN+s,FOOT+s,TOE+s] for s in (0,1)]
ARMS=[UPPER,UPPER+1,*LOWER_ARM[0],*LOWER_ARM[1]]
def align(a,b):
    return np.array(Vector(a).rotation_difference(Vector(b)).to_matrix())
def smooth(t):
    t=np.clip(t,0,1)
    return t*t*(3-2*t)
base=v.copy()
hands=[]
for side,s in enumerate([-1,1]):
    prefix='joint-'+('l' if side else 'r')+'-'
    sh,el,wr=[points(prefix+k).mean(0) for k in ['shoulder','elbow','hand']]
    shoulder=np.array([s*(.198 if male else .174),1.425,0])
    elbow=np.array([s*(.245 if male else .215),1.154,-.022])
    arm=align(el-sh,elbow-shoulder)
    fore=align(wr-el,[s*.016,-.25,.047])
    u=weights[:,UPPER+side,None]
    f=weights[:,LOWER_ARM[side]].sum(1,keepdims=True)
    v+=u*((base-sh)@arm.T+shoulder-base)+f*((base-el)@fore.T+elbow-base)
    # The wrist and the three joints of every finger, turned with the forearm.
    # The joint markers are weighted too, so they are read where they were before the turn.
    turned=lambda key:(base[np.unique(np.array(groups[prefix+key]))].mean(0)-el)@fore.T+elbow
    hands.append((turned('hand'),[[turned('finger-%d-%d'%(f+1,k+1)) for k in range(3)] for f in range(5)]))
    leg=weights[:,THIGH+side]+weights[:,LOWER_LEG[side]].sum(1)
    v[:,0]-=leg*s*(.066 if male else .051)*np.clip((.915-v[:,1])/.84,0,1)
# Material slots on a painted atlas. UV splits share the original smooth normals.
skin,hair,denim,sleeve,shirt,shoe,white,trim,lip,iris,pupil,buckle,thread,back,stitch,lash=range(16)
palette=['ce9979','251b19','686665','393f44','d8b564','84776a','d4cdb9','352c29',
         '9c564d','493626','170f10','aa9366','ada79a','d3ad56','877d69','392527']
pts=[]; ws=[]; polys=[]; colors=[]
def vertex(p,wt):
    pts.append(tuple(p))
    ws.append(np.eye(JOINTS)[wt] if isinstance(wt,(int,np.integer)) else wt)
    return len(pts)-1
def face(ids,c):
    polys.append(tuple(ids));colors.append(c)
def surface(rows,c,j,closed=True,caps=True):
    rings=[]
    for r,row in enumerate(rows):
        ring=[]
        for i,p in enumerate(row):
            ring.append(vertex(p,j(p) if callable(j) else j))
        if rings:
            a=rings[-1]
            for i in range(len(row) if closed else len(row)-1):
                k=(i+1)%len(row)
                face((a[i],a[k],ring[k],ring[i]),c)
        rings.append(ring)
    if caps:
        face(rings[0][::-1],c);face(rings[-1],c)
def oval(x,z,rows,c,j,n=24):
    surface([[(x+w*sin(a),y,z+d*cos(a)+(delta[0] if delta else 0)) for a in np.arange(n)*2*pi/n]
             for y,w,d,*delta in rows],c,j)
def ball(x,y,z,a,b,d,c,j,n=16):
    oval(x,z,[(y+b*sin(t),a*cos(t),d*cos(t)) for t in np.linspace(-1.54,1.54,11)],c,j,n)
def strand(path,c,j,n=7,flat=1):
    rows=[]
    for k,(*p,r) in enumerate(path):
        axis=Vector(path[min(k+1,len(path)-1)][:3])-Vector(path[max(k-1,0)][:3])
        axis.normalize()
        right=axis.cross(Vector((0,0,1)))
        if right.length<.01:right=axis.orthogonal()
        right.normalize()
        up=axis.cross(right)
        rows.append([tuple(Vector(p)+r*(right*cos(a)+flat*up*sin(a))) for a in np.arange(n)*2*pi/n])
    surface(rows,c,j)

# Visible skin only. The body under the clothes is omitted from both exports.
def region(idx):
    x,y,z=base[idx].mean(axis=0)
    a=weights[np.ix_(idx,ARMS)].sum(1).mean()
    if y>1.474 and abs(x)<(.085 if y<1.536 else .122): return 'face'
    if a>.5 and y<1.351: return 'arm'
    if .125<y<.446:return 'leg'
    return ''
ids={}
for f in groups['body']:
    reg=region(f)
    if not reg: continue
    x,y,z=v[f].mean(axis=0)
    mat=skin
    if reg=='face':
        if male and y>1.603 and (y>1.718 or (z<.099 and abs(x)<.081)):
            mat=thread
        if not male and (y>1.743 or (y>1.61 and z<.005)):mat=hair
    if reg=='face' and z>.116 and (x/.026)**2+((y-1.606)/.010)**2<1:mat=lip
    if not male and reg=='face' and .112<z and ((abs(x)-.032)/.016)**2+((y-1.671)/.006)**2<1:mat=lash
    for i in f:
        if i not in ids:
            p=v[i].copy()
            if reg=='face':
                # Tuck the cut edge of the neck inside the knitted collar.
                p[2]-=(.055 if male else .028)*smooth((p[1]-1.475)/.094)
                width=.054+.004*smooth((1.539-p[1])/.034)
                r=max(1,math.hypot(p[0]/width,(p[2]+.007)/(width+.008)))
                scale=1/r+(1-1/r)*smooth((p[1]-1.54)/.029)
                p[0]*=scale
                p[2]=-.007+(p[2]+.007)*scale
                weights[i]=np.eye(JOINTS)[HEAD]*smooth((p[1]-1.49)/.069)+np.eye(JOINTS)[HIPS]*(1-smooth((p[1]-1.49)/.069))
            if reg=='leg':
                radius=.62+.38*smooth((p[1]-.188)/.06)
                p[0]=math.copysign(.135,p[0])*(1-radius)+p[0]*radius
                p[2]=.005*(1-radius)+p[2]*radius
            ids[i]=vertex(p,weights[i])
    face([ids[i] for i in f],mat)
# Extend the lower rim of the skin under the collar even when the head tilts.
from collections import Counter
rim=Counter(tuple(sorted((a,b))) for f in polys for a,b in zip(f,f[1:]+f[:1]))
for (a,b),count in rim.items():
    if count!=1:continue
    for k in (a,b):
        x,h,z=pts[k]
        if 1.45<h<1.54 and abs(x)<.084:
            pts[k]=(x,1.458,z)
            ws[k]=np.eye(JOINTS)[HIPS]
skull=[f for f in polys if min(pts[k][1] for k in f)>1.60]
# Relax cloth over the torso and seat, with raised seams at cuffs and waist.
cloth=np.unique(groups['helper-tights'])
garment=v.copy()
for i in cloth:
    x,h,z=v[i]
    a=weights[i,ARMS].sum()
    if a>.65:
        dx=math.copysign(.222 if male else .195,x)
        garment[i,0]+=(x-dx)*.12
        garment[i,2]+=(z+.01)*.12
    elif h<1.034:
        dx=math.copysign(.108,x)*smooth((.91-h)/.2)
        garment[i,0]+=(x-dx)*.064
        garment[i,2]+=(z-.014)*.08
        garment[i,2]+=.0028*sin(100*h+x*17)*sin(31*h)
    else:
        dr=.035+.10*math.exp(-((h-1.137)/.116)**2)
        garment[i,0]+=x*dr
        garment[i,2]+=(z-.02)*dr+.003*sin(h*105+x*23)*smooth((1.27-h)/.18)
ids={}
cloth_start=len(polys)
for f in groups['helper-tights']:
    x,h,z=garment[f].mean(0)
    a=weights[np.ix_(f,ARMS)].sum()/len(f)
    if h<.394 or (a>.6 and h<1.294) or h>(1.515 if male else 1.49):continue
    if h<1.032: c=denim
    elif a>.45 or (h>1.31 and abs(x)>(.187 if male else .164)-.8*max(0,h-1.34)): c=sleeve
    else:c=shirt if z>0 else back
    for i in f:
        if i not in ids:ids[i]=vertex(garment[i],weights[i])
    face([ids[i] for i in f],c)

# Smooth raglan panel edges and turn the cut ends under the cuffs.
boundaries={}
for poly,mat in zip(polys,colors):
    for k in poly: boundaries.setdefault(k,set()).add(mat)
for k in ids.values():
    x,y,z=pts[k]
    m=boundaries[k]
    if male and y>1.45:
        y=min(y+.018*smooth((y-1.45)/.057),1.51)-.016*smooth((abs(x)-.098)/.125)*smooth((y-1.45)/.036)
    if (shirt in m or back in m) and sleeve in m:
        x=math.copysign((.184 if male else .161)-.82*max(0,y-1.34),x)
    if .96<y<1.102 and abs(x)<.21:
        a=.17+.4*abs(y-1.03)
        b=.128+.28*abs(y-1.03)
        r=max(1,sqrt((x/a)**2+((z-.013)/b)**2))
        x/=r;z=.013+(z-.013)/r
        if denim in m and (shirt in m or back in m): y=1.033
    if y<.43:
        y=max(y,.395)
        mid=math.copysign(.133,x)
        x=mid+(x-mid)*.90;z=.006+(z-.006)*.91
    pts[k]=x,y,z

# Close the neckline without forcing the shoulder vertices onto the neck.
edges=Counter(tuple(sorted((a,b))) for f in polys[cloth_start:] for a,b in zip(f,f[1:]+f[:1]))
neck={}
for (a,b),count in edges.items():
    if count!=1 or min(pts[a][1],pts[b][1])<1.396:continue
    for k in (a,b):
        if k in neck:continue
        x,y,z=pts[k]
        theta=math.atan2(x,z-.005)
        neck[k]=vertex((.064*sin(theta),1.507 if male else 1.484,.005+.066*cos(theta)),0)
    face((a,b,neck[b],neck[a]),sleeve)
# Stitched collar, belt webbing, brass buckle and keepers.
if male:
    oval(0,.007,[(1.471,.129,.095),(1.499,.109,.094),(1.519,.083,.084),(1.522,.073,.074)],sleeve,0)
else:oval(0,0,[(1.465,.097,.098),(1.487,.083,.085),(1.495,.066,.073)],sleeve,0)
oval(0,.013,[(1.004,.185,.14),(1.014,.185,.139),(1.052,.178,.136),(1.057,.172,.132)],trim,0,48)
for h in [1.014,1.047]:oval(0,.013,[(h,.185,.141),(h+.002,.185,.141)],stitch,0,48)
oval(0,.155,[(1.009,.033,.009),(1.051,.033,.009)],buckle,0,8)
oval(0,.163,[(1.015,.025,.005),(1.045,.025,.005)],trim,0,8)
for s in [-1,1]:
    for a in [.55,1.41,2.45]:
        oval(s*.183*sin(a),.013+.14*cos(a),[(1.0,.009,.009),(1.059,.009,.009)],denim,0,8)
    # Socks, low canvas sneakers, four eyelet pairs, toe guard and piping.
    side=int(s>0)
    def j(p,side=side):
        x,y,z=p
        shin=smooth((y-.078)/.062)
        toe=smooth((z-.108)/.045)*(1-smooth((y-.07)/.04))
        w=np.zeros(JOINTS)
        w[SHIN+side]=shin;w[FOOT+side]=(1-shin)*(1-toe);w[TOE+side]=(1-shin)*toe
        return w
    x=s*.135
    oval(x,.005,[(.054,.047,.054),(.101,.044,.048),(.161,.039,.045),(.199,.045,.05),(.207,.044,.049)],white,j)
    for h in [.185,.195]:oval(x,.005,[(h,.045,.051),(h+.003,.045,.051)],stitch,j)
    oval(x,.065,[(.0,.049,.128),(.009,.053,.134),(.025,.054,.135),(.032,.052,.132)],white,j)
    oval(x,.065,[(.012,.054,.135),(.016,.054,.135)],trim,j)
    oval(x,.06,[(.027,.051,.132),(.048,.053,.131),(.065,.051,.117,-.01),(.078,.048,.083,-.026),
        (.11,.046,.061,-.047),(.127,.044,.055,-.054)],shoe,j)
    oval(x,.007,[(.108,.047,.063),(.121,.046,.059),(.13,.044,.055)],trim,j)
    ball(x,.044,.153,.046,.022,.041,white,j)
    for k in range(5):
        h=.073+k*.009
        d=.13-.012*k
        strand([(x-.028,h-.004,d,.0025),(x,h+.007,d+.003,.0025),(x+.028,h+.006,d-.006,.0025)],white,j)
    tx=s*.133
    oval(tx,.006,[(.373,.066,.078),(.38,.068,.08),(.416,.07,.082),(.426,.068,.079)],denim,SHIN+side)
    oval(tx,.006,[(.38,.069,.081),(.384,.069,.081)],stitch,SHIN+side)
    scale=1.03 if male else 1
    oval(s*(.223 if male else .196),-.01,[(y,a*scale,b*scale) for y,a,b in
        [(1.277,.052,.055),(1.281,.055,.058),(1.3,.055,.058),(1.313,.053,.058)]],sleeve,4+int(s>0))
# Natural eyes under the lids, brow hairs and catch lights.
for s in [-1,1]:
    start=len(pts)
    x=s*.0322
    ball(x,1.6708,.0701,.0164,.0164,.0164,white,1,24)
    ball(x,1.6707,.0851,.006,.006,.0017,iris,1,20)
    ball(x,1.6707,.0865,.0031,.0031,.0006,pupil,1)
    ball(x-.0017,1.6724,.0871,.0009,.0009,.00035,white,1,9)
    strand([(s*.012,1.688,.099,.001),(s*.022,1.691,.098,.0032),(s*.037,1.694,.094,.003),
        (s*.049,1.693,.087,.002),(s*.058,1.689,.079,.0004)],lash,1,8,.45)

    if male:
        for i in range(start,len(pts)):
            x,y,z=pts[i]
            pts[i]=x-s*.002,y+.008,z+.001
# Off-centre part and layered shoulder-length hair following the skull.
def hairpoint(a,t,extra=0):
    fringe=smooth((cos(a)-.44)/.50)
    end=1.394+.337*fringe+.022*sin(4*a)+.012*sin(9*a+.4)+.012*sin(a*21)

    h=1.813-(1.813-end)*t
    radius=sqrt(max(.001,1-max(0,(h-1.666)/.147)**2))*(1+.03*cos(7*a)*t)
    z=((.137 if male else .148) if cos(a)<0 else .112)*radius*cos(a)
    width=(.101 if male else .108)*radius
    sweep=0 if male else smooth((1.676-h)/.23)
    z-=.042*sweep
    width+=.019*sweep
    if male:
        width*=1-.18*smooth((1.707-h)/.093)
        z+=.023*smooth((1.688-h)/.090)
    if cos(a)>.52:z-=.012*(1-fringe)
    return ((width+extra)*sin(a)-.014*(1-t)**3,h,z+extra*cos(a)+.015)
rng=np.random.default_rng(135)
if male:
    # Project each lock onto the sculpt. Anchor both ends in the taper.
    from mathutils.bvhtree import BVHTree
    scalp=BVHTree.FromPolygons(pts,skull)
    centre=Vector((0,1.683,0))
    def comb(u,t,lift=0):
        radius=sqrt(max(0,1-u*u))
        a=(1.03-2.36*t)*radius
        d=Vector((.77*u,.265*u*u+radius*cos(a),radius*sin(a))).normalized()
        hit=scalp.ray_cast(centre,d)[0]
        assert hit is not None
        volume=sin(pi*t)**.66*(1-u*u)**.55
        length=.023+.013*cos(3.6*t)+.002*cos(27*u)
        hit+=d*(volume*length-.0025+lift)
        hit.x+=.018*volume*(1-.6*t)
        return hit
    # Soft volume under the swept strands
    grid=[[vertex(comb(u,t),1) for u in np.linspace(-.995,.995,49)] for t in np.linspace(0,1,33)]
    for a,b in zip(grid,grid[1:]):
        for k in range(len(a)-1):face((a[k],a[k+1],b[k+1],b[k]),hair)
    for i in range(35):
        u=-.959+1.918*i/34
        path=[]
        for t in np.linspace(0,1,23):
            vol=sin(pi*t)**.67
            offset=.205*sin(pi*t*1.28)*(1-u*u)
            p=comb(u+offset,t,.0016*vol*sin(i*13.7)-.001)
            path.append((*p,.0003+(.0051+.001*cos(5*i))*vol*(1-.85*abs(u)**8)))
        strand(path,hair if i%6 else lash,1,7,.77)
else:
    surface([[hairpoint(a,t) for a in np.arange(72)*2*pi/72] for t in np.linspace(.001,1,23)],hair,1,True,False)
    for k in range(63):
        a=2*pi*(k+rng.uniform(-.32,.32))/63
        width=rng.uniform(.002,.006)
        path=[]
        wave=rng.uniform(-.09,.09)
        for i in range(11):
            t=.04+.096*i
            x,h,z=hairpoint(a+wave*sin(pi*t),t,.0006)
            path.append((x,h-(.012 if male else .025)*t**8,z,width*(.12+.88*sin(t*pi)**.48)))
        strand(path,hair if k%4 else lash,1,5,.48)
    for s in [-1,1]:
        for k in range(5):
            d=k*.003
            strand([(s*.056,1.746,.088,.012),(s*(.084+d),1.681,.068,.014),
               (s*(.086+d),1.58,.059,.012),(s*(.087+d),1.513,.077,.011),
               (s*(.098-d),1.411+.015*k,.127,.005),(s*.115,1.364+.016*k,.131,.0006)],hair,1,7,.54)
def chest_print(x,y):
    """Ink coverage of the CMMDX256 lettering and the keyhole house below it."""
    b=y-.60+.48*x*x
    def line(points,closed=False):
        best=np.full(x.shape,9.)
        for (px,py),(qx,qy) in zip(points,points[1:]+points[:1] if closed else points[1:]):
            dx,dy=qx-px,qy-py
            t=np.clip(((x-px)*dx+(b-py)*dy)/(dx*dx+dy*dy),0,1)
            best=np.minimum(best,np.hypot(x-px-t*dx,b-py-t*dy))
        return best
    def area(points):
        # Negative inside, positive outside.
        inside=np.zeros(x.shape,dtype=bool)
        for (px,py),(qx,qy) in zip(points,points[1:]+points[:1]):
            if py==qy:continue
            inside^=((py>b)!=(qy>b))&(x<px+(b-py)*(qx-px)/(qy-py))
        return line(points,True)*np.where(inside,-1,1)
    def fill(distance):return np.clip(.5-distance*len(x),0,1)
    glyphs={'C':[[(1,.78),(.76,1),(.24,1),(0,.78),(0,.22),(.24,0),(.76,0),(1,.22)]],
        'M':[[(0,0),(0,1),(.5,.38),(1,1),(1,0)]],
        'D':[[(0,0),(0,1),(.66,1),(1,.74),(1,.26),(.66,0),(0,0)]],
        'X':[[(0,0),(1,1)],[(0,1),(1,0)]],
        '2':[[(0,.78),(.24,1),(.76,1),(1,.78),(1,.62),(0,.02),(0,0),(1,0)]],
        '5':[[(1,1),(0,1),(0,.57),(.72,.57),(1,.38),(1,.2),(.76,0),(.24,0),(0,.18)]],
        '6':[[(1,.82),(.76,1),(.24,1),(0,.78),(0,.22),(.24,0),(.76,0),(1,.2),(1,.36),(.76,.56),(0,.56)]]}
    text='CMMDX256'
    widths=[.052 if c=='M' else .040 for c in text]
    left=-(sum(widths)+.0235*(len(text)-1))/2
    ink=np.maximum(fill(abs(b+.040)-.0032),fill(abs(b-.108)-.0032))*(abs(x)<.27)
    for c,width in zip(text,widths):
        for stroke in glyphs[c]:
            ink=np.maximum(ink,fill(line([(left+u*width,-.012+v*.092) for u,v in stroke])-.0082))
        left+=width+.0235
    # A crooked house in a ring, with a keyhole for a door.
    centre=-.182
    ring=np.hypot(x,b-centre)
    ink=np.maximum(ink,fill(abs(ring-.114)-.0048))
    shape=[(-.058,-.062),(-.064,.012),(-.078,.010),(-.034,.060),(-.031,.050),(-.004,.092),(.021,.058),
        (.024,.086),(.043,.084),(.040,.034),(.074,-.004),(.061,-.004),(.064,-.062)]
    house=fill(area([(u,centre+v) for u,v in shape]))
    door=np.minimum(np.hypot(x-.002,b-centre+.022)-.0135,
        area([(-.0045,centre-.026),(.0085,centre-.026),(.0165,centre-.0575),(-.0125,centre-.0575)]))
    attic=np.hypot(x+.002,b-centre-.046)-.0095
    panes=[area([(u-.0095,centre-.016),(u-.0095,centre+.010),(u+.0095,centre+.010),(u+.0095,centre-.016)]) for u in (-.038,.040)]
    for hole in [door,attic,*panes]:house*=1-fill(hole)
    ground=fill(line([(-.092,centre-.066),(.092,centre-.066)])-.0036)
    return np.maximum(ink,np.maximum(house,ground))
# Generate fabric, skin and hair swatches in sRGB. The athletic print follows
# the cloth UVs, so it flexes along with the shirt.
N=256
Y,X=np.mgrid[0:N,0:N]/N
tex=np.zeros((4*N,4*N,4),dtype=np.uint8);tex[:,:,3]=255
def spot(x,y,a,b):return np.exp(-((X-x)/a)**2-((Y-y)/b)**2)
for i,c in enumerate(palette):
    col=np.array([int(c[k:k+2],16) for k in [0,2,4]])
    grain=rng.normal(0,1,size=X.shape)
    f=.98+.035*grain
    if i in [shirt,back,sleeve,denim,shoe,white]:
        f+=.04*sin(1)*np.sin(532*(X+Y))+.018*np.cos(731*Y)
        f+=.048*np.sin(77*Y+5*np.sin(X*7))*np.cos(19*X)
        f-=.19*spot(.5,.97,.55,.1)+.1*spot(.5,.02,.55,.1)
    if i==denim:
        f+=.067*grain+.13*np.sin(11*X)**2
        f-=.14*(np.sin(104*Y+2*np.sin(9*X))**6)*np.cos(8*X)**2
    if i==hair:
        f=.83+.22*np.cos(183*X+np.sin(10*Y))+.13*np.sin(390*X)+.12*grain
    if i==skin:
        f=1+.018*grain
        for x in [.366,.634]:f-=.23*spot(x,.52,.089,.039)+.12*spot(x,.545,.095,.052)
        f-=.24*spot(.5,.163,.35,.057)+.23*spot(.5,.396,.069,.015)
        f-=.31*spot(.5,.309,.104,.018)
    pix=f[:,:,None]*col
    if i==thread and male:
        # Soft gradient from temple stubble into dense roots.
        amount=np.clip(smooth((Y-.16)/.52)+grain*.06,0,1)[:,:,None]
        pix=np.array([206,153,121])*(1-amount)+np.array([36,25,22])*amount
    if i==skin and male:
        beard=smooth((.30+.13*np.abs(X-.5)-Y)/.1)*smooth((Y-.19)/.05)*smooth((.32-np.abs(X-.5))/.11)
        pix*=1-(beard*(.33+.09*grain))[:,:,None]
    if i==skin:
        for x in [.31,.69]:pix+=spot(x,.428,.127,.059)[:,:,None]*np.array([12,-12,-8])
    if i==shirt:
        pix*=1-(.76*chest_print(X-.5,Y)*(grain<2.1))[:,:,None]
    tex[i//4*N:(i//4+1)*N,i%4*N:(i%4+1)*N,:3]=np.clip(pix,0,255).astype(np.uint8)
texture=bpy.data.images.new('SM_Runner_Albedo',width=4*N,height=4*N)
texture.pixels.foreach_set((tex.flatten().astype('f')/255))
texture.filepath_raw=str(out/(model+'_albedo.png'))
texture.file_format='PNG'
texture.save()
texture.pack()
def uv(c,p):
    x,y,z=p
    u=.5+x/.68; t=y/1.84
    if c==skin:
        if y>1.49: u=.5+x/.24 if z>.014 else .04;t=(y-1.5)/.31
        else: u=.07;t=.72
    if c==thread and male:
        line=1.616+.042*smooth((z+.106)/.060)+.063*smooth((z-.022)/.044)
        u=.5+x/.24;t=.16+(y-line)*10.7
    if c in [shirt,back]:u=.5+x/.44;t=(y-1.04)/.45
    if c==denim:t=(y-.34)/.74;u=.5+x/.53
    if c in [lash,hair]:u=.5+x*2.8;t=(y-1.34)/.5
    u=max(.02,min(.98,u));t=max(.02,min(.98,t))
    return ((u+c%4)*.25,(t+c//4)*.25)
pts=np.array(pts);ws=np.array(ws)
# Relax the chin and bring the eyes forward to the neutral sight line.
for k in np.flatnonzero((pts[:,1]>1.493)&(ws[:,1]>.05)):
    h,z=pts[k,1] - 1.575,pts[k,2]
    a=.112*ws[k,1]
    pts[k,1]=1.575+h*cos(a)-z*sin(a)
    pts[k,2]=h*sin(a)+z*cos(a)
# Two draws, one shared skin and one tintable sleeve panel.
mats=[]
for k in range(2):
    m=bpy.data.materials.new(['Runner','Raglan'][k])
    tree=m.node_tree;bs=tree.nodes['Principled BSDF']
    node=tree.nodes.new('ShaderNodeTexImage');node.image=texture
    tree.links.new(node.outputs['Color'],bs.inputs['Base Color'])
    bs.inputs['Roughness'].default_value=.78
    bs.inputs['Specular IOR Level'].default_value=.2
    mats.append(m)
mesh=bpy.data.meshes.new('SM_Runner')
mesh.from_pydata([(x,-z,h) for x,h,z in pts],[],polys)
obj=bpy.data.objects.new('SM_Runner',mesh)
bpy.context.scene.collection.objects.link(obj)
bpy.context.view_layer.objects.active=obj
obj.select_set(True)
for m in mats:mesh.materials.append(m)
attr=mesh.uv_layers.new(name='Albedo')
for f,c in zip(mesh.polygons,colors):
    f.material_index=int(c==sleeve)
    f.use_smooth=True
    for i in f.loop_indices:
        k=mesh.loops[i].vertex_index
        attr.data[i].uv=uv(c,pts[k])
bm=bmesh.new();bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
def outward(bm):
    """Open cuffs can make Blender pick the inside of a sleeve or an arm."""
    bm.normal_update()
    left=set(bm.faces);turned=0
    while left:
        stack=[left.pop()];part=[]
        while stack:
            f=stack.pop();part.append(f)
            for g in {g for e in f.edges for g in e.link_faces}&left:
                left.remove(g);stack.append(g)
        centre=sum((f.calc_center_median() for f in part),Vector())/len(part)
        if sum(f.calc_area()*f.normal.dot(f.calc_center_median()-centre) for f in part)<-.0001:
            bmesh.ops.reverse_faces(bm,faces=part);turned+=1
    return turned
outward(bm)
bmesh.ops.triangulate(bm,faces=list(bm.faces))
bm.to_mesh(mesh);bm.free()
mesh.update()
# Preserve bone weights for the Blender and FBX handoff.
pivots=[(0,.93,0),(0,1.555,.003),(-.106,.916,-.007),(.106,.916,-.007),
        (-.174,1.425,0),(.174,1.425,0),(-.126,.501,.027),(.126,.501,.027),
        (-.215,1.154,-.022),(.215,1.154,-.022)]
if male:
    for j in (4,5,8,9):
        x,h,z=pivots[j];pivots[j]=(math.copysign(.198 if j<6 else .245,x),h,z)
pivots+=[(0,1.12,-.004),(-.135,.085,.002),(.135,.085,.002),(-.135,.03,.128),(.135,.03,.128)]
pivots+=[tuple(wrist) for wrist,_ in hands]
for _,fingers in hands:pivots+=[tuple(p) for finger in fingers for p in finger]
assert len(pivots)==JOINTS
names=['Spine','Head','Thigh.R','Thigh.L','UpperArm.R','UpperArm.L','Shin.R','Shin.L','Forearm.R','Forearm.L',
    'Chest','Foot.R','Foot.L','Toe.R','Toe.L','Hand.R','Hand.L']
names+=['%s%d.%s'%(finger.title(),k+1,end) for end in 'RL' for finger in FINGERS for k in range(3)]
parents=[None,CHEST,HIPS,HIPS,CHEST,CHEST,THIGH,THIGH+1,UPPER,UPPER+1,HIPS,SHIN,SHIN+1,FOOT,FOOT+1,FORE,FORE+1]
parents+=[HAND+side if k==0 else FINGER+side*15+f*3+k-1 for side in (0,1) for f in range(5) for k in range(3)]
for j,name in enumerate(names):
    group=obj.vertex_groups.new(name=name)
    for k in np.nonzero(ws[:,j]>.0001)[0]: group.add([int(k)],float(ws[k,j]),'REPLACE')
bpy.ops.object.armature_add(enter_editmode=True)
rig=bpy.context.object;rig.name='RunnerRig'
bones=rig.data.edit_bones
bones.remove(bones[0])
for j,(x,y,z) in enumerate(pivots):
    b=bones.new(names[j]);b.head=(x,-z,y)
    # A bone points at its first child, and the last one of a chain goes on straight.
    after=[k for k in range(JOINTS) if parents[k]==j]
    if j==HIPS:after=[CHEST]
    if j==CHEST:after=[HEAD]
    if after:
        x1,h,z1=pivots[after[2] if j in (HAND,HAND+1) else after[0]];b.tail=(x1,-z1,h)
    elif j==HEAD:b.tail=(x,-z,y+.235)
    elif j in (TOE,TOE+1):b.tail=(x,-z-.07,y)
    else:
        x1,h,z1=pivots[parents[j]];b.tail=(2*x-x1,-(2*z-z1),2*y-h)
for j in range(JOINTS):
    if parents[j] is not None:bones[names[j]].parent=bones[names[parents[j]]]
bpy.ops.object.mode_set(mode='OBJECT')
obj.parent=rig
obj.modifiers.new('Skin','ARMATURE').object=rig
bpy.ops.export_scene.fbx(filepath=str(out/(model+'.fbx')),object_types={'MESH','ARMATURE'},
    axis_forward='-Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',mesh_smooth_type='FACE',
    path_mode='COPY',embed_textures=True,add_leaf_bones=False,bake_anim=False)
# The exporter writes the full path of the texture, home folder included. Same length, neutral name.
fbx=out/(model+'.fbx');data=fbx.read_bytes()
for sep in ('\\','/'):
    home=str(out.resolve()).replace('\\',sep).encode()
    data=data.replace(home,(b'orphans'+b'_'*len(home))[:len(home)])
fbx.write_bytes(data)
# The waist turns, so the upper body hangs on its own joint.
torso=ws[:,HIPS]+ws[:,CHEST]
upper=smooth((pts[:,1]-1.04)/.19)
ws[:,CHEST]=torso*upper;ws[:,HIPS]=torso*(1-upper)
with (out/(model+'.bin')).open('wb') as stream:
    stream.write(b'OT03')
    stream.write(struct.pack('<B',JOINTS))
    for x,y,z in pivots:stream.write(struct.pack('<3f',2*x,2*y-.595,2*z))
    for part in [0,1]:
        lookup={};triangles=[]
        for f in mesh.polygons:
            if f.material_index!=part:continue
            assert len(f.vertices)==3
            for i in f.loop_indices:
                k=mesh.loops[i].vertex_index
                key=(k,*mesh.uv_layers.active.data[i].uv)
                triangles.append(lookup.setdefault(key,len(lookup)))
        assert 0<len(lookup)<65536
        stream.write(struct.pack('<ii',len(lookup),len(triangles)))
        for k,u,t in lookup:
            x,y,z=pts[k]
            # The Unity camera faces +Z avatars from the opposite side of X.
            if u<.25 and .25<t<.50:u=.25-u
            nx,nz,ny=mesh.vertices[k].normal
            jj=np.argsort(-ws[k])[:4];ww=ws[k,jj]
            assert ww.sum()>.001,(k,pts[k])
            stream.write(struct.pack('<8f4B4f',2*x,2*y-.595,2*z,nx,ny,-nz,u,t,*jj,*(ww/ww.sum())))
        stream.write(np.array(triangles,dtype='<u2').tobytes())
        print('Part',part,len(lookup),'vertices',len(triangles)//3,'triangles')
    stream.write(tex.tobytes())
bpy.ops.wm.save_as_mainfile(filepath=str(src/(model+'.blend')))
