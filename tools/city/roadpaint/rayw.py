# rayw.py PIECE.. : the county survey's curb to curb beside a piece's own line, every 8 m: left / right of the piece's direction (rays145.npz); u,v of a frame with FR=ZONE
import sys,os; A=list(map(int,sys.argv[1:])); sys.argv=['x']; sys.path.insert(0,'.'); from street import *; import paintzones as Z
c=City('D:/Claude Code/scratch_1224/batch1/root12/Assets/PSXRacing/Resources/charlotte_city.bytes'); d=np.load('C:/Users/mcgee/PSXWork/lanes145/rays145.npz'); FR=os.environ.get('FR')
print({k:d[k].shape for k in d.files} if not A else '',end='')
for i in A:
    m=(d['piece'][d['k']]==i)&(d['lo']<=.5)&(d['hi']>=-.5); s=d['s'][d['k']][m].astype(float); lo=d['lo'][m].astype(float); hi=d['hi'][m].astype(float); o=np.argsort(s); s,lo,hi=s[o],lo[o],hi[o]; Q=c.P[i]; L=cum(Q)[-1]; out=[]
    for t in np.arange(4,L,8):
        k=abs(s-t)<4
        if not k.any(): continue
        a=float(np.median(lo[k])); b=float(np.median(hi[k])); p=at(Q,[t])[0]; q=at(Q,[min(L,t+.5)])[0]-at(Q,[max(0,t-.5)])[0]; q/=np.hypot(*q); n=np.array([-q[1],q[0]])
        if FR: O,e,f=Z.frame(FR); g=lambda w:((p+n*w-O)@e,(p+n*w-O)@f); out.append('%.0f:%.1f/%.1f'%(g((a+b)/2)[0],*sorted((g(a)[1],g(b)[1]))))
        else: out.append('%.0f:%.1f/%.1f'%(t,a,b))
    print(i,c.E[i].get('name'),' '.join(out))
