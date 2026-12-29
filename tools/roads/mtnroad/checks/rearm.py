# rearm.py <in.json> <out.json> : two drives on Valley Boulevard led as on the photo (they left square and turned 90 degrees on the spot): new middle line with survey heights, the arm's corner outside it back to grass, no curb across the way
import sys,json,subprocess,numpy as np,soup,shapely; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from hw import S; from scipy.ndimage import gaussian_filter1d
d=json.load(open(sys.argv[1])); W_=__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/'
def at(p): p=np.array(p,float); return S.at(p[:,0])+S.right(p[:,0])*p[:,1][:,None]
def lidar(q):
    o=np.array([(a,b) for a in(-1.5,0,1.5) for b in(-1.5,0,1.5)]); X=(q[:,None]+o[None]).reshape(-1,2); lo,la=S.ll(X[:,0],X[:,1]); a,b=W_+'_tmp/rq_%d.json'%__import__('os').getpid(),W_+'_tmp/rh_%d.json'%__import__('os').getpid(); json.dump([[round(float(x),8),round(float(y),8)] for x,y in zip(la,lo)],open(a,'w')); r=subprocess.run(['node',W_+'lidar.mjs',a,b],capture_output=True,text=True); assert r.returncode==0,r.stderr[-300:]
    h=np.array(json.load(open(b)),float).reshape(-1,9)-S.j['baseM']; assert np.isfinite(h).all(); return np.median(h,1)
SPEC=[dict(st=8466,w=5.0,w0=5.6,line=[(8465.2,10.8),(8467.5,13.3),(8470,15.3),(8473,17.3),(8477,19),(8482,20.3),(8490,21),(8500,21.3),(8510,20.6),(8518,20.4),(8526,21.3),(8532,23.6),(8536.5,27.5),(8539,32),(8540.5,37)],on=1,box=[(8458,11.8),(8476,11.8),(8476,20),(8458,20)]),
      dict(st=9076,w=3.8,w0=5.2,line=[(9083.5,9.3),(9080,11.2),(9075,14.3),(9070,16.7),(9065,19.2),(9060,21.1),(9055,22.9),(9050,25.2),(9046.5,28),(9043.5,31.5),(9041.7,36),(9041.6,42),(9042.5,48),(9044,55)],box=[(9070,10.4),(9084,10.4),(9084,20),(9070,20)])]
def cutpart(p,K,inside):      # the faces of a part cut by a region; returns the kept part's lists
    V=np.array(p['v'],float).reshape(-1,3); U=np.array(p['u'],float).reshape(-1,2); T=np.array(p['t']).reshape(-1,3); w=np.array(p['w'],float) if p.get('w') else None; P=shapely.polygons(V[T][:,:,[0,2]]); ar=shapely.area(P); hit=shapely.intersects(P,K); X=[];Z=[];Q=[]
    for i in np.nonzero(hit)[0]:
        a,b,c=V[T[i]]; M=np.array([[b[0]-a[0],c[0]-a[0]],[b[2]-a[2],c[2]-a[2]]]); dt=np.linalg.det(M)
        if abs(dt)<1e-6:      # an upright face: by its middle
            if K.contains(shapely.Point(*V[T[i]].mean(0)[[0,2]]))==inside: X.append(V[T[i]]); Z.append(U[T[i]]); Q.append(w[T[i]] if w is not None else np.zeros(3))
            continue
        Mi=np.linalg.inv(M); r=P[i].intersection(K) if inside else P[i].difference(K)
        for g in getattr(r,'geoms',[r]):
            if g.geom_type!='Polygon' or g.area<1e-4: continue
            for t in shapely.constrained_delaunay_triangles(g).geoms:
                z=np.array(t.exterior.coords)[:3]; z=z[::-1] if np.sign(np.cross(z[1]-z[0],z[2]-z[0]))!=np.sign(dt) else z; e=(z-a[[0,2]])@Mi.T; X.append(np.stack([z[:,0],a[1]+e@np.array([b[1]-a[1],c[1]-a[1]]),z[:,1]],1)); Z.append(U[T[i][0]]+e@np.array([U[T[i][1]]-U[T[i][0]],U[T[i][2]]-U[T[i][0]]])); Q.append((w[T[i][0]]+e@np.array([w[T[i][1]]-w[T[i][0]],w[T[i][2]]-w[T[i][0]]])) if w is not None else np.zeros(3))
    return hit,X,Z,Q
