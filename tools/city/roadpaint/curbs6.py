import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# curbs6.py ROOT : the traced curbs (curbs6.txt on chains6.txt) as charlotte_curbtrace.bytes (fine) and in the 10 m knots of the lane plan (charlotte_laneplan_read.bytes, for GROUND's corners and the tools)
import sys,os,struct; R=sys.argv[1]+'/Assets/PSXRacing/Resources/'; sys.argv=['x']
import numpy as np, chain6 as K, plan_extend as PE
CH=K.chains(); T={}
for name,side,C in K.curbs():
    assert (np.diff(C[:,0])>0).all(),(name,side,C[:,0]); o,_=K.chain(CH[name][1])
    for i,f,a,b,_ in o:
        x0,x1=max(a,C[0,0]),min(b,C[-1,0])
        if x1-x0<1: continue
        if x0-a<2.5: x0=a          # a row that ends just before the end of the piece runs on to it: an end that is not known makes the game fade the whole curb back (University City Boulevard 4056, 12-26 21:17)
        if b-x1<2.5: x1=b
        x=np.r_[x0,C[(C[:,0]>x0+.05)&(C[:,0]<x1-.05),0],x1]; y=np.interp(x,C[:,0],C[:,1]); sd=side
        if f: x=x-a
        else: x=(b-x)[::-1]; y=y[::-1]; sd='L' if side=='R' else 'R'
        T.setdefault((i,sd),[]).append((x,y))
B=struct.pack('<4sii',b'CTRC',1,sum(len(v) for v in T.values()))
for (i,sd),v in sorted(T.items()):
    v.sort(key=lambda q:q[0][0])
    for x,y in v: B+=struct.pack('<iBH',i,0 if sd=='L' else 1,len(x))+b''.join(struct.pack('<ff',a,b) for a,b in zip(x,y))
open(R+'charlotte_curbtrace.bytes','wb').write(B)
f=R+'charlotte_laneplan_read.bytes'; a,t=PE.lane_records(open(f,'rb').read()); assert len(a)==len(K.E); new=[]
SH={4054:1.2,4034:-.3}
LN={2211:(3,),5718:(2,2,1,0,0)}   # lanes counted on the photo (forward, back, ...)
MV={int(l.split()[0]):np.array([list(map(float,w.split(','))) for w in l.split()[1:]]) for l in open('shift6.txt') if l[0]!='#'} if os.path.exists('shift6.txt') else {}
for i in sorted({k[0] for k in T}|set(MV)):
    L=K.E[i]['length']; r=bytearray(a[i]); fl=r[2]; p=3+(5 if fl&8 else 0)+(2 if fl&32 else 0)
    if not fl&1:
        k=max(1,int(L//10)); r[p:p]=struct.pack('<Hf',k,(L-(k-1)*10)/2)+struct.pack('<hhh',-32768,-32768,int(100*SH.get(i,0)))*(k+2); r[2]|=1; new.append(i)
    n,s0=struct.unpack_from('<Hf',r,p); at=[0.]+[s0+10.*k for k in range(n)]+[L]
    for k,s in enumerate(at):
        v=list(struct.unpack_from('<hhh',r,p+6+6*k))
        for c,sd in enumerate('LR'):
            for x,y in T.get((i,sd),[]):
                if x[0]-.6<=s<=x[-1]+.6: v[c]=int(round(100*np.interp(s,x,y)))
        if i in MV: v[2]=int(round(100*np.interp(s,*MV[i].T)))
        struct.pack_into('<hhh',r,p+6+6*k,*v)
    if i in LN and r[2]&8: r[3:3+len(LN[i])]=bytes(LN[i])
    a[i]=bytes(r)
open(f,'wb').write(struct.pack('<4sii',b'PLNP',3,len(a))+b''.join(a)+t)
print('traced curbs: %d pieces on %d streets, %.0f m; new records %s'%(sum(len(v) for v in T.values()),len({k[0] for k in T}),sum(x[-1]-x[0] for v in T.values() for x,y in v),new))
