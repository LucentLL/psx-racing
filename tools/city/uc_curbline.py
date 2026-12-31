# uc/curbline.py TILES : what lies on top across the street's edge beside the drive (6672,12187), by (t,d)
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
P0=np.array((6667.9,12197.1)); U=np.array((.482,-.876)); W=np.array((-.876,-.482))
T,C,K,_,_,n=seat.scene([sys.argv[1]],6672,12186,30); A=T[:,:,[0,2]]
k=np.hypot(*(A.mean(1)-(6672,12186)).T)<40; T,A,K=T[k],A[k],np.array(K)[k]
f=lambda m,w:m[:,0]*w[:,1]-m[:,1]*w[:,0]
def top(q):
    x,y,z=A[:,0]-q,A[:,1]-q,A[:,2]-q; d=f(x,y),f(y,z),f(z,x); I=np.flatnonzero(((d[0]>=0)&(d[1]>=0)&(d[2]>=0))|((d[0]<=0)&(d[1]<=0)&(d[2]<=0))); r=[]
    for i in I:
        a,b,c=T[i]; D=(b[0]-a[0])*(c[2]-a[2])-(b[2]-a[2])*(c[0]-a[0])
        if abs(D)<1e-7: continue
        u=((q[0]-a[0])*(c[2]-a[2])-(q[1]-a[2])*(c[0]-a[0]))/D; v=((b[0]-a[0])*(q[1]-a[2])-(b[2]-a[2])*(q[0]-a[0]))/D; r.append((round(float(a[1]+(b[1]-a[1])*u+(c[1]-a[1])*v),2),str(K[i])))
    return max(r) if r else None
for t in(-7,-5.5,-4,-3.4,27.6,28.4,29.5,31,33):
    s=[]; last=None
    for d in np.arange(-1.5,3.2,.1):
        k=top(P0+U*t+W*d)
        if last is None or k is None or k[1]!=last[1] or abs(k[0]-last[0])>.04: s.append('%.1f:%s'%(d,k and '%s %.2f'%(k[1][-12:],k[0])))
        last=k
    print(t,' | '.join(s)[:260])
