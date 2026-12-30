# drivegap.py <in.json> <dump.txt> <out.json> [stations...] : a slot between a side road and the land laid beside it (the land stops 1 to 10 ft short of the road, the stage's ground shows down there 20 to 55 in deep: mtncheck "no pit beside the side roads", Valley Boulevard 12-29) is filled with land.
# Slot = what closing (land + road) by 7 ft fills; only where today's surface lies 14 in or more under it. Heights: the land's own at its rim, 4 in under the road (as built, from the dump) at the road's edge.
import sys,json,numpy as np,shapely,soup,safejson
A=sys.argv[:]; d=json.load(open(A[1])); G=soup.read(A[2]); q=np.concatenate([G[k] for k in G if k[0].startswith('SideRoad_') and 'Edge' not in k[0] and not k[0].startswith('SideRoad_W')]); SR=soup.Top(q[soup.up(q)]); only=[float(x) for x in A[4:]]
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int)].reshape(-1,3,3); T=np.concatenate([tri(p) for p in d['parts'] if p['m'] not in('white','yellow','curbface') and len(p['t'])]); T=T[soup.up(T)]; B=shapely.STRtree(shapely.polygons(T[:,:,[0,2]])); done=[]
Q=np.concatenate([G[k] for k in G if k[0].startswith(('SideRoad','GroundN','Terrain'))]); TOPB=soup.Top(Q[soup.up(Q)])      # what is there today
for r in d['roads']:
    if r.get('cont')!=3 or (only and min(abs(r['st']-x) for x in only)>1.5): continue
    P=np.array(r['xz'],float).reshape(-1,2); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; hw=r['w']/2; hi=min(c[-1]-1,44.)
    if hi<6: continue
    s=np.arange(1.,hi,.5); C=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); mid=SR.at(C)[0]; ok=mid>-1e8
    if ok.sum()<8: continue
    mid=np.interp(s,s[ok],mid[ok]); L=shapely.LineString(C); w0=max(r.get('w0') or r['w'],r['w'])/2; hwS=np.where(s<16,w0+(hw-w0)*np.clip(s/16,0,1),hw); RD=shapely.union_all([shapely.LineString(C[i:i+2]).buffer(hwS[i]+.1,cap_style='flat') for i in range(len(C)-1)]).buffer(.06).buffer(-.06); zone=L.buffer(hw+5.5,cap_style="flat")
    i=B.query(zone); 
    if not len(i): continue
    t=T[i]; LD=shapely.union_all(shapely.buffer(shapely.polygons(t[:,:,[0,2]]),.004,join_style='mitre')); R=LD.intersection(zone).union(RD).buffer(2.2).buffer(-2.2).difference(LD).difference(RD).intersection(zone); E=np.concatenate([t[:,[0,1]],t[:,[1,2]],t[:,[2,0]]]); ES=shapely.STRtree(shapely.linestrings(E[:,:,[0,2]]))
    for g in getattr(R,'geoms',[R]):
        if g.geom_type!='Polygon' or g.area<.3 or g.distance(LD)>.02 or g.buffer(-.12).is_empty: continue
        g=shapely.segmentize(g.simplify(.004),1.); V=[]; ix={}; F=[]
        def high(x,z):
            p=shapely.Point(x,z); a=LD.distance(p); b=RD.distance(p); k=int(np.hypot(C[:,0]-x,C[:,1]-z).argmin()); yb=mid[k]-.1; o=[]
            for q in ES.query_nearest(p)[:6]: e=E[q]; v=e[1]-e[0]; l=v[0]**2+v[2]**2; u=0 if l<1e-12 else min(1,max(0,((x-e[0,0])*v[0]+(z-e[0,2])*v[2])/l)); o.append(e[0,1]+u*v[1])
            ya=max(o); return ya if a<.02 else yb if b<.02 else (ya*b+yb*a)/(a+b)
        for tt in shapely.constrained_delaunay_triangles(g).geoms:
            f=[]
            for x,z in tt.exterior.coords[:3]:
                k=(round(x,3),round(z,3))
                if k not in ix: ix[k]=len(V); V.append((k[0],round(float(high(x,z)),4),k[1]))
                f.append(ix[k])
            if len(set(f))==3: F.append(f if soup.up(np.array([V[a] for a in f])[None])[0] else [f[0],f[2],f[1]])
        # only where it is a pit today: 14 in or more under the new land on 0.8 m2 or more
        tt=np.array([[V[a] for a in f] for f in F]); m3=tt.mean(1); ar=np.abs(np.cross(tt[:,1]-tt[:,0],tt[:,2]-tt[:,0])[:,1])/2; dp=m3[:,1]-TOPB.at(m3[:,[0,2]])[0]; dp=np.where(dp>50,0,dp)
        if ar[dp>.35].sum()<.8: continue
        cen=g.centroid; p=min((p for p in d['parts'] if p['m']=='verge' and len(p['v'])),key=lambda p:np.hypot(np.array(p['v'][0::3])-cen.x,np.array(p['v'][2::3])-cen.y).min()); j=int(np.hypot(np.array(p['v'][0::3])-cen.x,np.array(p['v'][2::3])-cen.y).argmin()); base=len(p['v'])//3; nk=base; keys=[k for k in p if isinstance(p[k],list) and k not in('v','t') and len(p[k]) and len(p[k])%nk==0]
        # the texture runs on: u, v from the nearest triangle of land
        M=None; I=np.array(p['t']).reshape(-1,3); VV=np.array(p['v']).reshape(-1,3); o=np.argsort(np.hypot(*(VV[I].mean(1)[:,[0,2]]-(cen.x,cen.y)).T))[:60]
        for q in o:
            X=np.c_[VV[I[q]][:,[0,2]],np.ones(3)]
            if abs(np.linalg.det(X))>.05: M=np.linalg.solve(X,np.array(p['u']).reshape(-1,2)[I[q]]); break
        for x,y,z in V:
            p['v']+=[x,y,z]
        for k in keys: n=len(p[k])//nk; p[k]+=[round(float(a),4) for x,y,z in V for a in (np.array([x,z,1])@M)] if k=='u' and M is not None else p[k][j*n:j*n+n]*len(V)
        p['t']+=[base+a for f in F for a in f]; sm=s[int(np.hypot(C[:,0]-cen.x,C[:,1]-cen.y).argmin())]; done.append(('%s %d'%(r['name'] or r['cls'],r['st']),'%.0f m out'%sm,'%.1f m2, of it a pit %.1f, %.0f in deep'%(g.area,ar[dp>.35].sum(),dp.max()*39.4),len(F)))
safejson.save(d,A[3]); print(len(done),'slots filled:',done)
