# bypiece.py WAYS CITY TRACEDIR STEP PIECE.. : along each street piece (its own direction a -> b, s in meters): lanes of the photo | lanes of the game, sideways place, > with the piece, < against it
import sys,os; WY,CT,D,ST,*IDS=sys.argv[1:]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import isl,paintzones as Z
c=City(CT); TR=[]
for q in open(D+'/tracks.txt'):
    if q[0]=='#' or ':' not in q: continue
    h,w=q.split(':',1); O,d,nn=Z.frame(h.split()[0]); w=np.array([list(map(float,x.split(','))) for x in w.split('#')[0].split()]); TR.append((h.strip(),O+w[:,:1]*d+w[:,1:]*nn))
G=[(k,P) for t,k,_,P in isl.ways(WY) if t=='L']
def lat(P,p,t):
    a=(P-p)@t; o=[]
    for k in np.flatnonzero((a[:-1]<=0)!=(a[1:]<=0)):
        v=P[k+1]-P[k]; m=(v@t)/np.hypot(*v)
        if abs(m)<.5: continue
        x=P[k]+v*(a[k]/(a[k]-a[k+1])); y=float((x-p)@np.array([-t[1],t[0]]))
        if abs(y)<16: o.append((y,1 if m>0 else -1))
    return o
for i in map(int,IDS):
    Q=c.P[i]; L=cum(Q)[-1]; e=c.E[i]; print('== %d %s %d>%d L%.0f'%(i,e['name'],e['a'],e['b'],L))
    for x in np.arange(3,L-1,float(ST)):
        p=at(Q,[x])[0]; t=tan(Q,x); a=[]
        for h,P in TR:
            for y,g in lat(P,p,t):
                if all(abs(y-u)>1. or g!=w for u,w,_ in a): a.append((y,g,h))
        b=[]
        for k,P in G:
            if k[0]!=i: continue
            for y,_ in lat(P,p,t): b.append((y,k[1]))
        f=lambda q:' '.join('%+.1f%s'%(v[0],'>' if v[1]>0 else '<') for v in sorted(q,reverse=True))
        print('%5.0f | %-34s | %s'%(x,f(a),f(b)))
