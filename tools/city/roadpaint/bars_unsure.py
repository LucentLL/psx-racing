# bars_unsure.py TABLE OUT [M=30] : the rows of a line table that are "not sure" within M meters of the end a car drives to, where a crossing lies ahead: a signal node or another street's node within 40 m beyond that end (the halves of a divided road have their crossing one node further on).
import sys,csv,collections; TB,OUT=sys.argv[1:3]; M=float(sys.argv[3]) if len(sys.argv)>3 else 30.; sys.argv=['x']; import streetnum as S,numpy as np
from street import *
c=S.city(); nb=c.S[b'NODE']; fl=lambda n:nb[4+9*n+8]; T=list(csv.DictReader(open(TB,encoding='utf-8'),delimiter='\t')); at_=collections.defaultdict(list)
for e in c.E: at_[c.ab[e['i']][0]].append(e['i']); at_[c.ab[e['i']][1]].append(e['i'])
nm=c.E[int(T[0]['edge'])]['name']; g=collections.defaultdict(list)
CR=[]   # crossing nodes: signal, or another street of any class that is no link
for n in at_:
    o={c.E[j]['name'] or '(no name)' for j in at_[n] if c.E[j]['name']!=nm and not c.E[j]['link']}
    if fl(n)&4 or o: CR.append((*map(float,c.N[n]),n,fl(n),'/'.join(sorted(o)),min([c.E[j]['cls'] for j in at_[n] if c.E[j]['name']!=nm] or [9])))
XY=np.array([q[:2] for q in CR])
for r in T:
    i=int(r['edge']); s=float(r['s_from_a_m']); L=c.L[i]; ab=r['direction']=='ab'; d=L-s if ab else s
    if d<=M: g[i,r['direction']].append((d,r))
o=[]
for (i,di),v in g.items():
    L=c.L[i]; p,t=(at(c.P[i],[L])[0],tan(c.P[i],L)) if di=='ab' else (at(c.P[i],[0])[0],-tan(c.P[i],0)); w=XY-p; al=w@t; la=abs(w@np.array([-t[1],t[0]])); k=[j for j in np.flatnonzero((al>-2)&(al<40)&(la<22))]
    if not k: continue
    k=sorted(k,key=lambda j:(CR[j][3]==0,al[j])); b=CR[k[0]]; u=sum(r['sure']!='1' for _,r in v); o.append((i,di,b[2],b[3],round(float(al[k[0]])),round(L,1),len(v),u,'; '.join(dict.fromkeys(CR[j][4] for j in k if CR[j][4]))[:50],min(CR[j][5] for j in k),' ; '.join('%s: %s%s'%(r['s_from_a_m'],r['lines_between_lanes_m'],'' if r['sure']=='1' else ' ?') for _,r in v)))
o.sort(key=lambda r:(r[3]==0,-r[7])); csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','direction','node','signal','ahead_m','length','rows','not_sure','streets','class','rows_list')]+o)
print('ends before a crossing: %d, with a signal %d; with a not-sure row %d, with a signal %d; not-sure rows there %d'%(len(o),sum(r[3]>0 for r in o),sum(r[7]>0 for r in o),sum(r[7]>0 and r[3]>0 for r in o),sum(r[7] for r in o)))
for r in o:
    if r[7]: print(*r[:10],sep=' | ')
