# jold.py JT.tsv NEWWAYS OLDWAYS OLDCITY : the broken-off joints of JT, with the lanes the cars have there in the new run and in the shipped game's city
import sys,csv,collections; JT,NW,OW,OC=sys.argv[1:5]; sys.argv=['x']
from street import *; import isl
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); o=City(OC); R=list(csv.DictReader(open(JT,encoding='utf-8'),delimiter='\t')); I={int(r[k]) for r in R for k in('from','to')}
def ways(f):
    d=collections.defaultdict(list)
    for t,k,_,P in isl.ways(f):
        if t=='L' and k[0] in I: d[k[0]].append(P)
    return d
A,B=ways(NW),ways(OW); near=lambda W,i,n:sum(min(np.hypot(*(P[0]-n)),np.hypot(*(P[-1]-n)))<12 for P in W[i])
def same(i): return i<len(o.E) and o.E[i]['name']==c.E[i]['name'] and max(np.hypot(*(np.array(o.P[i][q])-c.P[i][q])) for q in(0,-1))
S=collections.Counter()
for r in R:
    i,j,n=int(r['from']),int(r['to']),np.array(c.N[int(r['node'])]); a=near(A,i,n),near(A,j,n); b=near(B,i,n),near(B,j,n); q=[int(z) for z in r['read'][5:].split('|')]; lost=min(q)-min(b); d=(same(i),same(j))
    S['in the shipped game too' if lost>0 else 'not in the shipped game']+=1
    print(r['street'],'node',r['node'],i,'->',j,'photo %d|%d'%tuple(q),'new run %d|%d'%a,'shipped %d|%d'%b,'broken off: new',min(q)-min(a),'shipped',lost,'| same piece, ends moved by m',[z if z is False else round(float(z),1) for z in d])
print(dict(S))
