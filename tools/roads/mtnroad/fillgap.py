# closes the gaps between pavement and gutter in a finished brock_wide.json: a strip in the pavement's own part, on the heights and in the
# texture of the surfaces round it. Nothing that is there moves.   fillgap.py <in> <out>
import sys,json,numpy as np,shapely
from shapely.geometry import Point,Polygon
from edgecheck import load,gaps,where,polys
f,o=sys.argv[1:3]; raw=open(f,encoding='utf-8').read(); d,T,M,I=load(f); U,D,G=gaps(T,M)
A=shapely.union_all(polys(T,M=='asphalt')); B=shapely.union_all(polys(T,M=='gutter')); done=0
for g in G:
    if A.distance(g)>.002 or B.distance(g)>.002: continue          # only what lies between the two
    whole=[h for h in getattr(D,'geoms',[D]) if h.intersects(g)]; h=max(whole,key=lambda x:x.area); h=max(getattr(h,'geoms',[h]),key=lambda x:x.area)
    # the slit out to where it closes, and 1 cm under both neighbours' edges... no: edge to edge, so that nothing overlaps and flickers
    ring=[p for p in h.exterior.coords[:-1]]
    near=[k for k in range(len(T)) if M[k] in ('asphalt','gutter') and np.hypot(*(T[k][:,[0,2]].mean(0)-np.array(h.centroid.coords[0])))<12]
    V=np.concatenate([T[k] for k in near])
    def corner(x,z):
        # the neighbours' own corner where there is one (no crack), else the height on the nearest edge of theirs
        e=np.hypot(V[:,0]-x,V[:,2]-z); j=e.argmin()
        if e[j]<.004: return V[j].copy()
        best=(9,None)
        for k in near:
            q=T[k]
            for a in range(3):
                p,r=q[a],q[(a+1)%3]; s=r-p; L=s[0]**2+s[2]**2
                if L<1e-12: continue
                u=min(1,max(0,((x-p[0])*s[0]+(z-p[2])*s[2])/L)); c=p+u*s; e2=np.hypot(c[0]-x,c[2]-z)
                if e2<best[0]: best=(e2,c)
        return np.array(best[1])
    P=[]
    for x,z in ring:
        c=corner(x,z)
        if not P or np.hypot(*(c-P[-1])[[0,2]])>.002: P.append(c)
    if np.hypot(*(P[0]-P[-1])[[0,2]])<.002: P.pop()
    P=np.array(P); poly=Polygon(P[:,[0,2]]); assert poly.is_valid,'outline crosses itself'
    tri=[t for t in shapely.constrained_delaunay_triangles(poly).geoms]; part=None; bd=9
    for k in near:
        if M[k]!='asphalt': continue
        e=Polygon(T[k][:,[0,2]]).distance(poly)
        if e<bd: bd,part,kk=e,d['parts'][I[k][0]],k
    # the pavement's texture goes on: the map (x,z) -> (u,v) of the pavement triangle next to it
    t0=part['t'][3*I[kk][1]:3*I[kk][1]+3]; X=np.array([[part['v'][3*i],part['v'][3*i+2],1] for i in t0]); Q=np.array([part['u'][2*i:2*i+2] for i in t0]); F=np.linalg.solve(X,Q)
    base=len(part['v'])//3; w=bool(part['w']) and len(part['w'])==base
    for p in P: part['v']+= [round(float(c),4) for c in p]; part['u']+= [round(float(c),4) for c in np.array([p[0],p[2],1])@F]; part['w']+= [0.0] if w else []
    n0=np.array(part['t'][:3]); q=np.array(part['v']).reshape(-1,3); up=np.sign(np.cross(q[n0[1]]-q[n0[0]],q[n0[2]]-q[n0[0]])[1])
    for t in tri:
        i=[int(np.hypot(P[:,0]-x,P[:,2]-z).argmin()) for x,z in t.exterior.coords[:3]]
        s=np.sign(np.cross(P[i[1]]-P[i[0]],P[i[2]]-P[i[0]])[1]); part['t']+=[base+a for a in (i if s==up else [i[0],i[2],i[1]])]
    done+=1; print('closed at %d m, %+.1f m: %d corners, %d triangles, %.3f m2, heights %.3f to %.3f'%(*where(*h.centroid.coords[0]),len(P),len(tri),poly.area,P[:,1].min(),P[:,1].max()),'up',up)
sep=(',',':') if '": ' not in raw[:400] else None; json.dump(d,open(o,'w',encoding='utf-8',newline=''),separators=sep) if sep else json.dump(d,open(o,'w',encoding='utf-8',newline=''))
print('closed',done,'| file',len(raw),'->',len(open(o,encoding='utf-8').read()))
