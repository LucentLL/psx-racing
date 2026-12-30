# town_brock.py <out json> : the roofs of roofs_brock.py as the town file the stage builder reads (Art/BlowingRock/brock_town.json): corners in the stage's frame, the side each house fronts, lots without trees, lawns
import sys,json,numpy as np; OUT=sys.argv[1]; sys.argv=['x','brock']
from stages import *; import strip as ST,shapely; from roofview import rframe; from roofs_brock import R; from scipy.spatial import cKDTree
st=Stage('brock'); W=np.load('waypoints.npy'); K=cKDTree(W[:,[0,2]])
def world(fr,s,v):
    if fr=='strip': P,r=ST.frame(st,np.array([float(s)])); return P[0]+r[0]*v
    o,u,n=rframe(st,float(fr[0]),float(fr[1])); return o+u*(s-fr[0])+n*v
B=[]; done=[]
for name,fr,kind,lev,C in R:
    P=np.array([world(*(c if fr is None else (fr,)+tuple(c))) for c in C]); g=shapely.Polygon(P)
    if not g.is_valid: g=g.buffer(0); print(name,'not valid')
    j=[n for n,q in done if q.intersection(g).area>.15*min(q.area,g.area)]
    if j: print(name,'lies on',j,'%.0f m2'%g.area); continue
    done.append((name,g)); B.append((name,kind,lev,np.array(g.exterior.coords)[:-1],g))
# ---- write
from roofs_brock import LOT,LAWN,AWAY,FACE; sys.path.insert(0,'main')
d=json.load(open('_tmp/j26e.json')); arms=[np.array(r['xz']).reshape(-1,2) for r in d['roads']]
HARD=[shapely.polygons((lambda V,T:V[T][:,:,[0,2]])(np.array(q['v']).reshape(-1,3),np.array(q['t'],int).reshape(-1,3))) for q in d['parts'] if q['m'] in('gutter','curb','walk','ramp') and len(q['t'])]; HU=shapely.union_all(shapely.buffer(np.concatenate(HARD),.01)); import lots_brock as LB; DR={min(range(len(d['roads'])),key=lambda i:abs(d['roads'][i]['st']-q)) for q in LB.DROP}; ARM=shapely.union_all([shapely.LineString(np.array(r['xz']).reshape(-1,2)).buffer(r['w']/2) for i,r in enumerate(d['roads']) if i not in DR])
out=[]; near=[]; moved=[]
BLOCK=HU.union(ARM)
def yield_(P,name):      # a wall that reaches into the laid pavement, a walk or a side street steps back, whole, along its own direction
    tot=0
    for _ in range(6):
        g=shapely.Polygon(P); h=g.intersection(BLOCK)
        if h.area<(.4 if _==0 else .05): break
        h=max(getattr(h,'geoms',[h]),key=lambda q:q.area); H=np.array(h.exterior.coords); E=np.roll(P,-1,0)-P; L=np.hypot(*E.T); s=np.sign(shapely.Polygon(P).exterior.is_ccw-.5); N=-np.stack([E[:,1],-E[:,0]],1)/L[:,None]*s
        dep=np.array([((H-P[i])@N[i]).max() if L[i]>1.5 else 99 for i in range(len(P))]); k=int(dep.argmin()); m=dep[k]+.25; tot=max(tot,m)
        a,b=P[k]+N[k]*m,P[(k+1)%len(P)]+N[k]*m; n=len(P)
        def cut(p,q,r,t):      # where the line p-q meets r-t
            M=np.array([q-p,r-t]).T; return p+(q-p)*np.linalg.solve(M,r-p)[0] if abs(np.linalg.det(M))>1e-3 else None
        x=cut(P[k-1],P[k],a,b); y=cut(P[(k+1)%n],P[(k+2)%n],a,b); P=P.copy(); P[k]=x if x is not None else a; P[(k+1)%n]=y if y is not None else b
    return P,tot
