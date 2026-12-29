# rlwhy.py DUMPDIR name i0 i1 : the rivals' road and wheels point by point with the nearest curb / parking strip
import sys,struct,numpy as np; D,nm,a,b=sys.argv[1],sys.argv[2],int(sys.argv[3]),int(sys.argv[4])
K="D:/Claude Code/scratch_1224/batch1/root30/Assets/PSXRacing/Resources/"; q=open(K+'charlotte_curbpark.bytes','rb').read(); p=12; C=[]
for s in range(struct.unpack_from('<i',q,8)[0]):
    n0,n=struct.unpack_from('<ii',q,p); p+=8; P=np.frombuffer(q,'<f4',2*n,p).reshape(-1,2).astype(float); p+=8*n; C.append(('strip%d'%s,np.r_[P,P[:1]]))
sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city/roadpaint'); import plan_curbs as PC
Z,end,_=PC.paint(K+'charlotte_paintplan.bytes'); r=PC.R(open(K+'charlotte_paintplan.bytes','rb').read()); r.p=end
for i in range(r.u('i')): C.append(('curb%d'%i,np.array([r.u('ff') for _ in range(r.u('i'))])))
L=[l.rstrip('\n').split(',') for l in open(f'{D}/{nm}.csv') if l[0]!='#']; X=np.array([[float(l[0]),float(l[2])] for l in L]); T=np.gradient(X,axis=0); T/=np.hypot(*T.T)[:,None]; R=np.c_[T[:,1],-T[:,0]]
def near(p):
    o=(9e9,)
    for n,P in C:
        if len(P)<2: continue
        A,B=P[:-1],P[1:]; e=B-A; t=np.clip(((p-A)*e).sum(1)/np.maximum((e*e).sum(1),1e-9),0,1); d=np.hypot(*(p-A-e*t[:,None]).T); k=d.argmin()
        if d[k]<o[0]: c=A[k]+e[k]*t[k]; o=(d[k],n,c)
    return o
for i in range(a,b+1):
    l=L[i]; w=float(l[6]) if len(l)>6 and l[6] else 0; o=near(X[i]+R[i]*w); print(i,X[i].round(1),'R%s L%s own %s one %s jn %s'%tuple(l[4:9]),'nearest %.2f %s at %s, %.2f right of the line'%(o[0],o[1],o[2].round(1),(o[2]-X[i])@R[i]))
