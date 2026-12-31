import sys,collections; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
a=St.Lanes(A[0]); b=St.Lanes(A[1]); Ra,_=St.rules(a); Rb,_=St.rules(b); f=lambda R,i:collections.Counter(q[3] for q in R if q[0]==i)
for i in map(int,A[2].split(',')):
    k=lambda R,ks:sorted((q[3],q[1],q[2],round(q[4],1),round(q[5],2)) for q in R if q[0]==i and q[3] in ks)
    print(i,'record','same' if a.r[i]==b.r[i] else 'NEW %s -> %s'%(list(a.r[i][:8]),list(b.r[i][:8])),'| rows',dict(f(Ra,i)),'->',dict(f(Rb,i)),'| other kinds differ:',[(x) for x in k(Ra,(10,16,28,29,30,31,34,35,37,39)) if x not in k(Rb,(10,16,28,29,30,31,34,35,37,39))][:9],'=>',[(x) for x in k(Rb,(10,16,28,29,30,31,34,35,37,39)) if x not in k(Ra,(10,16,28,29,30,31,34,35,37,39))][:9])
