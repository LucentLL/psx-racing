# uc/ends9.py DATA E.npz [OUT.npz] : at every end of the lap's edge field: our edge against the edge the lane plan has there (street line + width). With OUT: the difference runs out over 50 m (164 ft), so nothing jumps where the redone road begins.
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
k=F.Kit(sys.argv[1]); E=dict(np.load(sys.argv[2],allow_pickle=True)); L=k.lane['laneplan_read'][0]; RUN=50.; out=dict(E)
def planedge(e,x):
    P=k.P[e]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; ss=np.arange(0,c[-1],.25); X=np.c_[np.interp(ss,c,P[:,0]),np.interp(ss,c,P[:,1])]; u=np.gradient(X,axis=0); u/=np.hypot(*u.T)[:,None]; n=np.c_[-u[:,1],u[:,0]]; j=int(np.argmin(np.hypot(*(X-x).T))); h,kn=k.lrec(L[e],c[-1])
    if kn is None or kn[1][0][0]<-32000: return None,None,None
    w=[np.interp(ss[j],kn[0],kn[1][:,q])/100 for q in(0,1)]; side=(x-X[j])@n[j]; W=w[0] if side>0 else -w[1]; return X[j]+n[j]*W,ss[j],c[-1]
for g in sorted({q[:-3] for q in E if q.endswith('|xy')}):
    q=E[g+'|xy'].copy(); pc=E[g+'|pc']; s=E[g+'|s']; m=len(q)
    if m<8: continue
    for i,way in((0,1),(m-1,-1)):
        e=int(pc[i]); r,sp,ln=planedge(e,q[i])
        if r is None: print('%-18s %s piece %d: no width in the plan'%(g,'start' if way>0 else 'end',e)); continue
        d=q[(i+4*way)]-q[i]; d/=np.hypot(*d); nn=np.array([-d[1],d[0]])*way; off=(r-q[i])@nn; print('%-18s %-5s piece %5d at %3.0f of %3.0f m (%.0f, %.0f): plan edge %+.1f ft off'%(g,'start' if way>0 else 'end',e,sp,ln,*q[i],off/.3048))
        if len(sys.argv)>3 and .15<abs(off)<3 and g in sys.argv[4].split(','):
            u=np.abs(s-s[i]); w=np.clip(1-u/RUN,0,1); w=w*w*(3-2*w); q+= (r-q[i])[None]*w[:,None]; print('      run out over 164 ft')
    out[g+'|xy']=q
if len(sys.argv)>3: np.savez(sys.argv[3],**out)
