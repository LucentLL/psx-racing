import json,numpy as np,sys
o=json.load(open(sys.argv[1]))
for q in o:
    if q['kind'] in('arrow','chevron','stop bar','yellow hatching'): continue
    p=np.array(q['pts'])
    if len(p)<3: continue
    d=np.diff(p,axis=0); l=np.hypot(*d.T); a=np.unwrap(np.arctan2(d[:,1],d[:,0])); k=np.abs(np.diff(a))
    j=[int(x) for x in np.flatnonzero(k>.12)]
    if j: print(q['road'][15:],q['kind'],q['from_m'],q['to_m'],[(q['from_m']+x+1 if q['road'][15:]=='5930' or 1 else 0,round(float(max(l[x],l[x+1])),1)) for x in j],np.round(p[j[0]+1]).astype(int).tolist())
