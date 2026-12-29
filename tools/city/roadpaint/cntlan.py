# cntlan.py WAYS CITY PLAN TRACEDIR PIECE.. : lanes read off the photo beside the game's lanes, per piece and direction, every 5 m; prints the stretches with numbers and places (left +)
import sys,os; WY,CT,PL,D,*IDS=sys.argv[1:]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import isl,paintzones as Z
c=City(CT); l=Lanes(PL); TR=[]
for q in open(D+'/tracks.txt'):
    if q[0]=='#' or ':' not in q: continue
    h,w=q.split(':',1); O,d,nn=Z.frame(h.split()[0]); w=np.array([list(map(float,x.split(','))) for x in w.split('#')[0].split()]); TR.append((h.strip(),O+w[:,:1]*d+w[:,1:]*nn))
LN={}
for t,k,_,P in isl.ways(WY):
    if t=='L': LN[k]=P
def lat(P,p,t,sg):
    a=(P-p)@t; o=[]
    for k in np.flatnonzero((a[:-1]<=0)!=(a[1:]<=0)):
        v=P[k+1]-P[k]
        if (v@t)*sg<.5*np.hypot(*v): continue
        x=P[k]+v*(a[k]/(a[k]-a[k+1])); y=(x-p)@np.array([-t[1],t[0]])
        if abs(y)<16: o.append(float(y))
    return min(o,key=abs) if o else None
for i in map(int,IDS):
    Q=c.P[i]; L=cum(Q)[-1]; e=c.E[i]; r=l.r[i]; st=list(r[3:8]) if r[2]&8 else '-'; print('%d %s %s L%.0f%s set %s prof %s'%(i,e.get('name') or '','%d>%d'%(e['a'],e['b']),L,' one way' if e['oneway'] else '',st,list(r[:2])))
    ss=np.arange(1 if L<20 else 2.5,L,2.5 if L<40 else 5.); rows=[]
    for s in ss:
        p=at(Q,[s])[0]; t=tan(Q,s); o=[]
        for sg in (1,-1):
            g=sorted((v for k,P in LN.items() if k[0]==i and k[1]==sg for v in [lat(P,p,t,1)] if v is not None),reverse=True); m=[]
            for h,P in TR:
                v=lat(P,p,t,sg)
                if v is not None and all(abs(v-w)>1.5 for w in m): m.append(v)
            o.append((g,sorted(m,reverse=True)))
        rows.append((s,o))
    k=lambda o:tuple((len(g),len(m)) for g,m in o); j=0
    while j<len(rows):
        q=j
        while q+1<len(rows) and k(rows[q+1][1])==k(rows[j][1]): q+=1
        for y in ((j,) if q-j<4 else (j,q)):
            s,o=rows[y]; print('   s %5.1f'%s,'..%5.1f'%rows[q][0] if y==j else '       ',' | '.join('%s game %d %s photo %d %s'%(('with','back')[z],len(g),' '.join('%.1f'%v for v in g),len(m),' '.join('%.1f'%v for v in m)) for z,(g,m) in enumerate(o) if g or m))
        j=q+1
