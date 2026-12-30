# joins7.py WAYS_OF_THE_NEIGHBOURS : where the lap's street ends and the next street goes on: the last profile lanes against the game's lanes on the neighbour, all in metres left of the base line carried on straight
import sys; W=sys.argv[1]
import lap7,numpy as np,isl,roadline as RL
O,c=lap7.roads(False); G=[(k,np.array(P,float)[:,:2]) for t,k,_,P in isl.ways(W) if t=='L']
own={i for r in O.values() for i,_ in r.ch}
def game(p,t,n,wid=16):
    w=[]
    for k,P in G:
        if k[0] in own or np.hypot(*(P-p).T).min()>30: continue
        u=(P-p)@t; v=(P-p)@n
        for j in np.flatnonzero((u[:-1]<=0)&(u[1:]>0)):
            y=v[j]+(v[j+1]-v[j])*(-u[j])/(u[j+1]-u[j]); d=(P[j+1]-P[j]); d/=np.hypot(*d)
            if abs(y)<wid and d@t>.8: w.append((round(float(y),2),'%d.%d'%(k[0],k[2])))
    return sorted(w,reverse=True)
for nm,r in O.items():
    for end in(0,1):
        g=2 if not end else len(r.g)-3; g2=g+(25 if not end else -25); p,p2=r.B.M[g],r.B.M[g2]; t=(p2-p)*(1 if not end else -1); t/=np.hypot(*t); n=np.array([-t[1],t[0]]); sg=-1 if not end else 1
        L=[('%+.1f%s'%((x[g]+y[g])/2,z.kind)) for z,x,y in r.band if np.isfinite(x[g])]
        print('%s %s: profile lanes %s edges %+.1f %+.1f'%(nm,'end' if end else 'begin',' '.join(L),r.EL[g],r.ER[g]))
        for d in(4,15,30,60,100,150): print('     %4d m on: '%d,' '.join('%+.1f(%s)'%w for w in game(p+t*d*sg,t,n)))
