# uc/owwalk.py DATA_IN LAYTMP PIECES : sidewalk and planting strip along a traced road, from the survey's own walk and pavement polygons, measured out from the surveyed curb
import sys,struct,collections,numpy as np,shapely,importlib.util as iu; sys.path[:0]=['uc','.']; import streetfile as F; from streetfile import at,cum; from shapely.geometry import LineString,Point
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/pc152/trace/survey.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV)
k=F.Kit(sys.argv[1]); PC=[int(x) for x in sys.argv[3].split(',')]; A=np.vstack([k.P[e] for e in PC]); x0,z0=A.min(0)-60; x1,z1=A.max(0)+60
rw=SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',x0,z0,x1,z1,('subtheme',)); print(collections.Counter(s for g,s in rw)); U=shapely.union_all([g for g,s in rw if s=='Edge-of-Pavement']).buffer(.05).buffer(-.05); W=shapely.union_all([g for g,s in rw if 'alk' in s])
def med(v,w):   # nearest known values into openings of at most 40 m, then the middle of three
    v=list(v); n=len(v); o=v[:]
    for i in range(n):
        if v[i][1]<=0:
            a=next((j for j in range(i-1,max(-1,i-5),-1) if v[j][1]>0),None); b=next((j for j in range(i+1,min(n,i+5)) if v[j][1]>0),None)
            if a is not None and b is not None and b-a<=5: o[i]=v[a] if i-a<=b-i else v[b]
            elif (a is not None and i-a<=2 and b is None) or (b is not None and b-i<=2 and a is None): o[i]=v[a if a is not None else b]
    return [tuple(sorted(o[max(0,i-1):i+2],key=lambda q:q[0])[len(o[max(0,i-1):i+2])//2]) if o[i][1]>0 and all(q[1]>0 for q in o[max(0,i-1):i+2]) else o[i] for i in range(n)]
CURB=len(sys.argv)>4   # (4th argument) the road has a curb on the photo all along: a side without a walk keeps the curb alone
def curbside(e,lone): return (CURB and not lone,CURB)
for e in PC:
    n,s0,b,p=k.strip[e]; P=k.P[e]; L=k.L(e); R=[[],[]]
    for i in range(n):
        s=min(max(s0+10*i,.5),L-.5); c,u,v=[np.array(at(P,q)) for q in(s,min(s+1,L),max(s-1,0))]; t=(u-v)/np.hypot(*(u-v)); m=np.array([-t[1],t[0]])
        for sd,sg in((0,1),(1,-1)):
            g=LineString([c,c+sg*m*30]); r=g.intersection(U); r=[q for q in getattr(r,'geoms',[r]) if q.geom_type=='LineString' and q.distance(Point(c))<.6]
            if not r: R[sd].append((0.,0.)); continue
            ed=max(np.hypot(*(np.array(q)-c)) for h in r for q in h.coords); w=LineString([c+sg*m*(ed-.3),c+sg*m*(ed+12.)]).intersection(W); w=[sorted(np.hypot(*(np.array(q)-c))-ed for q in h.coords) for h in getattr(w,'geoms',[w]) if h.geom_type=='LineString' and h.length>.5]
            if not w or ed>14: R[sd].append((0.,0.)); continue
            a_,b_=min(w); R[sd].append((max(0.,round(a_,1)) if a_>.6 else 0.,round(min(3.,b_-max(a_,0)),1)))
    lone=bool(k.E[e][4]&2) and k.E[e][3]>=3
    if lone: R[0]=[(0.,0.)]*n
    R=[med(r,None) for r in R]; q=b''.join(bytes(int(round(10*v)) for v in(R[0][i][0],R[1][i][0],R[0][i][1],R[1][i][1])) for i in range(n)); k.strip[e]=(n,s0,q,p); wd=[float(np.median([x[1] for x in r if x[1]>0])) if any(x[1]>0 for x in r) else 0. for r in R]
    cu=curbside(e,lone); k.walk[e]=struct.pack('<HfbbBB',n,s0,int(wd[0]>0 or cu[0]),int(wd[1]>0 or cu[1]),int(round(10*wd[0])),int(round(10*wd[1])))+b''.join(bytes((int(round(10*R[0][i][1])),int(round(10*R[1][i][1])))) for i in range(n)); print(e,'left',R[0][::3],'right',R[1][::3])
k.save(sys.argv[2],[])
