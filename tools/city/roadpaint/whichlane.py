# whichlane.py WAYS "STREET" OUT : inside every piece, each direction: where a lane begins or ends before the end of the piece, is it the lane that turns (reading: left | through | right, in order from the left)? A straight lane that ends while a turn lane beside it runs on = FAULT (5649 on ew4: the curb lane ended 18 m before the joint, the left-turn lane ran on).
import sys,csv,collections,dumpin; W,ST,OUT=sys.argv[1:4]; W=dumpin.ways(W); sys.argv=['x']; src=open('linecheck.py').read(); import streetnum as S,isl,numpy as np
c=S.city(); ids=[e['i'] for e in c.E if e['name']==ST and not e['link']]; I=set(ids); exec(src[src.index('def lat('):src.index('def lines(')]); D=dump(W); A=S.mine(c,ids); K=collections.Counter(); o=[]
for i in ids:
    for ab in (True,False)[:1 if c.E[i]['oneway'] else 2]:
        q=D.get((i,ab),[]); L=c.L[i]; K['all']+=1
        if not q: K['no lanes']+=1; continue
        cut=[p for p in q if p[0,0]>3 or p[-1,0]<L-3]
        if not cut: K['every lane runs through']+=1; continue
        n=[(sum(p[0,0]<=s<=p[-1,0] for p in q),-abs(s-L/2),s) for s in range(1,max(2,int(L)))]; m=max(n)[0]; at=[s for k,_,s in n if k==m]; hit=None
        for s in at:   # a place where the cars have as many lanes as the reading
            z=A[i][min(s,len(A[i])-1)]; z=z[0] if ab else z[1]
            if isinstance(z,tuple) and sum(z)==m: hit=(s,z); break
        if m<len(q) or not hit: K['not judged']+=1; o.append(('not judged',i,'ab' if ab else 'ba',m,len(q),'','',*[round(v) for v in c.P[i][len(c.P[i])//2]])); continue
        s,z=hit; q=sorted(q,key=lambda p:-np.interp(s,p[:,0],p[:,1]) if ab else np.interp(s,p[:,0],p[:,1])); kind='l'*z[0]+'t'*z[1]+'r'*z[2]; K['judged']+=1; st='ok'   # from the left in the direction of travel (+ = left of a>b)
        for end in (0,1):
            on=[(p[0,0]<=3) if end==0 else (p[-1,0]>=L-3) for p in q]; off=[k for k,g in zip(kind,on) if not g]; runs=[k for k,g in zip(kind,on) if g]
            if 't' in off and ('l' in runs or 'r' in runs): st='FAULT: a straight lane %s %s m from the %s end, a turn lane runs on (%s, runs on %s)'%('ends' if (end==1)==ab else 'begins',' '.join('%.0f'%(p[0,0] if end==0 else L-p[-1,0]) for p,g in zip(q,on) if not g),'ab'[end],kind,'-'.join(k if g else '.' for k,g in zip(kind,on)))
        K['fault']+=st!='ok'; o.append((st,i,'ab' if ab else 'ba',m,len(q),S.T3(z),s,*[round(v) for v in c.P[i][len(c.P[i])//2]]))
print('%s: %d pieces, each direction | %s'%(ST,K['all'],', '.join('%s %d'%(k,v) for k,v in K.items() if k!='all')))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('state','piece','direction','lanes at most','lanes','reading there','at m','x','z')]+sorted(o,key=str)); [print(*q,sep=' | ') for q in sorted(o,key=str) if q[0]!='ok']
