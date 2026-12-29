# softrock.py <in> <out> [most m2] [station half width]: small places in the lawn that stand steeper than soil lies (the builder lays rock there) are eased, where nothing hard holds them up
import sys,json,numpy as np
from collections import defaultdict
import soup
d=json.load(open(sys.argv[1])); most=float(sys.argv[3]) if len(sys.argv)>3 else 40.
G=soup.read('ground_b12.txt'); GR=soup.Top(np.concatenate([v[soup.up(v)] for k,v in G.items() if k[0].startswith('GroundN')]))
key={};Y=[];hold=[];X=[];own=[];T=[];TK=[]
def vid(x,y,z,h):
    k=(round(x,2),round(z,2))
    if k not in key: key[k]=len(Y); Y.append([y]); hold.append(h); X.append(k); own.append([])
    else: i=key[k]; Y[i].append(y); hold[i]=hold[i] or h
    return key[k]
for pi,p in enumerate(d['parts']):
    v=np.array(p['v'],float).reshape(-1,3); land=p['m'] in('verge','floor'); w=np.array(p['w']) if p['w'] else np.zeros(len(v))
    if p['m'] in('white','yellow','ramp'): continue
    ids=[vid(*v[i],not land or w[i]>0) for i in range(len(v))]
    if land:
        for i,q in enumerate(ids): own[q].append((pi,i))
        t=np.array(p['t']).reshape(-1,3); T.append(np.array(ids)[t]); TK+=[p['m']]*len(t)
T=np.concatenate(T); y=np.array([np.mean(q) for q in Y]); hold=np.array(hold)|np.array([max(q)-min(q)>.004 for q in Y]); X=np.array(X); P0=y.copy()
def ny(y): V=np.column_stack([X[:,0],y,X[:,1]])[T]; n=np.cross(V[:,1]-V[:,0],V[:,2]-V[:,0]); L=np.linalg.norm(n,axis=1)+1e-12; return np.abs(n[:,1])/L,L/2
nb=defaultdict(set)
for a,b,c in T: nb[a]|={b,c}; nb[b]|={a,c}; nb[c]|={a,b}
s,ar=ny(y); st=np.nonzero((s<.68)&(ar>1e-4)&(np.array(TK)=='verge'))[0]; vt=defaultdict(list)
for i in st:
    for a in T[i]: vt[a].append(i)
seen=set(); done=0; left=0
for i in st:
    if i in seen: continue
    q=[i]; C=[]; seen.add(i)
    while q:
        c=q.pop(); C.append(c)
        for a in T[c]:
            for b in vt[a]:
                if b not in seen: seen.add(b); q.append(b)
    if ar[C].sum()>most or ar[C].sum()<1.: left+=1; continue
    R=set(T[C].ravel()); 
    for _ in range(3): R|={b for a in R for b in nb[a]}
    R=[a for a in R if not hold[a]]
    if not R: left+=1; continue
    old=y[R].copy()
    N_=[np.array(sorted(nb[a])) for a in R]
    for _ in range(300): y[R]=np.array([y[q].mean() for q in N_])
    if np.abs(y[R]-old).max()>1.0: y[R]=old; left+=1; continue
    if ny(y)[0][C].min()<=s[C].min()+.02 and (ny(y)[0][C]<.66).sum()>=(s[C]<.66).sum(): y[R]=old; left+=1; continue
    done+=1; m=X[R][np.abs(y[R]-old).argmax()]; print('eased %.1f m2 at %.0f %.0f, most %.2f m'%(ar[C].sum(),*X[T[C].ravel()].mean(0),np.abs(y[R]-old).max()))
mv=np.nonzero(np.abs(y-P0)>5e-4)[0]
for a in mv:
    for pi,i in own[a]: d['parts'][pi]['v'][3*i+1]=round(float(y[a]),3)
s2,ar=ny(y); L=np.array(TK)=='verge'; print(f'{done} places eased, {left} stay (held by a curb, a walk or an old road); lawn steeper than soil lies: {ar[(s<.66)&L&(s>.05)].sum():.0f} -> {ar[(s2<.66)&L&(s2>.05)].sum():.0f} m2; {len(mv)} corners moved, most {np.abs(y-P0).max():.2f} m')
json.dump(d,open(sys.argv[2],'w',newline=''),separators=(',',':'))
