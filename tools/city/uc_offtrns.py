# uc/offtrns.py LANEPLAN_READ TILELIST DATA : the records behind the lanes (TRNS: turn lanes, open ends, strips, yellow lines ...; KSTP, KCRB): which streets away from the lap differ from today's game
import sys,struct,collections,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
def rd(f):
    t=bytes(F.PE.lane_records(open(f,'rb').read())[1]); p=0; o=[]; ks={}; kc={}
    if t[:4]==b'TRNS':
        n,=struct.unpack_from('<i',t,4); o=[struct.unpack_from('<iBBBff',t,8+15*i) for i in range(n)]; p=8+15*n
    if t[p:p+4]==b'KSTP':
        n,=struct.unpack_from('<i',t,p+4); ks=dict(struct.unpack_from('<if',t,p+8+8*i) for i in range(n)); p+=8+8*n
    if t[p:p+4]==b'KCRB':
        n,=struct.unpack_from('<i',t,p+4); p+=8
        for _ in range(n):
            a,b,at,m=struct.unpack_from('<iifi',t,p); q=p; p+=16
            for _ in range(m): e,c=struct.unpack_from('<iH',t,p); p+=6+2*c
            kc[a,b]=t[q:p]
    assert p==len(t),(p,len(t)); return o,ks,kc
if __name__=='__main__':
    k=F.Kit(sys.argv[3]); tl={tuple(map(int,l.split(','))) for l in open(sys.argv[2]) if l.strip()}
    def on(e):
        P=k.P[e]; return bool({(int(x//256),int(z//256)) for a,b in zip(P,P[1:]) for x,z in (a+(b-a)*i/8 for i in range(9))}&tl)
    a,ka,ca=rd('C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'); b,kb,cb=rd(sys.argv[1]); A,B=collections.defaultdict(list),collections.defaultdict(list)
    for r in a: A[r[0]].append(r[1:])
    for r in b: B[r[0]].append(r[1:])
    print('records',len(a),'->',len(b),'| KSTP',len(ka),'->',len(kb),'| KCRB',len(ca),'->',len(cb)); D=[e for e in set(A)|set(B) if sorted(A[e])!=sorted(B[e])]; O=[e for e in D if not on(e)]
    print('streets that differ',len(D),'off the lap\'s tiles',len(O)); c=collections.Counter(); d=collections.Counter()
    for e in O: c.update(r[2] for r in B[e] if r not in A[e]); d.update(r[2] for r in A[e] if r not in B[e])
    print('off the lap: new by kind',dict(c)); print('off the lap: gone by kind',dict(d)); print(sorted(O)[:40])
    x=[q for q in set(ca)|set(cb) if ca.get(q)!=cb.get(q)]; y=[q for q in x if not on(q[1])]; print('KCRB differ',len(x),'off',len(y)); print('KSTP differ',len([q for q in set(ka)|set(kb) if ka.get(q)!=kb.get(q)]))
    n=0; g=[]
    for e in O:
        u=[r for r in A[e] if r not in B[e]]; v=[r for r in B[e] if r not in A[e]]; w=max([max(abs(p[3]-q[3]),abs(p[4]-q[4])) for p,q in zip(sorted(u),sorted(v))] or [0]) if len(u)==len(v) and all(p[:3]==q[:3] for p,q in zip(sorted(u),sorted(v))) else 99
        g.append((round(w,3),e,sorted(u)[:2],sorted(v)[:2]))
    g.sort(key=lambda r:-r[0]); print('largest difference on a street off the lap (m):'); [print(*r) for r in g[:14]]; print('over 5 cm:',sum(r[0]>.05 for r in g))
