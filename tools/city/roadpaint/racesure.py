# racesure.py ANSWERS_A ANSWERS_B [..pairs] : how much a reader's "sure" is worth: of the length the first calls sure, how much has another number with the second (and the other way round). Crossings apart.
import sys,os,collections; F=sys.argv[1:]; sys.argv=['x']; import streetnum as S
c=S.city(); T=collections.Counter()
for FA,FB in zip(F[::2],F[1::2]):
    ids=[int(l.split('\t')[0]) for l in open(os.path.dirname(FB)+'/pieces.tsv').read().split('\n')[1:] if l.strip()]; A=S.second(c,ids,[FA])[0]; B=S.second(c,ids,[FB])[0]; K=collections.Counter(); W=collections.defaultdict(float)
    for i in ids:
        w=c.L[i]/len(A[i])
        for a,b in zip(A[i],B[i]):
            for k in (0,1)[:1 if c.E[i]['oneway'] else 2]:
                x,y=a[k],b[k]; ok=lambda z:z[2] in('y','wa'[k])
                if a[0] is None or b[0] is None: continue   # not in the second reader's list
                if a[0]=='X'or b[0]=='X': K['crossing for one, A sure']+=w*(a[0]!=b[0] and ok(a)); continue
                d=(x is None)!=(y is None) or x is not None and sum(x)!=sum(y)
                if x is None and y is None: continue
                K['all']+=w; K['A sure']+=w*ok(a); K['A sure, B other number']+=w*(ok(a) and d); K['B sure']+=w*ok(b); K['B sure, A other number']+=w*(ok(b) and d); K['both sure']+=w*(ok(a) and ok(b)); K['both sure, other number']+=w*(ok(a) and ok(b) and d)
                if ok(a) and d: W[i,k]+=w
    T.update(K); print(FA.split('/')[-2],'with',FB.split('/')[-2],{k:round(v) for k,v in K.items()}); print('   A sure %.0f %% of it; other number with B on %.1f %% of A\'s sure length | both sure and different %.1f %%'%(100*K['A sure']/K['all'],100*K['A sure, B other number']/K['A sure'],100*K['both sure, other number']/max(1,K['both sure'])),'| where:',' '.join('%d%s:%.0f'%(i,'wa'[k],m) for (i,k),m in sorted(W.items(),key=lambda q:-q[1])[:10]))
