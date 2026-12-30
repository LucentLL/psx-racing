# strips2.py WAYS PLAN "STREET" [min m] : free pavement left and right of the car lanes, meter by meter (one-way pieces): plan's own edges against the lane lines of the dump. A strip as wide as a lane beside the lanes = the set stands on the wrong side, or a lane is missing.
import sys; WY,PL,ST=sys.argv[1:4]; MN=float(sys.argv[4]) if len(sys.argv)>4 else 1.5; sys.argv=['x']; import streetnum as S,isl,numpy as np,collections
from street import Lanes
c=S.city(); ids=[e['i'] for e in c.E if e['name']==ST and not e['link'] and e['oneway']]; I=set(ids); LN=collections.defaultdict(list); pl=Lanes(PL)
def lat(i,P):
    G=np.array(c.P[i]); d=G[1:]-G[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; o=[]
    for p in P:
        t=np.clip(((p-G[:-1])*d).sum(1)/l**2,0,1); q=G[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); o.append((cu[k]+t[k]*l[k],(d[k][0]*(p-q[k])[1]-d[k][1]*(p-q[k])[0])/l[k]))
    return np.array(o)
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in I: LN[k[0]].append(lat(k[0],np.array(P,float)))
tot=al=0; O=[]; MISS=[]
for i in ids:
    L=c.L[i]; al+=L; T=pl.get(i,L); ok=~np.isnan(T[:,1])&~np.isnan(T[:,2])
    if ok.sum()<2 or not LN[i]: MISS.append((i,round(L))); continue
    x=T[:,0]; T=T[:,1:3]
    st=[]
    for m in range(int(L)):
        s=m+.5; le=np.interp(s,x[ok],T[ok,0]); ri=np.interp(s,x[ok],T[ok,1]); y=[np.interp(s,q[:,0],q[:,1]) if q[0,0]<q[-1,0] else np.interp(s,q[::-1,0],q[::-1,1]) for q in LN[i] if q[:,0].min()-.6<=s<=q[:,0].max()+.6]
        if not y: st.append(None); continue
        y=sorted(y); w=np.median(np.diff(y)) if len(y)>1 else 3.4; a=abs(le)-(max(y)+w/2); b=abs(ri)-(-min(y)+w/2); tot+=1; st.append((a,b,len(y)))
    for side in(0,1):
        z=[q is not None and q[side]>MN for q in st]; k=0
        while k<len(z):
            if z[k]:
                j=k
                while j<len(z) and z[j]: j+=1
                if j-k>=8: v=[q[side] for q in st[k:j]]; O.append((j-k,i,'left' if side==0 else 'right',k,j,round(max(v),1),round(float(np.median(v)),1),st[k][2],[round(q[1-side],1) for q in st[k:j:max(1,(j-k)//3)]][:3]))
                k=j
            else: k+=1
print('%s: judged %.0f of %.0f m of the one-way pieces'%(ST,tot,al)); print('no measured edges in the plan (not judged): %d pieces, %d m'%(len(MISS),sum(m for _,m in MISS)),MISS[:12]); K=collections.Counter()
for o in O: K[o[2]]+=o[0]
print('free strip over %.1f m on at least 8 m: left %d m, right %d m'%(MN,K['left'],K['right']))
for o in sorted(O,reverse=True): print('%d m | piece %d %s %d-%d | largest %.1f, middle %.1f m | %d lanes | other side %s'%o)
