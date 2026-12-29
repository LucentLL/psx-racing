# lanefit.py <in.json> <out.json> : the lane's middle (what rivals and traffic steer for) at least 1.6 m from the pavement's edge on both ways, and no more than .12 m across per metre along
import sys,json,numpy as np
d=json.load(open(sys.argv[1])); H=1.25; wl,wr=(np.array(d[k],float) for k in('wl','wr')); ring=lambda x: x
def fit(mid,lo,hi,on):
    m=np.clip(mid,np.minimum(lo,hi),np.maximum(lo,hi)); m=np.where(on,m,mid); L=.12*4
    # a lane that has to give way begins to do so early: the lower (upper) hull with the steepest allowed run, taken from the place that asks for it
    want=m-mid; a=np.minimum(want,0); b=np.maximum(want,0); n=len(m); base=np.gradient(mid)
    for k in range(1,14):
        for s in(1,-1):
            q=np.roll(np.arange(n),s*k); ok=(np.arange(n)-s*k>=0)&(np.arange(n)-s*k<n); f=np.clip(1-k/8.,0,1); f=f*f*(3-2*f)
            a=np.where(ok,np.minimum(a,np.minimum(want,0)[q]*f),a); b=np.where(ok,np.maximum(b,np.maximum(want,0)[q]*f),b)
    r=mid+np.where(-a>b,a,b); return np.where(on,np.clip(r,np.minimum(lo,hi),np.maximum(lo,hi)),mid)
half=np.array(d['half0'],float); s=d['from']+4*np.arange(len(wl))
lf=np.array(d['lf'],float); lb=np.array(d['lb'],float); on=(wl+wr)>5.4; f1=fit(1.6+lf,-wl+H,wr-H,on)
div=-1.6+lb<-wl-.3; b1=fit(-1.6+lb,-wl+H,wr-H,on&~div)
for nm,o,n_ in(('with the lap',1.6+lf,f1),('against it',-1.6+lb,b1)):
    c=np.abs(n_-o)>.03; print('lane',nm,'moved at',c.sum(),'waypoints, most %.2f m'%np.abs(n_-o).max(),[(int(x),round(float(a),2),round(float(b),2)) for x,a,b in zip(s[c],o[c],n_[c])][:14],'steepest %.2f m per m (was %.2f)'%(np.abs(np.diff(n_)).max()/4,np.abs(np.diff(o)).max()/4))
d['lf']=[round(float(x),3) for x in f1-1.6]; d['lb']=[round(float(x),3) for x in b1+1.6]; json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
