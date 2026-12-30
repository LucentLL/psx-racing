# racecmp.py ANSWERS_A ANSWERS_B OUT.tsv : two readers of a race route folder, every meter of all its pieces, each direction on its own. Whole length of both directions = base.
# read by two = same number of lanes AND both sure of this side (sure: y both sides, w only with the arrow, a only against it, n none). The rest is listed as stretches to look at again. '-' against the arrow = other roadway, nothing to read there; one reader '-' and the other a number = differ.
import sys,csv,collections; FA,FB,OUT=sys.argv[1:4]; sys.argv=['x']; import streetnum as S,os
c=S.city(); ids=[int(l.split('\t')[0]) for l in open(os.path.dirname(FA)+'/pieces.tsv').read().split('\n')[1:] if l.strip()]
A,ba=S.second(c,ids,[FA]); B,bb=S.second(c,ids,[FB]); K=collections.Counter(); o=[]; miss=[i for i in ids if any(z[0] is None for z in A[i]) or any(z[0] is None for z in B[i])]
def notes(F):
    R=collections.defaultdict(list)
    for l in open(F,encoding='utf-8-sig'):
        q=[z.strip() for z in l.split('|')]
        if len(q)>=7 and q[0].isdigit(): R[int(q[0])].append((float(q[1]),float(q[2]),q[6]))
    return lambda i,a,b:' / '.join(dict.fromkeys(n for x,y,n in R[i] if x<b and y>a))
NA,NB=notes(FA),notes(FB); import os; TH=os.environ.get('THIRD')=='1'
for i in ids:
    w=c.L[i]/len(A[i]); ow=c.E[i]['oneway']
    for k,side in ((0,'with'),(1,'against'))[:1 if ow else 2]:
        st=[]
        for a,b in zip(A[i],B[i]):
            x,y=a[k],b[k]; ok=lambda z:z[2] in('y','w' if k==0 else 'a'); num=lambda z:None if z is None else 'X' if z=='X' else sum(z)
            if a[0] is None: q='not covered'
            elif b[0] is None: q='not covered' if not TH else 'crossing' if a[0]=='X' else 'other roadway' if x is None else 'one reader, sure' if ok(a) else 'one reader, not sure'   # THIRD=1: the second reader had only the not-sure strips and a random third (racesecond.py)
            elif a[0]=='X' or b[0]=='X': q='crossing' if a[0]==b[0] else 'crossing for one'
            elif x is None and y is None: q='other roadway'
            elif num(x)!=num(y): q='differ'
            else: q='read by two' if ok(a) and ok(b) else 'same number, not sure'
            K[q]+=w; K['turn lanes otherwise']+=w*(q=='read by two' and x!=y); st.append((q,S.T3(x),a[2],S.T3(y),b[2]))
        o+=[(i,c.E[i]['name'],side,a,b,*x,NA(i,a,b),NB(i,a,b)) for a,b,x in S.runs(st) if x[0] not in('read by two','crossing','other roadway','one reader, sure')]
tot=sum(v for k,v in K.items() if k!='turn lanes otherwise'); print('%d pieces, %.0f m of road, %.0f m of directions judged | pieces not covered to the end: %s | unreadable lines %d %d'%(len(ids),sum(c.L[i] for i in ids),tot,miss or 'none',len(ba),len(bb)))
print(' | '.join('%s %.1f %%'%(k,100*v/tot) for k,v in K.most_common())); csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','side','from','to','what','A','A_sure','B','B_sure','A_note','B_note')]+sorted(o,key=lambda r:-(r[4]-r[3])))
print(len(o),'stretches; over 8 m:',sum(r[4]-r[3]>8 for r in o))
