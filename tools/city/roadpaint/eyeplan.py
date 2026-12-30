# eyeplan.py EYE.tsv PLAN.. : like eyechk.py, but from a plan alone (kind 31 width, kind 32 gap, S), before a dump exists. Closed lanes (kind 28) are counted as open, their lines stay where they are.
import sys,csv,collections; AV=sys.argv[1:]; sys.argv=['x']; import streetnum as S,numpy as np; from street import Lanes,rules
c=S.city(); T=list(csv.DictReader(open(AV[0],encoding='utf-8'),delimiter='\t')); NL={0:(1,1),1:(1,1),2:(2,2),3:(2,2),4:(3,3),20:(3,3),5:(1,0),6:(2,0),7:(3,0),8:(4,0),21:(5,0)}; SPL={10583:(4,2),18910:(4,2),18911:(4,2)}
for F in AV[1:]:
    l=Lanes(F); R=collections.defaultdict(list); [R[q[0]].append(q[1:]) for q in rules(l)[0]]; K=collections.Counter(); print('==',F.split('/')[-1])
    for r in T:
        i=int(r['piece']); L=c.L[i]; x=l.r[i]; w=sorted((q[3],q[4]) for q in R[i] if q[2]==31); y=sorted((q[3],q[4]) for q in R[i] if q[2]==32); k=l.get(i,L); p=x[1] if x[1]!=255 else x[0]; st=list(x[3:8]) if x[2]&8 else list(SPL.get(i) or NL.get(p,(0,0)))+[0,0,0]; ce=1 if (st[2]&15)>=2 or p in(1,3,20) and not x[2]&8 else 0; o=[]
        if not w: print(i,'no width row'); continue
        for z in r['places'].split():
            s,v=map(float,z.split(':')); W=float(np.interp(s,*zip(*w))); Y=float(np.interp(s,*zip(*y))) if y else 0.; Sx=float(np.interp(s,k[:,0],k[:,3])); top=Sx+((st[0]+st[1]+ce)*W+Y)/2; n=int(r['line'])
            at_=top-W*n if r['direction']=='ba' else top-W*(st[1]+ce)-Y-W*n; m=at_-v; K['0.3' if abs(m)<=.3 else '0.6' if abs(m)<=.6 else '1.2' if abs(m)<=1.2 else 'more']+=1; o.append('%g:%+.1f'%(s,m))
        print(i,r['direction'],'line',r['line'],r['seen'],'set',st,'|',' '.join(o))
    print(dict(K))
