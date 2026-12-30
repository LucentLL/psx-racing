# ring_plan.py OUT.bytes RINGS.json : the middles and splitter islands of the roundabouts -> CityPlan/charlotte_roundabouts.bytes ("RBTS" v4, read by CityMeshes.Roundabout.cs)
#   RINGS.json  {name: {"id": n, "center": [x,z], "outline": [[x,z]..] (relative to "origin" or city), "origin": [x,z], "apron": [[x,z]..] or [], "grass_radius": r or "grass": [[x,z]..], "split": [[[x,z]..]..],
#                "curbs": [[from x,z, to x,z]..] outer curb and gutter where the photo shows one, counterclockwise along the outline,
#                "curbs_on": {"index in curbs": [[x,z]..]} where that curb runs on along an arm, from the outline's corner outwards, a point every 1 m,
#                "lines": [{"lawn","walk","ends":[0|1,0|1] (the walk stops there: a slope of grass),"p":[[x,z,height 0..1,gap,snap]..]}..] outer curbs point by point, with or without a walk (gap = road's edge to walk, walk = its width or 0); height 0 = dropped at a crossing,
#                "paths": [{"side","walk0","walk1","p":[[lx,lz,rx,rz]..]}..] walks that leave the curb for a crossing; walk0/walk1: that end meets a walk (else the street),
#                "paving": [[outer radius, 1 concrete | 3 brick]..] from the curb inwards: a circle paved from curb to curb instead of apron and grass,
#                "ident": added to the splitters' numbers (two rings that are one junction, Oakdale Road at I-485: same id, same outline, the second with ident 5),
#                "signs": [[marker x,z, sign x,z, look x,z]..]}}  all in city meters, taken from the county survey (outline, grass) and from the photo (apron, splitters; shifted onto the survey)
#   apron: a sloped curb SLOPE_H high over SLOPE_W, then concrete rising 2 % toward the grass; the grass behind its own curb. Baking only: never committed, never in a player.
import sys,json,struct,math,numpy as np
from shapely.geometry import Polygon,Point,LineString,box
from scipy.spatial import Delaunay
TILE=256.; SLOPE_W=.305; SLOPE_H=.076; FOOT=-.02; RISE=.02; RISE_MOST=.07; NOSE=.25; CURB=.15; DOME=.012; WALK=1.
def ccw(p): p=np.asarray(p,float); return p if Polygon(p).exterior.is_ccw else p[::-1]
def resample(p,step,most):
    """even steps on a bend, longer ones on a straight"""
    p=ccw(p); q=np.vstack([p,p[:1]]); s=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; n=max(8,int(round(s[-1]/step))); t=np.linspace(0,s[-1],n,endpoint=False); return np.c_[np.interp(t,s,q[:,0]),np.interp(t,s,q[:,1])]
def mitre(p):
    a=p-np.roll(p,1,0); b=np.roll(p,-1,0)-p; a/=np.hypot(*a.T)[:,None]; b/=np.hypot(*b.T)[:,None]; na=np.c_[-a[:,1],a[:,0]]; nb=np.c_[-b[:,1],b[:,0]]; m=na+nb; m/=np.hypot(*m.T)[:,None]; return m/np.maximum(.5,(m*nb).sum(1))[:,None]   # inward for a counterclockwise ring
def fill(P,holes,step,keep):
    """triangles between closed rings: their points, a grid inside, Delaunay; every edge of a ring has to be there"""
    poly=Polygon(P,holes); x0,z0,x1,z1=poly.bounds; G=[]; j=0; z=z0
    core=poly.buffer(-keep)
    while z<z1:
        x=x0+(step/2 if j%2 else 0)
        while x<x1:
            if core.contains(Point(x,z)): G.append((x,z))
            x+=step
        z+=step*.866; j+=1
    V=np.vstack([P]+[np.asarray(h) for h in holes]+([np.array(G)] if G else [])); T=Delaunay(V-V.mean(0)).simplices; C=V[T].mean(1); on=np.array([poly.contains(Point(c)) for c in C]); T=T[on]; ar=lambda t:.5*((V[t[1],0]-V[t[0],0])*(V[t[2],1]-V[t[0],1])-(V[t[2],0]-V[t[0],0])*(V[t[1],1]-V[t[0],1]))
    T=np.array([t if ar(t)>0 else t[[0,2,1]] for t in T if abs(ar(t))>1e-7]); A=sum(ar(t) for t in T); E={(int(t[i]),int(t[(i+1)%3])) for t in T for i in range(3)}; k=0
    for r in [P]+list(holes):
        n=len(r); 
        for i in range(n): a,b=k+i,k+(i+1)%n; assert (a,b) in E or (b,a) in E,('an edge of the ring is missing in the fill',V[a],V[b])
        k+=n
    assert abs(A-poly.area)<.02,('area',A,poly.area); return V,T
