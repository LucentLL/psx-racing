# clearroad.py <in.json> <out.json> : the last bits of laid land over a side road (a bank's face that begins inside its edge): the corners of those faces go down until the road is free by 2 cm. The seam with the pavement stays.
import sys,json,shutil; AA=sys.argv[:]
if not any(r.get('cont')==3 for r in json.load(open(AA[1]))['roads']): shutil.copy(AA[1],AA[2]); print('clearroad: no side roads'); sys.exit()
src=open('banks.py',encoding='utf-8').read(); sys.argv=['x',AA[1],AA[1]]; exec(src[:src.index("fill=lambda")])
LP=[p for p in d['parts'] if p['m'] in('verge','floor','median')]; VS=[np.array(p['v'],float).reshape(-1,3) for p in LP]; n0=np.cumsum([0]+[len(v) for v in VS]); V=np.vstack(VS); F=np.vstack([np.array(p['t']).reshape(-1,3)+n for p,n in zip(LP,n0)]); _,ID=np.unique(np.round(V[:,[0,2]],2),axis=0,return_inverse=True); ID=ID.ravel(); fixd=HK.query(V[:,[0,2]])[0]<.8
fix=np.zeros(ID.max()+1,bool); np.logical_or.at(fix,ID,fixd); W0=V[:,1].copy(); SP=[]
for R in RO:
    r,L,c,y,_,b=R; q=np.arange(.5,min(60.,c[-1]),.4)
    if not len(q): continue
    p=np.array([L.interpolate(k).coords[0] for k in q]); g=np.array([np.subtract(L.interpolate(min(k+.5,c[-1])).coords[0],L.interpolate(max(k-.5,0)).coords[0]) for k in q]); g/=np.maximum(np.hypot(*g.T),1e-6)[:,None]
    for lat in np.linspace(-.5,.5,9)*r['w']: X=p+np.c_[g[:,1],-g[:,0]]*lat; h=drawn(R,X,q,np.interp(q,c,y)); f=~shapely.contains_xy(HA,X[:,0],X[:,1]); SP.append(np.c_[X,h][f])
SP=np.vstack(SP) if SP else np.zeros((0,3)); T2=shapely.STRtree(shapely.polygons(V[F][:,:,[0,2]])); si,ti=T2.query(shapely.points(SP[:,:2]),predicate='intersects') if len(SP) else (np.zeros(0,int),np.zeros(0,int))
A,B,C=(V[F[ti,k]] for k in range(3)); D=(B[:,2]-C[:,2])*(A[:,0]-C[:,0])+(C[:,0]-B[:,0])*(A[:,2]-C[:,2]); ok=np.abs(D)>1e-6; si,ti,A,B,C,D=si[ok],ti[ok],A[ok],B[ok],C[ok],D[ok]; x,z=SP[si,0],SP[si,1]; u=((B[:,2]-C[:,2])*(x-C[:,0])+(C[:,0]-B[:,0])*(z-C[:,2]))/D; v=((C[:,2]-A[:,2])*(x-C[:,0])+(A[:,0]-C[:,0])*(z-C[:,2]))/D; Wt=np.c_[u,v,1-u-v]; Y=V[:,1].copy(); first=None
for turn in range(40):
    e=(Y[F[ti]]*Wt).sum(1)-(SP[si,2]-.02); k=e>.002; first=int(k.sum()) if first is None else first
    if not k.any(): break
    G_=F[ti[k]]; w=np.clip(Wt[k],0,1)*~fix[ID[G_]]; q=(w*w).sum(1); dn=np.where(q[:,None]>1e-4,e[k][:,None]*w/np.maximum(q[:,None],1e-4),0); low=np.zeros(ID.max()+1); np.maximum.at(low,ID[G_].ravel(),np.minimum(dn,1.5).ravel()); Y-=low[ID]*.7
m=W0-Y; V[:,1]=Y; print('clearroad: %d of %d places had land over the road, %d left; %d corners down (most %.1f ft)'%(first or 0,len(si),int(k.sum()) if len(si) else 0,(m>.01).sum(),m.max()*3.28 if len(m) else 0))
for p,a,b in zip(LP,n0[:-1],n0[1:]): p['v']=[round(float(x),4) for x in V[a:b].ravel()]
json.dump(d,open(AA[2],'w'),separators=(',',':'),allow_nan=False)
