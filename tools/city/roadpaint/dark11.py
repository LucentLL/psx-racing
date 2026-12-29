# dark.py OUT.jpg V0 V1 piece:a-b.. : strips of the photo at 20 px a meter, from V0 to V1 m beside the map line (+ left), brightened for tree shadow (each strip stretched by its own local range)
import sys; AV=sys.argv; sys.path.insert(0,'.'); sys.argv=['x']; from street import *; import mos, numpy as np
from PIL import Image,ImageDraw; from scipy.ndimage import map_coordinates,gaussian_filter
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); V0,V1=float(AV[2]),float(AV[3]); k=11.; R=[]
for w in AV[4:]:
    i,ab=w.split(':'); i=int(i); a,b=map(float,ab.split('-')); st=np.arange(a,b,1/k); q=np.array(at(c.P[i],st)); g=np.arange(a,b+1,2.); T=np.array([tan(c.P[i],min(z,b)) for z in g]); t=np.c_[np.interp(st,g,T[:,0]),np.interp(st,g,T[:,1])]; t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]
    v=np.arange(V1,V0,-1/k); X=q[None,:,0]+v[:,None]*n[None,:,0]; Z=q[None,:,1]+v[:,None]*n[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
    A=np.stack([map_coordinates(ph[...,z],[((m[1]+M/2)-Z)*N/M,(X-(m[0]-M/2))*N/M],order=1) for z in range(3)],-1); L=A.mean(-1); mu=gaussian_filter(L,25); sd=np.sqrt(gaussian_filter((L-mu)**2,25))+4; E=np.clip(128+(L-mu)/sd*45,0,255).astype('u1')
    O=Image.new('RGB',(X.shape[1],2*X.shape[0]+24)); O.paste(Image.fromarray((255*(A.clip(0,255)/255)**.6).astype('u1')),(0,20)); O.paste(Image.fromarray(E).convert('RGB'),(0,X.shape[0]+24)); d=ImageDraw.Draw(O)
    for z in range(int(np.ceil(a/5)*5),int(b)+1,5): d.text(((z-a)*k,4),'%d:%d'%(i,z),fill=(255,255,0))
    for z in range(int(np.ceil(V0/2)*2),int(V1)+1,2): d.text((0,20+(V1-z)*k-6),str(z),fill=(0,255,255))
    R.append(O)
S=Image.new('RGB',(max(r.width for r in R),sum(r.height+8 for r in R)),(255,255,255)); y=0
for r in R: S.paste(r,(0,y)); y+=r.height+8
S.save(AV[1],quality=92); print(S.size)
