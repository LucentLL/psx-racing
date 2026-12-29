# flipup.py <file> ... : faces that lie upside down turned over, in place (a fold as thin as a finger covers the same ground twice then, never a hole)
import sys,json,numpy as np
for f in sys.argv[1:]:
    d=json.load(open(f)); n=0
    for p in d['parts']:
        v=np.array(p['v'],float).reshape(-1,3); I=np.array(p['t']).reshape(-1,3); T=v[I]; c=(T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2]); k=c>1e-4
        if k.any(): n+=int(k.sum()); I[k]=I[k][:,[0,2,1]]; p['t']=[int(x) for x in I.ravel()]
    import safejson; safejson.save(d,f); print(f,n,'faces turned over')
