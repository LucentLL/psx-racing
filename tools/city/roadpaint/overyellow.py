# overyellow.py WAYS LINES.tsv : places where car lanes of a two-way piece reach over the photo's yellow line (lane middle nearer than 1.2 m to it, or beyond), rows of photolines.py with a yellow line
import sys,csv,collections; WY,TB=sys.argv[1:3]; sys.argv=['x']; import streetnum as S,isl,numpy as np
exec(open('linecheck.py').read().split('c=S.city()')[1].split('for t,k,_,P')[0].join(['c=S.city()','']).replace("T=[r for r in csv.DictReader(open(TB,encoding='utf-8'),delimiter='\\t')]","T=list(csv.DictReader(open(TB,encoding='utf-8'),delimiter='\\t'))"))
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in I: LN[k[0],k[1]>0].append(lat(k[0],np.array(P,float)))
n=0; B=collections.defaultdict(list)
for r in T:
    i=int(r['edge'])
    if c.E[i]['oneway'] or r['yellow_m']=='-': continue
    s=float(r['s_from_a_m']); y=float(r['yellow_m'].split()[0]); d=r['direction']=='ab'; q=[float(np.interp(s,z[:,0],z[:,1])) for z in LN.get((i,d),[]) if z[0,0]-.6<=s<=z[-1,0]+.6]; n+=1
    if not q: continue
    g=(y-max(q)) if d else (min(q)-y)
    if g<1.2: B[i,r['direction']].append((s,round(g,1),r['sure']))
print('%d rows with a yellow line looked at; lane middle less than 1.2 m from it or beyond: %d'%(n,sum(map(len,B.values()))))
for k,v in sorted(B.items(),key=lambda q:min(z[1] for z in q[1])): print(*k,'%d rows, %.0f to %.0f m, worst %.1f m at %.0f'%(len(v),v[0][0],v[-1][0],min(z[1] for z in v),min(v,key=lambda z:z[1])[0]))
