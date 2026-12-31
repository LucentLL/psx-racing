# paintdump.py OUT.pkl : the streets of CITYNAME by program (lapcity), everything the paint needs per road, in world coordinates; no plan rows
import sys,os,pickle,time; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']; t0=time.time()
import lapcity as LC,numpy as np
O,c,cut=LC.final(); D=[]
for nm,r in O.items():
    tw=getattr(r,'two',None); n=len(r.g)
    D.append(dict(name=nm,two=None if tw is None else tw.name,first=tw is not None and tw.A is r,g=np.array(r.g),M=np.array(r.B.M),N=np.array(r.B.N),T=np.array(r.B.T),r0=np.array(r.r0),w=r.w,hi=np.array(r.hi),lo=np.array(r.lo),EL=np.array(r.EL),ER=np.array(r.ER),nT=np.array(r.nT),p0=np.array(r.p0),J=[tuple(map(float,q[:2])) for q in r.J],open=[tuple(q[:2]) for q in r.open],ch=[(i,f) for i,f in r.ch],s0=list(map(float,r.s0)),slots=[(z.kind,z.side,z.k,z.o0,z.o1,z.c0,z.c1) for z in r.slots],shR=float(r.shR),mid=None if tw is None else list(tw.mid),lines=[(np.array(y,float)[int(max(0,a)):int(b)+1],int(max(0,a)),int(b),col,int(ds)) for y,a,b,col,ds in r.lines()],bands=[((b[0].kind,b[0].side,b[0].k,b[0].o0),np.array(b[1]),np.array(b[2])) for b in r.band],mph=r.mph,stay=[i for i,_ in r.ch if i in LC.STAY]))
pickle.dump(D,open(A[0],'wb')); print('%d roads, %.0f s'%(len(D),time.time()-t0)); print(LC.STOPPED,LC.NARROW); [print(d['name'],round(d['g'][-1]),'lines',len(d['lines']),'slots',sum(z[0]!='T' for z in d['slots']),'J',len(d['J']),'stay',d['stay'][:9]) for d in D]
