# lots.py <in.json> <out.json> <waypoints.npy> [stage] : lays parking lots and paved yards at full length beside a laid street (lots_<stage>.py): pavement, its bays, the land 14 m around it, and the field the stage's ground follows.
# The pavement keeps the height of what it joins (mouth, side road) and follows the survey elsewhere; the land in the way is taken out and laid anew against the lot's edge.
import sys,json,math,subprocess,os,numpy as np,shapely,soup,safejson; from shapely.geometry import Polygon,LineString,Point; from shapely.ops import unary_union; from scipy.spatial import cKDTree,Delaunay; import scipy.sparse as sp,scipy.sparse.linalg as sl
A=sys.argv[:]; ST_=A[4] if len(A)>4 else 'brock'; sys.argv=['x',ST_]
from stages import *; from roofview import rframe
import importlib; LB=importlib.import_module('lots_'+ST_); st=Stage(ST_); W=np.load(A[3]); d=json.load(open(A[1])); BASE=W[:,[0,2]]; KW=cKDTree(BASE)
def world(fr,s,v): o,u,n=rframe(st,float(fr[0]),float(fr[1])); return o+u*(s-fr[0])+n*v
def polys(ms): return np.concatenate([soupT(p)[:,:,[0,2]] for p in d['parts'] if p['m'] in ms and len(p['t'])])
def soupT(p): V=np.array(p['v'],float).reshape(-1,3); return V[np.array(p['t'],int).reshape(-1,3)]
HARDM=('asphalt','gutter','curb','walk','ramp','concrete','gravel','median')
def up(t): return t[soup.up(t)]
HT=up(np.concatenate([soupT(p) for p in d['parts'] if p['m'] in HARDM and len(p['t'])])); TH=soup.Top(HT); HA=up(np.concatenate([soupT(p) for p in d['parts'] if p['m'] in('asphalt','gutter','gravel') and len(p['t'])])); THA=soup.Top(HA); HAU=unary_union(shapely.polygons(HA[:,:,[0,2]])).buffer(.004).buffer(-.004); HU=unary_union(shapely.polygons(HT[:,:,[0,2]])).buffer(.004).buffer(-.004)
# ---- side roads the lots replace, or that begin behind one
near=lambda s:min(range(len(d['roads'])),key=lambda i:abs(d['roads'][i]['st']-s)); drop={near(s) for s in LB.DROP}
for i in sorted(drop):      # a drive that is a street's only way out is no drive to replace (12-29: Hill Street's arm at 6,902 m was gone, the street ended in the woods)
    e=np.array(d['roads'][i]['xz'],float).reshape(-1,2)[-1]
    for j,r in enumerate(d['roads']):
        if j in drop: continue
        P=np.array(r['xz'],float).reshape(-1,2); q=min(np.hypot(*(P[0]-e)),np.hypot(*(P[-1]-e)))
        if q<3: sys.exit('FAIL the drive at %d m is the way to %s (%d m): not to be dropped'%(d['roads'][i]['st'],r['name'] or r['cls'],r['st']))
rings=[]; 
for name,fr,mat,R,holes,bays in LB.LOTS:
    g=Polygon([world(fr,*x) for x in R],[[world(fr,*x) for x in h] for h in holes]); 
    if not g.is_valid: print(name,'outline crosses itself, mended'); g=g.buffer(0)
    rings.append((name,fr,mat,g,bays))
ALLL=unary_union([g for *_,g,_ in rings])
for s in LB.START:
    r=d['roads'][near(s)]; P=np.array(r['xz']).reshape(-1,2); L=LineString(P); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=np.arange(0,L.length,.25); ins=shapely.contains_xy(ALLL,*np.array([L.interpolate(x).coords[0] for x in q]).T)
    if not ins.any() or q[np.flatnonzero(ins)].min()>12: print('road',s,'does not begin in a lot'); continue
    j=int(np.flatnonzero(c<=q[np.flatnonzero(ins)].max()-.2).max()); m=c[j]      # at one of its own points, so that its steps stay 2 m (stepcheck.py)
    if isinstance(r.get('y'),list) and len(r['y'])==len(P): r['y']=r['y'][j:]
    r['xz']=[round(float(x),3) for x in P[j:].ravel()]
    r['lenM']=round(L.length-m,1); print('road',s,r['name'] or r['cls'],'begins %.0f m further out'%m)
