import sys; sys.path.insert(0,'.')
from hw import *
off=np.arange(-2.4,2.41,.1)
def prof(line,side,name,step=30.):
    # side +1: the land lies to the right of the direction of travel along the line; offsets grow towards the land
    c=np.asarray(line); e=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(c,axis=0).T))]); q=np.arange(0.5,e[-1],.5); p=np.stack([np.interp(q,e,c[:,0]),np.interp(q,e,c[:,1])],1); t=np.stack([np.interp(q+.5,e,c[:,0])-np.interp(q-.5,e,c[:,0]),np.interp(q+.5,e,c[:,1])-np.interp(q-.5,e,c[:,1])],1); t/=np.linalg.norm(t,axis=1,keepdims=True)+1e-9; r=np.stack([t[:,1],-t[:,0]],1)*side
    X=p[:,None,0]+r[:,None,0]*off; Z=p[:,None,1]+r[:,None,1]*off; a=ST.sample(S,X,Z,12).astype(float); g=a.mean(2); out=[]
    for k in range(int(e[-1]//step)+1):
        m=(q>=k*step)&(q<(k+1)*step)
        if m.sum()<20: continue
        b=np.median(g[m],0); hi=b.max(); road=np.median(b[:8]); land=np.median(b[-6:]); th=(hi+road)/2; pk=int(b.argmax())
        i=pk
        while i>0 and b[i]>th: i-=1
        th2=(hi+land)/2; j=pk
        while j<len(b)-1 and b[j]>th2: j+=1
        out.append(f"{off[i]:+.1f}..{off[j]:+.1f}{'' if hi-max(road,land)>12 else '?'}")
    print(name,' '.join(out))
prof(L_n,-1,'L_n from 8424, 30 m each'); prof(R_n,1,'R_n from 8424'); prof(LC,-1,'LC u -188..275'); prof(RC,1,'RC u -258..275'); prof(WL,-1,'WL'); prof(WR,1,'WR')
I=[np.asarray(p) for k,p in ISL]
prof(Sl([(9010,-4.6),(9030,-4.4),(9050,-4.15),(9080,-3.95),(9100,-3.85),(9150,-4.2),(9180,-4.35),(9200,-4.25),(9250,-4.2),(9300,-4.5),(9330,-4.6),(9350,-4.3),(9370,-3.95)]),-1,'median right edge from 9010')
prof(Sl([(9010,-10.2),(9020,-12.25),(9030,-13.1),(9050,-14.25),(9080,-15.9),(9110,-18.2),(9130,-19.8),(9150,-21.8),(9180,-23.6),(9190,-23.8),(9230,-24.0),(9300,-24.3),(9320,-23.8),(9330,-23.1),(9350,-21.9),(9370,-21.35)]),1,'median left edge from 9010')
