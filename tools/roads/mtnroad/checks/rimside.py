# rimside.py <in.json> <out.json> : beside a side road the laid land keeps its height to its very edge. The builder draws the rim of the land down to the stage's ground (weight w); that ground is coarse and lies 3 to 5 ft too low there: a pit beside the drive, 10 to 16 m out (FAULT 12-29, build 6). The builder's skirts close the edge that now stands.
import sys,json,numpy as np,shapely
from shapely.geometry import LineString
d=json.load(open(sys.argv[1])); RO=[(LineString(np.array(r['xz'],float).reshape(-1,2)),r) for r in d['roads'] if r.get('cont')==3]; n=0; hit=set()
for p in d['parts']:
    if p['m'] not in('verge','floor') or not isinstance(p.get('w'),list): continue
    v=np.array(p['v'],float).reshape(-1,3)[:,[0,2]]; w=np.array(p['w'],float); q=shapely.points(v); w0=w.copy()
    for L,r in RO:
        s=shapely.line_locate_point(L,q); e=shapely.distance(L,q)-r['w']/2; k=np.clip((e-4.)/3.,0,1); k=np.maximum(k,np.clip((3.5-s)/1.5,0,1)); k=np.where(s>L.length-.3,1.,k); m=(k<1)&(w>0); w=np.where(m,np.minimum(w,w0*k),w)
        if m.any(): hit.add(round(r['st']))
    n+=int((np.abs(w-w0)>.01).sum()); p['w']=[round(float(x),4) for x in w]
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False); print('rim beside side roads kept up: %d corners at %d roads'%(n,len(hit)))
