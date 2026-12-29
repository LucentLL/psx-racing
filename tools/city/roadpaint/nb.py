# nb.py PLAN ids.. : what joins each end of a piece: id, name, lanes in PLAN, length, angle
import sys; LP=sys.argv[1]; I=list(map(int,sys.argv[2:])); sys.argv=['x']
from street import *; from lanes_census import PROFILES as PR; import collections
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); l=Lanes(LP)
N=collections.defaultdict(list)
for i,e in enumerate(c.E): N[c.ab[i][0]].append((i,0)); N[c.ab[i][1]].append((i,1))
def n(i):
    r=l.r[i]; p=c.E[i]['prof']
    if r: p=r[1] if r[1]!=255 else r[0]
    return PR[p][0]
for i in I:
    L=cum(c.P[i])[-1]; print(i,c.E[i]['name'],n(i),'L %.0f'%L)
    for en in(0,1):
        v=c.ab[i][en]; print('   ',['start','end'][en],'node',v,' ; '.join('%d%s %s %s L%.0f%s'%(j,'ab'[k],n(j),c.E[j]['name'][:22],cum(c.P[j])[-1],' link' if c.E[j]['link'] else '') for j,k in N[v] if j!=i))
