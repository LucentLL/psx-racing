# cover.py x z : which paint zones cover a point (paintzones)
import sys,os; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.'); import json,paintzones as Z,numpy as np
z=json.load(open(os.environ['PAINT_ZONES']+'/zones.json'))
def has(k,p):
    O,d,n=Z.frame(k); q=np.array(p)-O; u,v=q@d,q@n; r=z[k]['road']; r=r if isinstance(r[0][0],list) else [r]
    for R in r:
        R=np.array(R,float); o=np.argsort(R[:,0]); R=R[o]
        if R[0,0]<=u<=R[-1,0] and np.interp(u,R[:,0],R[:,1])<=v<=np.interp(u,R[:,0],R[:,2]): return True
    return False
if __name__=='__main__':
    NEW=set((os.environ.get('SKIPZ') or '').split(','))
    for a in A: p=list(map(float,a.split(','))); print(a,[k for k in z if k not in NEW and k[:2] not in NEW and has(k,p)])
