# turnend.py WAYS PLAN "STREET" OUT : does the RIGHT lane end? At every node of a street, each direction: the leftmost lane that goes straight on before the node must meet the leftmost straight lane behind it (left-turn lanes lie to its left and end or begin there), the same from the right.
# (12-29, found by MEDIANS on 5649 > 16674: the left-turn lane ran on as a through lane and the curb lane ended instead; joints2 and splitchk were green because lane met lane.) Judged where the cars have as many lanes on both sides as the reading.
import sys,collections; AV=sys.argv[:]; src=open('splitchk.py').read(); i0=src.index("K=collections.Counter(); o=[]; seen=set()"); sys.argv=AV; exec(src[:i0])
ALLN=[(n,E) for n,E in ND.items()]; K=collections.Counter(); o=[]
for n,E in ALLN:
    for i,x in E:
        if i not in I or c.E[i]['oneway'] and x==0: continue
        k=on(i,x,False)
        if not k: continue
        j,y=k; P,Q=ends(i,x,True),ends(j,y,False); K['all']+=1
        fa=(x==1); a,ga,ia,_=rd(i,x,True); b,gb,ib,_=rd(j,y,False)
        if not P or not Q or a is None or b is None or a=='X' or b=='X': K['not judged: no lanes or no reading']+=1; o.append(('not judged: no lanes or no reading',n,i,j,str(a),str(b),len(P),len(Q),'','',*[round(v) for v in c.N[n]])); continue
        gap,p,q=meet(P,Q)
        if len(p)!=sum(a) or len(q)!=sum(b): K['not judged: other number than read']+=1; o.append(('not judged: other number than read',n,i,j,S.T3(a),S.T3(b),len(p),len(q),'','',*[round(v) for v in c.N[n]])); continue
        if gap>25: K['not judged: gap']+=1; o.append(('not judged: gap',n,i,j,S.T3(a),S.T3(b),len(p),len(q),'','',*[round(v) for v in c.N[n]])); continue
        K['judged']+=1; L_=p[a[0]]-q[b[0]] if a[0]<len(p) and b[0]<len(q) else None; R_=p[len(p)-1-a[2]]-q[len(q)-1-b[2]] if a[1] and b[1] else None; bad=[]
        if a[1]and b[1]:
            l,r=abs(L_)<=1.8,abs(R_)<=1.8
            if a[1]==b[1] and not(l and r): bad='FAULT: the straight lanes do not meet each other'
            elif a[1]!=b[1] and not(l or r): bad='FAULT: neither the left nor the right straight lane goes on'
            elif a[1]!=b[1] and not l: bad='look: left straight lane does not go on (straight lanes %d > %d)'%(a[1],b[1])
        if bad: K[bad.split(':')[0]]+=1
        o.append((bad or 'ok',n,i,j,S.T3(a),S.T3(b),len(p),len(q),'' if L_ is None else '%+.1f'%L_,'' if R_ is None else '%+.1f'%R_,*[round(v) for v in c.N[n]]))
print('%s: %d places, judged %d | %s'%(ST,K['all'],K['judged'],', '.join('%s %d'%(k,v) for k,v in K.items() if k not in('all','judged'))))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('state','node','from','to','read before (left through right)','read behind','lanes before','behind','left straight lane: before less behind, m','right straight lane','x','z')]+sorted(o,key=str))
for q in sorted(o,key=str):
    if q[0]!='ok': print(*q,sep=' | ')
