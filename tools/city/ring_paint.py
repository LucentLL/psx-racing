# ring_paint.py OUT.bytes IN.bytes READ.json : the paint of the roundabouts added to a paint plan (PPLN v1, tools/city/roadpaint). The plan IN keeps every place it has; rings go behind it.
#   READ.json {name: {"center": [x,z], "zone": [[x,z]..] (the ring's pavement, city), "more": [[[x,z]..]..] (stretches of its arms), "paint": [{"c": "w"|"y", "p": [[x,z]..], "w": width, "double": 1}..], "dash": [{"p": centers, "len": m, "w": m}..], "teeth": [{"a","b","n"}..],
#             "poly": [{"c","p"}..] (raw polygons: arrows, bars), "lanes": [[[x,z]..]..] in driving direction}}  meters from the center, x east, z north; read from the photo, shifted onto the survey
import sys,json,struct,math,numpy as np
from shapely.geometry import Polygon,LineString
from shapely.ops import unary_union
LINE=.12
def ccw(q): q=np.asarray(q,float); return q if Polygon(q).exterior.is_ccw else q[::-1]
def simplify(P,e=.008):
    k=[0,len(P)-1]
    def go(a,b):
        if b-a<2: return
        d=P[b]-P[a]; l=np.hypot(*d); q=P[a+1:b]-P[a]; r=np.abs(q[:,0]*d[1]-q[:,1]*d[0])/l if l>1e-9 else np.hypot(*q.T); i=int(r.argmax())
        if r[i]>e: k.append(a+1+i); go(a,a+1+i); go(a+1+i,b)
    go(0,len(P)-1); return P[sorted(set(k))]
def smooth(p,n=2):
    p=np.array(p,float)
    for _ in range(n): a=p[:-1]*.75+p[1:]*.25; b=p[:-1]*.25+p[1:]*.75; p=np.vstack([p[:1],np.stack([a,b],1).reshape(-1,2),p[-1:]])
    return p
def strips(P,h,col):
    P=simplify(np.asarray(P,float)); T=np.diff(P,axis=0); T/=np.hypot(*T.T)[:,None]; L=np.c_[-T[:,1],T[:,0]]; N=np.empty_like(P); N[0]=L[0]; N[-1]=L[-1]
    for i in range(1,len(P)-1): m=L[i-1]+L[i]; m/=np.hypot(*m); N[i]=m/max(.5,m@L[i])
    o=[]; s=0.
    for i in range(len(P)-1): a,b=P[i],P[i+1]; l=np.hypot(*(b-a)); o.append((col,np.array([a+N[i]*h,b+N[i+1]*h,b-N[i+1]*h,a-N[i]*h]),a,(b-a)/l,h,s)); s+=l
    return o
def shape(col,q):
    q=np.asarray(q,float); E=[(np.hypot(*(q[(i+1)%len(q)]-q[i])),i) for i in range(len(q))]; l,i=max(E); d=(q[(i+1)%len(q)]-q[i])/l; n=np.array([-d[1],d[0]]); r=(q-q[i])@n; m=(r.min()+r.max())/2; return (col,q,q[i]+n*m,d,max(.02,(r.max()-r.min())/2),0.)
def convex(z):
    """a region in upright slices: convex pieces"""
    g=Polygon(z).buffer(0); xs=sorted({round(x,3) for x,_ in g.exterior.coords}); X=[xs[0]]
    for x in xs[1:]:
        if x-X[-1]>.4: X.append(x)
    X[-1]=xs[-1]; o=[]; z0,z1=g.bounds[1]-1,g.bounds[3]+1
    from shapely.geometry import box
    for a,b in zip(X,X[1:]):
        c=g.intersection(box(a-.02,z0,b+.02,z1))   # the slices overlap by 4 cm: no hairline of the old paint between two of them
        for h in getattr(c,'geoms',[c]):
            if h.geom_type=='Polygon' and h.area>1e-3: h=h.convex_hull.simplify(.01); o.append(ccw(np.array(h.exterior.coords)[:-1]))
    return o
