# uc/countryhole.py DATA PROFILE.tsv : stretches of the lap's streets that the program takes for a country road (no curb) only because no sidewalk lies within 60 m on either side; prints each with its length and what is beside it
import sys; D,PR=sys.argv[1:3]; sys.argv=['x',D]; exec(open('uc/walksay.py').read().split("if __name__")[0]); E=k.E; ND={}
for i,e in enumerate(E): ND.setdefault(e[0],[]).append(i); ND.setdefault(e[1],[]).append(i)
def walks(i): o,n,s0,A,B,wa,wb=W[i]; return [s0+j*STEP(i) for j in range(n) if w[o+10+2*j]>0 or w[o+11+2*j]>0],(A,B)
def STEP(i): return 10.
def near(i,s,r): return any(abs(x-s)<=r for x in walks(i)[0])
def link(i): return E[i][4] if isinstance(E[i][4],bool) else False
def country(i,s,R=60.):
    A,B=walks(i)[1]
    if A<0 or B<0 or near(i,s,R): return False
    L=k.L(i)
    for end in(0,1):
        left=R-(s if end==0 else L-s)
        if left<=0: continue
        for q in ND[E[i][end]]:
            if q==i: continue
            a,b=walks(q)[1]
            if a<0 and b<0: return False
            if near(q,0. if E[q][0]==E[i][end] else k.L(q),left): return False
    return True
seen=[]
for l in open(PR).read().splitlines()[1:]:
    p=int(l.split('\t')[2]); 
    if p not in seen: seen.append(p)
print(len(seen),'pieces'); print(k.E[4059][:8])
for p in seen:
    L=k.L(p); S=np.arange(0,L,2.); c=np.array([country(p,s) for s in S]); j=0
    while j<len(S):
        if c[j]:
            m=j
            while m+1<len(S) and c[m+1]: m+=1
            Q=np.asarray(k.P[p],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(Q[:,:2],axis=0).T))]; at=lambda s:(round(float(np.interp(s,d,Q[:,0]))),round(float(np.interp(s,d,Q[:,1]))))
            print(p,'%.0f..%.0f of %.0f m'%(S[j],S[m],L),at(S[j]),at(S[m]),'cls',k.E[p][2:6]); j=m
        j+=1