class Mesh:
    def __init__(s): s.V=[]; s.T=[]; s.at={}
    def v(s,p,h): 
        k=(round(float(p[0]),4),round(float(p[1]),4),round(float(h),4)); 
        if k not in s.at: s.at[k]=len(s.V); s.V.append(k)
        return s.at[k]
    def tri(s,a,b,c,m): s.T.append((s.v(*a),s.v(*b),s.v(*c),m))
def tiles(M):
    """cut along the tile borders: (tx,tz) -> mesh"""
    out={}
    for a,b,c,m in M.T:
        q=[M.V[a],M.V[b],M.V[c]]; xs=[p[0] for p in q]; zs=[p[1] for p in q]; cells=[(i,j) for i in range(math.floor(min(xs)/TILE),math.floor(max(xs)/TILE-1e-9)+1) for j in range(math.floor(min(zs)/TILE),math.floor(max(zs)/TILE-1e-9)+1)]
        for i,j in cells:
            w=q if len(cells)==1 else cut(q,i,j)
            for k in range(1,len(w)-1): out.setdefault((i,j),Mesh()).tri((w[0][:2],w[0][2]),(w[k][:2],w[k][2]),(w[k+1][:2],w[k+1][2]),m)
    return out
def cut(q,i,j):
    for ax,lim,sg in ((0,i*TILE,1),(0,(i+1)*TILE,-1),(1,j*TILE,1),(1,(j+1)*TILE,-1)):
        o=[]
        for k in range(len(q)):
            a,b=q[k],q[(k+1)%len(q)]; da=(a[ax]-lim)*sg; db=(b[ax]-lim)*sg
            if da>=0: o.append(a)
            if (da>0 and db<0) or (da<0 and db>0): t=da/(da-db); o.append(tuple(a[n]+(b[n]-a[n])*t for n in range(3)))
        q=o
        if len(q)<3: return []
    return q
def runs(p,w,h):
    """a closed curb, cut where it leaves a tile: (tx,tz) -> [(closed,[p,w,s,h])]"""
    n=len(p); s=np.r_[0,np.cumsum(np.hypot(*(np.roll(p,-1,0)-p).T))]; R=[]; T=lambda q:(math.floor(q[0]/TILE),math.floor(q[1]/TILE)); t=[T(q) for q in p]
    if len(set(t))==1: return {t[0]:[(1,[(p[i],w[i],s[i],h) for i in range(n)])]}
    X=[]
    for i in range(n):
        a,b=p[i],p[(i+1)%n]; X.append((a,w[i],s[i],h)); c=[]
        for ax in (0,1):
            u,v=a[ax]/TILE,b[ax]/TILE
            if math.floor(u)!=math.floor(v): g=max(math.floor(u),math.floor(v)); c.append((g-u)/(v-u))
        for f in sorted(c): X.append((a+(b-a)*f,w[i]+(w[(i+1)%n]-w[i])*f,s[i]+(s[i+1]-s[i])*f,h))
    out={}; m=len(X)
    for i in range(m):
        a,b=X[i],X[(i+1)%m]; 
        if np.hypot(*(b[0]-a[0]))<1e-6: continue
        out.setdefault(T((a[0]+b[0])/2),[]).append((0,[a,b if i<m-1 else (b[0],b[1],s[n],h)]))
    return out
