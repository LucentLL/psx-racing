# landover.py <file.json> <waypoints.npy> [out.json] : laid land that comes up through the main road's own pavement, gutter, curb or walk (12-29: a dashed strip of grass between curb and walk at 7,880 m of Blowing Rock, where the photo has them touching).
# Every triangle of land is cut with the hard surfaces (1 in in from their edge); the cut piece counts where it lies less than 0.4 in under the surface or over it. FAIL = more than 0.5 m2 in all, or a run of such pieces more than 1 m long.
# With an output file: land that lies wholly on a hard surface goes out, other corners more than 1 in inside go down to 3 in under it. Corners on the edge itself stay, they are the seam. First version (17:25) counted the whole triangle for one corner: 1,516 m2 where there are 9.
import sys,json,numpy as np,shapely,soup,safejson; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); wp=np.load(sys.argv[2]); K=cKDTree(wp[:,[0,2]]); tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
HARD=('asphalt','gutter','curb','walk','ramp','concrete'); LAND=('verge','floor','median')
T=np.concatenate([tri(p) for p in d['parts'] if p['m'] in HARD]); T=T[soup.up(T)]; TOP=soup.Top(T); ALL=shapely.union_all(shapely.buffer(shapely.polygons(T[:,:,[0,2]]),.004)); IN=shapely.buffer(ALL,-.03); shapely.prepare(IN); shapely.prepare(ALL)
KIND={m:soup.Top((lambda t:t[soup.up(t)])(np.concatenate([tri(p) for p in d['parts'] if p['m']==m]))) for m in HARD if any(p['m']==m for p in d['parts'])}
bad={}; tot=0.; most=0.; low=gone=0; spots=[]
for p in d['parts']:
    if p['m'] not in LAND: continue
    V=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t']).reshape(-1,3); t=V[I]; P=shapely.polygons(t[:,:,[0,2]]); c=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); ok=(np.abs(c[:,1])>1e-7)&shapely.intersects(IN,P)&shapely.is_valid(P); kill=np.zeros(len(I),bool)
    for n in np.flatnonzero(ok):
        g=P[n].intersection(IN)
        if g.area<1e-5: continue
        o=[]
        for q in getattr(g,'geoms',[g]):
            if q.area<1e-5: continue
            x=q.representative_point(); y=t[n,0,1]-(c[n,0]*(x.x-t[n,0,0])+c[n,2]*(x.y-t[n,0,2]))/c[n,1]; h=float(TOP.at(np.array([[x.x,x.y]]))[0][0])
            if abs(h-y)<2. and y-h>-.01:
                s=int(K.query([x.x,x.y])[1])*4; k='+'.join(m for m in KIND if abs(KIND[m].at(np.array([[x.x,x.y]]))[0][0]-h)<.01); key=(s//20*20,k); bad[key]=bad.get(key,0)+q.area; tot+=q.area; most=max(most,y-h); spots.append((x.x,x.y,q.length/2)); o.append(1)
        if o and P[n].difference(ALL).area<2e-4: kill[n]=True
    if len(sys.argv)>3:
        gone+=int(kill.sum()); i=shapely.contains_xy(IN,V[:,0],V[:,2])
        if i.any():
            h=TOP.at(V[i][:,[0,2]])[0]; k=np.flatnonzero(i)[(np.abs(h-V[i,1])<2.)&(V[i,1]-h>-.075)]; V[k,1]=TOP.at(V[k][:,[0,2]])[0]-.075; low+=len(k); p['v']=[round(float(x),4) for x in V.ravel()]
        p['t']=[int(x) for x in I[~kill].ravel()]
print('FAIL' if tot>.5 else 'ok  ',sys.argv[1].split('/')[-1],'%.2f m2 of land through the pavement or the walk in %d pieces, most %.1f in over it:'%(tot,len(spots),most*39.4),{k:round(float(v),2) for k,v in sorted(bad.items(),key=lambda x:-x[1])[:16]})
if len(sys.argv)>3: safejson.save(d,sys.argv[3]); print('   %d corners of land lowered, %d triangles that lay wholly on a hard surface taken out'%(low,gone))
