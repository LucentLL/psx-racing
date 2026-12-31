# racepath.py CHECKPOINTS.json CITY [OUT.tsv] : the way of a race through the street file: pieces in driving order (piece, forward?, route metre from, to). Between two checkpoints the shortest way
import sys,json,heapq,collections,numpy as np; sys.path[:0]=['.']; import street as St
def path(js,city):
    c=St.City(city); J=json.load(open(js)); C=J['chains'][0]['cps']; L=[float(St.cum(np.array(p,float)[:,:2])[-1]) if len(p)>1 else 0. for p in c.P]; at=collections.defaultdict(list)
    for e in c.E: at[e['a']].append((e['i'],True)); (at[e['b']].append((e['i'],False)) if not e['oneway'] else None)
    def near(q):   # the checkpoint's place on a piece: by coordinates, the numbers of the file may be older
        best=None
        for i,p in enumerate(c.P):
            if len(p)<2: continue
            P=np.array(p,float)[:,:2]
            if (P.max(0)<np.array([q['x'],q['z']])-20).any() or (P.min(0)>np.array([q['x'],q['z']])+20).any(): continue
            K=St.cum(P); s=np.arange(0,K[-1],.5); d=np.hypot(*(St.at(P,s)-(q['x'],q['z'])).T); j=int(d.argmin()); t=np.array(St.tan(P,min(max(s[j],.05),K[-1]-.05))); h=float(t@(q['hx'],q['hz']))
            if d[j]>12 or abs(h)<.8 or c.E[i]['oneway'] and h<0: continue
            if best is None or d[j]<best[0]: best=(d[j],i,h>0,float(s[j]))
        return best[1:]
    W=[]
    for a,b in zip(C,C[1:]):
        i,f,s=near(a); j,g,t=near(b)
        if i==j and f==g and (t>s)==f: W.append((i,f,s if f else L[i]-s,t if f else L[i]-t)); continue
        n0=c.E[i]['b' if f else 'a']; goal=c.E[j]['a' if g else 'b']; D={n0:0.}; B={}; H=[(0.,n0)]
        while H:
            d,n=heapq.heappop(H)
            if n==goal: break
            if d>D[n]: continue
            for k,fw in at[n]:
                m=c.E[k]['b' if fw else 'a']; w=d+L[k]*(1. if c.E[k]['cls'] in(2,3,4) else 1.15)
                if w<D.get(m,1e18): D[m]=w; B[m]=(n,k,fw); heapq.heappush(H,(w,m))
        R=[]; n=goal
        while n!=n0: n,k,fw=B[n]; R.append((k,fw,0.,L[k]))
        W+=[(i,f,s if f else L[i]-s,L[i])]+R[::-1]+[(j,g,0.,t if g else L[j]-t)]
    M=[]
    for i,f,a,b in W:
        if M and M[-1][0]==i and M[-1][1]==f: M[-1][3]=b
        else: M.append([i,f,a,b])
    o=[]; r=float(C[0]['routeM'])
    for i,f,a,b in M: o.append((i,f,a,b,r,r+b-a)); r+=b-a
    return c,L,o,C
if __name__=='__main__':
    c,L,o,C=path(sys.argv[1],sys.argv[2]); print('finish by the file',C[-1]['routeM'],'by my way %.0f'%o[-1][5],'pieces',len(o))
    if len(sys.argv)>3:
        with open(sys.argv[3],'w') as f: print('piece\tforward\tfrom_m\tto_m\troute_from\troute_to\tname',file=f); [print(i,int(fw),round(a,1),round(b,1),round(r0,1),round(r1,1),c.E[i]['name'],sep='\t',file=f) for i,fw,a,b,r0,r1 in o]
    E=o[-1][5]
    for back in(630,460+0,1127):
        for i,fw,a,b,r0,r1 in o:
            if r0<=E-back<r1: s=a+E-back-r0; s=s if fw else L[i]-s; print(back,'m before the finish: piece',i,c.E[i]['name'],'at %.0f of %.0f m'%(s,L[i]),'fwd' if fw else 'back',[round(float(v)) for v in St.at(np.array(c.P[i],float)[:,:2],[s])[0]])
    print([(q['routeM'],round(q['x']),round(q['z'])) for q in C])
