# plancheck.py PLAN LINES.tsv [rows shown] : the same comparison as linecheck.py, but from the plan alone, without a dump: line places from S and the width rows (kind 31, kind 32). Pieces without a kind 31 row are named and left out. Closed lanes (kind 28) are taken off at the side they are closed on.
import sys,csv,collections; PL,TB=sys.argv[1:3]; MX=int(sys.argv[3]) if len(sys.argv)>3 else 40; sys.argv=['x']; import streetnum as S,numpy as np
from street import Lanes,rules
c=S.city(); T=[r for r in csv.DictReader(open(TB,encoding='utf-8'),delimiter='\t') if r['sure']=='1']; l=Lanes(PL); R=collections.defaultdict(list); NL={0:(1,1),1:(1,1),2:(2,2),3:(2,2),4:(3,3),20:(3,3),5:(1,0),6:(2,0),7:(3,0),8:(4,0),21:(5,0)}; SPL={10583:(4,2),18910:(4,2),18911:(4,2)}   # no lane set in the plan: the program lays 4 and 2 there, not 3 and 3 (seen by MEDIANS in dump ew2)
for q in rules(l)[0]: R[q[0]].append(q[1:])
K=collections.Counter(); g=collections.defaultdict(list); no=set()
for r in T:
    i=int(r['edge']); s=float(r['s_from_a_m']); L=c.L[i]; x=l.r[i]; w=sorted((q[3],q[4]) for q in R[i] if q[2]==31)
    if not w: no.add(i); K['no width']+=1; continue
    W=float(np.interp(s,*zip(*w))); y=sorted((q[3],q[4]) for q in R[i] if q[2]==32); Y=float(np.interp(s,*zip(*y))) if y else 0.; k=l.get(i,L); Sx=float(np.interp(s,k[:,0],k[:,3])); p=x[1] if x[1]!=255 else x[0]
    st=list(x[3:8]) if x[2]&8 else list(SPL.get(i) or NL.get(p,(0,0)))+[0,0,0]; ce=1 if (st[2]&15)>=2 or p in(1,3,20) and not x[2]&8 else 0; n=st[0]+st[1]+ce; H=n*W+Y; ph=sorted(map(float,r['lines_between_lanes_m'].split()),reverse=True)
    # from the left: lanes b>a, middle strip, yellow gap, lanes a>b
    top=Sx+H/2; ba=[top-W*j for j in range(1,st[1])]; a0=top-W*(st[1]+ce)-Y; ab=[a0-W*j for j in range(1,st[0])]; ln=ab if r['direction']=='ab' else ba
    if len(ln)!=len(ph):   # a closed lane or a middle pocket: the best run of lines counts
        if len(ln)<len(ph): K['other number']+=1; continue
        ln=min((ln[j:j+len(ph)] for j in range(len(ln)-len(ph)+1)),key=lambda v:max(abs(a-b) for a,b in zip(v,ph)))
    m=max((a-b for a,b in zip(ln,ph)),key=abs); g[i].append(m); K['a' if abs(m)<=.3 else 'b' if abs(m)<=.6 else 'c' if abs(m)<=1.2 else 'd']+=1
n=sum(K[z] for z in 'abcd'); print('plan %s: %d sure rows, %d compared, %d on pieces without a width row (%d pieces), %d with fewer lanes than the photo'%(PL.split('/')[-1],len(T),n,K['no width'],len(no),K['other number'])); print('largest difference: within 0.3 m %.1f %% | 0.3 to 0.6 %.1f %% | 0.6 to 1.2 %.1f %% | more than 1.2 m %.1f %%'%tuple(100*K[k]/max(n,1) for k in 'abcd'))
Z=sorted(((max(map(abs,v)),i,round(float(np.median(v)),1),len(v)) for i,v in g.items()),reverse=True); print('worst row per piece (piece worst, middle, rows):',' '.join('%d:%.1f,%+.1f(%d)'%(i,a,m,k) for a,i,m,k in Z[:MX] if a>.6)); print('without width row:',' '.join(map(str,sorted(no))))
