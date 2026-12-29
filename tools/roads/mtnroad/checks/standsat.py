# standsat.py <dump> x z [x z ...] : every surface of the dump over a point, highest first, by name
import sys,re,numpy as np,soup
G=soup.read(sys.argv[1]); P=np.array(list(map(float,sys.argv[2:]))).reshape(-1,2)
for p in P:
    o=[]
    for k,t in G.items():
        if not len(t): continue
        b=t[:,:,[0,2]]; m=(b.min(1)<=p).all(1)&(b.max(1)>=p).all(1)
        for q in t[m]:
            a,b_,c=q[:,[0,2]]; D=np.array([b_-a,c-a]).T; dt=np.linalg.det(D)
            if abs(dt)<1e-9: continue
            u=np.linalg.solve(D,p-a)
            if u.min()>-1e-6 and u.sum()<1+1e-6: n=np.cross(q[1]-q[0],q[2]-q[0]); o.append((float(q[0,1]+u@(q[1:,1]-q[0,1])),k[0],k[1][:28],'up' if n[1]>0 else 'down'))
    print(p.round(1).tolist(),'; '.join('%.2f %s/%s %s'%x for x in sorted(o,reverse=True)[:8]))
