# closes every open edge of the traced road's land in a finished brock_wide.json   closeland.py <in> <out> [<ground dump>]
#  1 joints: my pavement meets the old side roads' own height, eased over up to 6 m (20 ft)
#  2 the empty corridors of side roads that are no longer laid, pits and slits: filled, on the heights of their own rims
#  3 the land runs down to the ground (or the old side road) at its outer edge, 1 : 2
#  4 what still stands free by more than 1 in gets a face down into the ground
# Race pavement, its curbs and its paint do not move: nothing is touched within 9 m of the race line but by 2 and 4.
import sys,json,time,faulthandler,numpy as np,shapely
faulthandler.dump_traceback_later(110,repeat=False); _t0=time.time(); _p=print
def print(*a): _p("%5.1f s"%(time.time()-_t0),*a,flush=True)
from collections import defaultdict
from shapely.geometry import Point,Polygon,LineString,box
from shapely.ops import unary_union
from shapely.strtree import STRtree
from scipy.spatial import cKDTree,Delaunay
from soup import read,up,Top
IN=.0254; f,o=sys.argv[1:3]; d=json.load(open(f)); parts=d['parts']; G=read(sys.argv[3] if len(sys.argv)>3 else 'ground_b12.txt'); wp=np.array(json.load(open('wp.json')))
LAP=LineString(wp[1935:2364][:,[0,2]]); LAND=('verge','floor'); SOFT=('verge','floor','median'); PAV=('asphalt','gutter'); TOPS=('asphalt','gutter','curb','curbface','walk','concrete','median','verge','floor')
import re
old={k:v[up(v)] for k,v in G.items() if re.match(r'SideRoad_\d',k[0])}
ROADT=np.concatenate([v for k,v in old.items() if not k[0].endswith('_Edge') and 'Paint' not in k[1]]); EDGET=np.concatenate([v for k,v in old.items() if k[0].endswith('_Edge')])
RACET=np.concatenate([v[up(v)] for k,v in G.items() if k[0] in('Road','RoadEdge','KerbL','KerbR')]); GRT=np.concatenate([v[up(v)] for k,v in G.items() if k[0].startswith('GroundN')])
tROAD,tGR=Top(ROADT),Top(GRT); tOUT=Top(np.concatenate([ROADT,EDGET,RACET,GRT]))
def upoly(T): g=shapely.polygons(T[:,:,[0,2]]); return unary_union(list(g[shapely.area(g)>1e-9])).buffer(5e-4,join_style=2).buffer(-5e-4,join_style=2)
near=LAP.buffer(110); ROADP=upoly(ROADT[shapely.intersects(near,shapely.polygons(ROADT[:,:,[0,2]]))]); RACEP=upoly(RACET[shapely.intersects(near,shapely.polygons(RACET[:,:,[0,2]]))])
# ---- all parts as they will be built (land already drawn down to the ground where the builder does it)
V=[np.array(p['v'],float).reshape(-1,3) for p in parts]; TR=[np.array(p['t'],int).reshape(-1,3) for p in parts]; WT=[np.array(p['w'],float) if p['w'] else np.zeros(len(v)) for p,v in zip(parts,V)]; V0=[v.copy() for v in V]
for i,p in enumerate(parts):
    if p['m'] in LAND: y,_=tGR.at(V[i][:,[0,2]]); m=(WT[i]>0)&(y>-1e8); V[i][m,1]+=(y[m]-.07-V[i][m,1])*WT[i][m]
B0=[v.copy() for v in V]
def soup(kinds,verts=None): 
    T=[];I=[]
    for i,p in enumerate(parts):
        if p['m'] in kinds and len(TR[i]): T.append(V[i][TR[i]]); I+=[(i,j) for j in range(len(TR[i]))]
    return np.concatenate(T),I
