# proflane.py WAYS ROAD FROM TO [STEP] : per station the profile's lane middles (metres left of the base line) and the game's lanes (piece.lane from the right : place)
import sys,collections; W,nm,a,b=sys.argv[1:5]; st=int(sys.argv[5]) if len(sys.argv)>5 else 5
import lap7,numpy as np,isl,roadline as RL
O,c=lap7.roads(False); r=O[nm]; ids={i for i,_ in r.ch}; G=[]
A=r.B.M[int(max(0,float(a)-30)):int(float(b)+30)]
for t,k,_,P in isl.ways(W):
    P=np.array(P,float)[:,:2]
    if t=='L' and np.hypot(*(P[:,None]-A[None,::5]).transpose(2,0,1)).min()<25: G.append((k,P))
for g in range(int(float(a)),int(float(b))+1,st):
    p,t,n=r.B.M[g],r.B.T[g],r.B.N[g]; w=[]
    for k,P in G:
        u=(P-p)@t; v=(P-p)@n; q=np.flatnonzero((u[:-1]<=0)&(u[1:]>0)|(u[:-1]>0)&(u[1:]<=0))
        for j in q:
            y=v[j]+(v[j+1]-v[j])*(-u[j])/(u[j+1]-u[j])
            if abs(y)<22: w.append((y,'%s%d%s.%d'%('' if k[0] in ids else '*',k[0],'' if k[1]>0 else '-',k[2])))
    print(g,'J' if r.iJ[g] else ' ','profile',' '.join('%+.1f%s'%((x[g]+y[g])/2,z.kind if z.w(r.g[g:g+1])[0]>.99 else '~') for z,x,y in r.band if np.isfinite(x[g])),'| edges %+.1f %+.1f'%(r.EL[g],r.ER[g]),'| game',' '.join('%+.1f(%s)'%x for x in sorted(w,reverse=True)))
