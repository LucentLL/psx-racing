# carryh.py OLDCITY NEWCITY OUT pieces : streets whose line moved a little keep the old roads' heights: every station takes the height of the nearest old street line of its neighbourhood; street ends meet at one height
import sys,struct; from street import *
A=sys.argv[1:]; ids=[int(x) for x in A[3].split(',')]
def raw(path):
    b=open(path,'rb').read(); n=struct.unpack_from('<Iii',b,0)[2]; S=[struct.unpack_from('<4sii',b,12+12*i) for i in range(n)]; p=next(o for t,o,l in S if t==b'RPRF'); c,=struct.unpack_from('<I',b,p); p+=4; R={}
    for _ in range(c):
        e,k,y=struct.unpack_from('<IHh',b,p); p+=8; Y=[y]
        for i in range(k-1):
            d,=struct.unpack_from('<b',b,p); p+=1
            if d==-128: d,=struct.unpack_from('<h',b,p); p+=2
            y+=d; Y.append(y)
        r=b[p]; p+=1; M=np.zeros(k,bool)
        for _ in range(r): u,v=struct.unpack_from('<HH',b,p); p+=4; M[u:v+1]=True
        R[e]=(np.array(Y)/100,M)
    return R
def enc(e,Y,M):
    q=np.round(np.asarray(Y)*100).astype(int); o=struct.pack('<IHh',e,len(q),q[0])
    for d in np.diff(q): o+=struct.pack('<b',d) if -127<=d<=127 else struct.pack('<bh',-128,d)
    runs=[]; i=0
    while i<len(M):
        if M[i]:
            j=i
            while j+1<len(M) and M[j+1]: j+=1
            runs.append((i,j)); i=j
        i+=1
    return o+struct.pack('<B',len(runs))+b''.join(struct.pack('<HH',*r) for r in runs)
o,n=City(A[0]),City(A[1]); R=raw(A[0]); at_node={}
for i,(a,b) in enumerate(o.ab): at_node.setdefault(a,[]).append(i); at_node.setdefault(b,[]).append(i)
near_=lambda i:{k for m in o.ab[i] for k in at_node[m]}
pool=set(ids)|{k for i in ids for k in near_(i)}; pool={k for k in pool if k in R}
S=[]
for k in pool:
    P=o.P[k]; L=cum(P)[-1]; s=np.arange(0,L+.01,1.); Y,M=R[k]; h=np.interp(s,np.linspace(0,L,len(Y)),Y); S.append(np.c_[at(P,s),h,np.full(len(s),k)])
S=np.concatenate(S)
def H(p,own=None):
    d=np.hypot(S[:,0]-p[0],S[:,1]-p[1]); 
    if own is not None: d=d+1.0*(~np.isin(S[:,3],list(own)))
    j=np.argsort(d)[:4]; w=1/(d[j]+.3)**2; return float((S[j,2]*w).sum()/w.sum()),float(d[j[0]])
NH={}; out=[]
for i in ids:
    for m in n.ab[i]:
        old=[(R[k][0][0] if o.ab[k][0]==m else R[k][0][-1]) for k in at_node[m] if k in R]; NH[m]=float(np.mean(old)) if np.hypot(*(n.N[m]-o.N[m]))<.6 else H(n.N[m])[0]
for i in ids:
    if i not in R: print(i,'has no heights'); continue
    P=n.P[i]; L=cum(P)[-1]; Y0,M0=R[i]; L0=cum(o.P[i])[-1]; k=max(2,int(round(L/(L0/(len(Y0)-1))))+1); s=np.linspace(0,L,k); X=at(P,s); hd=[H(p,{i}) for p in X]; h=np.array([x[0] for x in hd]); 
    if k>5: h=gf(h,1.,mode='nearest')
    a,b=(NH[m] for m in n.ab[i]); w=np.clip(1-s/15,0,1); v=np.clip(1-(L-s)/15,0,1); h=h+(a-h[0])*w+(b-h[-1])*v; M=M0[np.clip(np.round(s/L*(len(M0)-1)).astype(int),0,len(M0)-1)]
    print(i,'stations %d > %d'%(len(Y0),k),'height %.2f..%.2f > %.2f..%.2f'%(Y0[0],Y0[-1],h[0],h[-1]),'steepest %.1f > %.1f %%'%(100*max(abs(np.diff(Y0)))/(L0/(len(Y0)-1)),100*max(abs(np.diff(h)))/(L/(k-1))),'farthest from an old line %.1f m'%max(x[1] for x in hd),'masked',int(M0.sum()),int(M.sum())); out.append((i,enc(i,h,M)))
b=n.S[b'RPRF']; q=4; rec={}; c,=struct.unpack_from('<I',b,0); order=[]
for _ in range(c):
    st=q; e,k,_y=struct.unpack_from('<IHh',b,q); q+=8
    for _ in range(k-1): d=b[q]; q+=1+2*(d==128)
    r=b[q]; q+=1+4*r; rec[e]=b[st:q]; order.append(e)
rec.update(dict(out)); n.S[b'RPRF']=struct.pack('<I',c)+b''.join(rec[e] for e in order); n.write(A[2])
