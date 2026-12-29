# stalls.py CITY TRACEDIR OUT.json : the marks between parking places of all .px files -> the places themselves (one car each), per street piece and side
import sys,re,os,json; CT,D,OUT=sys.argv[1:4]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import paintzones as Z,glob
c=City(CT); ZJ=json.load(open(D+'/zones.json')); M=[]
for f in sorted(glob.glob('b1px/*.px')):
    S=None
    for l in open(f):
        w=l.split('#')[0].split()
        if not w: continue
        if w[0]=='sheet':
            if w[2]=='m': S=(w[1],'u',None,0,0,1,0)
            else: a=[float(x) for x in w[3:]]; S=(w[1],w[2],a[0],a[1],a[2],a[3],a[4] if len(a)>4 else 0)
            continue
        if w[0]!='PT': continue
        def uv(p):
            z,ax,s0,mid,half,k,y0=S; x,y=map(float,p.split(','))
            if s0 is None: return (x,y)
            y-=y0; H=int(2*half*k); r=int(y//(H+8)); y-=r*(H+8); s=s0+70*r+x/k; t=(H/2-y)/k
            return (s,mid+t) if ax=='u' else (mid-t,s)
        P=[uv(q) for q in w[1:] if re.match(r'^-?[\d.]+,-?[\d.]+$',q)]; o=dict(q.split('=') for q in w[1:] if '=' in q); n=int(o.get('n',1)); ln=float(o.get('len',0.8)); arm=o.get('arm','')
        if n>1: P=[tuple(np.array(P[0])+(np.array(P[-1])-np.array(P[0]))*i/(n-1)) for i in range(n)]
        for p in P: O,d,nn=Z.frame(S[0]); M.append((S[0],p,ln,arm,O+p[0]*d+p[1]*nn,d,nn))
print(len(M),'marks'); json.dump([(z,list(map(float,p)),ln,arm,list(map(float,X))) for z,p,ln,arm,X,_,_ in M],open(OUT,'w'))
from collections import defaultdict; G=defaultdict(list)
for z,p,ln,arm,X,d,nn in M:
    best=None
    for i,Q in enumerate(c.P):
        if np.abs(Q-X).min(0).max()>400 or (Q.min(0)-15>X).any() or (Q.max(0)+15<X).any(): continue
        s=near(Q,X); y=off(Q,X); q=at(Q,[s])[0]; t=tan(Q,s)
        if np.hypot(*(q-X))<12 and abs(t@d)>.8 and (best is None or np.hypot(*(q-X))<best[0]): best=(np.hypot(*(q-X)),i,s,y)
    if best: G[(best[1],'left' if best[3]>0 else 'right')].append((round(best[2],1),round(best[3],1),z,arm))
for (i,sd),v in sorted(G.items(),key=lambda t:t[1][0][2]): v.sort(); print(i,c.E[i]['name'],sd,'L%.0f'%cum(c.P[i])[-1],'marks',len(v),'s',[q[0] for q in v],'v %.1f'%np.mean([q[1] for q in v]),v[0][2])
