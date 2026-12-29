# capland.py <in.json> <out.json> <stage> <from>,<to>,<lat0>,<lat1>,<h0>,<slope> ... : laid land and field between two laps and two distances from the lap stand at most h0 + slope*(lat-lat0) above the road (a heap the survey made of a tall hedge). Seen on the photo first, place by place.
import sys,json,numpy as np; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); st=Stage(sys.argv[3]); q=np.arange(0,(st.n-1),.05); i=q.astype(int); f=q-i; C=st.P[i]*(1-f[:,None])+st.P[i+1]*f[:,None]; Yl=st.y[i]*(1-f)+st.y[i+1]*f; T=st.P[i+1]-st.P[i]; T/=np.hypot(*T.T)[:,None]; K=cKDTree(C)
def cap(X,y):
    dd,k=K.query(X); lat=((X-C[k])*np.c_[T[k,1],-T[k,0]]).sum(1); m=4*q[k]; o=y.copy()
    for a in sys.argv[4:]:
        a0,a1,l0,l1,h0,sl=map(float,a.split(',')); s=np.sign(l0) or 1.; u=np.abs(lat); c=Yl[k]+h0+sl*(u-abs(l0)); ins=(m>=a0)&(m<=a1)&(lat*s>0)&(u>=abs(l0))&(u<=abs(l1)); e=np.minimum.reduce([(m-a0)/4,(a1-m)/4,(u-abs(l0))/2,(abs(l1)-u)/3]); e=np.clip(e,0,1); o=np.where(ins&(o>c),o+(c-o)*e,o)
    return o
n=0; most=0
for p in d['parts']:
    if p['m'] not in('verge','floor'): continue
    v=np.array(p['v'],float).reshape(-1,3); o=cap(v[:,[0,2]],v[:,1]); n+=int((v[:,1]-o>.01).sum()); most=max(most,float((v[:,1]-o).max())); v[:,1]=o; p['v']=[round(float(x),4) for x in v.ravel()]
g=np.array(d['gy'],float); G=2.*np.c_[d['gx'],d['gz']] if max(map(abs,d['gx']))<3000 else np.c_[d['gx'],d['gz']]; o=cap(G.astype(float),g); print('corners down %d, field places down %d, most %.1f ft'%(n,(g-o>.01).sum(),3.28*max(most,(g-o).max()))); d['gy']=[round(float(x),3) for x in o]; json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