def walkring(U,step=.25):
    P=[];N=[]
    for g in getattr(U,'geoms',[U]):
        for r in [g.exterior,*g.interiors]:
            m=max(3,int(r.length/step)); a=(np.arange(m)+.5)*r.length/m; p=shapely.get_coordinates(shapely.line_interpolate_point(r,a)); q=shapely.get_coordinates(shapely.line_interpolate_point(r,np.minimum(a+.02,r.length))); t=q-p; h=np.hypot(*t.T); ok=h>1e-6; p,t,h=p[ok],t[ok],h[ok]; n=np.c_[t[:,1],-t[:,0]]/h[:,None]
            s=shapely.contains_xy(U,*(p+n*.02).T); n[s]*=-1; P.append(p); N.append(n)
    return np.vstack(P),np.vstack(N)
def outside(X,own):
    a,_=tOUT.at(X); b,_=own.at(X); return np.maximum(a,b)
# ---- 1 the joints with the old side roads
AT,_=soup(('asphalt','gutter')); AP=upoly(AT); P,N=walkring(AP,.1); inn,_=Top(AT).at(P-N*.015); yr,_=tROAD.at(P+N*IN); m=(yr>-1e8)&(inn>-1e8)&(shapely.distance(LAP,shapely.points(P))>9.5); JP,JD=P[m],yr[m]-inn[m]
print('joints: %d places, my pavement over the old road by up to %.1f in, under it by up to %.1f in'%(m.sum(),-JD.min()/IN,JD.max()/IN)); kJ=cKDTree(JP); moved=0
JL=np.minimum(6.,np.maximum(1.5,shapely.distance(LAP,shapely.points(JP))-9.)); most=0
for i,p in enumerate(parts):
    X=V[i][:,[0,2]]; dd,j=kJ.query(X,k=6); w=1/(dd+.02)**2; dl=(JD[j]*w).sum(1)/w.sum(1); a=1-np.clip(dd[:,0]/JL[j[:,0]],0,1); a=a*a*(3-2*a); dy=dl*a; k=np.abs(dy)>.0005; V[i][k,1]+=dy[k]; moved+=k.sum()
    if k.any(): q=np.array([LAP.distance(Point(x)) for x in X[k]]); most=max(most,0); assert q.min()>8.5,q.min()
print('points moved for the joints',moved)
# ---- 2 fill: the empty corridors, pits, slits
def allsurf(): return soup(TOPS)
T,I=allsurf(); U=upoly(T); HARD=upoly(soup(('asphalt','gutter','curb','curbface','walk','concrete'))[0])
base=unary_union([Polygon(g.exterior,[r for r in g.interiors if Polygon(r).area>60]).simplify(.04) for g in getattr(U,'geoms',[U]) if g.area>.5]); near6=base.buffer(12,quad_segs=2); both=unary_union([base,ROADP.intersection(near6),RACEP.intersection(near6)]).simplify(.02); clos=both.buffer(4.6,join_style=1,quad_segs=4).buffer(-4.6,join_style=1,quad_segs=4).union(both)
_rn=json.dumps
for g in getattr(ROADP.buffer(.3),'geoms',[ROADP]):
    m=shapely.contains_xy(g,*JP.T)
    if m.any(): i_=np.nonzero(m)[0]; c_=JP[i_].mean(0); print('   joint at %.0f %.0f, %d m of the lap, %.0f m beside it: %d places, %.1f to %.1f in'%(*c_,4*(1935+int(np.hypot(*(wp[1935:2364][:,[0,2]]-c_).T).argmin())),LAP.distance(Point(c_)),len(i_),JD[i_].min()/IN,JD[i_].max()/IN))
