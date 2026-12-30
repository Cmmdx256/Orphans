# Hair styles, hats, face wear and bags for both travellers, fitted to the finished models.
# blender --background --factory-startup --python-exit-code 1 --python tools/wardrobe.py
# Reads Models/Traveller.bin and Models/TravellerMale.bin, writes Models/Wardrobe.bin.
import struct,sys
from math import sin,cos,pi,sqrt,radians
from pathlib import Path
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

models=Path(__file__).resolve().parent.parent/'Models'
# Tiles of the painted atlas that both travellers already use.
skin,hair,denim,sleeve,shirt,shoe,white,trim,lip,iris,pupil,buckle,stubble,back,stitch,lash=range(16)
HAIR,HAT,FACE,BAG=0,8,16,24

def read(name):
    data=(models/(name+'.bin')).read_bytes()
    # Magic, joint count and one pivot for each joint, then the two surfaces.
    at=5+12*data[4]
    kind=np.dtype([('p','<f4',3),('n','<f4',3),('uv','<f4',2),('b','u1',4),('w','<f4',4)]);parts=[]
    assert data[:4]==b'OT03'
    for _ in range(2):
        n,m=struct.unpack_from('<ii',data,at);at+=8
        v=np.frombuffer(data,kind,n,at);at+=n*kind.itemsize
        parts.append((v,np.frombuffer(data,'<u2',m,at).reshape(-1,3).astype(int)));at+=2*m
    return parts

