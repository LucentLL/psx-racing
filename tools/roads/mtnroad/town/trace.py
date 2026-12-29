import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from strip import *
from scipy.ndimage import uniform_filter1d,gaussian_filter1d
import importlib.util
src=open(__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/gaptrace.py',encoding='utf-8').read(); i=src.index('def path('); j=src.index('GY='); ns={'np':np}; exec(src[i:j],ns); path=ns['path']
st=Stage('brock'); SHF=(-.2,.75); PPM=10.; V0,V1=-20.,14.; A,B=6100,7800
im=np.asarray(strip(st,A,B,V0,V1,PPM,12,SHF)).astype(float)[::-1]; R_,G_,B_=im[...,0],im[...,1],im[...,2]; Y=R_-B_-0.4*np.abs(R_-G_); L=im.min(2)
g=lambda a:gaussian_filter1d(a,1.0,axis=1)
hat=lambda a,o=7: g(a)-0.5*(np.roll(g(a),o,1)+np.roll(g(a),-o,1)); y=uniform_filter1d(hat(Y),20,axis=0); n=im.shape[0]; s=A+(np.arange(n)+.5)/PPM; c=lambda v:(v-V0)*PPM
r,q=path(-y/25.,np.full(n,c(-7.5)),np.full(n,c(1.5))); sr=s[r.astype(int)]; Yv=gaussian_filter1d(V0+(q+.5)/PPM,3); st_=y[r.astype(int),q]
np.savez(__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/main/yellow.npz',s=sr,yellow=Yv,strength=st_)
for a in range(6110,7800,40): k=np.abs(sr-a).argmin(); print(a,'%.1f (%.0f)'%(Yv[k],st_[max(0,k-20):k+20].mean()),end='  ')
print()