print('closing ready'); F=clos.difference(U).difference(ROADP.buffer(.02)).difference(RACEP.buffer(.02))
# only what lies beside an open edge
P,N=walkring(U); tX=Top(T); iy,_=tX.at(P-N*.015); oy=outside(P+N*IN,tX); op=(iy-oy>1.5*IN)&(oy>-1e8); UN=U.buffer(6,quad_segs=2); shapely.prepare(UN)
def roadrim(own,step=.25):
    R_,NR=walkring(ROADP,step); k=shapely.contains_xy(UN,*R_.T); R_,NR=R_[k],NR[k]; a,_=tROAD.at(R_-NR*.015); b=outside(R_+NR*IN,own); return R_,NR,a,b,(b>-1e8)&(a>-1e8)
R_,NR,ra,rb,rk=roadrim(tX); ro=rk&(ra-rb>1.5*IN); print('edges of the old side roads within 6 m of mine: %d places, open by more than 1.5 in: %d'%(len(R_),ro.sum()))
OP=STRtree(shapely.points(np.vstack([P[op],R_[ro]]))); fills=[]; U3=U.buffer(.003,quad_segs=1); shapely.prepare(U3); print('regions',len(getattr(F,'geoms',[F])))
for g in getattr(F,'geoms',[F]):
    if g.geom_type!='Polygon' or g.area<2e-5: continue
    ring=any(True for h in ()) ; hit=len(OP.query(g.buffer(.06),predicate='intersects'))
    enclosed=shapely.boundary(g).difference(U3).length<.02
    if hit or (enclosed and g.area<.5): fills.append((g,enclosed))
print('open by more than 1.5 in before: %d places of %d | regions to fill: %d (%.0f m2), of them wholly enclosed %d'%(op.sum(),len(P),len(fills),sum(g.area for g,_ in fills),sum(e for _,e in fills)))
VK=np.vstack([V[i] for i,p in enumerate(parts) if p['m'] in TOPS]); KV=cKDTree(VK[:,[0,2]]); VP=np.concatenate([np.full(len(V[i]),i) for i,p in enumerate(parts) if p['m'] in TOPS]); tT=Top(T); trT=tT.tr; kinds=np.array([parts[i]['m'] for i,_ in I]); newtri=defaultdict(list); added=0
def onrim(x,z):
    e,j=KV.query((x,z)); 
    if e<.004:
        c=[k for k in KV.query_ball_point((x,z),.004)]; return VK[max(c,key=lambda k:VK[k][1] if False else -abs(KV.data[k][0]-x)-abs(KV.data[k][1]-z))].copy()
    y,j=tT.at([[x,z]],eps=.004); 
    if y[0]>-1e8: return np.array([x,y[0],z])
    b=(9,None)
    for k in trT.query(Point(x,z).buffer(.05)):
        q=T[k]
        for a in range(3):
            s=q[(a+1)%3]-q[a]; L=s[0]**2+s[2]**2
            if L<1e-12: continue
            u=min(1,max(0,((x-q[a][0])*s[0]+(z-q[a][2])*s[2])/L)); c=q[a]+u*s; h=np.hypot(c[0]-x,c[2]-z)
            if h<b[0]: b=(h,c)
    return b[1]
