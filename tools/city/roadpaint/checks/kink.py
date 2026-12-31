# kink.py PLAN CITY piece x z half : all rows with a place (34, 36, 38) of a piece near a point: station, y, world, and how far each point lies beside the straight line between its two neighbors (cm)
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); i=int(A[2]); x,z,h=map(float,A[3:6]); P=np.array(c.P[i],float)[:,:2]; L=float(St.cum(P)[-1]); print('piece',i,c.E[i]['name'],'L %.1f'%L,'line points near:',[(round(float(s),1),tuple(np.round(p,2))) for s,p in zip(St.cum(P),P) if np.hypot(*(p-(x,z)))<h+15])
D=collections.defaultdict(list); [D[q[3],q[1],q[2]].append((q[4],q[5])) for q in R if q[0]==i and q[3] in(34,36,38)]
for k in sorted(D):
    v=sorted(D[k]); W=[]
    for s,y in v: p=St.at(P,[min(max(s,0),L)])[0]; t=np.array(St.tan(P,min(max(s,.05),L-.05))); W.append(p+np.array([-t[1],t[0]])*y)
    o=[]
    for q,(s,y) in enumerate(v):
        if np.hypot(*(W[q]-(x,z)))>h: continue
        b=''
        if 0<q<len(v)-1: d=W[q+1]-W[q-1]; n=np.hypot(*d); b=' %+.0f'%(100*((W[q]-W[q-1])[0]*d[1]-(W[q]-W[q-1])[1]*d[0])/n) if n>0 else ''
        o.append('%.1f:%.2f(%.1f,%.1f)%s'%(s,y,*W[q],b))
    if o: print(k,' '.join(o))