d['roads']=[r for i,r in enumerate(d['roads']) if i not in drop]; RL=[(LineString(np.array(r['xz']).reshape(-1,2)),r) for r in d['roads']]; ROADS=unary_union([l.buffer(r['w']/2-.05,cap_style='flat') for l,r in RL]); ROADW=unary_union([l.buffer(r['w']/2+.9,cap_style='flat') for l,r in RL])
def road_y(p):      # height of a side road beside the point, None if none is near
    b=None
    for l,r in RL:
        q=l.distance(Point(p))
        if abs(q-(r['w']/2-.05))<.25 and isinstance(r.get('y'),list): c=np.r_[0,np.cumsum(np.hypot(*np.diff(np.array(l.coords),axis=0).T))]; b=float(np.interp(l.project(Point(p)),c,r['y']))+.133-.0147*r['w']/2      # as the stage draws it: 5 in over the stored height, falling to its edges
    return b
BD=json.load(open('main/%s_town.json'%ST_)); ROOF=unary_union([Polygon(np.array(b['xz']).reshape(-1,2)).buffer(-.15) for b in BD['buildings']])
def big(g,a=.6): g=g.buffer(-.04).buffer(.04); return unary_union([q for q in getattr(g,'geoms',[g]) if q.area>a])
new=[]; 
for name,fr,mat,g,bays in rings:
    a=g.difference(HU).difference(ROADS).difference(ROOF)
    if name=='F1': a=unary_union([q for q in getattr(a,'geoms',[a]) if q.area>40])
    a=shapely.set_precision(big(a),.001); new.append([name,fr,mat,a,bays]); print('%-4s %-7s %5.0f m2 in the photo, %5.0f m2 laid new'%(name,mat,g.area,a.area))
NEW0=unary_union([x[3] for x in new])
# a slit between the laid pavement and the side road that goes on from it (12-29: Main Street's own mouth, 16 in by 2 in deep): filled as pavement
for l,r in RL:
    if r.get('cont')!=3: continue
    P=np.array(l.coords); u=(P[1]-P[0])/np.hypot(*(P[1]-P[0])); n_=np.array([u[1],-u[0]])*(r['w']/2-.03); g=Polygon([P[0]-u*2.6-n_,P[0]-u*.35-n_,P[0]-u*.35+n_,P[0]-u*2.6+n_]).difference(HU).difference(NEW0); g=big(g,.015)
    if .015<g.area<4: new.append(['gap %d'%r['st'],None,'gravel' if r.get('gravel') else 'asphalt',shapely.set_precision(g,.001),[]]); print('mouth of %s %d: %.2f m2 between the laid pavement and the road filled'%(r['name'] or r['cls'],r['st'],g.area))
