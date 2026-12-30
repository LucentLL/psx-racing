import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# curbs10.py KITROOT : the ten's rows (curbs6.txt on chains6.txt) into charlotte_curbtrace.bytes (all rows, like curbs6.py) and into LEFT and RIGHT of charlotte_laneplan_read.bytes: only pieces of the ten; the shift, the lane sets and the tail stay; knots every 5 m where rule 16 stands, else every 10 m
import sys,os,struct; ROOT=sys.argv[1]; R=ROOT+'/Assets/PSXRacing/Resources/'; os.environ['CHAIN_ROOT']=ROOT; sys.argv=['x']; sys.path[:0]=['D:/Claude Code/scratch_1224/lanes','D:/Claude Code/wt/lanes1224/tools/city']; os.chdir(ROOT+'/traces')
import numpy as np, chain6 as K, plan_extend as PE
ROWN={l.split()[0] for f in('curbs_ten.txt','curbs_ten2.txt','curbs_ten3.txt','curbs_ten4.txt','curbs_ten5.txt') for l in open('C:/Users/mcgee/PSXWork/batch1/from_medians/'+f,encoding='utf-8') if l.strip() and l[0]!='#'}
ROWN|={x+'5' for x in ('TB','TU','ET','SB')}; own=lambda n:n in ROWN or n[:2] in('ST','CS','CP')   # 12-28 23:30: every row of the twenty places, not only the new ones: 354 of 3,155 width knots stood up to 9 ft off the traced curb (LANES' parked cars, East 5th, North Tryon)
CH=K.chains(); T={}; mine=set()
for name,side,C in K.curbs():
    assert (np.diff(C[:,0])>0).all(),(name,side); o,_=K.chain(CH[name][1])
    for i,f,a,b,_ in o:
        x0,x1=max(a,C[0,0]),min(b,C[-1,0])
        if x1-x0<1: continue
        if x0-a<2.5: x0=a
        if b-x1<2.5: x1=b
        x=np.r_[x0,C[(C[:,0]>x0+.05)&(C[:,0]<x1-.05),0],x1]; y=np.interp(x,C[:,0],C[:,1]); sd=side
        if f: x=x-a
        else: x=(b-x)[::-1]; y=y[::-1]; sd='L' if side=='R' else 'R'
        T.setdefault((i,sd),[]).append((x,y))
        if own(name): mine.add((i,sd))
B=struct.pack('<4sii',b'CTRC',1,sum(len(v) for v in T.values()))
for (i,sd),v in sorted(T.items()):
    v.sort(key=lambda q:q[0][0])
    for x,y in v: B+=struct.pack('<iBH',i,0 if sd=='L' else 1,len(x))+b''.join(struct.pack('<ff',a,b) for a,b in zip(x,y))
open(R+'charlotte_curbtrace.bytes','wb').write(B)
f=R+'charlotte_laneplan_read.bytes'; raw=open(f,'rb').read(); a,t=PE.lane_records(raw); assert len(a)==len(K.E)
R16=set(); p=t.find(b'TRNS'); n,=struct.unpack_from('<i',t,p+4); q=p+8
for k in range(n):
    e,tr,sd,kd,a0,a1=struct.unpack_from('<iBBBff',t,q); q+=15
    if kd==16: R16.add(e)
D=[]; none=[]; big=[]; skip=[]
for i in sorted({k[0] for k in mine}):
    L=K.E[i]['length']; r=bytearray(a[i]); fl=r[2]; p=3+(5 if fl&8 else 0)+(2 if fl&32 else 0)
    if not fl&1: none.append(i); continue
    st=5. if i in R16 else 10.; n,s0=struct.unpack_from('<Hf',r,p); at=[0.]+[s0+st*k for k in range(n)]+[L]; assert at[-2]<=L+.01 and L-at[-2]<=st+.01,(i,n,s0,L,st)
    for k,s in enumerate(at):
        v=list(struct.unpack_from('<hhh',r,p+6+6*k))
        for c,sd in enumerate('LR'):
            if (i,sd) not in mine: continue
            for x,y in T[(i,sd)]:
                if x[0]-.6<=s<=x[-1]+.6:
                    w=int(round(100*np.interp(s,x,y))); d=(w-v[c])/100 if v[c]!=-32768 else 99.
                    if 8<abs(d)<90 or not 0<w<2500: skip.append((i,sd,round(s,1),round(d,1))); continue   # the far curb of the other roadway is no width of this one
                    D.append(d)
                    if abs(d)>.3: big.append((i,sd,round(s,1),round(d,2)))
                    v[c]=w
        struct.pack_into('<hhh',r,p+6+6*k,*v)
    a[i]=bytes(r)
out=struct.pack('<4sii',b'PLNP',3,len(a))+b''.join(a)+t; assert len(out)==len(raw); open(f,'wb').write(out); D=np.array(D)
print('rows on %d pieces (%d with rule 16), %d knots written; change against the package: %d over 1 ft, %d were empty; no knots at all: %s'%(len({k[0] for k in mine}),len({k[0] for k in mine}&R16),len(D),(abs(D[D<90])>.3).sum(),(D>90).sum(),none)); print(big[:40])

print('left alone (over 26 ft apart):',skip)
