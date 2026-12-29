# mvone.py IN OUT PIECE S DV [FADE] : moves the cross section (S) of one piece by DV m (left +) at station S, fading out over FADE m on the outer side (25 m on the other)
import sys; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); l=Lanes(A[0]); i=int(A[2]); s0,dv=float(A[3]),float(A[4]); F=float(A[5]) if len(A)>5 else 55.; way=1 if F>0 else -1; F=abs(F)
L=cum(c.P[i])[-1]; k=l.get(i,L); K=k[~np.isnan(k[:,3])]; s=np.unique(np.r_[0,np.arange(2.5,L,2.5),L]); x=(s-s0)*way; t=np.where(x>=0,np.clip(x/F,0,1),np.clip(-x/25,0,1)); S=np.interp(s,K[:,0],K[:,3])+dv*(1-t*t*(3-2*t))
side=lambda j:[(r[0],r[j]) for r in k if r[j]==r[j]] or None
l.put(i,L,np.c_[s,S],side(1),side(2),step=5.); rule_add(l,[i]); l.write(A[1]); print(i,np.round(l.get(i,L)[:,[0,3]],2).tolist()[-12:])
