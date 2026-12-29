# ctrace.py ROOT : traces/curbs6.txt on chains6.txt -> charlotte_curbtrace.bytes (the first half of curbs6.py; the lane plan's left and right stay as they are)
import sys,os,struct; ROOT=sys.argv[1]; R=ROOT+'/Assets/PSXRacing/Resources/'; os.environ['CHAIN_ROOT']=ROOT; sys.argv=['x']; sys.path[:0]=['D:/Claude Code/scratch_1224/lanes','D:/Claude Code/wt/lanes1224/tools/city']; os.chdir(ROOT+'/traces')
import numpy as np, chain6 as K
CH=K.chains(); T={}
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
B=struct.pack('<4sii',b'CTRC',1,sum(len(v) for v in T.values()))
for (i,sd),v in sorted(T.items()):
    v.sort(key=lambda q:q[0][0])
    for x,y in v: B+=struct.pack('<iBH',i,0 if sd=='L' else 1,len(x))+b''.join(struct.pack('<ff',a,b) for a,b in zip(x,y))
old=open(R+'charlotte_curbtrace.bytes','rb').read(); open(R+'charlotte_curbtrace.bytes','wb').write(B); print('curb trace: %d stretches, %d bytes (before %d), %s'%(sum(len(v) for v in T.values()),len(B),len(old),'the same' if old==B else 'changed'))
