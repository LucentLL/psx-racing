# how far the lane lines moved between two strip files: shift.py OLD NEW LEAST
import json,sys,numpy as np
from scipy.spatial import cKDTree
A,B=(json.load(open(p)) for p in sys.argv[1:3])
for r in('5930','25518'):
    P=lambda S:np.vstack([np.c_[np.array(o['pts']),np.linspace(o['from_m'],o['to_m'],len(o['pts']))] for o in S if o['road'].endswith(r) and o['kind'] in('lane line','turn lane','turn lane opens') and len(o['pts'])>1])
    a,b=P(A),P(B); q,k=cKDTree(a[:,:2]).query(b[:,:2]); o=np.argsort(b[:,2]); b,q=b[o],q[o]; m=np.flatnonzero((q>float(sys.argv[3]))&(q<2)); run=[]
    for i in m:
        s=b[i,2]; s=s if r=='5930' else s
        if run and s-run[-1][1]<15: run[-1][1]=s; run[-1][2]=max(run[-1][2],q[i])
        else: run.append([s,s,q[i]])
    print(r,[(int(x),int(y),round(float(z),2)) for x,y,z in run])
