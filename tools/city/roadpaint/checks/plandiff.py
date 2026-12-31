import sys,collections; sys.path[:0]=['.']; import street as St
a=St.Lanes(sys.argv[1]); b=St.Lanes(sys.argv[2]); Ra,_=St.rules(a); Rb,_=St.rules(b); D=lambda R:(lambda d:[d[q[0]].append(tuple(q[1:3])+(q[3],round(q[4],2),round(q[5],2))) for q in R] and d)(collections.defaultdict(list)); A,B=D(Ra),D(Rb)
ch=[i for i in range(min(len(a.r),len(b.r))) if a.r[i]!=b.r[i]]; rw=[i for i in set(A)|set(B) if sorted(A[i])!=sorted(B[i])]; print('records that differ',len(ch),ch[:90]); print('rows that differ',len(rw),sorted(rw)[:120])
