# lineedge.py <file.json> <waypoints.npy> [out.json] : an edge line that touches the gutter (or the grass) shows as a row of teeth, because the gutter covers it. FAIL = more than 1 m of line within 1 in of a gutter or outside the asphalt; with an output file every such stretch is moved onto the asphalt, 3 in clear of its edge (both sides of the line together, 10 in at most)
import sys,json,numpy as np,shapely,safejson; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); wp=np.load(sys.argv[2]); K=cKDTree(wp[:,[0,2]]); tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
A=shapely.union_all(shapely.buffer(shapely.polygons(np.concatenate([tri(p) for p in d['parts'] if p['m']=='asphalt'])[:,:,[0,2]]),.01)); B=shapely.buffer(A,-.025); shapely.prepare(B); import soup; TA=soup.Top((lambda T:T[soup.up(T)])(np.concatenate([tri(p) for p in d['parts'] if p['m']=='asphalt']))); IN=shapely.buffer(A,-.075); shapely.prepare(IN); bad={}; tot=0.; mv=0; big=0.
for p in d['parts']:
    if p['m']!='white': continue
    V=np.array(p['v'],float).reshape(-1,3); T=V[np.array(p['t'])].reshape(-1,3,3); a=np.linalg.norm(np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]),axis=1)/2; c=T.mean(1)[:,[0,2]]; o=~shapely.contains_xy(B,c[:,0],c[:,1])
    for q,e in zip(c[o],a[o]): s=int(K.query(q)[1])*4//20*20; bad[s]=bad.get(s,0)+e/.12; tot+=e/.12
    if len(sys.argv)>3:
        X=V[:,[0,2]]; q=shapely.points(X); out=~shapely.contains_xy(IN,X[:,0],X[:,1])
        if not out.any(): continue
        near=shapely.get_coordinates(shapely.shortest_line(q[out],IN)).reshape(-1,2,2); S=near[:,1]-near[:,0]; l=np.hypot(*S.T); S*=np.minimum(1,.25/np.maximum(l,1e-6))[:,None]; t=cKDTree(X[out]); D=np.zeros_like(X)
        dd,i=t.query(X,k=min(6,int(out.sum()))); dd=np.atleast_2d(dd.T).T; i=np.atleast_2d(i.T).T
        for j in range(len(X)):
            m=dd[j]<.22
            if m.any(): u=S[i[j][m]]; D[j]=u[np.hypot(*u.T).argmax()]
        k=np.hypot(*D.T)>.005; h0=TA.at(V[:,[0,2]])[0]; ok=h0>-1e8; lift=np.median(V[ok,1]-h0[ok]) if ok.any() else .012; V[:,[0,2]]+=D; h1=TA.at(V[:,[0,2]])[0]; k&=h1>-1e8; V[k,1]=h1[k]+np.clip(np.where(ok,V[:,1]-h0,lift),lift-.01,lift+.03)[k]; mv+=int((np.hypot(*D.T)>.005).sum()); big=max(big,float(np.hypot(*D.T).max())); p['v']=[round(float(x),4) for x in V.ravel()]
print('FAIL' if tot>1 else 'ok  ',sys.argv[1].split('/')[-1],'%.0f m of line on the gutter or off the asphalt:'%tot,{k:round(v,1) for k,v in sorted(bad.items()) if v>.4})
if len(sys.argv)>3: safejson.save(d,sys.argv[3]); print('   %d corners of lines moved in, most %.0f in'%(mv,big*39.4))
