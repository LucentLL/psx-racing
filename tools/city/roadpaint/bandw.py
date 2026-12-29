# bandw.py ZONE "u,v u,v .." .. : width of a painted band (half height) averaged along a traced line, with its middle beside the traced one, and its colour (yellow or white)
import sys,numpy as np; A=sys.argv[1:]; sys.argv=['x']
import paintzones as Z,strips as S,mos; from scipy.ndimage import map_coordinates as mc
O,d,n=Z.frame(A[0]); q=30
for a in A[1:]:
    P=np.array([[float(x) for x in w.split(',')] for w in a.split()]); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; t=np.arange(0,s[-1],.1); C=np.c_[np.interp(t,s,P[:,0]),np.interp(t,s,P[:,1])]; g=np.gradient(C,axis=0); g/=np.hypot(*g.T)[:,None]; w=np.arange(-1.2,1.21,.02)
    G=C[:,None]+w[None,:,None]*np.c_[-g[:,1],g[:,0]][:,None]; X=O+G[...,:1]*d+G[...,1:]*n; c=X.reshape(-1,2).mean(0); M=float(np.ptp(X.reshape(-1,2),0).max()+4); N=int(M*q); im,_=mos.pmos(c[0],c[1],M,N); L=np.asarray(im.convert('RGB')).astype(float)
    V=np.stack([mc(L[...,k],[N/2-(X[...,1]-c[1])*q,(X[...,0]-c[0])*q+N/2],order=1) for k in range(3)],-1); B=np.median(V,0); y=B.mean(1); b=np.percentile(y,25); m=np.abs(w)<.45; k=np.where(m,y,-1).argmax(); h=(y[k]+b)/2; i=k
    while i>0 and y[i]>h: i-=1
    j=k
    while j<len(w)-1 and y[j]>h: j+=1
    print(A[0],a,'middle %+.2f width %.2f contrast %.0f yellow %.0f (ground %.0f)'%((w[i]+w[j])/2,w[j]-w[i],y[k]-b,B[k,0]-B[k,2],np.median(B[:,0]-B[:,2])))
