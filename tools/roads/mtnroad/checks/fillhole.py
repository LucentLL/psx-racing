# fillhole.py <in.json> <out.json> : small holes in the welded surface (a loop of free edges under 1.5 m2) are closed with asphalt when an asphalt edge borders them, else with what borders them
import sys,json,numpy as np,shapely,shapely.ops
from collections import Counter
d=json.load(open(sys.argv[1])); S=('asphalt','gutter','gravel','sand','verge','floor','median','walk','curb','ramp','curbface','apron','bank'); E=Counter(); W={}; Y={}
T=[]
for pi,p in enumerate(d['parts']):
    if p['m'] not in S: continue
    v=np.array(p['v'],float).reshape(-1,3); t=np.array(p['t']).reshape(-1,3)
    T.append(v[t])
    for k in t:
        q=[tuple(np.round(v[i][[0,2]],2)) for i in k]
        for i,j in ((0,1),(1,2),(2,0)):
            if q[i]!=q[j]: e=tuple(sorted((q[i],q[j]))); E[e]+=1; W.setdefault(e,[]).append(pi); Y[q[i]]=max(Y.get(q[i],-1e9),v[k[i]][1]); Y[q[j]]=max(Y.get(q[j],-1e9),v[k[j]][1])
T=np.concatenate(T); a=T[:,:,[0,2]]; ar=np.abs(np.cross(a[:,1]-a[:,0],a[:,2]-a[:,0]))/2; U=shapely.union_all(shapely.make_valid(shapely.polygons(a[ar>1e-6])).tolist() if 0 else [g for g in shapely.make_valid(shapely.polygons(a[ar>1e-6]))])
H=[shapely.Polygon(r) for g in getattr(U,'geoms',[U]) if g.geom_type=='Polygon' for r in g.interiors]; H=[h for h in H if .003<h.area<1.5]; print('small holes',len(H),[(round(h.area,3),[round(c,1) for c in h.centroid.coords[0]]) for h in H][:12])
import soup; ST=soup.Top(T); n=0
for h in H:
    c=np.array(h.exterior.coords)[:-1]; y=np.array([max((v for k,v in Y.items() if (k[0]-x)**2+(k[1]-z)**2<4e-4),default=np.nan) for x,z in c]); 
    if np.isnan(y).any(): o=np.array([[x+dx,z+dz] for x,z in c for dx,dz in((.02,0),(-.02,0),(0,.02),(0,-.02))]); g=ST.at(o)[0].reshape(-1,4); g[g<-1e8]=np.nan; y=np.where(np.isnan(y),np.nanmedian(g,1),y)
    near=Counter(d['parts'][pi]['m'] for e,l in W.items() if E[e]==1 and h.distance(shapely.LineString(e))<.05 for pi in l); m='asphalt' if near.get('asphalt') else (near.most_common(1)[0][0] if near else 'verge')
    cand=[p for p in d['parts'] if p['m']==m]; P=min(cand,key=lambda p: np.min(np.hypot(np.array(p['v'][0::3])-c[0,0],np.array(p['v'][2::3])-c[0,1]))); nk=len(P['v'])//3; keys=[k for k in P if isinstance(P[k],list) and k not in('v','t') and len(P[k])%nk==0 and len(P[k])]
    j=int(np.argmin(np.hypot(np.array(P['v'][0::3])-c[0,0],np.array(P['v'][2::3])-c[0,1]))); b=nk
    for x,yy,z in zip(c[:,0],y,c[:,1]): P['v']+=[round(float(x),4),round(float(yy),4),round(float(z),4)]
    for k in keys: s=len(P[k])//nk; P[k]+=P[k][j*s:j*s+s]*len(c)
    for tri in shapely.ops.triangulate(h):
        if not h.contains(tri.representative_point()): continue
        q=[int(np.hypot(*(c-np.array(r)).T).argmin()) for r in tri.exterior.coords[:3]]; w=np.array([c[i] for i in q]); 
        if np.cross(w[1]-w[0],w[2]-w[0])>0: q=q[::-1]
        P['t']+=[b+i for i in q]
    n+=1; print('  closed',round(h.area,3),'m2 with',m,'keys',keys)
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False); print('closed',n)
