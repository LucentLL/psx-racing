# the height of my pavement's edge against the old side road it meets, joint by joint
import sys,re,json,numpy as np,shapely
from shapely.ops import unary_union
import steps as S
RT=np.concatenate([v[S.up(v)] for k,v in S.G.items() if re.match(r'SideRoad_\d',k[0]) and not k[0].endswith('_Edge') and 'Paint' not in k[1]]); R=S.Top(RT); RP=unary_union(list(shapely.polygons(RT[shapely.intersects(S.LL.buffer(140),shapely.polygons(RT[:,:,[0,2]]))][:,:,[0,2]]))).buffer(.3); res=[]
for f in sys.argv[1:]:
    T,K=S.built(f); m=np.isin(K,('asphalt','gutter'))&S.up(T); T=T[m]; A=unary_union(list(shapely.polygons(T[:,:,[0,2]]))).buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2); t=S.Top(T); P=[];N=[]
    for g in getattr(A,'geoms',[A]):
        for r in [g.exterior,*g.interiors]:
            n=int(r.length/.1); a=(np.arange(n)+.5)*r.length/n; p=shapely.get_coordinates(shapely.line_interpolate_point(r,a)); q=shapely.get_coordinates(shapely.line_interpolate_point(r,np.minimum(a+.02,r.length))); d=q-p; h=np.hypot(*d.T); ok=h>1e-6; p,d,h=p[ok],d[ok],h[ok]; nn=np.c_[d[:,1],-d[:,0]]/h[:,None]; nn[shapely.contains_xy(A,*(p+nn*.02).T)]*=-1; P.append(p); N.append(nn)
    P=np.vstack(P);N=np.vstack(N); yr,_=R.at(P+N*.0254); yi,_=t.at(P-N*.015); k=(yr>-1e8)&(yi>-1e8); P,D=P[k],((yi-yr)/.0254)[k]; o=[]
    for g in RP.geoms if hasattr(RP,'geoms') else [RP]:
        m=shapely.contains_xy(g,*P.T)
        if m.sum()<5: continue
        c=P[m].mean(0); o.append((4*(1935+int(np.hypot(*(S.wp[1935:2364][:,[0,2]]-c).T).argmin())),round(S.LL.distance(shapely.Point(*c))),D[m].min(),D[m].max(),np.abs(D[m]).max(),m.sum()))
    res.append(sorted(o))
for a in res: print('---'); [print('%d m, %d m beside: my edge %.1f to %+.1f in over the old road, %d places'%(x[0],x[1],x[2],x[3],x[5])) for x in a]
for x0 in ((8480,18),(8004,25),(9088,14)):
    for g in RP.geoms:
        m=shapely.contains_xy(g,*P.T)
        if m.sum()<5: continue
        c=P[m].mean(0); s=4*(1935+int(np.hypot(*(S.wp[1935:2364][:,[0,2]]-c).T).argmin()))
        if s!=x0[0]: continue
        q=P[m]; e=D[m]; b=np.abs(e)>1; print(s,'over 1 in: %d of %d places (each 4 in)'%(b.sum(),len(q)),'over 2 in: %d'%(np.abs(e)>2).sum()); 
        for i in np.nonzero(b)[0][:40]: print('    %.1f %.1f  %+.1f in, %.1f m beside'%(*q[i],e[i],S.LL.distance(shapely.Point(*q[i]))))
