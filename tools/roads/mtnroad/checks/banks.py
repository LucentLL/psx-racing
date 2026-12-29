# banks.py <in.json> <out.json> : the land beside every side road of a laid stretch graded to it, as far as the road goes: a shoulder, 7 ft of 1 in 4, then a bank until the survey's ground is met; the laid land AND the field the stage's own
# ground follows past its rim (12-29: pits and drops of 2 to 5 ft where the laid land ended, 40 to 50 ft out). Cuts stay as the survey has them, but no ground stands over the road's edge within 3 ft.
import sys; AR=sys.argv[:]; src=open('rearm.py').read(); sys.argv=['rearm.py',AR[1],AR[1]]; exec(src[:src.index("SPEC=[")])
if len(AR)>3 and AR[3]!='-':
    from stages import Stage; S=Stage(AR[3])
if not any(r.get('cont')==3 for r in d['roads']): json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False); print('banks: no side roads'); sys.exit()
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); LIFT=.132
HA=shapely.union_all(shapely.buffer(shapely.polygons(np.concatenate([tri(p) for p in d['parts'] if p['m'] not in('white','yellow','verge','floor','median')])[:,:,[0,2]]),.03)); shapely.prepare(HA); hv=np.concatenate([np.array(p['v'],float).reshape(-1,3) for p in d['parts'] if p['m'] in('asphalt','gutter','walk','curb')]); from scipy.spatial import cKDTree; HK=cKDTree(hv[:,[0,2]])
RO=[]
for r in d['roads']:
    if r.get('cont')!=3: continue
    P=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float)+LIFT; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; L=shapely.LineString(P); shapely.prepare(L); RO.append((r,L,c,y,[0,16],[max(r.get('w0',r['w']),r['w'])/2,r['w']/2]))
# the road as the game draws it at a mountain mouth (WideMouthY, wild 1): every row lies on the race road's own slope there and turns into the road's own cross-section 10 m out (12-29: the land was laid to its middle line and stood up to 5 in over the low side of three drives)
_gx=np.array(d['gx']); _gz=np.array(d['gz']); _x0,_z0=_gx.min(),_gz.min(); _F={k:np.full((_gx.max()-_x0+1,_gz.max()-_z0+1),np.nan) for k in('sd','ry')}
for k in _F: _F[k][_gx-_x0,_gz-_z0]=d[k]
def field(k,X):
    f=np.asarray(X,float).reshape(-1,2)*.5; c=np.floor(f).astype(int); u=f-c; o=np.zeros(len(f)); A=_F[k]
    for i in(0,1):
        for j in(0,1): a=c[:,0]+i-_x0; b=c[:,1]+j-_z0; ok=(a>=0)&(b>=0)&(a<A.shape[0])&(b<A.shape[1]); v=np.full(len(f),np.nan); v[ok]=A[a[ok],b[ok]]; o+=v*np.where(i,u[:,0],1-u[:,0])*np.where(j,u[:,1],1-u[:,1])
    return o
_OF={}
def leaves(R):      # where each of nine rows across the MOUTH's width leaves everything paved, metres along the road: the ease is counted from there. The same as the game's WideMouthRows (steps of 0.125 m from -0.5 to 16 m, a row ends after four places without pavement; a row that never has any takes the nearest one's)
    r,L,c,y,_,b=R; k=id(r)
    if k not in _OF:
        W0=max(r.get('w0',r['w']),.1); s=np.arange(-.5,min(c[-1],16.)+.001,.125); q0=np.maximum(s,0); p=np.array([L.interpolate(q).coords[0] for q in q0]); g=np.array([np.subtract(L.interpolate(min(q+.5,c[-1])).coords[0],L.interpolate(max(q-.5,0)).coords[0]) for q in q0]); g/=np.maximum(np.hypot(*g.T),1e-6)[:,None]; p=p+g*np.minimum(s,0)[:,None]; O=W0*(np.arange(9)/8-.5); e=np.full(9,np.nan)
        for j,o in enumerate(O):
            X=p+np.c_[g[:,1],-g[:,0]]*o; on=shapely.contains_xy(HA,X[:,0],X[:,1]); none=0
            for t_,h_ in zip(s,on):
                if h_: e[j]=max(t_,0.); none=0
                elif np.isfinite(e[j]): none+=1
                if none>=4: break
        ok=np.isfinite(e); e=np.array([e[np.flatnonzero(ok)[np.abs(np.flatnonzero(ok)-j).argmin()]] if ok.any() else 0. for j in range(9)]); _OF[k]=(O,e)
    return _OF[k]
