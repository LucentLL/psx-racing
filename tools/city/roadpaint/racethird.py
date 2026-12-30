# racethird.py N ANSWERS_A ANSWERS_B : folder N, second reader had only part (racesecond.py). In the random third of the strips the first reader was sure of: the share of the length where the second reads another number. Over 5 % = two full readers again.
import sys,csv,collections; N,FA,FB=sys.argv[1:4]; sys.argv=['x']; import streetnum as S
c=S.city(); R=list(csv.DictReader(open('tmp/race_second_%s.tsv'%N,encoding='utf-8'),delimiter='\t')); ids=list(dict.fromkeys(int(r['piece']) for r in R)); A=S.second(c,ids,[FA])[0]; B=S.second(c,ids,[FB])[0]
for why in ('third','not sure'):
    K=collections.Counter(); W=[]
    for r in R:
        if r['why']!=why: continue
        i=int(r['piece']); a,b=float(r['from']),float(r['to']); w=1.; run={}
        for m in range(int(a),max(int(a)+1,int(round(b)))):
            if m>=len(A[i]): break
            for k in (0,1)[:1 if c.E[i]['oneway'] else 2]:
                x,y=A[i][m],B[i][m]; K['all']+=1
                if y[0] is None: K['second gave nothing']+=1; continue
                if x[0] is None: K['first gave nothing']+=1; continue
                if 'X' in (x[0],y[0]):
                    K['crossing for both' if x[0]==y[0] else 'crossing for one only']+=1; continue
                u,v=x[k],y[k]; ok=lambda z:z[2] in('y','wa'[k])
                if u is None and v is None: K['no lanes this way']+=1; continue
                d=(u is None)!=(v is None) or sum(u)!=sum(v); K['compared']+=1
                K['other number']+=d; K['compared, first sure']+=ok(x); K['first sure, other number']+=ok(x) and d; K['read by two']+=ok(x) and ok(y) and not d
                if d and ok(x): run.setdefault(k,[]).append((m,u,v,y[2]))
        for k,q in run.items(): W.append('%d%s %d-%d %s|%s %s'%(i,'wa'[k],q[0][0],q[-1][0],q[0][1],q[0][2],q[0][3]))
    print('folder',N,'|',why,'|',dict(K)); n=K['compared, first sure']
    if n: print('   of the length the first is sure of the second reads another number on %.1f %%'%(100*K['first sure, other number']/n))
    print('   ',' ; '.join(W[:30]))
