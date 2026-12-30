# backed.py CMP.tsv WAYS_NEW PLAN_NEW WAYS_TODAY PLAN_TODAY "STREET" : where the new plan gives the cars another number of lanes than today's game: is it backed by two readers? Every stretch that is not is printed.
import sys,csv,collections; CP,W1,P1,W0,P0,ST=sys.argv[1:7]; sys.argv=['x']; import streetnum as S
c=S.city(); ids=[e['i'] for e in c.E if e['name']==ST and not e['link']]; N=S.cars(c,ids,W1,P1); T=S.cars(c,ids,W0,P0); A=S.mine(c,ids); R=collections.defaultdict(list)
for r in csv.DictReader(open(CP,encoding='utf-8'),delimiter='\t'): R[int(r['piece'])].append((float(r['from']),float(r['to']),r['state']))
K=collections.Counter(); O=[]
for i in ids:
    w=c.L[i]/len(A[i]); st=[]
    for u,(n,t,a) in enumerate(zip(N[i],T[i],A[i])):
        x=(u+.5)*w; K['all']+=w
        if a[0]=='X': K['crossing']+=w; st.append(None); continue
        if n[:2]==t[:2]: K['same as today']+=w; st.append(None); continue
        q=next((s for f,g,s in R[i] if f<=x<=g),'none'); K['new, '+q]+=w; st.append((q,str(t[:2]),str(n[:2]),S.T3(a[0]),S.T3(a[1])) if not q.startswith('agree') else None)
    O+=[(i,a,b)+x for a,b,x in S.runs(st) if x]
print('compared %.0f of %.0f m'%(K['all'],sum(c.L[i] for i in ids)))
for k,v in K.most_common(): print('%-45s %6.0f m %5.1f %%'%(k,v,100*v/K['all']))
for o in O: print(*o)
