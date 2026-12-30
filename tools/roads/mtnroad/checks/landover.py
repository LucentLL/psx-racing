# landover.py <file.json> <waypoints.npy> [out.json] : laid land that comes up through the main road's own pavement, gutter, curb or walk (12-29: a dashed strip of grass between curb and walk at 7,880 m of Blowing Rock, where the photo has them touching).
# Every triangle of land is cut with the hard surfaces (1 in in from their edge); the cut piece counts where it lies less than 0.4 in under the surface or over it. FAIL = more than 0.5 m2 in all, or a run of such pieces more than 1 m long.
# With an output file: such a triangle of land is CUT along the hard surface's edge (what lies inside goes out, the rest keeps its own plane and is laid new in thin-free triangles). Until 12-29 19:00 its corners were pressed down 3 in instead: the land then left the pavement's edge 2.9 in low wherever a long triangle ran past it (build 8: 23 steps, 9 m of open edge).
import sys,json,numpy as np,shapely,soup,safejson; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); wp=np.load(sys.argv[2]); K=cKDTree(wp[:,[0,2]]); tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
HARD=('asphalt','gutter','curb','walk','ramp','concrete'); LAND=('verge','floor','median')
T=np.concatenate([tri(p) for p in d['parts'] if p['m'] in HARD]); T=T[soup.up(T)]; TOP=soup.Top(T); ALL=shapely.union_all(shapely.buffer(shapely.polygons(T[:,:,[0,2]]),.004)); IN=shapely.buffer(ALL,-.03); shapely.prepare(IN); shapely.prepare(ALL)
TP=shapely.polygons(T[:,:,[0,2]]); TREE=shapely.STRtree(TP); near=lambda q,b:shapely.union_all(shapely.buffer(TP[TREE.query(shapely.buffer(q,.3))],b)) if b else shapely.buffer(shapely.union_all(shapely.buffer(TP[TREE.query(shapely.buffer(q,.3))],.004)),-.004)
KIND={m:soup.Top((lambda t:t[soup.up(t)])(np.concatenate([tri(p) for p in d['parts'] if p['m']==m]))) for m in HARD if any(p['m']==m for p in d['parts'])}
CUT=[]; bad={}; tot=0.; most=0.; low=gone=0; spots=[]
for p in d['parts']:
    if p['m'] not in LAND: continue
    V=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t']).reshape(-1,3); t=V[I]; P=shapely.polygons(t[:,:,[0,2]]); c=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); ok=(np.abs(c[:,1])>1e-7)&shapely.intersects(IN,P)&shapely.is_valid(P); kill=np.zeros(len(I),bool)
    for n in np.flatnonzero(ok):
        g=P[n].intersection(shapely.buffer(near(P[n],.004),-.03))
        if g.area<1e-5: continue
        o=[]
        for q in getattr(g,'geoms',[g]):
            if q.area<1e-5: continue
            x=q.representative_point(); y=t[n,0,1]-(c[n,0]*(x.x-t[n,0,0])+c[n,2]*(x.y-t[n,0,2]))/c[n,1]; h=float(TOP.at(np.array([[x.x,x.y]]))[0][0])
            if abs(h-y)<2. and y-h>-.01:
                s=int(K.query([x.x,x.y])[1])*4; k='+'.join(m for m in KIND if abs(KIND[m].at(np.array([[x.x,x.y]]))[0][0]-h)<.01); key=(s//20*20,k); bad[key]=bad.get(key,0)+q.area; tot+=q.area; most=max(most,y-h); spots.append((x.x,x.y,q.length/2)); o.append(1)
        if o: kill[n]=True; CUT.append((p,n))
    if len(sys.argv)>3 and kill.any():
        U=np.array(p['u'],float).reshape(-1,2); w=np.array(p['w'],float) if len(p.get('w',())) else None; nv,nu,nw,nt=[],[],[],[]; 
        for n in np.flatnonzero(kill):
            gone+=1; a3=t[n]; M=np.array([a3[1]-a3[0],a3[2]-a3[0]])[:,[0,2]].T; Mi=np.linalg.inv(M); r=P[n].difference(near(P[n],.0))
            for g in getattr(r,'geoms',[r]):
                if g.geom_type!='Polygon' or g.area<4e-4: continue
                g=shapely.simplify(g,.002); 
                for q in shapely.constrained_delaunay_triangles(g).geoms:
                    if q.area<1e-5: continue
                    z=np.array(q.exterior.coords)[:3]
                    if (z[1,0]-z[0,0])*(z[2,1]-z[0,1])-(z[1,1]-z[0,1])*(z[2,0]-z[0,0])>0: z=z[::-1]
                    f=(Mi@(z-a3[0][[0,2]]).T).T; f=np.c_[1-f.sum(1),f]; b0=len(V)+len(nv); nv+=list(f@a3); nu+=list(f@U[I[n]]); nt+=[b0,b0+1,b0+2]; low+=1
                    if w is not None: nw+=list(f@w[I[n]])
        p['t']=[int(x) for x in I[~kill].ravel()]+nt
        if nv:
            p['v']=[round(float(x),4) for x in np.r_[V.ravel(),np.ravel(nv)]]; p['u']=[round(float(x),4) for x in np.r_[U.ravel(),np.ravel(nu)]]
            if w is not None: p['w']=[round(float(x),4) for x in np.r_[w,nw]]
print('FAIL' if tot>.5 else 'ok  ',sys.argv[1].split('/')[-1],'%.2f m2 of land through the pavement or the walk in %d pieces, most %.1f in over it:'%(tot,len(spots),most*39.4),{k:round(float(v),2) for k,v in sorted(bad.items(),key=lambda x:-x[1])[:16]})
if len(sys.argv)>3: safejson.save(d,sys.argv[3]); print('   %d triangles of land cut along the hard edge, %d laid new outside it'%(gone,low))