def splitter(q,ident,r=.25):
    g=Polygon(ccw(q)).buffer(-r,quad_segs=2).buffer(r,quad_segs=2); g=max(getattr(g,'geoms',[g]),key=lambda a:a.area); p=ccw(np.array(g.exterior.coords)[:-1]); k=[0]
    for i in range(1,len(p)):
        if np.hypot(*(p[i]-p[k[-1]]))>.05: k.append(i)
    p=p[k]; c=[]; n=len(p)     # long sides in steps of at most 2 m, so the island follows the road's surface
    for i in range(n):
        a,b=p[i],p[(i+1)%n]; m=max(1,int(math.ceil(np.hypot(*(b-a))/2.))); c+=[a+(b-a)*j/m for j in range(m)]
    p=np.array(c); w=mitre(p); s=np.r_[0,np.cumsum(np.hypot(*(np.roll(p,-1,0)-p).T))]; out=[]; x=[(tuple(p[i]),tuple(w[i]),s[i]) for i in range(len(p))]
    for i in range(math.floor(p[:,0].min()/TILE),math.floor(p[:,0].max()/TILE)+1):
        for j in range(math.floor(p[:,1].min()/TILE),math.floor(p[:,1].max()/TILE)+1):
            o=[(1,)+v for v in x]
            for ax,lim,sg in ((0,i*TILE,1),(0,(i+1)*TILE,-1),(1,j*TILE,1),(1,(j+1)*TILE,-1)):
                z=[]
                for k in range(len(o)):
                    a,b=o[k],o[(k+1)%len(o)]; da=(a[1][ax]-lim)*sg; db=(b[1][ax]-lim)*sg
                    if da>=0: z.append(a if db>=0 or da>0 else (0,)+a[1:])
                    if (da>0 and db<0) or (da<0 and db>0): t=da/(da-db); L=lambda u,v:tuple(u[m]+(v[m]-u[m])*t for m in (0,1)); z.append((0 if da>0 else a[0],L(a[1],b[1]),L(a[2],b[2]),a[3]+(b[3]-a[3])*t if b[3]>a[3] else a[3]))
                o=z
                if len(o)<3: break
            if len(o)>=3: out.append((ident,i,j,o))
    return out
def paved(g):
    """a circle paved from curb to curb: "paving" [[outer radius, material]..] from the curb inwards (1 concrete, 3 brick paving); its foot, the low curb, then a dome that rises 2 % for the first 3.5 ft"""
    c=np.array(g['center']); M=Mesh(); R0=g['paving'][0][0]; n=max(24,int(round(2*np.pi*R0/1.05))); t=np.linspace(0,2*np.pi,n,endpoint=False); u=np.c_[np.cos(t),np.sin(t)]; hh=lambda r:SLOPE_H+min(RISE_MOST,RISE*(R0-SLOPE_W-r)); L=[(R0,FOOT,0)]; B=[(R0-SLOPE_W if i==0 else r,m) for i,(r,m) in enumerate(g['paving'])]+[(0.,None)]
    for (r,m),(r2,_) in zip(B,B[1:]):
        k=max(1,int(np.ceil((r-r2)/1.2))); L+=[(r+(r2-r)*i/k,hh(r+(r2-r)*i/k),m) for i in range(k)]
    for (r,h,m),(q,k,_) in zip(L,L[1:]):
        for i in range(n): j=(i+1)%n; M.tri((c+u[i]*r,h),(c+u[j]*r,h),(c+u[j]*q,k),m); M.tri((c+u[i]*r,h),(c+u[j]*q,k),(c+u[i]*q,k),m)
    r,h,m=L[-1]
    for i in range(n): M.tri((c+u[i]*r,h),(c+u[(i+1)%n]*r,h),(c,hh(0)),m)
    return M
def build(name,g):
    if g.get('paving'): return dict(id=g['id'],center=np.array(g['center']),outline=np.array(g['outline']),curbs=g.get('curbs',[]),curbs_on=g.get('curbs_on',{}),yields=g.get('yields',[]),lines=g.get('lines',[]),paths=g.get('paths',[])),tiles(paved(g)),{},sum([splitter(s,900000+g['id']*10+i+g.get('ident',0)) for i,s in enumerate(g.get('split',[]))],[]),g.get('signs',[])
    c=np.array(g['center']); M=Mesh(); R={}; org=np.array(g.get('origin',[0,0])); ol=np.array(g['outline'])+org; gr=np.array(g['grass']) if 'grass' in g else c+g['grass_radius']*np.c_[np.cos(np.linspace(0,2*np.pi,max(24,int(2*np.pi*g['grass_radius']/1.4)),endpoint=False)),np.sin(np.linspace(0,2*np.pi,max(24,int(2*np.pi*g['grass_radius']/1.4)),endpoint=False))]; gr=ccw(gr); base=FOOT
    if g.get('apron'):
        a=resample(g['apron'],1.05,0); w=mitre(a); b=a+w*SLOPE_W; B=Polygon(b); assert B.is_valid,(name,'the apron is too tight for its curb'); edge=B.exterior; n=len(a); H=lambda p:SLOPE_H+min(RISE_MOST,RISE*edge.distance(Point(p)))
        for i in range(n): j=(i+1)%n; A,Q,C,D=(a[i],FOOT),(a[j],FOOT),(b[j],SLOPE_H),(b[i],SLOPE_H); M.tri(A,Q,C,0); M.tri(A,C,D,0)
        V,T=fill(b,[gr],2.6,.75); h=[H(p) if i>=n else SLOPE_H for i,p in enumerate(V)]; base=min(h[n:n+len(gr)]); h[n:n+len(gr)]=[base]*len(gr)
        for t in T: M.tri(*[(V[i],h[i]) for i in t],1)
    w=mitre(gr); top=gr+w*NOSE; G=Polygon(top); V,T=fill(top,[],3.5,1.2); h=[base+CURB+DOME*G.exterior.distance(Point(p)) for p in V]
    for t in T: M.tri(*[(V[i],h[i]) for i in t],2)
    P=tiles(M); U=runs(gr,w,base); return dict(id=g['id'],center=c,outline=ol,curbs=g.get('curbs',[]),curbs_on=g.get('curbs_on',{}),yields=g.get('yields',[]),lines=g.get('lines',[]),paths=g.get('paths',[])),P,U,sum([splitter(s,900000+g['id']*10+i+g.get('ident',0)) for i,s in enumerate(g.get('split',[]))],[]),g.get('signs',[])
