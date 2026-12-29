# wayclear.py <in.json> <out.json> : grass and forest floor out of the flared first metres of every own side road (they lay 2 to 4 in over the drives' corners), heights by each face's own plane
import sys,json,numpy as np,shapely
from shapely.ops import unary_union
d=json.load(open(sys.argv[1])); LAND=('verge','floor')
hard=unary_union([shapely.make_valid(shapely.Polygon(t)) for p in d['parts'] if p['m'] in ('asphalt','gutter','gravel','sand','concrete','walk','curb','median') for t in np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)[:,:,[0,2]] if shapely.Polygon(t).area>1e-6])
C=[]
for r in d['roads']:
    if r.get('cont')!=3: continue
    q=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; s=np.arange(0,min(16.,c[-1])+.01,.5); X=np.stack([np.interp(s,c,q[:,k]) for k in(0,1)],1); A=np.gradient(X,axis=0); A/=np.linalg.norm(A,axis=1)[:,None]; N=np.stack([A[:,1],-A[:,0]],1); h=np.interp(s,[0,16],[r['w0'],r['w']])/2-.12
    C.append(shapely.make_valid(shapely.Polygon(np.vstack([X+N*h[:,None],(X-N*h[:,None])[::-1]]))))
C=unary_union(C).difference(hard.buffer(.02,join_style=2)); C=unary_union([g for g in getattr(C,'geoms',[C]) if g.geom_type=='Polygon' and g.area>.05]); shapely.prepare(C); cut=0.;nf=0
for p in d['parts']:
    if p['m'] not in LAND: continue
    V=np.array(p['v'],float).reshape(-1,3); U=np.array(p['u'],float).reshape(-1,2); W_=list(p.get('w') or []); T=np.array(p['t']).reshape(-1,3); P=shapely.polygons(V[T][:,:,[0,2]]); hit=shapely.intersects(P,C)&(shapely.area(P)>1e-6)
    if not hit.any(): continue
    v=[tuple(x) for x in V]; u=[tuple(x) for x in U]; key={}; nt=[]
    for i in np.nonzero(hit)[0]:
        a,b,c=V[T[i]]; ua,ub,uc=U[T[i]]; M=np.array([[b[0]-a[0],c[0]-a[0]],[b[2]-a[2],c[2]-a[2]]]); sg=np.sign(np.linalg.det(M)); Mi=np.linalg.inv(M); rest=P[i].difference(C); cut+=P[i].area-rest.area
        for g in getattr(rest,'geoms',[rest]):
            if g.geom_type!='Polygon' or g.area<1e-3: continue
            for t in shapely.constrained_delaunay_triangles(g).geoms:
                q=np.array(t.exterior.coords)[:3]
                if np.sign(np.cross(q[1]-q[0],q[2]-q[0]))!=sg: q=q[::-1]
                ix=[]
                for x in q:
                    k=(round(x[0],3),round(x[1],3)); j=None
                    for m_ in T[i]:
                        if abs(V[m_,0]-x[0])<2e-3 and abs(V[m_,2]-x[1])<2e-3: j=int(m_)
                    if j is None:
                        w=Mi@(x-a[[0,2]]); y=a[1]+w@np.array([b[1]-a[1],c[1]-a[1]]); z=ua+w[0]*(ub-ua)+w[1]*(uc-ua)
                        if k not in key: key[k]=len(v); v.append((x[0],y,x[1])); u.append(tuple(z)); W_ and W_.append(round(float(W_[T[i][0]]+w[0]*(W_[T[i][1]]-W_[T[i][0]])+w[1]*(W_[T[i][2]]-W_[T[i][0]])),4))
                        j=key[k]
                    ix.append(j)
                nt.append(ix)
    nf+=int(hit.sum()); T=np.vstack([T[~hit]]+([np.array(nt)] if nt else [])); p['v']=[round(float(x),4) for q in v for x in q]; p['u']=[round(float(x),5) for q in u for x in q]; p['t']=[int(x) for x in T.ravel()]; p['w']=W_ if W_ else p.get('w'); assert not W_ or len(W_)==len(v)
json.dump(d,open(sys.argv[2],'w'),separators=(',',':')); print('land cut out of the mouths: %.0f m2, %d faces'%(cut,nf))
