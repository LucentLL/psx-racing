# pitcheck.py <json> : the pits beside side roads as the file has them (before a build): the laid land 3 to 7 ft past the asphalt against the road and the survey
import sys; AR=sys.argv[:]; src=open('rearm.py').read(); sys.argv=['rearm.py',AR[1],AR[1]]; exec(src[:src.index("SPEC=[")])
if len(AR)>2:
    from stages import Stage; S=Stage(AR[2])
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); H=lambda *m:np.concatenate([tri(p) for p in d['parts'] if p['m'] in m]); up=lambda t:t[soup.up(t)]
LA=soup.Top(up(H('verge','floor'))); HD=soup.Top(up(H('asphalt','gutter')))
for r in d['roads']:
    if r.get('cont')!=3: continue
    P=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s=np.arange(1.,min(c[-1]-7,45.),.5)
    if len(s)<9: continue
    C=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); a=np.gradient(C,axis=0); a/=np.linalg.norm(a,axis=1)[:,None]; n=np.stack([a[:,1],-a[:,0]],1); hw=r['w']/2; vv=np.r_[-hw-np.array([1,1.5,2.1]),hw+np.array([1,1.5,2.1])]; Q=(C[:,None]+n[:,None]*vv[None,:,None]).reshape(-1,2); l=LA.at(Q)[0].reshape(len(C),-1); h=HD.at(Q)[0].reshape(len(C),-1); g=lidar(Q).reshape(len(C),-1); g0=lidar(C); m=np.interp(s,c,y); dr=m[:,None]-l; ds=np.maximum(g0[:,None]-g,0); pit=(dr>.5)&(dr-ds>.5)&(h<-1e8); no=pit&(l<-1e8); pit&=l>-1e8
    if pit.any(1).sum()>2 or no.any(1).sum()>2: i=np.nonzero(pit.any(1))[0]; print('%-14s at %d: pit %.0f m long, %s, %.0f in deep; no land laid beside it %.0f m'%((r['name'] or r['cls'])[:14],r['st'],pit.any(1).sum()*.5,'%.0f to %.0f m out'%(s[i[0]],s[i[-1]]) if len(i) else '-',np.where(pit,dr,0).max()*39.4,no.any(1).sum()*.5))
