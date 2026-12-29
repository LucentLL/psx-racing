# hold4.py OUT FROM pieces.. : pieces of a lane file back to the record and TRNS rows of lp40_k (414463a2); everything else byte for byte
import sys; OUT,FR=sys.argv[1:3]; H=set(map(int,sys.argv[3:])); sys.argv=['x']
from street import *
import hashlib
a=Lanes(FR); o=Lanes('lp40_k.bytes')
for i in H: a.r[i]=o.r[i]
R,rest=rules(a); Q,_=rules(o); R=[r for r in R if r[0] not in H]+[r for r in Q if r[0] in H]
a.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest
a.write(OUT); b=Lanes(OUT); h=Lanes(FR); key=lambda L,I:sorted(r for r in rules(L)[0] if r[0] in I); other=set(range(len(b.r)))-H
assert key(b,H)==key(o,H) and key(b,other)==key(h,other) and all(b.r[i]==(o if i in H else h).r[i] for i in range(len(b.r)))
print('back',len(H),'new sets left',sum(b.r[i]!=o.r[i] for i in range(len(b.r))),'md5',hashlib.md5(open(OUT,'rb').read()).hexdigest())
