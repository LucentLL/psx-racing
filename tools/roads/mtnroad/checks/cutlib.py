# cutlib.py : cut the laid triangles exactly along an outline and hand the pieces to another material; heights, picture places and rim weights are carried over
import numpy as np,shapely
def arr(p): V=np.array(p['v'],float).reshape(-1,3); return V,np.array(p['t'],int).reshape(-1,3),np.array(p['u'],float).reshape(-1,2),(np.array(p['w'],float) if len(p.get('w') or ()) else np.zeros(len(V)))
def pieces(V,U,w,f,g0):      # triangles of the outline g0 inside face f
    a=V[f]; M=np.array([a[1]-a[0],a[2]-a[0]])[:,[0,2]].T
    if abs(np.linalg.det(M))<1e-9: return []
    Mi=np.linalg.inv(M); o=[]
    for g in getattr(g0,'geoms',[g0]):
        if g.geom_type!='Polygon' or g.area<4e-4: continue
        for q in shapely.constrained_delaunay_triangles(g).geoms:
            if q.area<1e-5: continue
            z=np.array(q.exterior.coords)[:3]
            if (z[1,0]-z[0,0])*(z[2,1]-z[0,1])-(z[1,1]-z[0,1])*(z[2,0]-z[0,0])>0: z=z[::-1]
            b=(Mi@(z-a[0][[0,2]]).T).T; b=np.c_[1-b.sum(1),b]; o.append((b@a,b@U[f],b@w[f]))
    return o
def put(d,k,m,L):
    if not L: return
    v=np.concatenate([a for a,_,_ in L]); u=np.concatenate([b for _,b,_ in L]); w=np.concatenate([q for _,_,q in L]); r=lambda x:[round(float(z),4) for z in np.ravel(x)]
    p=next((p for p in d['parts'] if p['k']==k and p['m']==m),None)
    if p is None: d['parts'].append(dict(k=k,m=m,v=r(v),u=r(u),t=list(range(len(v))),w=r(w))); return
    b=len(p['v'])//3; h=len(p.get('w') or ())>0; p['v']=list(p['v'])+r(v); p['u']=list(p['u'])+r(u); p['t']=list(p['t'])+list(range(b,b+len(v)))
    if h or np.abs(w).max()>0: p['w']=(list(p['w']) if h else [0.]*b)+r(w)
def take(d,mats,G,to=None,ks=None):
    """cut the outline G out of every part of a material in mats; to = its new material (a name, or a function of the old one), None = gone. Returns faces touched, m2"""
    shapely.prepare(G); n=0; a=0.; new=[]
    for p in list(d['parts']):
        if p['m'] not in mats or not len(p['t']) or (ks and p['k'] not in ks): continue
        V,I,U,w=arr(p); P=shapely.polygons(V[I][:,:,[0,2]]); hit=np.flatnonzero(shapely.intersects(G,P)); kill=np.zeros(len(I),bool); rest=[]; got=[]
        for i in hit:
            if P[i].area<1e-6: continue
            q=P[i].intersection(G)
            if q.area<1e-4: continue
            kill[i]=True; n+=1; a+=q.area
            if P[i].area-q.area>1e-4: rest+=pieces(V,U,w,I[i],P[i].difference(G))
            if to: got+=pieces(V,U,w,I[i],q)
        if kill.any(): p['t']=[int(x) for x in I[~kill].ravel()]; put(d,p['k'],p['m'],rest); new.append((p['k'],to(p['m']) if callable(to) else to,got))
    for k,m,g in new:
        if m: put(d,k,m,g)
    return n,a
def split(d,mats,lines):
    """cut the faces that a short line crosses along it (heights unchanged): new corners where a slope begins. lines: (point, unit direction, half length)"""
    n=0
    for p in d['parts']:
        if p['m'] not in mats or not len(p['t']): continue
        for m,e,h in lines:
            V,I,U,w=arr(p); T=V[I][:,:,[0,2]]; N=np.array([e[1],-e[0]]); s=(T-m)@N; near=(np.abs((T-m)@e).min(1)<h)&(s.min(1)<-.02)&(s.max(1)>.02); hit=np.flatnonzero(near)
            if not len(hit): continue
            S=shapely.LineString([m-e*h,m+e*h]); P=shapely.polygons(T[hit]); hit=hit[shapely.intersects(P,S)]; kill=np.zeros(len(I),bool); L=[]; far=60*e
            H=shapely.Polygon([m-far,m+far,m+far+N*60,m-far+N*60])
            for i in hit:
                P=shapely.Polygon(V[I[i]][:,[0,2]]); 
                if P.area<1e-5: continue
                a,b=P.intersection(H),P.difference(H)
                if min(a.area,b.area)<2e-4: continue
                kill[i]=True; L+=pieces(V,U,w,I[i],a)+pieces(V,U,w,I[i],b); n+=1
            if kill.any(): p['t']=[int(x) for x in I[~kill].ravel()]; put(d,p['k'],p['m'],L)
    return n
