# sidehold.py <in.json> <out.json> : beside a side road the laid land keeps the survey's height to its end. The land's outer rim leans on the stage's own ground (weight w), and that is
# drawn in cells of many feet: between two low cells it lies feet under a drive that runs on a bank (8,416 and 9,344 m: 59 and 35 in beside the drive's edge, 12-29). Within 8 ft of the edge w = 0, full again at 18 ft; the builder closes the rim there itself.
import json,sys,numpy as np,shapely,safejson
d=json.load(open(sys.argv[1])); RW=shapely.union_all([shapely.LineString(np.array(r['xz'],float).reshape(-1,2)).buffer(r['w']/2,cap_style='flat') for r in d['roads']]); shapely.prepare(RW); n=0; most=0.
for p in d['parts']:
    if p['m'] not in('verge','floor') or not len(p.get('w') or ()): continue
    V=np.array(p['v'],float).reshape(-1,3); w=np.array(p['w'],float); i=np.flatnonzero(w>0)
    if not len(i): continue
    q=np.clip((shapely.distance(RW,shapely.points(V[i][:,[0,2]]))-2.5)/3.,0,1); q=q*q*(3-2*q); new=w[i]*q; ch=new<w[i]-1e-4; n+=int(ch.sum()); most=max(most,float((w[i]-new).max())); w[i]=new; p['w']=[round(float(x),4) for x in w]
print('%d corners of land beside %d side roads keep the survey\'s height (weight taken off %.2f at most)'%(n,len(d['roads']),most)); d['lowTo']=24.; safejson.save(d,sys.argv[2])
