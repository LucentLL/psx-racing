# lapnodes.py OUTDIR : the bays of the University City lap become lanes of their half: the node where a bay's own piece leaves the half goes along the half to the opening; the piece stays as the short way across the median.
#   same number and order of pieces and nodes; 9611 leaves at node 3336 instead of 10942 (a ramp's node lies between). Writes OUTDIR/.../charlotte_city.bytes, tmp/lapcuts.json {road: [[piece, from, to]..]} and tmp/lapnodes.tsv
import sys,os,json,struct,shutil; out=sys.argv[1]
import lap7,numpy as np,roadline as RL
O,c0=lap7.roads(False); F='D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/charlotte_city.bytes'
import street as St
c=St.City(F); D=out+'/Assets/PSXRacing/Resources'; os.makedirs(D,exist_ok=True)
BAY=[(2292,'Harris out'),(3177,'Harris out'),(9611,'Harris out'),(3176,'Harris back'),(13974,'University west'),(13683,'University west'),(13684,'University east')]; REAT={9611:3336}; GAP=8.; cut={}; log=[]; EXIT=[(148,'Harris out'),(9614,'Harris back'),(13224,'University west'),(13223,'Tryon south')]; XR={i for i,_ in EXIT}; NOSE=18.   # a right-turn roadway or ramp leaves as a lane of the road: its node lies NOSE metres before the place where it stands clear
def stat(r,p): j=int(np.hypot(*(r.B.M-p).T).argmin()); return float(r.g[j]+(p-r.B.M[j])@r.B.T[j])
for nm,r in O.items():
    s=list(map(float,r.s0)); nd=[c.E[r.ch[0][0]]['a']]+[c.E[i]['b'] for i,_ in r.ch]; assert all(f for _,f in r.ch); want={}
    for i,h in BAY+EXIT:
        if h!=nm: continue
        e=c.E[i]; n=REAT.get(i,e['a']); o=s[nd.index(n)]
        if i in XR: z=[x for x in r.slots if x.kind=='R' and -10<x.c1-o<90]; t=min(z,key=lambda x:abs(x.c1-o)).c1-NOSE
        else: q=stat(r,c.N[e['b']]); z=[x for x in r.slots if x.kind=='L' and abs(x.c1-q)<30]; t=min(q-11,z[0].c1+2) if z else q-11
        if i not in REAT and abs(t-o)>4: want[n]=t
    for n,t in sorted(want.items(),key=lambda x:-x[1]):   # from the far end backward: every piece keeps GAP metres; plain nodes in between are pushed along
        k=nd.index(n); o=s[k]; m=k
        while m+1<len(nd)-1 and len([e for e in range(1)]) and s[m+1]<t+GAP*(m+1-k) and all(c.E[q]['name']==c.E[r.ch[0][0]]['name'] for q in range(len(c.E)) if nd[m+1] in(c.E[q]['a'],c.E[q]['b'])): m+=1
        lim=s[m+1]; t=min(t,lim-GAP*(m+1-k)); s[k]=t
        for u in range(k+1,m+1): log.append((nm,nd[u],s[u],max(s[u],t+GAP*(u-k)),'plain node pushed along')); s[u]=max(s[u],t+GAP*(u-k))
        log.append((nm,n,o,t,'bay '+str([i for i,h in BAY if c.E[i]['a']==n])))
    cut[nm]=[(i,a,b) for (i,_),a,b in zip(r.ch,s,s[1:])]; assert min(np.diff(s))>=min(GAP-.01,min(np.diff(r.s0))),(nm,min(np.diff(s)))
    if s==list(map(float,r.s0)): continue
    Q=np.array(getattr(r,'Q0',r.Q)); K=RL.cum(Q)
    for k in range(len(nd)):
        if abs(s[k]-r.s0[k])>1e-6: c.node(nd[k],RL.at(Q,K,np.array([s[k]]))[0])
    for (i,_),a,b,a0,b0 in zip(r.ch,s,s[1:],r.s0,r.s0[1:]):
        if abs(a-a0)<1e-6 and abs(b-b0)<1e-6: continue
        m=(K>a+.3)&(K<b-.3); c.line(i,np.r_[RL.at(Q,K,np.array([a])),Q[m],RL.at(Q,K,np.array([b]))])
ed=bytearray(c.S[b'EDGE'])
for i,n in REAT.items(): struct.pack_into('<i',ed,4+35*i,n); c.ab[i]=(n,c.ab[i][1]); c.E[i]['a']=n
c.S[b'EDGE']=bytes(ed)
for i,h in BAY+EXIT:   # the way across: off the half in its direction, onto the other side as before (square to it)
    r=O[h]; A=c.N[c.ab[i][0]]; old=np.array(c.OLD[i]); L=St.cum(old)[-1]; j=int(np.hypot(*(r.B.M-A).T).argmin()); tA=r.B.T[j]
    if i in XR:
        u=np.arange(0,L+.01,1.5); P0=np.r_[St.at(old,u),[old[-1]]]; sA=stat(r,A); q=np.array([stat(r,p) for p in P0]); far=np.hypot(*(P0-A).T); k0=next((m for m in range(len(P0)) if q[m]>sA+NOSE-2 or far[m]>40),len(P0)-1); P0=P0[k0:]; Q=np.r_[[A],P0]; T1=St.tan(old,L-.8)
    else: Q=np.array([A,c.N[c.ab[i][1]]]); T1=St.tan(old,L-.8)
    B=c.N[c.ab[i][1]]
    if len(Q)==2: d=np.hypot(*(B-A)); u=np.linspace(0,1,max(8,int(d/1.5)))[:,None]; k=.45*d; Q=(1-u)**3*A+3*u*(1-u)**2*(A+k*tA)+3*u*u*(1-u)*(B-k*np.array(T1))+u**3*B
    else: Q=St.spl(np.r_[[A],[A+7*tA],P0],tA,T1)
    c.line(i,Q); log.append((h,c.ab[i][0],round(L,1),round(float(St.cum(Q)[-1]),1),'length of the bay\'s own piece %d'%i))
c.write(D+'/charlotte_city.bytes'); json.dump(cut,open('tmp/lapcuts.json','w'))
with open('tmp/lapnodes.tsv','w') as f:
    print('road\tnode\tbefore\tafter\twhat\tx\tz',file=f)
    for q in log: print(*(q[:2]+tuple(round(x,1) for x in q[2:4])+q[4:]+tuple(round(float(v),1) for v in c.N[q[1]])),sep='\t',file=f)
print(open('tmp/lapnodes.tsv').read())
z=St.City(D+'/charlotte_city.bytes'); assert len(z.E)==len(c0.E) and len(z.N)==len(c0.N); ch=[i for i in range(len(z.E)) if z.ab[i]!=c0.ab[i] or len(z.P[i])!=len(c0.P[i]) or not np.allclose(z.P[i],np.array(c0.P[i])[:,:2],atol=1e-3)]; print(len(ch),'pieces changed',ch)
