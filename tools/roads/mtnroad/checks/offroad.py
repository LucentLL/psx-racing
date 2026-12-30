# offroad.py <in.json> <out.json> : no laid land inside a side road's own band. Scraps of old land lay on the road (6,328 m, 10 m out: 3.5 in over it, 12-29), with a closing face hanging from their edge.
# Every triangle of verge/floor is cut exactly along the band (the road's width less 4 in on each side); what lies outside keeps its heights, picture places and weights.
import json,sys,numpy as np,shapely,safejson
d=json.load(open(sys.argv[1])); B=[shapely.LineString(np.array(r['xz'],float).reshape(-1,2)).buffer(r['w']/2-.10,cap_style='flat') for r in d['roads']]; RW=shapely.union_all(B); shapely.prepare(RW); cut=n1=0; gone=0.
for p in d['parts']:
    if p['m'] not in('verge','floor') or not len(p['t']): continue
    V=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t'],int).reshape(-1,3); U=np.array(p['u'],float).reshape(-1,2); w=np.array(p['w'],float) if len(p.get('w') or ()) else None
    Pg=shapely.polygons(V[I][:,:,[0,2]]); hit=np.flatnonzero(shapely.intersects(RW,Pg)); kill=np.zeros(len(I),bool); nv,nu,nw,nt=[],[],[],[]
    for n in hit:
        r=Pg[n].difference(RW)
        if r.area>Pg[n].area-1e-5: continue
        a3=V[I[n]]; A=np.array([a3[1]-a3[0],a3[2]-a3[0]])[:,[0,2]].T
        if abs(np.linalg.det(A))<1e-9: continue
        kill[n]=True; cut+=1; gone+=Pg[n].area-r.area; Mi=np.linalg.inv(A)
        for g in getattr(r,'geoms',[r]):
            if g.geom_type!='Polygon' or g.area<4e-4: continue
            for q in shapely.constrained_delaunay_triangles(g).geoms:
                if q.area<1e-5: continue
                z=np.array(q.exterior.coords)[:3]
                if (z[1,0]-z[0,0])*(z[2,1]-z[0,1])-(z[1,1]-z[0,1])*(z[2,0]-z[0,0])>0: z=z[::-1]
                f=(Mi@(z-a3[0][[0,2]]).T).T; f=np.c_[1-f.sum(1),f]; b0=len(V)+len(nv); nv+=list(f@a3); nu+=list(f@U[I[n]]); nt+=[b0,b0+1,b0+2]; n1+=1
                if w is not None: nw+=list(f@w[I[n]])
    if not kill.any(): continue
    p['t']=[int(x) for x in I[~kill].ravel()]+nt
    if nv:
        p['v']=[round(float(x),4) for x in np.r_[V.ravel(),np.ravel(nv)]]; p['u']=[round(float(x),4) for x in np.r_[U.ravel(),np.ravel(nu)]]
        if w is not None: p['w']=[round(float(x),4) for x in np.r_[w,nw]]
print('%.1f m2 of laid land taken off %d side roads: %d triangles cut, %d laid again beside them'%(gone,len(B),cut,n1)); safejson.save(d,sys.argv[2])
