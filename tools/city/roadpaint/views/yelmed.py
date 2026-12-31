# yellow profile lines of the side streets that lie on an island of the photo (MEDIANS' outlines): how far in, metres
import sys; sys.path[:0]=['.']; import json,street as St,numpy as np
c=St.City('u12/Assets/PSXRacing/Resources/charlotte_city.bytes'); l=St.Lanes('lap9a/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'); R,_=St.rules(l); J=json.load(open('C:/Users/mcgee/PSXWork/batch1/from_medians/islands_photo.json'))
Q=J if isinstance(J,list) else J.get('islands') or list(J.values()); print(type(J),len(Q),str(Q[0])[:200])
def poly(q):
    for k in('pts','ring','poly','outline','points','xz'):
        if isinstance(q,dict) and k in q: return np.array(q[k],float)[:,:2]
    return np.array(q,float)[:,:2] if not isinstance(q,dict) else None
PP=[(q.get('name') or q.get('id') if isinstance(q,dict) else i,poly(q)) for i,q in enumerate(Q)]; PP=[(n,p) for n,p in PP if p is not None and len(p)>2]
def inside(P,p): a,b=P,np.roll(P,-1,0); k=((a[:,1]>p[1])!=(b[:,1]>p[1])); x=a[k,0]+(p[1]-a[k,1])*(b[k,0]-a[k,0])/(b[k,1]-a[k,1]); return (x>p[0]).sum()%2==1
def dist(P,p): a,b=P,np.roll(P,-1,0); d=b-a; t=np.clip(((p-a)*d).sum(1)/np.maximum(1e-9,(d*d).sum(1)),0,1); return np.hypot(*(a+d*t[:,None]-p).T).min()
from collections import defaultdict; H=defaultdict(list)
for i in sorted({r[0] for r in R if r[3]==36 and r[1] in(3,6)}):
    P=np.array(c.P[i],float)[:,:2]; G=defaultdict(list)
    for r in R:
        if r[0]==i and r[3]==36 and r[1] in(3,6): G[r[1],r[2]].append((r[4],r[5]))
    for g,v in G.items():
        v.sort(); s=[q[0] for q in v]; y=[q[1] for q in v]
        for t in np.arange(s[0],s[-1]+.01,1.):
            q=St.at(P,[t])[0]; T=np.array(St.tan(P,t)); p=q+np.array([-T[1],T[0]])*np.interp(t,s,y)
            for n,ring in PP:
                if abs(ring[:,0].mean()-p[0])<200 and inside(ring,p):
                    d=dist(ring,p)
                    if d>.25: H[i,g].append((t,d,n))
for (i,g),v in H.items(): print(i,c.E[i]['name'],g,'from %.0f to %.0f'%(v[0][0],v[-1][0]),len(v),'m, deepest %.1f ft'%(max(q[1] for q in v)/.3048),'island',v[0][2])
