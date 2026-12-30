# jthru.py WAYS PLAN OUT : plain joints where a lane goes on on the photo on both sides and is broken off in the game (both readings have more lanes at the joint than the cars)
import sys,csv,collections; WY,PL,OUT=sys.argv[1:4]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
import isl; from street import Lanes
A,B=Lanes('lp40_k.bytes'),Lanes(PL); rr=rules(Lanes(PL))[0]; RW=collections.defaultdict(list)
for q in rr: RW[q[0]].append(q[1:])
LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(WY):
    if t=='L': LN[k[0]].append((k,P))
ND=collections.defaultdict(list)
for i,e in enumerate(c.E): ND[e['a']].append((i,0)); ND[e['b']].append((i,1))
def at(i,end):
    nd=c.N[c.E[i]['b' if end else 'a']]; L=cum(c.P[i])[-1]; RD=merge(i); Q=[q for q in RD if (q[1]>L-14 if end else q[0]<14)]
    q=(Q[-1] if end else Q[0]) if Q else None
    if q is None or q[2]=='J' or '?' in q[2] or '<' in q[2]: return None
    return sum(z.startswith('>') for z in q[2].split()),sum(min(np.hypot(*(P[0]-nd)),np.hypot(*(P[-1]-nd)))<12 for k,P in LN[i]),q[2]
o=[]; n=collections.Counter()
for nd,E in ND.items():
    if len(E)!=2 or not all(i in T and i in LN and c.E[i]['oneway'] for i,_ in E) or E[0][1]==E[1][1]: continue
    (i,_),(j,_)=sorted(E,key=lambda q:-q[1]); p,q=at(i,1),at(j,0)
    if not p or not q: n['no reading']+=1; continue
    lost=min(p[0],q[0])-min(p[1],q[1]); n['lanes broken off %d'%lost if lost>0 else 'fine' if lost==0 else 'more than read']+=1
    if lost<0: o.append((lost,c.E[i]['name'],nd,i,j,'%s %s'%('new' if A.r[i]!=B.r[i] else 'today','new' if A.r[j]!=B.r[j] else 'today'),'read %d | %d'%(p[0],q[0]),'cars %d | %d'%(p[1],q[1]),p[2],q[2],[r for r in RW[i] if r[0]==1],[r for r in RW[j] if r[0]==0],B.r[i][1],B.r[j][0],*np.round(c.N[nd])))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('lanes_lost','street','node','from','to','sets','read','cars','reading_before','reading_after','rows_before','rows_after','prof_before','prof_after','x','z')]+sorted(o,key=lambda q:-q[0])); print(dict(n)); print(collections.Counter(q[5] for q in o))
