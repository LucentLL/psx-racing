# citytwin.py : on which side of a one-way street its other half lies ('L','R' or None)
import numpy as np,shapely
def twinside(S,e):
    E=S.E
    if not e['oneway'] or not e['name']: return None
    got=[]
    for fr in (.25,.5,.75):
        s=e['L']*fr; p,q=S.at(e['pts'],e['d'],[s,min(s+2,e['L'])]); u=q-p; u/=np.hypot(*u)+1e-9; nl=np.array([-u[1],u[0]]); best=None
        for j in S.ETREE.query(shapely.box(*(p-45),*(p+45))):
            f=E[int(j)]
            if f is e or not f['oneway'] or f['link'] or f['name']!=e['name'] or f['L']<4: continue
            g=S.ETREE.geometries[int(j)]; t=g.project(shapely.Point(p)); a,b=(np.array(g.interpolate(x).coords[0]) for x in (max(t-2,0),min(t+2,g.length))); w=b-a; w/=np.hypot(*w)+1e-9; c=np.array(g.interpolate(t).coords[0])-p; d=float(c@nl)
            if w@u<-.7 and abs(float(c@u))<8 and 3<abs(d)<42 and (best is None or abs(d)<abs(best)): best=d
        if best is not None: got.append('L' if best>0 else 'R')
    return max(set(got),key=got.count) if got else None
