# snapline.py : a line roughly read off the photo, laid exactly on the paint. snap(world, s, o, reach, color) -> o along s. world(s,o) gives world metres for stations s and metres to the left o
import os; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import numpy as np; from scipy.ndimage import gaussian_filter1d as GF; from scipy.interpolate import make_smoothing_spline as SS
V=None
def photo(X):
    global V
    if V is None:
        import lapview as V_; V=V_; V.PX=16.
    return V.photo(X).astype(float)
def snap(world,s,o,reach=.7,col='w',bend=.012,wave=32.):
    s=np.asarray(s,float); o=np.asarray(o,float); t=np.arange(s[0],s[-1]+.01,.5); base=np.interp(t,s,o); d=np.arange(-reach-.7,reach+.701,.05); n,m=len(t),len(d)
    X=world(np.repeat(t,m),(base[:,None]+d[None]).ravel()).reshape(n,m,2); C=photo(X); g=C.mean(-1) if col=='w' else .6*C[...,0]+.4*C[...,1]; g=g*100/np.maximum(GF(np.median(g,1),6,mode='nearest'),12)[:,None]   # in the shade of a tower the paint stands out as much as in the sun
    w=3   # paint is 0.15 m wide: brighter than what lies 0.25 to 0.55 m beside it, on both sides
    cs=np.cumsum(np.c_[np.zeros(n),g],1); box=lambda a,b:(cs[:,np.clip(np.arange(m)+b,0,m)]-cs[:,np.clip(np.arange(m)+a,0,m)])/np.maximum(1,np.clip(np.arange(m)+b,0,m)-np.clip(np.arange(m)+a,0,m))
    r=box(-1,2)-np.maximum(box(-11,-5),box(6,12)) if col!='yy' else box(-3,4)-np.maximum(box(-14,-8),box(9,15)); r=np.clip(r,0,45)/45.; k=np.abs(d)<=reach+1e-9; r=r[:,k]; dd=d[k]
    r=GF(r,8,axis=0,mode='nearest')   # one dash and its gap together
    cost=-r+.03*(dd/reach)**2; J=cost[0].copy(); B=np.zeros((n,len(dd)),int); q=np.arange(len(dd)); mv=5; big=1e9
    for i in range(1,n):
        P=np.pad(J,mv,constant_values=big); A=np.stack([P[mv+a:mv+a+len(dd)]+bend*a*a for a in range(-mv,mv+1)]); b=A.argmin(0); B[i]=q+b-mv; J=A[b,q]+cost[i]
    p=np.zeros(n,int); p[-1]=int(J.argmin())
    for i in range(n-1,0,-1): p[i-1]=B[i][p[i]]
    seen=r[np.arange(n),p]; y=base+dd[p]*np.clip((seen-.03)/.05,0,1)   # where no paint is seen the reading stays
    W=np.clip(seen,.02,1)/.3; k=np.unique(np.r_[np.arange(0,n,4),n-1])
    if len(k)>=6: y=SS(t[k],y[k],w=np.clip(W[k],.05,3),lam=.5*(wave/6.283)**4)(t)   # a smooth line; what is shorter than about `wave` metres goes
    return t,y,float(np.median(seen)),float((seen>.06).mean())
