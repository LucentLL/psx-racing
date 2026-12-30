# uc/keeptoday.py E.npz OUT.npz ROAD S0 S1 [RUN] : between stations S0 and S1 (m) the lap's outer edge is the edge of today's game (measured in tiles144f, smoothed); it runs over to the new edge in RUN m (50) on both sides
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat; from scipy.ndimage import median_filter,gaussian_filter1d
E=dict(np.load(sys.argv[1],allow_pickle=True)); g=sys.argv[3]; S0,S1=map(float,sys.argv[4:6]); RUN=float(sys.argv[6]) if len(sys.argv)>6 else 50.; q=E[g+'|xy'].copy(); s=E[g+'|s']; u=np.gradient(q,axis=0); u/=np.hypot(*u.T)[:,None]; n=np.c_[u[:,1],-u[:,0]]   # right hand = outside
T='C:/Users/mcgee/PSXWork/tiles144f'; f=lambda m,w:m[:,0]*w[:,1]-m[:,1]*w[:,0]; I=np.flatnonzero((s>=S0-RUN)&(s<=S1+RUN)); off=np.full(len(s),np.nan)
for i in I:
    V,C,M,U,X,nn=seat.scene([T],q[i][0],q[i][1],9); A=V[M==1][:,:,[0,2]]
    def ins(x):
        a,b,c=A[:,0]-x,A[:,1]-x,A[:,2]-x; d=f(a,b),f(b,c),f(c,a); return ((d[0]>=0)&(d[1]>=0)&(d[2]>=0)|(d[0]<=0)&(d[1]<=0)&(d[2]<=0)).any()
    t=-3.
    if not ins(q[i]+n[i]*t): continue
    while t<5 and ins(q[i]+n[i]*(t+.1)): t+=.1
    if t<4.9: off[i]=t
ok=np.isfinite(off); print(g,'stations %.0f-%.0f'%(S0,S1)); [print('  %.0f m (%.0f, %.0f): today %+.1f ft'%(s[i],*q[i],off[i]/.3048)) for i in I[::max(1,len(I)//24)]]
if sys.argv[2]!='-':
    o=np.interp(s,s[ok],off[ok]); o=gaussian_filter1d(median_filter(o,5,mode='nearest'),2,mode='nearest'); d=np.where(s<S0,S0-s,np.where(s>S1,s-S1,0)); w=np.clip(1-d/RUN,0,1); w=w*w*(3-2*w); q+=n*(o*w)[:,None]; E[g+'|xy']=q; np.savez(sys.argv[2],**E); print('written',sys.argv[2])