if __name__=='__main__':
    J=json.load(open(sys.argv[2])); R=[];PT=[];SP=[];SG=[]
    for name,g in J.items():
        r,P,U,S,Z=build(name,g); R.append(r); SP+=S; SG+=Z
        for k in sorted(set(P)|set(U)): PT.append((r['id'],k,P.get(k,Mesh()),U.get(k,[])))
        print(name,'triangles',sum(len(m.T) for m in P.values()),'curb %.0f m'%sum(np.hypot(*(x[1][i+1][0]-x[1][i][0])) for u in U.values() for x in u for i in range(len(x[1])-1)),'tiles',sorted(P),'splitters',len(S),'signs',len(Z))
    f=lambda *v:struct.pack('<%df'%len(v),*[float(x) for x in v]); i4=lambda *v:struct.pack('<%di'%len(v),*[int(x) for x in v]); b=b'RBTS'+i4(5,len(R),len(PT),len(SP),len(SG))
    for r in R: b+=i4(r['id'])+f(*r['center'])+i4(len(r['outline']))+b''.join(f(*q) for q in r['outline'])
    for ident,(tx,tz),m,U in PT:
        b+=i4(ident,tx,tz,len(m.V),len(m.T),len(U))+b''.join(f(*v) for v in m.V)+b''.join(struct.pack('<HHHB',*t) for t in m.T)
        for closed,x in U: b+=struct.pack('<B',closed)+i4(len(x))+b''.join(f(p[0],p[1],w[0],w[1],s,h) for p,w,s,h in x)
    for ident,tx,tz,o in SP: b+=struct.pack('<ihhBBBH',ident,tx,tz,1,2,0,len(o))+b''.join(struct.pack('<BffBfff',c,p[0],p[1],255,w[0],w[1],s) for c,p,w,s in o)
    for m in SG: b+=f(*m[:6])+i4(-1)
    for r in R: b+=i4(len(r['curbs']))+b''.join(f(*q) for q in r['curbs'])     # stretches of outer curb: from, to (counterclockwise along the outline)
    for r in R: b+=i4(len(r['yields']))+b''.join(f(*q) for q in r['yields'])     # yield signs: foot x,z, the way the face looks x,z
    for r in R:     # and where an outer curb runs on along an arm, past the ring's own pavement: points along the arm's edge
        for k in range(len(r['curbs'])): o=r['curbs_on'].get(str(k),[]); b+=i4(len(o))+b''.join(f(*q) for q in o)
    for r in R:     # outer curbs point by point (land on the right): lawn, walk; x, z, height 0..1, road's edge to walk, 1 = goes to the edge of the road as built. Then the walks that leave the curb for a crossing
        b+=i4(len(r['lines']))
        for q in r['lines']: b+=f(q['lawn'],q['walk'])+struct.pack('<BB',*q.get('ends',(0,0)))+i4(len(q['p']))+b''.join(f(*v[:4])+struct.pack('<B',int(v[4])) for v in q['p'])
        b+=i4(len(r['paths']))
        for q in r['paths']: b+=f(q['side'])+struct.pack('<BB',q['walk0'],q['walk1'])+i4(len(q['p']))+b''.join(f(*v) for v in q['p'])
    open(sys.argv[1],'wb').write(b); print(len(b),'bytes')
