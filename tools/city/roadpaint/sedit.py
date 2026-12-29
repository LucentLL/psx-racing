# sedit.py IN CITY OUT "PIECE s:S s:= .." .. : the sideways shift (S) of a piece set by hand at stations; between two given stations smooth from one to the other, before the first and behind the last as it was; '=': the value it has there
import sys; A,CT,OUT,*V=sys.argv[1:]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(A); c=City(CT)
for w in V:
    i,*K=w.split(); i=int(i); L=cum(c.P[i])[-1]; k=l.get(i,L); o=k[~np.isnan(k[:,3])]; f=lambda s:np.interp(s,o[:,0],o[:,3]); s=np.unique(np.r_[0,np.arange(2.5,L,2.5),L]); S=f(s)
    K=[(min(float(a),L),f(min(float(a),L)) if b=='=' else float(b)) for a,b in (x.split(':') for x in K)]
    for (a,x),(b,y) in zip(K,K[1:]): m=(s>=a)&(s<=b); t=(s[m]-a)/(b-a); S[m]=x+(y-x)*t*t*(3-2*t)
    side=lambda j:[(q[0],q[j]) for q in k if q[j]==q[j]] or None
    l.put(i,L,np.c_[s,S],side(1),side(2),step=5.); print(i,'S',np.round(S[::max(1,len(S)//8)],2).tolist())
rule_add(l,[int(w.split()[0]) for w in V]); l.write(OUT)
