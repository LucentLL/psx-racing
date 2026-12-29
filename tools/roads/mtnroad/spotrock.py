# spotrock.py <in> <out> x z r [x z r ...]: the lawn round a point made one even slope between what stands fixed round it (least bending), and what it did to the steepness there
import sys,json,numpy as np
import soup
G=soup.read('ground_b12.txt'); GR=soup.Top(np.concatenate([v[soup.up(v)] for k,v in G.items() if k[0].startswith('GroundN')]))
from collections import defaultdict
from scipy.sparse import lil_matrix,csr_matrix
from scipy.sparse.linalg import spsolve
d=json.load(open(sys.argv[1])); key={};Y=[];hold=[];X=[];own=[];T=[]
for pi,p in enumerate(d['parts']):
    if p['m'] in('white','yellow','ramp'): continue
    v=np.array(p['v'],float).reshape(-1,3); land=p['m'] in('verge','floor'); w=np.array(p['w']) if p['w'] else np.zeros(len(v)); ids=[]
    if land: gy,_=GR.at(v[:,[0,2]]); m=(w>0)&(gy>-1e8); v[m,1]+=(gy[m]-.07-v[m,1])*w[m]
    for i in range(len(v)):
        k=(round(v[i,0],2),round(v[i,2],2))
        if k not in key: key[k]=len(Y); Y.append([]); hold.append(False); X.append(k); own.append([])
        j=key[k]; Y[j].append(v[i,1]); hold[j]|=(not land) or w[i]>=.999; ids.append(j)
        if land: own[j].append((pi,i))
    if land: T.append(np.array(ids)[np.array(p['t']).reshape(-1,3)])
T=np.concatenate(T); X=np.array(X); hold=np.array(hold)|np.array([max(q)-min(q)>.004 for q in Y]); y=np.array([np.mean(q) for q in Y]); y0=y.copy()
def steep(y,c,r): V=np.column_stack([X[:,0],y,X[:,1]])[T]; n=np.cross(V[:,1]-V[:,0],V[:,2]-V[:,0]); L=np.linalg.norm(n,axis=1)+1e-12; m=(np.hypot(*(V.mean(1)[:,[0,2]]-c).T)<r+3); q=np.abs(n[:,1])/L; return (L/2)[m&(q<.66)&(q>.05)].sum(),q[m&(q>.05)].min()
nb=defaultdict(set)
for a,b,c in T: nb[a]|={b,c}; nb[b]|={a,c}; nb[c]|={a,b}
a=[float(q) for q in sys.argv[3:]]
for c0,c1,r in zip(a[::3],a[1::3],a[2::3]):
    c=np.array([c0,c1]); R=[i for i in nb if not hold[i] and np.hypot(*(X[i]-c))<r]; at={i:k for k,i in enumerate(R)}; A=lil_matrix((len(R),len(R))); b=np.zeros(len(R))
    for k,i in enumerate(R):
        q=list(nb[i]); w=1/np.maximum(np.hypot(*(X[q]-X[i]).T),.05); w/=w.sum(); A[k,k]=1
        for j,wj in zip(q,w):
            if j in at: A[k,at[j]]-=wj
            else: b[k]+=wj*y[j]
    s=steep(y,c,r); y[R]=spsolve(csr_matrix(A),b); g=GR.at(X[R])[0]; print('  over the old ground: least %.2f m, most %.2f m'%((y[R]-g)[g>-1e8].min(),(y[R]-g)[g>-1e8].max())); print('%.0f %.0f: %d corners, steep %.1f m2 (least ny %.2f) -> %.1f m2 (%.2f), moved most %.2f m'%(c0,c1,len(R),*s,*steep(y,c,r),np.abs(y[R]-y0[R]).max()))
for i in np.nonzero(np.abs(y-y0)>5e-4)[0]:
    for pi,k in own[i]: d['parts'][pi]['v'][3*k+1]=round(float(y[i]),3); d['parts'][pi]['w'][k]=0
json.dump(d,open(sys.argv[2],'w',newline=''),separators=(',',':'))
