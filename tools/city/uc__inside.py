import sys,numpy as np; sys.path[:0]=['uc','.']; import streetfile as F, olblock as O; from shapely.geometry import Polygon,LineString
import shapely
D=sys.argv[1]; W=set(map(int,sys.argv[2].split(','))) if len(sys.argv)>2 else None
k=F.Kit(D); B=O.read(D+'/CityPlan/charlotte_outlines.bytes')[1]; B=[b for b in B if (b['own'] in W if W else True)]
if len(sys.argv)<4: print(B[0].keys(),{q:str(v)[:160] for q,v in B[0].items()})
L=[LineString(np.array(k.P[e])) if len(k.P[e])>1 and np.isfinite(np.array(k.P[e])).all() else None for e in range(len(k.E))]; T=shapely.STRtree([l if l is not None else LineString([(9e9,9e9),(9e9+1,9e9)]) for l in L])
for b in B:
    P=Polygon(b['ring']).buffer(0); ins=set(b.get('inside',[])); rows={r[0] for r in b['arms']}
    for e in T.query(P):
        i=L[e].intersection(P).length
        if i>.6*L[e].length or i>25: print(b['own'],e,k.names[k.E[e][2]],'L %.0f inside %.0f'%(L[e].length,i),k.E[e][:2],'IN' if e in ins else 'row' if e in rows else 'UNKNOWN', 'node member' if set(k.E[e][:2])&set(b['members']) else 'NO MEMBER NODE')