for name,kind,lev,P,g in B:
    P,m=yield_(P,name); g=shapely.Polygon(P)
    if m: moved.append((name,'%.1f ft'%(m*3.28)))
    c=np.array(g.centroid.coords[0]); q=[W[:,[0,2]]]+([a for a in arms] if kind in('house','garage','garages','shed') else [])
    best=min((float(np.hypot(*(a-c).T).min()),i) for i,a in enumerate(q)); a=q[best[1]]; w=a[np.hypot(*(a-c).T).argmin()]; f=w-c; i=int(K.query(c)[1])
    if name in AWAY: f=-(W[i][[0,2]]-c)
    F0=FACE.get(name)
    if F0: o,u,n=rframe(st,float(F0[0]),float(F0[1])); f=u*F0[2]+n*F0[3]
    # square to the wall it looks out of
    E=np.roll(P,-1,0)-P; L=np.hypot(*E.T); nn=np.stack([E[:,1],-E[:,0]],1)/L[:,None]; s=np.sign(shapely.Polygon(P).exterior.is_ccw-.5); nn*=s; f=f/np.hypot(*f); k=np.argmax((nn@f)*np.minimum(L,12)*(nn@f>.35)); f=nn[k]
    t=W[min(i+1,len(W)-1)]-W[max(i-1,0)]; side=int(np.sign((c-W[i][[0,2]])@np.array([t[2],-t[0]]))) or 1; dist=float(np.hypot(*(P-W[i][[0,2]]).T).min())
    z='village' if kind in('commercial',) else 'lake'; k2={'garages':'garage'}.get(kind,kind)
    hit=g.intersection(HU).area; arm=g.intersection(ARM).area
    if hit>.05 or arm>.05: near.append((name,'on the laid road or walk %.1f m2, on a side road %.1f m2'%(hit,arm)))
    if s<0: P=P[::-1]
    out.append(dict(xz=[round(float(x),2) for x in P.ravel()],g0=0,g1=0,kind=k2,levels=lev,roof='',height=0,st=i*4,side=-side,dist=round(dist,1),area=round(g.area,1),fx=round(float(f[0]),3),fz=round(float(f[1]),3),zone=z,role=''))
FG={(a,b):y for a,b,y in zip(d['gx'],d['gz'],d['gy'])}
for b in out:      # the ground under each house, from the field
    y=[FG.get((round(x/2)+i,round(z/2)+j)) for x,z in np.array(b['xz']).reshape(-1,2) for i in(0,1) for j in(0,1)]; y=[v for v in y if v is not None]
    if y: b['g0'],b['g1']=round(min(y),2),round(max(y),2)
    else: b['g0'],b['g1']=1e6,-1e6
CAR=[(LB.F7,6933.8,-25.6,-1,.25),(LB.F7,6936.2,-18,-1,.25),(LB.F7,6926.2,-11.9,1,0),(LB.F7,6994.1,-17.5,-.4,-1),(LB.F7,6991,-17.5,.4,1),(LB.F6,6892.8,-28.8,.2,1),(LB.F6,6889.8,-27.8,-.2,-1),(LB.F6,6884,-26.2,.2,1),(LB.F6,6882.2,13.5,-.87,-.5),(LB.F6,6876,18.5,-.87,-.5),(LB.F8,7040.8,-46.2,-.5,-1),(LB.F8,7039.7,9.2,1,-.55),(LB.F5,6776,29.7,1,.1),(LB.Fc,7487,3.9,1,0),(LB.Fc,7487,6.9,-1,0),(LB.F9,7149,21.3,0,1)]
cars=[]
for fr,a,b,ds,dv in CAR: o,u,n=rframe(st,float(fr[0]),float(fr[1])); c=o+u*(a-fr[0])+n*b; f=u*ds+n*dv; cars+=[round(float(c[0]),2),round(float(c[1]),2),round(float(np.degrees(np.arctan2(f[0],f[1]))),1)]
poly=lambda fr,C:shapely.Polygon([world(fr,*x) for x in C]).buffer(0)
def rings(L,cut): 
    r=[]
    for fr,C in L:
        g=poly(fr,C).difference(cut)
        for q in getattr(g,'geoms',[g]):
            if q.geom_type=='Polygon' and q.area>9: r.append([round(float(x),2) for x in np.array(q.exterior.coords)[:-1].ravel()])
    return r
LW=[(None,None)]; mead=[c['p'] for c in d['clear'] if c.get('tag')=='meadow']
laid=shapely.union_all([shapely.Polygon([world(fr,*x) for x in R]).buffer(0) for _,fr,_,R,_,_ in LB.LOTS]); lots=[r for r in rings(LOT,shapely.Point(1e6,1e6)) if shapely.Polygon(np.array(r).reshape(-1,2)).buffer(0).intersection(laid).area<8]; lawn=rings(LAWN,ARM.buffer(.5).union(laid.buffer(.3)))+mead
json.dump(dict(version=1,stage='brock_town',source='roofs, lots and lawns read off NC OneMap Orthoimagery_Latest (reference only), no names',baseM=0,buildings=out,lots=[dict(xz=x,y=0,st=0,gravel=0) for x in lots],open=[dict(kind='lawn',xz=x) for x in lawn],cars=cars),open(OUT,'w'),separators=(',',':'))
from collections import Counter; print(len(cars)//3,'cars'); print(len(out),'roofs',Counter((b['kind']) for b in out),len(lots),'lots',len(lawn),'lawns'); print('walls stepped back:',moved); print('in the way:',near or 'none')