UB=U.buffer(.004,quad_segs=1); shapely.prepare(UB); print('fill')
for g,enc in fills:
    big=g.area>.3; rings=[]; 
    for r in [g.exterior,*g.interiors]:
        c=np.array(r.coords)[:-1]; q=[]
        for k in range(len(c)):
            a,b=c[k],c[(k+1)%len(c)]; n=max(1,int(np.hypot(*(b-a))/1.0)) if big else 1; q+=[a+(b-a)*t/n for t in range(n)]
        rings.append(np.array(q))
    P2=np.vstack(rings); on=shapely.contains_xy(UB,*P2.T); Y=np.full(len(P2),np.nan); X=P2.copy(); fix=np.zeros(len(P2),bool)
    for k in range(len(P2)):
        if on[k]:
            c=onrim(*P2[k]); 
            if c is not None: Y[k]=c[1]; X[k]=c[[0,2]]; fix[k]=True
    free=~fix
    if free.any():      # an outer edge: down on the ground, or on the old side road's edge where it runs along that
        yr,_=tROAD.at(X[free]+0); y2,_=tOUT.at(X[free]); rd=shapely.distance(ROADP,shapely.points(X[free]))<.05
        yg=y2-.07
        if rd.any():
            c=ROADP.buffer(-.03); q=X[free][rd]; nn=np.array([shapely.get_coordinates(shapely.ops.nearest_points(c,Point(p))[0])[0] for p in q]); h,_=tROAD.at(nn); yg[rd]=np.where(h>-1e8,h-.03,yg[rd])
        Y[free]=yg
    try: poly=Polygon(X[:len(rings[0])],[X[a:a+len(r)] for a,r in zip(np.cumsum([len(x) for x in rings[:-1]]),rings[1:])])
    except Exception: poly=g
    if not poly.is_valid or poly.area<1e-6: poly=None
    if poly is None: 
        X=P2; poly=g if big is False else g
    Q=np.zeros((0,2))
    if big:
        b=poly.bounds; xs,zs=np.meshgrid(np.arange(b[0],b[2],.9),np.arange(b[1],b[3],.9),indexing='ij'); zs=zs+0; xs[:,::2]+=.45; Q=np.c_[xs.ravel(),zs.ravel()]; Q=Q[shapely.contains_xy(poly.buffer(-.35),*Q.T)] if len(Q) else Q
    # the rims' heights spread over the inside (smallest bending: every inner point is the mean of its neighbours)
    tri=[]
    pts=[tuple(p) for p in X]+[tuple(p) for p in Q]; idx={}
    for k,p in enumerate(pts): idx.setdefault((round(p[0],5),round(p[1],5)),k)
    if len(Q):
        D=Delaunay(np.array(pts)); t=D.simplices; c=np.array(pts)[t].mean(1); inside=shapely.contains_xy(poly,*c.T); t=t[inside]; ar=shapely.area(shapely.polygons(np.array(pts)[t])); t=t[ar>1e-7]
        cov=unary_union(list(shapely.polygons(np.array(pts)[t]))) if len(t) else None
        if cov is None or poly.symmetric_difference(cov).area>.01*poly.area+.002: # the plain mesh does not keep the outline: cut along it
            t=None
    else: t=None
    if t is None:
        Q=np.zeros((0,2)); t=[]
        for a in shapely.constrained_delaunay_triangles(poly).geoms:
            c=[]
            for x,z in list(a.exterior.coords)[:3]:
                k=idx.get((round(x,5),round(z,5)))
                if k is None: k=int(np.hypot(X[:,0]-x,X[:,1]-z).argmin())
                c.append(k)
            if len(set(c))==3: t.append(c)
        t=np.array(t,int).reshape(-1,3); pts=[tuple(p) for p in X]
    if not len(t): continue
    A=np.array(pts); H=np.r_[Y,np.zeros(len(A)-len(Y))]
    if len(A)>len(Y):
        nb=defaultdict(set)
        for a,b,c in t: nb[a]|={b,c}; nb[b]|={a,c}; nb[c]|={a,b}
        ii=np.arange(len(Y),len(A)); ii=np.array([k for k in ii if nb[k]]); pos={k:n for n,k in enumerate(ii)}; M=np.zeros((len(ii),len(ii))); R=np.zeros(len(ii))
        for k in ii:
            for j in nb[k]:
                w=1/np.hypot(*(A[k]-A[j])); M[pos[k],pos[k]]+=w
                if j in pos: M[pos[k],pos[j]]-=w
                else: R[pos[k]]+=w*H[j]
        H[ii]=np.linalg.solve(M,R)
    # which surface: that of the land beside it; between hard edges only, theirs
    c=np.array(g.representative_point().coords[0]); cand=trT.query(g.buffer(.03),predicate='intersects'); ks=kinds[cand]; soft=[k for k,m_ in zip(cand,ks) if m_ in SOFT]
    if soft: vv=sum(T_area for T_area in shapely.area(shapely.polygons(T[[k for k in soft if kinds[k]=='verge']][:,:,[0,2]]))) if any(kinds[k]=='verge' for k in soft) else 0; nm='verge' if any(kinds[k]=='verge' for k in soft) else kinds[soft[0]]; ref=[k for k in soft if kinds[k]==nm]
    else:
        pr=[m_ for m_ in ('walk','concrete','gutter','curb','asphalt') if m_ in ks]
        if not pr: continue
        nm=pr[0]; ref=[k for k in cand if kinds[k]==nm]
    e=T[ref].mean(1)[:,[0,2]]; kk=ref[int(np.hypot(*(e-c).T).argmin())]; n_,j_=I[kk]; newtri[n_].append((np.c_[A[:,0],H,A[:,1]],t,(n_,j_))); added+=len(t)
