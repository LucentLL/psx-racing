# uc/opendrives.py DATA LAP.npy [REACH=22] : every lowered curb along a lap (uc/ruledrives.py) that no "closed curb" patch covers -> one line each, and OUT list for uc/mapover.py
import sys,struct,numpy as np; sys.path[:0]=['uc']; D,LP=sys.argv[1:3]; RE=float(sys.argv[3]) if len(sys.argv)>3 else 22; sys.argv=[sys.argv[0],D]
exec(open('uc/ruledrives.py',encoding='utf-8').read().split("if __name__")[0]); from shapely.geometry import Polygon,Point
b=open(D+'/Assets/PSXRacing/Resources/charlotte_curbopen.bytes','rb').read(); m_,v_,n=struct.unpack_from('<Iii',b,0); Q=np.frombuffer(b,'<f4',8*n,12).reshape(-1,4,2); kd=np.frombuffer(b,'u1',-1,12+32*n); S=[Polygon(q).convex_hull.buffer(4.) for q,c in zip(Q,kd) if c==2]
L=np.load(LP)[:,:2]; d,i=cKDTree(L).query(X); o=[]
for a,dd,ii in zip(A,d,i):
    if dd>RE: continue
    c=[s for s in S if s.contains(Point(a[0],a[1]))]; 
    if not c: o.append((ii,round(a[0],1),round(a[1],1),a[2],a[3],round(float(dd),1)))
o.sort(); print(len(o),'open of',int((d<=RE).sum())); [print(*x) for x in o]; print('LIST',' '.join('%.1f,%.1f'%(x[1],x[2]) for x in o))
