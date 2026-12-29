# easeside.py <in.json> <out.json> : side roads that turn sharper than their own inner edge allows, eased (the last step of rearm.py, for a piece without drives to lead anew)
import sys,json,numpy as np; from scipy.ndimage import gaussian_filter1d
d=json.load(open(sys.argv[1]))
def turn(P,w):      # sharpest turn: radius of the middle line within 2 m, and what it may be there
    c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s=np.arange(0,min(60,c[-1]),.5); Q=np.stack([np.interp(s,c,P[:,k]) for k in(0,1)],1); A=np.diff(Q,axis=0); h=np.unwrap(np.arctan2(A[:,1],A[:,0])); R=2./np.maximum(np.abs(h[4:]-h[:-4]),1e-3); lim=np.interp(s[:len(R)],[0,16],[w[0],w[1]])/2+1.5; return (R/lim).min()
for r in d['roads']:      # any other that turns sharper than its own inner edge allows: eased, its first and last point kept
    if r.get('cont')!=3: continue
    P=np.array(r['xz']).reshape(-1,2)
    if len(P)<8 or turn(P,(r['w0'],r['w']))>=1: continue
    was=turn(P,(r['w0'],r['w'])); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; t=np.linspace(0,c[-1],int(c[-1])+1); Q=np.stack([np.interp(t,c,P[:,k]) for k in(0,1)],1); y=np.interp(t,c,r['y']); n=min(12,len(Q)-2)
    for sg in np.arange(1.,6.1,.5):
        E=np.vstack([2*Q[0]-Q[n:0:-1],Q,2*Q[-1]-Q[-2:-n-2:-1]]); G_=gaussian_filter1d(E,sg,axis=0)[n:-n]
        if turn(G_,(r['w0'],r['w']))>=1: break
    print('eased %s at %d: %.2f of the radius it needs -> %.2f, line moved %.1f m most'%(r['name'] or r['cls'],r['st'],was,turn(G_,(r['w0'],r['w'])),np.hypot(*(G_-Q).T).max())); r['xz']=[round(float(x),2) for x in G_.ravel()]; r['y']=[round(float(v),3) for v in y]; r['lenM']=float(np.hypot(*np.diff(G_,axis=0).T).sum())
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
