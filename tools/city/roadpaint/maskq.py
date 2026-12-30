# maskq.py PLAN OUT : pieces whose turn-only lanes in PLAN are not the ones read before the junction (last reading of the piece, both sides), pieces with the right number only
import sys,csv; PL,OUT=sys.argv[1:3]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes
B=Lanes(PL); PRN={5:1,6:2,7:3,8:4,21:5,12:2,13:3,14:4,22:5,9:1,10:2,11:3}; o=[]; n=0
for i in sorted(T):
    e=c.E[i]
    if not e['oneway']: continue
    r=B.r[i]; L=cum(c.P[i])[-1]
    if len(r)<3: continue
    s=list(r[3:8]) if r[2]&8 else None; Q=[q for q in merge(i) if q[2]!='J' and '?' not in q[2] and '<' not in q[2]]
    if not Q or Q[-1][1]<L-45: continue
    w=[z for z in Q[-1][2].split() if z.startswith('>')]; N=s[0] if s else PRN.get(r[1] if r[1]!=255 else r[0]); m=s[3] if s else 0; n+=1
    want=sum(1<<k for k,z in enumerate(w) if z[1:] in('l','r','ll','rr'))
    if N==len(w) and m!=want: o.append((i,e['name'],round(L),N,bin(m),bin(want),Q[-1][2],'set' if s else 'no set',Q[-1][3]))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(o); print(n,'pieces with a reading at the end;',len(o),'with other turn-only lanes'); import collections; print(collections.Counter((q[1]) for q in o)); [print(*q) for q in o if q[1].startswith('Eastway')]
