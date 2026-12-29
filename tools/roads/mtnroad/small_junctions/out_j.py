from scipy.ndimage import gaussian_filter1d
# out_town.py <out.json> : mesh.py's parts of a town street (MTN_REG) -> the piece's own file; join.py puts two pieces together
import os,sys; os.environ.setdefault('MTN_REG','regions_j'); sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); sys.path.insert(0,__import__('os').path.dirname(__file__)); sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/jn')
from mesh import *
from mesh import _REG
import subprocess
R_=_REG; T_=R_.T; F0,F1=I0*4.,I1*4.; CL=230.; chunks={}
def near_s(P): d,i=TR.query(P); return rs[i]
def road_uv(P): t,v=R_.toY(P); return np.stack([v,t-R_.OFF],1)
def push(name,P,y,t,u):
    k=np.floor((near_s(P[t].mean(1))-S0+8)/CL).astype(int)
    for kk in np.unique(k):
        tt=t[k==kk]; ui,inv=np.unique(tt.ravel(),return_inverse=True); C=chunks.setdefault((max(int(kk),0),name),[0,[],[],[],[]])
        C[3].append(inv.reshape(-1,3)+C[0]); C[1].append(np.column_stack([P[ui,0],y[ui],P[ui,1]])); C[2].append(u[ui][:,:2]); C[4].append(u[ui][:,2] if u.shape[1]>2 else np.zeros(len(ui))); C[0]+=len(ui)
if not R_.GRAV.is_empty:      # a gravel place is gravel to its rim: the edge band the mesher lays as asphalt goes over to it
    _g=R_.GRAV.buffer(.7).difference(R_.ROAD.buffer(.12)).difference(R_.PAVE.difference(R_.GRAV.buffer(.02)).buffer(-.3).buffer(.3)); L=[]      # ... but not into the asphalt of a side road beside it (12-29: teeth)
    for P,y,t,u in parts['asphalt']:
        if not len(t): continue
        m=shapely.contains_xy(_g,*P[t].mean(1).T); L.append((P,y,t[~m],u)); parts.setdefault('gravel',[]).append((P,y,t[m],None))
    parts['asphalt']=L
for name,L in parts.items():
    for P,y,t,u in L:
        if len(t): push(name,P,y,t,road_uv(P) if name in('asphalt','gutter','walk','concrete','curb','curbface') else (u if u is not None else P.copy()))
J={'from':F0,'to':F1,'cl':CL,'parts':[]}
for (k,name),C in sorted(chunks.items()):
    v=np.vstack(C[1]); u=np.vstack(C[2]); t=np.vstack(C[3]); J['parts'].append({'k':k,'m':name,'w':[round(float(x),2) for x in np.concatenate(C[4])] if name in('verge','floor') else [],'v':[round(float(x),3) for x in v.ravel()],'u':[round(float(x),3) for x in u.ravel()],'t':[int(x) for x in t.ravel()]})