def offset(R,X,t):      # of any place beside the road: its signed place across, then the row's own
    r,L,c,y,_,b=R; O,e=leaves(R); p=shapely.get_coordinates(shapely.line_interpolate_point(L,t)); p1=shapely.get_coordinates(shapely.line_interpolate_point(L,np.minimum(np.asarray(t,float)+.5,c[-1]))); p0=shapely.get_coordinates(shapely.line_interpolate_point(L,np.maximum(np.asarray(t,float)-.5,0))); g=p1-p0; g/=np.maximum(np.hypot(*g.T),1e-6)[:,None]; D=X-p
    return np.interp(D[:,0]*g[:,1]-D[:,1]*g[:,0],O,e)
def drawn(R,X,t,own):
    r,L,c,y,_,b=R; X=np.asarray(X,float).reshape(-1,2); lat=shapely.distance(L,shapely.points(X)); own=own-.015*np.minimum(lat,r['w']/2)
    if not d.get('wild'): return own
    sd=field('sd',X); ry=field('ry',X); ry0=field('ry',np.array(r['xz'][:2]))[0]; m=np.isfinite(sd)&(sd<=10)&np.isfinite(ry)&np.isfinite(ry0); w=np.clip((np.maximum(sd,t-offset(R,X,t))-.4)/9.6,0,1); w=w*w*(3-2*w); q=ry+(y[0]-LIFT-ry0)+.135-.04*np.clip(-sd/.25,0,1); return np.where(m,q+(own-q)*np.where(m,w,1),own)
def edge(R,q):      # metres past the asphalt's edge, along the road, the road's height there
    r,L,c,y,a,b=R; e=shapely.distance(L,q); t=shapely.line_locate_point(L,q); return e-np.interp(t,a,b),t,drawn(R,shapely.get_coordinates(q),t,np.interp(t,c,y))
fill=lambda e: .05+np.clip(e-.7,0,2.)*.25+np.maximum(e-2.7,0)*.6      # a shoulder, 7 ft of 1 in 4, then 1 down for 1.7 out
def graded(X,Y,cut,Sv):      # X places, Y their ground now, Sv the survey there -> what it should be
    q=shapely.points(X); E=[edge(R,q) for R in RO]; o=Y.copy(); dd,i=HK.query(X)
    for (e,t,h),R in zip(E,RO):
        end=R[2][-1]; m=(e<20)&(t>.3)&(t<end-.05); f=np.clip((end-t)/8.,0,1); up=np.where(m,h-fill(np.maximum(e,0)),-1e9)
        for (e2,t2,h2),R2 in zip(E,RO):      # never above another road beside it, nor over the main road's own edge
            if R2 is not R: k=(e2<8)&(t2>.3)&(t2<R2[2][-1]-.05); up=np.where(k,np.minimum(up,h2-.05+np.maximum(e2-.7,0)*.4),up)
        o=np.where(up>o,o+(up-o)*f,o)
        k=m&(e<.15); o=np.where(k&(o>Y),np.maximum(Y,np.minimum(o,h-.09)),o)
        if cut: k=m&(e<.9)&(o>h-.05); o=np.where(k,h-.05,o)
        else: k=m&(e<.6)&(o>h-.05)&(dd>.8); o=np.where(k,h-.07,o)      # laid land never over the road either (its own seam with the pavement stays)
    lim=np.maximum(hv[i,1]+.02+np.maximum(dd-.5,0)*.4,np.where(dd>2.,Sv+.05,-1e9)); return np.where(o>Y,np.maximum(Y,np.minimum(o,lim)),o)
n=0; mo=0.; pl={}
for p in d['parts']:
    if p['m'] not in('verge','floor'): continue
    V=np.array(p['v'],float).reshape(-1,3); X=V[:,[0,2]]; q=shapely.points(X); nr=np.min([shapely.distance(R[1],q) for R in RO],0)<24; Sv=np.full(len(V),-1e9); Z=V[:,1].copy()
    if not nr.any(): continue
    Sv=lidar(X[nr]); Z[nr]=graded(X[nr],V[nr,1],False,Sv); D=Z-V[:,1]; m=np.abs(D)>.02; n+=m.sum(); mo=max(mo,D.max())
    if m.any(): V[:,1]=np.where(m,Z,V[:,1]); p['v']=[round(float(x),4) for x in V.ravel()]
G=np.stack([np.array(d['gx'])*2.,np.array(d['gz'])*2.],1); g=np.array(d['gy'],float); o=~shapely.contains_xy(HA,G[:,0],G[:,1]); g2=g.copy(); g2[o]=graded(G[o],g[o],True,g[o])
# the ground right under a side road's own asphalt follows the road
for R in RO: e,t,h=edge(R,shapely.points(G)); k=o&(e<.3)&(t>.3)&(t<R[2][-1]-.05); g2[k]=h[k]-.05
d['gy']=[round(float(x),2) for x in g2]; D=g2-g
print('banks: %d corners of the laid land up (most %.1f ft), %d of %d field places up (most %.1f ft), %d down (most %.1f ft)'%(n,mo*3.28,(D>.05).sum(),len(g),D.max()*3.28,(D<-.05).sum(),-D.min()*3.28)); json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False)
