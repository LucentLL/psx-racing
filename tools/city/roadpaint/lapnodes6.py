# lapnodes6.py : GROUND's street file uc_set6 with two more nodes moved for version 4: ramp 2285 leaves Harris at the painted gore's tip, bay 11647 of University City Boulevard ends at its opening. Same number and order of pieces and nodes.
import sys,os,json; sys.argv=['x']; import lap7,numpy as np,roadline as RL,street as St
F='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set6/charlotte_city.bytes'; OUT=lap7.CITY; os.makedirs(os.path.dirname(OUT),exist_ok=True)
O,c0=lap7.roads(False); c=St.City(F); n0=len(c.E); GAP=8.; NOSE=18.; log=[]; OLD={}
for i,h,t in((2285,'Harris back',344.),(11647,'University east',None)):
    r=O[h]; k=lap7.cuts(r,c0,c); ids=[q[0] for q in k]; nd=[c.ab[ids[0]][0]]+[c.ab[q][1] for q in ids]; s=[k[0][1]]+[q[2] for q in k]; s1=list(s); n=c.ab[i][0]; m=j=nd.index(n)
    if t is None: z=[x for x in r.slots if x.kind=='L' and abs(x.c1-lap7.stat(r,c.N[c.ab[i][1]]))<45]; t=min(lap7.stat(r,c.N[c.ab[i][1]])-11,z[0].c1+2)
    while m+1<len(nd)-1 and s[m+1]<t+GAP*(m+1-j) and all(c.E[q]['name']==c.E[ids[0]]['name'] for q in range(len(c.E)) if nd[m+1] in c.ab[q]): m+=1
    t=min(t,s[m+1]-GAP*(m+1-j)); s[j]=t
    for u in range(j+1,m+1): s[u]=max(s[u],t+GAP*(u-j)); log.append((h,'node',nd[u],'pushed along to',round(s[u],1)))
    log.append((h,'piece',i,'node',n,'from',round(s1[j],1),'to',round(t,1))); K=RL.cum(np.array(r.Q0 if hasattr(r,'Q0') else r.Q)); Q=np.array(r.Q0 if hasattr(r,'Q0') else r.Q)
    for u in range(len(nd)):
        if abs(s[u]-s1[u])>1e-6: c.node(nd[u],RL.at(Q,K,np.array([s[u]]))[0])
    OLD[i]=np.array(c.P[i],float)[:,:2]
    for q,a,b,a0,b0 in zip(ids,s,s[1:],s1,s1[1:]):
        if abs(a-a0)<1e-6 and abs(b-b0)<1e-6: continue
        w=(K>a+.3)&(K<b-.3); c.line(q,np.r_[RL.at(Q,K,np.array([a])),Q[w],RL.at(Q,K,np.array([b]))])
    A=np.array(c.N[n]); B=np.array(c.N[c.ab[i][1]]); jj=int(np.hypot(*(r.B.M-A).T).argmin()); tA=r.B.T[jj]; old=OLD[i]; L=St.cum(old)[-1]; T1=np.array(St.tan(old,L-.8))
    if i==2285: u=np.arange(0,L+.01,1.5); P0=np.r_[St.at(old,u),[old[-1]]]; q=np.array([lap7.stat(r,p) for p in P0]); far=np.hypot(*(P0-A).T); k0=next(m for m in range(len(P0)) if q[m]>s[j]+NOSE-2 or far[m]>40); X=St.spl(np.r_[[A],[A+7*tA],P0[k0:]],tA,T1)
    else: d=np.hypot(*(B-A)); u=np.linspace(0,1,max(8,int(d/1.5)))[:,None]; w=.45*d; X=(1-u)**3*A+3*u*(1-u)**2*(A+w*tA)+3*u*u*(1-u)*(B-w*T1)+u**3*B
    c.line(i,X); log.append((h,'piece',i,'length',round(float(L),1),'->',round(float(St.cum(np.array(c.P[i]))[-1]),1),'node now at',[round(float(v),1) for v in A]))
c.write(OUT); print(*log,sep='\n'); z=St.City(OUT); o=St.City(F); assert len(z.E)==n0
print('pieces changed',[i for i in range(n0) if z.ab[i]!=o.ab[i] or len(z.P[i])!=len(o.P[i]) or not np.allclose(np.array(z.P[i])[:,:2],np.array(o.P[i])[:,:2],atol=1e-3)])
