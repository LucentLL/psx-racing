# easeside.py PLAN CITY OUT PIECES.txt [LIST.tsv] : RULE (12-31): right-turn slips and roads that join or leave a newly laid street and are not laid themselves: their lane set runs over to the new street's lanes at the mouth, over |step| x mph (squared/60 below 45) x 1.25, at least 20 m, at most the whole piece. Only the place of the lane set changes (record: S, pavement edges with it), the paint stays the rules' own. Steps under 0.5 ft stay
import sys,subprocess,struct,collections,numpy as np; A=sys.argv[1:]; sys.path[:0]=['.']
sys.argv=['jointstep.py',A[0],A[1],A[4] if len(A)>4 else 'tmp/easeside_before.tsv',A[3]]; import io,contextlib; g={'__name__':'js'}
with contextlib.redirect_stdout(io.StringIO()): exec(compile(open('jointstep.py').read(),'jointstep.py','exec'),g)
c,l,S,at,lanes,St=(g[k] for k in('c','l','S','at','lanes','St')); ease=lambda t:(lambda t:t*t*(3-2*t))(np.clip(t,0,1)); n=0; far=[]; DO=collections.defaultdict(dict)
for nd in sorted({x for i in S for x in(c.E[i]['a'],c.E[i]['b'])}):
    for j in at[nd]:
        if j in S or j in g['D'] and g['D'][j] or len(c.P[j])<2 or l.r[j][0] not in g['SETS'] : continue
        for out in(True,False):   # j leaves the node | j arrives at it
            y=lanes(j,nd,out)
            if not y or not y[3]: continue
            best=None
            for i in at[nd]:
                if i not in S: continue
                x=lanes(i,nd,not out)
                if not x or not x[3] or x[1]@y[1]<.93: continue
                X=[x[0]+x[2]*v for v in x[3]]; Y=[y[0]+y[2]*v for v in y[3]]; sm,bg,f=(Y,X,1) if len(Y)<=len(X) else (X,Y,-1)
                st=min(([float((bg[k+q]-a)@y[2]) for q,a in enumerate(sm)] for k in range(len(bg)-len(sm)+1)),key=lambda v:max(map(abs,v))); d=f*float(np.mean(st))
                if best is None or abs(d)<abs(best[0]): best=(d,i)
            if best is None or abs(best[0])<.15 or abs(best[0])>2.2: 
                if best is not None and abs(best[0])>2.2: far.append((j,round(best[0]/.3048,1)))
                continue
            atA=c.E[j]['a']==nd; fwd=atA==out; d=best[0]*(1 if fwd else -1); DO[j][0 if atA else 1]=(d,best[1],out)
for j,q in DO.items():
    L=float(St.cum(np.array(c.P[j],float)[:,:2])[-1]); K=np.array(l.get(j,L)); s=np.unique(np.r_[np.arange(0,L,5.),L]); add=np.zeros(len(s))
    for en,(d,i,out) in q.items():
        mph=35. if not c.E[j]['link'] else 30.; D=min(L*(.5 if len(q)>1 else 1.),max(20.,abs(d)/.3048*mph**2/60*1.25*.3048)); add+=d*ease(1-(s if en==0 else L-s)/D)
    f=lambda col,sg: None if not np.isfinite(K[:,col]).any() else np.c_[s,np.interp(s,K[np.isfinite(K[:,col]),0],K[np.isfinite(K[:,col]),col])+sg*add]
    l.put(j,L,S=np.c_[s,np.interp(s,K[:,0],np.nan_to_num(K[:,3]))+add],left=f(1,1),right=f(2,-1),step=5.); n+=1; print('moved',j,c.E[j]['name'] or '-','link' if c.E[j]['link'] else 'street',{('begin' if e==0 else 'end'):round(v[0]/.3048,1) for e,v in q.items()},'ft, %.0f m long'%L)
l.write(A[2]); print(n,'pieces moved at their mouth; more than 7 ft off, left alone:',far)
