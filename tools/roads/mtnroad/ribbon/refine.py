# the white lines of the photo near where they were read by eye: brightest thin line within +-R of the reading, averaged along the road, smoothed; prints how far the readings were off
from yframe import *
_c={}
def white(t0,t1,v0=-22.,v1=20.,dt=.25,dv=.05):
    k=(t0,t1)
    if k not in _c:
        tt=np.arange(t0,t1,dt); vv=np.arange(v0,v1,dv); C=Yf(tt,0.); N=np.stack([np.interp(tt,YT,YN[:,j]) for j in (0,1)],1)
        X=C[:,None,0]+N[:,None,0]*vv[None]+SHF[0]; Z=C[:,None,1]+N[:,None,1]*vv[None]+SHF[1]; a=ST.sample(st,X,Z,12).astype(float).min(2)     # white is bright in every colour, yellow is not
        g=gaussian_filter1d(a,1.2,axis=1)-gaussian_filter1d(a,10.,axis=1); _c[k]=(tt,vv,g)
    return _c[k]
def refine(kn,R=.7,along=5.,smooth=6.,least=5.):
    kn=np.array(kn,float); tt,vv,g=white(3262.,5482.); m=(tt>=kn[0,0])&(tt<=kn[-1,0]); t=tt[m]; p=np.interp(t,kn[:,0],kn[:,1])
    off=np.arange(-R,R+.01,.05); J=np.clip(np.round((p[:,None]+off[None]-vv[0])/.05).astype(int),0,len(vv)-1); q=np.take_along_axis(g[m],J,1); q=gaussian_filter1d(q,along/.25/2.35,axis=0)
    b=q.argmax(1); s=q.max(1); d=off[b]; ok=(s>least)&(np.abs(d)<R-.03); w=np.where(ok,s,0.); k=smooth/.25/2.35; d=np.where(ok,d,0.)
    # the middle of the finds, not their mean: a car or a branch is no line
    for _ in range(3): f=gaussian_filter1d(d*w,k)/(gaussian_filter1d(w,k)+1e-3); w=np.where(np.abs(d-f)>.25,w*.2,w)
    f=np.where(gaussian_filter1d(w,k)>.5,f,0.); return t,p+f,ok.mean(),np.abs(f)
