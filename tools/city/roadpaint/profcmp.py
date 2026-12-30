# profcmp.py WAYS : do the game's car lanes stand where the profile puts them? every 5 m, lane by lane: the distance to the nearest profile lane middle that is open there, lanes missing, lanes too many
import sys,json,collections; W=sys.argv[1]
import lap7,numpy as np,isl,roadline as RL
O,c=lap7.roads(False); po={i:nm for nm,r in O.items() for i,_ in r.ch}; LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(W):
    if t=='L' and k[0] in po: LN[po[k[0]]].append((k,np.array(P,float)[:,:2]))
for nm,r in O.items():
    S=collections.defaultdict(list)
    for k,P in LN[nm]:
        cu=RL.cum(P)
        if cu[-1]<.5: continue
        for p in RL.at(P,cu,np.arange(0,cu[-1],2.5)):
            j=int(np.hypot(*(r.B.M-p).T).argmin())
            if 1<j<len(r.g)-2: S[j//5].append((float((p-r.B.M[j])@r.B.N[j]),k,j))
    D=[];miss=[];many=[];bad=[]
    for q in range(1,len(r.g)//5):
        j=q*5
        if r.iJ[max(0,j-3):j+4].any(): continue
        want=[float((a[j]+b[j])/2) for z,a,b in r.band if z.o1<=j<=z.c0 and np.isfinite(a[j])]; got=S.get(q,[]); 
        for w in want:
            d=min([abs(y-w) for y,k,_ in got] or [9])
            if d>1.8: miss.append(j)
        for y,k,jj in got:
            al=[float((a[jj]+b[jj])/2) for z,a,b in r.band if np.isfinite(a[jj])]; d=min([y-w for w in al] or [9],key=abs); D.append(d)
            if abs(d)>.6: bad.append((jj,k,round(d,1)))
    D=np.array(D); f=lambda v:' '.join('%d-%d'%(a[0],a[-1]) for a in __import__('functools').reduce(lambda o,x:(o[-1].append(x) or o) if o and x-o[-1][-1]<=10 else o+[[x]],sorted(set(v)),[]))
    print('%-16s lane middles against the profile: %d places, median %.2f m, 90%% %.2f, over 0.6 m %d; no game lane where the profile has one: %s'%(nm,len(D),np.median(abs(D)),np.percentile(abs(D),90),(abs(D)>.6).sum(),f(miss) or 'nowhere'))
    g=collections.defaultdict(list); [g[k].append((j,d)) for j,k,d in bad]
    for k,v in sorted(g.items(),key=lambda x:min(y[0] for y in x[1])): print('     piece %d lane %d: %d-%d m, off %+.1f .. %+.1f'%(k[0],k[2],min(x[0] for x in v),max(x[0] for x in v),min(x[1] for x in v),max(x[1] for x in v)))
