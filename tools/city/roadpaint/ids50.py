# ids50.py CITY LIST OUTIDS OUTCARS [radius] : street pieces with a point within 100 m of a place of the list (ids) and within the radius (cars, for the traffic run)
import sys; CT,LS,O1,O2=sys.argv[1:5]; R=float(sys.argv[5]) if len(sys.argv)>5 else 170; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
c=City(CT); P=[tuple(map(float,l.split('\t')[2:4])) for l in open(LS).read().split('\n')[1:] if l.strip()]; X=[at(p,np.arange(0,cum(p)[-1]+.1,4.)) if len(p)>1 and cum(p)[-1]>0 else p for p in c.P]
def near(r): return sorted({i for i,p in enumerate(X) for q in P if abs(p[0][0]-q[0])<900 and np.hypot(*(p-q).T).min()<r})
a,b=near(100),near(R); open(O1,'w').write(' '.join(map(str,a))); open(O2,'w').write('\n'.join(map(str,b))+'\n'); print(len(a),len(b)); print(a)
