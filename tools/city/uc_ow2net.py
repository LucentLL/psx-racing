# uc/ow2net.py DATA s0 s1 : the streets and nodes on Albemarle Road between two stations of the chain (ow.py's s, any length)
import sys,numpy as np; sys.path[:0]=['uc','.']; import streetfile as F,ow; from streetfile import cum
k=F.Kit(sys.argv[1]); s0,s1=map(float,sys.argv[2:4]); S=np.arange(s0-60,s1+60,.5); M,T,Nn=ow.frame(S)
def sy(q):
    q=np.asarray(q,float).reshape(-1,2); o=[]
    for p in q:
        d=p-M; t=(d*T).sum(1); y=(d*Nn).sum(1); i=np.where((t[:-1]>=0)&(t[1:]<0)&(abs(y[:-1])<200))[0]
        if not len(i): o.append((np.nan,np.nan)); continue
        i=i[np.argmin(abs(y[i]))]; f=t[i]/(t[i]-t[i+1]); o.append((S[i]+.5*f,y[i]+(y[i+1]-y[i])*f))
    return np.array(o)
if __name__=='__main__':
    P=np.array([n[:2] for n in k.N]); lo=M.min(0)-60; hi=M.max(0)+60; c=[i for i in range(len(P)) if (P[i]>lo).all() and (P[i]<hi).all()]; q=sy(P[c]); on={}
    ne={}
    for i,e in enumerate(k.E): ne.setdefault(e[0],[]).append(i); ne.setdefault(e[1],[]).append(i)
    nm=lambda i:k.names[k.E[i][2]] if hasattr(k,'names') else str(k.E[i][2])
    main={i for i in range(len(k.E)) if k.E[i][3]==ow.CLS and any(a in c for a in k.E[i][:2]) and ow.MAIN in nm(i)}
    r=[]
    for i,(s,y) in zip(c,q):
        if not np.isfinite(s) or not s0-5<s<s1+5 or not any(e in main for e in ne.get(i,[])): continue
        r.append((s,y,i))
    for s,y,i in sorted(r): print('n%d s %.0f y %.0f'%(i,s,y),' | '.join('%s%d %s %.0fm c%d f%x -> n%d'%('*' if e in main else '',e,nm(e)[:22],k.L(e),k.E[e][3],k.E[e][4],k.E[e][1] if k.E[e][0]==i else k.E[e][0]) for e in ne[i]))
