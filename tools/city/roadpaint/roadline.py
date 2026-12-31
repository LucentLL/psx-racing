# roadline.py : the streets of the city as chains of pieces, and the smooth line of a chain. chains(ids=None) -> lists of (piece, forward); each piece lies in ONE chain.
# A piece goes on into the piece of the same name and kind (one-way | two-way, ramp | street) that leaves straightest (under 40 degrees), when both choose each other.
import numpy as np, collections
from scipy.sparse import diags,identity,csc_matrix
from scipy.sparse.linalg import spsolve
from scipy.linalg import solveh_banded
def cum(P): P=np.asarray(P); d=P[1:]-P[:-1]; o=np.empty(len(P)); o[0]=0; np.cumsum(np.hypot(d[:,0],d[:,1]),out=o[1:]); return o
def at(P,s,q): return np.c_[np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])]
def smooth(R,h,wl,w=None,D0=3):   # smoothest line near points R (every h metres): bends slower than wl metres stay, faster ones go. Third differences are fined: a steady curve costs nothing. w = weights
    n=len(R)
    if n<8: return R.copy()
    lam=(wl/(2*np.pi*h))**6; m=n-3; B=np.zeros((4,n)); d=(-1.,3.,-3.,1.)   # the matrix has seven diagonals: solved as such, about ten times faster than the general solver (12-31)
    for i in range(4):
        for j in range(i,4): B[3-(j-i),j:j+m]+=lam*d[i]*d[j]   # upper form: B[3-(q-p),q] = A[p,q]
    ww=np.ones(n) if w is None else np.asarray(w,float); B[3]+=ww; return solveh_banded(B,(ww*R.T).T,check_finite=False)
def head(P,end,fwd,d=15.):   # heading (unit) of a piece where it starts (end=0) or ends (end=1) when driven fwd
    Q=P if fwd else P[::-1]; s=cum(Q); L=s[-1]; d=min(d,L); a,b=((0,d) if end==0 else (L-d,L)); v=at(Q,s,np.array([a,b])); v=v[1]-v[0]; n=np.hypot(*v); return v/n if n>1e-6 else np.array([1.,0])
def chains(c,ids=None,names=True):
    E=c.E; I=range(len(E)) if ids is None else ids; P={i:np.array(c.P[i],float)[:,:2] for i in I if len(c.P[i])>1}; at_n=collections.defaultdict(list)
    for i in P:
        e=E[i]; at_n[e['a']].append((i,0)); at_n[e['b']].append((i,1))   # which end of the piece lies at the node
    best={}
    for i in P:
        e=E[i]
        for end in(0,1):   # leaving the piece over this end
            n=e['b'] if end else e['a']; h=head(P[i],1,end==1) if end else head(P[i],1,False); o=[]
            for j,en in at_n[n]:
                f=E[j]
                if j==i or f['oneway']!=e['oneway'] or f['link']!=e['link'] or (f['name'] or '')!=(e['name'] or '') or f['roundabout']!=e['roundabout']: continue
                if e['oneway'] and en==end: continue      # both end or both begin here
                k=head(P[j],0,en==0); o.append((float(h@k),j,en))
            if o:
                z=max(o)
                if z[0]>np.cos(np.radians(40)): best[i,end]=(z[1],z[2])
    nx={k:v for k,v in best.items() if best.get(v)==k}; done=set(); out=[]
    for i in P:
        if i in done: continue
        cur,end,seen=i,0,{i}                                 # walk back to the beginning
        while (cur,end) in nx:
            j,en=nx[cur,end]
            if j in seen: break
            seen.add(j); cur,end=j,1-en
        ch=[]; end=1-end                                      # drive on from there: leave over the other end
        while cur not in done:
            done.add(cur); ch.append((cur,end==1))
            if (cur,end) not in nx: break
            j,en=nx[cur,end]; cur,end=j,1-en
        if E[ch[0][0]]['oneway'] and not ch[0][1]: ch=[(i,not f) for i,f in ch[::-1]]
        out.append(ch)
    return out,P
def line(P,ch):   # the chain's map line: points, station of each piece's start
    Q=[];S0=[];s=0.
    for i,f in ch:
        q=P[i] if f else P[i][::-1]; S0.append(s); s+=cum(q)[-1]; Q.append(q if not Q else q[1:])
    return np.concatenate(Q),np.array(S0+[s])
class Smooth:   # a chain's smooth line with lateral measure
    def __init__(self,Q,wl,h=2.):
        s=cum(Q); k=np.r_[True,np.diff(s)>1e-6]; Q=Q[k]; s=s[k]; self.g=np.linspace(0,s[-1],max(3,int(s[-1]/h)+1)); self.R=at(Q,s,self.g); hh=self.g[1]
        self.M=smooth(self.R,hh,wl); T=np.gradient(self.M,axis=0); T/=np.maximum(np.hypot(*T.T),1e-9)[:,None]; self.T=T; self.N=np.c_[-T[:,1],T[:,0]]
    def off(self,p,s):   # points p at about station s -> lateral place (+ left)
        o=[]
        for q,t in zip(p,s):
            k=int(np.clip(np.searchsorted(self.g,t),0,len(self.g)-1)); a,b=max(0,k-15),min(len(self.g),k+16); j=a+np.hypot(*(self.M[a:b]-q).T).argmin(); o.append((q-self.M[j])@self.N[j])
        return np.array(o)