def append(n,P3,t,ref=None):
    """new points and triangles at the end of a part; seen from above"""
    p=parts[n]; b=len(V[n]); a=P3[t]; det=(a[:,1,0]-a[:,0,0])*(a[:,2,2]-a[:,0,2])-(a[:,2,0]-a[:,0,0])*(a[:,1,2]-a[:,0,2]); t=t.copy(); fl=det>0; t[fl]=t[fl][:,::-1]
    us=np.array(p['u'],float).reshape(-1,2); uv=np.zeros((len(P3),2))
    if p['m'] not in SOFT and ref is not None:
        q=V[n][TR[n][ref[1]]]; X=np.c_[q[:,[0,2]],np.ones(3)]
        if abs(np.linalg.det(X))>1e-7: uv=np.c_[P3[:,[0,2]],np.ones(len(P3))]@np.linalg.solve(X,us[TR[n][ref[1]]])
        else: uv=np.tile(us[TR[n][ref[1]][0]],(len(P3),1))
    V[n]=np.vstack([V[n],P3]); B0[n]=np.vstack([B0[n],np.full((len(P3),3),np.nan)]); WT[n]=np.r_[WT[n],np.zeros(len(P3))]; TR[n]=np.vstack([TR[n],t+b]); p['u']+=[round(float(x),4) for x in uv.ravel()]
for n,L in newtri.items():
    for P3,t,ref in L: append(n,P3,t,ref)
print('triangles added to fill',added); tN=tGR
for g,e in sorted(fills,key=lambda x:-x[0].area)[:16]:
    c=np.array(g.representative_point().coords[0]); y,_=Top(np.concatenate([P3[t] for L in newtri.values() for P3,t,_ in L])).at([c]); z,_=tGR.at([c]); i_=int(np.hypot(*(wp[1935:2364][:,[0,2]]-c).T).argmin()); print('   filled %.1f m2 at %.0f %.0f (%d m, %.0f m beside), %.2f m over the ground, enclosed %s'%(g.area,*c,4*(1935+i_),LAP.distance(Point(c)),y[0]-z[0],e))