def ring(g):
    c=np.array(g['center']); S=[]; rel=lambda p:c+np.asarray(p,float); Zr=unary_union([Polygon(np.asarray(g['zone'])-c).buffer(0)]+[Polygon(z).buffer(.05) for z in g.get('more',[])]); Zr=Zr if Zr.geom_type=='Polygon' else max(Zr.geoms,key=lambda a:a.area)
    Zg=Zr.buffer(-.5,join_style='mitre')     # the gutter carries no crosswalk bar
    def add(L,Zr=Zr):
        for col,q,at,d,h,s in L:
            m=Polygon(q).buffer(0).intersection(Zr)
            for k in getattr(m,'geoms',[m]):
                if k.geom_type=='Polygon' and k.area>2e-4: S.append((col,ccw(rel(np.array(k.exterior.coords)[:-1])),rel(at),d,h,s/12.192))
    LN=[]
    for l in g['paint']:
        p=smooth(l['p']) if not l.get('sharp') else np.array(l['p'],float)
        for e in (0,-1):     # a line that ends within 8 m of a row runs on to it
            u=p[e]-p[1 if e==0 else -2]; u/=np.hypot(*u); far=p[e]+u*8.; x=LineString([p[e],far]).intersection(Zr.exterior)
            if l.get('on',True) and not x.is_empty and Zr.contains(Polygon([p[e]+[-.01,-.01],p[e]+[.01,-.01],p[e]+[0,.01]])) and max(abs(p[e]))>40: p=np.vstack([far,p]) if e==0 else np.vstack([p,far])
        if l.get('double'):     # two lines, .24 m from middle to middle
            t=np.gradient(p,axis=0); t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]*.12; add(strips(p+n,LINE/2,1)+strips(p-n,LINE/2,1))
        else: add(strips(p,l.get('w',LINE)/2,int(l['c']=='y')))
        LN.append(simplify(rel(p),.03))
    for l in g['dash']:
        p=np.array(l['p'],float); t=np.gradient(p,axis=0); t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]; a,h=l.get('len',1.1)/2,l.get('w',.3)/2
        for q,u,v in zip(p,t,n): add([shape(0,[q-u*a-v*h,q+u*a-v*h,q+u*a+v*h,q-u*a+v*h])])
    for l in g['teeth']:
        a,b=np.array(l['a'],float),np.array(l['b'],float); n=l['n']; d=(b-a)/np.hypot(*(b-a)); up=np.array(l['up'],float); up-=d*(up@d); up/=np.hypot(*up)
        for i in range(n): q=a+(b-a)*i/(n-1); w=l.get('w',.30); L=l.get('len',.85)/2; add([shape(0,[q-up*L-d*w,q-up*L+d*w,q+up*L])])
    for l in g['poly']: add([shape(int(l['c']=='y'),ccw(l['p']))],Zg)
    return convex(np.array(Zr.exterior.coords)+c),S,LN,[simplify(rel(smooth(p)),.02) for p in g.get('lanes',[])]
def read(b):
    assert b[:8]==struct.pack('<Ii',0x4E4C5050,1); at=8; out=[]
    for _ in range(2):
        n,=struct.unpack_from('<i',b,at); at+=4; a0=at
        for _ in range(n): at+=2+8*b[at]+24
        out.append((n,b[a0:at]))
    while at<len(b) or len(out)<5:     # lines, lanes, stop bars, and whatever a newer plan holds behind them
        if at>=len(b): out.append((0,b'')); continue
        n,=struct.unpack_from('<i',b,at); at+=4; a0=at
        for _ in range(n): at+=4+8*struct.unpack_from('<i',b,at)[0]
        out.append((n,b[a0:at]))
    assert at==len(b); return out
if __name__=='__main__':
    B=read(open(sys.argv[2],'rb').read()); add=[[0,b''] for _ in B]; f=lambda *v:struct.pack('<%df'%len(v),*[float(x) for x in v]); sh=lambda c,p,at,d,h,v:struct.pack('<BB',len(p),c)+b''.join(f(*q) for q in p)+f(*at,*d,h,v); cv=lambda X:struct.pack('<i',len(X))+np.asarray(X).astype('<f4').tobytes()
    for name,g in json.load(open(sys.argv[3])).items():
        Z,S,LN,TR=ring(g); print(name,'zone pieces',len(Z),'shapes',len(S),'white',sum(s[0]==0 for s in S),'yellow',sum(s[0]==1 for s in S),'lines',len(LN),'lanes',len(TR))
        for i,L in enumerate(([(0,p,p[0],np.array([1.,0.]),1.,0.) for p in Z],S)): add[i][0]+=len(L); add[i][1]+=b''.join(sh(*s) for s in L)
        for i,L in ((2,LN),(3,TR)): add[i][0]+=len(L); add[i][1]+=b''.join(cv(X) for X in L)
    b=struct.pack('<Ii',0x4E4C5050,1)
    for (n,x),(m,y) in zip(B,add): b+=struct.pack('<i',n+m)+x+y
    open(sys.argv[1],'wb').write(b); print('before',[n for n,_ in B],'after',[n+m for (n,_),(m,_) in zip(B,add)],len(b),'bytes')