class Item:
    def __init__(self,number,joint):
        self.number,self.joint,self.p,self.uv,self.f=number,joint,[],[],[]
    def point(self,p,tile,u,t):
        u,t=(max(.03,min(.97,x)) for x in (u,t))
        self.p.append(tuple(p));self.uv.append(((u+tile%4)*.25,(t+tile//4)*.25))
        return len(self.p)-1
    # Rows of points become a skin; every row has the same length. It faces away from the
    # middle of each row, or from the given centre; inside turns it round.
    def skin(self,rows,tile,closed=False,inside=False,wrap=1,centre=None):
        n=len(rows[0]);k=len(rows);g=np.array(rows,float)
        if not closed and centre is None:raise ValueError('centre')
        m=np.broadcast_to(np.array(centre,float),(k,3)) if centre is not None else g.mean(1)
        a,b=g[:-1],g[1:];cross=np.cross((b-a)[:,:-1],(a[:,1:]-a[:,:-1]))
        facing=(cross*(a[:,:-1]-(m[:-1,None]+m[1:,None])/2)).sum()
        flip=(facing>0)!=inside
        ids=[[self.point(p,tile,(abs((j/(n-1 if not closed else n)*wrap*2)%2-1)),i/max(1,k-1)) for j,p in enumerate(r)] for i,r in enumerate(rows)]
        for a,b in zip(ids,ids[1:]):
            for j in range(n if closed else n-1):
                q=(a[j],a[(j+1)%n],b[(j+1)%n],b[j])
                if flip:q=q[::-1]
                self.f+=[(q[0],q[1],q[2]),(q[0],q[2],q[3])]
        return ids
    # Closes a ring with a flat face that looks away from the given point.
    def fan(self,row,tile,behind):
        g=np.array(row,float);m=g.mean(0);flip=(np.cross(g-m,np.roll(g,-1,0)-m).sum(0)@(m-np.array(behind,float)))<0
        c=self.point(m,tile,.5,.5);ids=[self.point(p,tile,.5+.4*cos(i),.5+.4*sin(i)) for i,p in enumerate(row)]
        for j in range(len(ids)):
            t=(c,ids[j],ids[(j+1)%len(ids)]);self.f.append(t[::-1] if flip else t)
    # A tapering tube along x,y,z,radius points.
    def strand(self,path,tile,n=6,flat=1,caps=True):
        rows=[]
        path=[[float(x) for x in q] for q in path]
        for k,(*p,r) in enumerate(path):
            axis=Vector(path[min(k+1,len(path)-1)][:3])-Vector(path[max(k-1,0)][:3]);axis.normalize()
            right=axis.cross(Vector((0,0,1)))
            if right.length<.05:right=axis.orthogonal()
            right.normalize();up=axis.cross(right)
            rows.append([tuple(Vector(p)+r*(right*cos(a)+flat*up*sin(a))) for a in np.arange(n)*2*pi/n])
        self.skin(rows,tile,True)
        if caps:self.fan(rows[0],tile,path[1][:3]);self.fan(rows[-1],tile,path[-2][:3])
    def box(self,centre,half,tile,round=.25,rows=7,n=20,pinch=0):
        c=np.array(centre);h=np.array(half);out=[]
        for i in range(rows):
            t=-1+2*i/(rows-1);edge=1-round*max(0,(abs(t)-.72)/.28)**2
            line=[]
            for a in np.arange(n)*2*pi/n:
                x,z=cos(a),sin(a);m=(abs(x)**5+abs(z)**5)**-.2
                line.append(c+np.array([x*m*edge*(1-pinch*(t+1)/2),t,z*m*edge*(1-pinch*(t+1)/2)])*h)
            out.append(line)
        self.skin(out,tile,True,False,2);self.fan(out[0],tile,c);self.fan(out[-1],tile,c)
    def bytes(self):
        p=np.array(self.p);f=np.array(self.f);n=np.zeros_like(p)
        face=np.cross(p[f[:,1]]-p[f[:,0]],p[f[:,2]]-p[f[:,0]])
        good=np.linalg.norm(face,axis=1)>1e-12;f=f[good];face=face[good]
        for k in range(3):np.add.at(n,f[:,k],face)
        # Points on a seam share one normal.
        key={}
        for i,q in enumerate(np.round(p,5)):key.setdefault((tuple(q),),[]).append(i)
        for ids in key.values():
            if len(ids)>1:
                total=n[ids].sum(0)
                if min(n[i]@total for i in ids)>.4*max(1e-15,max(np.linalg.norm(n[i]) for i in ids)*np.linalg.norm(total)):n[ids]=total
        length=np.linalg.norm(n,axis=1);n=np.where(length[:,None]>1e-9,n/np.maximum(length,1e-9)[:,None],(0,1,0))
        used=np.unique(f);f=np.searchsorted(used,f);p,n,uv=p[used],n[used],np.array(self.uv)[used]
        assert len(p)<65536 and len(f)<65536
        return struct.pack('<BBHH',self.number,self.joint,len(p),len(f))+np.hstack([p,n,uv]).astype('<f4').tobytes()+f.astype('<u2').tobytes()

def smooth(t):
    t=max(0,min(1,t));return t*t*(3-2*t)

def build(name,male):
    parts=read(name);v,t=parts[0]
    p=v['p'].astype(float);tile=(np.floor(v['uv'][:,0]*4)+4*np.floor(v['uv'][:,1]*4)).astype(int)
    # Loose locks are the pieces of hair that are not joined to the sculpted head.
    _,weld=np.unique(np.round(p,5),axis=0,return_inverse=True);weld=weld.ravel();up=np.arange(weld.max()+1)
    def top(i):
        while up[i]!=i:up[i]=up[up[i]];i=up[i]
        return i
    for a,b,c in weld[t]:
        for k in (b,c):
            i,j=top(a),top(k)
            if i!=j:up[i]=j
    group=np.array([top(i) for i in weld]);hairy=np.isin(tile,[hair,lash])
    body=set(group[~hairy]);brow={g for g in set(group[tile==lash])-body if p[group==g][:,2].min()>.09 and np.ptp(p[group==g][:,1])<.06}
    loose=np.array([g not in body and g not in brow for g in group])&hairy
    locks=loose[t].all(1)
    order=np.flatnonzero(np.diff(np.concatenate([[0],locks.astype(int),[0]])));runs=order.reshape(-1,2)
    head=np.where(~locks&(p[t][:,:,1].min(1)>2.35))[0]
    scalp=BVHTree.FromPolygons([tuple(q) for q in p],[tuple(f) for f in t[head]])
    full=BVHTree.FromPolygons([tuple(q) for q in p],[tuple(f) for f in np.vstack([t[head],t[locks]])])
    cloth=BVHTree.FromPolygons([tuple(q) for k in range(2) for q in parts[k][0]['p']],
        [tuple(f) for f in np.vstack([t[np.isin(tile[t[:,0]],[shirt,back])],parts[1][1]+len(p)])])
    def reach(tree,centre,d,far=1.2,least=.05):
        d=Vector(d).normalized();c=Vector(centre);hit=tree.ray_cast(c+d*far,-d,far)[0]
        return least if hit is None else (hit-c).length
    items=[]
    def item(number,joint):
        items.append(Item(number,joint));return items[-1]
    middle=(0,2.76,-.01)
    rng=np.random.default_rng(7)

    # ---- Hair ----
    lh=t[locks];used=np.unique(lh);place=np.full(len(p),-1);place[used]=np.arange(len(used))
    if male:
        # A tall comb over the shaved sides.
        s=item(HAIR+2,1)
        for i in range(46):
            a=radians(24+146*i/45);d=Vector((0,sin(a),cos(a)));r=reach(scalp,middle,d)
            tall=.075+.095*sin(pi*min(1,(i+5)/52))**.8+.012*sin(i*5.1)
            for side in (-1,0,1):
                base=Vector(middle)+d*(r-.012)+Vector((side*.024,0,0));lean=Vector((side*.10+.03*sin(i*9.7+side),sin(a)+.1,cos(a)*.9+.16)).normalized()
                s.strand([(*(base+lean*tall*k*(.86 if side else 1)),w) for k,w in ((0,.017),(.3,.0175),(.65,.0125),(.9,.006),(1,.001))],hair if (i+side)%5 else lash,6,.8,False)
    else:
        # A bob: the same locks, drawn up to the chin.
        s=item(HAIR+1,1);line=2.80
        q=p[used].copy();low=np.clip(line-q[:,1],0,None);q[:,1]=np.where(q[:,1]<line,line-low*.47,q[:,1])
        f=np.clip(low/.72,0,1);f=f*f*(3-2*f)
        q[:,0]*=1-.17*f;q[:,2]=q[:,2]*(1-.42*f*(q[:,2]>.1))
        s.p=[tuple(x) for x in q];s.uv=[tuple(x) for x in v['uv'][used]];s.f=[tuple(x) for x in place[lh]]
        # A tail tied behind the head.
        s=item(HAIR+2,1);knot=Vector((0,2.73,-.335));start=[]
        for i in range(74):
            a=radians(-158+316*i/73);front=(cos(a)+1)/2
            h=2.848*smooth(front*1.45-.42)+(1-smooth(front*1.45-.42))*(2.735 if front>.42 else 2.735-.16*smooth((.42-front)/.42))
            start.append(Vector((sin(a),0,cos(a)))*.2+Vector((0,h,-.01)))
        def comb(i,u,lift):
            i=max(0,min(73,i));k=int(i);w=i-k;s0=start[k].lerp(start[min(73,k+1)],w)
            d=((s0-Vector(middle)).normalized().lerp((knot-Vector(middle)).normalized(),u)+Vector((0,.62*sin(pi*u)*max(0,s0.z*4+.35),0))).normalized()
            r=reach(scalp,middle,d,1.2,.2)
            return Vector(middle)+d*(r+.011+.016*sin(pi*min(1,u*1.12))+lift)
        s.skin([[comb(i,u,-.003) for i in range(74)] for u in np.linspace(0,1,15)],hair,False,False,3,middle)
        for side in (-1,1):
            s.strand([(side*x,y,reach(scalp,(side*x,y,-.02),(0,0,1))-.0195,w) for x,y,w in
                ((.026,2.782,.002),(.045,2.790,.0062),(.072,2.796,.0058),(.096,2.792,.004),(.112,2.783,.001))],lash,8,.5,False)
        for i in range(58):
            k=73*(i+.5)/58;w=rng.uniform(.006,.012)
            s.strand([(*comb(k+2.2*sin(pi*u)*sin(i*3.1),u,.001),w*(.25+.75*sin(pi*(.12+.8*u)))) for u in np.linspace(0,1,12)],hair if i%4 else lash,5,.5,False)
        s.strand([(0,2.733,-.30,.045),(0,2.731,-.325,.05),(0,2.728,-.35,.045)],trim,12)
        for i in range(26):
            a=2*pi*i/26*2.4;d=.036*sqrt((i+1)/26);x,y=d*cos(a),d*sin(a);long=.50+.10*sin(i*7.3)
            s.strand([(x*(.5+1.25*sin(pi*min(1,u*1.1))**.8)+.012*sin(5*u+i),2.733+y*(1-u)+.055*sin(pi*min(1,u*2.2))-long*u**1.5,
                -.335-.135*sin(pi*min(1,.12+u*.62))-y*.6*(1-u),.0155*(1-u**3)+.001) for u in np.linspace(0,1,13)],hair if i%4 else lash,6,.8,False)

    # ---- Hats: a shell just outside everything that grows on the head ----
    tree=scalp if male else full;n=56
    ring=[2*pi*i/n for i in range(n)]
    def shell(front,rear,rows,margin,highest=pi/2):
        lines=[]
        for i,a in enumerate(ring):
            rim=front+(rear-front)*(1-cos(a))/2;line=[]
            r=.2
            for _ in range(4):
                e=np.arctan2(rim-middle[1],r);r=max(.12,reach(tree,middle,(sin(a)*cos(e),sin(e),cos(a)*cos(e)))*cos(e))
            low=np.arctan2(rim-middle[1],r)
            for k in range(rows):
                e=low+(highest-low)*k/(rows-1);line.append((e,reach(tree,middle,(sin(a)*cos(e),sin(e),cos(a)*cos(e)),1.2,.2)))
            lines.append(line)
        r=np.array([[x[1] for x in l] for l in lines]);e=np.array([[x[0] for x in l] for l in lines])
        # Bridge the gaps between locks, then iron the cloth.
        wide=r.copy()
        for step in range(-2,3):wide=np.maximum(wide,np.roll(r,step,0))
        for step in (1,-1):wide[:,1:-1]=np.maximum(wide[:,1:-1],np.roll(wide,step,1)[:,1:-1])
        wide[:,-1]=wide[:,-1].max()
        soft=wide.copy()
        for _ in range(5):
            near=(np.roll(soft,1,0)+np.roll(soft,-1,0)+2*soft)/4
            near[:,1:-1]=(near[:,:-2]+near[:,2:]+2*near[:,1:-1])/4
            soft=np.maximum(near,wide*.985)
        soft+=margin
        def at(i,k,add=0,rise=0):
            d=np.array([sin(ring[i])*cos(e[i,k]),sin(e[i,k]),cos(ring[i])*cos(e[i,k])])
            return np.array(middle)+d*(soft[i,k]+add)+np.array([0,rise,0])
        return at

    knit=item(HAT+1,1);at=shell(2.90,2.70,15,.012)
    cuff=[(0,-.03,.004),(0,.012,-.004),(0,.027,.0),(1,.031,0),(2,.030,0),(3,.024,.002),(3,.006,.004)]
    knit.skin([[at(i,k,add+.0035*cos(i*pi),rise) for i in range(n)] for k,add,rise in cuff],sleeve,True,False,4)
    def slack(k):return .036*sin(pi*min(1,max(0,(k-3)/11))*.5)
    knit.skin([[at(i,k,.004+slack(k)*(1-.35*cos(ring[i]))+.0022*cos(i*pi)*(k<12)) for i in range(n)] for k in range(3,15)],sleeve,True,False,4)
    crown=np.mean([at(i,14,.004+slack(14)) for i in range(n)],0)
    for i in range(70):
        z=1-2*(i+.5)/70;a=i*2.39996;d=np.array([sqrt(1-z*z)*cos(a),z,sqrt(1-z*z)*sin(a)])
        c=crown+np.array([0,.026,0])
        knit.strand([(*(c+d*.012),.014),(*(c+d*.04),.0125),(*(c+d*(.053+.005*sin(i*5))),.003)],white,5,1,False)

    cap=item(HAT+2,1);at=shell(2.905,2.765,13,.010)
    cap.skin([[at(i,k,add) for i in range(n)] for k,add in ((0,-.03),(0,.001),(1,.004),(1,.0015))],trim,True,False,4)
    cap.skin([[at(i,k,.0025+.010*sin(pi*k/12)*(.5+.5*cos(ring[i]))) for i in range(n)] for k in range(1,13)],sleeve,True,False,4)
    for g in range(6):
        i=round(n*(g+.5)/6)%n
        cap.strand([(*at(i,k,.0035+.010*sin(pi*k/12)*(.5+.5*cos(ring[i]))),.003) for k in range(1,13)],stitch,5,.7,False)
    peak=np.mean([at(i,12,.004) for i in range(n)],0);cap.strand([(peak[0],peak[1]-.004,peak[2],.018),(peak[0],peak[1]+.006,peak[2],.015),(peak[0],peak[1]+.011,peak[2],.004)],sleeve,10)
    top=[];under=[]
    for u in np.linspace(0,1,8):
        a=[];b=[]
        for w in np.linspace(-1,1,25):
            i=w*n*.17;k=int(np.floor(i));edge=at(k%n,0,.0)*(1-(i-k))+at((k+1)%n,0,.0)*(i-k)
            out=.215*sqrt(max(0,1-abs(w)**2.6))
            q=edge+np.array([.10*w*u*sqrt(max(0,1-w*w)),-.030*u*u-.014*w*w*u,out*u])
            a.append(q+np.array([0,.008,0]));b.append(q-np.array([0,.006,0]))
        top.append(a);under.append(b)
    cap.skin(top,sleeve,centre=(0,1,0));cap.skin(under,trim,centre=(0,9,0))
    rim=[*top[-1]];cap.strand([(*(x-np.array([0,.007,0])),.0085) for x in rim],trim,6,1,False)

    # A paper bag with two holes, for those who would rather not look.
    bag=item(HAT+3,1);wide,deep=(.235,.262);low,high=2.415,3.085;rows=[];m=44
    for k in range(13):
        h=low+(high-low)*k/12;line=[]
        for i in range(m):
            a=2*pi*i/m;x,z=sin(a),cos(a);q=(abs(x)**9+abs(z)**9)**(-1/9)
            crease=.007*sin(i*2.9+k*1.7)+.006*sin(k*2.3+i*.8)+(.012 if k==0 else 0)*sin(i*1.9)
            tuck=1-.06*(k/12)**3
            line.append((x*q*(wide+crease)*tuck,h+(.010*sin(i*2.1) if k==0 else .004*sin(i*1.3+k)),z*q*(deep+crease)*tuck+.022))
        rows.append(line)
    bag.skin(rows,stitch,True,False,4);bag.fan(rows[-1],stitch,middle);bag.skin([[(x*.95,y,z*.95) for x,y,z in r] for r in rows[:5]],trim,True,True)
    eye=2.7466+(.016 if male else 0)
    for s in (-1,1):
        hole=[(s*.078+.043*cos(a)*(1+.10*sin(5*a)),eye+.004+.050*sin(a)*(1+.09*cos(4*a+s)),deep+.040) for a in np.arange(16)*2*pi/16]
        bag.fan(hole,pupil,middle)
    smile=[(-.098+.196*k/14,eye-.150-.038*sin(pi*k/14)+(.011 if k%2 else -.011),deep+.039,.0052) for k in range(15)];bag.strand(smile,pupil,5,.6)

    # ---- Face ----
    front=lambda x,y:reach(scalp,(x,y,-.02),(0,0,1))-.02
    lens=max(front(s*.0644,eye+dy)for s in(-1,1)for dy in(-.02,0,.02));bridge=front(0,eye-.004)
    ear=(.158 if male else .150)
    def frame(number,wide,tall,power,dark):
        g=item(number,1);z=max(lens,bridge-.018)+.020
        for s in (-1,1):
            loop=[]
            for a in np.linspace(0,2*pi,25):
                x,y=cos(a),sin(a);q=(abs(x)**power+abs(y)**power)**(-1/power)
                loop.append((s*.0685+x*q*wide,eye-.006+y*q*tall,z-.030*abs((s*.0685+x*q*wide)/.12)**2.2))
            g.strand([(*q,.0062) for q in loop],pupil if dark else trim,6,1,False)
            if dark:
                g.fan([(x,y,zz+.002) for x,y,zz in loop[:-1]],pupil,(0,eye,-1));g.fan([(x,y,zz-.002) for x,y,zz in loop[:-1]],pupil,(0,eye,2))
            side=s*(.0685+wide)
            g.strand([(side,eye+.012,z-.030*(abs(side)/.12)**2.2,.0062),(s*ear,eye+.016,z-.085,.006),(s*(ear+.008),eye+.012,.02,.0055),(s*(ear+.002),eye-.028,-.035,.0045)],pupil if dark else trim,6)
        g.strand([(-.0685+wide,eye+.004,z-.002,.0055),(0,eye+.013,z+.007,.0055),(.0685-wide,eye+.004,z-.002,.0055)],pupil if dark else trim,6)
    frame(FACE+1,.049,.047,2,False);frame(FACE+2,.056,.041,3.2,True)
    mask=item(FACE+3,1);rows=[]
    for k in range(13):
        h=2.700-.245*k/12;line=[]
        for i in range(29):
            a=radians(-74+148*i/28);d=Vector((sin(a),0,cos(a)))
            line.append(max(reach(scalp,(0,h+dy,-.02),d) for dy in (-.012,0,.012)))
        rows.append(line)
    # Cloth spans the hollows beside the nose and hangs evenly over the chin.
    base=np.pad(np.array(rows),1,mode='edge');base=np.max([np.roll(np.roll(base,i,0),j,1) for i in(-1,0,1) for j in(-1,0,1)],0)[1:-1,1:-1];far=base.copy()
    for _ in range(14):
        wide=np.pad(far,1,mode='edge');far=np.maximum((wide[:-2,1:-1]+wide[2:,1:-1]+wide[1:-1,:-2]+wide[1:-1,2:]+2*far)/6,base-.001)
    for _ in range(3):
        wide=np.pad(far,1,mode='edge');far=(wide[:-2,1:-1]+wide[2:,1:-1]+wide[1:-1,:-2]+wide[1:-1,2:]+2*far)/6
    grid=np.array([[(sin(a)*r,2.700-.245*k/12,cos(a)*r-.02) for r,a in ((far[k,i]+.013+.004*sin(k*pi/3)*smooth((k-1)/3)*smooth((11-k)/3),radians(-74+148*i/28)) for i in range(29))] for k in range(13)])
    mask.skin(grid,white,False,False,1,(0,2.58,0));mask.skin(grid*[.992,1,.992],white,False,True,1,(0,2.58,0))
    for edge in (grid[0],grid[-1]):mask.strand([(*q,.005) for q in edge],stitch,5,1,False)
    for s in (0,-1):
        x=np.sign(grid[0,s,0])
        for row,h in ((1,2.765),(-2,2.66)):
            q=grid[row,s];mask.strand([(*q,.0035),(x*(ear-.002),(q[1]+h)/2,.045,.0035),(x*(ear+.012),h,-.03,.0035)],stitch,5)

    # ---- Bags ----
    def surface(x,y,sign):
        r=reach(cloth,(x,y,0),(0,0,sign));return sign*r
    def pack(number,roll):
        b=item(number,0);rear=min(surface(x,y,-1) for x in (-.15,0,.15) for y in (1.65,1.85,2.05,2.2))
        big=1.12 if roll else 1;c=np.array([0,1.93,rear-.105*big])
        b.box(c,(.215*big,.325*big,.105*big),denim,.22,pinch=.10)
        b.box(c+[0,-.12*big,-.115*big],(.155*big,.135*big,.045*big),denim,.2)
        b.box(c+[0,.215*big,-.012],(.222*big*.93,.075*big,.115*big),trim,.30)
        for s in (-1,1):
            b.strand([(*(c+[s*.095*big,.18*big,-.118*big]),.010),(*(c+[s*.095*big,.02*big,-.150*big]),.010),(*(c+[s*.095*big,-.09*big,-.168*big]),.010)],trim,6,.5)
            b.box(c+[s*.095*big,-.02*big,-.158*big],(.018,.022,.008),buckle,.1,rows=5,n=12)
        b.strand([(*(c+[-.05,.325*big,.03]),.010),(*(c+[-.03,.372*big,.03]),.010),(*(c+[.03,.372*big,.03]),.010),(*(c+[.05,.325*big,.03]),.010)],trim,6)
        if roll:
            y=c[1]+.325*big+.085;z=c[2]+.01;coil=[]
            for x,r in ((-.30,.080),(-.292,.092),(-.14,.095),(-.13,.084),(-.11,.084),(-.10,.096),(.10,.096),(.11,.084),(.13,.084),(.14,.095),(.292,.092),(.30,.080)):
                coil.append([(x,y+r*sin(a),z+r*cos(a)) for a in np.arange(22)*2*pi/22])
            b.skin(coil,sleeve,True,False,2);b.fan(coil[0],stitch,(0,y,z));b.fan(coil[-1],stitch,(0,y,z))
            for x in (-.12,.12):b.strand([(x,y+.088*sin(a),z+.088*cos(a),.010) for a in np.linspace(0,2*pi,20)],trim,5,1,False)
        for s in (-1,1):
            path=[]
            for x,y,sign in ((.155,2.17,-1),(.178,2.29,-1),(.184,2.29,1),(.184,2.17,1),(.190,2.05,1),(.212,1.92,1)):
                path.append(Vector((s*x,y,surface(s*x,y,sign)+sign*.014)))
            crest=max((cloth.ray_cast(Vector((s*.183,3.2,z)),Vector((0,-1,0)),1.4)[0] or Vector((0,2.33,0))).y for z in (-.06,0,.06))+.014
            path[2:2]=[Vector((s*.183,crest,-.045)),Vector((s*.185,crest,.045))]
            path+=[Vector((s*.262,1.80,.10)),Vector((s*.268,1.72,-.03)),Vector((s*.20,1.67,rear-.04))]
            path.insert(0,Vector((s*.12,2.13,rear-.05)))
            # An even curve through the points.
            line=[]
            for k in range(len(path)-1):
                a,b0,c0,d=path[max(0,k-1)],path[k],path[k+1],path[min(len(path)-1,k+2)]
                for u in np.arange(5)/5:line.append(.5*(2*b0+(c0-a)*u+(2*a-5*b0+4*c0-d)*u*u+(3*b0-a-3*c0+d)*u**3))
            line.append(path[-1])
            # Lie on the shirt below the shoulders, wherever the curve would cut into it.
            for k,q in enumerate(line):
                flat=Vector((q.x,0,q.z))
                if q.y<2.27 and flat.length>.05:
                    r=reach(cloth,(0,q.y,0),flat)+.015
                    if r>flat.length:line[k]=Vector((0,q.y,0))+flat.normalized()*r
            left=[]
            for k,q in enumerate(line):
                along=(line[min(k+1,len(line)-1)]-line[max(k-1,0)]).normalized();flat=Vector((1,0,.0));flat=(flat-along*flat.dot(along)).normalized();out=flat.cross(along)
                if out.dot(q-Vector((0,q.y if q.y<2.2 else 2.1,0)))<0:out=-out
                left.append((q,flat,out))
            rows=[[q+f*.030*x+o*.011*y for x,y in ((-1,-1),(-1,.6),(-.7,1),(.7,1),(1,.6),(1,-1))] for q,f,o in left]
            b.skin(rows,trim,True)
    pack(BAG+1,False);pack(BAG+2,True)
    return runs,items

out=bytearray(b'OW01')
for name,male in (('Traveller',False),('TravellerMale',True)):
    runs,items=build(name,male)
    out+=struct.pack('<HB',len(runs),len(items))+np.array(runs,dtype='<i4').tobytes()
    for x in items:
        out+=x.bytes();print(name,x.number,len(x.f),'triangles')
    print(name,'loose hair runs',len(runs),'triangles',int((runs[:,1]-runs[:,0]).sum()))
(models/'Wardrobe.bin').write_bytes(out);print('Wardrobe.bin',len(out))
