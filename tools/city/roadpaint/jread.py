# jread.py WAYS PLAN OUT : at every end of a piece with a read lane set: the lanes the cars have there (within 12 m of the node) against the lanes I read on the last stretch at that end
import sys,csv,collections; WY,PL,OUT=sys.argv[1:4]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
import isl; from street import Lanes
A,B=Lanes('lp40_k.bytes'),Lanes(PL); LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(WY):
    if t=='L': LN[k[0]].append((k,P))
o=[]; n=collections.Counter(); ND=collections.Counter(x for e in c.E for x in(e['a'],e['b']))
for i in LN:
    if i>=len(c.E) or i>=len(A.r) or i>=len(c.ab) or not c.E[i]['oneway'] or i not in T: continue
    RD=[(a,b,x,g) for a,b,x,g,nt,f in merge(i)]; new=A.r[i]!=B.r[i]
    if not RD: continue
    L=cum(c.P[i])[-1]
    for end in(0,1):
        node=c.E[i]['b' if end else 'a']; Q=[q for q in RD if (q[1]>L-14 if end else q[0]<14) and q[2]!='J']; plain=ND[node]==2
        if not Q: n['no reading at the end']+=1; continue
        q=Q[-1] if end else Q[0]; w=[z for z in q[2].split() if z.startswith('>')]; have=sum(min(np.hypot(*(P[0]-c.N[node])),np.hypot(*(P[-1]-c.N[node])))<12 for k,P in LN[i]); mx=max(sum(z.startswith('>') for z in r[2].split()) for r in RD)
        d=have-len(w); n[('plain' if plain else 'crossing','new' if new else 'today','same' if d==0 else 'cars %+d'%d)]+=1
        if d: o.append((abs(d),'plain' if plain else 'crossing',c.E[i]['name'],i,end,'new' if new else 'today',have,len(w),q[2],mx,len(LN[i]),round(L)))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('off','joint','street','piece','end','set','cars_lanes_at_the_end','read_lanes_at_the_end','reading','read_lanes_most','lanes_of_the_set','length_m')]+sorted(o,key=lambda q:(q[5],q[1]!='plain',-q[0])))
for k,v in sorted(n.items(),key=str): print(k,v)
