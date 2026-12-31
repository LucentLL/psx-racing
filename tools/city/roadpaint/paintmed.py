# paintmed.py EYE.py FROM TO OUT.json : medians and islands traced in (station, across) on chain 5930 -> world rings, for paintsurvey.py
import sys,json,os,re; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.','C:/Users/mcgee/PSXWork/pc152/trace']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1')
import street as St,numpy as np,roadline as RL
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==5930); Q,s0=RL.line(P,h); K=RL.cum(Q)
def w(st,y):
    st=np.asarray(st,float); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+15,0,K[-1]))-RL.at(Q,K,np.clip(st-15,0,K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; return M+np.c_[-T[:,1],T[:,0]]*np.asarray(y,float)[:,None]
def dense(r,step=2.):
    r=np.array(r,float); o=[]
    for a,b in zip(r,np.roll(r,-1,0)): n=max(1,int(np.hypot(*(b-a))/step)); o+=[a+(b-a)*k/n for k in range(n)]
    return np.array(o)
def rnd(pts,n=3):
    for _ in range(n): pts=[q for i in range(len(pts)) for a,b in ((pts[i],pts[(i+1)%len(pts)]),) for q in ((a[0]*.8+b[0]*.2,a[1]*.8+b[1]*.2),(a[0]*.2+b[0]*.8,a[1]*.2+b[1]*.8))]
    return pts
V={}
for l in open(A[0],encoding='utf-8'):
    m=re.match(r'(M1|M2a|M2b|SLIP|SIDE|SIDES)=(\[.*\])\s*$',l)
    if m: V[m[1]]=json.loads(m[2].replace('(','[').replace(')',']'))
V['M1']=[[q[0]-(12 if q[0]<263 else 0),q[1]] for q in V['M1']]
a,b=float(A[1]),float(A[2]); band=np.vstack([w(np.arange(a,b+.1,4.),np.full(len(np.arange(a,b+.1,4.)),46.)),w(np.arange(a,b+.1,4.),np.full(len(np.arange(a,b+.1,4.)),-24.))[::-1]])
ring=lambda r:np.round(w(*dense(r).T),3).tolist()
json.dump(dict(band=band.tolist(),med=[['concrete',ring(rnd(V['M1'],2))],['concrete',ring(V['M2a'])],['grass',ring(V['M2b'])]]+[['grass',ring(rnd(V[k],2))] for k in('SLIP','SIDE','SIDES')]),open(A[3],'w')); print({k:len(v) for k,v in V.items()})
