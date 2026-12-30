# rail7650.py <in> <out> : the guardrail along US 321 south of its junction with Main Street stands between curb and walk (photo: posts in the grass strip there), not behind the walk over the slope
import sys,json,numpy as np,shapely,safejson
d=json.load(open(sys.argv[1])); tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int)].reshape(-1,3,3)
U={m:shapely.union_all(shapely.buffer(shapely.polygons(np.concatenate([tri(p) for p in d['parts'] if p['m']==m and len(p['t'])])[:,:,[0,2]]),.004)) for m in('walk','curb')}
f=min((f for f in d['fences'] if f['kind']=='rail'),key=lambda f:np.hypot(f['p'][0]-644.8,f['p'][1]+929.9)); p=np.array(f['p']).reshape(-1,2); assert np.hypot(*(p[0]-(644.8,-929.9)))<.2,'not the rail meant'
L=shapely.LineString(p); s=np.arange(0,L.length+.1,2.); X=shapely.get_coordinates(shapely.line_interpolate_point(L,s)); T=np.gradient(X,axis=0); T/=np.hypot(*T.T)[:,None]; N=np.stack([T[:,1],-T[:,0]],1); N=N if N[0,0]>0 else -N; out=[]
for x,n in zip(X,N):
    r=shapely.LineString([x,x+n*7]); a=r.intersection(U['curb']); 
    if a.is_empty: continue
    c=min(shapely.get_coordinates(a)@n)-x@n; w=r.intersection(U['walk']); e=(max(shapely.get_coordinates(w)@n)-x@n) if not w.is_empty else -9.; at=(c+e)/2 if 0<c-e<2 else c-.45; out.append((*(x+n*at),c-e if e>0 else 0))
o=np.array(out); q=shapely.LineString(o[:,:2]).simplify(.04); f['p']=[round(float(v),2) for v in shapely.get_coordinates(q).ravel()]; print('moved',len(p),'->',len(f['p'])//2,'points; strip between walk and curb %.2f to %.2f m; moved by %.1f to %.1f m'%(o[o[:,2]>0,2].min(),o[:,2].max(),*(lambda v:(v.min(),v.max()))(np.hypot(*(o[:,:2]-X[:len(o)]).T))))
safejson.save(d,sys.argv[2])
