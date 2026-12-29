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
def smoothfit(y,w,L,dt=.25):      # least squares with a stiff rod through the finds: waves shorter than about L metres go, corners and jumps cannot be
    n=len(y); lam=(L/(2*np.pi*dt))**4; D2=diags([np.ones(n-2),-2*np.ones(n-2),np.ones(n-2)],[0,1,2],shape=(n-2,n)); return spsolve(csc_matrix(diags(w)+lam*D2.T@D2),w*y)
def refine(kn,R=.7,along=5.,smooth=6.,least=5.):
    kn=np.array(kn,float); tt,vv,g=white(6204.,7760.); m=(tt>=kn[0,0])&(tt<=kn[-1,0]); t=tt[m]; p=np.interp(t,kn[:,0],kn[:,1])
    off=np.arange(-R,R+.01,.05); J=np.clip(np.round((p[:,None]+off[None]-vv[0])/.05).astype(int),0,len(vv)-1); q=np.take_along_axis(g[m],J,1); q=gaussian_filter1d(q,along/.25/2.35,axis=0)
    b=q.argmax(1); s=q.max(1); d=off[b]; ok=(s>least)&(np.abs(d)<R-.03); w=np.where(ok,np.clip(s/(least*3),.2,1.),0.); y=np.where(ok,p+d,p); L=max(smooth*2.5,9.); base=np.where(ok,w,.01)
    f=smoothfit(y,base,L)
    for _ in range(4): r=np.abs(y-f); f=smoothfit(y,np.where(ok,w/(1+(r/.12)**4),.01),L)      # a car, a branch, a shadow is no line
    return t,f,ok.mean(),np.abs(f-p)
def kinks(t,p,name,deg=4.):      # CHECK: a painted line never turns against the road by more than this within 4 m
    a=np.arange(t[0],t[-1]-8,1.); g=lambda x: np.interp(x,t,p); k=np.degrees(np.abs((g(a+8)-g(a+4))/4-(g(a+4)-g(a))/4)); b=k>deg
    print(('KINK ' if b.any() else 'line smooth ')+name,'most %.1f degrees within 4 m'%k.max(),('at '+', '.join('%d'%x for x in np.unique(np.round((a[b]+4)/10)*10)[:8])) if b.any() else ''); return b.any()
