# flush.py <wide.json> <out.json> : no road or drive of its own lies over the laid pavement: where its strip crosses it, it runs 1/2 in under it, and rises again outside at 8 %
import sys,json,numpy as np,shapely,soup
d=json.load(open(sys.argv[1])); F=[];P=[]
for p in d['parts']:
    if p['m'] in('asphalt','gutter','gravel','sand'): v=np.array(p['v'],float).reshape(-1,3); q=v[np.array(p['t']).reshape(-1,3)]; F.append(q)
F=np.concatenate(F); S=soup.Top(F); PV=shapely.union_all(shapely.make_valid(shapely.polygons(F[:,:,[0,2]]))); shapely.prepare(PV); n=0; OV=[]
for r in d['roads']:
    if r.get('cont')!=3: continue
    q=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float); c=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); s=np.arange(0,min(c[-1],60),.5); C=np.stack([np.interp(s,c,q[:,k]) for k in(0,1)],1); a=np.gradient(C,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; N=np.stack([a[:,1],-a[:,0]],1); w0=r.get('w0') or r['w']; hw=np.interp(s,[0,10],[max(w0,r['w'])/2,r['w']/2])
    cap=np.full(len(s),1e9)
    for f in np.linspace(-1,1,11): X=C+N*(f*hw)[:,None]; i=shapely.contains_xy(PV,X[:,0],X[:,1]); h=S.at(X)[0]; cap=np.where(i&(h>-1e8),np.minimum(cap,h-.132),cap)
    ys=np.interp(s,c,y); over=ys-cap; m=over.max()
    if m<=.004: continue
    # the lowered stretch and its way back up; the road gets points of its own there, 1 m apart
    new=np.minimum(ys,cap); 
    for k in range(1,len(s)): new[k]=min(new[k],new[k-1]+max(ys[k]-ys[k-1],0)+.06*.5) if new[k-1]<ys[k-1]-1e-4 else new[k]      # 12-29: the way back up ended after 40 ft with a step of 1 to 2 ft; now it goes on until it is up (6 % steeper than the road itself)
    for k in range(len(s)-2,-1,-1): new[k]=min(new[k],new[k+1]+.08*.5) if over[k:].max()>0 else new[k]
    e=s[-1]; ks=np.arange(0,e+.01,1.); X=np.stack([np.interp(ks,c,q[:,k]) for k in(0,1)],1); Y=np.interp(ks,s,new); j=c>e+.5; r['xz']=[round(float(v),2) for v in np.vstack([X,q[j]]).ravel()]; r['y']=[round(float(v),3) for v in np.concatenate([Y,y[j]])]; n+=1; print('  %s at %.0f: lay over the pavement by up to %.1f in, over %.0f m of its length'%(r['name'] or r['cls'],r['st'],m*39.4,(over>.004).sum()*.5))
json.dump(d,open(sys.argv[2],'w'),separators=(',',':')); print('roads lowered',n,'of',len(d['roads']))
