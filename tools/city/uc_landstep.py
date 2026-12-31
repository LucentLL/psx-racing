# uc/landstep.py TILES x0,z0,x1,z1 [min m] : edges of the sidewalk and landing slabs (slot 96) whose top stands more than min above the ground 0.3 m outside of them, joined to places
import sys,os,numpy as np,shapely; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from shapely.geometry import Polygon; from shapely.ops import unary_union
TL=sys.argv[1]; x0,z0,x1,z1=map(float,sys.argv[2].split(',')); mn=float(sys.argv[3]) if len(sys.argv)>3 else .12; W=[]; G=[]
for tx in range(int((x0-50)//256),int((x1+50)//256)+1):
    for tz in range(int((z0-50)//256),int((z1+50)//256)+1):
        f=os.path.join(TL,'t%d_%d.bin'%(tx,tz))
        if not os.path.exists(f): continue
        M,sl=seat.tile(f)
        for mi in(0,1,3,5):
            if M[mi] is None: continue
            T,S=M[mi][:2]; c=T.mean(1); m=(c[:,0]>x0-5)&(c[:,0]<x1+5)&(c[:,2]>z0-5)&(c[:,2]<z1+5); T,S=T[m],S[m]; n=np.abs(np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0])[:,1]); k=n>1e-5; T,S=T[k],S[k]; slot=np.array(sl[0])[S] if mi==0 else np.full(len(S),-mi); G.append(T); W.append(T[slot==96])
G=np.concatenate(G); W=np.concatenate(W); tg=shapely.STRtree([shapely.box(*t[:,[0,2]].min(0),*t[:,[0,2]].max(0)) for t in G])
def tops(x,z):
    o=[]
    for i in tg.query(shapely.Point(x,z)):
        a,b,c=G[i]; D=(b[0]-a[0])*(c[2]-a[2])-(c[0]-a[0])*(b[2]-a[2]); u=((x-a[0])*(c[2]-a[2])-(c[0]-a[0])*(z-a[2]))/D; w=((b[0]-a[0])*(z-a[2])-(x-a[0])*(b[2]-a[2]))/D
        if u>=-1e-6 and w>=-1e-6 and u+w<=1.000001: o.append(a[1]+u*(b[1]-a[1])+w*(c[1]-a[1]))
    return o
E={}
for t in W:
    for a,b in((0,1),(1,2),(2,0)): k=tuple(sorted((tuple(np.round(t[a],2)),tuple(np.round(t[b],2))))); E.setdefault(k,[]).append(t)
P=[]
for (a,b),ts in E.items():
    if len(ts)>1: continue
    a,b=np.array(a),np.array(b); L=np.hypot(b[0]-a[0],b[2]-a[2])
    if L<.15: continue
    n=np.array([b[2]-a[2],-(b[0]-a[0])])/L; c=ts[0].mean(0); m=(a+b)/2
    if (c[[0,2]]-m[[0,2]])@n>0: n=-n
    for q in np.arange(.25,L,.5) if L>.5 else [L/2]:
        p=a+(b-a)*q/L; g=tops(p[0]+.3*n[0],p[2]+.3*n[1]); g=[y for y in g if y<p[1]+.6]
        d=p[1]-max(g) if g else 9
        if d>mn and x0<p[0]<x1 and z0<p[2]<z1: P.append((p[0],p[2],d))
if P:
    P=np.array(P); u=unary_union([shapely.Point(x,z).buffer(1.) for x,z,_ in P])
    for g in sorted(getattr(u,'geoms',[u]),key=lambda g:-g.area): m=[g.covers(shapely.Point(x,z)) for x,z,_ in P]; print('  (%.1f, %.1f) %d points, step %.2f to %.2f m'%(*P[m][:,:2].mean(0),sum(m),P[m][:,2].min(),P[m][:,2].max()))
print(len(P),'points with a step over %.2f m'%mn)
