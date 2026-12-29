# yel.py : the double yellow of the photo against the street's own line (v=0): where is it off
import sys; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; import trace_main as D
from scipy.ndimage import gaussian_filter1d
tt=np.arange(6204.,7756.,.25); vv=np.arange(-3,3,.05); C=Yf(tt,0.); N=np.stack([np.interp(tt,YT,YN[:,j]) for j in (0,1)],1); I_=ST.sample(st,C[:,None,0]+N[:,None,0]*vv[None]+SHF[0],C[:,None,1]+N[:,None,1]*vv[None]+SHF[1],12).astype(float); w=I_[:,:,0]-I_[:,:,2]
g=gaussian_filter1d(w,2.4,axis=1)-gaussian_filter1d(w,12.,axis=1); g=gaussian_filter1d(g,8,axis=0); k=g.argmax(1); s=g.max(1); v=vv[k]
for a,b in D.YEL:
    m=(tt>=a)&(tt<=b)&(s>6); 
    if not m.any(): print(a,b,'not seen'); continue
    q=np.abs(v[m]); print('%d to %d: seen on %.0f %%, off %.2f m in the middle, %.2f at 95 %%'%(a,b,100*m.sum()/max(1,((tt>=a)&(tt<=b)).sum()),np.median(q),np.percentile(q,95)),'over 0.3 m at',[(int(x),round(float(z),2)) for x,z in zip(tt[m],v[m]) if abs(z)>.3][::8][:30])
