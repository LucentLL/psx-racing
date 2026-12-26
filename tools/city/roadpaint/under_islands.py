# under_islands.py islandplan traces... : traced paint that lies under an island of the plan (hidden in the game), per place and kind (samples every half meter)
import sys,struct,os,numpy as np,collections
import plan_bytes as B, paintplan as pp, paintzones as Z
b=open(sys.argv[1],'rb').read(); o=8; nz,npc,ns=struct.unpack_from('<3i',b,o); o+=12+nz*20; P=[]
for i in range(npc):
    idd,tx,tz,kd,src,fl,m=struct.unpack_from('<ihhBBBH',b,o); o+=13; V=[]
    for k in range(m):
        fg=b[o]; V.append(struct.unpack_from('<ff',b,o+1)); o+=10; o+=20 if fg&2 else 12
    V=np.array(V); P.append((idd,V,V.min(0),V.max(0)))
NEAR=[Z.frame(os.path.basename(f)[:-4])[0] for f in sys.argv[2:]]
P=[p for p in P if min(abs(p[2]-c).max() for c in NEAR)<160]
def inpoly(q,V):
    x,y=V[:,0],V[:,1]; X,Y=np.roll(x,-1),np.roll(y,-1); c=((y>q[1])!=(Y>q[1])); 
    with np.errstate(all='ignore'): t=(X-x)*(q[1]-y)/(Y-y)+x
    return (c&(q[0]<t)).sum()%2==1
for fn in sys.argv[2:]:
    z=os.path.basename(fn)[:-4]; h=collections.defaultdict(lambda:[0,0,None,None]); O,d,n=Z.frame(z)
    for li,it in enumerate(pp.load(fn)):
        if it.get('hidden'): continue
        for c,q,at,dr,hh,v0 in B.items(it):
            q=np.asarray(q); m=q.mean(0); L=abs((q-m)@np.asarray(dr)).max()*2; k=max(2,int(L/.5)); 
            for s in (np.arange(k)+.5)/k-.5:
                p=m+np.asarray(dr)*L*s; e=h[(li,it['kind'])]; e[0]+=1
                for idd,V,lo,hi in P:
                    if (p>=lo).all() and (p<=hi).all() and inpoly(p,V): e[1]+=1; u=((p-O)@d,(p-O)@n); e[2]=u if e[2] is None else e[2]; e[3]=u; break
    for (li,k),(a,u,x,y) in h.items():
        if u: print(z,'shape group',li,k,'under an island %d of %d samples'%(u,a),'from u %.1f v %.2f to u %.1f v %.2f'%(x+y))
