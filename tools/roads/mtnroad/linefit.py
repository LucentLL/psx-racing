import sys; sys.path.insert(0,'.')
from hw import *
off=np.arange(-1.2,1.21,.05)
for n,(c,w,da,p) in enumerate(LINES):
    p=np.asarray(p,float); e=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(p,axis=0).T))])
    if e[-1]<25: continue
    q=np.arange(.25,e[-1],.25); X=np.stack([np.interp(q,e,p[:,0]),np.interp(q,e,p[:,1])],1); t=np.stack([np.interp(q+.5,e,p[:,0])-np.interp(q-.5,e,p[:,0]),np.interp(q+.5,e,p[:,1])-np.interp(q-.5,e,p[:,1])],1); t/=np.linalg.norm(t,axis=1,keepdims=True); r=np.stack([t[:,1],-t[:,0]],1)
    a=ST.sample(S,X[:,None,0]+r[:,None,0]*off,X[:,None,1]+r[:,None,1]*off,12).astype(float); g=a.mean(2) if c=='w' else (a[:,:,0]+a[:,:,1])/2-a[:,:,2]
    g=g-np.median(g,1,keepdims=True); o=[]; L=30.
    for k in range(int(e[-1]//L)+1):
        m=(q>=k*L)&(q<(k+1)*L)
        if m.sum()<60: continue
        b=np.percentile(g[m],78 if da else 50,axis=0); b=np.convolve(b,[.25,.5,.25],'same'); i=int(b[2:-2].argmax())+2; k0=X[m][len(X[m])//2]; s=float(S.s[int(np.hypot(*(S.P-k0).T).argmin())]); o.append(f"{off[i]:+.2f}{'' if b[i]>9 else '?'}")
    s0=float(S.s[int(np.hypot(*(S.P-p[0]).T).argmin())]); print(n,c,da,'from',round(s0),' '.join(o))
