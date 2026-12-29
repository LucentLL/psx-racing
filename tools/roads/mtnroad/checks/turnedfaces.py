# turnedfaces.py <name=file> ... : faces of the laid mesh that lie upside down (seen from above they are holes): where, how big, of what
import sys,json,numpy as np
for q in sys.argv[1:]:
    n,_,f=q.partition('='); d=json.load(open(f)); W=np.load('wp/%s.npy'%n); o=[]
    for p in d['parts']:
        T=np.array(p['v'],float).reshape(-1,3)[np.array(p['t']).reshape(-1,3)]; c=(T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2]); k=c>1e-3
        for t,a in zip(T[k],c[k]): m=t.mean(0); o.append((int(np.hypot(W[:,0]-m[0],W[:,2]-m[2]).argmin())*4,p['m'],p['k'],round(float(a)/2,3),round(float(np.ptp(t[:,1])),2)))
    print('%s %s: %d faces upside down'%('FAIL' if [x for x in o if x[3]>.01] else 'ok  ',n,len(o)),sorted(o,key=lambda x:-x[3])[:10])