# ---- 3 the land runs down at its outer edge
for turn in range(3):
    T,I=allsurf(); U=upoly(T); P,N=walkring(U,.2); tX=Top(T); iy,_=tX.at(P-N*.015); oy=outside(P+N*IN,tX); q=(iy-oy>.75*IN)&(oy>-1e8); nr=shapely.distance(ROADP,shapely.points(P)); jr=shapely.get_coordinates(shapely.ops.nearest_points(ROADP,Point(0,0))[0]) if False else None; q&=~((nr<1.5)&(iy-oy>4*IN)); C=P[q]; CT=iy[q]-oy[q]+.05
    # and where land lies on an old side road's pavement it goes under it
    LT,_=soup(LAND); LP=upoly(LT).intersection(ROADP); LP=unary_union([g for g in getattr(LP,'geoms',[LP]) if g.area<40])
    if not LP.is_empty:
        b=LP.bounds; X,Z=np.meshgrid(np.arange(b[0],b[2],.3),np.arange(b[1],b[3],.3)); K=np.c_[X.ravel(),Z.ravel()]; K=K[shapely.contains_xy(LP.buffer(.05),*K.T)]; h,_=tROAD.at(K); yl,_=Top(LT).at(K); k=(h>-1e8)&(yl>h-.05)&(yl-h<1.5); C=np.vstack([C,K[k]]); CT=np.r_[CT,yl[k]-h[k]+.06]; print('  land over old pavement: %.1f m2'%LP.area, [(round(g.area,1),'%.0f %.0f'%g.centroid.coords[0]) for g in sorted(getattr(LP,'geoms',[LP]),key=lambda g:-g.area)[:8]] if turn==0 else '')
    kC=cKDTree(C); dn=0; mx=0; big_=[]
    for i,p in enumerate(parts):
        if p['m'] not in LAND: continue
        X=V[i][:,[0,2]]; hd=shapely.distance(HARD,shapely.points(X)); lap=shapely.distance(LAP,shapely.points(X)); D,j=kC.query(X,k=60,distance_upper_bound=5.); bad=j==len(C); jj=np.where(bad,0,j); e_=np.clip(1-np.maximum(np.where(bad,99,D)-.13,0)/np.clip(2.2*CT[jj],.8,5.),0,1); t=(CT[jj]*np.where(bad,0,e_*(2-e_) if False else e_)).max(1); a=np.clip((hd-.03)/.5,0,1); y=V[i][:,1].copy(); low=y-t; ny=y+(low-y)*np.where(hd<.03,0,np.maximum(a,.25)); k=y-ny>.001; mx=max(mx,(y-ny).max()) if len(y) else mx; V[i][k,1]=ny[k]; dn+=k.sum(); big_+=[(round(float(a_),2),'%.0f %.0f'%tuple(x_),4*(1935+int(np.hypot(*(wp[1935:2364][:,[0,2]]-x_).T).argmin())),round(LAP.distance(Point(x_)))) for a_,x_ in zip((y-ny)[k],X[k]) if a_>.5]
    print('turn %d: open places %d, land points lowered %d, most %.2f m'%(turn,q.sum(),dn,mx)); by=defaultdict(list)
    for a_,x_,s_,l_ in big_: by[(s_//40*40,l_//10*10)].append((a_,x_))
    print('   lowered by more than 0.5 m (lap, beside): '+'; '.join('%d,%d: %d up to %.1f at %s'%(k[0],k[1],len(v),*max(v)) for k,v in sorted(by.items())))
# ---- 4 a face under what still stands free
T,I=allsurf(); U=upoly(T); tT=Top(T); dbg=[]; nf=0; L=0; byk=defaultdict(int)
kt=[parts[i]['m'] for i,_ in I]
def faces(U,own,mine):
  global nf,L
  for g in getattr(U,'geoms',[U]):
      for r in [g.exterior,*g.interiors]:
          c=np.array(r.coords)[:-1]; q=[]
          for k in range(len(c)):
              a,b=c[k],c[(k+1)%len(c)]; n=max(1,int(np.hypot(*(b-a))/.5)); q+=[a+(b-a)*t/n for t in range(n)]
          q=np.array(q); n=len(q); a,b=q,np.roll(q,-1,0); t=b-a; h=np.hypot(*t.T); ok=h>1e-5; ok=ok if mine else ok&shapely.contains_xy(UN,*((a+b)/2).T); nn=np.c_[t[:,1],-t[:,0]]/np.maximum(h,1e-9)[:,None]; mid=(a+b)/2; s=shapely.contains_xy(U,*(mid+nn*.01).T); nn[s]*=-1
          def lev(p,k): y,j=own.at(p-nn*k); return y,j
          ya,ja=lev(a+t*1e-3,.006); yb,_=lev(b-t*1e-3,.006); ym,jm=lev(mid,.006); g1=outside(a+nn*IN,tT); g2=outside(b+nn*IN,tT); gm=outside(mid+nn*IN,tT); g0=np.minimum(np.minimum(g1,g2),gm); g0=np.where(g0<-1e8,ym-1,g0); open_=ok&(ym>-1e8)&(np.maximum(np.maximum(ya-g1,yb-g2),ym-gm)>.9*IN)&(np.minimum(np.minimum(g1,g2),gm)>-1e8)
          for k in np.nonzero(open_)[0]:
              y1=ya[k] if ya[k]>-1e8 else ym[k]; y2=yb[k] if yb[k]>-1e8 else ym[k]; m_=kt[jm[k]] if mine else 'floor'; w='curbface' if m_ not in SOFT else 'floor'; kk=parts[I[jm[k]][0] if mine else VP[KV.query(mid[k])[1]]]['k']
              pt=next((x for x,p in enumerate(parts) if p['m']==w and p['k']==kk),None)
              if pt is None: pt=min((x for x,p in enumerate(parts) if p['m']==w),key=lambda x:abs(parts[x]['k']-kk))
              lo=min(g0[k]-.12,y1-.05,y2-.05); e=-nn[k]*.002; A,B_=a[k]+e,b[k]+e; P3=np.array([[A[0],y1,A[1]],[B_[0],y2,B_[1]],[B_[0],lo,B_[1]],[A[0],lo,A[1]]]); tt=np.array([[0,1,2],[0,2,3]])
              nv=np.cross(P3[1]-P3[0],P3[2]-P3[0]); 
              if nv[0]*nn[k][0]+nv[2]*nn[k][1]<0: tt=tt[:,::-1]
              b0=len(V[pt]); V[pt]=np.vstack([V[pt],P3]); B0[pt]=np.vstack([B0[pt],np.full((4,3),np.nan)]); WT[pt]=np.r_[WT[pt],np.zeros(4)]; TR[pt]=np.vstack([TR[pt],tt+b0]); u=float(h[k]); parts[pt]['u']+=[0,0,round(u,4),0,round(u,4),round(float(y2-lo),4),0,round(float(y1-lo),4)]; nf+=1; L+=h[k]; byk[w]+=1; dbg.append((round(float(ym[k]-gm[k])/IN,1),round(float(ya[k]-g1[k])/IN,1),round(float(yb[k]-g2[k])/IN,1),round(float(h[k]),3),'%.1f %.1f'%tuple(mid[k]),w,round(LAP.distance(Point(mid[k])))))
faces(ROADP,tROAD,False); print('   faces under the edges of old side roads',nf); import steps as ST
def own3():
    ii=[i for i,p in enumerate(parts) if p['m'] not in('white','yellow','ramp') and len(TR[i])]; return np.concatenate([V[i][TR[i]] for i in ii]),np.concatenate([[parts[i]['m']]*len(TR[i]) for i in ii])
VA=np.vstack([V[i] for i,p in enumerate(parts) if p['m'] in TOPS]); KA=cKDTree(VA[:,[0,2]]); PA=np.concatenate([np.full(len(V[i]),i) for i,p in enumerate(parts) if p['m'] in TOPS]); buf=defaultdict(list); byk=defaultdict(int); nr_=0
P,N,D_,g_,k_,l_,e1,e2=ST.steps(*own3(),lim=1.,ends=True)
for j in range(len(P)):
    w='curbface' if k_[j] not in SOFT or D_[j]<.25 or LAP.distance(Point(P[j][0],P[j][2]))<12 else 'floor'; kk=parts[PA[KA.query(P[j][[0,2]])[1]]]['k']; pt=next((x for x,p in enumerate(parts) if p['m']==w and p['k']==kk),None)
    if pt is None: pt=min((x for x,p in enumerate(parts) if p['m']==w),key=lambda x:abs(parts[x]['k']-kk))
    e=np.array([N[j][0],0,N[j][1]])*.002; lo=g_[j]-.1; A,B_=e1[j]+e,e2[j]+e; P3=np.array([A,B_,[B_[0],min(lo,B_[1]-.03),B_[2]],[A[0],min(lo,A[1]-.03),A[2]]]); buf[pt].append((P3,N[j])); byk[w]+=1; nf+=1; L+=l_[j]; nr_+=LAP.distance(Point(P[j][0],P[j][2]))<8.5
for pt,Q in buf.items():
    for P3,n in Q:
        tt=np.array([[0,1,2],[0,2,3]]); nv=np.cross(P3[1]-P3[0],P3[2]-P3[0]); b0=len(V[pt]); u=float(np.hypot(*(P3[1]-P3[0])[[0,2]]))
        if nv[0]*n[0]+nv[2]*n[1]<0: tt=tt[:,::-1]
        V[pt]=np.vstack([V[pt],P3]); B0[pt]=np.vstack([B0[pt],np.full((4,3),np.nan)]); WT[pt]=np.r_[WT[pt],np.zeros(4)]; TR[pt]=np.vstack([TR[pt],tt+b0]); a0=float(P3[0]@[1,0,1])%4; parts[pt]['u']+=[round(a0,4),0,round(a0+u,4),0,round(a0+u,4),round(float(P3[1][1]-P3[2][1]),4),round(a0,4),round(float(P3[0][1]-P3[3][1]),4)]
P,N,D_,g_,k_,l_=ST.steps(*own3()); print('faces at open steps, of them within 8.5 m of the race line %d; steps over 1 in left open: %d'%(nr_,len(P)))
print('faces under free edges: %d, %.0f m of outline'%(nf,L),dict(byk))
T,I=allsurf(); U=upoly(T); tX=Top(T); P,N=walkring(U); iy,_=tX.at(P-N*.015); oy=outside(P+N*IN,tX); a_=((iy-oy>2*IN)&(oy>-1e8)).sum(); R_,NR,ra,rb,rk=roadrim(tX); print('left open by more than 2 in (before faces count): mine %d of %d, old roads %d of %d'%(a_,len(P),(rk&(ra-rb>2*IN)).sum(),len(R_)))
with open('rims_road.txt','w') as f_:
    for p,n in zip(R_,NR): f_.write('R.0 '+' '.join('%.3f'%x for x in (*p,*(p-n*.015),*(p+n*IN),*(p+n*.3)))+'\n')
# ---- write: what did not move stays letter for letter
ch=0; race=0
for i,p in enumerate(parts):
    n0=len(V0[i]); y=V[i][:,1]; mv=np.zeros(len(y),bool); mv[:n0]=np.abs(y[:n0]-B0[i][:n0,1])>5e-4; v=[]
    nv=V[i].copy(); nv[:n0][~mv[:n0]]=V0[i][~mv[:n0]]; w=WT[i].copy(); w[:n0][mv[:n0]]=0; ch+=mv.sum()
    if mv.any() and p['m'] not in LAND: race+=int((shapely.distance(LAP,shapely.points(V[i][:n0][mv[:n0]][:,[0,2]]))<8.5).sum())
    p['v']=[round(float(x),3) if k>=3*n0 or mv[k//3] else x for k,x in enumerate(nv.ravel().tolist())]; p['t']=[int(x) for x in TR[i].ravel()]
    if p['w']: p['w']=[round(float(x),2) for x in w]
    assert len(p['v'])==3*len(p['u'])//2 and (not p['w'] or len(p['w'])*3==len(p['v'])),(p['m'],len(p['v']),len(p['u']),len(p['w']))
print('points moved %d, of pavement, curb or paint within 8.5 m of the race line %d'%(ch,race)); json.dump(d,open(o,'w',newline=''),separators=(',',':')); print('written',o,len(open(o).read()))

json.dump(dbg,open('faces_dbg.json','w'))
