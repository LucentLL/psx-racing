# racecmp.py ANSWERS_A ANSWERS_B OUT.tsv : two readers of a race route folder, every meter of all its pieces. Whole length = base. Agree = same number of lanes in each direction AND both sure. The rest is listed as stretches to look at again.
import sys,csv,collections; FA,FB,OUT=sys.argv[1:4]; sys.argv=['x']; import streetnum as S,os
c=S.city(); ids=[int(l.split('\t')[0]) for l in open(os.path.dirname(FA)+'/pieces.tsv').read().split('\n')[1:] if l.strip()]
A,ba=S.second(c,ids,[FA]); B,bb=S.second(c,ids,[FB]); K=collections.Counter(); o=[]; tot=sum(c.L[i] for i in ids)
def n(z): return None if z[0] is None else 'X' if z[0]=='X' else (sum(z[0]),None if z[1] in(None,'X') else sum(z[1]))
def note(F,i,a,b):
    r=[]
    for l in open(F,encoding='utf-8-sig'):
        q=[z.strip() for z in l.split('|')]
        if len(q)>=7 and q[0]==str(i) and float(q[1])<b and float(q[2])>a: r.append(q[6])
    return ' / '.join(dict.fromkeys(r))
for i in ids:
    w=c.L[i]/len(A[i]); ow=c.E[i]['oneway']; st=[]
    for a,b in zip(A[i],B[i]):
        x,y=n(a),n(b); f=lambda z:z if z in(None,'X') or not ow else (z[0],None); x,y=f(x),f(y); q='not covered' if x is None or y is None else 'crossing' if x=='X'==y else 'crossing for one' if 'X' in(x,y) else 'agree' if x==y and a[2]=='y'==b[2] else 'same number, not sure' if x==y else 'differ'; K[q]+=w
        st.append(('' if q in('agree','crossing') else q,S.T3(a[0]),S.T3(a[1]),a[2],S.T3(b[0]),S.T3(b[1]),b[2]))
        if q=='agree': K['agree, turn lanes too']+=w*(a[:2]==b[:2] or (ow and a[0]==b[0]))
    o+=[(i,c.E[i]['name'],a,b,*x,note(FA,i,a,b),note(FB,i,a,b)) for a,b,x in S.runs(st) if x[0]]
print('%d pieces, %.0f m | unreadable lines %d %d'%(len(ids),tot,len(ba),len(bb))); print(' | '.join('%s %.1f %%'%(k,100*v/tot) for k,v in K.most_common()))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','from','to','what','A_with','A_against','A_sure','B_with','B_against','B_sure','A_note','B_note')]+sorted(o,key=lambda r:-(r[3]-r[2])))
print(len(o),'stretches; over 8 m:',sum(r[3]-r[2]>8 for r in o))