NEW=unary_union([x[3] for x in new])
# ---- heights: the field (survey) smoothed, bound to what the lot joins
GX,GZ=np.array(d['gx']),np.array(d['gz']); GY=np.array(d['gy'],float); SD=np.array(d['sd'],float); IDX={(int(a),int(b)):i for i,(a,b) in enumerate(zip(GX,GZ))}
need=set(); b=NEW.buffer(46).bounds
for i in range(int(b[0]//2),int(b[2]//2)+2):
    for j in range(int(b[1]//2),int(b[3]//2)+2):
        if (i,j) not in IDX: need.add((i,j))
need=np.array(sorted(need)); q=need*2.; dn=shapely.distance(NEW,shapely.points(q)); need=need[dn<46]
if len(need):
    q=need*2.; lo,la=st.ll(q[:,0],q[:,1]); W_=__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/'; a,b=W_+'_tmp/rq_lots.json',W_+'_tmp/rh_lots.json'; json.dump([[round(float(x),8),round(float(y),8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',W_+'lidarnan.mjs',a,b],capture_output=True,text=True); assert r.returncode==0,r.stderr[-300:]
    h=np.array([np.nan if x is None else x for x in json.load(open(b))],float)-st.j['baseM']; KG=cKDTree(np.stack([GX*2.,GZ*2.],1)); far=SD>14; lo,la=0,0
    dq,iq=KG.query(q,k=12); ok=np.isfinite(h)&(np.abs(h)<900)
    # the survey's offset to the field where both are known: at the nearest field places
    P2=np.stack([GX*2.,GZ*2.],1)[iq[:,0]]; lo,la=st.ll(P2[:,0],P2[:,1]); json.dump([[round(float(x),8),round(float(y),8)] for x,y in zip(la,lo)],open(a,'w')); subprocess.run(['node',W_+'lidarnan.mjs',a,b],check=True,capture_output=True); h2=np.array([np.nan if x is None else x for x in json.load(open(b))],float)-st.j['baseM']; off=np.nanmedian(GY[iq[:,0]]-h2); h=np.where(ok,h+off,GY[iq[:,0]])
    n0=len(GX); GX=np.r_[GX,need[:,0]]; GZ=np.r_[GZ,need[:,1]]; GY=np.r_[GY,h]; SD=np.r_[SD,np.full(len(need),60.)]; d['ry']=list(d['ry'])+[d['ry'][i] for i in iq[:,0]]; IDX.update({(int(a),int(b)):n0+k for k,(a,b) in enumerate(need)}); print('field: %d places added, survey offset %.2f m'%(len(need),off))
def field(P,A_):
    P=np.atleast_2d(P); f=P/2.; c=np.floor(f).astype(int); u=f-c; o=np.zeros(len(P)); w=np.zeros(len(P))
    for k in range(4):
        dx,dz=k&1,k>>1; i=np.array([IDX.get((int(a)+dx,int(b)+dz),-1) for a,b in c]); q=np.where(dx,u[:,0],1-u[:,0])*np.where(dz,u[:,1],1-u[:,1]); q=np.where(i<0,0,q); o+=q*A_[i]; w+=q
    return o/np.maximum(w,1e-6)
def dens(r,step=1.6):
    r=np.array(r)[:-1]; o=[]
    for a,b in zip(r,np.roll(r,-1,0)): n=max(1,int(np.ceil(np.hypot(*(b-a))/step))); o+=[a+(b-a)*k/n for k in range(n)]
    return np.array(o)
def mesh(g,gstep,step=1.6):      # triangles whose edges hold the outline
    pts=[dens(r.coords,step) for r in [g.exterior]+list(g.interiors)]; b=g.bounds; X,Z=np.meshgrid(np.arange(b[0],b[2],gstep),np.arange(b[1],b[3],gstep),indexing='ij'); Q=np.stack([X.ravel(),Z.ravel()],1); Q=Q[shapely.contains_xy(g,Q[:,0],Q[:,1])]
    if len(Q): Q=Q[shapely.distance(g.boundary,shapely.points(Q))>gstep*.45]
    for turn in range(14):
        P=np.vstack(pts+[Q]); D=Delaunay(P); ed=set()
        for i,j in((0,1),(1,2),(2,0)): ed.update(map(tuple,np.sort(D.simplices[:,[i,j]],1).tolist()))
        at=0; miss=0; n_=[]
        for q in pts:
            n=len(q); o=[]
            for k in range(n):
                o.append(q[k]); e=(at+k,at+(k+1)%n)
                if np.hypot(*(q[(k+1)%n]-q[k]))>.06 and (min(e),max(e)) not in ed: o.append((q[k]+q[(k+1)%n])/2); miss+=1
            n_.append(np.array(o)); at+=n
        pts=n_
        if not miss: break
    P=np.vstack(pts+[Q]); t=Delaunay(P).simplices; c=P[t].mean(1); t=t[shapely.contains_xy(g,c[:,0],c[:,1])]; a=P[t]; ar=(a[:,1,0]-a[:,0,0])*(a[:,2,1]-a[:,0,1])-(a[:,1,1]-a[:,0,1])*(a[:,2,0]-a[:,0,0]); t=t[np.abs(ar)>1e-6]; ar=ar[np.abs(ar)>1e-6]; t[ar>0]=t[ar>0][:,::-1]; return P,t,sum(map(len,pts)),abs(ar).sum()/2/g.area
def solve(P,t,fix,yfix,goal,lam):      # smooth sheet through the bound corners that leans on the survey: |L y|^2 + lam |y-goal|^2
    n=len(P); e=np.unique(np.sort(np.concatenate([t[:,[0,1]],t[:,[1,2]],t[:,[2,0]]]),1),axis=0); w=1/np.maximum(np.hypot(*(P[e[:,0]]-P[e[:,1]]).T),.2); M=sp.coo_matrix((np.r_[w,w],(np.r_[e[:,0],e[:,1]],np.r_[e[:,1],e[:,0]])),(n,n)).tocsr(); dg=np.asarray(M.sum(1)).ravel(); lone=dg==0; goal=np.array(goal,float); dg[lone]=1; L=sp.identity(n)-sp.diags(1/dg)@M
    Q=(L.T@L+lam*sp.identity(n)).tocsr(); r=lam*goal; f=np.zeros(n,bool); f[fix]=True; y=np.array(goal,float); y[fix]=yfix; free=~f; y[free]=sl.spsolve(Q[free][:,free].tocsc(),(r-Q[:,f]@y[f])[free]); y[lone]=goal[lone]; return y
GS=GY.copy(); 
Kf=cKDTree(np.stack([GX*2.,GZ*2.],1)); inn=np.flatnonzero(shapely.distance(NEW,shapely.points(np.stack([GX*2.,GZ*2.],1)))<4); near_=Kf.query_ball_point(np.stack([GX[inn]*2.,GZ[inn]*2.],1),5.); GS[inn]=[np.average(GY[i],weights=np.exp(-((GX[i]*2-GX[k]*2)**2+(GZ[i]*2-GZ[k]*2)**2)/(2*2.6**2))) for i,k in zip(near_,inn)]
EDGE=[]; tops=[]; topn=[]; out={}
def add(k,m,P,y,t,u,w=None): out.setdefault((k,m),[]).append((P,y,t,u,w))
hb=HU.boundary; KK=lambda P:0
for x in new:
    name,fr,mat,g,bays=x; laid=[]
    for q in getattr(g,'geoms',[g]):
        P,t,nr,cov=mesh(q,2.2); goal=field(P,GS); fix=[]; yf=[]; HH,TT_=(HAU,THA) if name.startswith('gap') else (HU,TH); dh=shapely.distance(HH,shapely.points(P[:nr]))
        yt=TT_.at(P[:nr]+0)[0]
        for i in range(nr):
            if dh[i]<.03:
                y=yt[i]
                if y<-1e8: c=shapely.shortest_line(Point(P[i]),HH).coords[1]; y=TT_.at(np.array([c])+1e-4*(np.array(c)-P[i])/max(1e-9,np.hypot(*(np.array(c)-P[i]))))[0][0]
                if y>-1e8: fix.append(i); yf.append(y)
            else:
                y=road_y(P[i])
                if y is not None: fix.append(i); yf.append(y)
        y=solve(P,t,np.array(fix,int),np.array(yf),goal,.0015) if fix else solve(P,t,np.zeros(0,int),np.zeros(0),goal,.0015); a=P[t]; E=np.concatenate([t[:,[0,1]],t[:,[1,2]],t[:,[2,0]]]); gr=np.abs(y[E[:,0]]-y[E[:,1]])/np.maximum(np.hypot(*(P[E[:,0]]-P[E[:,1]]).T),.3)
        laid.append((P,y,t)); EDGE.append((P[:nr],y[:nr])); print('  %-4s %4.0f m2: %d corners bound to what is there; off the survey %.2f m in the middle, %.2f at most; steepest %.0f %%, 95 of 100 under %.0f %%; meshed %.1f %%'%(name,q.area,len(fix),np.median(np.abs(y-goal)),np.abs(y-goal).max(),gr.max()*100,np.percentile(gr,95)*100,cov*100))
        k=30+[n[0] for n in new].index(name); add(k,mat,P,y,t,np.c_[P[:,0],P[:,1]])
        T3=np.c_[P[:,0],y,P[:,1]][t]; tops.append(T3); topn.append(name)
    if not laid: continue
TN=soup.Top(np.concatenate(tops)); NU=unary_union(shapely.polygons(np.concatenate(tops)[:,:,[0,2]])).buffer(.004).buffer(-.004)
nb=0; allT=soup.Top(np.concatenate([HT]+tops))
WK=[soupT(p) for p in d['parts'] if p['m'] in('walk','ramp','curb') and len(p['t'])]; PB=unary_union([NU,HAU]).buffer(.004).difference(unary_union(shapely.polygons(np.concatenate(WK)[:,:,[0,2]])).buffer(.003)).buffer(-.08); shapely.prepare(PB)      # a bay line lies on pavement, never on the walk (12-29, 6,940 m)
for name,fr,mat,g,bays in new:
    k=30+[n[0] for n in new].index(name)
    for p0,p1,n,di,ln in bays:
        a,b=world(fr,*p0),world(fr,*p1); o=world(fr,p0[0]+di[0],p0[1]+di[1])-a; o/=np.hypot(*o)
        for i in range(n+1):
            s=a+(b-a)*i/n; m=max(2,int(ln/1.2)+1); q=np.linspace(0,ln,m); C=s+o*q[:,None]; r=np.array([o[1],-o[0]])*.055; Lp,Rp=C-r,C+r; yl,yr=allT.at(Lp)[0],allT.at(Rp)[0]; ok=(yl>-1e8)&(yr>-1e8)&~shapely.contains_xy(ROOF,C[:,0],C[:,1])&shapely.contains_xy(PB,C[:,0],C[:,1])
            if ok.sum()<2: continue
            j=np.flatnonzero(ok); j=j[(j-j[0])==np.arange(len(j))]
            if len(j)<2: continue
            Lp,Rp,yl,yr=Lp[j],Rp[j],yl[j],yr[j]; m=len(j); P=np.vstack([Lp,Rp]); y=np.r_[yl,yr]+.012; t=[]
            for c in range(m-1): t+=[(c,c+1,c+m),(c+1,c+m+1,c+m)]
            t=np.array(t); e=P[t]; ar=(e[:,1,0]-e[:,0,0])*(e[:,2,1]-e[:,0,1])-(e[:,1,1]-e[:,0,1])*(e[:,2,0]-e[:,0,0]); t[ar>0]=t[ar>0][:,::-1]; add(k,'white',P,y,t,np.r_[np.c_[np.zeros(m),q[j]],np.c_[np.ones(m),q[j]]]); nb+=1
# ---- the land around
FULL=unary_union([HU,NU]); NL=unary_union(shapely.polygons(np.concatenate([t for t,n in zip(tops,topn) if not n.startswith('gap')])[:,:,[0,2]])).buffer(.004).buffer(-.004); Z=NL.buffer(14.).difference(FULL).difference(ROADW.buffer(0)); lawnp=[Polygon(np.array(c['xz']).reshape(-1,2)).buffer(0) for c in BD['open']]; LAWN=unary_union(lawnp)
LT=[(p,soupT(p)) for p in d['parts'] if p['m'] in('verge','floor') and len(p['t'])]; OLD=np.concatenate([t for p,t in LT]); isv=np.concatenate([np.full(len(t),p['m']=='verge') for p,t in LT]); upm=soup.up(OLD); TO=soup.Top(OLD[upm]); isv=isv[upm]; OU=unary_union(shapely.polygons(OLD[upm][:,:,[0,2]])).buffer(.003); print('old land over the side roads: %.0f m2 of %.0f'%(OU.intersection(ROADW).area,OU.intersection(ROADW.buffer(3)).area))
cut=n1=0
for p,t in LT:
    V=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t'],int).reshape(-1,3); U=np.array(p['u'],float).reshape(-1,2); w=np.array(p['w'],float) if len(p.get('w') or ()) else None; Pg=shapely.polygons(t[:,:,[0,2]]); KEEPOUT=unary_union([NU,Z]); shapely.prepare(KEEPOUT); hit=np.flatnonzero(shapely.intersects(KEEPOUT,Pg)); kill=np.zeros(len(I),bool); nv,nu,nw,nt=[],[],[],[]
    for n in hit:
        r=Pg[n].difference(KEEPOUT)
        if r.area>Pg[n].area-1e-5: continue
        kill[n]=True; cut+=1; a3=t[n]; Mi=np.linalg.inv(np.array([a3[1]-a3[0],a3[2]-a3[0]])[:,[0,2]].T)
        for g in getattr(r,'geoms',[r]):
            if g.geom_type!='Polygon' or g.area<4e-4: continue
            for q in shapely.constrained_delaunay_triangles(g).geoms:
                if q.area<1e-5: continue
                z=np.array(q.exterior.coords)[:3]
                if (z[1,0]-z[0,0])*(z[2,1]-z[0,1])-(z[1,1]-z[0,1])*(z[2,0]-z[0,0])>0: z=z[::-1]
                f=(Mi@(z-a3[0][[0,2]]).T).T; f=np.c_[1-f.sum(1),f]; b0=len(V)+len(nv); nv+=list(f@a3); nu+=list(f@U[I[n]]); nt+=[b0,b0+1,b0+2]; n1+=1
                if w is not None: nw+=list(f@w[I[n]])
    p['t']=[int(x) for x in I[~kill].ravel()]+nt
    if nv:
        p['v']=[round(float(x),4) for x in np.r_[V.ravel(),np.ravel(nv)]]; p['u']=[round(float(x),4) for x in np.r_[U.ravel(),np.ravel(nu)]]
        if w is not None: p['w']=[round(float(x),4) for x in np.r_[w,nw]]
LE=[(p,soupT(p)) for p in d['parts'] if p['m'] in('verge','floor') and len(p['t'])]; REST=np.concatenate([t for p,t in LE]); TR=soup.Top(REST[soup.up(REST)]); RU=unary_union(shapely.polygons(REST[soup.up(REST)][:,:,[0,2]])).buffer(.003)
EP=np.vstack([a for a,_ in EDGE]); EY=np.concatenate([b for _,b in EDGE]); EB=NU.boundary; dl=[]; 
def edge_top(P):      # height of the lot's edge nearest to the point
    o=np.full(len(P),np.nan)
    for i,p in enumerate(P):
        c=np.array(shapely.shortest_line(Point(p),NU).coords[1]); v=c-p; v/=max(1e-9,np.hypot(*v)); y=TN.at(np.array([c+v*.004,c+v*.02]))[0]; y=y[y>-1e8]
        if len(y): o[i]=y[0]
    return o
stat=[]
for q in getattr(Z,'geoms',[Z]):
    if q.geom_type!='Polygon' or q.area<.3: continue
    q=shapely.set_precision(q,.001)
    for q in getattr(q,'geoms',[q]):
        if q.area<.3: continue
        q=Polygon(q.exterior,[r for r in q.interiors if Polygon(r).area>.02]); P,t,nr,cov=mesh(q,2.,1.6); pt=shapely.points(P); dn=shapely.distance(NU,pt); dh=shapely.distance(HU,pt); do=shapely.distance(RU,pt); G=field(P,GY); yo=TO.at(P)[0]; base=np.where((yo>-1e8)&(shapely.distance(OU,pt)<.01),yo,G)
        # where old land met a curb or a walk it keeps its height; against the lot it takes the lot's
        ye=edge_top(P); k=np.clip((dn-.25)/2.6,0,1); k=k*k*(3-2*k); k=np.maximum(k,np.where((dh<.05)&(dn>.05),1,0)); y=ye+(base-ye)*k; rest=TR.at(P)[0]; m=(do<.02)&(dn>.05); 
        if m.any(): miss=m&(rest<-1e8); y=np.where(m&~miss,rest,y)
        w=np.clip((np.minimum(dn,dh)-9.8)/4.,0,1); c=P[t].mean(1); dc=shapely.distance(NU,shapely.points(c)); j=TO.at(c)[1]; v=np.where(j>=0,isv[np.maximum(j,0)],False)|(dc<1.3)|shapely.contains_xy(LAWN,c[:,0],c[:,1]); u=np.c_[P[:,0],P[:,1]]
        if v.any(): add(29,'verge',P,y,t[v],u,w)
        if (~v).any(): add(29,'floor',P,y,t[~v],u,w)
        dl.append((P,y,t)); stat.append((q.area,cov))
print('land: %d triangles taken out or cut, %d of them laid again outside; %.0f m2 new around the lots, meshed %.1f %%; %d bay lines'%(cut,n1,sum(a for a,_ in stat),100*np.average([c for _,c in stat],weights=[a for a,_ in stat]),nb))
ks=sorted({p['k'] for p in d['parts']}); 
for (k,m),L in out.items():
    v,u,w,t=[],[],[],[]; n=0
    for P,y,tt,uu,ww in L:
        use=np.unique(tt); re=np.full(len(P),-1); re[use]=np.arange(len(use)); v+=[round(float(x),4) for x in np.c_[P[use,0],y[use],P[use,1]].ravel()]; u+=[round(float(x),4) for x in uu[use].ravel()]; t+=[int(x)+n for x in re[tt].ravel()]; n+=len(use)
        if ww is not None: w+=[round(float(x),4) for x in ww[use]]
    p=dict(k=k,m=m,v=v,u=u,t=t); p['w']=w; d['parts'].append(p)
# ---- the field
Q=np.stack([GX*2.,GZ*2.],1); pt=shapely.points(Q); dn=shapely.distance(NU,pt); i_=dn<=0; dn=np.where(i_,-shapely.distance(NU.boundary,pt),dn); 
if i_.any(): yy=TN.at(Q[i_])[0]; GY[np.flatnonzero(i_)]=np.where(yy>-1e8,yy,GY[i_])
TL=soup.Top(np.concatenate([np.c_[P[:,0],y,P[:,1]][t] for P,y,t in dl])); z=(~i_)&(dn<9.8); yy=TL.at(Q[z])[0]; GY[np.flatnonzero(z)]=np.where(yy>-1e8,yy,GY[z]); ch=(dn<SD).sum(); SD=np.minimum(SD,dn); keep=SD<46.2
d['gx']=[int(x) for x in GX[keep]]; d['gz']=[int(x) for x in GZ[keep]]; d['sd']=[round(float(x),2) for x in SD[keep]]; d['gy']=[round(float(x),2) for x in GY[keep]]; d['ry']=[float(x) for x in np.array(d['ry'])[keep]]
print('field: %d places nearer to pavement now, %d in all; side roads %d'%(ch,keep.sum(),len(d['roads']))); fl=0
for p in d['parts']:      # a face turned over is not drawn: turned back
    if p['m'] in('curbface',) or not len(p['t']): continue
    V=np.array(p['v'],float).reshape(-1,3); T=np.array(p['t'],int).reshape(-1,3); a=V[T]; cr=(a[:,1,0]-a[:,0,0])*(a[:,2,2]-a[:,0,2])-(a[:,2,0]-a[:,0,0])*(a[:,1,2]-a[:,0,2]); m=cr>1e-3
    if m.any(): T[m]=T[m][:,::-1]; p['t']=[int(x) for x in T.ravel()]; fl+=int(m.sum())
print(fl,'faces turned back'); safejson.save(d,A[2])
