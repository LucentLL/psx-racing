# uc/notchrows.py SET DATA PROFILE NOTCHES.txt [MAX] : where the asphalt's outer edge jumps at a plain joint of two streets although the plan's edge runs through (an added lane pushes the road out over the last 40 ft), the plan's own edge is written as curb rows with full weight over the last 16 m
# of both streets, fading out by 24 m. NOTCHES = output of uc/pushed.py. SET\charlotte_outlines.bytes is changed in place.
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F; from olsplit import split; import offtrns
SETD,D,PRO,NF=sys.argv[1:5]; MAX=float(sys.argv[5]) if len(sys.argv)>5 else 1.2; k=F.Kit(D); fn=SETD+'/charlotte_outlines.bytes'; b=open(fn,'rb').read(); _,_,C=split(b); p=b.rfind(b'CURB'); f=D+'/'+F.R+'charlotte_laneplan_read.bytes'; rule={r[0] for r in offtrns.rd(f)[0] if r[3]==16}
def knots(e):
    q=bytes(k.lane['laneplan_read'][0][e]); fl=q[2]; o=3+(5 if fl&8 else 0)+(2 if fl&32 else 0); n,s0=struct.unpack_from('<Hf',q,o); R=np.frombuffer(q,'<i2',3*(n+2),o+6).reshape(-1,3)*.01; L=F.cum(k.P[e])[-1]; st=5. if e in rule else 10.
    return np.r_[0,s0+st*np.arange(n),L],R[:,0],R[:,1],L
N=0
for l in open(NF):
    q=l.split()
    if len(q)<6 or not q[2].isdigit(): continue
    d,pl,a,c=float(q[0]),float(q[1]),int(q[2]),int(q[3])
    if d>MAX or pl>.12: print('left alone:',l.strip()); continue
    nd=(set(k.E[a][:2])&set(k.E[c][:2])).pop(); near=[]
    for e in(a,c):
        z=k.E[e][0]==nd; L=F.cum(k.P[e])[-1]; R=[r for r in C.get(e,[]) if (r[0] if z else L-r[0])<2]; near.append((R[0] if z else R[-1]) if R else None)
    if all(near) and k.E[a][0]!=nd!=k.E[c][1] or all(near) and k.E[a][1]!=nd!=k.E[c][0]:
        x,y=near
        if min(x[4],y[4])>.9 and abs(x[2]-y[2])<.12 and (min(x[3],y[3])<.1 or abs(x[1]-y[1])<.12): print('left alone, the curb is read on both sides:',l.strip()); continue
    N+=1
    for e in(a,c):
        S,Lf,Rt,L=knots(e); assert np.all(np.diff(S)>0),(e,S); at=(lambda s:s) if k.E[e][0]==nd else (lambda s:L-s); have={round(r[0],2):r for r in C.get(e,[])}; W=lambda s:float(np.clip((24-(s if k.E[e][0]==nd else L-s))/8,0,1)); new=dict(have)
        for t in np.r_[0.02,np.arange(2,24.1,2)]:
            s=at(t)
            if not 0<=s<=L or any(abs(s-h)<1.2 for h in have): continue
            new[round(s,2)]=(round(s,2),0,0,0,0)
        O=[]
        for s,r in sorted(new.items()):
            w=W(s); x,y=float(np.interp(s,S,Lf)),float(np.interp(s,S,Rt)); O.append((r[0],r[1]+(x-r[1])*w if r[3]>.5 else x,r[2]+(y-r[2])*w if r[4]>.5 else y,max(r[3],w),max(r[4],w)) if w>0 or s in have else (r[0],x,y,0.,0.))
        C[e]=O
print(N,'joints,',len(C),'streets with curb rows'); o=b[:p]+b'CURB'+struct.pack('<i',len(C))
for e in sorted(C): o+=struct.pack('<2i',e,len(C[e]))+b''.join(struct.pack('<5f',*map(float,r)) for r in C[e])
open(fn,'wb').write(o); assert len(split(o)[2])==len(C)
