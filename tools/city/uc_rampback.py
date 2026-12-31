# uc/rampback.py FILL.bytes TODAY.bytes OUT.bytes TILELIST piece,piece.. : the filled ramp file, but the named ramps (they jumped or lost a line with it) and every ramp outside the lap's tiles keep today's rows
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; from chainsee import k
def rd(f):
    b=open(f,'rb').read(); p=12; R={}
    for _ in range(struct.unpack_from('<i',b,8)[0]): e,w,n=struct.unpack_from('<iBH',b,p); p+=7; R.setdefault(e,[]).append((w,b[p:p+8*n],n)); p+=8*n
    return R
F,B=rd(sys.argv[1]),rd(sys.argv[2]); back={int(q) for q in sys.argv[5].split(',')} if len(sys.argv)>5 else set(); T={tuple(map(int,l.split(','))) for l in open(sys.argv[4]) if ',' in l}; out={}; n=[0,0,0]
for e in set(F)|set(B):
    q=np.asarray(k.P[e],float); inn=all(tuple(t) in T for t in np.floor(q/256).astype(int))
    if inn and e not in back and e in F: out[e]=F[e]; n[0]+=F[e]!=B.get(e)
    elif e in B: out[e]=B[e]; n[1]+=inn
R=[(e,)+x for e in sorted(out) for x in out[e]]; b=struct.pack('<Iii',0x524D5057,1,len(R))
for e,w,v,c in R: b+=struct.pack('<iBH',e,w,c)+v
open(sys.argv[3],'wb').write(b); print(n[0],'ramps of the lap with filled edges;',len(back),'back to today;',len(R),'stretches in all')