def put(p,hit,X,Z,Q):
    V=np.array(p['v'],float).reshape(-1,3); T=np.array(p['t']).reshape(-1,3); n=len(V); p['t']=[int(x) for x in np.vstack([T[~hit],np.arange(n,n+3*len(X)).reshape(-1,3)]).ravel()]; p['v']=[round(float(x),4) for x in np.vstack([V]+X).ravel()]; p['u']=[round(float(x),5) for x in np.vstack([np.array(p['u'],float).reshape(-1,2)]+Z).ravel()]
    if p.get('w'): p['w']=p['w']+[round(float(np.clip(x,0,1)),4) for x in np.array(Q).ravel()]
for sp in SPEC:
    r=min((r for r in d['roads'] if r.get('cont')==3),key=lambda r:abs(r['st']-sp['st'])); assert abs(r['st']-sp['st'])<2; old=np.array(r['xz']).reshape(-1,2); oy=np.array(r['y']); off=np.median(oy-lidar(old)); L=at(sp['line']); c=np.r_[0,np.cumsum(np.hypot(*np.diff(L,axis=0).T))]; s=np.arange(0,c[-1]+.01,1.); X=np.stack([np.interp(s,c,L[:,k]) for k in(0,1)],1)
    if sp.get('on'):      # further out the line it had was right: on along it
        q=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(old,axis=0).T))]); k=np.hypot(*(old-X[-1]).T).argmin(); print('  the old line is %.1f m off where the new one ends'%np.hypot(*(old[k]-X[-1]))); t=np.arange(q[k]+6,q[-1],1.); X=np.vstack([X,np.stack([np.interp(np.arange(1,6)/6.,[0,1],[X[-1][j],np.interp(q[k]+6,q,old[:,j])]) for j in(0,1)],1),np.stack([np.interp(t,q,old[:,j]) for j in(0,1)],1)])
    pad=6; E=np.vstack([2*X[0]-X[pad:0:-1],X,2*X[-1]-X[-2:-pad-2:-1]]); X=gaussian_filter1d(E,2.,axis=0)[pad:-pad]; HP=soup.Top(np.concatenate([np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3) for p in d['parts'] if p['m'] in('asphalt','gutter')])); h=HP.at(X)[0]; y=lidar(X)+off; on=np.nonzero(h>-1e8)[0]; n=on.max()+1 if len(on) else 1; f=np.clip((np.arange(len(X))-n)/10.,0,1); f=f*f*(3-2*f); last=h[on[-1]]-.132 if len(on) else y[0]; y=gaussian_filter1d(np.where(h>-1e8,h-.132,last*(1-f)+y*f),1.5,mode='nearest')
    print('drive at',r['st'],'offset to the survey %.2f m, %d m long (was %.0f), under the pavement for %d m, steepest %.0f %% (was %.0f)'%(off,len(X)-1,r['lenM'],n-1,100*np.abs(np.diff(y)).max(),100*np.max(np.abs(np.diff(oy))/np.maximum(np.hypot(*np.diff(old,axis=0).T),.1))))
    r['xz']=[round(float(x),2) for x in X.ravel()]; r['y']=[round(float(v),3) for v in y]; r['w']=sp['w']; r['w0']=sp['w0']; r['lenM']=float(len(X)-1); r['clear']=1
    K=shapely.LineString(X[:min(len(X),46)]).buffer(sp['w']/2,cap_style=2); K0=shapely.LineString(X[:24]).buffer(sp['w']/2+.02,cap_style=2); B=shapely.Polygon(at(sp['box'])); wedge=B.difference(K0)
    for p in list(d['parts']):
        if p['m'] in('white','yellow'): continue
        if p['m'] in('curb','curbface','ramp'):      # no curb across the way, nor round the corner that is grass now
            hit,A,Z,Q=cutpart(p,B,False)
            if not hit.any(): continue
            _,A2,Z2,Q2=cutpart(p,wedge,True); v=next(q for q in d['parts'] if q['m']=='verge' and q['k']==p['k'])
            if A2: put(v,np.zeros(len(v['t'])//3,bool),A2,Z2,Q2)
            put(p,hit,A,Z,Q)
        elif p['m'] in('asphalt','gutter'):
            hit,A,Z,Q=cutpart(p,wedge,True); 
            if not hit.any() or not A: continue
            v=next(q for q in d['parts'] if q['m']=='verge' and q['k']==p['k']); put(v,np.zeros(len(v['t'])//3,bool),A,Z,Q); h2,A,Z,Q=cutpart(p,wedge,False); put(p,h2,A,Z,Q)
        elif p['m'] in('verge','floor'):
            hit,A,Z,Q=cutpart(p,K,False); put(p,hit,A,Z,Q) if hit.any() else None
    # the land dived under the drive's OLD line, and nothing lies over it there now: up to the survey's ground (it left a pit 5 ft deep beside the new drive)
    O5=shapely.LineString(old[:max(2,int(np.searchsorted(np.r_[0,np.cumsum(np.hypot(*np.diff(old,axis=0).T))],46.)))]).buffer(5.5); n_=0; dp=0.
    for p in d['parts']:
        if p['m'] not in('verge','floor'): continue
        V=np.array(p['v'],float).reshape(-1,3); i=np.nonzero(shapely.contains_xy(O5,V[:,0],V[:,2]))[0]
        if not len(i): continue
        g=lidar(V[i][:,[0,2]])+off; low=V[i,1]<g-.2; j=i[low]
        if not len(j): continue
        n_+=len(j); dp=max(dp,(g[low]-V[j,1]).max()); V[j,1]=g[low]-.03; p['v']=[round(float(x),4) for x in V.ravel()]
        if p.get('w'): w=np.array(p['w'],float); w[j]=0.; p['w']=[round(float(x),4) for x in w]
    print('  land under its old line raised to the survey: %d corners, %.2f m most'%(n_,dp))
def turn(P,w):      # sharpest turn: radius of the middle line within 2 m, and what it may be there
    c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s=np.arange(0,min(60,c[-1]),.5); Q=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); A=np.diff(Q,axis=0); h=np.unwrap(np.arctan2(A[:,1],A[:,0])); R=2./np.maximum(np.abs(h[4:]-h[:-4]),1e-3); lim=np.interp(s[:len(R)],[0,16],[w[0],w[1]])/2+1.5; return (R/lim).min()
for r in d['roads']:      # any other that turns sharper than its own inner edge allows: eased, its first and last point kept
    if r.get('cont')!=3 or r.get('gravel'): continue
    P=np.array(r['xz']).reshape(-1,2)
    if len(P)<8 or turn(P,(r['w0'],r['w']))>=1: continue
    was=turn(P,(r['w0'],r['w'])); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; t=np.linspace(0,c[-1],int(c[-1])+1); Q=np.stack([np.interp(t,c,P[:,k]) for k in(0,1)],1); y=np.interp(t,c,r['y']); n=min(12,len(Q)-2)
    for sg in np.arange(1.,6.1,.5):
        E=np.vstack([2*Q[0]-Q[n:0:-1],Q,2*Q[-1]-Q[-2:-n-2:-1]]); G_=gaussian_filter1d(E,sg,axis=0)[n:-n]
        if turn(G_,(r['w0'],r['w']))>=1: break
    print('eased %s at %d: %.2f of the radius it needs -> %.2f, line moved %.1f m most'%(r['name'] or r['cls'],r['st'],was,turn(G_,(r['w0'],r['w'])),np.hypot(*(G_-Q).T).max())); r['xz']=[round(float(x),2) for x in G_.ravel()]; r['y']=[round(float(v),3) for v in y]; r['lenM']=float(np.hypot(*np.diff(G_,axis=0).T).sum())
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
