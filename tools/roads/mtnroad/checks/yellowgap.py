# yellowgap.py <file.json> : yellow line built where the photo shows bare grey pavement (a line that stops at a mouth). Along the lap, every half metre: the yellowest point of the photo within 1 m of the built line; runs of 5 m and more without yellow that are neither shade nor leaves are listed
import sys; A=sys.argv[:]; sys.argv=['x','brock']
from stages import *; import strip as ST,json; from scipy.ndimage import median_filter
st=Stage('brock'); d=json.load(open(A[1])); W=np.load('waypoints.npy')[:,[0,2]]; from scipy.spatial import cKDTree; K=cKDTree(W)
C=np.concatenate([np.array(p['v'],float).reshape(-1,3)[np.array(p['t'],int).reshape(-1,3)][:,:,[0,2]] for p in d['parts'] if p['m']=='yellow' and len(p['t'])])
P=np.concatenate([C[:,0]*(1-f)*.5+C[:,1]*(1-f)*.5+C[:,2]*f for f in np.linspace(0,1,21)]+[C[:,1]*(1-f)*.5+C[:,2]*(1-f)*.5+C[:,0]*f for f in np.linspace(0,1,21)]); i=K.query(P)[1]; n=len(W); t=W[(i+1)%n]-W[i-1]; t/=np.hypot(*t.T)[:,None]; r=np.c_[t[:,1],-t[:,0]]; D=P-W[i]; s=i*4+(D*t).sum(1); lat=(D*r).sum(1); ok=np.abs(lat)<9; P,t,r,s=P[ok],t[ok],r[ok],s[ok]
b=(s*2).astype(int); _,u=np.unique(b,return_index=True); P,t,r,s=P[u],t[u],r[u],s[u]; o=np.arange(-1,1.01,.1); X=P[:,None,:]+r[:,None,:]*o[None,:,None]
I=ST.sample(st,X[:,:,0]-.2,X[:,:,1]+.75,12).astype(float); y=np.minimum(I[:,:,0],I[:,:,1])-I[:,:,2]; y=(y.max(1)-np.median(y,1)); lum=np.median(I.mean(2),1); gr=np.median(I[:,:,1]-I[:,:,0],1)
print('yellow over its surroundings: median %.0f, tenth %.0f'%(np.median(y),np.percentile(y,10))); bad=(median_filter(y,5)<9)&(lum>95)&(gr<14); run=[]; q0=None
for k in range(len(s)):
    if bad[k] and q0 is None: q0=k
    if q0 is not None and (not bad[k] or k==len(s)-1 or s[k+1]-s[k]>3): 
        if s[k]-s[q0]>=4: run.append((round(float(s[q0])),round(float(s[k])),round(float(y[q0:k+1].mean()))))
        q0=None
print(len(run),'runs',run)
