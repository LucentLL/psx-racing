# uc/drawnw.py DATA TILES [STEP] : the width of the lap's new streets as drawn (left/right of their line) against the lane plan the game reads
import sys; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\wt\ground\tools\city',r'D:\Claude Code\scratch_1224\ground\x144']
import streetfile as F,numpy as np,seat,json
D,T=sys.argv[1:3]; st=float(sys.argv[3]) if len(sys.argv)>3 else 14.; k=F.Kit(D); S=json.load(open('uc/set9b.json'))['streets']
for n,v in S.items():
    e=v['piece']; P=k.P[e]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; h,kn=k.lrec(k.lane['laneplan_read'][0][e],c[-1]); o=[]
    for s in np.arange(16,c[-1]-2,st):
        p=np.array([np.interp(s,c,P[:,0]),np.interp(s,c,P[:,1])]); q=np.array([np.interp(s+1,c,P[:,0]),np.interp(s+1,c,P[:,1])]); u=(q-p)/np.hypot(*(q-p)); L=np.array([-u[1],u[0]])
        try: V,C,M,U,X,nn=seat.scene([T],p[0],p[1],16)
        except Exception: continue
        A=V[M==1][:,:,[0,2]]; f=lambda m,w:m[:,0]*w[:,1]-m[:,1]*w[:,0]
        def ins(x):
            a,b,cc=A[:,0]-x,A[:,1]-x,A[:,2]-x; d1,d2,d3=f(a,b),f(b,cc),f(cc,a); return (((d1>=0)&(d2>=0)&(d3>=0))|((d1<=0)&(d2<=0)&(d3<=0))).any()
        W=[]
        for sg in(1,-1):
            t=0.
            while t<14 and ins(p+L*sg*(t+.25)): t+=.25
            W.append(t)
        pl=[abs(np.interp(s,kn[0],kn[1][:,j]))/100 for j in(0,1)]; o.append('%d: %.1f/%.1f (%.1f/%.1f)'%(s,W[0],W[1],pl[0],pl[1]))
    print(n,e,'cls',k.E[e][3],'|',' | '.join(o)[:260])
