# noturn.py WAYS ISLANDPLAN OUT : ways of the traffic through a junction that run over a raised island (more than 0.4 m inside it, for 1 m and more): list them; turns barred on every lane go to OUT ; since 12-28 also 1 m and more across a narrow median
# a fourth name OLD.bytes: its turns are kept in OUT
# OUT = charlotte_noturn.bytes "NTRN" i32 version 1, i32 n, n times i32 node, from piece, to piece
import sys,struct,numpy as np,collections
b=open(sys.argv[2],'rb').read(); ver,nz,npc,ns=struct.unpack_from('<4i',b,4); assert b[:4]==b'IPLN' and ver==3; q=20+20*nz; I=[]
for _ in range(npc):
    i,tx,tz,k,src,fl,n=struct.unpack_from('<ihhBBBH',b,q); q+=13; v=[]
    for _ in range(n):
        f,x,y,kk=struct.unpack_from('<BffB',b,q); q+=10; q+=20 if f&2 else 12; v.append((x,y,f&1))
    if not fl and k!=3: I.append((i,np.array(v)))
print('pieces',npc,'raised',len(I))
def inside(P,V):
    x,y=P.T; a=V[:,:2]; c=np.roll(a,-1,0); o=np.zeros(len(P),bool)
    for (x0,y0),(x1,y1) in zip(a,c):
        g=(y0>y)!=(y1>y); 
        if y0!=y1: o^=g&(x<(x1-x0)*(y-y0)/(y1-y0)+x0)
    return o
def curbdist(P,L):   # distance to the islands' own edges
    d=np.full(len(P),1e9)
    for a,c in L:
        t=np.clip(((P-a)@(c-a))/max(1e-9,(c-a)@(c-a)),0,1); d=np.minimum(d,np.hypot(*(P-a-t[:,None]*(c-a)).T))
    return d
B=[(i,V,V[:,:2].min(0)-1,V[:,:2].max(0)+1) for i,V in I]; H=collections.defaultdict(list); W=collections.defaultdict(int)
for l in open(sys.argv[1]):
    w=l.split()
    if w[0]!='W': continue
    P=np.array([list(map(float,x.split(','))) for x in w[6:]]); P=np.concatenate([np.linspace(a,c,5)[:-1] for a,c in zip(P[:-1],P[1:])]+[P[-1:]]); key=tuple(map(int,w[1:4])); W[key]+=1; g=[z for z in B if (z[2]<P.max(0)).all() and (z[3]>P.min(0)).all()]
    if not g: continue
    m=np.zeros(len(P),bool); L=[]
    for i,V,_,_ in g: m|=inside(P,V); L+=[(V[k,:2],V[(k+1)%len(V),:2]) for k in range(len(V)) if V[k,2]]
    if not m.any(): continue
    d=np.where(m,curbdist(P,L),0) if L else np.where(m,9.,0); st=np.hypot(*np.diff(P,axis=0).T).mean(); deep=(d>.4).sum()*st
    h0,h1=P[4]-P[0],P[-1]-P[-5]; hc=P[-1]-P[0]; turn=max(abs(np.degrees(np.arctan2(h0[0]*h[1]-h0[1]*h[0],h0@h))) for h in (h1,hc))
    if turn<30:
        if deep>=1: print('straight on, not barred (a road under a bridge, or a line to look at):',key,P[int(d.argmax())].round(1).tolist())
        continue
    if deep>=1 or m.sum()*st>=1 and d.max()>.3: H[key].append((w[4]+'>'+w[5],round(float(deep),1),round(float(d.max()),2),P[int(d.argmax())].round(1).tolist()))
ban=[k for k in H if len(H[k])==W[k]]; old=[]
if len(sys.argv)>4: o=open(sys.argv[4],'rb').read(); old=[struct.unpack_from('<iii',o,12+12*k) for k in range((len(o)-12)//12)]
ban+=[k for k in old if k not in ban]
for k in H: print('BARRED' if k in ban else 'some lanes only (%d of %d)'%(len(H[k]),W[k]),'node',k[0],'from',k[1],'to',k[2],H[k][:3])
open(sys.argv[3],'wb').write(b'NTRN'+struct.pack('<ii',1,len(ban))+b''.join(struct.pack('<iii',*k) for k in sorted(ban))); print('ways',sum(W.values()),'turns',len(W),'over an island',len(H),'barred',len(ban))
