# mvS.py IN CITY OUT PIECE:METERS .. : the lanes of a (short) piece moved sideways by so much (S), rule 16
import sys; A,CT,OUT,*V=sys.argv[1:]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(A); c=City(CT)
for v in V:
    i,m=v.split(':'); i=int(i); L=cum(c.P[i])[-1]; k=l.get(i,L); sd=lambda j:[(q[0],q[j]) for q in k if q[j]==q[j]] or None
    l.put(i,L,[(q[0],q[3]+float(m)) for q in k],sd(1),sd(2),step=5. if L>12 else 2.); rule_add(l,[i]); print(i,'S now',np.round(l.get(i,L)[:,3],2).tolist())
l.write(OUT)
