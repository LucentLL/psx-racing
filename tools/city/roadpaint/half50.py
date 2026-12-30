import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# half50.py IN CITY CURBTRACE OUT : the north half of South Tryon between Kingston and West Boulevard (12863), drawn as its own one-way street 10-20 ft beside the other half: its right edge = the traced north curb, its left edge 7.1 m from it, on the yellow line (the road is one paved width)
import sys,struct; IN,CT,CB,OUT=sys.argv[1:5]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(IN); c=City(CT); b=open(CB,'rb').read(); n,=struct.unpack_from('<i',b,8); q=12; T={}
for _ in range(n):
    i,sd,m=struct.unpack_from('<iBH',b,q); q+=7; v=np.frombuffer(b,'<f4',2*m,q).reshape(-1,2); q+=8*m; T.setdefault((i,sd),[]).append(v)
C=[]
for i in (15298,12867):
    Q=c.P[i]
    for v in T.get((i,0),[]):
        s=np.arange(v[0,0],v[-1,0]+.01,1.); o=np.interp(s,v[:,0],v[:,1]); p=at(Q,s); t=np.array([tan(Q,x) for x in s]); C.append(p+np.c_[-t[:,1],t[:,0]]*o[:,None])
C=np.concatenate(C); print(len(C),'curb points',C[0].round(1),C[-1].round(1)); Q=c.P[12863]; L=cum(Q)[-1]; s=np.r_[0,np.arange(2.5,L-2,5.),L]; r=[]
for x in s:
    p=at(Q,[x])[0]; t=tan(Q,x); d=C-p; a=d@t; o=-(d@np.array([-t[1],t[0]])); k=np.abs(a)<1.5; r.append(float(np.median(o[k])) if k.any() else np.nan)
r=np.array(r); k=np.isfinite(r); print(np.round(r,1)); r=np.interp(s,s[k],r[k])
f=l.r[12863]; p=l.hdr(12863); l.r[12863]=f[:2]+bytes([f[2]|1])+f[3:p]+struct.pack('<Hf',len(s)-2,2.5)+b''.join(struct.pack('<hhh',int(round(100*max(.3,7.1-x))),int(round(100*x)),0) for x in r); 
if not any(q[0]==12863 and q[3]==16 for q in rules(l)[0]): rule_add(l,[12863])
l.write(OUT)
