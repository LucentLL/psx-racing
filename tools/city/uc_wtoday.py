# uc/wtoday.py DATA TILESA TILESB piece from to step : how far the asphalt reaches left and right of a street's line, in both tile sets (metres)
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,streetfile as F; from ccy import lay
D,A,B,e,s0,s1,st=sys.argv[1:8]; e=int(e); s0,s1,st=map(float,(s0,s1,st)); k=F.Kit(D); P=np.asarray(k.P[e],float)[:,:2]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]
at=lambda s:np.array([np.interp(s,c,P[:,0]),np.interp(s,c,P[:,1])])
R=[]
for t in(A,B):
    r=[]
    for s in np.arange(s0,s1+.01,st):
        p=at(s); T,C,K,_,_,n=seat.scene([t],p[0],p[1],20); K=np.array(K); d=at(min(s+1,c[-1]))-at(max(s-1,0)); d/=np.hypot(*d); nl=np.array((-d[1],d[0])); w=[]
        for sg in(1,-1):
            q=0.
            while q<18:
                l=lay(T,K,*(p+nl*sg*(q+.2)))
                if not l or l[-1][1] not in(1,10): break
                q+=.2
            w.append(q)
        r.append(w)
    R.append(r)
print(e,k.names[k.E[e][2]]); 
for s,a,b in zip(np.arange(s0,s1+.01,st),*R): print('%4.0f m (%.0f,%.0f)  first %4.1f %4.1f | second %4.1f %4.1f'%(s,*at(s),*a,*b))