print('parts',len(J['parts']),'triangles',{n:sum(len(p['t'])//3 for p in J['parts'] if p['m']==n) for n in parts})
# ---- the field: every 2 m within 46 m of the paved and raised outline
HARD=unary_union([FULL,W2]).buffer(.6).buffer(-.6); b=HARD.buffer(46).bounds; gx=np.arange(math.floor(b[0]/2),math.ceil(b[2]/2)+1); gz=np.arange(math.floor(b[1]/2),math.ceil(b[3]/2)+1); X,Z=np.meshgrid(gx*2.,gz*2.,indexing='ij'); N=np.stack([X.ravel(),Z.ravel()],1); GI=np.stack(np.meshgrid(gx,gz,indexing='ij'),-1).reshape(-1,2); m=shapely.contains_xy(HARD.buffer(46),N[:,0],N[:,1])
for s_,sg in (((S1,1),) if R_.NOEND0 else ((S0,-1),(S1,1))):
    C_=S.at(s_); r_=S.right(s_); t_=np.array([-r_[1],r_[0]])*sg; pt_=shapely.points(N); m&=~(((N-C_)@t_>.01)&(shapely.distance(LineString([C_-r_*3.3,C_+r_*3.3]),pt_)<=shapely.distance(FULL,pt_)+.1))
N=N[m]; GI=GI[m]; pt=shapely.points(N); sd=shapely.distance(HARD.boundary,pt); sd=np.where(shapely.contains_xy(HARD,*N.T),-sd,sd); d,ye=near_edge(N); Y=np.where(shapely.contains_xy(PAVE,*N.T),surf(N),ye)
VP=np.vstack([p for p,y in YV['v']]+[CP]); VY=np.concatenate([y for p,y in YV['v']]+[cy]); Tv=cKDTree(VP); dv,iv=Tv.query(N,k=4); w=1/(dv+.05)**2; w/=w.sum(1,keepdims=True); Gd=np.where(dv[:,0]<2.,(VY[iv]*w).sum(1),lidar(N,2.)+land_off(N))
J['gx']=[int(x) for x in GI[:,0]]; J['gz']=[int(x) for x in GI[:,1]]; J['sd']=[round(float(x),2) for x in sd]; J['ry']=[round(float(x)-LIFT,2) for x in Y]; J['gy']=[round(float(x),2) for x in Gd]; J['band']=BAND; print('field nodes',len(N))
# ---- the race's tables, one value a waypoint: free pavement each side of the lap's line, the lanes' middles
wi=np.arange(I0,I1+1); st_=np.array([WS[i] for i in wi]); tq=np.array([R_.tw(i) for i in wi]); vq=np.array([R_.vw(i) for i in wi])-R_.shift(tq); road=R_.ROAD
wl=vq-R_.edge('CL',tq); wr=R_.edge('PR',tq)-vq; ease=lambda a,g: np.minimum.reduce([np.roll(np.pad(a,(60,60),mode='edge'),k)[60:-60]+abs(k)*g for k in range(-20,21)]); wl,wr=np.clip(ease(wl,.8),2.,12.),np.clip(ease(wr,.8),2.,12.)
el=np.interp(tq,*R_.line(T_.EL)); er=np.interp(tq,*R_.line(T_.ER)); a_,b_=R_.neck_(tq); mix=lambda v,e: v+(e-v)*np.maximum(a_,b_); yq=gaussian_filter1d(R_.yv(np.arange(R_.T0,R_.T1,.5)),3.); yq=np.interp(tq,np.arange(R_.T0,R_.T1,.5),yq); cl_=R_.edge('CL',tq); fl=mix((np.interp(tq,*np.array(T_.OWNM,float).T) if hasattr(T_,'OWNM') else np.maximum((yq+er)/2,yq+np.minimum(1.6,er/2)))-vq,1.6); yb=np.minimum(yq,np.interp(tq,*np.array(T_.OTHY,float).T)) if hasattr(T_,'OTHY') else yq; bk=mix(np.maximum(np.minimum((yb+np.maximum(el,cl_+.2))/2,yb-np.minimum(1.55,(yb-el)/2 if hasattr(T_,'OTHY') else -el/2)),cl_+1.2)-vq,-1.6)      # middles between the yellow and the edge, past the curb's nose at the junction
if R_.NOEND0: _q=(tq<24)&(fl-1.6>1.4); fl=np.where(_q,3.0,fl)      # where the cars stand on the grid (14 to 34 m) the lane's middle is no further off than their places: nobody swerves at GO
J['i0']=int(I0); J['half0']=1.6
for k,a in (('wl',wl),('wr',wr),('lf',fl-1.6),('lb',bk+1.6),('own',fl-1.6)): J[k]=[round(float(x),2) for x in a]
print('room left of the lap line %.1f to %.1f, right %.1f to %.1f; right lane %.1f to %.1f from it'%(wl.min(),wl.max(),wr.min(),wr.max(),fl.min(),fl.max()))
J['wild']=1; J.update(bridges=T_.BRIDGES) if hasattr(T_,'BRIDGES') else 0; J['noBack']=[]; J['divided']=[]; J['drop']=[r['st'] for r in R_._old if not r.get('turned') and (S0-2<=float(R_._s[int(np.hypot(*(R_._T-np.array(r['xz'][:2])).T).argmin())])<=S1+2 and np.hypot(*(R_._T-np.array(r['xz'][:2])).T).min()<6 or r['st'] in getattr(T_,'DROP',[]))]      # by the place its mouth lies at: the file's own stations run up to 45 m ahead of the lap's (NC 226A)
# ---- the roads and drives that go on
def lidarx(q):
    o=np.array([(a,b) for a in(-1.5,0,1.5) for b in(-1.5,0,1.5)]); X=(q[:,None]+o[None]).reshape(-1,2); lo,la=S.ll(X[:,0],X[:,1]); a,b=R_.MD+'rq.json',R_.MD+'rh.json'
    json.dump([[round(x,8),round(y,8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',W+'lidar.mjs',a,b,'net'],capture_output=True,text=True); assert r.returncode==0,r.stderr[-300:]
    h=np.array(json.load(open(b)),float).reshape(-1,9)-S.j['baseM']; assert np.isfinite(h).all() and np.abs(h).max()<1500; return np.median(h,1)
J['roads']=[]
for q in R_.SIDES:
    X=q['X']; nB=q['nB']; yq=q['yq'] if q['yq'] is not None else gaussian_filter1d(lidarx(X[nB:])+land_off(X[nB:])-.132,1.5,mode='nearest'); _l=gaussian_filter1d(lidarx(X[nB:])+land_off(X[nB:])-.132,2.5,mode='nearest'); _w=q['yq'] is not None and np.abs(yq-_l).max()>1.2
    if _w: print('  %s: the old road lay up to %.1f ft off the survey (%.1f ft in the middle), now on it'%(q['k'],np.abs(yq-_l).max()*3.28,np.median(np.abs(yq-_l))*3.28)); _o=yq; yq=_l
    if _w and q['rd'] and q['rd'].get('st2',-1)>=0: _e=np.r_[np.cumsum(np.hypot(*np.diff(X[nB:][::-1],axis=0).T))[::-1],0]; _b=np.clip((_e-25)/30,0,1); yq=_o+(yq-_o)*_b*_b*(3-2*_b)      # its other mouth stays the one the stage made
    yA=float(np.median(yq[:3])) if q.get('free') else float(surf(q['A'][None])[0])-.132; s=np.linspace(0,1,nB+1)[:-1]; _c=np.r_[0,np.cumsum(np.hypot(*np.diff(X,axis=0).T))]; _k=min(len(yq)-1,max(1,int(np.searchsorted(_c[nB:]-_c[nB],8.)))); _sl=np.clip((yq[_k]-yq[0])/max(_c[nB+_k]-_c[nB],.1),-.2,.2); y=np.concatenate([yq[0]-_sl*(_c[nB]-_c[:nB]),yq]); _u=np.clip(_c/18.,0,1); y=y+(yA-y[0])*(1-_u*_u*(3-2*_u));      # 12-29: what is left between the laid mouth and the survey goes out over 60 ft, not over the first 6
    _ds=np.maximum(np.hypot(*np.diff(X,axis=0).T),.1); _G=max(.22,float(np.percentile(np.abs(np.diff(yq))/_ds[-len(yq)+1:],80)) if len(yq)>3 else .22)
    for _i in range(1,len(y)): y[_i]=np.clip(y[_i],y[_i-1]-_G*_ds[_i-1],y[_i-1]+_G*_ds[_i-1])      # no step in grade where the laid mouth hands over to the survey
    g=np.abs(np.diff(y))/np.maximum(np.hypot(*np.diff(X,axis=0).T),.1); print('  %-18s %-22s at %.0f, mouth %.1f m, way %.1f, %.0f m, steepest %.0f %%'%(q['k'],q['name'] or q['cls'],q['st'],q['w0'],q['w'],np.hypot(*np.diff(X,axis=0).T).sum(),100*g.max()))
    R1=(dict(st=q['st'],side=1,angle=90.,cls=q['cls'],name=q['name'],ref='',w=float(q['w']),w0=q['w0'],gravel=int(q['grav']),centre=int(q['cls'] in('primary','residential') and q['w']>5),edge=0,stop=0,through=0,oneway=0,st2=-1.,side2=0,cont=3,lenM=float(np.hypot(*np.diff(X,axis=0).T).sum()),meet=0,bridges=[],xz=[round(float(x),2) for x in X.ravel()],y=[round(float(v),3) for v in y]))
    if q['rd'] and q['rd'].get('st2',-1)>=0:      # a road that comes back to the lap: two roads that meet halfway, the second from its own mouth as the stage builds it
        c=np.r_[0,np.cumsum(np.hypot(*np.diff(X,axis=0).T))]; m=int(np.abs(c-c[-1]*.5).argmin()); r=q['rd']; R1.update(xz=[round(float(x),2) for x in X[:m+1].ravel()],y=[round(float(v),3) for v in y[:m+1]],lenM=float(c[m]),meet=1)
        A2=X[::-1][:len(X)-m]; t=S.at(r['st2']+3)-S.at(r['st2']-3); w=A2[min(3,len(A2)-1)]-A2[0]; an=np.degrees(np.arccos(abs(t@w)/np.hypot(*t)/np.hypot(*w)))
        R2=dict(r,gravel=int(q['grav']),st=r['st2'],side=r['side2'],st2=-1.,side2=0,angle=float(an),meet=1,lenM=float(c[-1]-c[m]),xz=[round(float(x),2) for x in A2.ravel()],y=[round(float(v),3) for v in y[::-1][:len(X)-m]]); J['roads'].append(R2); print('  %s comes back at %.0f m: two roads that meet %.0f m from here'%(q['k'],r['st2'],c[m]))
    J['roads'].append(R1)
# ---- bridges over the race road (T.OVERS: name, centre line from the laid pavement outwards, width, from which metre of it the deck carries the road, lap metres right and left of the road where the abutments stand, the road behind it)
J['overs']=[]
def beside_(Q,U):      # metres right of the line U (extended straight at both ends)
    U=np.array(U,float); U=np.vstack([U[0]-(U[1]-U[0])*50,U,U[-1]+(U[-1]-U[-2])*50]); o=[]
    for q in Q:
        a=U[:-1]; b=U[1:]-a; k=np.clip(((q-a)*b).sum(1)/(b*b).sum(1),0,1); e=q-a-b*k[:,None]; i=int((e**2).sum(1).argmin()); t=b[i]/np.hypot(*b[i]); o.append(e[i]@np.array([t[1],-t[0]]))
    return np.array(o)
for nm,cl,w,d0,(va,vb),beyond,*un in getattr(T_,'OVERS',[]):      # a seventh entry: the middle of the road under it, where that is not the race road
    C=np.array(cl,float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(C,axis=0).T))]; s_=np.arange(0,d[-1]+.01,.5); s_[-1]=d[-1]; C=np.stack([gaussian_filter1d(np.interp(s_,d,C[:,k]),4,mode='nearest') for k in(0,1)],1); a_=np.gradient(C,axis=0); a_/=np.linalg.norm(a_,axis=1)[:,None]; N_=np.stack([a_[:,1],-a_[:,0]],1); q=next(r for r in J['roads'] if r['name']==beyond and abs(r['xz'][0]-C[-1][0])+abs(r['xz'][1]-C[-1][1])<4.)
    y0=surf(C[s_<=d0]) if d0>0 else np.array([next(r for r in J['roads'] if abs(r['xz'][0]-C[0][0])+abs(r['xz'][1]-C[0][1])<4.)['y'][0]+.132]); y1=q['y'][0]+.132; y=np.interp(s_,np.r_[s_[s_<=d0],s_[-1]],np.r_[y0,y1]); y=np.where(s_>d0,gaussian_filter1d(y,4,mode='nearest'),y)
    face=[]
    for lat in(-w/2,0.,w/2): v=R_.toY(C+N_*lat)[1] if not un else beside_(C+N_*lat,un[0]); f=[float(np.interp(z,*(lambda o:(v[o],s_[o]))(np.argsort(v)))) for z in(va,vb)]; face.append(sorted(f))
    face=np.array(face); tan=float(np.mean((face[2]-face[0])/w)); a0,a1=face[1]; i=int(np.abs(s_-(a0+a1)/2).argmin()); yr=float(surf(S.at(np.array([R_.toY(C[i][None])[0][0]-R_.OFF])))[0]) if not un else float(surf(C[i][None])[0])
    J['overs'].append(dict(name=nm,p=[round(float(x),3) for P_0,h in zip(C[::2],y[::2]) for x in(P_0[0],h,P_0[1])],w=w,d0=float(d0),a0=float(a0),a1=float(a1),tan=tan)); print('  bridge %s: %.0f m, opening %.1f to %.1f m, skew %.2f, deck %.1f m over the road'%(nm,s_[-1],a0,a1,tan,y[i]-yr))
    D=Polygon(np.vstack([C+N_*(w/2+.3),(C-N_*(w/2+.3))[::-1]])); T0=cKDTree(C); J['clear_']=[[round(float(x),1) for x in np.array(Polygon(np.vstack([C+N_*(w/2+3),(C-N_*(w/2+3))[::-1]])).buffer(0).exterior.simplify(.3).coords)[:-1].ravel()]]; low=0
    for p in J['parts']:      # the land under the deck and between its wing walls stays under it
        if p['m'] not in('verge','floor','median','gravel'): continue
        V=np.array(p['v']).reshape(-1,3); m=shapely.contains_xy(D,V[:,0],V[:,2]); m&=s_[T0.query(V[:,[0,2]])[1]]>d0+.6
        if m.any(): h=y[T0.query(V[m][:,[0,2]])[1]]-.4; low+=int((V[m,1]>h).sum()); V[m,1]=np.minimum(V[m,1],h); p['v']=[round(float(x),3) for x in V.ravel()]
    g=np.column_stack([J['gx'],J['gz']])*2.; m=shapely.contains_xy(D.buffer(1.),g[:,0],g[:,1]); m&=s_[T0.query(g)[1]]>d0+.6; G_=np.array(J['gy']); G_[m]=np.minimum(G_[m],y[T0.query(g[m])[1]]-.5); J['gy']=[round(float(x),2) for x in G_]; print('  land lowered under the deck: %d corners'%low)
flat=lambda p: [round(float(x),2) for x in np.asarray(p).ravel()]; P_=lambda q: (lambda a: pos(a[:,0],a[:,1]))(R_.dn(q))
pos=R_.pos
J['map']=[{'p':[round(float(x),1) for x in P_(p).ravel()]} for p in T_.MAP]; J['fences']=[{'kind':k,'p':flat(P_(p))} for k,p in T_.FENCES]; J['masts']=[{'foot':flat(P_([a])[0]),'end':flat(P_([b])[0]),'at':[float(x) for x in at]} for a,b,at in T_.MASTS]
J['clear']=[{'p':[round(float(x),1) for x in np.array(g.exterior.simplify(.3).coords)[:-1].ravel()]} for g in getattr(CLEAR,'geoms',[CLEAR]) if not g.is_empty]+[{'p':q} for q in J.pop('clear_',[])]
_pw=unary_union([PAVE,WALKU]).simplify(.03); J['pave']=[{'p':flat(np.array(r.coords)[:-1])} for g in getattr(_pw,'geoms',[_pw]) for r in [g.exterior]+list(g.interiors)]
json.dump(J,open(sys.argv[1],'w'),separators=(',',':'),allow_nan=False); print('written',sys.argv[1],os.path.getsize(sys.argv[1])//1024,'kB')
