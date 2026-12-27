# curbdiff.py SIM [limit ft] : distance of the finished road's edge from every traced curb (curbs6.txt), every 2 m; rows over the limit; corners (GROUND's) within the last meters show as well
import sys,glob; S=sys.argv[1]; lim=float(sys.argv[2]) if len(sys.argv)>2 else 2.; sys.argv=['x']
import numpy as np, chain6 as K
from collections import defaultdict
from PIL import Image,ImageDraw
ROOT='C:/Users/mcgee/PSXWork/lanes145/gate/root6'
import struct
def islands(fn):
    b=open(fn,'rb').read(); p=8; nz,npc,ns=struct.unpack_from('<iii',b,p); p+=12+nz*20; out=[]
    for _ in range(npc):
        p+=8; kind=b[p]; p+=3; n=struct.unpack_from('<H',b,p)[0]; p+=2; V=[]
        for _ in range(n):
            f=b[p]; p+=1; V.append(struct.unpack_from('<ff',b,p)); p+=8+1+(20 if f&2 else 12)
        if kind!=3: out.append(np.array(V))
    return out
def opens(fn):
    b=open(fn,'rb').read(); n=struct.unpack_from('<Iii',b)[2]; k=b[12+32*n:]; return [np.array(struct.unpack_from('<8f',b,12+i*32)).reshape(4,2) for i in range(n) if i>=len(k) or k[i]!=2],0
import shapely
class Path:
    def __init__(s,q): s.g=shapely.Polygon(q).buffer(0); shapely.prepare(s.g)
    def contains_points(s,X): return shapely.contains_xy(s.g,X[:,0],X[:,1])
    def contains_point(s,w): return bool(shapely.contains_xy(s.g,w[0],w[1]))
IS=[(q.min(0),q.max(0),Path(q)) for q in islands(ROOT+'/CityPlan/charlotte_islandplan.bytes') if len(q)>2]; OP,rec=opens(ROOT+'/Assets/PSXRacing/Resources/charlotte_curbopen.bytes')
def isl(X):
    r=np.zeros(len(X),bool)
    for a,b,p in IS:
        if (X.max(0)>a).all() and (X.min(0)<b).all(): r|=p.contains_points(X)
    return r
def hull(q): c=q.mean(0); return c+(q-c)*(1+.6/np.hypot(*(q-c).T)[:,None])
OPP=[(q.min(0)-1,q.max(0)+1,Path(q[np.argsort(np.arctan2(*(q-q.mean(0)).T[::-1]))])) for q in map(hull,OP)]
T=np.concatenate([np.fromfile(f,'<f4').reshape(-1,3,3)[:,:,[0,2]].astype(float) for f in glob.glob(S+'/rd*.f32')]); lo=T.min(1); hi=T.max(1); CH=K.chains(); st=defaultdict(list); nop=[]; nnd=[]; q=20
for name,side,C in K.curbs():
    z,ids=CH[name]; _,P=K.chain(ids); L=K.Line(P); s=np.arange(C[0,0],C[-1,0]+.01,2.); o=np.interp(s,C[:,0],C[:,1]); sg=1 if side=='L' else -1
    for a,b in zip(s,o):
        w=L.world(np.array([a]),np.array([sg*b]))[0]; c,t=L.at(np.array([a])); n=np.array([-t[0,1],t[0,0]])*sg
        g=np.flatnonzero((lo<w+4.2).all(1)&(hi>w-4.2).all(1)); d=np.arange(-4,4.01,.1); X=w+d[:,None]*n
        if not len(g): st[z,name+side].append((a,np.nan)); continue
        q0=T[g]; e=np.roll(q0,-1,1)-q0; r=X[:,None,None]-q0[None]; cr=e[None,...,0]*r[...,1]-e[None,...,1]*r[...,0]; ins=((cr>-1e-3).all(2)|(cr<1e-3).all(2)).any(1)
        ins&=~isl(X); k=np.flatnonzero(~ins); on=ins[40]
        if any((w>a).all() and (w<b).all() and p.contains_point(w) for a,b,p in OPP): st[z,name+side].append((a,np.nan)); nop.append(1); continue
        if not ins.any(): st[z,name+side].append((a,np.nan)); nnd.append((name,side,round(a))); continue
        if on: k=k[k>40]; v=d[k[0]]-.05 if len(k) else 4.
        else: k=np.flatnonzero(ins); k=k[k<40]; v=d[k[-1]]+.05 if len(k) else -4.
        st[z,name+side].append((a,v/.3048))
allv=[]
for (z,n),v in st.items():
    v=np.array(v); m=v[~np.isnan(v[:,1])]; allv+=list(abs(m[:,1])); bad=m[abs(m[:,1])>lim]
    print('%s %-6s %3d points, within 1 ft %3.0f %%, 2 ft %3.0f %%%s'%(z,n,len(m),100*(abs(m[:,1])<=1).mean() if len(m) else 0,100*(abs(m[:,1])<=2).mean() if len(m) else 0,(', worst %+.1f ft'%m[abs(m[:,1]).argmax(),1] if len(m) else '') if not len(bad) else '   over: '+' '.join('%.0f:%+.1f'%tuple(x) for x in bad[:9])))
print('at driveways and openings, not counted: %d; no road drawn there (tile edge): %d'%(len(nop),len(nnd)),nnd[:6]); allv=np.array(allv); print('ALL %d points, within 1 ft %.1f %%, 2 ft %.1f %%, worst %.1f ft'%(len(allv),100*(allv<=1).mean(),100*(allv<=2).mean(),allv.max()))
