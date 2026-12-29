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
def edge(R,q):      # metres past the asphalt's edge, along the road, the road's height there
    r,L,c,y,a,b=R; e=shapely.distance(L,q); t=shapely.line_locate_point(L,q); return e-np.interp(t,a,b),t,np.interp(t,c,y)
fill=lambda e: .05+np.clip(e-.7,0,2.)*.25+np.maximum(e-2.7,0)*.6      # a shoulder, 7 ft of 1 in 4, then 1 down for 1.7 out
def graded(X,Y,cut,Sv):      # X places, Y their ground now, Sv the survey there -> what it should be
    q=shapely.points(X); E=[edge(R,q) for R in RO]; o=Y.copy()
    for (e,t,h),R in zip(E,RO):
        end=R[2][-1]; m=(e<20)&(t>.3)&(t<end-.05); f=np.clip((end-t)/8.,0,1); up=np.where(m,h-fill(np.maximum(e,0)),-1e9)
        for (e2,t2,h2),R2 in zip(E,RO):      # never above another road beside it, nor over the main road's own edge
            if R2 is not R: k=(e2<8)&(t2>.3)&(t2<R2[2][-1]-.05); up=np.where(k,np.minimum(up,h2-.05+np.maximum(e2-.7,0)*.4),up)
        o=np.where(up>o,o+(up-o)*f,o)
        if cut: k=m&(e<.9)&(o>h-.05); o=np.where(k,h-.05,o)
    dd,i=HK.query(X); lim=np.maximum(hv[i,1]+.02+np.maximum(dd-.5,0)*.4,np.where(dd>2.,Sv+.05,-1e9)); return np.where(o>Y,np.maximum(Y,np.minimum(o,lim)),o)
n=0; mo=0.; pl={}
for p in d['parts']:
    if p['m'] not in('verge','floor'): continue
    V=np.array(p['v'],float).reshape(-1,3); X=V[:,[0,2]]; q=shapely.points(X); nr=np.min([shapely.distance(R[1],q) for R in RO],0)<24; Sv=np.full(len(V),-1e9); Z=V[:,1].copy()
    if not nr.any(): continue
    Sv=lidar(X[nr]); Z[nr]=graded(X[nr],V[nr,1],False,Sv); D=Z-V[:,1]; m=D>.02; n+=m.sum(); mo=max(mo,D.max())
    if m.any(): V[:,1]=np.where(m,Z,V[:,1]); p['v']=[round(float(x),4) for x in V.ravel()]
G=np.stack([np.array(d['gx'])*2.,np.array(d['gz'])*2.],1); g=np.array(d['gy'],float); o=~shapely.contains_xy(HA,G[:,0],G[:,1]); g2=g.copy(); g2[o]=graded(G[o],g[o],True,g[o])
# the ground right under a side road's own asphalt follows the road
for R in RO: e,t,h=edge(R,shapely.points(G)); k=o&(e<.3)&(t>.3)&(t<R[2][-1]-.05); g2[k]=h[k]-.05
d['gy']=[round(float(x),2) for x in g2]; D=g2-g
print('banks: %d corners of the laid land up (most %.1f ft), %d of %d field places up (most %.1f ft), %d down (most %.1f ft)'%(n,mo*3.28,(D>.05).sum(),len(g),D.max()*3.28,(D<-.05).sum(),-D.min()*3.28)); json.dump(d,open(AR[2],'w'),separators=(',',':'),allow_nan=False)
