# uc/offfade.py OUTLINEDIR piece:from:to ... : away from the lap today's game stays (12-30 20:00). The curb rows of a piece go out softly between the two metres (from = full weight, to = nothing); to > from or to < from. Beyond "to" the rows go.
import sys,struct; sys.path[:0]=['uc','.']; from olsplit import split
D=sys.argv[1]; f=D+'/charlotte_outlines.bytes'; b=open(f,'rb').read(); _,_,C=split(b); p=b.rfind(b'CURB')
for a in sys.argv[2:]:
    e,s0,s1=a.split(':'); e=int(e); s0=float(s0); s1=float(s1); sg=1 if s1>s0 else -1; N=[]
    for r in C.get(e,[]):
        t=(r[0]-s0)/(s1-s0); t=min(max(t,0),1); w=1-t*t*(3-2*t)
        if (r[0]-s1)*sg>.01: continue
        N.append((r[0],r[1],r[2],min(r[3],w),min(r[4],w)))
    if C.get(e): print('curb rows',e,len(C[e]),'->',len(N),'run out from %.0f to %.0f m'%(s0,s1)); C[e]=N
o=b[:p]+b'CURB'+struct.pack('<i',len(C))
for e in sorted(C):
    o+=struct.pack('<2i',e,len(C[e]))+b''.join(struct.pack('<5f',*r) for r in C[e])
open(f,'wb').write(o); _,_,Q=split(o); assert len(Q)==len(C)
